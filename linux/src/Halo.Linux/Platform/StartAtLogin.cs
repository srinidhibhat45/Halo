namespace Halo.App.Platform;

/// <summary>"Start when I sign in": a desktop file in <c>~/.config/autostart</c>, which every Linux desktop reads.</summary>
internal static class StartAtLogin
{
    /// <summary>Command-line flag Halo is started with at sign-in (no settings window).</summary>
    public const string BackgroundArgument = "--background";

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "autostart", "halo.desktop");

    public static bool IsEnabled => File.Exists(FilePath);

    public static void Set(bool enabled)
    {
        if (!enabled)
        {
            File.Delete(FilePath);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, $"""
            [Desktop Entry]
            Type=Application
            Name=Halo
            Comment=A ring of actions around your pointer
            Exec="{Executable}" {BackgroundArgument}
            Icon=halo
            X-GNOME-Autostart-enabled=true

            """);
    }

    /// <summary>How to start Halo again: the installed command when this is it, else the running file.</summary>
    public static string Executable
    {
        get
        {
            var running = Environment.ProcessPath ?? "halo";
            const string installed = "/usr/bin/halo";
            return File.Exists(installed) && File.ResolveLinkTarget(installed, returnFinalTarget: true)?.FullName == running ? installed : running;
        }
    }
}
