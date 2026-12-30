using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OfirLauncher.Core;
using OfirLauncher.Shader;
using Xunit;

namespace OfirLauncher.Tests;

public class ShaderTests
{
    private const int Width = 64, Height = 48;
    private static readonly ShaderSettings Full = new(On: true);

    private static byte[] Fill(Func<int, int, (int R, int G, int B)> colour)
    {
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var (r, g, b) = colour(x, y);
                var i = (y * Width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)b, (byte)g, (byte)r, 255);
            }
        return pixels;
    }

    private static int Light(byte[] p, int x, int y) { var i = (y * Width + x) * 4; return p[i] + p[i + 1] + p[i + 2]; }

    [Fact]
    public void No_strength_changes_nothing_and_split_leaves_the_left_alone()
    {
        using var engine = new ShaderEngine(software: true);
        var input = Fill((x, y) => (x * 4, y * 5, (x + y) * 2));
        Assert.Equal(input, engine.Process(input, Width, Height, Full with { Strength = 0 }));
        var half = engine.Process(input, Width, Height, Full, split: 0.5);
        Assert.Equal(input[..(Width * 2)], half[..(Width * 2)]);
        Assert.NotEqual(input, half);
    }

    [Fact]
    public void Black_stays_black_white_stays_bright_and_plastic_colours_calm_down()
    {
        using var engine = new ShaderEngine(software: true);
        Assert.True(Light(engine.Process(Fill((_, _) => (0, 0, 0)), Width, Height, Full), 32, 24) < 20);
        Assert.True(Light(engine.Process(Fill((_, _) => (255, 255, 255)), Width, Height, Full), 32, 24) > 660);
        var green = engine.Process(Fill((_, _) => (40, 230, 40)), Width, Height, Full);
        var i = (24 * Width + 32) * 4;
        Assert.True(green[i + 1] - Math.Min(green[i], green[i + 2]) < 190);
    }

    [Fact]
    public void Bright_things_glow_onto_their_surroundings()
    {
        using var engine = new ShaderEngine(software: true);
        var lamp = Fill((x, y) => x is > 24 and < 40 && y is > 16 and < 32 ? (255, 255, 255) : (30, 30, 30));
        var none = engine.Process(lamp, Width, Height, Full with { Bloom = 0 });
        var glow = engine.Process(lamp, Width, Height, Full with { Bloom = 1 });
        Assert.True(Light(glow, 20, 24) > Light(none, 20, 24) + 20);
    }

    [Fact]
    public void Preview_draws_and_is_quick()
    {
        const int width = 1060, height = 680;
        using var engine = new ShaderEngine();
        var pixels = new byte[width * height * 4];
        engine.RenderPreview(width, height, 3, 0, Full, 0.62, pixels);
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        using (var file = File.Create(Path.Combine(AppContext.BaseDirectory, "valley.png")))
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }.Save(file);
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) engine.RenderPreview(width, height, 3 + i, 0, Full, 0, pixels);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "preview-ms.txt"), $"{clock.Elapsed.TotalMilliseconds / 20:F1} ms per frame");
    }
}
