using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OfirLauncher.Core;
using OfirMultiRoblox.Core;

namespace OfirLauncher;

/// <summary>The window frame, tabs, Play and Accounts. Font, cursor and shader live in MainWindow.Look.cs.</summary>
public partial class MainWindow : Window
{
    // A borderless window hangs this far past the screen edge when maximized.
    private const double MaximizedOverhang = 7;
    private const string MaximizeGlyph = "\uE922", RestoreGlyph = "\uE923";
    private readonly Session _session;
    private readonly ObservableCollection<Account> _accounts = [];
    private Grid? _page;
    private TaskCompletionSource<bool>? _answer;
    private string? _error;
    private bool _launching;

    public MainWindow(Session session)
    {
        InitializeComponent();
        _session = session;
        AccountList.ItemsSource = _accounts;
        BuildShaderPage();
        ShowAccounts();
        ShowAll();
        _session.Changed += ShowAll;
        Valley.Failed += ShowError;
        Loaded += (_, _) => { ((RadioButton)Tabs.Children[0]).IsChecked = true; UpdateValley(); };
        Closed += (_, _) => { _session.Changed -= ShowAll; Valley.Close(); };
        Activated += (_, _) => UpdateValley();
        Deactivated += (_, _) => UpdateValley();
        SizeChanged += (_, _) => PlaceHandle();
        MouseMove += (_, e) => Valley.LeanTowards(e.GetPosition(this).X / Math.Max(1, ActualWidth));
        StateChanged += (_, _) =>
        {
            var maximized = WindowState == WindowState.Maximized;
            Root.Margin = new Thickness(maximized ? MaximizedOverhang : 0);
            MaximizeButton.Content = maximized ? RestoreGlyph : MaximizeGlyph;
            UpdateValley();
        };
    }

    private void UpdateValley() => Valley.SetActivity(WindowState != WindowState.Minimized, IsActive);

    private void ShowAll()
    {
        var settings = _session.Settings;
        ShowPlay(settings);
        ShowFont(settings.Font);
        ShowCursor(settings.Cursor);
        ShowShader(settings);
        var notice = _error ?? _session.Problem;
        Notice.Text = notice ?? "";
        Notice.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowError(string? message)
    {
        _error = message;
        ShowAll();
    }

    private void ShowPlay(LauncherSettings settings)
    {
        (PlayTitle.Text, PlayText.Text) = _launching ? ("Starting Roblox", "Putting your font and cursor in place.")
            : _session.RobloxWillUpdate ? ("Roblox has an update", "It installs when you press Play. Your font and cursor come back on the launch after that.")
            : _session.ClientCount > 0 ? (_session.ClientCount == 1 ? "Roblox is running" : $"{_session.ClientCount} clients running", "Font and cursor changes show up the next time Roblox opens.")
            : ("Ready to play", "Opens Roblox with everything below already in place.");
        PlayButton.IsEnabled = !_launching;
        PlayFont.Text = settings.Font?.Name ?? "Roblox's own";
        PlayShader.Text = settings.Shader.On ? "On" : "Off";
        PlayCursorName.Text = settings.Cursor is null ? "Roblox's own" : "Your picture";
        AllSwitch.IsChecked = settings.HandleAllLaunches;
        SeveralSwitch.IsChecked = settings.SeveralClients;
        SeveralText.Text = settings.SeveralClients && _session.SeveralClients == HoldState.Blocked
            ? "Waiting: close the Roblox that's already open, maybe in the tray."
            : "Each one needs a different account.";
        Footer.Text = "Not made by Roblox. Changing its files or running several clients may break its rules.";
    }

    private void OnTab(object sender, RoutedEventArgs e)
    {
        var tab = (RadioButton)sender;
        var next = (Grid)FindName((string)tab.Tag);
        if (next == _page) return;
        var forwards = _page is null || Tabs.Children.IndexOf(tab) > Tabs.Children.OfType<RadioButton>().ToList().FindIndex(t => (string)t.Tag == _page.Name);
        if (_page is not null) _page.Visibility = Visibility.Collapsed;
        _page = next;
        next.Visibility = Visibility.Visible;
        next.BeginAnimation(OpacityProperty, Glide(0, 1, 260));
        var shift = new TranslateTransform();
        next.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.XProperty, Glide(forwards ? 36 : -36, 0, 340));
        UpdateLayout();
        UnderlineX.BeginAnimation(TranslateTransform.XProperty, Glide(null, tab.TranslatePoint(default, Tabs).X, 320));
        UnderlineWidth.BeginAnimation(ScaleTransform.ScaleXProperty, Glide(null, tab.ActualWidth, 320));
        if (next == FontPage) LoadFonts();
        ShowCompare(next == ShaderPage);
    }

