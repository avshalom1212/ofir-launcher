using System.IO;
using System.Windows;
using System.Windows.Media;
using OfirLauncher.Core;
using Xunit;
namespace OfirLauncher.Tests;
public class FontPreviewTests
{
    [Fact]
    public void Preview_shows_the_chosen_file_even_when_it_was_copied()
    {
        var folder = Directory.CreateTempSubdirectory("OfirFont ").FullName;
        var copy = Path.Combine(folder, "font-Comic.ttf");
        File.Copy(@"C:\Windows\Fonts\comic.ttf", copy);
        foreach (var file in new[] { @"C:\Windows\Fonts\comic.ttf", copy })
        {
            var family = FontCatalog.Preview(new FontChoice("Comic Sans MS", file, null));
            Assert.True(new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var glyphs), family.Source);
            Assert.True(string.Equals(glyphs.FontUri.LocalPath, file, StringComparison.OrdinalIgnoreCase), $"{file} -> {glyphs.FontUri} ({family.Source})");
        }
    }
}
