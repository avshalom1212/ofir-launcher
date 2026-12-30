using Microsoft.Win32;

namespace OfirLauncher.Core;

/// <summary>Decides which program opens when Play is pressed on roblox.com, for this Windows user only.</summary>
public sealed class LaunchLinks(string launcherExe, string classesKey = @"Software\Classes")
{
    private static readonly string[] Schemes = ["roblox-player", "roblox"];

    public static bool IsRobloxLink(string? text) =>
        text is not null && Schemes.Any(s => text.StartsWith(s + ":", StringComparison.OrdinalIgnoreCase));

    public void SendToLauncher() => Point($"\"{launcherExe}\" \"%1\"");
    public void SendToRoblox(RobloxInstall install) => Point($"\"{install.Player}\" %1");

    public bool PointsToLauncher => Schemes.All(scheme =>
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{classesKey}\{scheme}\shell\open\command");
        return (key?.GetValue(null) as string)?.Contains(launcherExe, StringComparison.OrdinalIgnoreCase) == true;
    });

    private void Point(string command)
    {
        foreach (var scheme in Schemes)
        {
            using var root = Registry.CurrentUser.CreateSubKey($@"{classesKey}\{scheme}");
            root.SetValue(null, "URL: Roblox Protocol");
            root.SetValue("URL Protocol", "");
            using var open = root.CreateSubKey(@"shell\open\command");
            open.SetValue(null, command);
        }
    }
}
