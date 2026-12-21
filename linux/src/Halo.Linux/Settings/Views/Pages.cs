using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Halo.App.Rendering;
using Halo.App.Settings.ViewModels;
using Halo.Core;
using Halo.Core.Interaction;

namespace Halo.App.Settings.Views;

internal partial class GeneralPage : UserControl
{
    public GeneralPage() => InitializeComponent();
}

internal partial class AboutPage : UserControl
{
    public AboutPage() => InitializeComponent();
}

/// <summary>Appearance settings with a live preview drawn by the overlay's own renderer.</summary>
internal partial class AppearancePage : UserControl
{
    public AppearancePage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not AppearanceViewModel model) return;
            var side = model.Preview.Layout.Metrics.OuterRadius * 2 + 200;   // room for the highlighted slot's tooltip
            var canvas = new RingCanvas(model.Artwork) { Model = model.Preview, Width = side, Height = side };
            PreviewHost.Child = new Viewbox { Child = canvas, Stretch = Stretch.Uniform };
        };
    }
}

/// <summary>
/// The ring editor page: a live preview of the ring (the same renderer as the overlay, in editor
/// mode), the selected slot's inspector and a keyboard-friendly slot list.
/// </summary>
internal partial class RingPage : UserControl
{
    private RingCanvas? _canvas;
    private RingEditorViewModel? _model;

    public RingPage()
    {
        InitializeComponent();
        BackGlyph.Data = SlotArtwork.SymbolOutline("chevron.backward");
        UndoGlyph.Data = SlotArtwork.SymbolOutline("arrow.uturn.backward");
        RedoGlyph.Data = SlotArtwork.SymbolOutline("arrow.uturn.forward");
        DataContextChanged += (_, _) => Attach(DataContext as RingEditorViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Attach(DataContext as RingEditorViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Attach(null);
    }

    private void Attach(RingEditorViewModel? model)
    {
        if (ReferenceEquals(model, _model) && (_canvas is not null || model is null)) return;
        if (_model is not null)
        {
            _model.Preview.Changed -= Resize;
            _model.PropertyChanged -= OnModelChanged;
        }
        if (_canvas is not null) _canvas.Model = null;
        _model = model;
        CanvasHost.Child = null;
        _canvas = null;
        if (model is null) return;
        _canvas = new RingCanvas(model.Artwork) { Model = model.Preview };
        _canvas.PointerPressed += OnCanvasPressed;
        _canvas.PointerMoved += (_, e) => Hover(_canvas?.HitTest(e.GetPosition(_canvas)) is HitTarget.SlotHit hit ? hit.Index : null);
        _canvas.PointerExited += (_, _) => Hover(null);
        CanvasHost.Child = new Viewbox { Child = _canvas, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12) };
        model.Preview.Changed += Resize;
        model.PropertyChanged += OnModelChanged;
        Resize();
        OnModelChanged(null, new PropertyChangedEventArgs(null));
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => LabelHint.Opacity = _model?.CanEditLabel == true ? 0.72 : 0;

    /// <summary>Sizes the canvas to the ring (plus label room); the view box scales it down to fit.</summary>
    private void Resize()
    {
        if (_canvas is null || _model is null) return;
        var m = _model.Preview.Layout.Metrics;
        var side = (m.OuterRadius + (_model.Preview.LabelMode == LabelMode.Always ? 110 : 40) * m.Scale) * 2;
        // Width starts as NaN (unset), which never compares as different.
        if (double.IsNaN(_canvas.Width) || Math.Abs(_canvas.Width - side) > 0.5) _canvas.Width = _canvas.Height = side;
    }

    private void OnCanvasPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_canvas is null || _model is null || !e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed) return;
        switch (_canvas.HitTest(e.GetPosition(_canvas)))
        {
            case HitTarget.SlotHit hit when e.ClickCount >= 2 && _model.Slots[hit.Index].IsFolder:
                _model.EnterFolder(hit.Index);
                break;
            case HitTarget.SlotHit hit:
                _model.SelectedIndex = hit.Index;
                SlotList.Focus();
                break;
            case HitTarget.Hub when _model.IsInFolder:
                _model.BackCommand.Execute(null);
                break;
        }
    }

    private void Hover(int? slot)
    {
        if (_model is null || _model.Preview.Highlighted == slot) return;
        _model.Preview.Highlighted = slot;
        _model.Preview.NotifyChanged();
    }
}
