using SkiaSharp;

namespace MiniPaint.Drawing;

internal enum BrushKind { Round, Tapered, Calligraphy, Spray, Oil, Crayon, Marker, Pencil, Watercolor }

internal static class BrushStrokes
{
    public static readonly string[] Labels = ["筆刷", "毛筆刷", "毛筆", "噴槍", "油畫筆刷", "蠟筆", "標記", "模擬鉛筆", "水彩筆刷"];

    public static void Draw(SKCanvas canvas, BrushKind kind, SKPath path, SKPaint basePaint)
    {
        using var paint = basePaint.Clone();
        var points = path.Points;
        float width = paint.StrokeWidth;
        if (kind == BrushKind.Round || kind == BrushKind.Marker)
        {
            if (kind == BrushKind.Marker)
            {
                paint.Color = paint.Color.WithAlpha((byte)(paint.Color.Alpha * .55));
                paint.StrokeCap = SKStrokeCap.Square;
            }
            if (points.Length == 1) canvas.DrawPoint(points[0], paint); else canvas.DrawPath(path, paint);
            return;
        }
        using var measure = new SKPathMeasure(path);
        float length = measure.Length;
        float step = Math.Max(.75f, width / 12);
        var random = new Random(1979);
        var color = paint.Color;
        paint.Style = SKPaintStyle.Fill;
        for (float d = 0; d < length + step; d += step)
        {
            var pos = points[0];
            if (length > 0) measure.GetPosition(Math.Min(d, length), out pos);
            float t = length < 1 ? .5f : Math.Clamp(d / length, 0, 1);
            switch (kind)
            {
                case BrushKind.Tapered:
                    canvas.DrawCircle(pos, width * (.06f + .44f * MathF.Sin(t * MathF.PI)), paint);
                    break;
                case BrushKind.Calligraphy:
                    paint.StrokeWidth = Math.Max(1, width / 5);
                    canvas.DrawLine(pos.X - width * .34f, pos.Y + width * .34f,
                        pos.X + width * .34f, pos.Y - width * .34f, paint);
                    break;
                case BrushKind.Watercolor:
                    paint.Color = color.WithAlpha((byte)(color.Alpha * .045));
                    canvas.DrawCircle(pos, width * (.42f + .08f * random.NextSingle()), paint);
                    break;
                case BrushKind.Oil:
                    paint.Color = color.WithAlpha((byte)(color.Alpha * .72));
                    canvas.DrawOval(pos.X, pos.Y, width / 2, width / 3, paint);
                    for (int i = 0; i < 3; i++)
                    {
                        float offset = width * (random.NextSingle() - .5f) * .62f;
                        paint.Color = new SKColor((byte)((color.Red + 255) / 2), (byte)((color.Green + 255) / 2),
                            (byte)((color.Blue + 255) / 2), (byte)(color.Alpha / 7));
                        canvas.DrawCircle(pos.X, pos.Y + offset, Math.Max(.5f, width / 24), paint);
                    }
                    break;
                default:
                    float radius = width * (kind == BrushKind.Pencil ? .28f : .5f);
                    int grains = kind == BrushKind.Spray ? 8 : 18;
                    for (int i = 0; i < grains; i++)
                    {
                        float r = MathF.Sqrt(random.NextSingle()) * radius, a = random.NextSingle() * MathF.Tau;
                        paint.Color = color.WithAlpha((byte)(color.Alpha * (.18f + random.NextSingle() * .56f)));
                        canvas.DrawCircle(pos.X + r * MathF.Cos(a), pos.Y + r * MathF.Sin(a),
                            Math.Max(.45f, width / (kind == BrushKind.Crayon ? 17 : 30)), paint);
                    }
                    break;
            }
        }
    }
}
