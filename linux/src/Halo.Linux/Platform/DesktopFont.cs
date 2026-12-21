using System.Text.RegularExpressions;

namespace Halo.App.Platform;

/// <summary>The desktop's interface font. Left to itself the toolkit takes whichever font comes first, often a serif.</summary>
internal static partial class DesktopFont
{
    /// <summary>The name of an installed family, or null when it can't be found out.</summary>
    public static async Task<string?> FindAsync()
    {
        var wanted = await Commands.GetSettingAsync("org.gnome.desktop.interface", "font-name") is { } setting ? FamilyOf(setting) : "";
        // fc-match always answers with a font that is really installed: this one, or the closest to it.
        var match = await Commands.RunAsync("fc-match", "-f", "%{family[0]}", wanted.Length > 0 ? $"{wanted},sans-serif" : "sans-serif");
        return match.Ok && match.Output.Length > 0 ? match.Output : null;
    }

    /// <summary>The family in a GNOME font setting: <c>'Ubuntu Sans Bold 11'</c> is "Ubuntu Sans".</summary>
    internal static string FamilyOf(string setting) => StyleAndSize().Replace(setting.Trim('\'', ' '), "");

    [GeneratedRegex(@"(,?\s+(Thin|Light|Regular|Medium|Semi-?Bold|Bold|Heavy|Black|Italic|Oblique|Condensed))*,?\s+[\d.]+$", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAndSize();
}
