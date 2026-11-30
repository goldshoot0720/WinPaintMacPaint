using Avalonia.Controls;
using Avalonia.Interactivity;
using MiniPaint.UI;
using SkiaSharp;

namespace MiniPaint;

public partial class MainWindow
{
    private void BuildCanvasMenu()
    {
        var mod = OperatingSystem.IsMacOS() ? "Meta+" : "Ctrl+";
        MenuItem Command(string label, string icon, Action action, string? shortcut = null)
        {
            var item = Item(label, action, shortcut);
            item.Icon = Icons.Make(icon, 16);
            return item;
        }
        MenuItem Submenu(string label, string icon, params MenuItem[] children) =>
            new() { Header = label, Icon = Icons.Make(icon, 16), ItemsSource = children };

        var delete = Command("刪除", "trash", paper.DeleteSelection, "Delete");
        var rotate = Submenu("旋轉", "rotate",
            Item("向右旋轉 90 度", () => Run(() => RotateTarget(90))),
            Item("向左旋轉 90 度", () => Run(() => RotateTarget(-90))),
            Item("旋轉 180 度", () => Run(() => RotateTarget(180))));
        var flip = Submenu("翻轉", "flip", Item("水平翻轉", () => FlipTarget(false)), Item("垂直翻轉", () => FlipTarget(true)));
        var resize = Command("調整大小", "size", () => Run(ResizeTarget), mod + "W");
        var invert = Command("反轉色彩", "invert", paper.InvertColors, mod + "Shift+I");
        var noEdge = Item("無外框", () => paper.StyleShape(false, true));
        var edge = Item("實線外框", () => paper.StyleShape(true, paper.ShapeHasFill));
        var noFill = Item("不填滿", () => paper.StyleShape(true, false));
        var fill = Item("純色填滿", () => paper.StyleShape(paper.ShapeHasOutline, true));
        foreach (var option in new[] { noEdge, edge, noFill, fill }) option.ToggleType = MenuItemToggleType.Radio;
        var outlines = Submenu("外框", "stroke", noEdge, edge);
        var fills = Submenu("填滿", "bucket", noFill, fill);
        var menu = new ContextMenu
        {
            MinWidth = 200,
            ItemsSource = new object[] {
            Command("貼上", "paste", () => Run(PasteImage), mod + "V"), delete, new Separator(),
            rotate, flip, resize, invert, new Separator(), outlines, fills }
        };
        menu.Opened += (_, _) =>
        {
            if (busy) { menu.Close(); return; }
            bool target = paper.EditBounds.HasValue;
            delete.IsEnabled = target && document.Active.Visible;
            rotate.IsEnabled = flip.IsEnabled = resize.IsEnabled = !target || document.Active.Visible;
            invert.IsEnabled = document.Active.Visible;
            outlines.IsEnabled = paper.HasShape;
            fills.IsEnabled = noEdge.IsEnabled = paper.CanFillShape;
            edge.IsChecked = paper.ShapeHasOutline;
            noEdge.IsChecked = !paper.ShapeHasOutline;
            fill.IsChecked = paper.ShapeHasFill;
            noFill.IsChecked = !paper.ShapeHasFill;
        };
        // Pointer clicks and secondary-color drags share a button. The surface opens the menu
        // after distinguishing them; keyboard context requests use the standard Avalonia route.
        paper.AddHandler(Control.ContextRequestedEvent, (sender, e) =>
        {
            if (e.TryGetPosition(paper, out _)) e.Handled = true;
        }, RoutingStrategies.Tunnel);
        paper.ContextMenu = menu;
    }

    private Task RotateTarget(float degrees)
    {
        if (paper.EditBounds is not { } b) return Rotate(degrees);
        paper.TransformTarget(SKMatrix.CreateRotationDegrees(degrees, b.MidX, b.MidY));
        return Task.CompletedTask;
    }

    private void FlipTarget(bool vertical)
    {
        if (paper.EditBounds is not { } b) { Flip(vertical); return; }
        paper.TransformTarget(SKMatrix.CreateScale(vertical ? 1 : -1, vertical ? -1 : 1, b.MidX, b.MidY));
    }

    private async Task ResizeTarget()
    {
        if (paper.EditBounds is not { } b) { await ResizeImage(); return; }
        int w = Math.Max(1, (int)Math.Round(b.Width)), h = Math.Max(1, (int)Math.Round(b.Height));
        var size = await Dialogs.Dimensions(this, w, h, 1);
        if (size is not { } s || s == (w, h)) return;
        paper.TransformTarget(SKMatrix.CreateScale(s.W / Math.Max(1, b.Width), s.H / Math.Max(1, b.Height), b.Left, b.Top));
    }
}
