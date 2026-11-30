using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using MiniPaint.Drawing;
using MiniPaint.UI;
using SkiaSharp;

namespace MiniPaint;

public partial class MainWindow
{
    private readonly MenuItem recentMenu = new() { Header = "最近", IsEnabled = false };
    private readonly List<string> recentFiles = [];
    private bool autoHide;
    private WindowState beforeFullscreen;
    private Border? thumbnail;
    private Bitmap? thumbnailBitmap;

    private void Remember(IStorageFile file)
    {
        if (file.TryGetLocalPath() is not { } path) return;
        recentFiles.Remove(path); recentFiles.Insert(0, path);
        if (recentFiles.Count > 10) recentFiles.RemoveAt(10);
        recentMenu.IsEnabled = true;
        recentMenu.ItemsSource = recentFiles.Select(p => Item(Path.GetFileName(p), () => Run(async () =>
        {
            var item = await StorageProvider.TryGetFileFromPathAsync(p) ?? throw new FileNotFoundException("找不到檔案。");
            using var stream = await item.OpenReadAsync();
            var next = PaintFiles.Read(stream, item.Name);
            if (await CanLeave()) Replace(next, item);
            else { next.Dispose(); item.Dispose(); }
        }))).ToArray();
    }

    private async Task ImportImage()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "匯入畫布",
            FileTypeFilter = [new("圖片") { Patterns = ImageFormat.All.SelectMany(f => f.Picker.Patterns!).Distinct().ToArray() }] });
        if (files.Count == 0) return;
        using var file = files[0];
        using var stream = await file.OpenReadAsync();
        using var imported = PaintFiles.Read(stream, file.Name);
        using var pixels = imported.Flatten(SKColors.Transparent);
        var area = document.Paste(pixels, 0, 0);
        ChooseTool(Tool.Select); paper.SelectRectangle(area);
        if (fitMode) Fit();
    }

    private void SetAutoHide(bool value)
    {
        autoHide = value; RibbonBorder.IsVisible = !value;
        CollapseButton.Content = Icons.Make(value ? "down" : "up", 13);
    }

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen) WindowState = beforeFullscreen;
        else { beforeFullscreen = WindowState; WindowState = WindowState.FullScreen; }
    }

    private void ToggleGuides(bool ruler)
    {
        if (ruler) paper.Rulers = !paper.Rulers; else paper.GridLines = !paper.GridLines;
        paper.InvalidateVisual();
    }

    private void ToggleThumbnail()
    {
        if (thumbnail != null)
        {
            WorkArea.Children.Remove(thumbnail); thumbnail = null;
            thumbnailBitmap?.Dispose(); thumbnailBitmap = null;
            return;
        }
        thumbnail = new Border { Width = 170, Height = 114, Margin = new Thickness(12), BorderThickness = new Thickness(1),
            Background = Brushes.White, BorderBrush = Brushes.Gray, Padding = new Thickness(4), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        WorkArea.Children.Add(thumbnail);
        RefreshThumbnail();
    }

    private void RefreshThumbnail()
    {
        if (thumbnail == null) return;
        using var flat = document.Flatten(SKColors.Transparent);
        float scale = Math.Min(162f / flat.Width, 106f / flat.Height);
        using var small = flat.Resize(new SKImageInfo(Math.Max(1,(int)(flat.Width*scale)), Math.Max(1,(int)(flat.Height*scale))), SKFilterQuality.Medium);
        using var data = small.Encode(SKEncodedImageFormat.Png, 100);
        using var input = data.AsStream();
        var previous = thumbnailBitmap;
        thumbnailBitmap = new Bitmap(input);
        thumbnail.Child = new Image { Source = thumbnailBitmap };
        previous?.Dispose();
    }

    private async Task CustomRotate()
    {
        var angle = await Dialogs.Angle(this);
        if (angle.HasValue) await Rotate(angle.Value);
    }

    private Task Rotate(double degrees)
    {
        paper.Cancel(); paper.ClearSelection();
        int w = document.Width, h = document.Height;
        double a = degrees * Math.PI / 180;
        int width = (int)Math.Ceiling(Math.Abs(w * Math.Cos(a)) + Math.Abs(h * Math.Sin(a)) - 1e-8);
        int height = (int)Math.Ceiling(Math.Abs(w * Math.Sin(a)) + Math.Abs(h * Math.Cos(a)) - 1e-8);
        using var paint = new SKPaint { IsAntialias = degrees % 90 != 0, FilterQuality = degrees % 90 == 0 ? SKFilterQuality.None : SKFilterQuality.Medium };
        document.Transform(width, height, (c, b) =>
        {
            c.Translate(width/2f, height/2f); c.RotateDegrees((float)degrees); c.DrawBitmap(b, -w/2f, -h/2f, paint);
        });
        if (fitMode) Fit();
        return Task.CompletedTask;
    }

    private void Flip(bool vertical)
    {
        EndText(true);
        paper.Cancel(); paper.ClearSelection();
        document.Transform(document.Width, document.Height, (c, b) =>
        {
            c.Translate(vertical ? 0 : b.Width, vertical ? b.Height : 0);
            c.Scale(vertical ? 1 : -1, vertical ? -1 : 1);
            c.DrawBitmap(b, 0, 0);
        });
    }
}
