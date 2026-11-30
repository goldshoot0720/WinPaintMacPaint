using System.IO.Compression;
using System.Text.Json;
using SkiaSharp;

namespace MiniPaint.Drawing;

internal static class PaintFiles
{
    private sealed record LayerInfo(string Name, bool Visible);
    private sealed record Project(int Version, int Width, int Height, int Active, LayerInfo[] Layers);

    public static PaintDocument Read(Stream input, string name)
    {
        if (!name.EndsWith(".wpaint", StringComparison.OrdinalIgnoreCase))
            return new([new("背景", ImageFormat.Find(Path.GetExtension(name)) == ImageFormat.Tiff ? ImageFormat.DecodeTiff(input) : Decode(input))]);

        using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
        var entry = zip.GetEntry("project.json") ?? throw new InvalidDataException("缺少專案資訊。");
        if (entry.Length > 64 * 1024) throw new InvalidDataException("專案資訊過大。");
        using var manifest = entry.Open();
        var project = JsonSerializer.Deserialize<Project>(manifest);
        if (project is not { Version: 1, Layers.Length: > 0 } ||
            !PaintDocument.ValidSize(project.Width, project.Height, project.Layers.Length) ||
            project.Active < 0 || project.Active >= project.Layers.Length)
            throw new InvalidDataException("無法辨識這個小畫家專案。");

        var layers = new List<Layer>();
        try
        {
            for (int i = 0; i < project.Layers.Length; i++)
            {
                var layer = project.Layers[i] ?? throw new InvalidDataException("缺少圖層資訊。");
                var file = zip.GetEntry($"layers/{i}.png") ?? throw new InvalidDataException("缺少圖層影像。");
                if (file.Length > (long)project.Width * project.Height * 5 + 1024 * 1024)
                    throw new InvalidDataException("圖層影像過大。");
                using var stream = file.Open();
                var pixels = Decode(stream, project.Width, project.Height);
                layers.Add(new(layer.Name, pixels, layer.Visible));
            }
            return new(layers, project.Active);
        }
        catch
        {
            foreach (var layer in layers) layer.Pixels.Dispose();
            throw;
        }
    }

    internal static SKBitmap Decode(Stream input, int? width = null, int? height = null)
    {
        using var codec = SKCodec.Create(input) ?? throw new InvalidDataException("無法讀取這個影像格式。");
        var info = codec.Info;
        if (!PaintDocument.ValidSize(info.Width, info.Height) ||
            (width.HasValue && (info.Width != width || info.Height != height)))
            throw new InvalidDataException("影像尺寸無效，或超過 1,677 萬像素。");
        var pixels = PaintDocument.Bitmap(info.Width, info.Height, SKColors.Transparent);
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) == SKCodecResult.Success) return pixels;
        pixels.Dispose();
        throw new InvalidDataException("影像資料不完整。");
    }

    public static void Write(PaintDocument doc, Stream output, string name, ImageFormat? selected = null)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (extension == ".wpaint")
        {
            using var zip = new ZipArchive(output, ZipArchiveMode.Create, true);
            using (var manifest = zip.CreateEntry("project.json").Open())
                JsonSerializer.Serialize(manifest, new Project(1, doc.Width, doc.Height, doc.ActiveIndex,
                    doc.Layers.Select(l => new LayerInfo(l.Name, l.Visible)).ToArray()));
            for (int i = 0; i < doc.Layers.Count; i++)
            {
                using var stream = zip.CreateEntry($"layers/{i}.png", CompressionLevel.NoCompression).Open();
                Encode(doc.Layers[i].Pixels, stream, SKEncodedImageFormat.Png);
            }
            return;
        }
        selected ??= ImageFormat.Find(extension);
        if (selected == null || !selected.Extensions.Contains(extension))
            throw new InvalidDataException("副檔名與所選影像格式不符。");
        if (selected != ImageFormat.Png && selected != ImageFormat.Jpeg)
        {
            using var bitmap = doc.Flatten(selected.Bits > 0 ? SKColors.White : SKColors.Transparent);
            selected.Encode(bitmap, output);
            return;
        }
        var format = extension switch
        {
            ".png" => SKEncodedImageFormat.Png,
            ".jpg" or ".jpeg" or ".jpe" or ".jfif" => SKEncodedImageFormat.Jpeg,
            _ => throw new InvalidDataException("請使用 .png、.jpg 或 .wpaint 副檔名。")
        };
        using var flat = doc.Flatten(format == SKEncodedImageFormat.Jpeg ? SKColors.White : SKColors.Transparent);
        Encode(flat, output, format);
    }

    private static void Encode(SKBitmap bitmap, Stream output, SKEncodedImageFormat format)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 95) ?? throw new IOException("無法編碼圖片。");
        data.SaveTo(output);
    }
}
