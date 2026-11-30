using SkiaSharp;
using System.Text;

namespace MiniPaint.Drawing;

internal enum Tool
{
    Brush, Pencil, Eraser, Bucket, Picker, Text, Zoom, Select,
    Line, Curve, Oval, Rectangle, RoundedRect, Triangle, RightTriangle, Diamond,
    Pentagon, Hexagon, RightArrow, LeftArrow, UpArrow, DownArrow, Sparkle, Star,
    Heart, Speech, Lightning, SlantedRect, Starburst, OvalSpeech, Cloud
}

internal sealed record Shape(Tool Tool, string Label, string Path);

internal static class PaintTools
{
    // A shared 20 × 20 outline keeps the gallery and the actual drawn shape in sync.
    public static readonly Shape[] Shapes =
    [
        new(Tool.Line, "直線", "M0 0 L20 20"),
        new(Tool.Curve, "曲線", "M0 20 C8 20 2 0 10 0 C17 0 12 19 20 19"),
        new(Tool.Oval, "橢圓形", "M10 0 A10 10 0 1 1 9.99 0 Z"),
        new(Tool.Rectangle, "矩形", "M0 0 H20 V20 H0 Z"),
        new(Tool.RoundedRect, "圓角矩形", "M4 0 H16 Q20 0 20 4 V16 Q20 20 16 20 H4 Q0 20 0 16 V4 Q0 0 4 0 Z"),
        new(Tool.SlantedRect, "平行四邊形", "M6 0 H20 L14 20 H0 Z"),
        new(Tool.Triangle, "三角形", "M10 0 L20 20 H0 Z"),
        new(Tool.RightTriangle, "直角三角形", "M0 0 L20 20 H0 Z"),
        new(Tool.Diamond, "菱形", "M10 0 L20 10 L10 20 L0 10 Z"),
        new(Tool.Pentagon, "五邊形", "M10 0 L20 8 L16 20 H4 L0 8 Z"),
        new(Tool.Hexagon, "六邊形", "M10 0 L20 5 V15 L10 20 L0 15 V5 Z"),
        new(Tool.RightArrow, "向右箭頭", "M0 5 H11 V0 L20 10 L11 20 V15 H0 Z"),
        new(Tool.LeftArrow, "向左箭頭", "M20 5 H9 V0 L0 10 L9 20 V15 H20 Z"),
        new(Tool.UpArrow, "向上箭頭", "M5 20 V9 H0 L10 0 L20 9 H15 V20 Z"),
        new(Tool.DownArrow, "向下箭頭", "M5 0 V11 H0 L10 20 L20 11 H15 V0 Z"),
        new(Tool.Sparkle, "四角星形", "M10 0 Q11 9 20 10 Q11 11 10 20 Q9 11 0 10 Q9 9 10 0 Z"),
        new(Tool.Star, "五角星形", "M10 0 L13 7 L20 7.5 L15 12.5 L16.5 20 L10 16 L3.5 20 L5 12.5 L0 7.5 L7 7 Z"),
        new(Tool.Starburst, "六角星形", "M10 0 L13 6 L20 4 L16 10 L20 16 L13 14 L10 20 L7 14 L0 16 L4 10 L0 4 L7 6 Z"),
        new(Tool.OvalSpeech, "橢圓對話框", "M3 13 C-4 4 5 0 11 0 C25 0 23 16 12 16 L4 20 L6 15 Z"),
        new(Tool.Cloud, "雲朵對話框", "M4 14 C-2 14 -1 8 2 7 C0 3 6 1 8 3 C11 -1 16 0 17 3 C21 2 23 8 19 10 C22 14 17 17 12 15 L4 20 L6 15 Z"),
        new(Tool.Lightning, "閃電", "M1 0 H10 L13 8 H17 L20 20 L8 11 H11 Z"),
        new(Tool.Heart, "愛心", "M10 20 C7 16 0 11 0 6 C0 -1 7 -2 10 4 C13 -2 20 -1 20 6 C20 11 13 16 10 20 Z"),
        new(Tool.Speech, "對話框", "M4 0 H16 Q20 0 20 4 V11 Q20 15 16 15 H10 L3 20 L4 15 Q0 15 0 11 V4 Q0 0 4 0 Z")
    ];

    public static string Name(Tool tool) => tool switch
    {
        Tool.Brush => "筆刷", Tool.Pencil => "鉛筆", Tool.Eraser => "橡皮擦", Tool.Bucket => "填滿色彩",
        Tool.Picker => "色彩選擇器", Tool.Text => "文字", Tool.Zoom => "放大鏡", Tool.Select => "矩形選取",
        _ => Shapes.First(s => s.Tool == tool).Label
    };

    public static void DrawShape(SKCanvas canvas, Tool tool, SKPoint a, SKPoint b, SKPaint paint, bool fill)
    {
        if (tool == Tool.Line)
        {
            canvas.DrawLine(a, b, paint);
            return;
        }
        var box = new SKRect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        using var path = SKPath.ParseSvgPathData(Shapes.First(s => s.Tool == tool).Path);
        path.Transform(SKMatrix.CreateScaleTranslation(box.Width / 20, box.Height / 20, box.Left, box.Top));
        paint.Style = fill && tool != Tool.Curve ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Stroke;
        canvas.DrawPath(path, paint);
    }

    public static bool Flood(SKBitmap bitmap, int x, int y, SKColor color)
    {
        using var pixmap = bitmap.PeekPixels();
        var pixels = pixmap.GetPixelSpan<uint>();
        int width = bitmap.Width, height = bitmap.Height, index = y * width + x;
        uint target = pixels[index];
        using (var canvas = new SKCanvas(bitmap))
        using (var fill = new SKPaint { Color = color })
            canvas.DrawRect(x, y, 1, 1, fill);
        var replacement = pixels[index];
        if (target == replacement) return false;
        pixels[index] = target;

        var seeds = new Stack<int>();
        seeds.Push(index);
        while (seeds.TryPop(out int seed))
        {
            if (pixels[seed] != target) continue;
            int row = seed / width, left = seed % width, right = left;
            while (left > 0 && pixels[row * width + left - 1] == target) left--;
            while (right + 1 < width && pixels[row * width + right + 1] == target) right++;
            pixels.Slice(row * width + left, right - left + 1).Fill(replacement);
            QueueRuns(pixels, seeds, row - 1, width, height, left, right, target);
            QueueRuns(pixels, seeds, row + 1, width, height, left, right, target);
        }
        bitmap.NotifyPixelsChanged();
        return true;
    }

    private static void QueueRuns(Span<uint> pixels, Stack<int> seeds, int row, int width, int height,
        int left, int right, uint target)
    {
        if (row < 0 || row >= height) return;
        bool inRun = false;
        for (int x = left; x <= right; x++)
        {
            int i = row * width + x;
            bool match = pixels[i] == target;
            if (match && !inRun) seeds.Push(i);
            inRun = match;
        }
    }

    public static void DrawText(SKCanvas canvas, SKPoint topLeft, string text, float size, SKColor color)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true, TextSize = size };
        float y = topLeft.Y + size;
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            float x = topLeft.X;
            foreach (var rune in line.EnumerateRunes())
            {
                using var face = SKFontManager.Default.MatchCharacter(rune.Value);
                paint.Typeface = face ?? SKTypeface.Default;
                var glyph = rune.ToString();
                canvas.DrawText(glyph, x, y, paint);
                x += paint.MeasureText(glyph);
            }
            y += size * 1.3f;
        }
    }
}
