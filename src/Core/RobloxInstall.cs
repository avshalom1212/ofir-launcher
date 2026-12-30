using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OfirLauncher.Core;

public sealed partial record RobloxInstall(string Folder)
{
    public const string PlayerExe = "RobloxPlayerBeta.exe";
    private const string VersionAddress = "https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    public static string DefaultVersionsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");

    public string Version => Path.GetFileName(Folder);
    public string Player => Path.Combine(Folder, PlayerExe);

    /// <summary>The newest version Roblox lists if it's installed, or else the most recently installed one.</summary>
    public static RobloxInstall? Find(string versionsFolder, string? latestVersion)
    {
        if (!Directory.Exists(versionsFolder)) return null;
        var installs = Directory.GetDirectories(versionsFolder, "version-*").Select(f => new RobloxInstall(f)).Where(i => File.Exists(i.Player)).ToList();
        return installs.FirstOrDefault(i => i.Version == latestVersion)
            ?? installs.MaxBy(i => File.GetLastWriteTimeUtc(i.Player));
    }

    /// <summary>Null when offline. The launcher then uses whatever is installed.</summary>
    public static async Task<string?> LatestVersionAsync()
    {
        try { return ParseVersion(await Http.GetStringAsync(VersionAddress)); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }

    internal static string? ParseVersion(string json)
    {
        try
        {
            using var reply = JsonDocument.Parse(json);
            var version = reply.RootElement.GetProperty("clientVersionUpload").GetString();
            return version is not null && VersionPattern().IsMatch(version) ? version : null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    [GeneratedRegex("^version-[0-9a-f]{16}$")] private static partial Regex VersionPattern();
}
