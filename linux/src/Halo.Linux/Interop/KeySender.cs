using Halo.App.Platform;
using Halo.Core;
using static Halo.App.Interop.Xlib;

namespace Halo.App.Interop;

/// <summary>
/// Presses keys in the app in front: straight through the X server on X11, and through the desktop's
/// remote-control portal on Wayland, which asks for permission the first time.
/// </summary>
internal static class KeySender
{
    private static readonly (Modifiers Flag, ushort Vk)[] ModifierKeys =
    [
        (Modifiers.Command, VirtualKeys.LWin),
        (Modifiers.Control, VirtualKeys.LControl),
        (Modifiers.Option, VirtualKeys.LMenu),
        (Modifiers.Shift, VirtualKeys.LShift),
    ];

    /// <summary>Shown when Wayland's permission was refused or the desktop has no such portal.</summary>
    public const string Unavailable = "Halo needs permission to press keys. Choose this action again and allow it when your desktop asks.";

    /// <summary>Presses a key combination. False when this desktop doesn't let Halo press keys.</summary>
    public static Task<bool> SendAsync(KeyCombo combo) => SendAsync(combo.KeyCode, combo.Modifiers);

    public static async Task<bool> SendAsync(ushort vk, Modifiers modifiers = Modifiers.None)
    {
        var keys = ModifierKeys.Where(m => modifiers.HasFlag(m.Flag)).Select(m => KeyMap.Keysym(m.Vk)).Append(KeyMap.Keysym(vk)).ToArray();
        if (keys[^1] == 0) return false;
        if (Session.IsWayland) return await RemoteControl.PressAsync(keys);
        return XConnection.Current is { } x && x.With(d => Press(d, keys));
    }

    /// <summary>Types text character by character.</summary>
    public static async Task<bool> TypeAsync(string text)
    {
        foreach (var rune in text.ReplaceLineEndings("\n").EnumerateRunes())
        {
            var keysym = KeyMap.KeysymOf(rune.Value);
            var typed = Session.IsWayland ? await RemoteControl.PressAsync([keysym]) : XConnection.Current is { } x && x.With(d => TypeKeysym(d, keysym));
            if (!typed) return false;
        }
        return true;
    }

    /// <summary>The modifiers of <paramref name="modifiers"/> that are held right now (X11; unknown on Wayland).</summary>
    public static Modifiers HeldModifiers(Modifiers modifiers) =>
        Session.IsWayland || XConnection.Current is not { } x ? Modifiers.None : Trigger.TriggerHook.FromMask(x.Pointer().Mask) & modifiers;

    /// <summary>
    /// Waits up to <paramref name="timeout"/> for the trigger's modifiers to be released (a user
    /// usually lets go a moment after choosing), then releases any still held.
    /// </summary>
    public static async Task WaitForModifiersReleasedAsync(Modifiers modifiers, TimeSpan timeout)
    {
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (HeldModifiers(modifiers) != Modifiers.None && Environment.TickCount64 < deadline) await Task.Delay(15);
        if (HeldModifiers(modifiers) is var held && held == Modifiers.None) return;
        XConnection.Current?.With(d =>
        {
            foreach (var (flag, vk) in ModifierKeys)
            {
                if (held.HasFlag(flag)) XTestFakeKeyEvent(d, XKeysymToKeycode(d, KeyMap.Keysym(vk)), 0, 0);
            }
        });
    }

    private static bool Press(nint d, uint[] keysyms)
    {
        var codes = keysyms.Select(k => (uint)XKeysymToKeycode(d, k)).ToArray();
        if (codes.Contains(0u)) return codes.Length == 1 && TypeKeysym(d, keysyms[0]);
        foreach (var code in codes) XTestFakeKeyEvent(d, code, 1, 0);
        foreach (var code in codes.Reverse()) XTestFakeKeyEvent(d, code, 0, 0);
        return true;
    }

    private static unsafe bool TypeKeysym(nint d, uint keysym)
    {
        var code = XKeysymToKeycode(d, keysym);
        if (code != 0)
        {
            var plain = XkbKeycodeToKeysym(d, code, 0, 0) == keysym;
            if (plain || XkbKeycodeToKeysym(d, code, 0, 1) == keysym)
            {
                var shift = XKeysymToKeycode(d, 0xffe1);
                if (!plain) XTestFakeKeyEvent(d, shift, 1, 0);
                XTestFakeKeyEvent(d, code, 1, 0);
                XTestFakeKeyEvent(d, code, 0, 0);
                if (!plain) XTestFakeKeyEvent(d, shift, 0, 0);
                return true;
            }
        }
        // Not on this keyboard (an accent, an emoji): lend it to an unused key for a moment.
        if (SpareKeycode(d) is not { } spare) return false;
        var symbols = stackalloc nuint[2] { keysym, keysym };
        XChangeKeyboardMapping(d, spare, 2, symbols, 1);
        XSync(d, 0);
        Thread.Sleep(12);   // apps re-read the keyboard map before they see the key
        XTestFakeKeyEvent(d, (uint)spare, 1, 0);
        XTestFakeKeyEvent(d, (uint)spare, 0, 0);
        XSync(d, 0);
        Thread.Sleep(12);
        symbols[0] = symbols[1] = 0;
        XChangeKeyboardMapping(d, spare, 2, symbols, 1);
        return true;
    }

    private static unsafe int? SpareKeycode(nint d)
    {
        XDisplayKeycodes(d, out var min, out var max);
        var map = XGetKeyboardMapping(d, (byte)min, max - min + 1, out var width);
        if (map == null) return null;
        try
        {
            for (var code = max; code >= min; code--)
            {
                var empty = true;
                for (var i = 0; i < width; i++) empty &= map[(code - min) * width + i] == 0;
                if (empty) return code;
            }
            return null;
        }
        finally
        {
            XFree(map);
        }
    }
}
