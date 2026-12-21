namespace Halo.App.Platform;

/// <summary>Which kind of desktop session Halo is running in.</summary>
internal static class Session
{
    private static readonly string Desktops = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").ToUpperInvariant();

    /// <summary>
    /// A Wayland session (Ubuntu's default). There an app can't grab keys, see other apps' windows
    /// or press keys by itself, so those go through the desktop (see <c>linux/README.md</c>).
    /// </summary>
    public static bool IsWayland { get; } =
        string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase)
        || (!string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "x11", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")));

    public static bool IsGnome { get; } = Desktops.Contains("GNOME", StringComparison.Ordinal) || Desktops.Contains("UNITY", StringComparison.Ordinal);
    public static bool IsKde { get; } = Desktops.Contains("KDE", StringComparison.Ordinal);
    public static bool IsXfce { get; } = Desktops.Contains("XFCE", StringComparison.Ordinal);

    /// <summary>"Wayland" or "X11", for messages.</summary>
    public static string Kind => IsWayland ? "Wayland" : "X11";

    /// <summary>Where sockets and locks live while the user is signed in.</summary>
    public static string RuntimeDirectory { get; } =
        Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } dir && Directory.Exists(dir) ? dir : PrivateTemp();

    /// <summary>Where Halo keeps things that aren't settings (<c>~/.local/state/halo</c>).</summary>
    public static string StateDirectory { get; } = Path.Combine(
        Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } state ? state
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state"), "halo");

    /// <summary>Without a runtime directory: a folder in /tmp only this user can open.</summary>
    private static string PrivateTemp()
    {
        var path = Path.Combine(Path.GetTempPath(), $"halo-{Environment.UserName}");
        Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }
}
