using Avalonia;
using Avalonia.Media;

namespace Halo.App.Rendering;

/// <summary>
/// The painters' canvas: Avalonia's drawing context with transforms, clips and opacity on one
/// stack, undone by <see cref="Pop"/>. It lets the painters stay line for line the Windows app's.
/// </summary>
internal sealed class RingDrawing(DrawingContext context)
{
    private readonly Stack<DrawingContext.PushedState> _states = [];

    /// <summary>Scales about a point.</summary>
    public static Matrix Scale(double x, double y, double centreX, double centreY) =>
        Matrix.CreateTranslation(-centreX, -centreY) * Matrix.CreateScale(x, y) * Matrix.CreateTranslation(centreX, centreY);

    public static Matrix Translate(double x, double y) => Matrix.CreateTranslation(x, y);

    public static EllipseGeometry Circle(Point centre, double radius) => new(new Rect(centre.X - radius, centre.Y - radius, radius * 2, radius * 2));

    public void PushTransform(Matrix matrix) => _states.Push(context.PushTransform(matrix));

    public void PushOpacity(double opacity) => _states.Push(context.PushOpacity(opacity));

    public void PushClip(Geometry shape) => _states.Push(context.PushGeometryClip(shape));

    public void Pop() => _states.Pop().Dispose();

    public void DrawEllipse(IBrush? brush, IPen? pen, Point centre, double radiusX, double radiusY) => context.DrawEllipse(brush, pen, centre, radiusX, radiusY);

    public void DrawGeometry(IBrush? brush, IPen? pen, Geometry geometry) => context.DrawGeometry(brush, pen, geometry);

    public void DrawImage(IImage image, Rect target) => context.DrawImage(image, target);

    public void DrawRoundedRectangle(IBrush? brush, IPen? pen, Rect rect, double radiusX, double radiusY) => context.DrawRectangle(brush, pen, rect, radiusX, radiusY);

    public void DrawText(FormattedText text, Point origin) => context.DrawText(text, origin);
}
