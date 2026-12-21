using Tmds.DBus.Protocol;

namespace Halo.App.Platform;

/// <summary>
/// Pressing keys on Wayland, through the desktop's RemoteDesktop portal. The desktop asks the user
/// once; the permission is remembered (as a token the desktop gives Halo) and can be withdrawn in
/// the desktop's settings.
/// </summary>
internal static class RemoteControl
{
    private const uint Keyboard = 1, UntilRevoked = 2;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string? s_session;

    /// <summary>Raised (on any thread) just before the desktop asks the user for permission.</summary>
    public static event Action? Asking;

    private static string TokenFile => Path.Combine(Session.StateDirectory, "keyboard-permission");

    /// <summary>Presses keys together (modifiers first), given as X11 keysyms. False when not allowed.</summary>
    public static async Task<bool> PressAsync(uint[] keysyms)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (await SessionAsync() is not { } session) return false;
            var ok = true;
            foreach (var keysym in keysyms) ok &= await NotifyAsync(session, keysym, down: true);
            foreach (var keysym in Enumerable.Reverse(keysyms)) ok &= await NotifyAsync(session, keysym, down: false);
            if (ok) return true;
            s_session = null;   // the desktop closed the session (locked, permission withdrawn): ask again once
        }
        return false;
    }

    private static Task<bool> NotifyAsync(string session, uint keysym, bool down) =>
        Portal.CallAsync("RemoteDesktop", "NotifyKeyboardKeysym", "oa{sv}iu", (ref MessageWriter w) =>
        {
            w.WriteObjectPath(session);
            w.WriteDictionary(new Dictionary<string, VariantValue>());
            w.WriteInt32((int)keysym);
            w.WriteUInt32(down ? 1u : 0u);
        });

    private static async Task<string?> SessionAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (s_session is not null) return s_session;
            var version = await Portal.VersionAsync("RemoteDesktop");
            if (version == 0 || await Portal.OpenSessionAsync("RemoteDesktop") is not { } session) return null;

            var options = new Dictionary<string, VariantValue> { ["types"] = Keyboard };
            if (version >= 2)
            {
                options["persist_mode"] = UntilRevoked;
                if (File.Exists(TokenFile)) options["restore_token"] = (await File.ReadAllTextAsync(TokenFile)).Trim();
            }
            var chosen = await Portal.AskAsync("RemoteDesktop", "SelectDevices", "oa{sv}", (ref MessageWriter w) => w.WriteObjectPath(session), options, TimeSpan.FromSeconds(10));
            if (!chosen.Accepted) return null;

            var asks = !options.ContainsKey("restore_token");
            if (asks) Asking?.Invoke();
            var started = await Portal.AskAsync("RemoteDesktop", "Start", "osa{sv}", (ref MessageWriter w) =>
            {
                w.WriteObjectPath(session);
                w.WriteString("");
            }, [], TimeSpan.FromMinutes(2));
            if (!started.Accepted) return null;
            s_session = session;
            if (started.Text("restore_token") is { Length: > 0 } token)
            {
                Directory.CreateDirectory(Session.StateDirectory);
                await File.WriteAllTextAsync(TokenFile, token);
                File.SetUnixFileMode(TokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            // The dialog had the keyboard; give the app in front a moment to get it back.
            if (asks) await Task.Delay(500);
            return session;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return s_session;   // the permission couldn't be remembered, but holds for now
        }
        finally
        {
            Gate.Release();
        }
    }
}
