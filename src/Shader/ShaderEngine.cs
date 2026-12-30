using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using OfirLauncher.Core;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace OfirLauncher.Shader;

/// <summary>Runs the realism pass on the graphics card. Use one engine from one thread at a time.</summary>
public sealed class ShaderEngine : IDisposable
{
    private const int Levels = 5;
    private const int SmallestLevel = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct Settings
    {
        public Vector2 Texel; public float Strength, Bloom, Depth, Warmth, Sharpness, Colour, Split, Time; public Vector2 Unused;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct View { public Vector2 Size; public float Time, Lean; }

    /// <summary>A texture that can be drawn into and then read by the next pass.</summary>
    private sealed class Surface : IDisposable
    {
        public readonly int Width, Height;
        public readonly ID3D11Texture2D Texture;
        public readonly ID3D11RenderTargetView Target;
        public readonly ID3D11ShaderResourceView Source;

        public Surface(ID3D11Device device, int width, int height, Format format)
        {
            (Width, Height) = (width, height);
            Texture = device.CreateTexture2D(new Texture2DDescription(format, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
            Target = device.CreateRenderTargetView(Texture);
            Source = device.CreateShaderResourceView(Texture);
        }

        public void Dispose() { Source.Dispose(); Target.Dispose(); Texture.Dispose(); }
    }

    private readonly ID3D11VertexShader _fill;
    private readonly ID3D11PixelShader _first, _shrink, _grow, _finish;
    private readonly ID3D11SamplerState _smooth;
    private readonly ID3D11Buffer _settings, _view;
    private ID3D11PixelShader? _valley;
    private Surface[] _down = [], _up = [];
    private Surface? _scene, _result;
    private ID3D11Texture2D? _readable;

    public ID3D11Device Device { get; }
    public ID3D11DeviceContext Context { get; }

    /// <param name="software">Uses the processor instead, for tests and PCs without a usable graphics card.</param>
    public ShaderEngine(bool software = false)
    {
        D3D11.D3D11CreateDevice(null, software ? DriverType.Warp : DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        (Device, Context) = (device!, context!);
        _fill = Device.CreateVertexShader(Compiled("Fill"));
        _first = PixelShader("First");
        _shrink = PixelShader("Shrink");
        _grow = PixelShader("Grow");
        _finish = PixelShader("Finish");
        _smooth = Device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
        _settings = ConstantBuffer<Settings>();
        _view = ConstantBuffer<View>();
    }

    /// <param name="split">Leaves this much of the left side untouched, for a before and after view.</param>
    public void Render(ID3D11ShaderResourceView picture, int width, int height, ID3D11RenderTargetView target, ShaderSettings look, double split, double time)
    {
        Resize(width, height);
        Begin();
        Pass(_first, _down[0].Target, _down[0].Width, _down[0].Height, 1f / width, 1f / height, picture);
        for (var i = 1; i < _down.Length; i++)
            Pass(_shrink, _down[i].Target, _down[i].Width, _down[i].Height, 1f / _down[i - 1].Width, 1f / _down[i - 1].Height, _down[i - 1].Source);
        var coarse = _down[^1];
        for (var i = _up.Length - 1; i >= 0; i--)
        {
            Pass(_grow, _up[i].Target, _up[i].Width, _up[i].Height, 1f / coarse.Width, 1f / coarse.Height, coarse.Source, _down[i].Source);
            coarse = _up[i];
        }
        look = look.Clean();
        Pass(_finish, target, width, height, new Settings
        {
            Texel = new Vector2(1f / width, 1f / height), Strength = (float)look.Strength, Bloom = (float)look.Bloom, Depth = (float)look.Depth,
            Warmth = (float)look.Warmth, Sharpness = (float)look.Sharpness, Colour = (float)look.Colour, Split = (float)split, Time = (float)(time % 100),
        }, picture, _down[1].Source, _up[0].Source);
    }

    /// <summary>Draws the preview valley through the pass and returns its pixels as BGRA rows.</summary>
    public void RenderPreview(int width, int height, double time, double lean, ShaderSettings look, double split, byte[] pixels)
    {
        EnsurePreview(width, height);
        _valley ??= PixelShader("Valley");
        Begin();
        Context.UpdateSubresource(new View { Size = new Vector2(width, height), Time = (float)time, Lean = (float)lean }, _view);
        Context.PSSetConstantBuffer(0, _view);
        Draw(_valley, _scene!.Target, width, height);
        Render(_scene.Source, width, height, _result!.Target, look, split, time);
        Read(_result.Texture, width, height, pixels);
    }

    /// <summary>Runs the pass on given pixels, for tests.</summary>
    internal byte[] Process(byte[] pixels, int width, int height, ShaderSettings look, double split = 0, int repeat = 1)
    {
        EnsurePreview(width, height);
        Context.UpdateSubresource(pixels, _scene!.Texture, 0, (uint)width * 4);
        for (var i = 0; i < repeat; i++) Render(_scene.Source, width, height, _result!.Target, look, split, 0);
        var output = new byte[pixels.Length];
        Read(_result!.Texture, width, height, output);
        return output;
    }

    internal void Read(ID3D11Texture2D texture, int width, int height, byte[] pixels)
    {
        if (_readable is null || _readable.Description.Width != width || _readable.Description.Height != height)
        {
            _readable?.Dispose();
            _readable = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1,
                BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        }
        Context.CopyResource(_readable, texture);
        var map = Context.Map(_readable, 0, MapMode.Read);
        try
        {
            for (var y = 0; y < height; y++) Marshal.Copy(map.DataPointer + y * (int)map.RowPitch, pixels, y * width * 4, width * 4);
        }
        finally { Context.Unmap(_readable, 0); }
    }

    private void Begin()
    {
        Context.IASetInputLayout(null);
        Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Context.VSSetShader(_fill);
        Context.PSSetSampler(0, _smooth);
    }

    private void Pass(ID3D11PixelShader shader, ID3D11RenderTargetView target, int width, int height, float texelX, float texelY, params ID3D11ShaderResourceView[] sources) =>
        Pass(shader, target, width, height, new Settings { Texel = new Vector2(texelX, texelY) }, sources);

    private void Pass(ID3D11PixelShader shader, ID3D11RenderTargetView target, int width, int height, Settings settings, params ID3D11ShaderResourceView[] sources)
    {
        Context.UpdateSubresource(settings, _settings);
        Context.PSSetConstantBuffer(0, _settings);
        for (var i = 0; i < sources.Length; i++) Context.PSSetShaderResource((uint)i, sources[i]);
        Draw(shader, target, width, height);
        // A texture can't be read and drawn into at once, so let go of the sources after each pass.
        for (var i = 0; i < sources.Length; i++) Context.PSSetShaderResource((uint)i, null!);
    }

    private void Draw(ID3D11PixelShader shader, ID3D11RenderTargetView target, int width, int height)
    {
        Context.OMSetRenderTargets(target);
        Context.RSSetViewport(new Viewport(width, height));
        Context.PSSetShader(shader);
        Context.Draw(3, 0);
        Context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
    }

    private void Resize(int width, int height)
    {
        int halfWidth = Math.Max(SmallestLevel, width / 2), halfHeight = Math.Max(SmallestLevel, height / 2);
        if (_down.Length > 0 && _down[0].Width == halfWidth && _down[0].Height == halfHeight) return;
        FreeLevels();
        Surface Level(int i) => new(Device, Math.Max(SmallestLevel, halfWidth >> i), Math.Max(SmallestLevel, halfHeight >> i), Format.R16G16B16A16_Float);
        _down = Enumerable.Range(0, Levels).Select(Level).ToArray();
        _up = Enumerable.Range(0, Levels - 1).Select(Level).ToArray();
    }

    private void EnsurePreview(int width, int height)
    {
        if (_scene is not null && _scene.Width == width && _scene.Height == height) return;
        _scene?.Dispose();
        _result?.Dispose();
        _scene = new Surface(Device, width, height, Format.B8G8R8A8_UNorm);
        _result = new Surface(Device, width, height, Format.B8G8R8A8_UNorm);
    }

    private ID3D11PixelShader PixelShader(string entry) => Device.CreatePixelShader(Compiled(entry));

    private ID3D11Buffer ConstantBuffer<T>() where T : unmanaged =>
        Device.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<T>(), BindFlags.ConstantBuffer));

    /// <summary>Reads a shader that the build already compiled.</summary>
    private static byte[] Compiled(string entry)
    {
        var name = entry + ".cso";
        using var stream = typeof(ShaderEngine).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var code = new byte[stream.Length];
        stream.ReadExactly(code);
        return code;
    }

    private void FreeLevels()
    {
        foreach (var level in _down.Concat(_up)) level.Dispose();
        (_down, _up) = ([], []);
    }

    public void Dispose()
    {
        FreeLevels();
        foreach (var item in new IDisposable?[] { _scene, _result, _readable, _valley, _fill, _first, _shrink, _grow, _finish, _smooth, _settings, _view, Context, Device })
            item?.Dispose();
    }
}
