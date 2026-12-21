using System.Text.RegularExpressions;
using Halo.App.Interop;
using Halo.Core;
using Tmds.DBus.Protocol;

namespace Halo.App.Platform;

/// <summary>How the ring's shortcut reaches Halo, and what to tell the user about it.</summary>
/// <param name="Problem">Why it doesn't work and what to do, or null.</param>
internal sealed record ShortcutStatus(string Description, string? Problem = null);

/// <summary>
/// The ring's shortcut on Wayland, where only the desktop can listen for keys. GNOME (Ubuntu) gets a
/// custom keyboard shortcut that runs <c>halo --toggle</c>, the same one you could add in its
/// settings; other desktops (KDE Plasma, Hyprland…) offer a GlobalShortcuts portal, which also says
/// when the keys are released.
/// </summary>
internal sealed partial class DesktopShortcut(Action<double> pressed, Action<double> released)
{
    private const string MediaKeys = "org.gnome.settings-daemon.plugins.media-keys", ListKey = "custom-keybindings";
    private const string GnomePath = "/org/gnome/settings-daemon/plugins/media-keys/custom-keybindings/halo/";
    private const string GnomeEntry = $"{MediaKeys}.custom-keybinding:{GnomePath}";
    private const string ShortcutId = "open-ring";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<IDisposable> _watches = [];
    private string? _session;

    /// <summary>True when the desktop also reports the release, so hold-and-release works.</summary>
    public bool ReportsRelease { get; private set; }

    /// <summary>Makes the desktop open the ring with <paramref name="combo"/> (null: not at all).</summary>
    public async Task<ShortcutStatus> SetAsync(KeyCombo? combo)
    {
        await _gate.WaitAsync();
        try
        {
            if (Session.IsGnome && await GnomeListAsync() is { } list) return await SetGnomeAsync(list, combo);
            if (combo is null) return new ShortcutStatus("Not set");
            if (await Portal.VersionAsync("GlobalShortcuts") > 0) return await SetPortalAsync(combo);
            return new ShortcutStatus("Not connected",
                $"Your desktop doesn't let apps add shortcuts. In its keyboard settings, add a shortcut that runs this command: {StartAtLogin.Executable} --toggle");
        }
        finally
        {
            _gate.Release();
        }
    }

    // GNOME

    private static async Task<IReadOnlyList<string>?> GnomeListAsync() =>
        await Commands.GetSettingAsync(MediaKeys, ListKey) is { } value ? ParseList(value) : null;

    private static async Task<ShortcutStatus> SetGnomeAsync(IReadOnlyList<string> list, KeyCombo? combo)
    {
        if (combo is null)
        {
            if (list.Contains(GnomePath)) await Commands.SetSettingAsync(MediaKeys, ListKey, FormatList(list.Where(p => p != GnomePath)));
            return new ShortcutStatus("Not set");
        }
        if (KeyMap.GnomeAccelerator(combo) is not { } accelerator) return new ShortcutStatus("Not connected", "GNOME can't use this key in a shortcut. Record a different one.");
        var command = $"{StartAtLogin.Executable} --toggle";
        var ok = await Commands.SetSettingAsync(GnomeEntry, "name", "Open the Halo ring")
              && await Commands.SetSettingAsync(GnomeEntry, "command", command)
              && await Commands.SetSettingAsync(GnomeEntry, "binding", accelerator);
        if (ok && !list.Contains(GnomePath)) ok = await Commands.SetSettingAsync(MediaKeys, ListKey, FormatList(list.Append(GnomePath)));
        return ok
            ? new ShortcutStatus("Added to GNOME's keyboard shortcuts")
            : new ShortcutStatus("Not connected", $"Halo couldn't add its shortcut. In Settings › Keyboard › Custom Shortcuts, add one that runs: {command}");
    }

    /// <summary>Reads a list of paths as gsettings prints it: <c>['/a/', '/b/']</c> or <c>@as []</c>.</summary>
    internal static IReadOnlyList<string> ParseList(string value) => QuotedText().Matches(value).Select(m => m.Groups[1].Value).ToArray();

    internal static string FormatList(IEnumerable<string> paths) =>
        paths.ToArray() is { Length: > 0 } items ? $"[{string.Join(", ", items.Select(p => $"'{p}'"))}]" : "@as []";

    [GeneratedRegex("'([^']*)'")]
    private static partial Regex QuotedText();

    // Portal

    private async Task<ShortcutStatus> SetPortalAsync(KeyCombo combo)
    {
        const string settings = "Your desktop's shortcut settings list it under Halo.";
        if (_session is null)
        {
            _session = await Portal.OpenSessionAsync("GlobalShortcuts");
            if (_session is null || await Portal.ConnectAsync() is not { } connection)
            {
                return new ShortcutStatus("Not connected", "Your desktop refused Halo's shortcut. Restart Halo to be asked again.");
            }
            foreach (var (signal, handler) in new[] { ("Activated", pressed), ("Deactivated", released) })
            {
                _watches.Add(await connection.WatchSignalAsync(Portal.Service, Portal.Root, "org.freedesktop.portal.GlobalShortcuts", signal, static (Message m, object? _) =>
                {
                    var reader = m.GetBodyReader();
                    reader.ReadObjectPathAsString();
                    return reader.ReadString();
                }, (Notification<string> n) =>
                {
                    if (n.HasValue && n.Value == ShortcutId) handler(HaloClock.Now);
                }, ObserverFlags.None, false, null));
            }
            ReportsRelease = true;
        }
        var session = _session;
        var answer = await Portal.AskAsync("GlobalShortcuts", "BindShortcuts", "oa(sa{sv})sa{sv}", (ref MessageWriter w) =>
        {
            w.WriteObjectPath(session);
            var array = w.WriteArrayStart(DBusType.Struct);
            w.WriteStructureStart();
            w.WriteString(ShortcutId);
            var details = new Dictionary<string, VariantValue> { ["description"] = "Open the Halo ring" };
            if (KeyMap.PortalTrigger(combo) is { } trigger) details["preferred_trigger"] = trigger;
            w.WriteDictionary(details);
            w.WriteArrayEnd(array);
            w.WriteString("");
        }, [], TimeSpan.FromMinutes(5));
        return answer.Accepted
            ? new ShortcutStatus($"Connected to your desktop. {settings}")
            : new ShortcutStatus("Not connected", $"The shortcut wasn't allowed. {settings}");
    }
}
