using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using OfirLauncher.Core;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace OfirLauncher.Shader;

/// <summary>
/// Shows the game window's picture through the realism pass, in a click-through window laid over it.
/// The picture comes from Windows' own screen capture. Nothing is loaded into or read from the game.
/// </summary>
public sealed class RobloxOverlay : IDisposable
{
    private const int IdleWaitMs = 40;
    private const int FramesWaiting = 2;
    private readonly Func<IntPtr> _findGame;
    private readonly Thread _thread;
    private readonly ManualResetEvent _stop = new(false);
    private readonly AutoResetEvent _frameReady = new(false);
    private volatile ShaderSettings _look;
    private long _framesShown;
    private IntPtr _lastFront;
    private bool _lastWasRoblox;

    /// <summary>Raised on the overlay's own thread if the shader has to stop.</summary>
    public event Action<string>? Failed;
    internal long FramesShown => Interlocked.Read(ref _framesShown);
    internal byte[]? LastPicture { get; private set; }
    /// <summary>Keeps each finished picture and shows the layer off screen, so tests don't cover the desktop.</summary>
    internal bool Testing { get; init; }
    private const int OffScreen = -20000;

    /// <param name="findGame">The window to improve right now, or zero to hide.</param>
    public RobloxOverlay(ShaderSettings look, Func<IntPtr>? findGame = null)
    {
        _look = look;
        _findGame = findGame ?? RobloxInFront;
        _thread = new Thread(Run) { IsBackground = true, Name = "Realism shader" };
        _thread.SetApartmentState(ApartmentState.MTA);
    }

    public void Start() => _thread.Start();

    public void Update(ShaderSettings look) => _look = look;

    /// <summary>The front window, if it belongs to a Roblox client.</summary>
    private IntPtr RobloxInFront()
    {
        var window = GetForegroundWindow();
        if (window == _lastFront) return _lastWasRoblox ? window : IntPtr.Zero;
        // Looking up a program's name is slow, so only do it when the front window changes.
        (_lastFront, _lastWasRoblox) = (window, IsRoblox(window));
        return _lastWasRoblox ? window : IntPtr.Zero;
    }

    private static bool IsRoblox(IntPtr window)
    {
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var id) == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName == "RobloxPlayerBeta";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    private void Run()
    {
        try
        {
            using var engine = new ShaderEngine();
            using var layer = new Layer(engine);
            Capture? capture = null;
            var waits = new WaitHandle[] { _stop, _frameReady };
            try
            {
                while (WaitHandle.WaitAny(waits, IdleWaitMs) != 0)
                {
                    Layer.PumpMessages();
                    var game = _findGame();
                    if (game == IntPtr.Zero || !ClientArea(game, out var area))
                    {
                        layer.Hide();
                        continue;
                    }
                    if (capture?.Window != game)
                    {
                        layer.Hide();
                        capture?.Dispose();
                        capture = null;
                        capture = new Capture(engine, game, _frameReady);
                    }
                    if (!capture.TakeLatest(area)) continue;
                    layer.Show(capture.Picture!, Testing ? area with { X = OffScreen, Y = OffScreen } : area, _look);
                    Interlocked.Increment(ref _framesShown);
                    if (Testing) LastPicture = layer.CopyPicture();
                }
            }
            finally { capture?.Dispose(); }
        }
        catch (Exception e) when (e is SharpGenException or COMException or Win32Exception or InvalidOperationException or ArgumentException)
        {
            Failed?.Invoke($"The shader stopped: {e.Message}");
        }
    }

    public void Dispose()
    {
        _stop.Set();
        if (_thread.IsAlive && _thread != Thread.CurrentThread) _thread.Join(TimeSpan.FromSeconds(3));
    }

    /// <summary>The game's picture area on screen, without the title bar.</summary>
    private static bool ClientArea(IntPtr window, out Area area)
    {
        area = default;
        if (!IsWindowVisible(window) || IsIconic(window) || !GetClientRect(window, out var client)) return false;
        var corner = new Point2();
        ClientToScreen(window, ref corner);
        if (DwmGetWindowAttribute(window, ExtendedFrameBounds, out var frame, Marshal.SizeOf<Rect4>()) != 0) return false;
        area = new Area(corner.X, corner.Y, client.Right - client.Left, client.Bottom - client.Top, corner.X - frame.Left, corner.Y - frame.Top);
        return area.Width >= 64 && area.Height >= 64;
    }

