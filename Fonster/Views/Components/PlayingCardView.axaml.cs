using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fonster.Services;
using Fonster.ViewModels.Components;

namespace Fonster.Views.Components;

public partial class PlayingCardView : UserControl
{
    public static readonly StyledProperty<bool> IsExpandedModeProperty =
        AvaloniaProperty.Register<PlayingCardView, bool>(nameof(IsExpandedMode), defaultValue: false);

    public static readonly StyledProperty<double> CoverSizeProperty =
        AvaloniaProperty.Register<PlayingCardView, double>(nameof(CoverSize), defaultValue: 180);

    public bool IsExpandedMode
    {
        get => GetValue(IsExpandedModeProperty);
        set => SetValue(IsExpandedModeProperty, value);
    }

    public double CoverSize
    {
        get => GetValue(CoverSizeProperty);
        set => SetValue(CoverSizeProperty, value);
    }

    public PlayingCardView()
    {
        InitializeComponent();

        ProgressSlider.AddHandler(PointerPressedEvent, OnSliderPointerPressed, RoutingStrategies.Tunnel);
        ProgressSlider.AddHandler(PointerReleasedEvent, OnSliderPointerReleased, RoutingStrategies.Tunnel);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        // 默认小窗（~312 x 440）保持紧凑态；放大或全屏（>= 360 x 500）自动展开参考图风格
        bool expanded = e.NewSize.Width >= 360 && e.NewSize.Height >= 500;
        IsExpandedMode = expanded;

        // 封面随卡片宽/高弹性缩放
        double maxByWidth = e.NewSize.Width - 96;
        double maxByHeight = expanded ? e.NewSize.Height - 380 : e.NewSize.Height - 230;
        CoverSize = Math.Clamp(Math.Min(maxByWidth, maxByHeight), 130, 290);
    }

    private void OnSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is PlayingCardViewModel vm)
            vm.BeginSeek();
    }

    private void OnSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is PlayingCardViewModel vm)
            vm.EndSeek(ProgressSlider.Value);
    }

    private void OnQueueItemPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (sender is Border { Tag: SongItem song } && DataContext is PlayingCardViewModel vm)
        {
            vm.PlayQueueItem(song);
        }
    }

    private void OnRemoveQueueItemClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { Tag: SongItem song } && DataContext is PlayingCardViewModel vm)
        {
            vm.RemoveQueueItem(song);
        }
    }
}