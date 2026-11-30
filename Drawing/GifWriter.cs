using SkiaSharp;

namespace MiniPaint.Drawing;

internal static class GifWriter
{
    public static void Write(SKBitmap pixels, Stream output)
    {
        using var writer = new BinaryWriter(output, System.Text.Encoding.ASCII, true);
        writer.Write("GIF89a"u8);
        void Size() { writer.Write((ushort)pixels.Width); writer.Write((ushort)pixels.Height); }
        Size();
        writer.Write(new byte[] { 0xf7, 0, 0 });
        // 252 RGB colors plus a reserved transparent index.
        for (int i=0; i<256; i++)
        {
            writer.Write((byte)(Math.Min(5,i/42)*51));
            writer.Write((byte)((i/6%7)*255/6));
            writer.Write((byte)((i%6)*51));
        }
        writer.Write(new byte[] { 0x21,0xf9,4,1,0,0,255,0,0x2c,0,0,0,0 });
        Size(); writer.Write((byte)0); writer.Write((byte)8);

        byte[] block = new byte[255];
        int count = 0, packed = 0, occupied = 0;
        void FlushBlock()
        {
            if (count == 0) return;
            writer.Write((byte)count); writer.Write(block,0,count); count=0;
        }
        void EmitByte(int value)
        {
            block[count++] = (byte)value;
            if (count == block.Length) FlushBlock();
        }
        void EmitCode(int code)
        {
            packed |= code << occupied; occupied += 9;
            while (occupied >= 8) { EmitByte(packed); packed >>= 8; occupied -= 8; }
        }
        // Clear before the dictionary needs ten-bit codes.
        int literals = 0;
        for (int y=0; y<pixels.Height; y++)
            for (int x=0; x<pixels.Width; x++)
            {
                if (literals == 0) EmitCode(256);
                var c = pixels.GetPixel(x,y);
                int index = ((c.Red*5+127)/255)*42 + ((c.Green*6+127)/255)*6 + (c.Blue*5+127)/255;
                EmitCode(c.Alpha < 128 ? 255 : index);
                literals = (literals+1)%250;
            }
        EmitCode(257);
        if (occupied > 0) EmitByte(packed);
        FlushBlock(); writer.Write((byte)0); writer.Write((byte)0x3b);
    }
}
