using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MiniPaint.Drawing;
using SkiaSharp;

namespace MiniPaint.UI;

internal sealed partial class PaintSurface : Control, IDisposable
{
    internal const int Edge = 5;
    private static readonly IPen EdgePen = new Pen(Brush.Parse("#CBCBC4"), 1);
    private static readonly IPen SelectPen = new Pen(Brush.Parse("#1265A5"), 1, new DashStyle([4, 3], 0));
    private readonly SKPaint checker;
    private PaintDocument doc;
    private WriteableBitmap? display;
    private bool imageDirty = true;
    private SKBitmap? preview;
    private SKPath? path;
    private SKPoint start, last;
    private IPointer? pointer;
    private Point? pendingRightPress;
    private bool rightGesture;
    private (int X, int Y)? handle;
    private SKRectI? movingFrom;
    private SKColor ink;
    private double zoom = 1;

    public Tool Tool { get; set; } = Tool.Brush;
    public float Thickness { get; set; } = 4;
    public double OpacityPercent { get; set; } = 100;
    public SKColor Primary { get; set; } = SKColors.Black;
    public SKColor Secondary { get; set; } = SKColors.White;
    public bool FillShapes { get; set; }
    public BrushKind BrushStyle { get; set; }
    public SKRectI? Selection { get; private set; }
    public event Action<int, int>? PositionChanged;
    public event Action<int, int>? CanvasSizeChanged;
    public event Action? SelectionChanged;
    public event Action<SKColor, bool>? Picked;
    public event Action<int>? ZoomStep;
    public event Action<SKRectI, bool>? TextRequested;
    public event Action<string>? Message;

