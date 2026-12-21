using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Halo.App.Interop;
using Halo.App.Platform;
using Halo.Core;
using Halo.Core.Catalog;

namespace Halo.App.Actions;

/// <summary>URLs, files, scripts, text snippets and AI prompts.</summary>
internal static class ContentActions
{
    private static readonly TimeSpan ScriptTimeout = TimeSpan.FromSeconds(30);
    private const string NoOpener = "xdg-open isn't installed (package xdg-utils), so Halo can't open links and files.";

    public static ActionOutcome OpenUrl(WebLink link)
    {
        if (string.IsNullOrWhiteSpace(link.Url) || link.Url == "https://") return new ActionOutcome.Failed("Enter a web address for this slot.");
        // Only things with a scheme: "example.com" gets https, and nothing is taken for an option.
        var url = link.Url.Contains(':', StringComparison.Ordinal) ? link.Url : $"https://{link.Url}";
        if (url.StartsWith('-')) return new ActionOutcome.Failed($"{link.Url} isn't a web address.");
        if (!string.IsNullOrWhiteSpace(link.OpenWithBundleId) && Commands.Start(link.OpenWithBundleId, url)) return ActionOutcome.Done;
        return Commands.Start("xdg-open", url) ? ActionOutcome.Done : new ActionOutcome.Failed(NoOpener);
    }

    public static async Task<ActionOutcome> OpenFileAsync(FileTarget target)
    {
        var path = target.ExpandedPath;
        if (path.Length == 0) return new ActionOutcome.Failed("Choose a file or folder for this slot.");
        if (!File.Exists(path) && !Directory.Exists(path)) return new ActionOutcome.Failed($"{target.DisplayName} isn't there any more.");
        path = Path.GetFullPath(path);
        if (target.Reveal)
        {
            var shown = await Commands.BusAsync(false, "org.freedesktop.FileManager1", "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1.ShowItems", $"['{new Uri(path).AbsoluteUri}']", "");
            if (shown.Ok) return ActionOutcome.Done;
            path = Path.GetDirectoryName(path) ?? path;
        }
        return Commands.Start("xdg-open", path) ? ActionOutcome.Done : new ActionOutcome.Failed(NoOpener);
    }

    /// <summary>
    /// Runs a script in the background with bash (or the shell it names), fed on stdin. Fails on a
    /// non-zero exit (with the first line of its error output) or after 30 seconds.
    /// </summary>
    public static async Task<ActionOutcome> RunScriptAsync(ScriptSource script)
    {
        if (string.IsNullOrWhiteSpace(script.Source)) return new ActionOutcome.Failed("This script is empty.");
        var name = string.IsNullOrWhiteSpace(script.Shell) ? Commands.Exists("bash") ? "bash" : "sh" : script.Shell.Trim();
        var shell = name.Contains('/', StringComparison.Ordinal) ? name : Commands.Find(name);
        if (shell is null || !File.Exists(shell)) return new ActionOutcome.Failed($"{name} isn't installed.");
        var info = new ProcessStartInfo(shell)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        try
        {
            using var process = Process.Start(info) ?? throw new Win32Exception("The shell didn't start.");
            var errors = process.StandardError.ReadToEndAsync();
            _ = process.StandardOutput.ReadToEndAsync();
            await process.StandardInput.WriteAsync(script.Source.ReplaceLineEndings("\n") + "\n");
            process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(ScriptTimeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return new ActionOutcome.Failed("The script took longer than 30 seconds and was stopped.");
            }
            if (process.ExitCode == 0) return ActionOutcome.Confirmed;
            // A program the script left running may still hold the error pipe open: don't wait for that.
            var error = await Task.WhenAny(errors, Task.Delay(500)) == errors ? await errors : "";
            var firstLine = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            return new ActionOutcome.Failed(firstLine ?? $"The script exited with code {process.ExitCode}.");
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            return new ActionOutcome.Failed($"{script.ShellTitle()} couldn't run: {e.Message}");
        }
    }

    /// <summary>Pastes or types a snippet, with {date}, {time}, {clipboard} and {selection} filled in.</summary>
    public static async Task<ActionOutcome> TextAsync(TextSnippet snippet, ActionContext context)
    {
        if (snippet.Text.Length == 0) return new ActionOutcome.Failed("This snippet is empty.");
        var text = snippet.Text;
        if (text.Contains("{selection}", StringComparison.Ordinal)) text = text.Replace("{selection}", await SelectionAsync(), StringComparison.Ordinal);
        if (text.Contains("{clipboard}", StringComparison.Ordinal)) text = text.Replace("{clipboard}", await ClipboardService.GetTextAsync(), StringComparison.Ordinal);
        var now = DateTime.Now;
        text = text.Replace("{date}", now.ToString("d", CultureInfo.CurrentCulture), StringComparison.Ordinal)
                   .Replace("{time}", now.ToString("t", CultureInfo.CurrentCulture), StringComparison.Ordinal);

        var done = snippet.Method == TextMethod.Paste ? await ClipboardService.PasteAsync(text, context) : await TypeAsync(text, context);
        if (done && snippet.PressReturn) done = await KeySender.SendAsync(VirtualKeys.Return);
        return done ? ActionOutcome.Done : new ActionOutcome.Failed(KeySender.Unavailable);
    }

    /// <summary>
    /// Fills <c>{selection}</c> with the selected text and opens the AI service with the prompt
    /// prefilled; services without a prefill URL get the prompt on the clipboard instead.
    /// </summary>
    public static async Task<ActionOutcome> AiPromptAsync(AiPrompt prompt)
    {
        var text = prompt.Template;
        if (prompt.UsesSelection)
        {
            var selection = await SelectionAsync();
            if (string.IsNullOrWhiteSpace(selection)) return new ActionOutcome.Failed("Select some text first.");
            text = text.Replace("{selection}", selection, StringComparison.Ordinal);
        }

        var template = prompt.Service == AiService.Custom ? prompt.CustomUrlTemplate : prompt.Service.UrlTemplate();
        var url = template?.Replace("{prompt}", Uri.EscapeDataString(text), StringComparison.Ordinal);
        // Browsers and servers cap URL length; very long prompts go through the clipboard.
        if (url is not null && url.Length <= 8000) return OpenUrl(new WebLink(url));

        await ClipboardService.SetTextAsync(text);
        var home = prompt.Service == AiService.Custom ? null : prompt.Service.HomeUrl();
        if (!string.IsNullOrEmpty(home)) OpenUrl(new WebLink(home));
        return new ActionOutcome.SuccessWithMessage(home is null ? "Prompt copied" : $"Prompt copied: paste it into {prompt.Service.DisplayName()}");
    }

    private static Task<string> SelectionAsync() => Task.Run(XConnection.SelectedText);

    private static async Task<bool> TypeAsync(string text, ActionContext context)
    {
        // Wayland can only press keys the keyboard has: accents and emoji go through the clipboard.
        if (Session.IsWayland && text.Any(c => c > '~')) return await ClipboardService.PasteAsync(text, context);
        await context.ReleaseTriggerModifiersAsync();
        return await KeySender.TypeAsync(text);
    }
}
