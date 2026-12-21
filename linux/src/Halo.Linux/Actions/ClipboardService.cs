using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Halo.App.Interop;
using Halo.Core;

namespace Halo.App.Actions;

/// <summary>
/// The clipboard, for snippets, prompts and screenshots. Call on the UI thread. On Linux the
/// copying app hands out what it copied, so Halo keeps serving it for as long as it runs.
/// </summary>
internal static class ClipboardService
{
    /// <summary>The window that owns what Halo copies; set at start-up.</summary>
    public static TopLevel? Owner { get; set; }

    private static IClipboard? Clipboard => Owner?.Clipboard;

    public static async Task<string> GetTextAsync() => Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() ?? "" : "";

    public static Task SetTextAsync(string text) => Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    public static Task SetImageAsync(Bitmap image) => Clipboard?.SetBitmapAsync(image) ?? Task.CompletedTask;

    /// <summary>
    /// Pastes text into the app in front (Ctrl+V, with Shift in a terminal), then puts back the text
    /// that was on the clipboard. When it held something else (a picture, files), which Halo couldn't
    /// put back, or the app has no paste shortcut, the text is typed instead. False when this desktop doesn't let Halo press keys.
    /// </summary>
    public static async Task<bool> PasteAsync(string text, ActionContext context)
    {
        await context.ReleaseTriggerModifiersAsync();
        if (Clipboard is not { } clipboard || WindowTools.PastesWithTheMouse(context.FrontApp)) return await KeySender.TypeAsync(text);
        var before = await clipboard.TryGetTextAsync();
        if (before is null && (await clipboard.GetDataFormatsAsync()).Count > 0) return await KeySender.TypeAsync(text);

        await clipboard.SetTextAsync(text);
        var modifiers = WindowTools.IsTerminal(context.FrontApp) ? Modifiers.Control | Modifiers.Shift : Modifiers.Control;
        var pasted = await KeySender.SendAsync(VirtualKeys.V, modifiers);
        // Apps ask for the text some time after Ctrl+V; give them a moment.
        await Task.Delay(350);
        if (before is not null) await clipboard.SetTextAsync(before);
        else await clipboard.ClearAsync();
        return pasted;
    }
}
