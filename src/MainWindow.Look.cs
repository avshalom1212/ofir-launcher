using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OfirLauncher.Core;

namespace OfirLauncher;

public partial class MainWindow
{
    private const double KeyStep = 0.02, EdgeRoom = 40;
    private sealed record Dial(string Name, string Meaning, Func<ShaderSettings, double> Get, Func<ShaderSettings, double, ShaderSettings> Set);

    private static readonly Dial[] Dials =
    [
        new("Strength", "How much of the effect to mix in", s => s.Strength, (s, v) => s with { Strength = v }),
        new("Glow", "Light spilling from bright things", s => s.Bloom, (s, v) => s with { Bloom = v }),
        new("Depth", "Shading in corners and creases", s => s.Depth, (s, v) => s with { Depth = v }),
        new("Sunlight", "Warm light, cool shadows", s => s.Warmth, (s, v) => s with { Warmth = v }),
        new("Colour", "Muted to vivid", s => s.Colour, (s, v) => s with { Colour = v }),
        new("Sharpness", "Crisper textures and text", s => s.Sharpness, (s, v) => s with { Sharpness = v }),
    ];

    private static readonly (string Name, ShaderSettings Look)[] ReadyLooks =
    [
        ("Realistic", new()),
        ("Golden hour", new(Bloom: 0.8, Depth: 0.6, Warmth: 1, Sharpness: 0.4, Colour: 0.62)),
        ("Overcast", new(Bloom: 0.25, Depth: 0.85, Warmth: 0.12, Sharpness: 0.6, Colour: 0.2)),
        ("Vivid", new(Bloom: 0.55, Depth: 0.5, Warmth: 0.35, Sharpness: 0.7, Colour: 0.95)),
    ];

    private readonly List<Slider> _dials = [];
    private IReadOnlyList<FontChoice>? _fonts;
    private double _split = 0.7;
    private bool _comparing, _showing;
    private CursorChoice? _shownCursor;
    private bool _cursorDrawn, _fontDrawn;
    private FontChoice? _shownFont;

    // ---- Font ----

    private void LoadFonts()
    {
        if (_fonts is not null) return;
        _fonts = FontCatalog.Installed();
        FilterFonts();
    }

    private void OnFontSearch(object sender, TextChangedEventArgs e) => FilterFonts();

    private void FilterFonts()
    {
        if (_fonts is null) return;
        var found = _fonts.Where(f => f.Name.Contains(FontSearch.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        _showing = true;
        FontList.ItemsSource = found;
        FontList.SelectedItem = found.FirstOrDefault(f => f.Name == _session.Settings.Font?.Name);
        _showing = false;
        if (FontList.SelectedItem is { } chosen) FontList.ScrollIntoView(chosen);
        FontEmpty.Text = found.Count == 0 ? $"No installed font matches \"{FontSearch.Text.Trim()}\". You can pick a font file instead." : "";
    }

    private void OnFontPicked(object sender, SelectionChangedEventArgs e)
    {
        if (!_showing && FontList.SelectedItem is FontChoice font) Try(() => UseFont(font));
    }

    private void OnPickFont(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Pick a font", Filter = "Fonts|*.ttf;*.otf" };
        if (dialog.ShowDialog(this) == true) Try(() => { UseFont(FontCatalog.FromFile(dialog.FileName)); FilterFonts(); });
    }

    // Each font keeps its own file name, because a preview can hold the previous file open.
    private void UseFont(FontChoice font)
    {
        var name = string.Concat(font.Name.Where(char.IsLetterOrDigit));
        var regular = _session.Keep(font.RegularFile, $"font-{name}");
        var bold = font.BoldFile is null ? null : _session.Keep(font.BoldFile, $"font-{name}-bold");
        _session.Change(s => s with { Font = new FontChoice(font.Name, regular, bold) });
    }

    private void OnDefaultFont(object sender, RoutedEventArgs e) => Try(() =>
    {
        _session.Change(s => s with { Font = null });
        FilterFonts();
    });

    private void ShowFont(FontChoice? font)
    {
        if (_fontDrawn && font == _shownFont) return;
        (_fontDrawn, _shownFont) = (true, font);
        var family = FontFamily;
        try { if (font is not null) family = FontCatalog.Preview(font); }
        catch (Exception error) when (error is IOException or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            _error = $"The font file for {font!.Name} is missing or damaged. Pick it again.";
        }
        FontSample.FontFamily = FontSampleBold.FontFamily = PlayFont.FontFamily = family;
    }

    // ---- Cursor ----

    private void OnPickCursor(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Pick a cursor picture", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.ico" };
        if (dialog.ShowDialog(this) == true) Try(() =>
        {
            CursorImage.Load(dialog.FileName);
            var kept = _session.Keep(dialog.FileName, "cursor-" + Guid.NewGuid().ToString("N")[..8]);
            _session.Change(s => s with { Cursor = new CursorChoice(kept, 0, 0, CursorImage.Largest(0, 0)) });
        });
    }

    private void OnLollipop(object sender, RoutedEventArgs e) => Try(_session.UseLollipop);
    private void OnDefaultCursor(object sender, RoutedEventArgs e) => Try(() => _session.Change(s => s with { Cursor = null }));

    private void OnHotSpot(object sender, MouseButtonEventArgs e)
    {
        if (_session.Settings.Cursor is not { } cursor || CursorPicture.ActualWidth <= 0) return;
        var at = e.GetPosition(CursorPicture);
        double x = Math.Clamp(at.X / CursorPicture.ActualWidth, 0, 1), y = Math.Clamp(at.Y / CursorPicture.ActualHeight, 0, 1);
        Try(() => _session.Change(s => s with { Cursor = cursor with { HotX = x, HotY = y, Size = Math.Min(cursor.Size, CursorImage.Largest(x, y)) } }));
    }

    private void OnCursorSize(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_showing || _session?.Settings.Cursor is not { } cursor) return;
        Try(() => _session.Change(s => s with { Cursor = cursor with { Size = (int)Math.Round(CursorSize.Value) } }));
    }

