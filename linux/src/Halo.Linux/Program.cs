using Avalonia;
using Avalonia.Media;
using Halo.App.Apps;
using Halo.App.Interop;
using Halo.App.Platform;
using Halo.Core;

namespace Halo.App;

internal static class Program
{
    private const string Help = """
        Halo: a ring of actions around your pointer.

          halo                start Halo, or open its settings when it is running
          halo --toggle       open the ring (or run the highlighted action, or close it)
          halo --background   start without opening the settings
          halo --quit         quit the running copy
          halo --version      print the version

        Rings and settings are saved in ~/.config/halo.
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--help") || args.Contains("-h"))
        {
            Console.WriteLine(Help);
            return 0;
        }
        if (args.Contains("--version"))
        {
            Console.WriteLine($"Halo {UpdateService.CurrentVersion}");
            return 0;
        }

        Host.Platform = HostPlatform.Linux;   // before anything reads the catalog or the default rings
        var toggle = args.Contains("--toggle");
        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            // Already running: pass the request on, then leave.
            return SingleInstance.Send(toggle ? SingleInstance.Toggle : args.Contains("--quit") ? SingleInstance.Quit : SingleInstance.Settings) ? 0 : 1;
        }
        if (args.Contains("--quit")) return 0;
        if (!XConnection.Open())
        {
            Console.Error.WriteLine("Halo needs a graphical session. On Wayland it uses Xwayland, which this desktop doesn't seem to have (package xwayland).");
            return 1;
        }
        Host.TextEditor = TextEditor();

        // --self-test <folder>: start normally, check the first-run essentials, save a report, quit.
        var selfTest = Array.IndexOf(args, "--self-test") is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        HaloApplication.Start = new StartOptions(instance, InBackground: toggle || args.Contains(StartAtLogin.BackgroundArgument), OpenRing: toggle, selfTest);
        var builder = AppBuilder.Configure<HaloApplication>().UsePlatformDetect().LogToTrace();
        if (DesktopFont.FindAsync().GetAwaiter().GetResult() is { } font) builder = builder.With(new FontManagerOptions { DefaultFamilyName = font });
        return builder.StartWithClassicDesktopLifetime(args);
    }

    /// <summary>The first of the usual desktop text editors that is installed, for the default ring.</summary>
    private static AppTarget? TextEditor() =>
        new[] { "org.gnome.TextEditor", "org.gnome.gedit", "gedit", "org.kde.kate", "org.kde.kwrite", "org.xfce.mousepad", "mousepad", "xed", "pluma" }
            .Select(DesktopEntries.Find).OfType<DesktopEntry>().Select(e => new AppTarget(e.Id, e.Name, e.Path)).FirstOrDefault();
}

/// <summary>How this copy of Halo was started.</summary>
/// <param name="OpenRing">Open the ring right away (a desktop shortcut ran <c>halo --toggle</c> while Halo wasn't running).</param>
internal sealed record StartOptions(SingleInstance Instance, bool InBackground, bool OpenRing, string? SelfTestFolder);
