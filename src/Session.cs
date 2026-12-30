using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OfirLauncher.Core;
using OfirLauncher.Shader;
using OfirMultiRoblox.Core;

namespace OfirLauncher;

/// <summary>Everything that must keep running while Roblox is open, with or without the launcher window.</summary>
public sealed class Session : IDisposable
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StartupAllowance = TimeSpan.FromSeconds(90);
    private const double LollipopHotX = 0.02, LollipopHotY = 0.02;

    private readonly SettingsStore _store;
    private readonly Launcher _launcher;
    private readonly LaunchLinks _links;
    private readonly SingletonHold _hold;
    private readonly DispatcherTimer _timer = new() { Interval = CheckEvery };
    private RobloxOverlay? _overlay;
    private DateTime _lastLaunch = DateTime.MinValue;

    public LauncherSettings Settings { get; private set; }
    public AccountStore Accounts { get; }
    public int ClientCount { get; private set; }
    public HoldState SeveralClients => _hold.State;
    public string? Problem { get; private set; }
    public string? InstalledVersion => _launcher.Installed?.Version;
    public bool RobloxWillUpdate => _launcher.Latest is not null && _launcher.Installed is not null && _launcher.Latest != _launcher.Installed.Version;

    /// <summary>Raised when anything shown on screen may have changed.</summary>
    public event Action? Changed;
    /// <summary>Raised once Roblox is closed and nothing needs this app in the background.</summary>
    public event Action? Idle;

    public Session(SettingsStore store, Launcher launcher, LaunchLinks links, SingletonHold hold, AccountStore accounts)
    {
        (_store, _launcher, _links, _hold, Accounts) = (store, launcher, links, hold, accounts);
        Settings = store.Load();
        if (!Accounts.Load()) Problem = "Your saved account list was damaged, so it starts empty. A copy was kept.";
        _timer.Tick += (_, _) => Check();
    }

    public void Start()
    {
        _timer.Start();
        ApplyShader();
        Check();
        _ = FindRobloxAsync();
    }

    private async Task FindRobloxAsync()
    {
        await _launcher.CheckAsync();
        Changed?.Invoke();
    }

    public void Change(Func<LauncherSettings, LauncherSettings> change)
    {
        var before = Settings;
        Settings = change(before);
        if (Settings == before) return;
        _store.Save(Settings);
        if (Settings.Shader != before.Shader) ApplyShader();
        if (Settings.HandleAllLaunches != before.HandleAllLaunches) PointLinks();
        if (Settings.SeveralClients != before.SeveralClients) Check();
        Changed?.Invoke();
    }

    /// <summary>Copies a picked file in, so moving the original later can't break the look.</summary>
    public string Keep(string file, string name) => _store.Keep(file, name);

    public void UseLollipop()
    {
        using var source = Application.GetResourceStream(new Uri("pack://application:,,,/Ofir Launcher;component/Assets/lollipop.png")).Stream;
        Directory.CreateDirectory(_store.DataFolder);
        var file = Path.Combine(_store.DataFolder, "lollipop.png");
        using (var target = File.Create(file)) source.CopyTo(target);
        Change(s => s with { Cursor = new CursorChoice(file, LollipopHotX, LollipopHotY, 32) });
    }

    public byte[]? BuildCursor()
    {
        if (Settings.Cursor is not { } cursor || !File.Exists(cursor.File)) return null;
        BitmapSource picture = CursorImage.Load(cursor.File);
        return CursorImage.Build(picture, cursor.HotX, cursor.HotY, cursor.Size);
    }

    public async Task<LaunchResult> LaunchAsync(string? link)
    {
        _lastLaunch = DateTime.UtcNow; // keeps the app alive while Roblox is still starting
        if (Settings.SeveralClients) _hold.TryEnable();
        var result = await _launcher.StartAsync(Settings, BuildCursor(), link);
        _lastLaunch = DateTime.UtcNow;
        Changed?.Invoke();
        return result;
    }

    private void Check()
    {
        if (Settings.SeveralClients) _hold.TryEnable(); else _hold.Disable();
        // A Roblox update points links back at itself.
        if (Settings.HandleAllLaunches && !_links.PointsToLauncher) _links.SendToLauncher();
        ClientCount = RobloxClients.List().Count;
        Changed?.Invoke();
        if (ClientCount == 0 && DateTime.UtcNow - _lastLaunch > StartupAllowance) Idle?.Invoke();
    }

    private void PointLinks()
    {
        if (Settings.HandleAllLaunches) _links.SendToLauncher();
        else if (_launcher.Installed is { } install) _links.SendToRoblox(install);
    }

    private void ApplyShader()
    {
        if (!Settings.Shader.On)
        {
            _overlay?.Dispose();
            _overlay = null;
            return;
        }
        if (_overlay is not null)
        {
            _overlay.Update(Settings.Shader);
            return;
        }
        Problem = null;
        _overlay = new RobloxOverlay(Settings.Shader);
        _overlay.Failed += message => _timer.Dispatcher.BeginInvoke(() =>
        {
            Problem = message;
            Change(s => s with { Shader = s.Shader with { On = false } });
        });
        _overlay.Start();
    }

    public void Dispose()
    {
        _timer.Stop();
        _overlay?.Dispose();
        _hold.Dispose();
    }
}
