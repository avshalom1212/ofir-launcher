using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OfirLauncher.Core;

/// <summary>
/// Puts the chosen font, cursor and detail level into one installed Roblox version. The originals are
/// backed up first, and every change is built from them, so any choice can be undone.
/// </summary>
/// <param name="olderBackups">Backups made by the earlier cursor script, trusted over a changed file.</param>
public sealed class LookApplier(string backupRoot, string? olderBackups = null)
{
    private const int BoldFrom = 600;
    private const string FamiliesPath = @"content\fonts\families";
    private const string FontsPath = @"content\fonts";
    private const string CursorsPath = @"content\textures\Cursors\KeyboardMouse";
    private const string FlagsPath = @"ClientSettings\ClientAppSettings.json";
    private static readonly string[] CursorFiles = ["ArrowCursor.png", "ArrowFarCursor.png"];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // Roblox ignores any flag it doesn't allow, so an outdated entry here is harmless.
    private static readonly Dictionary<string, string> DetailFlags = new()
    {
        ["DFFlagTextureQualityOverrideEnabled"] = "True",
        ["DFIntTextureQualityOverride"] = "3",
        ["FIntDebugForceMSAASamples"] = "4",
        ["DFIntDebugFRMQualityLevelOverride"] = "21",
    };

    /// <param name="cursorImage">A finished 64×64 PNG, or null for Roblox's own cursor.</param>
    public void Apply(RobloxInstall install, FontChoice? font, byte[]? cursorImage, bool maxDetail)
    {
        ApplyFont(install, font);
        ApplyCursor(install, cursorImage);
        ApplyDetail(install, maxDetail);
    }

    private void ApplyFont(RobloxInstall install, FontChoice? font)
    {
        var regular = PutFont(install, font?.RegularFile, "Regular");
        var bold = PutFont(install, font?.BoldFile, "Bold") ?? regular;
        foreach (var family in Directory.GetFiles(Path.Combine(install.Folder, FamiliesPath), "*.json"))
        {
            var original = Original(install, Path.Combine(FamiliesPath, Path.GetFileName(family)));
            WriteIfChanged(family, regular is null ? original : PointAt(original, regular, bold!));
        }
    }

    private static string? PutFont(RobloxInstall install, string? file, string weight)
    {
        if (file is null || !File.Exists(file)) return null;
        var name = $"OfirFont-{weight}{Path.GetExtension(file).ToLowerInvariant()}";
        WriteIfChanged(Path.Combine(install.Folder, FontsPath, name), File.ReadAllBytes(file));
        return "rbxasset://fonts/" + name;
    }

    internal static byte[] PointAt(byte[] family, string regular, string bold)
    {
        var root = JsonNode.Parse(family);
        var name = (string?)root?["name"] ?? "";
        // Icon and emoji fonts hold pictures, and the fallback covers languages the chosen font may lack.
        if (root?["faces"] is not JsonArray faces || name.Contains("Icon") || name.Contains("Emoji") || name.Contains("Fallback")) return family;
        foreach (var face in faces.OfType<JsonObject>())
            face["assetId"] = (int?)face["weight"] >= BoldFrom ? bold : regular;
        return JsonSerializer.SerializeToUtf8Bytes(root, Json);
    }

    private void ApplyCursor(RobloxInstall install, byte[]? image)
    {
        foreach (var name in CursorFiles)
        {
            var relative = Path.Combine(CursorsPath, name);
            var original = Original(install, relative); // backs it up, even when it's about to be replaced
            WriteIfChanged(Path.Combine(install.Folder, relative), image ?? original);
        }
    }

    // Other flags someone has set by hand are left as they are.
    private static void ApplyDetail(RobloxInstall install, bool maxDetail)
    {
        var path = Path.Combine(install.Folder, FlagsPath);
        if (!maxDetail && !File.Exists(path)) return;
        JsonObject flags;
        try { flags = File.Exists(path) ? JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject ?? [] : []; }
        catch (JsonException) { flags = []; }
        foreach (var (flag, value) in DetailFlags)
        {
            if (maxDetail) flags[flag] = value;
            else flags.Remove(flag);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WriteIfChanged(path, JsonSerializer.SerializeToUtf8Bytes(flags, Json));
    }

    private byte[] Original(RobloxInstall install, string relative)
    {
        var backup = Path.Combine(backupRoot, install.Version, relative);
        if (File.Exists(backup)) return File.ReadAllBytes(backup);
        var older = olderBackups is null ? null : Path.Combine(olderBackups, install.Version, Path.GetFileName(relative));
        var bytes = File.ReadAllBytes(older is not null && File.Exists(older) ? older : Path.Combine(install.Folder, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.WriteAllBytes(backup, bytes);
        return bytes;
    }

    // A running client can keep a font file open, so unchanged files are never rewritten.
    private static void WriteIfChanged(string path, byte[] bytes)
    {
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
        File.WriteAllBytes(path, bytes);
    }
}
