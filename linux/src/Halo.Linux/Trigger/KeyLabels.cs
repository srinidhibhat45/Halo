using Halo.Core;

namespace Halo.App.Trigger;

/// <summary>Human labels for keys, and advice about shortcuts.</summary>
internal static class KeyLabels
{
    /// <summary>"H", "F5", "Space", "/"… for a virtual key.</summary>
    public static string Label(ushort vk) => VirtualKeys.Label(vk) ?? vk switch
    {
        0xBA => ";", 0xBB => "=", 0xBC => ",", 0xBD => "-", 0xBE => ".", 0xBF => "/", 0xC0 => "`", 0xDB => "[", 0xDC => "\\", 0xDD => "]", 0xDE => "'",
        VirtualKeys.MediaPlayPause => "Play/Pause", VirtualKeys.MediaNextTrack => "Next Track", VirtualKeys.MediaPrevTrack => "Previous Track",
        VirtualKeys.VolumeMute => "Mute", VirtualKeys.VolumeUp => "Volume Up", VirtualKeys.VolumeDown => "Volume Down",
        _ => $"Key {vk}",
    };

    /// <summary>Why a recorded combo can't or shouldn't be the trigger, or null when it is fine.</summary>
    /// <param name="isError">True when the combo is refused outright.</param>
    public static string? Problem(KeyCombo combo, out bool isError)
    {
        var m = combo.Modifiers & ~Modifiers.Function;
        var isFunctionKey = combo.KeyCode is >= VirtualKeys.F1 and <= VirtualKeys.F24;
        isError = (m & (Modifiers.Control | Modifiers.Option | Modifiers.Command)) == 0 && !isFunctionKey;
        if (isError) return "Use Ctrl, Alt or Super (Shift alone isn't enough), or a function key.";
        if (m == (Modifiers.Control | Modifiers.Option) && combo.KeyCode is VirtualKeys.Delete or VirtualKeys.T or (>= VirtualKeys.F1 and <= 0x7B))
        {
            return "Your desktop may already use this shortcut.";
        }
        if ((m == Modifiers.Control && combo.KeyCode is VirtualKeys.C or VirtualKeys.V or VirtualKeys.X or VirtualKeys.Z or VirtualKeys.A or VirtualKeys.S or VirtualKeys.F or VirtualKeys.N or VirtualKeys.T)
            || (m == Modifiers.Option && combo.KeyCode is VirtualKeys.Tab or 0x73))
        {
            return "Apps use this shortcut; while Halo has it, they won't get it.";
        }
        if (m == Modifiers.Command) return "Your desktop uses many Super shortcuts itself; if the ring doesn't open, try another.";
        return null;
    }
}
