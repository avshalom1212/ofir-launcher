using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OfirLauncher.Core;
using Xunit;

namespace OfirLauncher.Tests;

/// <summary>Works on a made-up Roblox folder. The real one is never touched.</summary>
public sealed class LookTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "OfirLauncherTest_" + Guid.NewGuid().ToString("N"));
    private readonly RobloxInstall _install;
    private string Family(string name) => Path.Combine(_install.Folder, "content", "fonts", "families", name + ".json");
    private string Cursor => Path.Combine(_install.Folder, "content", "textures", "Cursors", "KeyboardMouse", "ArrowCursor.png");
    private string Flags => Path.Combine(_install.Folder, "ClientSettings", "ClientAppSettings.json");
    private LookApplier Look(string? older = null) => new(Path.Combine(_root, "backup"), older);

    public LookTests()
    {
        _install = new RobloxInstall(Path.Combine(_root, "Versions", "version-00000000000000aa"));
        Directory.CreateDirectory(Path.GetDirectoryName(Family("x"))!);
        Directory.CreateDirectory(Path.GetDirectoryName(Cursor)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestFiles", "BuilderSans.json"), Family("BuilderSans"));
        File.WriteAllText(Family("Icons"), """{"name":"Builder Icons","faces":[{"weight":400,"assetId":"keep"}]}""");
        File.WriteAllText(Cursor, "original cursor");
        File.WriteAllText(Cursor.Replace("ArrowCursor", "ArrowFarCursor"), "original far cursor");
        File.WriteAllText(_install.Player, "exe");
    }

    public void Dispose() => Directory.Delete(_root, true);

    private FontChoice MakeFont(string name = "Test")
    {
        var regular = Path.Combine(_root, name + ".ttf");
        var bold = Path.Combine(_root, name + "bd.otf");
        File.WriteAllText(regular, name);
        File.WriteAllText(bold, name + " bold");
        return new FontChoice(name, regular, bold);
    }

    [Fact]
    public void Font_is_used_everywhere_except_icons_with_matching_weights()
    {
        Look().Apply(_install, MakeFont(), null, false);
        var faces = JsonNode.Parse(File.ReadAllText(Family("BuilderSans")))!["faces"]!.AsArray();
        Assert.NotEmpty(faces);
        Assert.All(faces, f => Assert.Equal((int)f!["weight"]! >= 600 ? "rbxasset://fonts/OfirFont-Bold.otf" : "rbxasset://fonts/OfirFont-Regular.ttf", (string)f["assetId"]!));
        Assert.Contains("keep", File.ReadAllText(Family("Icons")));
        Assert.Equal("Test", File.ReadAllText(Path.Combine(_install.Folder, "content", "fonts", "OfirFont-Regular.ttf")));
    }

    [Fact]
    public void Everything_goes_back_to_the_exact_originals()
    {
        var before = File.ReadAllBytes(Family("BuilderSans"));
        Look().Apply(_install, MakeFont("One"), Encoding.UTF8.GetBytes("mine"), true);
        Look().Apply(_install, MakeFont("Two"), Encoding.UTF8.GetBytes("mine 2"), true);
        Assert.Equal("mine 2", File.ReadAllText(Cursor));
        Look().Apply(_install, null, null, false);
        Assert.Equal(before, File.ReadAllBytes(Family("BuilderSans")));
        Assert.Equal("original cursor", File.ReadAllText(Cursor));
        Assert.Equal("{}", File.ReadAllText(Flags).Trim());
    }

    [Fact]
    public void Older_cursor_backup_wins_over_an_already_changed_cursor()
    {
        var older = Path.Combine(_root, "older");
        Directory.CreateDirectory(Path.Combine(older, _install.Version));
        File.WriteAllText(Path.Combine(older, _install.Version, "ArrowCursor.png"), "true original");
        Look(older).Apply(_install, null, null, false);
        Assert.Equal("true original", File.ReadAllText(Cursor));
    }

    [Fact]
    public void Detail_setting_keeps_flags_set_by_hand()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Flags)!);
        File.WriteAllText(Flags, """{"MyFlag":"5"}""");
        Look().Apply(_install, null, null, true);
        Assert.Contains("DFIntTextureQualityOverride", File.ReadAllText(Flags));
        Look().Apply(_install, null, null, false);
        Assert.Equal("5", (string)JsonNode.Parse(File.ReadAllText(Flags))!["MyFlag"]!);
        Assert.DoesNotContain("DFIntTextureQualityOverride", File.ReadAllText(Flags));
    }

    [Fact]
    public void Finds_the_latest_listed_version_or_the_newest_installed()
    {
        var versions = Path.GetDirectoryName(_install.Folder)!;
        var newer = Path.Combine(versions, "version-00000000000000bb");
        Directory.CreateDirectory(newer);
        File.WriteAllText(Path.Combine(newer, RobloxInstall.PlayerExe), "exe");
        File.SetLastWriteTimeUtc(Path.Combine(newer, RobloxInstall.PlayerExe), DateTime.UtcNow.AddDays(1));
        Directory.CreateDirectory(Path.Combine(versions, "version-00000000000000cc"));
        Assert.Equal(_install, RobloxInstall.Find(versions, _install.Version));
        Assert.Equal(newer, RobloxInstall.Find(versions, "version-notinstalled")!.Folder);
        Assert.Null(RobloxInstall.Find(Path.Combine(_root, "missing"), null));
    }

    [Fact]
    public void Settings_survive_a_restart_and_a_damaged_file()
    {
        var store = new SettingsStore(Path.Combine(_root, "data"));
        var saved = new LauncherSettings { Font = new("A", "a.ttf", null), Cursor = new("c.png", 0.1, 0.2, 30), Shader = new(true, 0.8), MaxDetail = true };
        store.Save(saved);
        Assert.Equal(saved, store.Load());
        File.WriteAllText(Path.Combine(_root, "data", "settings.json"), "{ broken");
        Assert.Equal(new LauncherSettings(), store.Load());
    }
}

