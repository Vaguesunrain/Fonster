using Avalonia;
using Avalonia.Controls;
using Fonster.ViewModels.Pages;
using System;

namespace Fonster.Views.Pages;

public partial class SongsView : UserControl
{
    public static readonly StyledProperty<bool> IsWideLayoutProperty =
        AvaloniaProperty.Register<SongsView, bool>(nameof(IsWideLayout), defaultValue: true);
    public static readonly StyledProperty<double> AlbumColWidthProperty =
        AvaloniaProperty.Register<SongsView, double>(nameof(AlbumColWidth), defaultValue: 148);

    public static readonly StyledProperty<double> SpecColWidthProperty =
        AvaloniaProperty.Register<SongsView, double>(nameof(SpecColWidth), defaultValue: 116);
    public double AlbumColWidth
    {
        get => GetValue(AlbumColWidthProperty);
        set => SetValue(AlbumColWidthProperty, value);
    }

    public double SpecColWidth
    {
        get => GetValue(SpecColWidthProperty);
        set => SetValue(SpecColWidthProperty, value);
    }
    public bool IsWideLayout
    {
        get => GetValue(IsWideLayoutProperty);
        set => SetValue(IsWideLayoutProperty, value);
    }

    public SongsView()
    {
        InitializeComponent();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        double w = e.NewSize.Width;
        IsWideLayout = w >= 560;
        if (IsWideLayout)
        {
            AlbumColWidth = Math.Clamp(w * 0.23, 145, 380);
            SpecColWidth = Math.Clamp(w * 0.09, 114, 165);
        }
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is SongsViewModel vm)
        {
            vm.EnsureIndices();
        }
    }
    private void OnSongDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is SongsViewModel { SelectedSong: { } song } vm)
            Fonster.Services.PlaybackService.Instance.PlaySongFromContext(song, vm.GetPlayableSongs());
    }
}