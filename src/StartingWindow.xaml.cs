using System.Windows;

namespace OfirLauncher;

/// <summary>A small notice while a game started from the website gets ready.</summary>
public partial class StartingWindow : Window
{
    private static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(3.5);

    public StartingWindow() => InitializeComponent();

    public async void Finish(string message)
    {
        Message.Text = message;
        await Task.Delay(ReadingTime);
        Close();
    }
}
