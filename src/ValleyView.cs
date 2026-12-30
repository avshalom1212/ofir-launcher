using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OfirLauncher.Core;
using OfirLauncher.Shader;

namespace OfirLauncher;

/// <summary>The live valley behind the launcher. It's drawn through the real shader, so it previews every setting.</summary>
public sealed class ValleyView : Image
{
    private const int MostWidth = 1280;
    private const int ActiveFrameMs = 33, IdleFrameMs = 100;
    private const double SettleSpeed = 5;

    private sealed record Request(int Width, int Height, ShaderSettings Look, double Split, double Lean, int FrameMs);

    private readonly AutoResetEvent _changed = new(false);
    private volatile Request _request = new(0, 0, new(), 0, 0, 0);
    private volatile bool _closed;
    private WriteableBitmap? _bitmap;
    private Thread? _thread;

    public event Action<string>? Failed;

    public ValleyView()
    {
        Stretch = Stretch.Fill;
        SizeChanged += (_, e) =>
        {
            var scale = Math.Min(1, MostWidth / Math.Max(1, e.NewSize.Width));
            Ask(_request with { Width = (int)(e.NewSize.Width * scale), Height = (int)(e.NewSize.Height * scale) });
        };
    }

    // The picture has no natural size of its own, so it fills whatever space it's given.
    protected override Size MeasureOverride(Size space) => new(double.IsInfinity(space.Width) ? 0 : space.Width, double.IsInfinity(space.Height) ? 0 : space.Height);
    protected override Size ArrangeOverride(Size space) => space;

    public void SetLook(ShaderSettings look, double split) => Ask(_request with { Look = look, Split = split });
    public void LeanTowards(double across) => _request = _request with { Lean = 0.5 - across };

    public void SetActivity(bool visible, bool focused)
    {
        var moving = SystemParameters.ClientAreaAnimation;
        Ask(_request with { FrameMs = !visible || !moving ? 0 : focused ? ActiveFrameMs : IdleFrameMs });
        if (_thread is not null) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "Valley" };
        _thread.Start();
    }

    public void Close()
    {
        _closed = true;
        _changed.Set();
    }

    private void Ask(Request request)
    {
        _request = request;
        _changed.Set();
    }

    private void Run()
    {
        try
        {
            using var engine = new ShaderEngine();
            var clock = Stopwatch.StartNew();
            byte[] pixels = [];
            double time = 0, lean = 0, split = _request.Split;
            while (!_closed)
            {
                var request = _request;
                var step = Math.Min(clock.Elapsed.TotalSeconds, 0.12);
                clock.Restart();
                time += step;
                var ease = 1 - Math.Exp(-SettleSpeed * step);
                lean += (request.Lean - lean) * ease;
                split = request.Split;
                if (request.Width > 0 && request.Height > 0)
                {
                    if (pixels.Length != request.Width * request.Height * 4) pixels = new byte[request.Width * request.Height * 4];
                    engine.RenderPreview(request.Width, request.Height, time, lean, request.Look, split, pixels);
                    Dispatcher.Invoke(() => Put(pixels, request.Width, request.Height));
                }
                var rest = request.FrameMs == 0 ? Timeout.Infinite : Math.Max(1, request.FrameMs - (int)clock.ElapsedMilliseconds);
                _changed.WaitOne(rest);
                // Dragging a slider asks for many frames, so keep to the frame rate then too.
                if (!_closed && clock.ElapsedMilliseconds < ActiveFrameMs) Thread.Sleep(ActiveFrameMs - (int)clock.ElapsedMilliseconds);
            }
        }
        catch (Exception e) when (e is TaskCanceledException or OperationCanceledException)
        {
            // The app is closing.
        }
        catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or System.Runtime.InteropServices.COMException)
        {
            Dispatcher.BeginInvoke(() => Failed?.Invoke("Your graphics card couldn't run the preview, so the shader may not work either."));
        }
    }

    private void Put(byte[] pixels, int width, int height)
    {
        if (_bitmap is null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
            Source = _bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
        _bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
    }
}
