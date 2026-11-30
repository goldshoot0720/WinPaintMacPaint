using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using MiniPaint.Drawing;
using SkiaSharp;

namespace MiniPaint;

public partial class MainWindow
{
    private async Task PasteImage()
    {
        var clipboard = Clipboard ?? throw new InvalidOperationException("無法取得系統剪貼簿。");
        using var image = await ReadClipboardImage(clipboard);
        if (image == null)
        {
            Notice.Text = "剪貼簿內沒有可貼上的圖片。";
            return;
        }
        var anchor = paper.Selection;
        var rect = document.Paste(image, anchor?.Left ?? 0, anchor?.Top ?? 0);
        ChooseTool(Tool.Select);
        paper.SelectRectangle(rect);
        if (fitMode) Fit();
        Notice.Text = "已貼上圖片，可拖曳選取範圍移動。";
        paper.Focus();
    }

    private static async Task<SKBitmap?> ReadClipboardImage(IClipboard clipboard)
    {
        // Browsers and screenshot tools often include a PNG alongside a native bitmap.
        var png = DataFormat.CreateBytesPlatformFormat(OperatingSystem.IsWindows() ? "PNG"
            : OperatingSystem.IsMacOS() ? "public.png" : "image/png");
        var bytes = await clipboard.TryGetValueAsync(png);
        if (bytes is { Length: > 0 })
        {
            using var data = new MemoryStream(bytes, false);
            return PaintFiles.Decode(data);
        }
        var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap != null)
        {
            if (!PaintDocument.ValidSize(bitmap.PixelSize.Width, bitmap.PixelSize.Height))
                throw new InvalidDataException("剪貼簿影像尺寸超過可編輯範圍。");
            using var buffer = new MemoryStream();
            bitmap.Save(buffer);
            buffer.Position = 0;
            return PaintFiles.Decode(buffer);
        }
        if (await clipboard.TryGetFileAsync() is IStorageFile file)
        {
            using (file)
            using (var stream = await file.OpenReadAsync())
                return PaintFiles.Decode(stream);
        }
        return null;
    }

    private async Task CopySelection(bool cut, bool visible = false)
    {
        var selection = paper.Selection ?? (visible ? new SKRectI(0, 0, document.Width, document.Height) : (SKRectI?)null);
        if (selection is not { } rect)
        {
            Notice.Text = "請先框選要複製的範圍，或使用「編輯 → 全選」。";
            return;
        }
        if (!visible && !document.Active.Visible) { Notice.Text = "請先顯示目前圖層。"; return; }
        var clipboard = Clipboard ?? throw new InvalidOperationException("無法取得系統剪貼簿。");
        using var flattened = visible ? document.Flatten(SKColors.Transparent) : null;
        using var cropped = paper.SelectedPixels(flattened ?? document.Active.Pixels, rect);
        using var image = SKImage.FromBitmap(cropped);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = encoded.AsStream();
        // Clipboard providers can request the bitmap lazily after this method returns.
        var bitmap = new Bitmap(stream);
        await clipboard.SetBitmapAsync(bitmap);
        if (cut) paper.DeleteSelection();
        Notice.Text = cut ? "已剪下選取範圍。" : "已複製選取範圍。";
    }
}
