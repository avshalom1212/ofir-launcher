using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OfirLauncher.Core;

/// <summary>Turns a finished cursor picture into a Windows cursor, so the launcher can show it for real.</summary>
public static class CursorFile
{
    public static Stream FromPng(byte[] png)
    {
        var image = new FormatConvertedBitmap(BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
        int size = image.PixelWidth, maskStride = (size + 31) / 32 * 4;
        var pixels = new byte[size * size * 4];
        image.CopyPixels(pixels, size * 4, 0);
        var file = new MemoryStream();
        using var w = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write((short)0); w.Write((short)2); w.Write((short)1);
        w.Write((byte)size); w.Write((byte)size); w.Write((short)0);
        w.Write((short)(size / 2)); w.Write((short)(size / 2));
        w.Write(40 + pixels.Length + maskStride * size); w.Write(22);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32);
        w.Write(new byte[24]);
        for (var y = size - 1; y >= 0; y--) w.Write(pixels, y * size * 4, size * 4);
        w.Write(new byte[maskStride * size]);
        file.Position = 0;
        return file;
    }
}
