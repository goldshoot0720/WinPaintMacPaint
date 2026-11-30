using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;

namespace MiniPaint.UI;

internal sealed class CanvasTextEditor : Grid
{
    private const double Inset = 3;
    private readonly Canvas host;
    private readonly TextBox input = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        Padding = new Thickness(0),
        Margin = new Thickness(Inset),
        BorderThickness = new Thickness(0),
        MinWidth = 0,
        MinHeight = 0,
        VerticalContentAlignment = VerticalAlignment.Top,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Background = Brushes.Transparent
    };
    private readonly Canvas decorations = new() { IsHitTestVisible = false, ClipToBounds = true };
    private readonly Size canvasSize;
    private double x, y, angle, zoom = 1;
    private bool underline, strike;
    private Action? applyDrag;

    public bool HasText => !string.IsNullOrEmpty(input.Text);
    public void FocusInput() => input.Focus();

    public CanvasTextEditor(Canvas host, SKRectI box, Size canvasSize)
    {
        this.host = host;
        this.canvasSize = canvasSize;
        x = box.Left; y = box.Top; Width = box.Width; Height = box.Height;
        RenderTransformOrigin = RelativePoint.TopLeft;
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundFocused", "TextControlBackgroundPointerOver",
            "TextControlBorderBrush", "TextControlBorderBrushFocused", "TextControlBorderBrushPointerOver" })
            input.Resources[key] = Brushes.Transparent;
        ScrollViewer.SetHorizontalScrollBarVisibility(input, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(input, Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden);
        Children.Add(input);
        Children.Add(decorations);
        Children.Add(new Rectangle
        {
            Stroke = Brushes.DimGray,
            StrokeThickness = 1,
            StrokeDashArray = [4, 3],
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        });
        foreach (int side in new[] { -1, 1 })
        {
            AddHandle(side, 0, move: true);
            AddHandle(0, side, move: true);
        }
        for (int row = -1; row <= 1; row++)
            for (int col = -1; col <= 1; col++)
                if (col != 0 || row != 0) AddHandle(col, row);
        AddHandle(0, -1, rotate: true);
        input.TextChanged += (_, _) => FitTextHeight();
        input.LayoutUpdated += (_, _) => UpdateDecorations();
    }

    public void SetZoom(double value)
    {
        zoom = value;
        Canvas.SetLeft(this, PaintSurface.Edge + x * zoom);
        Canvas.SetTop(this, PaintSurface.Edge + y * zoom);
        var center = new Point(Width / 2, Height / 2);
        RenderTransform = new MatrixTransform(Matrix.CreateTranslation(-center.X, -center.Y) * Matrix.CreateRotation(angle * Math.PI / 180)
            * Matrix.CreateTranslation(center.X, center.Y) * Matrix.CreateScale(zoom, zoom));
    }

    private void AddHandle(int col, int row, bool move = false, bool rotate = false)
    {
        var control = new Border
        {
            Width = move && col == 0 ? double.NaN : move ? 4 : 6,
            Height = move && row == 0 ? double.NaN : move ? 4 : 6,
            Background = move ? Brushes.Transparent : Brushes.White,
            BorderBrush = Brushes.DimGray,
            BorderThickness = new Thickness(move ? 0 : 1),
            CornerRadius = new CornerRadius(rotate ? 4 : 0),
            HorizontalAlignment = col < 0 ? HorizontalAlignment.Left : col > 0 ? HorizontalAlignment.Right : move ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
            VerticalAlignment = row < 0 ? VerticalAlignment.Top : row > 0 ? VerticalAlignment.Bottom : move ? VerticalAlignment.Stretch : VerticalAlignment.Center,
            Margin = new Thickness(col < 0 ? -2 : 0, rotate ? -16 : row < 0 ? -2 : 0, col > 0 ? -2 : 0, row > 0 ? -2 : 0),
            Cursor = new Cursor(move ? StandardCursorType.SizeAll : rotate ? StandardCursorType.Hand :
                col == 0 ? StandardCursorType.SizeNorthSouth : row == 0 ? StandardCursorType.SizeWestEast :
                row == col ? StandardCursorType.TopLeftCorner : StandardCursorType.TopRightCorner)
        };
        Point lastPoint = default;
        control.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
            var start = lastPoint = e.GetPosition(host);
            double left = x, top = y, w = Width, h = Height, initialAngle = angle;
            double rad = initialAngle * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
            applyDrag = () =>
            {
                double dx = (lastPoint.X - start.X) / zoom, dy = (lastPoint.Y - start.Y) / zoom;
                if (rotate)
                {
                    double cx = PaintSurface.Edge + (left + w / 2) * zoom, cy = PaintSurface.Edge + (top + h / 2) * zoom;
                    angle = initialAngle + (Math.Atan2(lastPoint.Y - cy, lastPoint.X - cx) - Math.Atan2(start.Y - cy, start.X - cx)) * 180 / Math.PI;
                }
                else if (move)
                {
                    x = Math.Clamp(left + dx, 0, canvasSize.Width - w);
                    y = Math.Clamp(top + dy, 0, canvasSize.Height - h);
                }
                else
                {
                    Width = Math.Clamp(Math.Round(w + col * (dx * cos + dy * sin)), Math.Min(12, canvasSize.Width), canvasSize.Width);
                    Height = Math.Clamp(Math.Round(h + row * (dy * cos - dx * sin)), Math.Min(12, canvasSize.Height), canvasSize.Height);
                    double shiftX = col * (Width - w) / 2, shiftY = row * (Height - h) / 2;
                    x = Math.Clamp(left + (w - Width) / 2 + shiftX * cos - shiftY * sin, 0, canvasSize.Width - Width);
                    y = Math.Clamp(top + (h - Height) / 2 + shiftX * sin + shiftY * cos, 0, canvasSize.Height - Height);
                }
                SetZoom(zoom);
            };
            e.Pointer.Capture(control);
            e.Handled = true;
        };
        control.PointerMoved += (_, e) => { if (e.Pointer.Captured == control) { lastPoint = e.GetPosition(host); applyDrag?.Invoke(); } };
        control.PointerReleased += (_, e) =>
        {
            if (e.Pointer.Captured != control) return;
            lastPoint = e.GetPosition(host); applyDrag?.Invoke();
            if (!move && !rotate) FitTextHeight();
            e.Pointer.Capture(null); FocusInput(); e.Handled = true;
        };
        control.PointerCaptureLost += (_, _) => applyDrag = null;
        Children.Add(control);
    }

    public void Format(FontFamily font, double size, bool bold, bool italic, bool underline, bool strike,
        TextAlignment align, IBrush foreground, IBrush background)
    {
        input.FontFamily = font; input.FontSize = size; input.FontWeight = bold ? FontWeight.Bold : FontWeight.Normal;
        input.FontStyle = italic ? FontStyle.Italic : FontStyle.Normal; input.TextAlignment = align;
        input.Foreground = foreground; input.CaretBrush = foreground; Background = background;
        this.underline = underline; this.strike = strike;
        FitTextHeight();
        UpdateDecorations();
    }

    private void FitTextHeight()
    {
        if (!HasText) return;
        var block = FormattedBlock();
        block.Measure(new Size(Width, double.PositiveInfinity));
        double needed = Math.Min(canvasSize.Height, Math.Ceiling(block.DesiredSize.Height));
        if (needed <= Height) return;
        Height = needed;
        y = Math.Min(y, canvasSize.Height - Height);
        SetZoom(zoom);
    }

    private void UpdateDecorations()
    {
        var lines = new List<(Point Start, Point End)>();
        if ((underline || strike) && input.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } presenter &&
            presenter.TranslatePoint(default, this) is { } origin)
        {
            double top = origin.Y;
            foreach (var line in presenter.TextLayout.TextLines)
            {
                void Add(double height) => lines.Add((new(origin.X + line.Start, top + height), new(origin.X + line.Start + line.Width, top + height)));
                if (underline) Add(line.Baseline + 1);
                if (strike) Add(line.Baseline - input.FontSize * .3);
                top += line.Height;
            }
        }
        while (decorations.Children.Count > lines.Count) decorations.Children.RemoveAt(decorations.Children.Count - 1);
        for (int i = 0; i < lines.Count; i++)
        {
            if (decorations.Children.Count == i) decorations.Children.Add(new Line());
            var line = (Line)decorations.Children[i];
            line.StartPoint = lines[i].Start; line.EndPoint = lines[i].End; line.Stroke = input.Foreground;
            line.StrokeThickness = Math.Max(1, input.FontSize / 16);
        }
    }

    private TextBlock FormattedBlock()
    {
        var marks = new TextDecorationCollection();
        if (underline) marks.Add(TextDecorations.Underline[0]);
        if (strike) marks.Add(TextDecorations.Strikethrough[0]);
        return new TextBlock
        {
            Text = input.Text,
            FontFamily = input.FontFamily,
            FontSize = input.FontSize,
            FontWeight = input.FontWeight,
            FontStyle = input.FontStyle,
            TextAlignment = input.TextAlignment,
            Foreground = input.Foreground,
            Background = Background,
            TextDecorations = marks,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(Inset),
            Width = Width,
            ClipToBounds = true
        };
    }

    public void DrawOn(SKCanvas canvas)
    {
        var block = FormattedBlock();
        block.Height = Height;
        var size = new Size(Width, Height);
        block.Measure(size); block.Arrange(new Rect(size));
        using var target = new RenderTargetBitmap(new PixelSize((int)Width, (int)Height), new Vector(96, 96));
        target.Render(block);
        using var encoded = new MemoryStream();
        target.Save(encoded);
        encoded.Position = 0;
        using var pixels = SKBitmap.Decode(encoded);
        canvas.Save();
        canvas.Translate((float)x, (float)y);
        canvas.RotateDegrees((float)angle, (float)Width / 2, (float)Height / 2);
        canvas.DrawBitmap(pixels, 0, 0);
        canvas.Restore();
    }
}
