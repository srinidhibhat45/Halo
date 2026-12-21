using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Halo.App.Apps;
using Halo.App.Overlay;
using Halo.App.Rendering;
using Halo.App.Settings.Dialogs;
using Halo.App.Settings.ViewModels;
using Halo.App.Trigger;
using Halo.Core;
using Halo.Core.Catalog;
using Halo.Core.Editing;
using Halo.Core.Storage;

namespace Halo.App.Settings;

/// <summary>
/// The settings window's <see cref="IEditorServices"/>: dialogs owned by the settings window, and
/// the "setup" step for templates that need details (an app, a URL, keys, a script…).
/// </summary>
internal sealed class EditorServices(
    Func<Window?> owner, SlotArtwork artwork, AppIconCache icons, InstalledApps apps, TriggerHook hook, OverlayController overlay) : IEditorServices
{
    private static readonly FilePickerFileType ConfigFiles = new("Halo configuration") { Patterns = [$"*.{ConfigFile.ExportExtension}", "*.json"] };

    public SlotArtwork Artwork => artwork;
    public AppIconCache Icons => icons;

    public async Task<(HaloAction Action, string? Title)?> ChooseActionAsync()
    {
        var picker = new PickerViewModel("Choose an Action", PickerViewModel.Templates());
        AddApps(picker, "Open an App");
        if (await PickAsync(picker) is not { } chosen) return null;
        return chosen.Payload switch
        {
            InstalledApp app => (new AppAction(app.ToTarget()), null),
            ActionTemplate { NeedsSetup: true } template => await SetUpAsync(template) is { } action ? (action, null) : null,
            ActionTemplate template => (template.Action, null),
            _ => null,
        };
    }

    public async Task<InstalledApp?> ChooseAppAsync(string title)
    {
        var picker = new PickerViewModel(title, []);
        AddApps(picker, "Apps");
        return (await PickAsync(picker))?.Payload as InstalledApp;
    }

    public async Task<bool> ConfirmAsync(string title, string message) => owner() is { } window && await new MessageWindow(title, message, canCancel: true).ShowDialog<bool>(window);

    public async Task TellAsync(string title, string message)
    {
        if (owner() is { } window) await new MessageWindow(title, message, canCancel: false).ShowDialog<bool>(window);
    }

    public async Task<byte[]?> OpenConfigAsync()
    {
        if (owner() is not { } window) return null;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import Halo Configuration", FileTypeFilter = [ConfigFiles, FilePickerFileTypes.All] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return null;
        try
        {
            return await File.ReadAllBytesAsync(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await TellAsync("Import failed", e.Message);
            return null;
        }
    }

    public async Task SaveConfigAsync(byte[] data)
    {
        if (owner() is not { } window) return;
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Halo Configuration",
            SuggestedFileName = $"Halo.{ConfigFile.ExportExtension}",
            DefaultExtension = ConfigFile.ExportExtension,
            FileTypeChoices = [ConfigFiles],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            await File.WriteAllBytesAsync(path, data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await TellAsync("Export failed", e.Message);
        }
    }

    public void TryRing(RingTarget target) => overlay.TryRing(target);

    private async Task<PickerItem?> PickAsync(PickerViewModel picker) => owner() is { } window ? await new PickerWindow(picker).ShowDialog<PickerItem?>(window) : null;

    /// <summary>Running apps first, then every launcher (added when the background scan finishes).</summary>
    private async void AddApps(PickerViewModel picker, string group)
    {
        var running = InstalledApps.Running();
        picker.AddItems(PickerViewModel.Apps(running, icons, $"{group}: running"));
        var known = new HashSet<string>(running.Select(a => a.BundleId), StringComparer.OrdinalIgnoreCase);
        var installed = await apps.LoadAsync();
        picker.AddItems(PickerViewModel.Apps(installed.Where(a => !known.Contains(a.BundleId)), icons, group));
    }

    /// <summary>Asks for what a template needs; null when the user cancels.</summary>
    private async Task<HaloAction?> SetUpAsync(ActionTemplate template)
    {
        switch (template.Action)
        {
            case AppAction app:
                return await ChooseAppAsync(template.Title) is { } chosen ? new AppAction(chosen.ToTarget(app.Target.Behavior)) : null;
            case AppShortcutAction:
                if (await ChooseAppAsync("Send a Shortcut to…") is not { } target) return null;
                if (await RecordAsync("App Shortcut", $"Press the shortcut to send to {target.Name}.") is not { } combo) return null;
                var title = await PromptAsync("App Shortcut", $"What does {combo.DisplayString} do in {target.Name}? (shown on the ring)", "", multiline: false) ?? "";
                return new AppShortcutAction(new AppShortcut(target.BundleId, target.Name, title, combo));
            case UrlAction url:
                return await PromptAsync(template.Title, "Web address or app link:", url.Link.Url, multiline: false) is { } address ? new UrlAction(new WebLink(address.Trim())) : null;
            case FileAction:
                return await ChoosePathAsync() is { } path ? new FileAction(new FileTarget(path)) : null;
            case KeystrokeAction:
                return await RecordAsync(template.Title, "Press the keys to send to the app in front.") is { } keys ? new KeystrokeAction(keys) : null;
            case TextAction:
                return await PromptAsync(template.Title, "Text to paste. You can use {date}, {time}, {clipboard} and {selection}.", "", multiline: true) is { } text
                    ? new TextAction(new TextSnippet(text)) : null;
            case ShellAction shell:
                return await PromptAsync(template.Title, "Shell script (runs in the background, stops after 30 seconds):", shell.Script.Source, multiline: true) is { } source
                    ? new ShellAction(shell.Script with { Source = source }) : null;
            case AiPromptAction ai:
                if (await ChooseServiceAsync() is not { } service) return null;
                return await PromptAsync(template.Title, "Prompt. {selection} is replaced by the selected text.", ai.Prompt.Template, multiline: true) is { } prompt
                    ? new AiPromptAction(new AiPrompt(service, prompt)) : null;
            default:
                await TellAsync("Halo", $"{template.Title} can't be set up here yet. Rings with one, made on a Mac and imported, do work.");
                return null;
        }
    }

    private async Task<string?> PromptAsync(string title, string message, string initial, bool multiline) =>
        owner() is { } window ? await new PromptWindow(title, message, initial, multiline).ShowDialog<string?>(window) : null;

    private async Task<KeyCombo?> RecordAsync(string title, string message) =>
        owner() is { } window ? await new ShortcutWindow(hook, title, message).ShowDialog<KeyCombo?>(window) : null;

    private async Task<string?> ChoosePathAsync()
    {
        var kinds = new PickerViewModel("Open File or Folder",
        [
            new PickerItem("A file…", "Opens with its default app", "Choose", PickerViewModel.Glyph("doc"), null, null, "file", []),
            new PickerItem("A folder…", "Opens in your file manager", "Choose", PickerViewModel.Glyph("folder"), null, null, "folder", []),
        ]);
        var kind = (await PickAsync(kinds))?.Payload;
        if (owner() is not { } window) return null;
        IReadOnlyList<IStorageItem> items = kind switch
        {
            "file" => await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose a File" }),
            "folder" => await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a Folder" }),
            _ => [],
        };
        return items.Count > 0 ? items[0].TryGetLocalPath() : null;
    }

    private async Task<AiService?> ChooseServiceAsync()
    {
        var services = new PickerViewModel("Choose an AI",
            Enum.GetValues<AiService>().Where(s => s != AiService.Custom).Select(s => new PickerItem(
                s.DisplayName(), s.UrlTemplate() is null ? "Copies the prompt and opens the site" : "Opens with the prompt filled in",
                "Services", PickerViewModel.Glyph("sparkles"), null, null, s, [])));
        return (await PickAsync(services))?.Payload is AiService service ? service : null;
    }
}
