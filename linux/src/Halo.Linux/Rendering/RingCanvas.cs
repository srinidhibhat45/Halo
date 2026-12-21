using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Halo.App.Interop;
using Halo.Core;
using Halo.Core.Interaction;

namespace Halo.App.Rendering;

/// <summary>
/// Draws a <see cref="RingViewModel"/> with the Classic or Glass painter and animates it: while any
/// spring is moving it asks for every animation frame, then stops so an idle ring costs nothing.
/// Used by the live overlay and by the ring editor.
/// </summary>
internal sealed class RingCanvas : Control
{
    private readonly RingAnimator _animator = new();
    private readonly SlotArtwork _art;
    private RingViewModel? _model;
    private RingPalette _palette = new(RingColor.FromPreset(RingColorPreset.Blue), dark: false);
    private bool _ticking;
    private TimeSpan _lastFrame;

    public RingCanvas(SlotArtwork art)
    {
        _art = art;
        Focusable = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        AutomationProperties.SetName(this, "Halo ring");
    }

    public RingViewModel? Model
    {
        get => _model;
        set
        {
            if (_model is not null) _model.Changed -= Refresh;
            _model = value;
            if (_model is not null) _model.Changed += Refresh;
            Refresh();
        }
    }

    /// <summary>What a point in this element is over, for clicks in the editor.</summary>
    public HitTarget HitTest(Point point) => _model is null
        ? HitTarget.None
        : _model.Layout.HitTest(point.X - Bounds.Width / 2, point.Y - Bounds.Height / 2, holding: false, current: _model.Highlighted);

    /// <summary>Re-reads the model (call after changing it) and animates toward the new state.</summary>
    public void Refresh()
    {
        if (_model is null) return;
        _palette = new RingPalette(_model.Accent, SystemAppearance.IsDark);
        _animator.Sync(_model, HaloClock.Now, SystemAppearance.AnimationsEnabled);
        StartTicking();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // Makes the whole square take the pointer, not just what is painted.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_model is null || Bounds.Width <= 0) return;
        var drawing = new RingDrawing(context);
        var paint = new PaintContext(_model, _animator, _art, _palette, Bounds.Size);
        if (_model.Theme == RingTheme.Glass) GlassPainter.Paint(drawing, paint);
        else ClassicPainter.Paint(drawing, paint);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ticking = false;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _ticking = false;
    }

    private void StartTicking()
    {
        if (_ticking || TopLevel.GetTopLevel(this) is not { } window) return;
        _ticking = true;
        _lastFrame = TimeSpan.Zero;
        window.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan time)
    {
        if (!_ticking || TopLevel.GetTopLevel(this) is not { } window) return;
        var dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((time - _lastFrame).TotalSeconds, 0, 0.05);
        _lastFrame = time;
        var moving = _animator.Step(dt, HaloClock.Now);
        InvalidateVisual();
        if (moving) window.RequestAnimationFrame(OnFrame);
        else _ticking = false;
    }
}
