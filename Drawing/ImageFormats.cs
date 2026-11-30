using Avalonia.Platform.Storage;
using ImageMagick;
using SkiaSharp;

namespace MiniPaint.Drawing;

internal sealed class ImageFormat(string label, string extensions, string mime, string uti, int bits = 0)
{
    public readonly string[] Extensions = extensions.Split(';');
    public readonly int Bits = bits;
    public FilePickerFileType Picker { get; } = new($"{label} ({extensions.Replace(".", "*.")})")
    {
        Patterns = extensions.Split(';').Select(e => "*" + e).ToArray(),
        MimeTypes = [mime], AppleUniformTypeIdentifiers = [uti]
    };
    public static readonly ImageFormat Mono = Bmp("單色點陣圖", 1), Color16 = Bmp("16 色點陣圖", 4),
        Color256 = Bmp("256 色點陣圖", 8), TrueColor = Bmp("24 位元點陣圖", 24);
    public static readonly ImageFormat Jpeg = new("JPEG", ".jpg;.jpeg;.jpe;.jfif", "image/jpeg", "public.jpeg");
    public static readonly ImageFormat Gif = new("GIF", ".gif", "image/gif", "com.compuserve.gif");
    public static readonly ImageFormat Tiff = new("TIFF", ".tif;.tiff", "image/tiff", "public.tiff");
    public static readonly ImageFormat Png = new("PNG", ".png", "image/png", "public.png");
    public static readonly ImageFormat[] All = [Mono, Color16, Color256, TrueColor, Jpeg, Gif, Tiff, Png];
    private static ImageFormat Bmp(string label, int bits) => new(label, ".bmp;.dib", "image/bmp", "com.microsoft.bmp", bits);
    public static ImageFormat? Find(string ext) => All.LastOrDefault(f => f.Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase));

    public void Encode(SKBitmap pixels, Stream output)
    {
        if (Bits > 0) { BitmapWriter.Write(pixels, output, Bits); return; }
        using var data = SKImage.FromBitmap(pixels);
        using var raw = data.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = raw.AsStream();
        using var image = new MagickImage(stream);
        image.Write(output, this == Gif ? MagickFormat.Gif : MagickFormat.Tiff);
    }

    public static SKBitmap DecodeTiff(Stream input)
    {
        using var buffered = new MemoryStream();
        if (!input.CanSeek) { input.CopyTo(buffered); buffered.Position = 0; input = buffered; }
        var info = new MagickImageInfo(input);
        if (!PaintDocument.ValidSize((int)info.Width, (int)info.Height)) throw new InvalidDataException("影像尺寸太大。");
        input.Position = 0;
        using var image = new MagickImage(input, new MagickReadSettings { Format = MagickFormat.Tiff, FrameIndex = 0, FrameCount = 1 });
        using var png = new MemoryStream();
        image.Write(png, MagickFormat.Png);
        png.Position = 0;
        return PaintFiles.Decode(png);
    }
}
