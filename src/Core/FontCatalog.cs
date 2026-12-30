using System.IO;
using System.Windows;
using System.Windows.Media;

namespace OfirLauncher.Core;

public static class FontCatalog
{
    private static readonly string[] Usable = [".ttf", ".otf"];

    /// <summary>Installed fonts Roblox can load. Font collections (.ttc) aren't supported by Roblox.</summary>
    public static IReadOnlyList<FontChoice> Installed() =>
        Fonts.SystemFontFamilies.Select(Describe).OfType<FontChoice>().OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static FontChoice FromFile(string file)
    {
        if (!Usable.Contains(Path.GetExtension(file).ToLowerInvariant())) throw new ArgumentException("Pick a .ttf or .otf font file.");
        try
        {
            var glyphs = new GlyphTypeface(new Uri(file));
            return new FontChoice(glyphs.FamilyNames.Values.FirstOrDefault() ?? Path.GetFileNameWithoutExtension(file), file, null);
        }
        catch (Exception e) when (e is FileFormatException or NotSupportedException or IOException or ArgumentException)
        {
            throw new ArgumentException("That font file is damaged or isn't a real font.");
        }
    }

    /// <summary>The font as WPF can show it, for previews.</summary>
    public static FontFamily Preview(FontChoice font)
    {
        // WPF finds a loose font by its folder and the name inside the file.
        var name = new GlyphTypeface(new Uri(font.RegularFile)).FamilyNames.Values.First();
        return new FontFamily(new Uri(Path.GetDirectoryName(font.RegularFile) + Path.DirectorySeparatorChar), "./#" + name);
    }

    private static FontChoice? Describe(FontFamily family)
    {
        try
        {
            var regular = FileOf(family, FontWeights.Normal);
            if (regular is null) return null;
            var bold = FileOf(family, FontWeights.Bold);
            return new FontChoice(family.FamilyNames.Values.FirstOrDefault() ?? family.Source, regular, bold == regular ? null : bold);
        }
        catch (Exception e) when (e is FileFormatException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null; // One broken installed font shouldn't hide the rest.
        }
    }

    private static string? FileOf(FontFamily family, FontWeight weight)
    {
        var typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
        if (!typeface.TryGetGlyphTypeface(out var glyphs) || !glyphs.FontUri.IsFile) return null;
        var path = glyphs.FontUri.LocalPath;
        return Usable.Contains(Path.GetExtension(path).ToLowerInvariant()) ? path : null;
    }
}
