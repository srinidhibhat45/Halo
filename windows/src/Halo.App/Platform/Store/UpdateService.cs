using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using Halo.App.Actions;
using Halo.Core;

namespace Halo.App.Platform;

internal enum UpdateState
{
    /// <summary>The only state here: the Store does the work.</summary>
    Idle,
    /// <summary>Never used here; the tray menu asks about it.</summary>
    NotInstalled,
}

/// <summary>Updates in the Microsoft Store edition: Windows installs them. Checking opens the Store's updates page.</summary>
internal sealed class UpdateService : ObservableObject
{
    /// <summary>Halo doesn't look for updates itself, so there is nothing to schedule.</summary>
    public bool ChecksItself => false;

    /// <summary>Never raised: the Store closes and updates Halo itself.</summary>
    public event Action? Restarting { add { } remove { } }

    public bool AutomaticChecks { get; set; }
    public UpdateState State => UpdateState.Idle;
    public bool CanRestartToUpdate => false;
    public string Summary => $"The Microsoft Store keeps {Host.AppName} up to date.";

    public string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public void Start() { }

    public Task CheckAsync()
    {
        try
        {
            ShellLauncher.Open("ms-windows-store://downloadsandupdates");
        }
        catch (Win32Exception e)
        {
            Trace.TraceWarning($"Couldn't open the Microsoft Store: {e.Message}");
        }
        return Task.CompletedTask;
    }

    public void RestartToUpdate() { }
}
