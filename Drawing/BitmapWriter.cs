using SkiaSharp;

namespace MiniPaint.Drawing;

internal static class BitmapWriter
{
    private static readonly SKColor[] Basic = new[] { "000000","800000","008000","808000","000080","800080","008080","C0C0C0",
        "808080","FF0000","00FF00","FFFF00","0000FF","FF00FF","00FFFF","FFFFFF" }.Select(SKColor.Parse).ToArray();

    public static void Write(SKBitmap bitmap, Stream output, int bits)
    {
        int count = bits == 24 ? 0 : 1 << bits;
        var palette = new SKColor[count];
        for (int i = 0; i < count; i++)
            palette[i] = bits switch {
                1 => i == 0 ? SKColors.Black : SKColors.White, 4 => Basic[i],
                _ => new SKColor((byte)((i >> 5) * 255 / 7), (byte)(((i >> 2) & 7) * 255 / 7), (byte)((i & 3) * 85)) };
        int rowSize = ((bitmap.Width * bits + 31) / 32) * 4;
        int offset = 54 + count * 4, bytes = rowSize * bitmap.Height;
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, true);
        writer.Write((ushort)0x4d42); writer.Write(offset + bytes); writer.Write(0); writer.Write(offset);
        writer.Write(40); writer.Write(bitmap.Width); writer.Write(bitmap.Height); writer.Write((ushort)1); writer.Write((ushort)bits);
        writer.Write(0); writer.Write(bytes); writer.Write(3780); writer.Write(3780); writer.Write(count); writer.Write(0);
        foreach (var c in palette) { writer.Write(c.Blue); writer.Write(c.Green); writer.Write(c.Red); writer.Write((byte)0); }
        var row = new byte[rowSize];
        for (int y = bitmap.Height - 1; y >= 0; y--)
        {
            Array.Clear(row);
            for (int x = 0; x < bitmap.Width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (bits == 24) { row[x*3] = c.Blue; row[x*3+1] = c.Green; row[x*3+2] = c.Red; continue; }
                int index = bits switch
                {
                    1 => 299 * c.Red + 587 * c.Green + 114 * c.Blue >= 128000 ? 1 : 0,
                    8 => (c.Red >> 5) << 5 | (c.Green >> 5) << 2 | c.Blue >> 6,
                    _ => Nearest(c)
                };
                row[x * bits / 8] |= (byte)(index << (8 - bits - x * bits % 8));
            }
            writer.Write(row);
        }
    }

    private static int Nearest(SKColor c)
    {
        int best = 0, distance = int.MaxValue;
        for (int i = 0; i < Basic.Length; i++)
        {
            var p = Basic[i];
            int r = c.Red - p.Red, g = c.Green - p.Green, b = c.Blue - p.Blue;
            int d = r*r + g*g + b*b;
            if (d < distance) { distance = d; best = i; }
        }
        return best;
    }
}
