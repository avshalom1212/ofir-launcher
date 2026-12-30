using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OfirLauncher.Core;

/// <summary>Roblox draws a 64×64 cursor picture centred on the mouse, so the click point goes in the middle.</summary>
public static class CursorImage
{
    private const int Canvas = 64;
    public const int Smallest = 16;
    private const long BiggestFile = 20 * 1024 * 1024;

    /// <summary>Loads a picture and trims its transparent border.</summary>
    public static BitmapSource Load(string file)
    {
        if (new FileInfo(file).Length > BiggestFile) throw new ArgumentException("Pick a picture smaller than 20 MB.");
        try
        {
            using var stream = File.OpenRead(file);
            return Load(stream);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or OverflowException)
        {
            throw new ArgumentException("That file isn't a picture Windows can read. Try a PNG.");
        }
    }

    public static BitmapSource Load(Stream stream)
    {
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var image = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int width = image.PixelWidth, height = image.PixelHeight, left = width, top = height, right = -1, bottom = -1;
        var pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] < 40) continue;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
            }
        if (right < 0) throw new ArgumentException("That picture is completely transparent.");
        var trimmed = new CroppedBitmap(image, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        trimmed.Freeze();
        return trimmed;
    }

    /// <summary>The largest size that still fits around the click point.</summary>
    public static int Largest(double hotX, double hotY)
    {
        var reach = new[] { hotX, 1 - hotX, hotY, 1 - hotY }.Max();
        return Math.Clamp((int)(Canvas / 2 / Math.Max(reach, 0.5)), Smallest, Canvas);
    }

    public static byte[] Build(BitmapSource picture, double hotX, double hotY, int size)
    {
        size = Math.Clamp(size, Smallest, Largest(hotX, hotY));
        var scale = (double)size / Math.Max(picture.PixelWidth, picture.PixelHeight);
        double width = picture.PixelWidth * scale, height = picture.PixelHeight * scale;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.Fant);
        using (var dc = visual.RenderOpen())
            dc.DrawImage(picture, new Rect(Canvas / 2.0 - hotX * width, Canvas / 2.0 - hotY * height, width, height));
        var target = new RenderTargetBitmap(Canvas, Canvas, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0)) } };
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
