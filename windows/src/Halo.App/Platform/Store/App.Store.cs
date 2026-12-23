using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Halo.App.Actions;
using Halo.App.Platform;
using Halo.Core;
using Halo.Core.Storage;
using Windows.ApplicationModel;

namespace Halo.App;

/// <summary>The parts of Halo's process that differ in the Microsoft Store edition.</summary>
internal partial class HaloApplication
{
    /// <summary>
    /// Keeps Halo's setting and Windows' startup task the same. The user can switch the task in Windows'
    /// Settings as well, so at launch Windows' answer wins, except for a setting that was never applied
    /// (imported, or kept from the edition that isn't from the Store).
    /// </summary>
    private async void SyncStartWithWindows(bool enabled, bool atLaunch)
    {
        if (!StorePackage.IsPackaged) return;
        try
        {
            var state = await StartWithWindows.StateAsync();
            if (atLaunch && !enabled && StartWithWindows.IsOn(state))
            {
                SetLaunchAtLogin(true);
                return;
            }
            if (enabled == StartWithWindows.IsOn(state)) return;

            state = await StartWithWindows.SetAsync(enabled);
            if (enabled == StartWithWindows.IsOn(state)) return;
            SetLaunchAtLogin(!enabled);
            if (atLaunch) return;
            switch (state)
            {
                case StartupTaskState.DisabledByUser:
                    ShowNotice($"{Host.AppName} is switched off in Windows' startup settings. Switch it on there.");
                    ShellLauncher.Open("ms-settings:startupapps");
                    break;
                case StartupTaskState.DisabledByPolicy or StartupTaskState.EnabledByPolicy:
                    ShowNotice("Your organisation decides which apps start with Windows.");
                    break;
            }
        }
        catch (Exception e) when (e is COMException or Win32Exception or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            Trace.TraceWarning($"Couldn't change Start with Windows: {e.Message}");
        }
    }

    private void SetLaunchAtLogin(bool value) => _model!.UpdateSettings("Change Start with Windows", s => s with { LaunchAtLogin = value });

    // Self-test

    /// <summary>The self-test's checks for what an app package changes: private files and registry,
    /// programs started outside the package, and the startup task.</summary>
    private async Task RunStoreChecksAsync(Action<string, bool, string?> check)
    {
        check("Runs from an app package", StorePackage.IsPackaged, null);
        if (!StorePackage.IsPackaged) return;

        _model!.Flush();
        var config = Path.Combine(StorePackage.RealPath(ConfigFile.DefaultDirectory), "config.json");
        check("Settings are saved where Open Folder looks", File.Exists(config), config);

        var wanted = _model.Settings.LaunchAtLogin;
        foreach (var on in new[] { !wanted, wanted })
        {
            SetLaunchAtLogin(on);
            await Task.Delay(TimeSpan.FromSeconds(1));
            var state = await StartWithWindows.StateAsync();
            check($"Start with Windows turns {(on ? "on" : "off")}", StartWithWindows.IsOn(state) == on && _model.Settings.LaunchAtLogin == on, $"{state}");
        }

        foreach (var shell in new[] { "powershell", "cmd" })
        {
            var result = await ContentActions.RunScriptAsync(new ScriptSource("exit 0", shell));
            check($"A {shell} script runs", result is ActionOutcome.Success, $"{result}");
        }

        var before = await SystemThemeAsync();
        var toggled = await SystemActions.RunAsync(SystemCommand.ToggleDarkMode, new ActionContext(0, null, "", (0, 0), null, 0));
        var after = await SystemThemeAsync();
        check("Dark Mode changes Windows' own setting", before != after, $"{toggled}; before {before}, after {after}");
        await SystemActions.RunAsync(SystemCommand.ToggleDarkMode, new ActionContext(0, null, "", (0, 0), null, 0));
    }

    /// <summary>The theme as other programs see it, not through the package's private registry.</summary>
    private static async Task<string> SystemThemeAsync()
    {
        var info = new ProcessStartInfo("reg.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "query", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "/v", "AppsUseLightTheme" }) info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output.Contains("0x0", StringComparison.Ordinal) ? "dark" : "light";
    }
}