    private void ShowCursor(CursorChoice? cursor)
    {
        if (_cursorDrawn && cursor == _shownCursor) return;
        (_cursorDrawn, _shownCursor) = (true, cursor);
        byte[]? built = null;
        try { built = _session.BuildCursor(); }
        catch (Exception error) when (IsExpected(error)) { _error = error.Message; }
        var has = cursor is not null && built is not null;
        CursorTitle.Text = has ? "Your cursor" : "Roblox's own cursor";
        CursorText.Text = has ? "Click the picture where the tip should be. Move over the valley to try it." : "Pick a picture to replace it. PNGs with a see-through background look best.";
        CursorBoard.IsEnabled = has;
        HotMark.Visibility = CursorSizeRow.Visibility = has ? Visibility.Visible : Visibility.Hidden;
        CursorPicture.Source = has ? CursorImage.Load(cursor!.File) : null;
        PlayCursor.Source = CursorPicture.Source;
        PlayCursor.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        Valley.Cursor = has ? new Cursor(CursorFile.FromPng(built!)) : Cursors.Arrow;
        if (!has) return;
        _showing = true;
        CursorSize.Maximum = CursorImage.Largest(cursor!.HotX, cursor.HotY);
        CursorSize.Value = cursor.Size;
        _showing = false;
        CursorSizeText.Text = $"{cursor.Size} px";
        PlaceHotMark(cursor);
    }

    private void PlaceHotMark(CursorChoice cursor)
    {
        var picture = (BitmapSource)CursorPicture.Source;
        var scale = CursorBoard.Width / Math.Max(picture.PixelWidth, picture.PixelHeight);
        double width = picture.PixelWidth * scale, height = picture.PixelHeight * scale;
        Canvas.SetLeft(HotMark, (CursorBoard.Width - width) / 2 + cursor.HotX * width - HotMark.Width / 2);
        Canvas.SetTop(HotMark, (CursorBoard.Height - height) / 2 + cursor.HotY * height - HotMark.Height / 2);
    }

    // ---- Shader ----

    private void BuildShaderPage()
    {
        foreach (var (name, look) in ReadyLooks)
        {
            var button = new Button { Content = name, Margin = new Thickness(0, 0, 8, 8) };
            button.Click += (_, _) => Try(() => _session.Change(s => s with { Shader = look with { On = s.Shader.On } }));
            Looks.Children.Add(button);
        }
        foreach (var dial in Dials)
        {
            var slider = new Slider { ToolTip = dial.Meaning };
            System.Windows.Automation.AutomationProperties.SetName(slider, dial.Name);
            slider.ValueChanged += (_, e) => { if (!_showing) Try(() => _session.Change(s => s with { Shader = dial.Set(s.Shader, e.NewValue) })); };
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            row.Children.Add(new TextBlock { Text = dial.Name, Width = 90, Style = (Style)FindResource("Label") });
            row.Children.Add(slider);
            Sliders.Children.Add(row);
            _dials.Add(slider);
        }
    }

    private void OnShaderSwitch(object sender, RoutedEventArgs e) => Try(() => _session.Change(s => s with { Shader = s.Shader with { On = ShaderSwitch.IsChecked == true } }));

    private void ShowShader(LauncherSettings settings)
    {
        _showing = true;
        ShaderSwitch.IsChecked = settings.Shader.On;
        DetailSwitch.IsChecked = settings.MaxDetail;
        for (var i = 0; i < Dials.Length; i++) _dials[i].Value = Dials[i].Get(settings.Shader);
        _showing = false;
        ShaderText.Text = settings.Shader.On ? "On whenever Roblox is in front." : "Off. Drag the line in the valley to compare.";
        ShowValleyLook();
    }

    // The Shader tab always shows the effect. Elsewhere the valley looks the way Roblox will.
    private void ShowValleyLook()
    {
        var shader = _session.Settings.Shader;
        Valley.SetLook(_comparing || shader.On ? shader : shader with { Strength = 0 }, _comparing ? _split : 0);
    }

    private void ShowCompare(bool comparing)
    {
        _comparing = comparing;
        Compare.Visibility = comparing ? Visibility.Visible : Visibility.Collapsed;
        PlaceHandle();
        ShowValleyLook();
    }

    private void OnHandle(object sender, DragDeltaEventArgs e) => MoveHandle(e.HorizontalChange / Math.Max(1, Root.ActualWidth));

    private void OnHandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) return;
        MoveHandle(e.Key == Key.Left ? -KeyStep : KeyStep);
        e.Handled = true;
    }

    private void MoveHandle(double by)
    {
        var width = Math.Max(1, Root.ActualWidth);
        _split = Math.Clamp(_split + by, (Panel.ActualWidth + EdgeRoom) / width, 1 - EdgeRoom / width);
        PlaceHandle();
        ShowValleyLook();
    }

    private void PlaceHandle()
    {
        var x = _split * Root.ActualWidth;
        Handle.Height = Root.ActualHeight;
        Canvas.SetLeft(Handle, x - Handle.Width / 2);
        BeforeTag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(BeforeTag, x - BeforeTag.DesiredSize.Width - 24);
        Canvas.SetLeft(AfterTag, x + 24);
    }
}
