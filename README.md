# Ofir Launcher

A Windows launcher for Roblox. Change the font and cursor, switch accounts, and play with a realism shader.

![The Shader tab, with the effect compared side by side](docs/shader.png)

## Download

Get [Ofir-Launcher.exe](https://github.com/avshalom1212/ofir-launcher/releases/latest/download/Ofir-Launcher.exe) and open it. It needs Windows 11 and nothing else.

Windows may warn about an unknown publisher because the app isn't signed. GitHub builds each download from the code here, and every [release](https://github.com/avshalom1212/ofir-launcher/releases) lists a SHA-256 checksum.

## What it does

- **Font:** use any installed `.ttf` or `.otf` font, or pick a file.
- **Cursor:** use any picture, choose where it clicks, and set its size.
- **Accounts:** each account gets its own browser profile. The app never reads passwords or login cookies.
- **Several clients:** run more than one Roblox client, each on a different account.
- **Shader:** glow, contact shading, warm light, film-like colour, smoother edges and sharpening.

The shader captures the Roblox window with Windows' own screen capture and shows the improved picture in a click-through window on top. It doesn't inject anything into Roblox. It can't see depth, so it isn't ray tracing, and it also affects Roblox's menus and text.

> **Status:** the automated tests pass, but the launch flow and shader still need testing with real games.

## Before you use it

This project isn't made or approved by Roblox. Changing its files, drawing over it or running several clients may break its rules. Use it at your own risk.

The launcher backs up the font and cursor files before changing them. Choosing Roblox's own font and cursor puts the originals back on the next launch.

## Build it

You need Windows 11, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the Windows SDK (10.0.26100), which compiles the shaders.

```powershell
dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o app
```

Run the tests with `dotnet test tests`. They need a graphics card and use temporary folders, so they don't change your Roblox.

## License

[MIT](LICENSE)
