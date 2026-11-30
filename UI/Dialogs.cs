using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MiniPaint.Drawing;
using SkiaSharp;

namespace MiniPaint.UI;

internal static class Dialogs
{
    private static (Window Window, StackPanel Body, StackPanel Actions) Create(string title, int width)
    {
        var dialog = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush.Parse("#FBFCFB")
        };
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(22, 21, 22, 20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        dialog.Content = body;
        return (dialog, body, actions);
    }

    private static Button Button(StackPanel row, string name, Action action, bool primary = false)
    {
        var button = new Button { Content = name, MinWidth = 73, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (primary) button.Classes.Add("accent");
        button.Click += (_, _) => action();
        row.Children.Add(button);
        return button;
    }

    public static async Task<string?> Unsaved(Window owner, string name)
    {
        var (window, body, row) = Create("儲存變更", 405);
        body.Children.Add(new TextBlock { Text = $"要儲存「{name}」的變更嗎？", TextWrapping = TextWrapping.Wrap });
        body.Children.Add(row);
        Button(row, "儲存", () => window.Close("save"), true);
        Button(row, "捨棄變更", () => window.Close("discard"));
        Button(row, "取消", () => window.Close(null));
        return await window.ShowDialog<string?>(owner);
    }

    public static async Task<double?> Angle(Window owner)
    {
        var (window, body, row) = Create("旋轉自訂", 275);
        var angle = new NumericUpDown { Minimum = -360, Maximum = 360, Value = 45, Increment = 1 };
        body.Children.Add(new TextBlock { Text = "角度（順時針）" }); body.Children.Add(angle); body.Children.Add(row);
        Button(row, "取消", () => window.Close(null));
        Button(row, "旋轉", () => window.Close((double)(angle.Value ?? 0)), true);
        return await window.ShowDialog<double?>(owner);
    }

    public static async Task Error(Window owner, string title, string message)
    {
        var (window, body, row) = Create(title, 400);
        body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(row);
        Button(row, "確定", window.Close, true);
        await window.ShowDialog(owner);
    }

    public static async Task<(int W, int H)?> Dimensions(Window owner, int w, int h, int layers)
    {
        var (window, body, row) = Create("調整影像大小", 340);
        var fields = new Grid { ColumnDefinitions = new("*,16,*") };
        NumericUpDown Field(string label, int value, int col)
        {
            var input = new NumericUpDown { Minimum = 1, Maximum = 8192, Value = value, Increment = 1,
                FormatString = "0", HorizontalAlignment = HorizontalAlignment.Stretch };
            var stack = new StackPanel { Spacing = 5, Children = { new TextBlock { Text = label }, input } };
            Grid.SetColumn(stack, col); fields.Children.Add(stack);
            return input;
        }
        var width = Field("寬度（像素）", w, 0);
        var height = Field("高度（像素）", h, 2);
        var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        body.Children.Add(fields); body.Children.Add(error); body.Children.Add(row);
        Button(row, "取消", () => window.Close(null));
        Button(row, "套用", () =>
        {
            int x = (int)(width.Value ?? 0), y = (int)(height.Value ?? 0);
            if (PaintDocument.ValidSize(x, y, layers)) window.Close((x, y));
            else { error.Text = "尺寸超過可編輯範圍，請縮小寬度或高度。"; error.IsVisible = true; }
        }, true);
        return await window.ShowDialog<(int, int)?>(owner);
    }

    public static async Task<(string Text, float Size)?> Text(Window owner, float initial)
    {
        var (window, body, row) = Create("插入文字", 400);
        var text = new TextBox { AcceptsReturn = true, MinHeight = 85, Watermark = "輸入文字", TextWrapping = TextWrapping.Wrap };
        var size = new NumericUpDown { Value = (decimal)initial, Minimum = 6, Maximum = 400, FormatString = "0", Increment = 1,
            Width = 105, HorizontalAlignment = HorizontalAlignment.Left };
        body.Children.Add(text);
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { new TextBlock { Text = "字級（像素）", VerticalAlignment = VerticalAlignment.Center }, size } });
        body.Children.Add(row);
        Button(row, "取消", () => window.Close(null));
        Button(row, "插入", () => { if (!string.IsNullOrWhiteSpace(text.Text)) window.Close((text.Text, (float)(size.Value ?? 24))); }, true);
        window.Opened += (_, _) => Dispatcher.UIThread.Post(() => text.Focus());
        return await window.ShowDialog<(string, float)?>(owner);
    }

    public static async Task<SKColor?> Color(Window owner, SKColor initial)
    {
        var (window, body, row) = Create("編輯色彩", 375);
        var picker = new ColorView { Color = Avalonia.Media.Color.FromRgb(initial.Red, initial.Green, initial.Blue),
            IsAlphaEnabled = false, IsAlphaVisible = false, IsColorPaletteVisible = false };
        body.Children.Add(picker); body.Children.Add(row);
        Button(row, "取消", () => window.Close(null));
        Button(row, "確定", () => window.Close(new SKColor(picker.Color.R, picker.Color.G, picker.Color.B)), true);
        return await window.ShowDialog<SKColor?>(owner);
    }
}