    private readonly record struct Area(int X, int Y, int Width, int Height, int InsetX, int InsetY);

    /// <summary>Receives one window's frames and keeps the newest.</summary>
    private sealed class Capture : IDisposable
    {
        private readonly ShaderEngine _engine;
        private readonly IDirect3DDevice _device;
        private readonly Direct3D11CaptureFramePool _pool;
        private readonly GraphicsCaptureSession _session;
        private Windows.Graphics.SizeInt32 _size;
        private ID3D11Texture2D? _copy;

        public IntPtr Window { get; }
        public ID3D11ShaderResourceView? Picture { get; private set; }

        public Capture(ShaderEngine engine, IntPtr window, AutoResetEvent ready)
        {
            (_engine, Window) = (engine, window);
            var item = GraphicsCaptureItem.TryCreateFromWindowId(new Windows.UI.WindowId((ulong)window))
                ?? throw new InvalidOperationException("Windows wouldn't share the Roblox window.");
            using var dxgi = engine.Device.QueryInterface<IDXGIDevice>();
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var pointer));
            try { _device = MarshalInterface<IDirect3DDevice>.FromAbi(pointer); }
            finally { Marshal.Release(pointer); }
            _size = item.Size;
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, FramesWaiting, _size);
            _pool.FrameArrived += (_, _) => { try { ready.Set(); } catch (ObjectDisposedException) { } };
            _session = _pool.CreateCaptureSession(item);
            _session.IsCursorCaptureEnabled = false;
            _session.IsBorderRequired = false;
            _session.StartCapture();
        }

        public bool TakeLatest(Area area)
        {
            Direct3D11CaptureFrame? newest = null;
            while (_pool.TryGetNextFrame() is { } frame)
            {
                newest?.Dispose();
                newest = frame;
            }
            if (newest is null) return false;
            using (newest)
            {
                if (newest.ContentSize.Width != _size.Width || newest.ContentSize.Height != _size.Height)
                {
                    _size = newest.ContentSize;
                    _pool.Recreate(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, FramesWaiting, _size);
                    return false;
                }
                var access = CastExtensions.As<IDirect3DDxgiInterfaceAccess>(newest.Surface);
                var id = typeof(ID3D11Texture2D).GUID;
                using var texture = new ID3D11Texture2D(access.GetInterface(ref id));
                int left = Math.Max(0, area.InsetX), top = Math.Max(0, area.InsetY);
                int right = Math.Min(_size.Width, left + area.Width), bottom = Math.Min(_size.Height, top + area.Height);
                if (right <= left || bottom <= top) return false;
                Fit(area.Width, area.Height);
                _engine.Context.CopySubresourceRegion(_copy!, 0, 0, 0, 0, texture, 0, new Box(left, top, 0, right, bottom, 1));
                return true;
            }
        }

        private void Fit(int width, int height)
        {
            if (_copy is not null && _copy.Description.Width == width && _copy.Description.Height == height) return;
            Picture?.Dispose();
            _copy?.Dispose();
            _copy = _engine.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource));
            Picture = _engine.Device.CreateShaderResourceView(_copy);
        }

        public void Dispose()
        {
            _session.Dispose();
            _pool.Dispose();
            _device.Dispose();
            Picture?.Dispose();
            _copy?.Dispose();
        }
    }

    /// <summary>The click-through window on top of the game.</summary>
    private sealed class Layer : IDisposable
    {
        private const string ClassName = "OfirRealismLayer";
        private static readonly WindowProcedure Procedure = (window, message, w, l) =>
            message == HitTest ? PassThrough : DefWindowProcW(window, message, w, l);
        private readonly ShaderEngine _engine;
        private readonly IntPtr _window;
        private readonly IDCompositionDevice _composer;
        private readonly IDCompositionTarget _target;
        private readonly IDCompositionVisual _visual;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private IDXGISwapChain1? _chain;
        private Area _area;
        private bool _shown;

        public Layer(ShaderEngine engine)
        {
            _engine = engine;
            var description = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Procedure = Marshal.GetFunctionPointerForDelegate(Procedure), Name = ClassName, Instance = GetModuleHandleW(null) };
            RegisterClassExW(ref description); // Already registered after a restart, which is fine.
            _window = CreateWindowExW(Topmost | ClickThrough | Layered | ToolWindow | NoActivate | NoOwnPicture, ClassName, "Realism shader", Popup, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, description.Instance, IntPtr.Zero);
            if (_window == IntPtr.Zero) throw new Win32Exception();
            SetLayeredWindowAttributes(_window, 0, 255, LayeredAlpha);
            using var dxgi = engine.Device.QueryInterface<IDXGIDevice>();
            _composer = DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi);
            _composer.CreateTargetForHwnd(_window, true, out _target).CheckError();
            _visual = _composer.CreateVisual();
            _target.SetRoot(_visual).CheckError();
        }

        public void Show(ID3D11ShaderResourceView picture, Area area, ShaderSettings look)
        {
            if (_chain is null || area.Width != _area.Width || area.Height != _area.Height) MakeChain(area);
            using (var back = _chain!.GetBuffer<ID3D11Texture2D>(0))
            using (var target = _engine.Device.CreateRenderTargetView(back))
                _engine.Render(picture, area.Width, area.Height, target, look, 0, _clock.Elapsed.TotalSeconds);
            _chain.Present(0, PresentFlags.None).CheckError();
            if (_shown && area == _area) return;
            _area = area;
            _shown = true;
            SetWindowPos(_window, TopmostPlace, area.X, area.Y, area.Width, area.Height, KeepInactive | ShowIt);
        }

        public void Hide()
        {
            if (!_shown) return;
            _shown = false;
            ShowWindow(_window, 0);
        }

        public byte[] CopyPicture()
        {
            var pixels = new byte[_area.Width * _area.Height * 4];
            using var back = _chain!.GetBuffer<ID3D11Texture2D>(1);
            _engine.Read(back, _area.Width, _area.Height, pixels);
            return pixels;
        }

        private void MakeChain(Area area)
        {
            if (_chain is not null)
            {
                _chain.ResizeBuffers(2, (uint)area.Width, (uint)area.Height, Format.Unknown, SwapChainFlags.None).CheckError();
                return;
            }
            using var dxgi = _engine.Device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            _chain = factory.CreateSwapChainForComposition(_engine.Device, new SwapChainDescription1
            {
                Width = (uint)area.Width, Height = (uint)area.Height, Format = Format.B8G8R8A8_UNorm, BufferCount = 2,
                BufferUsage = Usage.RenderTargetOutput, SampleDescription = new SampleDescription(1, 0), Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipSequential, AlphaMode = AlphaMode.Ignore,
            });
            _visual.SetContent(_chain).CheckError();
            _composer.Commit().CheckError();
        }

        public static void PumpMessages()
        {
            while (PeekMessageW(out var message, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(ref message);
        }

        public void Dispose()
        {
            DestroyWindow(_window);
            _visual.Dispose();
            _target.Dispose();
            _composer.Dispose();
            _chain?.Dispose();
        }
    }

    private const uint Topmost = 0x8, ClickThrough = 0x20, ToolWindow = 0x80, Layered = 0x80000, NoOwnPicture = 0x200000, NoActivate = 0x8000000;
    private const uint Popup = 0x80000000, LayeredAlpha = 2, HitTest = 0x84, KeepInactive = 0x10, ShowIt = 0x40;
    private const int ExtendedFrameBounds = 9;
    private static readonly IntPtr TopmostPlace = -1, PassThrough = -1;

    private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] private struct Point2 { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect4 { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public Point2 At; public uint Extra; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass { public int Size; public uint Style; public IntPtr Procedure; public int ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Background; public string? Menu; public string Name; public IntPtr SmallIcon; }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess { IntPtr GetInterface(ref Guid id); }

    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr device);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect4 value, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect4 area);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point2 point);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Message message, IntPtr window, uint first, uint last, uint remove);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Message message);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(ref WindowClass description);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint extra, string name, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
}
