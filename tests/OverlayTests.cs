using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using OfirLauncher.Core;
using OfirLauncher.Shader;
using Xunit;

namespace OfirLauncher.Tests;

/// <summary>Uses a small window of its own, placed behind everything else. It never captures Roblox or the desktop.</summary>
public class OverlayTests
{
    [Fact]
    public void Captures_a_window_and_shows_the_improved_picture()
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
        var window = new Window { Left = 200, Top = 200, Width = 320, Height = 200, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        // Send it to the back before it is ever shown.
        SetWindowPos(new WindowInteropHelper(window).EnsureHandle(), 1, 0, 0, 0, 0, 0x13);
        window.Show();
        SetWindowPos(new WindowInteropHelper(window).Handle, 1, 0, 0, 0, 0, 0x13);
        // Software drawing keeps working when another window covers this one; hardware drawing pauses.
        HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        var paints = 0;
        // Hidden windows aren't asked to repaint, so a fast timer does it.
        var painter = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(1) };
        painter.Tick += (_, _) =>
        {
            window.Background = new SolidColorBrush(Color.FromRgb(40, 230, (byte)(40 + paints++ % 2)));
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        };
        painter.Start();
        string? error = null;
        var handle = new WindowInteropHelper(window).Handle;
        using (var overlay = new RobloxOverlay(new ShaderSettings(On: true), () => handle) { Testing = true })
        {
            overlay.Failed += message => error = message;
            overlay.Start();
            var cpu = Process.GetCurrentProcess().TotalProcessorTime;
            Wait(3);
            var used = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds / 3;
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "overlay.txt"), $"{overlay.FramesShown / 3.0:F0} of {paints / 3.0:F0} frames per second, {used:P0} of one core (with test copies)");
            Assert.Null(error);
            Assert.True(overlay.FramesShown > 20, $"Only {overlay.FramesShown} frames");
            var picture = overlay.LastPicture!;
            var middle = picture.Length / 8 * 4;
            Assert.InRange(picture[middle + 1], 120, 240);
            Assert.NotEqual((40, 230), (picture[middle + 2], picture[middle + 1]));
        }
        painter.Stop();
        window.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    private static void Wait(double seconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
