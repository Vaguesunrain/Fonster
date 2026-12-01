using Avalonia.Controls;
using Avalonia.Interactivity;
using Fonster.Services;

namespace Fonster.Views.Components;

public partial class HiddenSongsWindow : Window
{
    public HiddenSongsWindow()
    {
        InitializeComponent();
        DataContext = MusicLibraryService.Instance;
    }

    private void OnRestoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HiddenSongItem song })
            SaveError.IsVisible = !MusicLibraryService.Instance.TryRestoreSong(song);
    }

    private void OnDoneClick(object? sender, RoutedEventArgs e) => Close();
}