    public PaintSurface(PaintDocument document)
    {
        doc = document;
        doc.Changed += RefreshDocument;
        Focusable = true;
        ClipToBounds = false;
        Cursor = new Cursor(StandardCursorType.Cross);
        using var tile = PaintDocument.Bitmap(16, 16, SKColors.White);
        using (var canvas = new SKCanvas(tile))
        using (var square = new SKPaint { Color = new SKColor(228, 231, 233) })
        {
            canvas.DrawRect(0, 0, 8, 8, square);
            canvas.DrawRect(8, 8, 8, 8, square);
        }
        using var shader = SKShader.CreateBitmap(tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
        checker = new SKPaint { Shader = shader };
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        RefreshDocument();
    }

    public double Zoom
    {
        get => zoom;
        set { zoom = Math.Clamp(value, 0.05, 10); RefreshDocument(); }
    }

    public void SetDocument(PaintDocument document)
    {
        Cancel();
        doc.Changed -= RefreshDocument;
        doc = document;
        doc.Changed += RefreshDocument;
        ClearSelection();
        RefreshDocument();
    }

    private void RefreshDocument()
    {
        if (editableShape != null && (editableShape.LayerPixels != doc.Active.Pixels || !doc.Active.Visible))
            FinishShape();
        Width = doc.Width * zoom + Edge * 2;
        Height = doc.Height * zoom + Edge * 2;
        imageDirty = true;
        InvalidateVisual();
    }

    private void RefreshPixels()
    {
        if (display?.PixelSize != new PixelSize(doc.Width, doc.Height))
        {
            display?.Dispose();
            display = new WriteableBitmap(new PixelSize(doc.Width, doc.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using var buffer = display.Lock();
        using var surface = SKSurface.Create(new SKImageInfo(doc.Width, doc.Height, SKColorType.Bgra8888,
            SKAlphaType.Premul), buffer.Address, buffer.RowBytes);
        surface.Canvas.DrawPaint(checker);
        doc.Composite(surface.Canvas, preview);
        surface.Canvas.Flush();
        imageDirty = false;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (imageDirty) RefreshPixels();
        var area = new Rect(Edge, Edge, doc.Width * zoom, doc.Height * zoom);
        var border = area;
        if (handle != null)
        {
            var next = ResizeBounds();
            border = new Rect(Edge + next.Left * zoom, Edge + next.Top * zoom, next.Width * zoom, next.Height * zoom);
            context.DrawRectangle(Brushes.White, null, border);
        }
        using (context.PushClip(border)) context.DrawImage(display!, area);
        context.DrawRectangle(null, EdgePen, border.Inflate(0.5));
        DrawGuides(context, area);
        DrawShapeHandles(context);
        if (Tool == Tool.Text && pointer != null && !pendingRightPress.HasValue && handle == null)
        {
            var box = DragBox();
            Outline(context, new Rect(Edge + box.Left*zoom, Edge + box.Top*zoom, box.Width*zoom, box.Height*zoom));
        }
        if (selectionPath != null)
            DrawSelectionOutline(context);
        else if (Selection is { } select)
            Outline(context, new Rect(Edge + select.Left * zoom, Edge + select.Top * zoom,
                select.Width * zoom, select.Height * zoom));
        if (handle != null)
        {
            var next = ResizeBounds();
            Outline(context, new Rect(Edge + next.Left * zoom, Edge + next.Top * zoom, next.Width * zoom, next.Height * zoom));
        }
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                if (x == 0 && y == 0) continue;
                var p = HandleLocation(x, y);
                context.DrawRectangle(Brushes.White, new Pen(Brush.Parse("#475257"), 1), new Rect(p.X - 2, p.Y - 2, 4, 4));
            }
    }

    private static void Outline(DrawingContext context, Rect rect)
    {
        context.DrawRectangle(null, new Pen(Brushes.White, 1), rect);
        context.DrawRectangle(null, SelectPen, rect);
    }

    private Point HandleLocation(int x, int y) => new(
        x < 0 ? Edge - 2.5 : x > 0 ? Width - Edge + 2.5 : Width / 2,
        y < 0 ? Edge - 2.5 : y > 0 ? Height - Edge + 2.5 : Height / 2);

    private (int X, int Y)? HitHandle(Point p)
    {
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                if (x == 0 && y == 0) continue;
                var center = HandleLocation(x, y);
                if (Math.Abs(center.X - p.X) < 4 && Math.Abs(center.Y - p.Y) < 4) return (x, y);
            }
        return null;
    }

    private SKPoint Pixel(Point p) => new((float)((p.X - Edge) / zoom), (float)((p.Y - Edge) / zoom));
    private int X(SKPoint p) => Math.Clamp((int)Math.Floor(p.X), 0, doc.Width - 1);
    private int Y(SKPoint p) => Math.Clamp((int)Math.Floor(p.Y), 0, doc.Height - 1);
    private SKRectI DragBox() => new(Math.Min(X(start), X(last)), Math.Min(Y(start), Y(last)),
        Math.Max(X(start), X(last)) + 1, Math.Max(Y(start), Y(last)) + 1);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var props = e.GetCurrentPoint(this).Properties;
        if (pointer != null || (!props.IsLeftButtonPressed && !props.IsRightButtonPressed)) return;
        Focus();
        var p = e.GetPosition(this);
        rightGesture = props.IsRightButtonPressed;
        if (rightGesture) pendingRightPress = p;
        else if (!BeginGesture(p, false)) return;
        pointer = e.Pointer;
        pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    private bool BeginGesture(Point p, bool right)
    {
        start = last = Pixel(p);
        if (!right && editableShape is { } shape && HitShape(start) is { } hit)
        {
            shapeHandle = hit;
            originalGeometry = new SKPath(shape.Geometry);
            return true;
        }
        FinishShape();
        var selected = right ? Secondary : Primary;
        ink = selected.WithAlpha((byte)Math.Round(selected.Alpha * OpacityPercent / 100));
        handle = HitHandle(p);
        if (handle == null)
        {
            if (start.X < 0 || start.Y < 0 || start.X >= doc.Width || start.Y >= doc.Height) return false;
            if (Tool == Tool.Zoom) { ZoomStep?.Invoke(right ? -1 : 1); return false; }
            if (Tool == Tool.Picker)
            {
                using var flat = doc.Flatten(SKColors.Transparent);
                Picked?.Invoke(flat.GetPixel(X(start), Y(start)), right);
                return false;
            }
            if (Tool != Tool.Select && !doc.Active.Visible)
            {
                Message?.Invoke("請先顯示目前圖層再繪製。");
                return false;
            }
            if (Tool == Tool.Text) return true;
            if (Tool == Tool.Bucket)
            {
                var bitmap = doc.Active.Pixels.Copy();
                if (PaintTools.Flood(bitmap, X(start), Y(start), ink)) doc.ReplaceActive(bitmap);
                else bitmap.Dispose();
                return false;
            }
            if (Tool == Tool.Select)
            {
                if (Selection is { } area && area.Contains(X(start), Y(start)) && (selectionPath?.Contains(start.X,start.Y) ?? true) && doc.Active.Visible)
                {
                    movingFrom = area;
                    movePixels = SelectedPixels(doc.Active.Pixels);
                    preview = doc.Active.Pixels.Copy();
                }
                else { ClearSelection(); if (Freeform) { selectionPath = new SKPath(); selectionPath.MoveTo(start); } Selection = DragBox(); SelectionChanged?.Invoke(); }
            }
            else
            {
                preview = doc.Active.Pixels.Copy();
                path = new SKPath();
                path.MoveTo(start);
                DrawPreview();
            }
        }
        return true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        var pixel = Pixel(p);
        PositionChanged?.Invoke(X(pixel), Y(pixel));
        if (pointer != e.Pointer)
        {
            if (pointer == null)
            {
                var h = HitHandle(p);
                var shapeHit = HitShape(pixel);
                var kind = h switch
                {
                    _ when shapeHit == MoveShape => StandardCursorType.SizeAll,
                    _ when shapeHit == RotateShape => StandardCursorType.Hand,
                    _ when shapeHit.HasValue => StandardCursorType.Cross,
                    { X: 0 } => StandardCursorType.SizeNorthSouth,
                    { Y: 0 } => StandardCursorType.SizeWestEast,
                    { } when h.Value.X == h.Value.Y => StandardCursorType.TopLeftCorner,
                    { } => StandardCursorType.TopRightCorner,
                    _ when Tool == Tool.Select && Selection?.Contains(X(pixel), Y(pixel)) == true => StandardCursorType.SizeAll,
                    _ when Tool == Tool.Text => StandardCursorType.Ibeam,
                    _ => StandardCursorType.Cross
                };
                if (Cursor?.ToString() != kind.ToString()) Cursor = new Cursor(kind);
            }
            return;
        }
        ContinueGesture(p, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }

    private void ContinueGesture(Point position, bool constrain)
    {
        if (pendingRightPress is { } press)
        {
            if (Math.Abs(position.X - press.X) < 4 && Math.Abs(position.Y - press.Y) < 4) return;
            pendingRightPress = null;
            if (!BeginGesture(press, true)) { Cancel(); return; }
        }
        UpdateDrag(Pixel(position), constrain);
    }

    private void UpdateDrag(SKPoint point, bool constrain)
    {
        if (constrain && Tool >= Tool.Line && originalGeometry == null)
        {
            float dx = point.X - start.X, dy = point.Y - start.Y;
            if (Tool == Tool.Line)
            {
                double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
                double len = Math.Sqrt(dx * dx + dy * dy);
                point = new(start.X + (float)(Math.Cos(angle) * len), start.Y + (float)(Math.Sin(angle) * len));
            }
            else
            {
                float side = Math.Max(Math.Abs(dx), Math.Abs(dy));
                point = new(start.X + MathF.CopySign(side, dx), start.Y + MathF.CopySign(side, dy));
            }
        }
        if (point == last) return;
        last = point;
        if (originalGeometry != null) DragShape(point);
        else if (handle != null)
        {
            var size = ResizeBounds();
            CanvasSizeChanged?.Invoke(size.Width, size.Height);
        }
        else
        {
            if (Tool == Tool.Select)
            {
                if (movingFrom != null) MovePreview();
                else if (selectionPath != null)
                {
                    selectionPath.LineTo(X(last), Y(last));
                    var b = selectionPath.Bounds;
                    Selection = new SKRectI(Math.Max(0,(int)b.Left), Math.Max(0,(int)b.Top),
                        Math.Min(doc.Width,(int)Math.Ceiling(b.Right)+1), Math.Min(doc.Height,(int)Math.Ceiling(b.Bottom)+1));
                }
                else Selection = DragBox();
                SelectionChanged?.Invoke();
            }
            else
            {
                path?.LineTo(last);
                DrawPreview();
            }
        }
        InvalidateVisual();
    }

    private void ResetPreview(SKCanvas canvas)
    {
        using var replace = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawBitmap(doc.Active.Pixels, 0, 0, replace);
    }

    private void DrawPreview()
    {
        if (preview == null) return;
        using var canvas = new SKCanvas(preview);
        ResetPreview(canvas);
        using var paint = new SKPaint
        {
            Color = ink,
            StrokeWidth = Thickness,
            IsAntialias = Tool != Tool.Pencil,
            Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            BlendMode = Tool == Tool.Eraser ? SKBlendMode.DstOut : SKBlendMode.SrcOver
        };
        if (Tool >= Tool.Line) PaintTools.DrawShape(canvas, Tool, start, last, paint, FillShapes);
        else if (Tool == Tool.Brush) BrushStrokes.Draw(canvas, BrushStyle, path!, paint);
        else if (path!.PointCount > 1) canvas.DrawPath(path, paint);
        else canvas.DrawPoint(start, paint);
        imageDirty = true;
    }

    private void MovePreview()
    {
        var src = movingFrom!.Value;
        int dx = (int)Math.Round(last.X - start.X), dy = (int)Math.Round(last.Y - start.Y);
        dx = Math.Clamp(dx, -src.Left, doc.Width - src.Right);
        dy = Math.Clamp(dy, -src.Top, doc.Height - src.Bottom);
        var dest = new SKRectI(src.Left + dx, src.Top + dy, src.Right + dx, src.Bottom + dy);
        Selection = dest;
        using var canvas = new SKCanvas(preview!);
        ResetPreview(canvas);
        using var clear = new SKPaint { BlendMode = SKBlendMode.Clear };
        EraseArea(canvas, src, clear);
        canvas.DrawBitmap(movePixels!, dest.Left, dest.Top);
        imageDirty = true;
    }

    private SKRectI ResizeBounds()
    {
        var (hx, hy) = handle!.Value;
        int dx = (int)Math.Round(last.X - start.X), dy = (int)Math.Round(last.Y - start.Y);
        return new(hx < 0 ? Math.Min(dx, doc.Width - 1) : 0, hy < 0 ? Math.Min(dy, doc.Height - 1) : 0,
            hx > 0 ? Math.Max(1, doc.Width + dx) : doc.Width, hy > 0 ? Math.Max(1, doc.Height + dy) : doc.Height);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (pointer != e.Pointer || e.InitialPressMouseButton != (rightGesture ? MouseButton.Right : MouseButton.Left)) return;
        var position = e.GetPosition(this);
        ContinueGesture(position, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
        if (pointer == null) return;
        if (pendingRightPress.HasValue)
        {
            Cancel();
            PrepareContextTarget(Pixel(position));
            ContextMenu?.Open(this);
            return;
        }
        if (originalGeometry != null)
        {
            originalGeometry.Dispose();
            originalGeometry = null;
            if (preview != null)
            {
                var edited = preview;
                preview = null;
                editableShape!.LayerPixels = edited;
                doc.ReplaceActive(edited);
            }
        }
        else if (handle != null)
        {
            var bounds = ResizeBounds();
            if (PaintDocument.ValidSize(bounds.Width, bounds.Height, doc.Layers.Count))
            {
                if (bounds.Width != doc.Width || bounds.Height != doc.Height)
                {
                    ClearSelection();
                    var background = doc.Layers[0];
                    doc.Transform(bounds.Width, bounds.Height, (c, b) =>
                    {
                        if (background.Pixels == b && background.Name == "背景")
                        {
                            using var fill = new SKPaint { Color = SKColors.White };
                            c.Save();
                            c.ClipRect(new SKRect(-bounds.Left, -bounds.Top, b.Width - bounds.Left, b.Height - bounds.Top), SKClipOperation.Difference);
                            c.DrawPaint(fill); c.Restore();
                        }
                        c.DrawBitmap(b, -bounds.Left, -bounds.Top);
                    });
                }
            }
            else Message?.Invoke("畫布尺寸超過可編輯範圍。");
        }
        else if (Tool == Tool.Text)
        {
            var area = DragBox();
            Cancel();
            TextRequested?.Invoke(area, rightGesture);
            return;
        }
        else if (preview != null && (movingFrom == null || movingFrom != Selection) &&
            (Tool < Tool.Line || SKPoint.Distance(start,last) * zoom >= 2))
        {
            var finished = preview;
            preview = null;
            if (Tool >= Tool.Line) RememberShape(finished);
            doc.ReplaceActive(finished);
        }
        if (selectionPath != null && movingFrom is { } previous && Selection is { } destination)
            selectionPath.Offset(destination.Left - previous.Left, destination.Top - previous.Top);
        movingFrom = null;
        Cancel();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (pointer != null) Cancel();
    }

    public void Cancel()
    {
        var captured = pointer;
        pointer = null;
        pendingRightPress = null;
        captured?.Capture(null);
        if (originalGeometry != null)
        {
            if (editableShape is { } shape)
            {
                shape.Geometry.Dispose();
                shape.Geometry = originalGeometry;
            }
            else originalGeometry.Dispose();
            originalGeometry = null;
            SelectionChanged?.Invoke();
        }
        preview?.Dispose(); preview = null;
        path?.Dispose(); path = null;
        movePixels?.Dispose(); movePixels = null;
        handle = null;
        CanvasSizeChanged?.Invoke(doc.Width, doc.Height);
        if (movingFrom != null) { Selection = movingFrom; movingFrom = null; SelectionChanged?.Invoke(); }
        imageDirty = true;
        InvalidateVisual();
    }

    public void ClearSelection()
    {
        FinishShape();
        selectionPath?.Dispose(); selectionPath = null;
        Selection = null;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void SelectAll() => SelectRectangle(new SKRectI(0, 0, doc.Width, doc.Height));

    public void SelectRectangle(SKRectI area)
    {
        selectionPath?.Dispose(); selectionPath = null;
        Selection = area;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void DeleteSelection()
    {
        if (editableShape is { } shape)
        {
            var restored = shape.Background.Copy();
            FinishShape();
            doc.ReplaceActive(restored);
            return;
        }
        if (Selection is not { } area || !doc.Active.Visible) return;
        var bitmap = doc.Active.Pixels.Copy();
        using (var canvas = new SKCanvas(bitmap))
        using (var clear = new SKPaint { BlendMode = SKBlendMode.Clear })
            EraseArea(canvas, area, clear);
        doc.ReplaceActive(bitmap);
        ClearSelection();
    }

    public void Dispose()
    {
        Cancel();
        FinishShape();
        doc.Changed -= RefreshDocument;
        display?.Dispose();
        checker.Dispose(); selectionPath?.Dispose();
    }
}
