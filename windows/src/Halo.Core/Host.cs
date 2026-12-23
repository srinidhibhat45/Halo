namespace Halo.Core;

/// <summary>The desktop the shared library is running for.</summary>
public enum HostPlatform
{
    Windows,
    Linux,
}

/// <summary>
/// Which desktop's names and defaults the shared library uses ("Task View" or "Activities",
/// PowerShell or shell scripts…). Windows unless an app says otherwise; the Linux app sets it
/// first thing at start-up, before anything reads the catalog or the default rings.
/// </summary>
public static class Host
{
    public static HostPlatform Platform { get; set; } = HostPlatform.Windows;

    /// <summary>The app's name in its own text. The Microsoft Store edition has another one.</summary>
    public static string AppName { get; set; } = "Halo";

    public static bool IsLinux => Platform == HostPlatform.Linux;

    /// <summary>Linux: the desktop's text editor, for the default ring's "New Note" (null when none was found).</summary>
    public static AppTarget? TextEditor { get; set; }

    /// <summary>Picks the wording for the current desktop.</summary>
    internal static string Pick(string windows, string linux) => IsLinux ? linux : windows;
}
