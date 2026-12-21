using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Halo.App.Interop;

namespace Halo.App.Overlay;

/// <summary>
/// Pictures of the screen on X11: the frosted backdrop for the Glass ring (a small, blurred snapshot
/// of what is behind it, taken just before it appears) and full-size captures for screenshots.
/// </summary>
internal static class ScreenCapture
{
    /// <summary>Longest side of the downsampled backdrop; upscaling it is part of the blur.</summary>
    private const int BackdropPixels = 120;

    /// <summary>A blurred snapshot of a rectangle around the ring, or null when the screen can't be read.
    /// Parts beyond the screen's edge repeat its last pixels.</summary>
    public static Bitmap? Frosted(PixelBounds wanted, PixelBounds screen)
    {
        var left = Math.Max(wanted.Left, screen.Left);
        var top = Math.Max(wanted.Top, screen.Top);
        var visible = new PixelBounds(left, top, Math.Min(wanted.Right, screen.Right) - left, Math.Min(wanted.Bottom, screen.Bottom) - top);
        if (XConnection.Current?.Capture(visible.Left, visible.Top, visible.Width, visible.Height) is not { } pixels) return null;

        var size = BackdropPixels;
        var small = new byte[size * size * 4];
        var step = wanted.Width / (double)size;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++) AverageBlock(pixels, visible, wanted.Left + x * step, wanted.Top + y * step, step, small, (y * size + x) * 4);
        }
        for (var pass = 0; pass < 3; pass++) BoxBlur(small, size, size, radius: 2);
        return ToBitmap(small, size, size);
    }

    /// <summary>A rectangle of the screen (physical pixels), or null when it can't be read.</summary>
    public static Bitmap? Capture(PixelBounds area) =>
        XConnection.Current?.Capture(area.Left, area.Top, area.Width, area.Height) is { } pixels ? ToBitmap(pixels, area.Width, area.Height) : null;

    private static WriteableBitmap ToBitmap(byte[] pixels, int width, int height)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var buffer = bitmap.Lock();
        for (var row = 0; row < height; row++) Marshal.Copy(pixels, row * width * 4, buffer.Address + row * buffer.RowBytes, width * 4);
        return bitmap;
    }

    /// <summary>Averages a few samples of the block a small pixel stands for.</summary>
    private static void AverageBlock(byte[] source, PixelBounds bounds, double left, double top, double step, byte[] target, int offset)
    {
        const int samples = 3;
        int b = 0, g = 0, r = 0;
        for (var j = 0; j < samples; j++)
        {
            for (var i = 0; i < samples; i++)
            {
                var x = Math.Clamp((int)(left + (i + 0.5) * step / samples) - bounds.Left, 0, bounds.Width - 1);
                var y = Math.Clamp((int)(top + (j + 0.5) * step / samples) - bounds.Top, 0, bounds.Height - 1);
                var o = (y * bounds.Width + x) * 4;
                b += source[o];
                g += source[o + 1];
                r += source[o + 2];
            }
        }
        const int count = samples * samples;
        target[offset] = (byte)(b / count);
        target[offset + 1] = (byte)(g / count);
        target[offset + 2] = (byte)(r / count);
        target[offset + 3] = 255;
    }

    /// <summary>One horizontal and one vertical box-blur pass over BGRA pixels, in place.</summary>
    private static void BoxBlur(byte[] pixels, int width, int height, int radius)
    {
        foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
        {
            var copy = (byte[])pixels.Clone();
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    for (var channel = 0; channel < 3; channel++)
                    {
                        var sum = 0;
                        for (var k = -radius; k <= radius; k++)
                        {
                            sum += copy[(Math.Clamp(y + k * dy, 0, height - 1) * width + Math.Clamp(x + k * dx, 0, width - 1)) * 4 + channel];
                        }
                        pixels[(y * width + x) * 4 + channel] = (byte)(sum / (radius * 2 + 1));
                    }
                }
            }
        }
    }
}
