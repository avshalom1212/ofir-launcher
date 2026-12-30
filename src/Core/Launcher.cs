using System.Diagnostics;
using System.IO;
using OfirMultiRoblox.Core;

namespace OfirLauncher.Core;

public sealed record LaunchResult(bool Updating, bool LookInUse);

/// <summary>Applies the saved look, then starts Roblox.</summary>
public sealed class Launcher(LookApplier look, string versionsFolder)
{
    public RobloxInstall? Installed { get; private set; }
    public string? Latest { get; private set; }

    public async Task CheckAsync()
    {
        Latest = await RobloxInstall.LatestVersionAsync();
        Installed = RobloxInstall.Find(versionsFolder, Latest);
    }

    public async Task<LaunchResult> StartAsync(LauncherSettings settings, byte[]? cursorImage, string? link)
    {
        if (link is not null && !LaunchLinks.IsRobloxLink(link)) throw new ArgumentException("That isn't a Roblox link.");
        await CheckAsync();
        var install = Installed ?? throw new InvalidOperationException("Roblox isn't installed. Get it from roblox.com first.");
        var lookInUse = false;
        try { await Task.Run(() => look.Apply(install, settings.Font, cursorImage, settings.MaxDetail)); }
        catch (IOException) when (RobloxClients.List().Count > 0) { lookInUse = true; } // A running client holds the files, but another one can still open.
        using var process = Process.Start(BuildStart(install, link));
        return new LaunchResult(Updating: Latest is not null && Latest != install.Version, lookInUse);
    }

    internal static ProcessStartInfo BuildStart(RobloxInstall install, string? link)
    {
        var start = new ProcessStartInfo(install.Player) { UseShellExecute = false, WorkingDirectory = install.Folder };
        if (link is not null) start.ArgumentList.Add(link);
        return start;
    }
}
