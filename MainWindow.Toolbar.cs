using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MiniPaint.Drawing;
using MiniPaint.UI;
using SkiaSharp;

namespace MiniPaint;

public partial class MainWindow
{
    private readonly Dictionary<Tool, Button> toolButtons = [];
    private readonly TextBlock coords = SmallText(), dimensions = SmallText(), selectionSize = SmallText();
    private Button undoButton = null!, redoButton = null!, cropButton = null!, layerButton = null!;
    private MenuItem invertItem = null!, deleteItem = null!;
    private Button fg = null!, bg = null!, zoomButton = null!;
    private Slider zoomSlider = null!, thicknessSlider = null!;
    private bool secondarySlot, syncingZoom;
    private readonly List<Button> customSwatches = [];
    private int customIndex;
    private static readonly double[] ZoomStops = [0.05, 0.125, 0.25, 0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    private static TextBlock SmallText(string value = "") => new() { Text = value, FontSize = 11.5,
        VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#40494C") };

    private static Button ActionButton(Control content, string label, Action action, double width = 32, double height = 29)
    {
        var button = new Button { Content = content, Width = width, Height = height, Padding = new Thickness(2) };
        button.Classes.Add("flat");
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        button.Click += (_, _) => action();
        return button;
    }

    private static Button IconButton(string icon, string name, Action action, double width = 32, double height = 29,
        double size = 18) => ActionButton(Icons.Make(icon, size), name, action, width, height);

    private static MenuItem Item(string label, Action action, string? shortcut = null)
    {
        var menu = new MenuItem { Header = label };
        if (shortcut != null) menu.InputGesture = KeyGesture.Parse(shortcut);
        menu.Click += (_, _) => action();
        return menu;
    }

    private static void Flyout(Button button, params MenuItem[] options) =>
        button.Flyout = new MenuFlyout { ItemsSource = options };

    private static StackPanel H(double space = 0) => new() { Orientation = Orientation.Horizontal, Spacing = space,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    private static Grid Slots(int cols, int rows, double w, double h)
    {
        var grid = new Grid();
        for (int i = 0; i < cols; i++) grid.ColumnDefinitions.Add(new(new GridLength(w)));
        for (int i = 0; i < rows; i++) grid.RowDefinitions.Add(new(new GridLength(h)));
        return grid;
    }

    private static void Place(Grid grid, Control control, int col, int row)
    {
        Grid.SetColumn(control, col); Grid.SetRow(control, row);
        control.HorizontalAlignment = HorizontalAlignment.Center;
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(control);
    }

    private void Group(string label, Control content, double width)
    {
        var layout = new Grid { RowDefinitions = new("*,20") };
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = VerticalAlignment.Center;
        layout.Children.Add(content);
        var caption = SmallText(label);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetRow(caption, 1);
        layout.Children.Add(caption);
        Ribbon.Children.Add(new Border { Width = width, Child = layout, BorderBrush = Brush.Parse("#1D91918A"),
            BorderThickness = new Thickness(0, 0, 1, 0), Margin = new Thickness(0, 5, 0, 4) });
    }

    private void BuildMenus()
    {
        var mod = OperatingSystem.IsMacOS() ? "Meta+" : "Ctrl+";
        var file = new MenuItem { Header = "檔案" };
        file.ItemsSource = new object[] { Item("新增", () => Run(NewFile), mod + "N"),
            Item("開啟", () => Run(OpenFile), mod + "O"),
            new MenuItem { Header = "匯入畫布", ItemsSource = new[] { Item("從檔案", () => Run(ImportImage)), Item("從剪貼簿", () => Run(PasteImage)) } },
            recentMenu, new Separator(),
            Item("儲存", () => Run(() => Save(false)), mod + "S"),
            new MenuItem { Header = "另存新檔", ItemsSource = new[] { ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.TrueColor,
                ImageFormat.Gif, ImageFormat.Tiff }.Select(f => Item(f.Picker.Name, () => Run(() => Save(true, preferred: f))))
                .Append(Item("其他格式", () => Run(() => Save(true)))).ToArray() },
            Item("另存專案", () => Run(() => Save(true, projectOnly: true)), mod + "Shift+S"), new Separator(),
            Item("影像內容", () => Run(ResizeImage), mod + "E"), new Separator(), Item("結束", Close) };
        var edit = new MenuItem { Header = "編輯" };
        edit.ItemsSource = new object[] {
            Item("剪下", () => Run(() => CopySelection(true)), mod + "X"),
            Item("複製", () => Run(() => CopySelection(false)), mod + "C"),
            Item("貼上", () => Run(PasteImage), mod + "V"), new Separator(),
            Item("複製可見圖層", () => Run(() => CopySelection(false, true)), mod + "Shift+C") };
        var view = new MenuItem { Header = "檢視", ItemsSource = new object[] {
            new MenuItem { Header = "縮放", ItemsSource = new[] { Item("放大", () => StepZoom(1)), Item("縮小", () => StepZoom(-1)),
                Item("符合視窗大小", Fit), Item("實際大小", () => SetZoom(1), mod + "D0") } }, new Separator(),
            Item("尺規", () => ToggleGuides(true), mod + "R"), Item("格線", () => ToggleGuides(false), mod + "G"),
            Item("狀態列", () => StatusBar.IsVisible = !StatusBar.IsVisible), new Separator(),
            Item("一律顯示工具列", () => SetAutoHide(false)), Item("自動隱藏工具列", () => SetAutoHide(true)), new Separator(),
            Item("全螢幕", ToggleFullscreen, "F11"), Item("縮圖", ToggleThumbnail) } };
        Menus.ItemsSource = new[] { file, edit, view };
        QuickTools.Children.Add(Divider());
        QuickTools.Children.Add(IconButton("save", "儲存", () => Run(() => Save(false))));
        QuickTools.Children.Add(IconButton("open", "開啟", () => Run(OpenFile)));
        QuickTools.Children.Add(Divider());
        undoButton = IconButton("undo", "復原", () => Undo());
        redoButton = IconButton("redo", "重做", () => Undo(true));
        QuickTools.Children.Add(undoButton); QuickTools.Children.Add(redoButton);
        CollapseButton.Content = Icons.Make("up", 13);
        CollapseButton.Click += (_, _) => ToggleRibbon();
    }

    private static Border Divider() => new() { Width = 1, Height = 18, Background = Brush.Parse("#25959F9F"),
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0) };
    private void ToggleRibbon()
    {
        RibbonBorder.IsVisible = !RibbonBorder.IsVisible;
        CollapseButton.Content = Icons.Make(RibbonBorder.IsVisible ? "up" : "down", 13);
    }

    private Button ToolButton(Tool tool, string icon, int width = 33, int height = 31, int size = 20)
    {
        var button = IconButton(icon, PaintTools.Name(tool), () => ChooseTool(tool), width, height, size);
        toolButtons[tool] = button;
        return button;
    }

    private void BuildRibbon()
    {
        var select = new StackPanel { Spacing = 2 };
        select.Children.Add(ToolButton(Tool.Select, "select", 40, 39, 25));
        var selectMenu = IconButton("down", "選取選項", () => { }, 40, 18, 12);
        var mod = OperatingSystem.IsMacOS() ? "Meta+" : "Ctrl+";
        void Mode(bool free) { ChooseTool(Tool.Select); paper.ClearSelection(); paper.Freeform = free; }
        var transparent = Item("透明選擇", () => paper.TransparentSelection = !paper.TransparentSelection);
        transparent.ToggleType = MenuItemToggleType.CheckBox;
        invertItem = Item("反向選擇", paper.InvertSelection);
        deleteItem = Item("刪除", paper.DeleteSelection, "Delete");
        Flyout(selectMenu, Item("矩形", () => Mode(false)), Item("任意格式", () => Mode(true)),
            Item("選擇全部", () => { ChooseTool(Tool.Select); paper.SelectAll(); }, mod + "A"),
            invertItem, transparent, deleteItem);
        select.Children.Add(selectMenu);
        Group("選取項目", select, 68);

        var image = Slots(3, 2, 40, 34);
        cropButton = IconButton("crop", "裁剪至選取範圍", Crop);
        Place(image, cropButton, 0, 0);
        var rotate = IconButton("rotate", "旋轉", () => { });
        Flyout(rotate, Item("向右旋轉 90 度", () => Run(() => Rotate(90))), Item("向左旋轉 90 度", () => Run(() => Rotate(-90))),
            Item("旋轉 180 度", () => Run(() => Rotate(180))), Item("旋轉自訂", () => Run(CustomRotate)));
        Place(image, rotate, 1, 0);
        var flip = IconButton("flip", "翻轉", () => { });
        Flyout(flip, Item("垂直翻轉", () => Flip(true)), Item("水平翻轉", () => Flip(false)));
        Place(image, flip, 1, 1);
        var resize = IconButton("size", "調整影像大小", () => Run(ResizeImage), 40, 46, 27);
        Place(image, resize, 2, 0); Grid.SetRowSpan(resize, 2);
        var all = IconButton("canvas", "選取整張畫布", () => { ChooseTool(Tool.Select); paper.SelectAll(); });
        Place(image, all, 0, 1);
        Group("影像", image, 148);

        var tools = Slots(3, 2, 36, 34);
        Place(tools, ToolButton(Tool.Pencil, "pencil"), 0, 0);
        Place(tools, ToolButton(Tool.Bucket, "bucket"), 1, 0);
        Place(tools, ToolButton(Tool.Text, "text"), 2, 0);
        Place(tools, ToolButton(Tool.Eraser, "eraser"), 0, 1);
        Place(tools, ToolButton(Tool.Picker, "picker"), 1, 1);
        Place(tools, ToolButton(Tool.Zoom, "zoom"), 2, 1);
        Group("工具", tools, 131);

        var brushes = new StackPanel();
        var brush = ToolButton(Tool.Brush, "brush", 39, 40, 25);
        brush.Classes.Add("selected");
        brushes.Children.Add(brush);
        var brushMenu = IconButton("down", "筆刷樣式", () => { }, 39, 17, 12);
        Flyout(brushMenu, Enum.GetValues<BrushKind>().Select(kind =>
        {
            var item = Item(BrushStrokes.Labels[(int)kind], () => { paper.BrushStyle = kind; ChooseTool(Tool.Brush); });
            var header = new Grid { ColumnDefinitions = new("*,Auto"), Width = 190 };
            header.Children.Add(SmallText(BrushStrokes.Labels[(int)kind]));
            using var sample = PaintDocument.Bitmap(80, 27, SKColors.Transparent);
            using var canvas = new SKCanvas(sample);
            using var path = new SKPath();
            path.MoveTo(6, 15); path.CubicTo(28, -5, 45, 34, 73, 9);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.Stroke,
                StrokeWidth = 6, StrokeCap = SKStrokeCap.Round };
            BrushStrokes.Draw(canvas, kind, path, paint);
            using var data = sample.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            var preview = new Image { Source = new Avalonia.Media.Imaging.Bitmap(stream), Width = 80, Height = 27 };
            Grid.SetColumn(preview, 1); header.Children.Add(preview);
            item.Header = header;
            return item;
        }).ToArray());
        brushes.Children.Add(brushMenu);
        Group("筆刷", brushes, 66);

        const int rows = 3;
        int columns = (PaintTools.Shapes.Length + rows - 1) / rows;
        var shapes = Slots(columns, rows, 22, 22);
        int i = 0;
        foreach (var shape in PaintTools.Shapes)
        {
            var button = ActionButton(Icons.Shape(shape.Path), shape.Label, () => ChooseTool(shape.Tool), 22, 22);
            toolButtons[shape.Tool] = button;
            Place(shapes, button, i % columns, i / columns);
            i++;
        }
        var gallery = H(7);
        gallery.Children.Add(new Border { Child = shapes, BorderBrush = Brush.Parse("#D9DBD6"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5), Padding = new Thickness(4, 1) });
        var shapeSettings = new StackPanel();
        void SetShapeFill(bool value)
        {
            paper.FillShapes = value;
            if (paper.CanFillShape) paper.StyleShape(!value || paper.ShapeHasOutline, value);
        }
        var edge = IconButton("stroke", "形狀外框", () => { }, 36, 32);
        Flyout(edge, Item("只有外框", () => SetShapeFill(false)), Item("實心形狀", () => SetShapeFill(true)));
        var fill = IconButton("bucket", "形狀填滿", () => { }, 36, 32);
        Flyout(fill, Item("不填滿", () => SetShapeFill(false)), Item("使用繪圖色彩填滿", () => SetShapeFill(true)));
        shapeSettings.Children.Add(edge); shapeSettings.Children.Add(fill);
        gallery.Children.Add(shapeSettings);
        var widths = IconButton("width", "畫線粗細", () => { }, 38, 42);
        Flyout(widths, new[] { 1, 3, 5, 8, 16, 32, 64, 128, 256 }.Select(n =>
            Item($"{n} px", () => thicknessSlider.Value = n)).ToArray());
        gallery.Children.Add(widths);
        Group("形狀", gallery, 292);
        Group("色彩", BuildPalette(), 346);
        layerButton = IconButton("layers", "顯示或隱藏圖層", ToggleLayers, 44, 54, 27);
        Group("圖層", layerButton, 68);
    }

    private static IBrush Swatch(SKColor c) => new SolidColorBrush(Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue));
    private static Ellipse Dot(SKColor? color, double size) => new() { Width = size, Height = size,
        Fill = color.HasValue ? Swatch(color.Value) : Brushes.Transparent, Stroke = Brush.Parse("#73808889"), StrokeThickness = 1 };

