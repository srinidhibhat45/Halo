using System.Globalization;
using Avalonia.Media.Imaging;
using Halo.App.Interop;
using Halo.App.Overlay;
using Halo.App.Platform;
using Halo.Core;
using Tmds.DBus.Protocol;

namespace Halo.App.Actions;

/// <summary>
/// Screenshots. On X11 Halo takes window and screen shots itself; choosing an area, and everything on
/// Wayland, is done by the desktop's own screenshot tool through the portal.
/// </summary>
internal static class Screenshots
{
    public static async Task<ActionOutcome> RunAsync(ScreenshotOptions options, ActionContext context)
    {
        if (options.Mode == ScreenshotMode.Toolbar) return OpenTool();
        if (options.Mode is ScreenshotMode.Window or ScreenshotMode.FullScreen && !Session.IsWayland) return await CaptureAsync(options, context);

        // KDE's and Xfce's portals only offer the whole screen; their own tools do areas.
        if (options.Mode == ScreenshotMode.Area && !Session.IsGnome && AreaTool(options.ToClipboard) is { } tool && Commands.Start(tool[0], tool[1..])) return ActionOutcome.Done;

        if (await Portal.VersionAsync("Screenshot") == 0)
        {
            return AreaTool(options.ToClipboard) is { } fallback && Commands.Start(fallback[0], fallback[1..])
                ? ActionOutcome.Done
                : new ActionOutcome.Failed("No screenshot tool was found. Install your desktop's, or Flameshot.");
        }
        // "Interactive" shows the desktop's screenshot screen, where an area or window can be picked.
        var ask = new Dictionary<string, VariantValue> { ["interactive"] = options.Mode != ScreenshotMode.FullScreen };
        var answer = await Portal.AskAsync("Screenshot", "Screenshot", "sa{sv}", (ref MessageWriter w) => w.WriteString(""), ask, TimeSpan.FromMinutes(5));
        if (!answer.Accepted || answer.Text("uri") is not { } uri) return ActionOutcome.Done;   // the user cancelled
        var file = new Uri(uri).LocalPath;
        if (!options.ToClipboard) return new ActionOutcome.SuccessWithMessage($"Saved to {Path.GetFileName(Path.GetDirectoryName(file))}");
        using var image = new Bitmap(file);
        await ClipboardService.SetImageAsync(image);
        return new ActionOutcome.SuccessWithMessage("Screenshot copied");
    }

    private static async Task<ActionOutcome> CaptureAsync(ScreenshotOptions options, ActionContext context)
    {
        if (XConnection.Current is not { } x) return new ActionOutcome.Failed("The screen couldn't be captured.");
        var monitors = x.Monitors();
        var monitor = monitors.Where(m => m.Contains(context.Anchor.X, context.Anchor.Y)).DefaultIfEmpty(monitors[0]).First();
        var area = options.Mode == ScreenshotMode.Window && WindowTools.VisibleBounds(context.Window) is { } window ? OnScreen(window, monitors) : monitor;
        var image = ScreenCapture.Capture(area);
        if (image is null) return new ActionOutcome.Failed("The screen couldn't be captured.");
        if (options.ToClipboard)
        {
            await ClipboardService.SetImageAsync(image);   // served from memory while Halo runs, so not disposed
            return new ActionOutcome.SuccessWithMessage("Screenshot copied");
        }
        using (image)
        {
            // "DoNotVerify": the Pictures folder may not exist yet.
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify), "Screenshots");
            Directory.CreateDirectory(folder);
            image.Save(Path.Combine(folder, $"Screenshot {DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}.png"), PngBitmapEncoderOptions.Default);
        }
        return new ActionOutcome.SuccessWithMessage("Saved to Screenshots");
    }

    /// <summary>The part of a window that is on the desktop at all.</summary>
    private static PixelBounds OnScreen(PixelBounds window, IReadOnlyList<PixelBounds> monitors)
    {
        var left = Math.Max(window.Left, monitors.Min(m => m.Left));
        var top = Math.Max(window.Top, monitors.Min(m => m.Top));
        return new PixelBounds(left, top, Math.Min(window.Right, monitors.Max(m => m.Right)) - left, Math.Min(window.Bottom, monitors.Max(m => m.Bottom)) - top);
    }

    /// <summary>The first installed tool that lets you drag out an area.</summary>
    private static string[]? AreaTool(bool toClipboard) => new string[]?[]
    {
        Session.IsKde ? toClipboard ? ["spectacle", "-rbc"] : ["spectacle", "-r"] : null,
        Session.IsXfce ? toClipboard ? ["xfce4-screenshooter", "-rc"] : ["xfce4-screenshooter", "-r"] : null,
        ["flameshot", "gui"],
        toClipboard ? ["gnome-screenshot", "-ac"] : ["gnome-screenshot", "-a"],
        toClipboard ? ["spectacle", "-rbc"] : ["spectacle", "-r"],
        toClipboard ? ["xfce4-screenshooter", "-rc"] : ["xfce4-screenshooter", "-r"],
        toClipboard ? ["mate-screenshot", "-ac"] : ["mate-screenshot", "-a"],
    }.FirstOrDefault(tool => tool is not null && Commands.Exists(tool[0]));

    private static ActionOutcome OpenTool()
    {
        string[][] tools = [["gnome-screenshot", "-i"], ["spectacle"], ["xfce4-screenshooter"], ["flameshot", "gui"], ["mate-screenshot", "-i"]];
        if (tools.Any(t => Commands.Exists(t[0]) && Commands.Start(t[0], t[1..]))) return ActionOutcome.Done;
        // GNOME's is part of the desktop: opening its portal shows the same screen.
        if (!Session.IsGnome) return new ActionOutcome.Failed("No screenshot tool was found.");
        _ = Portal.AskAsync("Screenshot", "Screenshot", "sa{sv}", (ref MessageWriter w) => w.WriteString(""), new() { ["interactive"] = true }, TimeSpan.FromMinutes(5));
        return ActionOutcome.Done;
    }
}
