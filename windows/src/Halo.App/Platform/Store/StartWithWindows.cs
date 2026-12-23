using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

namespace Halo.App.Platform;

/// <summary>
/// "Start with Windows" in the Microsoft Store edition: the package's startup task, which the user
/// can also switch in Windows' Settings › Apps › Startup. Once they switch it off there, only they
/// can switch it back on.
/// </summary>
internal static class StartWithWindows
{
    /// <summary>The TaskId in store/AppxManifest.xml.</summary>
    private const string TaskId = "HaloStartup";

    public static bool IsEnabled => StorePackage.IsPackaged && IsOn(Task.Run(StateAsync).GetAwaiter().GetResult());

    /// <summary>Whether Windows started this copy at sign-in.</summary>
    public static bool IsSignInLaunch(string[] args) =>
        StorePackage.IsPackaged && AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask;

    public static bool IsOn(StartupTaskState state) => state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    public static async Task<StartupTaskState> StateAsync() => (await StartupTask.GetAsync(TaskId)).State;

    /// <summary>Asks Windows to change it and returns what it is now, which may not be what was asked.</summary>
    public static async Task<StartupTaskState> SetAsync(bool enabled)
    {
        var task = await StartupTask.GetAsync(TaskId);
        if (enabled) return IsOn(task.State) ? task.State : await task.RequestEnableAsync();
        if (task.State == StartupTaskState.Enabled) task.Disable();
        return task.State;
    }
}