    private Control BuildPalette()
    {
        var palette = H(8);
        var active = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        fg = ActionButton(Dot(paper.Primary, 23), "主要色彩（滑鼠左鍵）", () => SetSlot(false), 33, 33);
        bg = ActionButton(Dot(paper.Secondary, 23), "次要色彩（滑鼠右鍵）", () => SetSlot(true), 33, 33);
        active.Children.Add(fg); active.Children.Add(bg);
        palette.Children.Add(active); SetSlot(false);
        var colors = Slots(10, 3, 23, 23);
        string[] hex = ["000000","808080","880015","ED1C24","FF7F27","FFF200","22B14C","00A2E8","3F48CC","A349A4",
            "FFFFFF","C3C3C3","B97A57","FFAEC9","FFC90E","EFE4B0","B5E61D","99D9EA","7092BE","C8BFE7"];
        for (int i = 0; i < 30; i++)
        {
            var c = i < hex.Length ? SKColor.Parse(hex[i]) : (SKColor?)null;
            var b = ActionButton(Dot(c, 16), c.HasValue ? $"#{hex[i]}" : "新增自訂色彩", () => { }, 23, 23);
            b.Tag = c;
            b.Click += (_, _) =>
            {
                if (b.Tag is SKColor pick) SetColor(pick, secondarySlot);
                else Run(() => CustomColor(b), commitText: false);
            };
            if (!c.HasValue) customSwatches.Add(b);
            Place(colors, b, i % 10, i / 10);
        }
        palette.Children.Add(colors);
        var gradient = new ConicGradientBrush { Center = RelativePoint.Center,
            GradientStops = [new(Colors.Red, 0), new(Colors.Yellow, .17), new(Colors.Lime, .33),
                new(Colors.Cyan, .5), new(Colors.Blue, .67), new(Colors.Magenta, .84), new(Colors.Red, 1)] };
        var wheel = new Grid { Width = 30, Height = 30 };
        wheel.Children.Add(new Ellipse { Fill = gradient, Width = 25, Height = 25 });
        wheel.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6),
            Background = Brushes.White, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = Icons.Make("plus", 8) });
        palette.Children.Add(ActionButton(wheel, "編輯色彩", () => Run(() => CustomColor(null), commitText: false), 36, 36));
        return palette;
    }

    private void SetSlot(bool secondary)
    {
        secondarySlot = secondary;
        foreach (var (button, chosen) in new[] { (fg, !secondary), (bg, secondary) })
        {
            button.CornerRadius = new CornerRadius(18);
            button.BorderBrush = chosen ? Brush.Parse("#0074BF") : Brushes.Transparent;
            button.BorderThickness = new Thickness(chosen ? 1.5 : 0);
        }
    }

    private void SetColor(SKColor color, bool secondary)
    {
        if (secondary) paper.Secondary = color; else paper.Primary = color;
        (secondary ? bg : fg).Content = Dot(color, 23);
        FormatText();
        textEditor?.FocusInput();
    }

    private async Task CustomColor(Button? slot)
    {
        var color = await Dialogs.Color(this, secondarySlot ? paper.Secondary : paper.Primary);
        if (color is not { } c) return;
        slot ??= customSwatches[customIndex++ % customSwatches.Count];
        slot.Tag = c; slot.Content = Dot(c, 16);
        var name = $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
        AutomationProperties.SetName(slot, name); ToolTip.SetTip(slot, name);
        SetColor(c, secondarySlot);
    }

    private void BuildRail()
    {
        void Add(int index, string icon, string label, int min, int max, int value, Action<double> set)
        {
            var grid = new Grid { RowDefinitions = new("27,*"), Margin = new Thickness(2, 6, 2, 8) };
            grid.Children.Add(Icons.Make(icon, 16));
            var slider = new Slider { Orientation = Orientation.Vertical, Minimum = min, Maximum = max,
                Value = value, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 32, MinHeight = 0 };
            if (index == 0) thicknessSlider = slider;
            AutomationProperties.SetName(slider, label);
            void Tip() => ToolTip.SetTip(slider, $"{label} {slider.Value:0}{(index == 0 ? " px" : "%")}");
            Tip();
            slider.ValueChanged += (_, e) => { set(e.NewValue); Tip(); };
            Grid.SetRow(slider, 1); grid.Children.Add(slider);
            var panel = new Border { Background = Brush.Parse("#EDFBFAF8"), BorderBrush = Brush.Parse("#DCE4E1"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = grid,
                Margin = new Thickness(0, 4) };
            Grid.SetRow(panel, index); Rail.Children.Add(panel);
        }
        Add(0, "width", "筆畫粗細", 1, 256, 4, x => { paper.Thickness = (float)x; Notice.Text = $"筆畫粗細 {x:0} px"; });
        Add(1, "opacity", "不透明度", 1, 100, 100, x => { paper.OpacityPercent = x; FormatText(); });
    }

    private void BuildStatus()
    {
        Coordinates.Children.Add(Icons.Make("pointer", 14)); Coordinates.Children.Add(coords);
        SelectionStatus.Children.Add(Divider()); SelectionStatus.Children.Add(Icons.Make("select", 13));
        SelectionStatus.Children.Add(selectionSize);
        CanvasStatus.Children.Add(Divider()); CanvasStatus.Children.Add(Icons.Make("canvas", 14)); CanvasStatus.Children.Add(dimensions);
        ZoomControls.Children.Add(IconButton("fit", "符合視窗大小", Fit, 32, 26, 17));
        zoomButton = ActionButton(SmallText("100%"), "縮放比例", () => { }, 76, 27);
        zoomButton.Background = Brush.Parse("#BAFFFFFF"); zoomButton.BorderBrush = Brush.Parse("#CFDAD9");
        Flyout(zoomButton, ZoomStops.Reverse().Select(z => Item($"{z * 100:0.#}%", () => SetZoom(z))).ToArray());
        ZoomControls.Children.Add(zoomButton);
        ZoomControls.Children.Add(IconButton("minuszoom", "縮小", () => StepZoom(-1), 25, 26, 16));
        zoomSlider = new Slider { Minimum = Math.Log2(.05), Maximum = Math.Log2(10), Value = 0, Width = 100, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(zoomSlider, "縮放比例");
        zoomSlider.ValueChanged += (_, e) => { if (!syncingZoom) SetZoom(Math.Pow(2, e.NewValue)); };
        ZoomControls.Children.Add(zoomSlider);
        ZoomControls.Children.Add(IconButton("zoom", "放大", () => StepZoom(1), 25, 26, 16));
    }

    private void StepZoom(int step) => SetZoom(step > 0
        ? ZoomStops.FirstOrDefault(z => z > paper.Zoom + .001, 10) : ZoomStops.LastOrDefault(z => z < paper.Zoom - .001, .05));

    private void SetZoom(double value, bool fitting = false)
    {
        fitMode = fitting;
        paper.Zoom = value;
        textEditor?.SetZoom(paper.Zoom);
        syncingZoom = true;
        zoomSlider.Value = Math.Log2(paper.Zoom);
        syncingZoom = false;
        var label = H(9);
        label.Children.Add(SmallText($"{paper.Zoom * 100:0.#}%")); label.Children.Add(Icons.Make("down", 10));
        zoomButton.Content = label;
    }

    private void Fit()
    {
        if (WorkArea.Bounds.Width <= 0 || WorkArea.Bounds.Height <= 0) return;
        double x = (WorkArea.Bounds.Width - 130) / document.Width, y = (WorkArea.Bounds.Height - 48) / document.Height;
        SetZoom(Math.Min(1, Math.Min(x, y)), true);
    }

    private void ToggleLayers()
    {
        LayerPanel.IsVisible = !LayerPanel.IsVisible;
        layerButton.Classes.Set("selected", LayerPanel.IsVisible);
        if (LayerPanel.IsVisible) RefreshLayers();
    }

    private void RefreshLayers()
    {
        LayerList.Children.Clear(); LayerCommands.Children.Clear();
        for (int i = document.Layers.Count - 1; i >= 0; i--)
        {
            int index = i;
            var layer = document.Layers[i];
            var row = new Grid { ColumnDefinitions = new("*,32") };
            var select = ActionButton(SmallText(layer.Name), layer.Name, () => { EndText(true); paper.ClearSelection(); document.Select(index); }, 125, 32);
            select.Classes.Set("selected", i == document.ActiveIndex); row.Children.Add(select);
            var eye = IconButton(layer.Visible ? "eye" : "hidden", layer.Visible ? "隱藏圖層" : "顯示圖層",
                () => { EndText(true); document.ToggleLayer(index); });
            Grid.SetColumn(eye, 1); row.Children.Add(eye); LayerList.Children.Add(row);
        }
        void Command(string icon, string label, Action action, bool enabled)
        {
            var button = IconButton(icon, label, () => { EndText(true); action(); });
            button.IsEnabled = enabled; LayerCommands.Children.Add(button);
        }
        Command("plus", "新增圖層", document.AddLayer, document.CanAdd);
        Command("up", "上移圖層", () => document.MoveLayer(1), document.ActiveIndex < document.Layers.Count - 1);
        Command("down", "下移圖層", () => document.MoveLayer(-1), document.ActiveIndex > 0);
        Command("trash", "刪除圖層", document.RemoveLayer, document.Layers.Count > 1);
    }
}
