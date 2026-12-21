using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Halo.App.Interop;

/// <summary>
/// Draws SVG app icons with librsvg, the desktop's own SVG library (GNOME and GTK apps need it, so
/// it is there on Ubuntu). Without it those apps show a plain glyph.
/// </summary>
internal static unsafe partial class SvgIcon
{
    private const string Rsvg = "librsvg-2.so.2", Cairo = "libcairo.so.2", GObject = "libgobject-2.0.so.0";
    private const int Argb32 = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rectangle
    {
        public double X, Y, Width, Height;
    }

    /// <summary>The picture, <paramref name="size"/> pixels square, or null when it can't be drawn.</summary>
    public static Bitmap? Load(string file, int size)
    {
        nint handle = 0, surface = 0, context = 0;
        try
        {
            handle = rsvg_handle_new_from_file(file, 0);
            if (handle == 0) return null;
            surface = cairo_image_surface_create(Argb32, size, size);
            context = cairo_create(surface);
            var area = new Rectangle { Width = size, Height = size };
            if (rsvg_handle_render_document(handle, context, &area, 0) == 0) return null;
            cairo_surface_flush(surface);

            var bitmap = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var buffer = bitmap.Lock();
            var pixels = cairo_image_surface_get_data(surface);
            var stride = cairo_image_surface_get_stride(surface);
            for (var row = 0; row < size; row++) Buffer.MemoryCopy(pixels + row * stride, (byte*)buffer.Address + row * buffer.RowBytes, buffer.RowBytes, size * 4);
            return bitmap;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (context != 0) cairo_destroy(context);
            if (surface != 0) cairo_surface_destroy(surface);
            if (handle != 0) g_object_unref(handle);
        }
    }

    [LibraryImport(Rsvg, StringMarshalling = StringMarshalling.Utf8)] private static partial nint rsvg_handle_new_from_file(string file, nint error);
    [LibraryImport(Rsvg)] private static partial int rsvg_handle_render_document(nint handle, nint context, Rectangle* viewport, nint error);
    [LibraryImport(GObject)] private static partial void g_object_unref(nint handle);
    [LibraryImport(Cairo)] private static partial nint cairo_image_surface_create(int format, int width, int height);
    [LibraryImport(Cairo)] private static partial nint cairo_create(nint surface);
    [LibraryImport(Cairo)] private static partial void cairo_destroy(nint context);
    [LibraryImport(Cairo)] private static partial void cairo_surface_flush(nint surface);
    [LibraryImport(Cairo)] private static partial void cairo_surface_destroy(nint surface);
    [LibraryImport(Cairo)] private static partial byte* cairo_image_surface_get_data(nint surface);
    [LibraryImport(Cairo)] private static partial int cairo_image_surface_get_stride(nint surface);
}