    private void OnGoTo(object sender, RoutedEventArgs e) => GoTo((string)((Button)sender).CommandParameter);
    internal void GoTo(string page) => Tabs.Children.OfType<RadioButton>().First(t => (string)t.Tag == page).IsChecked = true;

    private async void OnPlay(object sender, RoutedEventArgs e)
    {
        _launching = true;
        ShowError(null);
        try { if ((await _session.LaunchAsync(null)).LookInUse) _error = App.InUse; }
        catch (Exception error) when (IsExpected(error)) { _error = error.Message; }
        finally
        {
            _launching = false;
            ShowAll();
        }
    }

    private void OnOptions(object sender, RoutedEventArgs e) => Try(() => _session.Change(s => s with
    {
        HandleAllLaunches = AllSwitch.IsChecked == true, SeveralClients = SeveralSwitch.IsChecked == true, MaxDetail = DetailSwitch.IsChecked == true,
    }));

    private void ShowAccounts()
    {
        foreach (var gone in _accounts.Except(_session.Accounts.Accounts).ToList()) _accounts.Remove(gone);
        foreach (var added in _session.Accounts.Accounts.Except(_accounts).ToList()) _accounts.Add(added);
    }

    private void OnAccountKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnAddAccount(sender, e); }

    private void OnAddAccount(object sender, RoutedEventArgs e) => Try(() =>
    {
        _session.Accounts.Add(AccountName.Text);
        AccountName.Clear();
        ShowAccounts();
    });

    private void OnOpenAccount(object sender, RoutedEventArgs e) => Try(() => BrowserLauncher.Open(_session.Accounts.ProfileFolder(AccountOf(sender))));

    private async void OnRemoveAccount(object sender, RoutedEventArgs e)
    {
        var account = AccountOf(sender);
        if (!await Ask($"Remove {account.Name}?", "This deletes its browser profile and signs it out on this PC. The Roblox account itself isn't affected.", "Remove")) return;
        try { _session.Accounts.Remove(account); ShowError(null); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ShowError($"Close {account.Name}'s browser window, then remove it again."); }
        ShowAccounts();
    }

    private static Account AccountOf(object sender) => (Account)((FrameworkElement)sender).DataContext;

    internal async Task<bool> Ask(string title, string text, string yes)
    {
        if (_answer is not null) return false;
        var focused = Keyboard.FocusedElement;
        (AskTitle.Text, AskText.Text, AskYes.Content) = (title, text, yes);
        _answer = new TaskCompletionSource<bool>();
        Panel.IsEnabled = false;
        AskLayer.Visibility = Visibility.Visible;
        AskLayer.BeginAnimation(OpacityProperty, Glide(0, 1, 180));
        AskShift.BeginAnimation(TranslateTransform.YProperty, Glide(130, 0, 360));
        AskNo.Focus();
        var agreed = await _answer.Task;
        _answer = null;
        AskLayer.Visibility = Visibility.Collapsed;
        Panel.IsEnabled = true;
        focused?.Focus();
        return agreed;
    }

    private void OnAskYes(object sender, RoutedEventArgs e) => _answer?.TrySetResult(true);
    private void OnAskNo(object sender, RoutedEventArgs e) => _answer?.TrySetResult(false);
    private void OnQuit(object sender, RoutedEventArgs e) => Close();
    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Try(Action action)
    {
        try
        {
            action();
            ShowError(null);
        }
        catch (Exception error) when (IsExpected(error)) { ShowError(error.Message); }
    }

    private static bool IsExpected(Exception error) =>
        error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception;

    private static DoubleAnimation Glide(double? from, double to, int milliseconds) =>
        new() { From = from, To = to, Duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? milliseconds : 0), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
}
