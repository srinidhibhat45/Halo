using System.Globalization;
using System.Text.RegularExpressions;
using Halo.App.Interop;
using Halo.App.Platform;
using Halo.Core;
using Halo.Core.Catalog;

namespace Halo.App.Actions;

/// <summary>Keystrokes, media, brightness and system commands, through the desktop's own services.</summary>
internal static partial class SystemActions
{
    private const string Interface = "org.gnome.desktop.interface", Notifications = "org.gnome.desktop.notifications";

    /// <summary>Sends a key combination to the app in front, once the trigger's modifiers are up.</summary>
    public static async Task<ActionOutcome> SendKeysAsync(KeyCombo combo, ActionContext context, bool confirm)
    {
        await context.ReleaseTriggerModifiersAsync();
        return await KeySender.SendAsync(combo) ? new ActionOutcome.Success(confirm) : new ActionOutcome.Failed(KeySender.Unavailable);
    }

    /// <summary>Copy, paste, undo… In a terminal, copy and paste take Shift (plain Ctrl+C would stop its program).</summary>
    public static Task<ActionOutcome> EditAsync(EditCommand command, ActionContext context)
    {
        var combo = command.KeyCombo();
        if (command is EditCommand.Copy or EditCommand.Paste && WindowTools.IsTerminal(context.FrontApp)) combo = combo with { Modifiers = combo.Modifiers | Modifiers.Shift };
        return SendKeysAsync(combo, context, confirm: command is EditCommand.Copy or EditCommand.Cut);
    }

    // Media

    public static async Task<ActionOutcome> MediaAsync(MediaCommand command) => command switch
    {
        MediaCommand.PlayPause => await PlayerAsync("PlayPause"),
        MediaCommand.NextTrack => await PlayerAsync("Next"),
        MediaCommand.PreviousTrack => await PlayerAsync("Previous"),
        MediaCommand.VolumeUp or MediaCommand.VolumeDown or MediaCommand.Mute => await VolumeAsync(command),
        _ => await BrightnessAsync(command == MediaCommand.BrightnessUp),
    };

    /// <summary>Tells the media player that is playing (else a paused one) what to do, over MPRIS, which players and browsers share.</summary>
    private static async Task<ActionOutcome> PlayerAsync(string method)
    {
        const string path = "/org/mpris/MediaPlayer2";
        var names = await Commands.BusAsync(false, "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus.ListNames");
        string? best = null;
        var bestRank = -1;
        foreach (var name in PlayerName().Matches(names.Output).Select(m => m.Value).Distinct())
        {
            var status = await Commands.BusAsync(false, name, path, "org.freedesktop.DBus.Properties.Get", "org.mpris.MediaPlayer2.Player", "PlaybackStatus");
            var rank = status.Output.Contains("Playing", StringComparison.Ordinal) ? 2 : status.Output.Contains("Paused", StringComparison.Ordinal) ? 1 : 0;
            if (status.Ok && rank > bestRank) (best, bestRank) = (name, rank);
        }
        if (best is null) return new ActionOutcome.Failed("Nothing is playing.");
        return (await Commands.BusAsync(false, best, path, $"org.mpris.MediaPlayer2.Player.{method}")).Ok ? ActionOutcome.Confirmed : new ActionOutcome.Failed("The player didn't respond.");
    }

    [GeneratedRegex(@"org\.mpris\.MediaPlayer2\.[\w.\-]+")]
    private static partial Regex PlayerName();

