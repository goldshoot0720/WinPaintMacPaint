using Avalonia;
using Avalonia.Media;
using MiniPaint.Drawing;
using SkiaSharp;

namespace MiniPaint.UI;

internal sealed partial class PaintSurface
{
    private sealed class EditableShape(Tool tool, SKPath geometry, SKBitmap background, SKBitmap layerPixels,
        SKColor color, float width, bool fill) : IDisposable
    {
        public readonly Tool Tool = tool;
        public SKPath Geometry = geometry;
        public readonly SKBitmap Background = background;
        public SKBitmap LayerPixels = layerPixels;
        public SKColor Color = color;
        public readonly float Width = width;
        public bool Outline = true, Fill = fill;

        public void Dispose() { Geometry.Dispose(); Background.Dispose(); }
    }

    private EditableShape? editableShape;
    private SKPath? originalGeometry;
    private int shapeHandle;
    private const int MoveShape = -1, RotateShape = 8;
    public bool HasShape => editableShape != null;
    public bool CanFillShape => editableShape is { Tool: not (Tool.Line or Tool.Curve) };
    public bool ShapeHasOutline => editableShape?.Outline == true;
    public bool ShapeHasFill => editableShape?.Fill == true;
    public SKRect? EditBounds => editableShape?.Geometry.TightBounds ?? (SKRect?)Selection;

    private void RememberShape(SKBitmap finished)
    {
        editableShape = new(Tool, PaintTools.ShapePath(Tool, start, last), doc.Active.Pixels.Copy(),
            finished, ink, Thickness, FillShapes && Tool is not (Tool.Line or Tool.Curve));
    }

    public void FinishShape()
    {
        if (editableShape == null) return;
        editableShape.Dispose();
        editableShape = null;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private SKPoint[] ShapeHandles(SKPath geometry)
    {
        if (editableShape!.Tool is Tool.Line or Tool.Curve) return geometry.Points;
        var b = geometry.TightBounds;
        return [new(b.Left,b.Top), new(b.MidX,b.Top), new(b.Right,b.Top), new(b.Left,b.MidY),
            new(b.Right,b.MidY), new(b.Left,b.Bottom), new(b.MidX,b.Bottom), new(b.Right,b.Bottom),
            new(b.MidX, b.Top - (float)(19 / zoom))];
    }

    private int? HitShape(SKPoint p)
    {
        if (editableShape is not { } shape) return null;
        var points = ShapeHandles(shape.Geometry);
        float tolerance = (float)(5 / zoom);
        for (int i = 0; i < points.Length; i++)
            if (Math.Abs(points[i].X - p.X) <= tolerance && Math.Abs(points[i].Y - p.Y) <= tolerance) return i;
        if (CanFillShape && shape.Geometry.Contains(p.X, p.Y)) return MoveShape;
        using var pen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = shape.Width + 2 * tolerance };
        using var outline = pen.GetFillPath(shape.Geometry);
        return outline.Contains(p.X, p.Y) ? MoveShape : null;
    }

    private void DrawShapeHandles(DrawingContext context)
    {
        if (editableShape is not { } shape) return;
        Point Dip(SKPoint p) => new(Edge + p.X * zoom, Edge + p.Y * zoom);
        var points = ShapeHandles(shape.Geometry);
        if (CanFillShape)
        {
            Outline(context, new Rect(Dip(points[0]), Dip(points[7])));
            context.DrawLine(SelectPen, Dip(points[1]), Dip(points[RotateShape]));
        }
        for (int i = 0; i < points.Length; i++)
        {
            var p = Dip(points[i]);
            if (CanFillShape && i == RotateShape) context.DrawEllipse(Brushes.White, EdgePen, p, 4, 4);
            else context.DrawRectangle(Brushes.White, new Pen(Brushes.DimGray, 1), new Rect(p.X - 3, p.Y - 3, 6, 6));
        }
    }

    private void DragShape(SKPoint p)
    {
        var shape = editableShape!;
        var original = originalGeometry!;
        var bounds = original.TightBounds;
        var result = new SKPath(original);
        if (shapeHandle == MoveShape) result.Offset(p.X - start.X, p.Y - start.Y);
        else if (shape.Tool is Tool.Line or Tool.Curve)
        {
            var points = original.Points;
            points[shapeHandle] = p;
            result.Reset();
            result.MoveTo(points[0]);
            if (shape.Tool == Tool.Line) result.LineTo(points[1]);
            else for (int i = 1; i < points.Length; i += 3) result.CubicTo(points[i], points[i + 1], points[i + 2]);
        }
        else if (shapeHandle == RotateShape)
        {
            float Angle(SKPoint q) => MathF.Atan2(q.Y - bounds.MidY, q.X - bounds.MidX);
            result.Transform(SKMatrix.CreateRotation(Angle(p) - Angle(start), bounds.MidX, bounds.MidY));
        }
        else
        {
            var handles = ShapeHandles(original);
            var fixedPoint = handles[7 - shapeHandle];
            var moving = handles[shapeHandle];
            float Scale(float value, float origin, float anchor) => origin == anchor ? 1 : (value - anchor) / (origin - anchor);
            result.Transform(SKMatrix.CreateScale(Scale(p.X, moving.X, fixedPoint.X), Scale(p.Y, moving.Y, fixedPoint.Y),
                fixedPoint.X, fixedPoint.Y));
        }
        shape.Geometry.Dispose();
        shape.Geometry = result;
        preview ??= shape.Background.Copy();
        RenderShape(preview);
        SelectionChanged?.Invoke();
    }

