using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MiniPaint;
using MiniPaint.Drawing;
using MiniPaint.UI;
using SkiaSharp;

internal static class Program
{
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Console.WriteLine($"PASS {label}");
    }

    [STAThread]
    private static void Main(string[] args)
    {
        using var doc = PaintDocument.Blank(64, 32);
        doc.AddLayer();
        var dots = doc.Active.Pixels.Copy();
        dots.SetPixel(12, 10, SKColors.Blue);
        Check(PaintTools.Flood(dots, 0, 0, SKColors.Red) && dots.GetPixel(12, 10) == SKColors.Blue &&
            dots.GetPixel(63, 31) == SKColors.Red, "flood fill preserves region boundaries");
        doc.ReplaceActive(dots);
        doc.MarkSaved();
        doc.ToggleLayer(1);
        using (var flat = doc.Flatten(SKColors.Transparent))
            Check(flat.GetPixel(3, 3) == SKColors.White, "hidden layer is excluded");
        doc.Undo();
        Check(!doc.Dirty && doc.Layers[1].Visible, "undo restores the saved revision");
        doc.Redo();
        Check(doc.Dirty && !doc.Layers[1].Visible, "redo restores visibility");
        using var file = new MemoryStream();
        PaintFiles.Write(doc, file, "layers.wpaint"); file.Position = 0;
        using var loaded = PaintFiles.Read(file, "layers.wpaint");
        Check(loaded.Layers.Count == 2 && !loaded.Active.Visible && loaded.ActiveIndex == 1 &&
            loaded.Active.Pixels.GetPixel(12, 10) == SKColors.Blue, "project retains layers and their pixels");
        doc.Undo();
        foreach (var ext in new[] { "png", "jpg" })
        {
            using var output = new MemoryStream();
            PaintFiles.Write(doc, output, $"image.{ext}");
            output.Position = 0;
            using var roundTrip = PaintFiles.Read(output, $"image.{ext}");
            var c = roundTrip.Active.Pixels.GetPixel(2, 2);
            Check(roundTrip.Width == 64 && roundTrip.Height == 32 && c.Red > 220 && c.Blue < 30, $"{ext} round trip");
        }
        foreach (var format in ImageFormat.All)
        {
            using var output = new MemoryStream();
            var name = "format" + format.Extensions[0];
            PaintFiles.Write(doc, output, name, format);
            if (format.Bits > 0)
                Check(BitConverter.ToUInt16(output.ToArray(), 28) == format.Bits, $"BMP header {format.Bits} bpp");
            output.Position = 0;
            using var restored = PaintFiles.Read(output, name);
            Check(restored.Width == doc.Width && restored.Height == doc.Height, $"open saved {format.Picker.Name}");
        }
        foreach (var shape in PaintTools.Shapes)
        {
            using var bitmap = PaintDocument.Bitmap(42, 32, SKColors.White);
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { Color = SKColors.Blue, StrokeWidth = 3, Style = SKPaintStyle.Stroke };
            PaintTools.DrawShape(canvas, shape.Tool, new(4, 6), new(37, 27), paint, false);
            Check(bitmap.Pixels.Any(c => c == SKColors.Blue), $"render {shape.Tool}");
        }

        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Check(window.WindowState == WindowState.Normal && window.ClientSize == new Size(960, 600),
            "main window opens at its normal drawing size");
        var paper = window.GetVisualDescendants().OfType<PaintSurface>().Single();
        var zoomControls = window.FindControl<StackPanel>("ZoomControls")!;
        Check(paper.Zoom == 0.5 && zoomControls.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "50%")
            && zoomControls.Children.OfType<Slider>().Single().Value == -1, "canvas and zoom controls start at 50%");
        window.Width = 1360;
        window.Height = 860;
        Dispatcher.UIThread.RunJobs();
        Check(paper.Zoom == 0.5, "resizing the window preserves the default zoom");
        var mod = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        Keypress(PhysicalKey.Digit0, mod);
        Check(paper.Zoom == 1, "actual size sets the zoom to 100%");
        Keypress(PhysicalKey.N, mod);
        Dispatcher.UIThread.RunJobs();
        Check(paper.Zoom == 0.5, "a new document resets the zoom to 50%");
        var fitButton = zoomControls.Children.OfType<Button>().Single(b => AutomationProperties.GetName(b) == "符合視窗大小");
        fitButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var origin = paper.TranslatePoint(new Point(5, 5), window)!.Value;
        Check(origin.X > 50 && origin.Y > 100 && paper.Zoom > .8, "canvas is centered below the ribbon");
        if (args.Length == 1)
        {
            using var capture = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Window capture failed");
            capture.Save(args[0]);
        }
        Point At(double x, double y) => origin + new Vector(x * paper.Zoom, y * paper.Zoom);
        void Stroke(Point from, Point to)
        {
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to);
            window.MouseUp(to, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        void Keypress(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
        {
            window.KeyPressQwerty(key, mods);
            window.KeyReleaseQwerty(key, mods);
        }
        var ribbonButtons = window.FindControl<StackPanel>("Ribbon")!.GetVisualDescendants().OfType<Button>().ToList();
        foreach (var shape in PaintTools.Shapes)
        {
            var button = ribbonButtons.Single(b => AutomationProperties.GetName(b) == shape.Label);
            var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseMove(center);
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Check(paper.Tool == shape.Tool, $"select {shape.Tool} from the visible gallery");
        }
        Keypress(PhysicalKey.B);
        Stroke(At(20, 30), At(80, 30));
        Check(window.Title!.StartsWith('*'), "pointer stroke changes document");
        Keypress(PhysicalKey.Z, mod);
        Check(!window.Title!.StartsWith('*'), "keyboard undo restores blank document");
        Keypress(PhysicalKey.Z, mod | RawInputModifiers.Shift);
        Check(window.Title!.StartsWith('*'), "keyboard redo restores stroke");
        Keypress(PhysicalKey.M);
        Stroke(At(10, 10), At(95, 55));
        Check(paper.Selection is { Width: > 80, Height: > 40 }, "rectangular selection follows the pointer");
        var first = paper.Selection!.Value;
        Stroke(At(35, 25), At(60, 45));
        Check(paper.Selection!.Value.Left > first.Left, "dragging a selection moves it");
        Keypress(PhysicalKey.Z, mod);
        Keypress(PhysicalKey.Z, mod);
        Check(!window.Title!.StartsWith('*'), "selection move and stroke are independently undoable");
        // Headless clipboard is isolated from the user's desktop clipboard.
        using var png = new MemoryStream();
        using var imported = PaintDocument.Blank(1200, 700);
        PaintFiles.Write(imported, png, "test.png");
        png.Position = 0;
        var clipboardBitmap = new Avalonia.Media.Imaging.Bitmap(png);
        Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(window.Clipboard!, clipboardBitmap).GetAwaiter().GetResult();
        Keypress(PhysicalKey.V, mod);
        Dispatcher.UIThread.RunJobs();
        Check(paper.Selection is { Width: 1200, Height: 700 } && window.Title!.StartsWith('*'),
            "paste shortcut imports bitmap and expands canvas");
        Keypress(PhysicalKey.C, mod);
        Dispatcher.UIThread.RunJobs();
        Keypress(PhysicalKey.V, mod);
        Dispatcher.UIThread.RunJobs();
        Check(paper.Selection is { Width: 1200, Height: 700 }, "copy and paste retain bitmap dimensions");
        Keypress(PhysicalKey.Z, mod);
        Keypress(PhysicalKey.Z, mod);
        Check(!window.Title!.StartsWith('*'), "undo restores original canvas and layers after paste");
        var sizeText = window.FindControl<StackPanel>("CanvasStatus")!.Children.OfType<TextBlock>().Single();
        Point corner = paper.TranslatePoint(new Point(paper.Width - 2.5, paper.Height - 2.5), window)!.Value;
        var smaller = corner - new Vector(100 * paper.Zoom, 50 * paper.Zoom);
        window.MouseDown(corner, MouseButton.Left);
        window.MouseMove(smaller);
        Check(sizeText.Text == "1052 × 598 像素", "size indicator tracks handle during drag");
        window.MouseUp(smaller, MouseButton.Left);
        Check(sizeText.Text == "1052 × 598 像素" && window.Title!.StartsWith('*'), "handle changes document dimensions");
        Keypress(PhysicalKey.Z, mod);
        Check(sizeText.Text == "1152 × 648 像素", "undo restores original pixel dimensions");
        foreach (var kind in Enum.GetValues<BrushKind>())
        {
            using var bitmap = PaintDocument.Bitmap(64,40, SKColors.Transparent);
            using var canvas = new SKCanvas(bitmap);
            using var path = new SKPath();
            path.MoveTo(5,20); path.LineTo(55,20);
            using var paint = new SKPaint { Color = SKColors.Black, StrokeWidth = 12, Style = SKPaintStyle.Stroke };
            BrushStrokes.Draw(canvas, kind, path, paint);
            Check(bitmap.Pixels.Any(p => p.Alpha > 0), $"paint {kind}");
        }
        TestCanvasEditing(window, paper, mod);
        window.Close();
    }

    private static void TestCanvasEditing(MainWindow window, PaintSurface paper, RawInputModifiers mod)
    {
        Point At(double x, double y) => paper.TranslatePoint(new Point(5+x*paper.Zoom,5+y*paper.Zoom),window)!.Value;
        void Drag(Point a, Point b, MouseButton button = MouseButton.Left)
        {
            window.MouseMove(a); window.MouseDown(a,button); window.MouseMove(b); window.MouseUp(b,button);
            Dispatcher.UIThread.RunJobs();
        }
        void Key(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
        {
            window.KeyPressQwerty(key,mods); window.KeyReleaseQwerty(key,mods); Dispatcher.UIThread.RunJobs();
        }
        SKBitmap Pixels()
        {
            Key(PhysicalKey.C,mod | RawInputModifiers.Shift);
            using var image = Avalonia.Input.Platform.ClipboardExtensions.TryGetBitmapAsync(window.Clipboard!).GetAwaiter().GetResult()!;
            using var stream = new MemoryStream();
            image.Save(stream); stream.Position=0;
            return SKBitmap.Decode(stream);
        }
        var menu = paper.ContextMenu!;
        MenuItem Menu(string header) => menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header,header));
        void Invoke(MenuItem item)
        {
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close(); Dispatcher.UIThread.RunJobs();
        }
        Drag(At(90,80),At(91,80),MouseButton.Right);
        Check(menu.IsOpen && !window.Title!.StartsWith('*') && !Menu("刪除").IsEnabled,"right click opens canvas menu without painting");
        menu.Close();
        Key(PhysicalKey.B);
        paper.Secondary = SKColors.Orange;
        Drag(At(90,80),At(150,80),MouseButton.Right);
        using (var image = Pixels()) Check(!menu.IsOpen && image.GetPixel(110,80)==SKColors.Orange,"right drag paints with secondary color");
        var buttons=window.FindControl<StackPanel>("Ribbon")!.GetVisualDescendants().OfType<Button>().ToList();
        void ToolButton(string name)
        {
            var control=buttons.Single(b=>AutomationProperties.GetName(b)==name);
            var middle=control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),window)!.Value;
            Drag(middle,middle);
        }
        ToolButton("直線");
        Drag(At(100,100),At(220,100));
        Drag(At(220,100),At(220,160));
        using (var image = Pixels()) Check(paper.HasShape && image.GetPixel(218,159).Red<40 && image.GetPixel(212,100)==SKColors.White,
            "dragging a line endpoint replaces its previous pixels");
        Drag(At(300,200),At(300,200));
        Check(!paper.HasShape,"blank click finishes point editing");
        Key(PhysicalKey.Z,mod);
        using (var image = Pixels()) Check(image.GetPixel(212,100).Red<40,"blank click adds no undo step");
        ToolButton("矩形");
        Drag(At(260,240),At(340,300));
        Drag(At(340,300),At(380,320));
        Drag(At(300,275),At(300,275),MouseButton.Right);
        Check(menu.IsOpen && Menu("外框").IsEnabled && Menu("刪除").IsEnabled,"right click targets the edited rectangle");
        Invoke(Menu("填滿").Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"純色填滿")));
        using (var image = Pixels()) Check(image.GetPixel(376,315).Red<40,"resize handles and fill apply to the current shape");
        Drag(At(300,275),At(300,275),MouseButton.Right);
        Invoke(Menu("刪除"));
        using (var image = Pixels()) Check(image.GetPixel(376,315)==SKColors.White,"deleting an edited shape restores its background");
        ToolButton("曲線");
        Drag(At(480,100),At(580,155));
        var beforeCurve=paper.EditBounds;
        Drag(At(480,155),At(455,168));
        Check(paper.HasShape && paper.EditBounds?.Left < beforeCurve?.Left,"curve control points remain editable");
        Key(PhysicalKey.M);
        Drag(At(101,74),At(130,85));
        Drag(At(110,80),At(110,80),MouseButton.Right);
        Invoke(Menu("反轉色彩"));
        paper.ClearSelection();
        using (var image = Pixels()) Check(image.GetPixel(110,80)==new SKColor(0,90,255) && image.GetPixel(140,80)==SKColors.Orange,
            "invert changes only selected pixels");

        Key(PhysicalKey.T);
        Drag(At(100,350),At(360,435));
        var editor=window.GetVisualDescendants().OfType<CanvasTextEditor>().Single();
        var input=editor.GetVisualDescendants().OfType<TextBox>().Single();
        window.KeyTextInput("繁體中文"); window.KeyTextInput(" Paint");
        Key(PhysicalKey.Enter); window.KeyTextInput("第二行");
        Check(input.Text!.Contains("Paint") && input.Text.Contains("第二行") && paper.Tool==Tool.Text,
            "multiline text is entered directly on the canvas");
        var bold=window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("TextBold")!;
        var boldPoint=bold.TranslatePoint(new Point(bold.Bounds.Width/2,bold.Bounds.Height/2),window)!.Value;
        Drag(boldPoint,boldPoint);
        Check(input.FontWeight==Avalonia.Media.FontWeight.Bold && editor.IsKeyboardFocusWithin,"formatting keeps canvas text editable");
        foreach (var name in new[] { "TextUnderline", "TextStrike", "TextItalic", "TextBackground" })
        {
            var control=window.FindControl<Control>(name)!;
            var center=control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),window)!.Value;
            Drag(center,center);
        }
        var grip=editor.TranslatePoint(new Point(editor.Width-1,editor.Height-1),window)!.Value;
        var originalWidth=editor.Width;
        Drag(grip,grip+new Vector(42,18));
        Check(editor.Width>originalWidth+20 && input.FontStyle==Avalonia.Media.FontStyle.Italic,"text frame resizes while formatting stays active");
        Drag(At(450,450),At(450,450));
        Check(!window.GetVisualDescendants().OfType<CanvasTextEditor>().Any(),"outside click commits exactly one text box");
        using (var image=Pixels()) Check(image.GetPixel(370,412)==SKColors.Orange &&
            Enumerable.Range(350,85).Any(y=>Enumerable.Range(100,260).Any(x=>image.GetPixel(x,y).Red<100)),
            "committed canvas contains the formatted text");
        Key(PhysicalKey.Z,mod);
        using (var image=Pixels()) Check(image.GetPixel(110,80)==new SKColor(0,90,255) &&
            !Enumerable.Range(350,85).Any(y=>Enumerable.Range(100,260).Any(x=>image.GetPixel(x,y).Red<100)), "undo removes only the text");
        Drag(At(100,350),At(100,350)); window.KeyTextInput("取消"); Key(PhysicalKey.Escape);
        Check(!window.GetVisualDescendants().OfType<CanvasTextEditor>().Any(),"Escape dismisses the text draft");
    }
}
