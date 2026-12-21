using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class Art
{
    static byte[] Glyph(int size)
    {
        using (var img = new Bitmap(size, size))
        using (var g = Graphics.FromImage(img))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var tile = new Bitmap(size * 4, size * 4))
            using (var canvas = Graphics.FromImage(tile))
            {
                canvas.SmoothingMode = SmoothingMode.AntiAlias;
                canvas.ScaleTransform(size*4f/100f,size*4f/100f);
                KeyGlyph.Icon(canvas,size<=24);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(tile, 0, 0, size, size);
            }

            using (var m = new MemoryStream())
            {
                if (size == 256)
                {
                    img.Save(m, ImageFormat.Png);
                    return m.ToArray();
                }

                using (var w = new BinaryWriter(m))
                {
                    w.Write(40);
                    w.Write(size);
                    w.Write(2 * size);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(0);
                    w.Write(4 * size * size);
                    w.Write(new byte[16]);
                    for (int y = size - 1; y >= 0; y--)
                        for (int x = 0; x < size; x++)
                            w.Write(img.GetPixel(x, y).ToArgb());
                    w.Write(new byte[((size + 31) / 32) * 4 * size]);
                    return m.ToArray();
                }
            }
        }
    }

    static void Main()
    {
        var sizes = new[]
        {
            16,
            20,
            24,
            32,
            48,
            64,
            128,
            256
        };
        using (var w = new BinaryWriter(File.Create("Assets/QingLian.ico")))
        {
            w.Write((short)0);
            w.Write((short)1);
            w.Write((short)sizes.Length);
            var parts = Array.ConvertAll(sizes, Glyph);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)sizes[i]);
                w.Write((byte)sizes[i]);
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)32);
                w.Write(parts[i].Length);
                w.Write(offset);
                offset += parts[i].Length;
            }

            foreach (var part in parts)
                w.Write(part);
        }
    }
}
