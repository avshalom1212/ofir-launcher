using System.Diagnostics;
using System.IO;
using OfirLauncher.Core;
using OfirLauncher.Shader;
using Xunit;
namespace OfirLauncher.Tests;
public class CompileTimeTests
{
    [Fact]
    public void Shaders_are_ready_quickly()
    {
        using var engine = new ShaderEngine();
        var clock = Stopwatch.StartNew();
        engine.RenderPreview(320, 200, 0, 0, new(), 0, new byte[320 * 200 * 4]);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "first-frame.txt"), $"{clock.ElapsedMilliseconds} ms to the first frame");
        Assert.True(clock.Elapsed.TotalSeconds < 1.5, $"The first frame took {clock.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void Full_hd_frames_fit_easily_in_a_60_fps_game()
    {
        const int frames = 120;
        using var engine = new ShaderEngine();
        var pixels = new byte[1920 * 1080 * 4];
        engine.Process(pixels, 1920, 1080, new ShaderSettings(On: true));
        var clock = Stopwatch.StartNew();
        engine.Process(pixels, 1920, 1080, new ShaderSettings(On: true), repeat: frames);
        var each = clock.Elapsed.TotalMilliseconds / frames;
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "full-hd.txt"), $"{each:F2} ms per 1080p frame");
        Assert.True(each < 5, $"{each:F2} ms took too long");
    }
}
