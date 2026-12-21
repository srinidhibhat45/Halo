using Halo.App.Interop;
using Halo.Core;

namespace Halo.App.Apps;

/// <summary>An app the user can pick for an app action or an app ring.</summary>
/// <param name="BundleId">Its launcher's name (<c>org.gnome.Nautilus</c>), or a window class; what app rings match on.</param>
/// <param name="LaunchPath">Its launcher file, or null for a running app that has none.</param>
internal sealed record InstalledApp(string Name, string BundleId, string? LaunchPath)
{
    public AppTarget ToTarget(AppBehavior behavior = AppBehavior.Open) => new(BundleId, Name, LaunchPath, behavior);
}

/// <summary>Apps with a launcher (as the desktop's own app grid shows them), and apps with windows open right now.</summary>
internal sealed class InstalledApps
{
    private Task<IReadOnlyList<InstalledApp>>? _scan;

    /// <summary>The apps with a launcher, read once in the background (sorted by name).</summary>
    public Task<IReadOnlyList<InstalledApp>> LoadAsync() => _scan ??= Task.Run<IReadOnlyList<InstalledApp>>(() =>
        DesktopEntries.All.Values.Where(e => !e.Hidden && e.Id != Platform.Portal.AppId)
            .Select(e => new InstalledApp(e.Name, e.Id, e.Path))
            .DistinctBy(a => a.Name).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray());

    /// <summary>Apps with a window, front first, one entry per app (X11 apps only, on Wayland).</summary>
    public static IReadOnlyList<InstalledApp> Running() => WindowTools.AppWindows()
        .Select(WindowTools.IdentityOf).OfType<AppIdentity>().Where(i => i.ProcessId != Environment.ProcessId)
        .Select(i => i.DesktopId is { } id && DesktopEntries.Find(id) is { } entry ? new InstalledApp(entry.Name, entry.Id, entry.Path) : new InstalledApp(i.WindowClass, i.WindowClass, null))
        .DistinctBy(a => a.BundleId).ToArray();
}
