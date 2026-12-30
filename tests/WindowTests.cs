using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OfirLauncher.Core;
using OfirMultiRoblox.Core;
using Xunit;

namespace OfirLauncher.Tests;

/// <summary>Runs the real window far off screen with throwaway settings, and saves pictures to look at.</summary>
public class WindowTests
{
    [Fact]
    public void Every_tab_works()
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { Run(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static void Run()
    {
        // A plain Application: the real App class would run its startup and open the real window.
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("pack://application:,,,/Ofir Launcher;component/Theme.xaml") };
        var root = Path.Combine(Path.GetTempPath(), "OfirLauncherTest_" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(root, "data"));
        var accounts = new AccountStore(Path.Combine(root, "accounts"));
        accounts.Add("Main");
        accounts.Add("Trading alt");
        var session = new Session(store, new Launcher(new LookApplier(Path.Combine(root, "originals")), Path.Combine(root, "none")),
            new LaunchLinks("x", @"Software\OfirLauncherTest"), new SingletonHold("OfirTest_" + Guid.NewGuid().ToString("N")), accounts);
        try
        {
            session.UseLollipop();
            var arial = FontCatalog.Installed().First(f => f.Name == "Comic Sans MS");
            session.Change(s => s with { Font = arial });
            var window = new MainWindow(session) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            foreach (var page in new[] { "PlayPage", "AccountsPage", "FontPage", "CursorPage", "ShaderPage" })
            {
                window.GoTo(page);
                Wait(page is "PlayPage" or "FontPage" ? 1.6 : 0.8);
                Assert.True(((Grid)window.FindName(page)).IsVisible);
                Save(window, page);
            }
            var before = ((Image)window.FindName("Valley")).Source;
            Assert.NotNull(before);
            session.Change(s => s with { Shader = s.Shader with { Warmth = 1, Bloom = 0.8 } });
            Assert.Equal(1, store.Load().Shader.Warmth);
            session.Change(s => s with { Cursor = null, Font = null });
            window.GoTo("CursorPage");
            Wait(0.6);
            Assert.Equal("Roblox's own cursor", ((TextBlock)window.FindName("CursorTitle")).Text);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)window.FindName("Notice")).Visibility);
            window.Close();
        }
        finally
        {
            session.Dispose();
            GC.Collect();
            try { Directory.Delete(root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* previewed fonts stay open until the test ends */ }
        }
    }

    private static void Wait(double seconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Save(MainWindow window, string picture)
    {
        var root = (FrameworkElement)window.FindName("Root");
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        using var file = File.Create(Path.Combine(AppContext.BaseDirectory, $"ui-{picture}.png"));
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }.Save(file);
    }
}
