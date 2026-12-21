using Halo.Core;
using static Halo.Core.VirtualKeys;

namespace Halo.App.Interop;

/// <summary>
/// Configs name keys by Windows virtual-key code on every PC, so a ring made on Windows works here.
/// This maps those codes to X11 keysyms (which Wayland portals use too) and back.
/// </summary>
internal static class KeyMap
{
    private static readonly Dictionary<ushort, uint> ToKeysym = Build();
    private static readonly Dictionary<uint, ushort> FromKeysym = Reverse();

    /// <summary>The keysym of a virtual key, or 0 when it has none.</summary>
    public static uint Keysym(ushort vk) => ToKeysym.GetValueOrDefault(vk);

    /// <summary>The virtual key of a keysym, or null when Halo has no name for it.</summary>
    public static ushort? VirtualKey(uint keysym)
    {
        if (keysym is >= 'A' and <= 'Z') return (ushort)keysym;
        return FromKeysym.TryGetValue(keysym, out var vk) ? vk : null;
    }

    /// <summary>The keysym that types a character.</summary>
    public static uint KeysymOf(int codePoint) => codePoint switch
    {
        '\n' => 0xff0d,
        '\t' => 0xff09,
        >= 0x20 and <= 0x7e or >= 0xa0 and <= 0xff => (uint)codePoint,
        _ => 0x01000000u | (uint)codePoint,
    };

    /// <summary>GNOME's name for a shortcut, e.g. <c>&lt;Control&gt;&lt;Shift&gt;&lt;Alt&gt;h</c>; null when it can't be written.</summary>
    public static string? GnomeAccelerator(KeyCombo combo)
    {
        if (KeysymName(combo.KeyCode) is not { } key) return null;
        var text = "";
        if (combo.Modifiers.HasFlag(Modifiers.Command)) text += "<Super>";
        if (combo.Modifiers.HasFlag(Modifiers.Control)) text += "<Control>";
        if (combo.Modifiers.HasFlag(Modifiers.Shift)) text += "<Shift>";
        if (combo.Modifiers.HasFlag(Modifiers.Option)) text += "<Alt>";
        return text + key;
    }

    /// <summary>The desktop portal's name for a shortcut, e.g. <c>CTRL+SHIFT+ALT+h</c>.</summary>
    public static string? PortalTrigger(KeyCombo combo)
    {
        if (KeysymName(combo.KeyCode) is not { } key) return null;
        var parts = new List<string>();
        if (combo.Modifiers.HasFlag(Modifiers.Control)) parts.Add("CTRL");
        if (combo.Modifiers.HasFlag(Modifiers.Shift)) parts.Add("SHIFT");
        if (combo.Modifiers.HasFlag(Modifiers.Option)) parts.Add("ALT");
        if (combo.Modifiers.HasFlag(Modifiers.Command)) parts.Add("LOGO");
        return string.Join('+', parts.Append(key));
    }

    private static string? KeysymName(ushort vk) => vk switch
    {
        >= A and <= Z => ((char)vk).ToString().ToLowerInvariant(),
        >= D0 and <= D9 => ((char)vk).ToString(),
        >= F1 and <= F24 => $"F{vk - F1 + 1}",
        Space => "space", Return => "Return", Tab => "Tab", Escape => "Escape", Back => "BackSpace", Delete => "Delete", Insert => "Insert",
        Home => "Home", End => "End", PageUp => "Page_Up", PageDown => "Page_Down",
        Left => "Left", Right => "Right", Up => "Up", Down => "Down", Pause => "Pause", Snapshot => "Print", VirtualKeys.Apps => "Menu",
        0xBA => "semicolon", 0xBB => "equal", 0xBC => "comma", 0xBD => "minus", OemPeriod => "period", 0xBF => "slash", 0xC0 => "grave",
        0xDB => "bracketleft", 0xDC => "backslash", 0xDD => "bracketright", 0xDE => "apostrophe",
        _ => null,
    };

    private static Dictionary<ushort, uint> Build()
    {
        var map = new Dictionary<ushort, uint>
        {
            [Back] = 0xff08, [Tab] = 0xff09, [Return] = 0xff0d, [Pause] = 0xff13, [Escape] = 0xff1b, [Space] = 0x20, [Delete] = 0xffff,
            [Home] = 0xff50, [Left] = 0xff51, [Up] = 0xff52, [Right] = 0xff53, [Down] = 0xff54, [PageUp] = 0xff55, [PageDown] = 0xff56, [End] = 0xff57,
            [Snapshot] = 0xff61, [Insert] = 0xff63, [VirtualKeys.Apps] = 0xff67, [CapsLock] = 0xffe5,
            [LShift] = 0xffe1, [RShift] = 0xffe2, [LControl] = 0xffe3, [RControl] = 0xffe4, [LMenu] = 0xffe9, [RMenu] = 0xffea, [LWin] = 0xffeb, [RWin] = 0xffec,
            [0xBA] = ';', [0xBB] = '=', [0xBC] = ',', [0xBD] = '-', [OemPeriod] = '.', [0xBF] = '/', [0xC0] = '`',
            [0xDB] = '[', [0xDC] = '\\', [0xDD] = ']', [0xDE] = '\'',
            [VolumeDown] = 0x1008ff11, [VolumeMute] = 0x1008ff12, [VolumeUp] = 0x1008ff13,
            [MediaPlayPause] = 0x1008ff14, [MediaStop] = 0x1008ff15, [MediaPrevTrack] = 0x1008ff16, [MediaNextTrack] = 0x1008ff17,
        };
        for (ushort vk = A; vk <= Z; vk++) map[vk] = (uint)(vk + 0x20);   // lower-case keysyms: the unshifted key
        for (ushort vk = D0; vk <= D9; vk++) map[vk] = vk;
        for (ushort vk = F1; vk <= F24; vk++) map[vk] = (uint)(0xffbe + (vk - F1));
        for (ushort vk = NumPad0; vk <= NumPad9; vk++) map[vk] = (uint)(0xffb0 + (vk - NumPad0));
        return map;
    }

    private static Dictionary<uint, ushort> Reverse()
    {
        var map = ToKeysym.ToDictionary(p => p.Value, p => p.Key);
        map[0xff8d] = Return;       // keypad Enter
        map[0xfe20] = Tab;          // Shift+Tab arrives as ISO_Left_Tab
        // The keypad with Num Lock off.
        uint[] keypad = [0xff9e, 0xff9c, 0xff99, 0xff9b, 0xff96, 0xff9d, 0xff98, 0xff95, 0xff97, 0xff9a];
        for (var digit = 0; digit <= 9; digit++) map[keypad[digit]] = (ushort)(NumPad0 + digit);
        return map;
    }
}
