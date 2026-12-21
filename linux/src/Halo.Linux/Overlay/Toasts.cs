using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Halo.App.Actions;
using Halo.App.Interop;
using Halo.App.Rendering;
using Halo.Core;
using Halo.Core.Catalog;

namespace Halo.App.Overlay;

/// <summary>
/// Small pill-shaped notices near the ring: a brief confirmation after actions with no visible
/// effect, a message ("Saved to Screenshots"), or why something failed. Never activates, never
/// takes clicks.
/// </summary>
internal sealed class ToastPresenter
{
    private readonly Window _window;
    private readonly Avalonia.Controls.Shapes.Path _glyph = new() { Width = 18, Height = 18, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBlock _text = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
    private readonly Border _card;
    private readonly DispatcherTimer _timer = new();

    public ToastPresenter()
    {
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        _card = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(16, 9, 18, 9),
            Margin = new Thickness(16),
            BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 3 14 0 #38000000"),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _glyph, _text } },
        };
        _window = new Window
        {
            Title = "Halo",
            WindowDecorations = WindowDecorations.None,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            Content = _card,
        };
        OverlayWindow.BypassWindowManager(_window);
        _timer.Tick += (_, _) => Hide();
    }

    /// <summary>The last message shown (the self-test reads it).</summary>
    public string? LastMessage { get; private set; }

    /// <summary>Shows what an action's outcome warrants (nothing for plain success).</summary>
    public void Present(ActionOutcome outcome, Slot slot, (int X, int Y) anchor, bool showConfirmations)
    {
        switch (outcome)
        {
            case ActionOutcome.Failed failed:
                Show("exclamationmark.triangle", failed.Message, anchor, TimeSpan.FromSeconds(3.5));
                break;
            case ActionOutcome.SuccessWithMessage message:
                Show(SymbolOf(slot), message.Message, anchor, TimeSpan.FromSeconds(1.6));
                break;
            case ActionOutcome.Success { Confirm: true } when showConfirmations:
                Show(SymbolOf(slot), slot.DisplayTitle(), anchor, TimeSpan.FromSeconds(0.9));
                break;
        }
    }

    public unsafe void Show(string symbol, string message, (int X, int Y) anchor, TimeSpan duration)
    {
        LastMessage = message;
        var dark = SystemAppearance.IsDark;
        _card.Background = RingPalette.Brush(dark ? Color.FromArgb(240, 44, 44, 46) : Color.FromArgb(245, 249, 249, 249));
        _card.BorderBrush = RingPalette.Brush(dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(25, 0, 0, 0));
        var foreground = RingPalette.Brush(dark ? Colors.White : Color.FromRgb(0x1A, 0x1A, 0x1A));
        _glyph.Fill = foreground;
        _glyph.Data = SlotArtwork.SymbolOutline(symbol);
        _text.Foreground = foreground;
        _text.Text = message;

        if (!_window.IsVisible) _window.Show();
        _window.UpdateLayout();
        // Just below the ring's centre, kept on its monitor.
        var scale = _window.RenderScaling;
        var (width, height) = ((int)Math.Ceiling(_window.Bounds.Width * scale), (int)Math.Ceiling(_window.Bounds.Height * scale));
        if (XConnection.Current is { } x)
        {
            var monitors = x.Monitors();
            var monitor = monitors.Where(m => m.Contains(anchor.X, anchor.Y)).DefaultIfEmpty(monitors[0]).First();
            var left = Math.Clamp(anchor.X - width / 2, monitor.Left, Math.Max(monitor.Left, monitor.Right - width));
            var top = Math.Clamp(anchor.Y + (int)(70 * scale), monitor.Top, Math.Max(monitor.Top, monitor.Bottom - height));
            _window.Position = new PixelPoint(left, top);
            if (_window.TryGetPlatformHandle()?.Handle is { } handle)
            {
                x.With(d =>
                {
                    // No input area at all: clicks go to whatever is below.
                    Xlib.XShapeCombineRectangles(d, handle, 2, 0, 0, null, 0, 0, 0);
                    _ = Xlib.XRaiseWindow(d, handle);
                });
            }
        }
        _timer.Stop();
        _timer.Interval = duration;
        _timer.Start();
    }

    public void Hide()
    {
        _timer.Stop();
        _window.Hide();
    }

    private static string SymbolOf(Slot slot) => slot.DisplayIcon() is SymbolIcon s ? s.Name : slot.Action?.DefaultSymbol() ?? "checkmark.seal";
}
