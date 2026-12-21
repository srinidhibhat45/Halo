using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Halo.App.Apps;
using Halo.Core;
using Halo.Core.Catalog;

namespace Halo.App.Rendering;

/// <summary>What to draw for a slot's icon.</summary>
internal abstract record SlotArt
{
    private SlotArt() { }

    /// <summary>A vector glyph centred on (0, 0), filled with the theme's glyph colour.</summary>
    public sealed record GlyphArt(Geometry Geometry) : SlotArt;

    /// <summary>A bitmap or drawing (app icon or custom image) drawn in a square.</summary>
    public sealed record ImageArt(IImage Image, bool ClipToCircle) : SlotArt;

    /// <summary>Emoji, drawn in colour by the desktop's emoji font.</summary>
    public sealed record TextArt(string Text) : SlotArt;
}

/// <summary>
/// Turns icons into drawable art: outlines for symbols, the icon theme's icons for apps, decoded
/// PNGs for custom images. Outlines are cached by name and size, images by content.
/// </summary>
internal sealed class SlotArtwork(AppIconCache appIcons)
{
    /// <summary>Side of the square the outlines are drawn in.</summary>
    private const double OutlineUnits = 24;
    private static readonly Dictionary<string, Geometry> Outlines = [];

    private readonly Dictionary<(string Name, double Size), Geometry> _symbols = [];
    private readonly Dictionary<ImageIcon, IImage?> _images = [];

    /// <summary>The art for a slot at icon size <paramref name="size"/>, or null for an empty slot.</summary>
    public SlotArt? For(Slot slot, double size, double appIconSize) => slot.DisplayIcon() switch
    {
        SymbolIcon symbol => new SlotArt.GlyphArt(Symbol(symbol.Name, size)),
        AppIcon app => appIcons.Get(app.BundleId, (slot.Action as AppAction)?.Target.Path) is { } icon
            ? new SlotArt.ImageArt(icon, ClipToCircle: false)
            : new SlotArt.GlyphArt(Symbol(slot.Action?.DefaultSymbol() ?? "app.dashed", size)),
        ImageIcon image => Image(image) is { } source ? new SlotArt.ImageArt(source, ClipToCircle: true) : new SlotArt.GlyphArt(Symbol("doc", size)),
        EmojiIcon emoji => new SlotArt.TextArt(emoji.Text),
        _ => null,
    };

    /// <summary>The outline for an SF Symbols name, <paramref name="size"/> tall and centred on (0, 0).</summary>
    public Geometry Symbol(string name, double size)
    {
        if (_symbols.TryGetValue((name, size), out var cached)) return cached;
        var outline = SymbolOutline(name).Clone();
        // The outlines fill about 5/6 of their square; Windows' font glyphs fill all of theirs.
        var scale = size / OutlineUnits * 1.15;
        outline.Transform = new MatrixTransform(Matrix.CreateTranslation(-OutlineUnits / 2, -OutlineUnits / 2) * Matrix.CreateScale(scale, scale));
        return _symbols[(name, size)] = outline;
    }

    /// <summary>The outline as drawn, in a 24 × 24 square (for lists and buttons).</summary>
    public static Geometry SymbolOutline(string name)
    {
        if (Outlines.TryGetValue(name, out var cached)) return cached;
        // "F1": overlapping parts add up instead of cancelling out.
        return Outlines[name] = StreamGeometry.Parse("F1 " + SymbolPaths.All.GetValueOrDefault(name, SymbolPaths.Fallback));
    }

    private IImage? Image(ImageIcon icon)
    {
        if (_images.TryGetValue(icon, out var cached)) return cached;
        IImage? source = null;
        try
        {
            using var stream = new MemoryStream(icon.Png);
            source = Bitmap.DecodeToWidth(stream, 128);
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException or NullReferenceException)
        {
            // Not an image after all: draw a plain page.
        }
        return _images[icon] = source;
    }
}