    /// <summary>Changes the volume of the current output through PulseAudio or PipeWire.</summary>
    private static async Task<ActionOutcome> VolumeAsync(MediaCommand command)
    {
        if (Commands.Exists("wpctl") && await Commands.RunAsync("wpctl", "get-volume", "@DEFAULT_AUDIO_SINK@") is { Ok: true })
        {
            var change = command switch
            {
                MediaCommand.Mute => await Commands.RunAsync("wpctl", "set-mute", "@DEFAULT_AUDIO_SINK@", "toggle"),
                MediaCommand.VolumeUp => await Commands.RunAsync("wpctl", "set-volume", "-l", "1.0", "@DEFAULT_AUDIO_SINK@", "5%+"),
                _ => await Commands.RunAsync("wpctl", "set-volume", "@DEFAULT_AUDIO_SINK@", "5%-"),
            };
            if (!change.Ok) return new ActionOutcome.Failed("The volume couldn't be changed.");
            // "Volume: 0.45 [MUTED]"
            var now = (await Commands.RunAsync("wpctl", "get-volume", "@DEFAULT_AUDIO_SINK@")).Output;
            if (now.Contains("MUTED", StringComparison.Ordinal)) return new ActionOutcome.SuccessWithMessage("Muted");
            return double.TryParse(now.Split(' ').ElementAtOrDefault(1), NumberStyles.Float, CultureInfo.InvariantCulture, out var level)
                ? new ActionOutcome.SuccessWithMessage($"Volume {level * 100:0} %") : ActionOutcome.Confirmed;
        }
        if (!Commands.Exists("pactl")) return new ActionOutcome.Failed("Halo changes the volume with PipeWire or PulseAudio, and neither is installed.");
        var result = command switch
        {
            MediaCommand.Mute => await Commands.RunAsync("pactl", "set-sink-mute", "@DEFAULT_SINK@", "toggle"),
            MediaCommand.VolumeUp when await PulseVolumeAsync() >= 100 => new CommandResult(0, "", ""),
            MediaCommand.VolumeUp => await Commands.RunAsync("pactl", "set-sink-volume", "@DEFAULT_SINK@", "+5%"),
            _ => await Commands.RunAsync("pactl", "set-sink-volume", "@DEFAULT_SINK@", "-5%"),
        };
        if (!result.Ok) return new ActionOutcome.Failed("The volume couldn't be changed.");
        if ((await Commands.RunAsync("pactl", "get-sink-mute", "@DEFAULT_SINK@")).Output.Contains("yes", StringComparison.Ordinal)) return new ActionOutcome.SuccessWithMessage("Muted");
        return await PulseVolumeAsync() is { } percent ? new ActionOutcome.SuccessWithMessage($"Volume {percent} %") : ActionOutcome.Confirmed;
    }

