using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;

namespace MiniPaint.UI;

internal static class Icons
{
    private sealed record Glyph(string Line, string? Accent = null, string? Fill = null);
    private static readonly Dictionary<string, Glyph> Glyphs = new()
    {
        ["save"] = new("M4 3.8 H17 L20.4 7.2 V20 H4 Z M8 4 V10 H16 V4 M8 20 V13 H16 V20"),
        ["open"] = new("M2.5 18 V6 Q2.5 4.5 4 4.5 H10 L12 7 H19 V9 M3 19 L6 9.5 H22 L18.5 19 Z"),
        ["undo"] = new("M9 4 L3.5 9.5 L9 15 M4.5 9.5 H13 C22 9.5 22 19.5 13 20"),
        ["paste"] = new("M8 4 H5 V21 H18 V18 M9 2 H15 V6 H9 Z M15 4 H18 V7 M10 9 H21 V21 H10 Z"),
        ["invert"] = new("M3 3 H15 V15 H3 Z M9 9 H21 V21 H9 Z", "M9 9 H15 V15 H9 Z", "#24323A"),
        ["alignLeft"] = new("M2 5 H22 M2 12 H15 M2 19 H22"),
        ["alignCenter"] = new("M2 5 H22 M6 12 H18 M2 19 H22"),
        ["alignRight"] = new("M2 5 H22 M9 12 H22 M2 19 H22"),
        ["redo"] = new("M15 4 L20.5 9.5 L15 15 M19.5 9.5 H11 C2 9.5 2 19.5 11 20"),
        ["select"] = new("M2 8 V2 H8 M11 2 H14 M17 2 H22 V8 M22 11 V14 M22 17 V22 H16 M13 22 H10 M7 22 H2 V16 M2 13 V11"),
        ["crop"] = new("M6 2 V17 Q6 18 7 18 H22 M2 6 H16 Q18 6 18 8 V22"),
        ["rotate"] = new("M8 7 C10 2 16 3 18 7 M18 3 V7 H14 M4 15 L18.5 9 V20 H4 Z", "M4 15 L18.5 9 V20 H4 Z", "#9DCFEA"),
        ["flip"] = new("M12 2 V5 M12 8 V11 M12 14 V17 M12 20 V22 M3 18 L9 7 V18 Z M21 18 L15 7 V18 Z", "M3 18 L9 7 V18 Z", "#93C8E4"),
        ["size"] = new("M3 10 V3 H9 M12 3 H16 M19 3 H21 V6 M21 9 V13 M16 21 H21 V16 M3 12 H12 V21 H3 Z M12 12 L18 6 M14 6 H18 V10", "M3 12 H12 V21 H3 Z", "#C6E6F7"),
        ["pencil"] = new("M3 20.7 L4.3 15.8 L16.8 3.3 Q18.2 1.9 19.8 3.4 L21 4.6 Q22 5.8 20.7 7.2 L8 19.6 Z M4.5 15.6 L8 19 M15.2 5 L19 8.8", "M4.5 15.6 L15.2 5 L19 8.8 L8 19 Z", "#EFC66C"),
        ["eraser"] = new("M3 14 L13.5 3.5 Q14.7 2.3 16 3.6 L21 8.6 Q22 9.8 20.7 11 L11 21 H9.8 Z M7 10 L15 17.8 M11 21 H21", "M7 10 L13.5 3.5 Q14.7 2.3 16 3.6 L21 8.6 Q22 9.8 20.7 11 L14.6 17.4 Z", "#F0A4AB"),
        ["bucket"] = new("M3 11 L11.5 2.5 L20 11 L11.5 19.5 Z M6 2 L12 8 M18.4 18 Q20 15.5 20 14 Q24 18.7 21 20.7 Q18.8 21.4 18.4 19 Z", "M3 11 H20 L11.5 19.5 Z", "#91C5E9"),
        ["picker"] = new("M4.2 16.4 L13.2 7.4 L17 11.2 L8 20 L3 21 Z M12 6 L18.4 12.4 M14.5 7.2 L18.1 3.6 Q19.5 2 21.2 3.8 Q22.5 5 21 6.7 L17.2 10.5 Z", "M14.5 7.2 L18.1 3.6 Q19.5 2 21.2 3.8 Q22.5 5 21 6.7 L17.2 10.5 Z", "#4FA7E6"),
        ["text"] = new("M3 20 H8 M16 20 H21 M5 19.5 L12 3 L19 19.5 M8 14 H16"),
        ["zoom"] = new("M16.5 10 A6.5 6.5 0 1 1 3.5 10 A6.5 6.5 0 1 1 16.5 10 Z M15 15 L21 21 M7 10 H13 M10 7 V13"),
        ["minuszoom"] = new("M16.5 10 A6.5 6.5 0 1 1 3.5 10 A6.5 6.5 0 1 1 16.5 10 Z M15 15 L21 21 M7 10 H13"),
        ["brush"] = new("M5 2 H19 L17.8 10 Q17.5 13 14 14.5 L13 21 Q12 24 11 21 L10 14.5 Q6.5 13 6.2 10 Z M6 8 H18 M8 3 V6 M11 3 V5.5 M14 3 V6", "M6.6 8.5 H17.5 L16.9 11.7 L14 14 L12.5 21 L11 21 L10 14 L7.2 12 Z", "#A9A398"),
        ["width"] = new("M3 6 C9 5 15 10 21 8 M3 10 C9 9 15 14 21 12 M3 14 C9 13 15 18 21 16 M3 18 C9 17 15 22 21 20"),
        ["opacity"] = new("M12 2 C10 6 4 11 4 15.5 A8 8 0 0 0 20 15.5 C20 11 14 6 12 2 Z", "M4.3 14 H19.7 C21 25 3 25 4.3 14 Z", "#687277"),
        ["layers"] = new("M2 8 L12 3 L22 8 L12 13 Z M2 12 L12 17 L22 12 M2 16 L12 21 L22 16", "M2 8 L12 3 L22 8 L12 13 Z", "#DFEFFF"),
        ["down"] = new("M6 9 L12 15 L18 9"), ["up"] = new("M6 15 L12 9 L18 15"),
        ["pointer"] = new("M5 2.5 L18 14.5 L11.4 15 L8 21 Z"),
        ["fit"] = new("M3 9 V4 H8 M16 4 H21 V9 M21 15 V20 H16 M8 20 H3 V15 M7 8 H17 V16 H7 Z"),
        ["canvas"] = new("M3 5 H21 V19 H3 Z M1 3 L5 7 M19 17 L23 21 M19 7 L23 3 M1 21 L5 17"),
        ["stroke"] = new("M3 18 L6 13 L16 3 L21 8 L11 18 Z M3 21 H21"),
        ["plus"] = new("M12 4 V20 M4 12 H20"), ["minus"] = new("M4 12 H20"),
        ["trash"] = new("M3 6 H21 M9 6 V3 H15 V6 M6 6 L7 21 H17 L18 6 M10 10 V17 M14 10 V17"),
        ["eye"] = new("M1 12 Q12 -3 23 12 Q12 27 1 12 Z M15 12 A3 3 0 1 1 9 12 A3 3 0 1 1 15 12 Z"),
        ["hidden"] = new("M2 3 L22 21 M4 9 L1 12 Q10 24 18 17 M8 6 Q16 2 23 12 L20 15"),
    };

    public static Control Make(string key, double size = 19)
    {
        var glyph = Glyphs[key];
        var canvas = new Canvas { Width = 24, Height = 24 };
        if (glyph.Accent != null)
            canvas.Children.Add(new Path { Data = Geometry.Parse(glyph.Accent), Fill = Brush.Parse(glyph.Fill!) });
        canvas.Children.Add(new Path { Data = Geometry.Parse(glyph.Line), Stroke = Brush.Parse("#24323A"),
            StrokeThickness = 1.45, StrokeLineCap = PenLineCap.Round });
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    public static Control Shape(string geometry)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        var path = new Path { Data = Geometry.Parse(geometry), Stroke = Brush.Parse("#293336"),
            StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round };
        Canvas.SetLeft(path, 2); Canvas.SetTop(path, 2);
        canvas.Children.Add(path);
        return new Viewbox { Width = 16, Height = 16, Child = canvas };
    }
}
