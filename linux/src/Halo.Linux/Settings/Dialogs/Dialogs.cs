using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Halo.App.Settings.ViewModels;
using Halo.App.Trigger;
using Halo.Core;

namespace Halo.App.Settings.Dialogs;

/// <summary>A searchable, grouped list dialog over a <see cref="PickerViewModel"/>; returns the chosen row, or null.</summary>
internal partial class PickerWindow : Window
{
    private readonly PickerViewModel _model;

    public PickerWindow(PickerViewModel model)
    {
        _model = model;
        InitializeComponent();
        DataContext = model;
        ChooseButton.Click += (_, _) => Choose();
        CancelButton.Click += (_, _) => Close(null);
        List.DoubleTapped += (_, _) => Choose();
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => SearchBox.Focus();
    }

    private void Choose()
    {
        if (_model.Selected is { IsEnabled: true } chosen) Close(chosen);
    }

    /// <summary>Arrow keys in the search box move through the list.</summary>
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        var enabled = _model.Items.Where(i => i.IsEnabled).ToList();
        if (enabled.Count == 0 || e.Key is not (Key.Down or Key.Up)) return;
        var index = _model.Selected is { } current ? enabled.IndexOf(current) : -1;
        _model.Selected = enabled[e.Key == Key.Down ? Math.Min(index + 1, enabled.Count - 1) : Math.Max(index - 1, 0)];
        List.ScrollIntoView(_model.Selected);
        e.Handled = true;
    }
}

/// <summary>Base for the small dialogs: a message, something below it, and buttons at the right.</summary>
internal abstract class SmallDialog : Window
{
    protected SmallDialog(string title, string message, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Body = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) } } };
        Buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        Content = Body;
    }

    protected StackPanel Body { get; }
    protected StackPanel Buttons { get; }

    protected Button AddButton(string text, Action onClick, bool isAccent = false, bool isDefault = false, bool isCancel = false)
    {
        var button = new Button { Content = text, MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = isDefault, IsCancel = isCancel };
        if (isAccent) button.Classes.Add("accent");
        button.Click += (_, _) => onClick();
        Buttons.Children.Add(button);
        return button;
    }
}

/// <summary>A message to acknowledge, or a yes/no question.</summary>
internal sealed class MessageWindow : SmallDialog
{
    public MessageWindow(string title, string message, bool canCancel) : base(title, message, 440)
    {
        AddButton("OK", () => Close(true), isAccent: true, isDefault: !canCancel);
        if (canCancel) AddButton("Cancel", () => Close(false), isDefault: true, isCancel: true);
        Body.Children.Add(Buttons);
    }
}

/// <summary>Asks for a line (or block) of text: a web address, a snippet, a script, a prompt. Null when cancelled or left empty.</summary>
internal sealed class PromptWindow : SmallDialog
{
    public PromptWindow(string title, string message, string initial, bool multiline) : base(title, message, 520)
    {
        var input = new TextBox { Text = initial, MinHeight = 32 };
        AutomationProperties.SetName(input, message);
        if (multiline)
        {
            input.AcceptsReturn = true;
            input.AcceptsTab = true;
            input.TextWrapping = TextWrapping.Wrap;
            input.MinHeight = 140;
            input.MaxHeight = 400;
            input.FontFamily = new FontFamily("Ubuntu Sans Mono, Ubuntu Mono, DejaVu Sans Mono, monospace");
        }
        Body.Children.Add(input);
        AddButton("OK", () => Close(string.IsNullOrWhiteSpace(input.Text) ? null : input.Text), isAccent: true, isDefault: !multiline);
        AddButton("Cancel", () => Close(null), isCancel: true);
        Body.Children.Add(Buttons);
        Opened += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
    }
}

/// <summary>
/// Records a key combination for a keystroke or app-shortcut action, read through Halo's keyboard
/// grab so shortcuts of the desktop can be recorded too (on X11). Escape cancels.
/// </summary>
internal sealed class ShortcutWindow : SmallDialog
{
    private const string Waiting = "Press the keys…";
    private readonly TriggerHook _hook;
    private readonly TextBlock _text = new() { Text = Waiting, FontSize = 20, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _use, _again;
    private KeyCombo? _combo;

    public ShortcutWindow(TriggerHook hook, string title, string message) : base(title, message, 460)
    {
        _hook = hook;
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Assertive);
        Body.Children.Add(new Border { BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, CornerRadius = new CornerRadius(6), Padding = new Thickness(12), Child = _text });
        _again = AddButton("Record Again", RecordAgain);
        _use = AddButton("Use Shortcut", () => Close(_combo), isAccent: true, isDefault: true);
        AddButton("Cancel", () => Close(null));
        _again.IsEnabled = _use.IsEnabled = false;
        Body.Children.Add(Buttons);
        Closed += (_, _) => _hook.EndRecording();
        Deactivated += (_, _) => _hook.EndRecording();
        Activated += (_, _) =>
        {
            if (_combo is null) _hook.BeginRecording(OnKey);
        };
    }

    private void OnKey(RecordedKey key)
    {
        if (key.Vk == 0)
        {
            if (_combo is null) _text.Text = key.Modifiers == Modifiers.None ? Waiting : string.Join("+", key.Modifiers.KeyNames()) + "+…";
            return;
        }
        if (key.Vk == VirtualKeys.Escape && key.Modifiers == Modifiers.None)
        {
            Close(null);
            return;
        }
        _combo = new KeyCombo(key.Vk, key.Modifiers, KeyLabels.Label(key.Vk));
        _text.Text = _combo.DisplayString;
        // Stop recording so Enter, Tab and the buttons work again.
        _hook.EndRecording();
        _use.IsEnabled = _again.IsEnabled = true;
        _use.Focus();
    }

    private void RecordAgain()
    {
        _combo = null;
        _text.Text = Waiting;
        _use.IsEnabled = _again.IsEnabled = false;
        _hook.BeginRecording(OnKey);
    }
}
