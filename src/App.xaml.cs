using System.IO;
using System.IO.Pipes;
using System.Windows;
using OfirLauncher.Core;
using OfirMultiRoblox.Core;

namespace OfirLauncher;

public partial class App : Application
{
    private const string AppTitle = "Ofir Launcher", OnlyCopyName = "OfirLauncher_OnlyCopy", PipeName = "OfirLauncher_Links", ShowWindow = "show";
    internal const string InUse = "Another Roblox is using the files. Close every client to change the look.";
    private const int LongestMessage = 16 * 1024, ConnectMs = 3000;
    private readonly CancellationTokenSource _closing = new();
    private Mutex? _onlyCopy;
    private Session? _session;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"Something went wrong: {args.Exception.Message}", AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        var link = e.Args.FirstOrDefault(LaunchLinks.IsRobloxLink);
        _onlyCopy = new Mutex(false, OnlyCopyName, out var isFirst);
        if (!isFirst)
        {
            SendToFirstCopy(link ?? ShowWindow);
            Shutdown();
            return;
        }
        _session = CreateSession();
        _session.Idle += () => { if (_window is null) Shutdown(); };
        _ = ListenAsync();
        if (link is null) OpenWindow();
        else _ = PlayAsync(link);
        _session.Start();
    }

    private static Session CreateSession()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var store = new SettingsStore(Path.Combine(local, "OfirLauncher"));
        var olderCursors = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Cursors", "roblox-backup");
        var look = new LookApplier(Path.Combine(store.DataFolder, "originals"), olderCursors);
        var firstRun = store.IsFirstRun;
        var session = new Session(store, new Launcher(look, RobloxInstall.DefaultVersionsFolder), new LaunchLinks(Environment.ProcessPath!),
            new SingletonHold(), new AccountStore(Path.Combine(local, "OfirMultiRoblox")));
        // Someone who already used the cursor script keeps that cursor.
        if (firstRun && Directory.Exists(olderCursors)) session.UseLollipop();
        return session;
    }

    private void OpenWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow(_session!);
            _window.Closed += (_, _) =>
            {
                _window = null;
                // The shader and several-clients setting keep working until Roblox closes.
                if (_session!.ClientCount == 0) Shutdown();
            };
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private async Task PlayAsync(string link)
    {
        var notice = new StartingWindow();
        notice.Show();
        try
        {
            var result = await _session!.LaunchAsync(link);
            notice.Finish(result.LookInUse ? InUse : result.Updating ? "Roblox is updating. Your font and cursor return next time." : "Roblox is opening with your look.");
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            notice.Finish(error.Message);
            if (_window is null) OpenWindow();
        }
    }

    private static void SendToFirstCopy(string message)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(ConnectMs);
            using var writer = new StreamWriter(pipe);
            writer.WriteLine(message);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("Ofir Launcher is already open but isn't answering. Close it and try again.", AppTitle);
        }
    }

    private async Task ListenAsync()
    {
        while (!_closing.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_closing.Token);
                var buffer = new char[LongestMessage];
                using var reader = new StreamReader(pipe);
                using var timeout = new CancellationTokenSource(ConnectMs);
                var length = await reader.ReadBlockAsync(buffer.AsMemory(), timeout.Token);
                var message = new string(buffer, 0, length).Trim();
                if (LaunchLinks.IsRobloxLink(message)) _ = PlayAsync(message);
                else if (message == ShowWindow) OpenWindow();
            }
            catch (OperationCanceledException) { /* closing, or a sender that never finished */ }
            catch (IOException) { await Task.Delay(500); }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _closing.Cancel();
        _session?.Dispose();
        _onlyCopy?.Dispose();
        base.OnExit(e);
    }
}
