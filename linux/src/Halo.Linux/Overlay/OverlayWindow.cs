using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Halo.App.Interop;
using Halo.App.Rendering;

namespace Halo.App.Overlay;

/// <summary>
/// The transparent window the ring is drawn in. It covers every monitor while the ring is open, so a
/// click anywhere is Halo's to judge, and bypasses the window manager ("override redirect"), so it
/// never takes focus: the app in front stays in front.
/// </summary>
/// <remarks>
/// Covering the screen is also how Halo learns where the pointer is on Wayland, which tells an app
/// only about the pointer over its own windows.
/// </remarks>
internal sealed class OverlayWindow : Window
{
    private readonly Canvas _surface = new();
    private readonly RingCanvas _ring;
    private TaskCompletionSource? _pointerSeen;

    public OverlayWindow(RingCanvas ring)
    {
        _ring = ring;
        Title = "Halo ring";
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        // Nearly invisible, so the whole surface counts as drawn and takes the pointer.
        _surface.Background = RingPalette.Brush(Color.FromArgb(1, 0, 0, 0));
        _surface.Children.Add(ring);
        Content = _surface;
        PointerEntered += (_, _) => _pointerSeen?.TrySetResult();
        PointerMoved += (_, _) => _pointerSeen?.TrySetResult();
        BypassWindowManager(this);
    }

    /// <summary>The part of the desktop the window covers, in physical pixels.</summary>
    public PixelBounds Area { get; private set; }

    /// <summary>Physical pixels per drawing unit.</summary>
    public double PixelScale => RenderScaling;

    /// <summary>Takes a window out of the window manager's hands. Call before it is first shown.</summary>
    public static void BypassWindowManager(Window window)
    {
        if (window.TryGetPlatformHandle()?.Handle is not { } handle || handle == 0) return;
        XConnection.Current?.With(d =>
        {
            var attributes = new Xlib.XSetWindowAttributes { override_redirect = 1 };
            _ = Xlib.XChangeWindowAttributes(d, handle, Xlib.CWOverrideRedirect, ref attributes);
        });
    }

    /// <summary>Creates everything once off screen, so the first real show is instant.</summary>
    public void Prewarm()
    {
        Cover(new PixelBounds(-200, -200, 16, 16));
        Hide();
    }

    /// <summary>Shows the window over a rectangle without activating it.</summary>
    public void Cover(PixelBounds area)
    {
        Area = area;
        Position = new PixelPoint(area.Left, area.Top);
        Width = area.Width / PixelScale;
        Height = area.Height / PixelScale;
        if (!IsVisible) Show();
        if (TryGetPlatformHandle()?.Handle is not { } handle) return;
        XConnection.Current?.With(d =>
        {
            _ = Xlib.XMoveResizeWindow(d, handle, area.Left, area.Top, (uint)area.Width, (uint)area.Height);
            _ = Xlib.XRaiseWindow(d, handle);
        });
    }

    /// <summary>Centres the ring's square canvas on a physical pixel.</summary>
    public void PlaceRing(int x, int y, double side)
    {
        _ring.Width = _ring.Height = side;
        Canvas.SetLeft(_ring, (x - Area.Left) / PixelScale - side / 2);
        Canvas.SetTop(_ring, (y - Area.Top) / PixelScale - side / 2);
    }

    /// <summary>Waits until the desktop says where the pointer is (it does as soon as the window is under it).</summary>
    public async Task WaitForPointerAsync(TimeSpan timeout)
    {
        _pointerSeen = new TaskCompletionSource();
        await Task.WhenAny(_pointerSeen.Task, Task.Delay(timeout));
        _pointerSeen = null;
    }
}
