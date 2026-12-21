using Avalonia.Media;
using Avalonia.Media.Imaging;
using Halo.App.Interop;
using Halo.App.Platform;
using Halo.Core;

namespace Halo.App.Apps;

/// <summary>
/// Real app icons by app id, found the way the desktop finds them (its icon theme, then the
/// fallback theme) and cached for the life of the app. Call on the UI thread.
/// </summary>
internal sealed class AppIconCache
{
    /// <summary>Icon sizes from best to worst for a 37-unit icon on a sharp screen.</summary>
    private static readonly int[] Sizes = [128, 96, 256, 64, 72, 192, 48, 512, 32, 24];

    private readonly Dictionary<string, IImage?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> _themes = ["Yaru", "Adwaita", "breeze", "hicolor"];

    /// <summary>Reads which icon theme the desktop uses.</summary>
    public async Task LoadThemeAsync()
    {
        if ((await Commands.GetSettingAsync("org.gnome.desktop.interface", "icon-theme"))?.Trim('\'') is not { Length: > 0 } theme) return;
        _themes = new[] { theme }.Concat(_themes).Distinct().ToArray();
        _icons.Clear();
    }

    /// <summary>The icon of an app, or null when it can't be found.</summary>
    /// <param name="pathHint">The slot's launcher file, for apps that aren't installed the usual way.</param>
    public IImage? Get(string bundleId, string? pathHint = null)
    {
        if (_icons.TryGetValue(bundleId, out var cached)) return cached;
        var entry = DesktopEntries.Find(bundleId) ?? (pathHint is not null && pathHint.EndsWith(".desktop", StringComparison.Ordinal) ? DesktopEntries.Parse(pathHint, bundleId) : null);
        var name = entry?.Icon ?? bundleId;
        return _icons[bundleId] = name.Length > 0 && FindFile(name, _themes, DesktopEntries.DataDirectories) is { } file ? Load(file) : null;
    }

    /// <summary>Icon for a picker row (an installed or running app).</summary>
    public IImage? Get(InstalledApp app) => Get(app.BundleId, app.LaunchPath);

    /// <summary>Loads every app icon a ring uses, so opening the ring never waits on the disk.</summary>
    public void Prefetch(Ring ring)
    {
        foreach (var slot in ring.Slots)
        {
            if (slot.Action is AppAction app) Get(app.Target.BundleId, app.Target.Path);
            if (slot.Action is FolderAction folder) Prefetch(folder.Ring);
            if (slot.Icon is AppIcon icon) Get(icon.BundleId);
        }
    }

    /// <summary>The file behind an <c>Icon=</c> name: a path, or a name in an icon theme.</summary>
    internal static string? FindFile(string name, IEnumerable<string> themes, IReadOnlyList<string> dataFolders)
    {
        if (name.StartsWith('/')) return File.Exists(name) ? name : null;
        foreach (var theme in themes)
        {
            foreach (var root in dataFolders.Select(d => Path.Combine(d, "icons", theme)).Where(Directory.Exists))
            {
                foreach (var size in Sizes)
                {
                    // Most themes use 48x48/apps; KDE's Breeze uses apps/48; "@2x" holds double-size pictures.
                    foreach (var folder in new[] { $"{size}x{size}@2x/apps", $"{size}x{size}/apps", $"apps/{size}", $"{size}/apps" })
                    {
                        foreach (var extension in new[] { "png", "svg" })
                        {
                            var file = Path.Combine(root, folder, $"{name}.{extension}");
                            if (File.Exists(file)) return file;
                        }
                    }
                }
                foreach (var folder in new[] { "scalable/apps", "apps/scalable" })
                {
                    var file = Path.Combine(root, folder, $"{name}.svg");
                    if (File.Exists(file)) return file;
                }
            }
        }
        return dataFolders.SelectMany(d => new[] { $"{name}.png", $"{name}.svg", name }.Select(f => Path.Combine(d, "pixmaps", f)))
            .FirstOrDefault(f => File.Exists(f) && Path.GetExtension(f) is ".png" or ".svg");
    }

    private static IImage? Load(string file)
    {
        try
        {
            if (Path.GetExtension(file) == ".svg") return SvgIcon.Load(file, 128);
            using var stream = File.OpenRead(file);
            return Bitmap.DecodeToWidth(stream, 128);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            return null;
        }
    }
}
