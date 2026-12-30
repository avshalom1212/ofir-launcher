using System.IO;
using System.Text.Json;

namespace OfirLauncher.Core;

public sealed record FontChoice(string Name, string RegularFile, string? BoldFile);

/// <param name="HotX">Click point across the picture, 0 to 1.</param>
public sealed record CursorChoice(string File, double HotX, double HotY, int Size);

public sealed record ShaderSettings(
    bool On = false, double Strength = 1, double Bloom = 0.5, double Depth = 0.55, double Warmth = 0.5, double Sharpness = 0.5, double Colour = 0.5)
{
    public ShaderSettings Clean() => this with
    {
        Strength = Unit(Strength), Bloom = Unit(Bloom), Depth = Unit(Depth), Warmth = Unit(Warmth), Sharpness = Unit(Sharpness), Colour = Unit(Colour),
    };

    private static double Unit(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0.5;
}

public sealed record LauncherSettings
{
    public FontChoice? Font { get; init; }
    public CursorChoice? Cursor { get; init; }
    public ShaderSettings Shader { get; init; } = new();
    public bool MaxDetail { get; init; }
    public bool HandleAllLaunches { get; init; }
    public bool SeveralClients { get; init; } = true;
}

public sealed class SettingsStore(string dataFolder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private string FilePath => Path.Combine(dataFolder, "settings.json");
    public string DataFolder => dataFolder;
    public bool IsFirstRun => !File.Exists(FilePath);

    public LauncherSettings Load()
    {
        if (IsFirstRun) return new LauncherSettings();
        try
        {
            var saved = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(FilePath)) ?? new();
            return saved with { Shader = (saved.Shader ?? new()).Clean() };
        }
        catch (JsonException)
        {
            File.Copy(FilePath, FilePath + ".damaged", overwrite: true);
            return new LauncherSettings();
        }
    }

    public void Save(LauncherSettings settings)
    {
        Directory.CreateDirectory(dataFolder);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(settings, Json));
        File.Move(FilePath + ".tmp", FilePath, overwrite: true);
    }

    /// <summary>Copies a picked file into the data folder, so moving the original can't break the look.</summary>
    public string Keep(string sourceFile, string name)
    {
        Directory.CreateDirectory(dataFolder);
        var kept = Path.Combine(dataFolder, name + Path.GetExtension(sourceFile).ToLowerInvariant());
        if (!string.Equals(Path.GetFullPath(sourceFile), Path.GetFullPath(kept), StringComparison.OrdinalIgnoreCase))
            File.Copy(sourceFile, kept, overwrite: true);
        return kept;
    }
}