    private void RenderShape(SKBitmap bitmap)
    {
        var shape = editableShape!;
        using var canvas = new SKCanvas(bitmap);
        using var replace = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawBitmap(shape.Background, 0, 0, replace);
        using var paint = new SKPaint
        {
            Color = shape.Color,
            StrokeWidth = shape.Width,
            IsAntialias = true,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            Style = !shape.Outline ? SKPaintStyle.Fill : shape.Fill ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Stroke
        };
        canvas.DrawPath(shape.Geometry, paint);
        imageDirty = true;
    }

    private void CommitShape()
    {
        var shape = editableShape!;
        var bitmap = shape.Background.Copy();
        RenderShape(bitmap);
        shape.LayerPixels = bitmap;
        doc.ReplaceActive(bitmap);
    }

    public void StyleShape(bool outline, bool fill)
    {
        if (editableShape is not { } shape || (!outline && !fill) || (fill && !CanFillShape)) return;
        if (shape.Outline == outline && shape.Fill == fill) return;
        shape.Outline = outline;
        shape.Fill = fill;
        CommitShape();
    }

    private void PrepareContextTarget(SKPoint p)
    {
        if (HitShape(p) == null) FinishShape();
        if (Selection is { } area && (!area.Contains((int)p.X, (int)p.Y) || selectionPath?.Contains(p.X, p.Y) == false))
            ClearSelection();
    }

    public void TransformTarget(SKMatrix matrix)
    {
        if (editableShape is { } shape)
        {
            shape.Geometry.Transform(matrix);
            CommitShape();
            return;
        }
        if (Selection is not { } area || !doc.Active.Visible) return;
        using var source = SelectedPixels(doc.Active.Pixels);
        var bitmap = doc.Active.Pixels.Copy();
        using (var canvas = new SKCanvas(bitmap))
        {
            using var clear = new SKPaint { BlendMode = SKBlendMode.Clear };
            EraseArea(canvas, area, clear);
            canvas.SetMatrix(matrix);
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.Low };
            canvas.DrawBitmap(source, area.Left, area.Top, paint);
        }
        var mask = selectionPath ?? new SKPath();
        if (selectionPath == null) mask.AddRect(area);
        mask.Transform(matrix);
        using var canvasBounds = new SKPath();
        canvasBounds.AddRect(new SKRect(0, 0, doc.Width, doc.Height));
        var clipped = mask.Op(canvasBounds, SKPathOp.Intersect);
        mask.Dispose();
        var b = clipped?.TightBounds ?? SKRect.Empty;
        if (b.IsEmpty) { clipped?.Dispose(); clipped = null; }
        selectionPath = clipped;
        Selection = b.IsEmpty ? null : new SKRectI((int)Math.Floor(b.Left), (int)Math.Floor(b.Top),
            (int)Math.Ceiling(b.Right), (int)Math.Ceiling(b.Bottom));
        doc.ReplaceActive(bitmap);
        SelectionChanged?.Invoke();
    }

    public void InvertColors()
    {
        if (!doc.Active.Visible) return;
        if (editableShape is { } shape)
        {
            var c = shape.Color;
            shape.Color = new((byte)(255 - c.Red), (byte)(255 - c.Green), (byte)(255 - c.Blue), c.Alpha);
            CommitShape();
            return;
        }
        var bitmap = doc.Active.Pixels.Copy();
        using var canvas = new SKCanvas(bitmap);
        if (selectionPath != null) canvas.ClipPath(selectionPath);
        else if (Selection is { } area) canvas.ClipRect(area);
        using var filter = SKColorFilter.CreateColorMatrix([-1, 0, 0, 0, 1, 0, -1, 0, 0, 1, 0, 0, -1, 0, 1, 0, 0, 0, 1, 0]);
        using var paint = new SKPaint { ColorFilter = filter, BlendMode = SKBlendMode.Src };
        canvas.DrawBitmap(doc.Active.Pixels, 0, 0, paint);
        doc.ReplaceActive(bitmap);
    }
}
