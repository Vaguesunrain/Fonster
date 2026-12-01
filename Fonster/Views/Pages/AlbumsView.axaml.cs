using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fonster.ViewModels.Pages;

namespace Fonster.Views.Pages;

public partial class AlbumsView : UserControl
{
    public static readonly StyledProperty<double> FeaturedCoverSizeProperty =
        AvaloniaProperty.Register<AlbumsView, double>(nameof(FeaturedCoverSize), defaultValue: 144);

    public static readonly StyledProperty<double> SideCoverSizeProperty =
        AvaloniaProperty.Register<AlbumsView, double>(nameof(SideCoverSize), defaultValue: 88);

    public static readonly StyledProperty<double> FeaturedTitleSizeProperty =
        AvaloniaProperty.Register<AlbumsView, double>(nameof(FeaturedTitleSize), defaultValue: 15);

    public double FeaturedCoverSize
    {
        get => GetValue(FeaturedCoverSizeProperty);
        set => SetValue(FeaturedCoverSizeProperty, value);
    }

    public double SideCoverSize
    {
        get => GetValue(SideCoverSizeProperty);
        set => SetValue(SideCoverSizeProperty, value);
    }

    public double FeaturedTitleSize
    {
        get => GetValue(FeaturedTitleSizeProperty);
        set => SetValue(FeaturedTitleSizeProperty, value);
    }

    public AlbumsView()
    {
        InitializeComponent();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        // 同时受宽度与高度约束，既允许全屏放大，又确保下方抽屉仍有充足展示空间
        double target = Math.Min(e.NewSize.Width * 0.24, e.NewSize.Height * 0.34);
        FeaturedCoverSize = Math.Clamp(target, 132, 260);
        SideCoverSize = Math.Round(FeaturedCoverSize * 0.62);
        FeaturedTitleSize = Math.Clamp(FeaturedCoverSize * 0.10, 14, 21);
        if (DataContext is AlbumsViewModel vm)
        {
            // 每个专辑格宽 126 + 右边距 24 = 150
            int cols = Math.Max(2, (int)((e.NewSize.Width + 24) / 150));
            vm.SetColumns(cols);
        }
    }

    private void OnAlbumTileClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AlbumItem album } && DataContext is AlbumsViewModel vm)
        {
            vm.OpenAlbum(album);
        }
    }

    private void OnShowcaseWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not AlbumsViewModel vm) return;

        if (e.Delta.Y > 0 || e.Delta.X < 0)
        {
            vm.PreviousShowcaseCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Delta.Y < 0 || e.Delta.X > 0)
        {
            vm.NextShowcaseCommand.Execute(null);
            e.Handled = true;
        }
    }
}