public class SmallTests
{
    [Theory]
    [InlineData("""{"clientVersionUpload":"version-dad5a61e875c45b3"}""", "version-dad5a61e875c45b3")]
    [InlineData("""{"clientVersionUpload":"..\\..\\evil"}""", null)]
    [InlineData("""{"other":1}""", null)]
    [InlineData("<html>", null)]
    public void Only_accepts_a_real_version_name(string reply, string? expected) => Assert.Equal(expected, RobloxInstall.ParseVersion(reply));

    [Theory]
    [InlineData("roblox-player:1+launchmode:play", true)]
    [InlineData("ROBLOX://placeId=1", true)]
    [InlineData("--some-switch", false)]
    [InlineData("https://roblox.com", false)]
    [InlineData(null, false)]
    public void Recognises_roblox_links(string? text, bool expected) => Assert.Equal(expected, LaunchLinks.IsRobloxLink(text));

    [Fact]
    public void A_link_stays_one_argument()
    {
        var start = Launcher.BuildStart(new RobloxInstall(@"C:\r"), "roblox-player:1+a b\" --evil");
        Assert.Equal("roblox-player:1+a b\" --evil", Assert.Single(start.ArgumentList));
    }

    [Fact]
    public void Links_can_be_taken_over_and_given_back()
    {
        const string key = @"Software\OfirLauncherTest";
        try
        {
            var links = new LaunchLinks(@"C:\x\Ofir Launcher.exe", key);
            Assert.False(links.PointsToLauncher);
            links.SendToLauncher();
            Assert.True(links.PointsToLauncher);
            links.SendToRoblox(new RobloxInstall(@"C:\r"));
            Assert.False(links.PointsToLauncher);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(key, false); }
    }

    [Theory]
    [InlineData(0, 0, 32)]
    [InlineData(0.5, 0.5, 64)]
    [InlineData(0, 1, 32)]
    public void Cursor_size_is_limited_by_its_click_point(double x, double y, int largest) => Assert.Equal(largest, CursorImage.Largest(x, y));

    [Fact]
    public void Cursor_is_trimmed_and_its_click_point_is_centred()
    {
        var pixels = new byte[40 * 40 * 4];
        for (var y = 10; y < 20; y++) for (var x = 5; x < 15; x++) (pixels[(y * 40 + x) * 4 + 2], pixels[(y * 40 + x) * 4 + 3]) = (255, 255);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(40, 40, 96, 96, PixelFormats.Bgra32, null, pixels, 160)) } };
        var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        var picture = CursorImage.Load(stream);
        Assert.Equal((10, 10), (picture.PixelWidth, picture.PixelHeight));

        var built = BitmapDecoder.Create(new MemoryStream(CursorImage.Build(picture, 0, 0, 32)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var result = new byte[64 * 64 * 4];
        new FormatConvertedBitmap(built, PixelFormats.Bgra32, null, 0).CopyPixels(result, 256, 0);
        int Alpha(int x, int y) => result[(y * 64 + x) * 4 + 3];
        Assert.Equal(64, built.PixelWidth);
        Assert.True(Alpha(34, 34) > 200 && Alpha(60, 60) > 200);
        Assert.True(Alpha(29, 34) == 0 && Alpha(34, 29) == 0);
    }

    [Fact]
    public void Lists_installed_fonts_and_refuses_other_files()
    {
        var fonts = FontCatalog.Installed();
        var arial = Assert.Single(fonts, f => f.Name == "Arial");
        Assert.EndsWith("arial.ttf", arial.RegularFile, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("arialbd.ttf", arial.BoldFile, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Arial", FontCatalog.FromFile(arial.RegularFile).Name);
        Assert.Throws<ArgumentException>(() => FontCatalog.FromFile(@"C:\Windows\win.ini"));
    }
}
