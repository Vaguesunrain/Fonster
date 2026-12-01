using Avalonia.Controls;
using Avalonia.Interactivity;
using Fonster.ViewModels.Pages;
using System;

namespace Fonster.Views.Pages;

public partial class ArtistsView : UserControl
{
    public ArtistsView()
    {
        InitializeComponent();
    }

    private void OnArtistTileClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ArtistItem artist } && DataContext is ArtistsViewModel vm)
        {
            vm.OpenArtist(artist);
        }
    }
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (DataContext is ArtistsViewModel vm)
        {
            int cols = Math.Max(2, (int)((e.NewSize.Width + 28) / 156));
            vm.SetColumns(cols);
        }
    }
}