    private static async Task<int?> PulseVolumeAsync() =>
        Percent().Match((await Commands.RunAsync("pactl", "get-sink-volume", "@DEFAULT_SINK@")).Output) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"(\d+)%")]
    private static partial Regex Percent();

    /// <summary>Steps a laptop display's brightness by 10 % through the login service, which needs no extra rights.</summary>
    private static async Task<ActionOutcome> BrightnessAsync(bool up)
    {
        const string backlights = "/sys/class/backlight";
        var device = Directory.Exists(backlights) ? Directory.EnumerateDirectories(backlights).Order(StringComparer.Ordinal).FirstOrDefault() : null;
        if (device is null) return new ActionOutcome.Failed("This display's brightness can't be changed by apps.");
        var max = int.Parse((await File.ReadAllTextAsync(Path.Combine(device, "max_brightness"))).Trim(), CultureInfo.InvariantCulture);
        var current = int.Parse((await File.ReadAllTextAsync(Path.Combine(device, "brightness"))).Trim(), CultureInfo.InvariantCulture);
        // Never all the way to 0, which turns some displays off.
        var target = Math.Clamp(current + (up ? max : -max) / 10, Math.Max(1, max / 100), max);
        var set = await Commands.BusAsync(true, "org.freedesktop.login1", "/org/freedesktop/login1/session/auto", "org.freedesktop.login1.Session.SetBrightness",
            "backlight", Path.GetFileName(device), target.ToString(CultureInfo.InvariantCulture));
        return set.Ok ? new ActionOutcome.SuccessWithMessage($"Brightness {100.0 * target / max:0} %") : new ActionOutcome.Failed("The brightness couldn't be changed.");
    }

    // System

    public static async Task<ActionOutcome> RunAsync(SystemCommand command, ActionContext context)
    {
        switch (command)
        {
            case SystemCommand.LockScreen:
                return await FirstAsync("Your desktop didn't lock the screen.",
                    () => Commands.RunAsync("loginctl", "lock-session"),
                    () => Commands.BusAsync(false, "org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver", "org.freedesktop.ScreenSaver.Lock"),
                    () => Commands.RunAsync("xdg-screensaver", "lock"));
            case SystemCommand.Sleep:
                return await FirstAsync("This computer didn't go to sleep.",
                    () => Commands.BusAsync(true, "org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager.Suspend", "false"));
            case SystemCommand.SleepDisplay:
                // Wait for the click or key release that chose this, or the display wakes right up.
                await Task.Delay(500);
                return await FirstAsync("Your desktop didn't turn the display off.",
                    () => Commands.BusAsync(false, "org.gnome.Mutter.DisplayConfig", "/org/gnome/Mutter/DisplayConfig", "org.freedesktop.DBus.Properties.Set",
                        "org.gnome.Mutter.DisplayConfig", "PowerSaveMode", "<int32 1>"),
                    () => Session.IsWayland && Session.IsKde ? Commands.RunAsync("kscreen-doctor", "--dpms", "off") : Commands.RunAsync("xset", "dpms", "force", "off"));
            case SystemCommand.ScreenSaver:
                await Task.Delay(300);
                return await FirstAsync("Your desktop has no screen saver.",
                    () => Commands.BusAsync(false, "org.gnome.ScreenSaver", "/org/gnome/ScreenSaver", "org.gnome.ScreenSaver.SetActive", "true"),
                    () => Commands.BusAsync(false, "org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver", "org.freedesktop.ScreenSaver.SetActive", "true"),
                    () => Commands.RunAsync("xset", "s", "activate"));
            case SystemCommand.ToggleDarkMode:
                return await ToggleDarkModeAsync();
            case SystemCommand.DoNotDisturb:
                return await ToggleDoNotDisturbAsync();
            case SystemCommand.MissionControl when Session.IsGnome && await OverviewAsync():
                return ActionOutcome.Done;
            case SystemCommand.SystemSettings:
                return Launch("No settings app was found.", ["gnome-control-center"], ["systemsettings"], ["systemsettings5"], ["xfce4-settings-manager"], ["cinnamon-settings"], ["mate-control-center"]);
            case SystemCommand.ForceQuit:
                return Launch("No system monitor was found.", ["gnome-system-monitor"], ["resources"], ["missioncenter"], ["plasma-systemmonitor"], ["ksysguard"], ["xfce4-taskmanager"], ["mate-system-monitor"]);
            case SystemCommand.EmojiPicker:
                return Launch("No emoji picker was found. Install GNOME Characters (gnome-characters).", ["gnome-characters"], ["plasma-emojier"], ["ibus", "emoji"], ["gucharmap"], ["kcharselect"]);
        }

        if (Shortcut(command) is not { } keys) return new ActionOutcome.Failed("Your desktop has no shortcut for this.");
        await context.ReleaseTriggerModifiersAsync();
        return await KeySender.SendAsync(keys.Vk, keys.Modifiers) ? ActionOutcome.Done : new ActionOutcome.Failed(KeySender.Unavailable);
    }

    /// <summary>The desktop's own shortcut for a command (GNOME's, unless this is KDE Plasma).</summary>
    private static (ushort Vk, Modifiers Modifiers)? Shortcut(SystemCommand command)
    {
        const Modifiers super = Modifiers.Command;
        const ushort m = 0x4D, w = 0x57;
        return command switch
        {
            SystemCommand.MissionControl => Session.IsKde ? (w, super) : (VirtualKeys.LWin, Modifiers.None),
            SystemCommand.AppExpose => (VirtualKeys.Tab, super),
            SystemCommand.ShowDesktop => (VirtualKeys.D, super),
            SystemCommand.Launchpad => Session.IsKde ? (VirtualKeys.LWin, Modifiers.None) : (VirtualKeys.A, super),
            SystemCommand.Spotlight => Session.IsKde ? (VirtualKeys.Space, Modifiers.Option) : (VirtualKeys.LWin, Modifiers.None),
            SystemCommand.NotificationCenter when !Session.IsKde => (m, super),
            SystemCommand.QuickSettings when !Session.IsKde => (VirtualKeys.S, super),
            _ => null,
        };
    }

    /// <summary>Opens GNOME's Activities overview (or closes it), without pressing keys.</summary>
    private static async Task<bool> OverviewAsync()
    {
        const string shell = "org.gnome.Shell", path = "/org/gnome/Shell", properties = "org.freedesktop.DBus.Properties";
        var now = await Commands.BusAsync(false, shell, path, $"{properties}.Get", shell, "OverviewActive");
        return now.Ok && (await Commands.BusAsync(false, shell, path, $"{properties}.Set", shell, "OverviewActive", now.Output.Contains("true", StringComparison.Ordinal) ? "<false>" : "<true>")).Ok;
    }

    private static async Task<ActionOutcome> ToggleDarkModeAsync()
    {
        if (Session.IsKde)
        {
            var dark = (await Commands.RunAsync("plasma-apply-colorscheme", "--list-schemes")).Output.Split('\n').Any(l => l.Contains("BreezeDark", StringComparison.Ordinal) && l.Contains("current", StringComparison.OrdinalIgnoreCase));
            var applied = await Commands.RunAsync("plasma-apply-colorscheme", dark ? "BreezeLight" : "BreezeDark");
            return applied.Ok ? new ActionOutcome.SuccessWithMessage(dark ? "Light mode on" : "Dark mode on") : new ActionOutcome.Failed("Plasma didn't change its colours.");
        }
        if (await Commands.GetSettingAsync(Interface, "color-scheme") is not { } scheme) return new ActionOutcome.Failed("Your desktop has no dark mode Halo can switch.");
        var light = !scheme.Contains("dark", StringComparison.Ordinal);
        await Commands.SetSettingAsync(Interface, "color-scheme", light ? "prefer-dark" : "default");
        // Older GTK 3 apps follow the theme's name instead ("Yaru-blue" and "Yaru-blue-dark").
        if (await Commands.GetSettingAsync(Interface, "gtk-theme") is { } quoted && quoted.Trim('\'') is { Length: > 0 } theme && theme.StartsWith("Yaru", StringComparison.Ordinal))
        {
            var plain = theme.EndsWith("-dark", StringComparison.Ordinal) ? theme[..^5] : theme;
            await Commands.SetSettingAsync(Interface, "gtk-theme", light ? $"{plain}-dark" : plain);
        }
        return new ActionOutcome.SuccessWithMessage(light ? "Dark mode on" : "Light mode on");
    }

    private static async Task<ActionOutcome> ToggleDoNotDisturbAsync()
    {
        if (!Session.IsGnome || await Commands.GetSettingAsync(Notifications, "show-banners") is not { } shown) return new ActionOutcome.Failed("Halo can switch Do Not Disturb only on GNOME.");
        var silence = shown == "true";
        await Commands.SetSettingAsync(Notifications, "show-banners", silence ? "false" : "true");
        return new ActionOutcome.SuccessWithMessage(silence ? "Do Not Disturb on" : "Do Not Disturb off");
    }

    /// <summary>Tries each way in turn; the first that works wins.</summary>
    private static async Task<ActionOutcome> FirstAsync(string failure, params Func<Task<CommandResult>>[] ways)
    {
        foreach (var way in ways)
        {
            if ((await way()).Ok) return ActionOutcome.Done;
        }
        return new ActionOutcome.Failed(failure);
    }

    /// <summary>Starts the first of these programs that is installed.</summary>
    private static ActionOutcome Launch(string failure, params string[][] programs) =>
        programs.Any(p => Commands.Exists(p[0]) && Commands.Start(p[0], p[1..])) ? ActionOutcome.Done : new ActionOutcome.Failed(failure);
}
