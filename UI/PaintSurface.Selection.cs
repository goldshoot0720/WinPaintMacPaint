using System.Globalization;
using Avalonia;
using Avalonia.Media;
using MiniPaint.Drawing;
using SkiaSharp;

namespace MiniPaint.UI;

internal sealed partial class PaintSurface
{
    internal bool Freeform, TransparentSelection, GridLines, Rulers;
    private SKPath? selectionPath;
    private SKBitmap? movePixels;

    public void InvertSelection()
    {
        if (Selection is not { } rect) return;
        using var full = new SKPath();
        full.AddRect(new SKRect(0, 0, doc.Width, doc.Height));
        using var selected = new SKPath();
        if (selectionPath == null) selected.AddRect(rect); else selected.AddPath(selectionPath);
        var inverse = full.Op(selected, SKPathOp.Difference);
        ClearSelection();
        if (inverse == null || inverse.IsEmpty) { inverse?.Dispose(); return; }
        selectionPath = inverse;
        var b = inverse.Bounds;
        Selection = new SKRectI((int)b.Left,(int)b.Top,(int)Math.Ceiling(b.Right),(int)Math.Ceiling(b.Bottom));
        SelectionChanged?.Invoke(); InvalidateVisual();
    }

    internal SKBitmap SelectedPixels(SKBitmap source, SKRectI? bounds = null)
    {
        var rect = bounds ?? Selection!.Value;
        var bitmap = PaintDocument.Bitmap(rect.Width, rect.Height, SKColors.Transparent);
        using var canvas = new SKCanvas(bitmap);
        canvas.Translate(-rect.Left, -rect.Top);
        if (selectionPath != null) canvas.ClipPath(selectionPath);
        canvas.DrawBitmap(source, 0, 0);
        if (TransparentSelection)
        {
            for (int y=0; y<bitmap.Height; y++)
                for (int x=0; x<bitmap.Width; x++)
                    if (bitmap.GetPixel(x,y) == Secondary) bitmap.SetPixel(x,y, SKColors.Transparent);
        }
        return bitmap;
    }

    private void EraseArea(SKCanvas canvas, SKRectI rect, SKPaint paint)
    {
        if (selectionPath == null) canvas.DrawRect(rect, paint);
        else canvas.DrawPath(selectionPath, paint);
    }

    private void DrawSelectionOutline(DrawingContext context)
    {
        var geometry = Geometry.Parse(selectionPath!.ToSvgPathData());
        var delta = movingFrom.HasValue && Selection.HasValue ?
            new Vector(Selection.Value.Left-movingFrom.Value.Left, Selection.Value.Top-movingFrom.Value.Top) : default;
        using var transform = context.PushTransform(Matrix.CreateScale(zoom, zoom) *
            Matrix.CreateTranslation(Edge + delta.X*zoom, Edge + delta.Y*zoom));
        context.DrawGeometry(null, new Pen(Brushes.White, 1/zoom), geometry);
        context.DrawGeometry(null, new Pen(Brushes.SteelBlue, 1/zoom, new DashStyle([4,3],0)), geometry);
    }

    private void DrawGuides(DrawingContext context, Rect area)
    {
        if (!GridLines && !Rulers) return;
        var pen = new Pen(Brush.Parse("#606C787F"), 1);
        if (GridLines)
        {
            int step = zoom >= 5 ? 1 : (int)Math.Max(1, Math.Round(12/zoom));
            for (int i=0; i<doc.Width; i+=step)
                context.DrawLine(pen, new(Edge+i*zoom,area.Top),new(Edge+i*zoom,area.Bottom));
            for (int i=0; i<doc.Height; i+=step)
                context.DrawLine(pen, new(area.Left,Edge+i*zoom),new(area.Right,Edge+i*zoom));
        }
        if (!Rulers) return;
        var fill = Brush.Parse("#E8F2F4F5");
        context.DrawRectangle(fill,null,new Rect(area.X,area.Y,area.Width,16));
        context.DrawRectangle(fill,null,new Rect(area.X,area.Y,25,area.Height));
        int unit = Math.Max(10, (int)Math.Ceiling(50 / zoom / 10) * 10);
        FormattedText Label(int i) => new(i.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, 9, Brushes.DimGray);
        for (int i=0; i<doc.Width; i+=unit) { double x=Edge+i*zoom; context.DrawLine(pen,new(x,Edge+9),new(x,Edge+16)); context.DrawText(Label(i),new(x+2,Edge)); }
        for (int i=unit; i<doc.Height; i+=unit) { double y=Edge+i*zoom; context.DrawLine(pen,new(Edge+17,y),new(Edge+25,y)); context.DrawText(Label(i),new(Edge,y)); }
    }
}
