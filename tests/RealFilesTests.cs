using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using OfirLauncher.Core;
using Xunit;
namespace OfirLauncher.Tests;
/// <summary>Uses a copy of the installed Roblox's font and cursor files. The real ones are only read.</summary>
public class RealFilesTests
{
    [Fact]
    public void The_look_fits_the_installed_roblox_and_comes_off_cleanly()
    {
        if (RobloxInstall.Find(RobloxInstall.DefaultVersionsFolder, null) is not { } real) return; // Roblox isn't on this PC.
        var root = Directory.CreateTempSubdirectory("OfirReal").FullName;
        try
        {
            string[] folders = [@"content\fonts\families", @"content\textures\Cursors\KeyboardMouse"];
            var folder = Path.Combine(root, real.Version);
            foreach (var part in folders)
            {
                Directory.CreateDirectory(Path.Combine(folder, part));
                foreach (var file in Directory.GetFiles(Path.Combine(real.Folder, part))) File.Copy(file, Path.Combine(folder, part, Path.GetFileName(file)));
            }
            var install = real with { Folder = folder };
            var before = Read(folder);
            var look = new LookApplier(Path.Combine(root, "originals"));
            var cursor = new byte[] { 1, 2, 3 };
            look.Apply(install, FontCatalog.Installed().First(f => f.Name == "Comic Sans MS"), cursor, true);
            var families = Directory.GetFiles(Path.Combine(folder, folders[0]), "*.json");
            foreach (var file in families) JsonDocument.Parse(File.ReadAllText(file)).Dispose();
            var changed = families.Count(f => File.ReadAllText(f).Contains("OfirFont"));
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "real.txt"), $"{changed} of {families.Length} font families changed");
            Assert.True(changed > families.Length * 0.8);
            look.Apply(install, null, null, false);
            Assert.All(before, pair => Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key)));
        }
        finally { Directory.Delete(root, true); }
    }
    private static Dictionary<string, byte[]> Read(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
}
