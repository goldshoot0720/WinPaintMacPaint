using Avalonia.Platform.Storage;
using BitMiracle.LibTiff.Classic;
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
        if (this == Gif) { GifWriter.Write(pixels, output); return; }
        using var tiff = BitMiracle.LibTiff.Classic.Tiff.ClientOpen("image", "w", output, new LeaveOpenTiffStream()) ?? throw new IOException("無法建立 TIFF。");
        tiff.SetField(TiffTag.IMAGEWIDTH, pixels.Width);
        tiff.SetField(TiffTag.IMAGELENGTH, pixels.Height);
        tiff.SetField(TiffTag.SAMPLESPERPIXEL, 4);
        tiff.SetField(TiffTag.BITSPERSAMPLE, 8);
        tiff.SetField(TiffTag.EXTRASAMPLES, 1, new short[] { (short)ExtraSample.UNASSALPHA });
        tiff.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB);
        tiff.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
        tiff.SetField(TiffTag.COMPRESSION, Compression.LZW);
        tiff.SetField(TiffTag.ROWSPERSTRIP, tiff.DefaultStripSize(0));
        var row = new byte[pixels.Width * 4];
        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
            {
                var c = pixels.GetPixel(x,y);
                row[x*4] = c.Red; row[x*4+1] = c.Green; row[x*4+2] = c.Blue; row[x*4+3] = c.Alpha;
            }
            if (!tiff.WriteScanline(row,y)) throw new IOException("TIFF 寫入失敗。");
        }
        if (!tiff.WriteDirectory()) throw new IOException("TIFF 寫入失敗。");
    }

    private sealed class LeaveOpenTiffStream : TiffStream
    {
        public override void Close(object clientData) { }
    }

    public static SKBitmap DecodeTiff(Stream input)
    {
        using var buffered = new MemoryStream();
        if (!input.CanSeek) { input.CopyTo(buffered); buffered.Position = 0; input = buffered; }
        using var tiff = BitMiracle.LibTiff.Classic.Tiff.ClientOpen("image", "r", input, new LeaveOpenTiffStream()) ?? throw new InvalidDataException("無法讀取 TIFF。");
        int w = tiff.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), h = tiff.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        if (!PaintDocument.ValidSize(w,h)) throw new InvalidDataException("影像尺寸太大。");
        var rgba = new int[w*h];
        if (!tiff.ReadRGBAImageOriented(w,h,rgba,Orientation.TOPLEFT,true)) throw new InvalidDataException("TIFF 解碼失敗。");
        var bitmap = PaintDocument.Bitmap(w,h,SKColors.Transparent);
        using var pixmap = bitmap.PeekPixels();
        var dest = pixmap.GetPixelSpan<uint>();
        for (int i=0; i<rgba.Length; i++)
        {
            uint c = (uint)rgba[i];
            dest[i] = (c & 0xff00ff00u) | ((c & 255) << 16) | ((c >> 16) & 255);
        }
        bitmap.NotifyPixelsChanged();
        return bitmap;
    }
}
