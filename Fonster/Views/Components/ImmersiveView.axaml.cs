using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fonster.Services;
using Fonster.ViewModels.Components;

namespace Fonster.Views.Components;

public partial class ImmersiveView : UserControl
{
    public static readonly StyledProperty<double> LyricsBoxWidthProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(LyricsBoxWidth), defaultValue: 520);

    public static readonly StyledProperty<double> LyricsBoxMaxHeightProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(LyricsBoxMaxHeight), defaultValue: 260);

    public static readonly StyledProperty<double> LyricsHalfHeightProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(LyricsHalfHeight), defaultValue: 120);

    public static readonly StyledProperty<double> CoverSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(CoverSize), defaultValue: 136);

    public static readonly StyledProperty<double> TitleFontSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(TitleFontSize), defaultValue: 26);

    public static readonly StyledProperty<double> MetaFontSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(MetaFontSize), defaultValue: 13.5);

    public static readonly StyledProperty<double> SpecFontSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(SpecFontSize), defaultValue: 10.5);

    public static readonly StyledProperty<double> LyricFontSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(LyricFontSize), defaultValue: 15);

    public static readonly StyledProperty<double> ActiveLyricFontSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(ActiveLyricFontSize), defaultValue: 25);

    // 控制栏按钮弹性放大属性（最大 150%）
    public static readonly StyledProperty<double> CtrlBtnSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(CtrlBtnSize), defaultValue: 34);

    public static readonly StyledProperty<double> CtrlPlaySizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(CtrlPlaySize), defaultValue: 42);

    public static readonly StyledProperty<double> CtrlIconSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(CtrlIconSize), defaultValue: 15);

    public static readonly StyledProperty<double> CtrlTimeFontSizeProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(CtrlTimeFontSize), defaultValue: 11.5);

    public static readonly StyledProperty<double> CtrlSpacingProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(CtrlSpacing), defaultValue: 12);
    public static readonly StyledProperty<double> OscilloscopeWidthProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(OscilloscopeWidth), defaultValue: 240);
    public static readonly StyledProperty<double> OscilloscopeHeightProperty =
        AvaloniaProperty.Register<ImmersiveView, double>(nameof(OscilloscopeHeight), defaultValue: 90);

    public double LyricsBoxWidth { get => GetValue(LyricsBoxWidthProperty); set => SetValue(LyricsBoxWidthProperty, value); }
    public double LyricsBoxMaxHeight { get => GetValue(LyricsBoxMaxHeightProperty); set => SetValue(LyricsBoxMaxHeightProperty, value); }
    public double LyricsHalfHeight { get => GetValue(LyricsHalfHeightProperty); set => SetValue(LyricsHalfHeightProperty, value); }
    public double CoverSize { get => GetValue(CoverSizeProperty); set => SetValue(CoverSizeProperty, value); }
    public double TitleFontSize { get => GetValue(TitleFontSizeProperty); set => SetValue(TitleFontSizeProperty, value); }
    public double MetaFontSize { get => GetValue(MetaFontSizeProperty); set => SetValue(MetaFontSizeProperty, value); }
    public double SpecFontSize { get => GetValue(SpecFontSizeProperty); set => SetValue(SpecFontSizeProperty, value); }
    public double LyricFontSize { get => GetValue(LyricFontSizeProperty); set => SetValue(LyricFontSizeProperty, value); }
    public double ActiveLyricFontSize { get => GetValue(ActiveLyricFontSizeProperty); set => SetValue(ActiveLyricFontSizeProperty, value); }

    public double CtrlBtnSize { get => GetValue(CtrlBtnSizeProperty); set => SetValue(CtrlBtnSizeProperty, value); }
    public double CtrlPlaySize { get => GetValue(CtrlPlaySizeProperty); set => SetValue(CtrlPlaySizeProperty, value); }
    public double CtrlIconSize { get => GetValue(CtrlIconSizeProperty); set => SetValue(CtrlIconSizeProperty, value); }
    public double CtrlTimeFontSize { get => GetValue(CtrlTimeFontSizeProperty); set => SetValue(CtrlTimeFontSizeProperty, value); }
    public double CtrlSpacing { get => GetValue(CtrlSpacingProperty); set => SetValue(CtrlSpacingProperty, value); }
    public double OscilloscopeWidth { get => GetValue(OscilloscopeWidthProperty); set => SetValue(OscilloscopeWidthProperty, value); }
    public double OscilloscopeHeight { get => GetValue(OscilloscopeHeightProperty); set => SetValue(OscilloscopeHeightProperty, value); }

    private readonly DispatcherTimer _lyricScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private double _targetLyricScrollY;

    public ImmersiveView()
    {
        InitializeComponent();

        _lyricScrollTimer.Tick += OnLyricScrollTick;
        ImmProgressSlider.AddHandler(PointerPressedEvent, OnSliderPointerPressed, RoutingStrategies.Tunnel);
        ImmProgressSlider.AddHandler(PointerReleasedEvent, OnSliderPointerReleased, RoutingStrategies.Tunnel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PlaybackService.Instance.PropertyChanged += OnPlayerPropertyChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _lyricScrollTimer.Stop();
        PlaybackService.Instance.PropertyChanged -= OnPlayerPropertyChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateResponsiveSizes(e.NewSize);
        ScheduleCenterActiveLyric(instant: true);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible && Bounds.Width > 0 && Bounds.Height > 0)
        {
            UpdateResponsiveSizes(Bounds.Size);
            ScheduleCenterActiveLyric(instant: true);
        }
    }

    private void UpdateResponsiveSizes(Size size)
    {
        double w = size.Width;
        double h = size.Height;

        OscilloscopeWidth = Math.Clamp(Math.Round(w * 0.28), 176, 690);
        OscilloscopeHeight = Math.Clamp(Math.Round(Math.Min(w * 0.12, h * 0.17)), 72, 255);

        LyricsBoxWidth = Math.Clamp(w * 0.56, 360, 1100);
        LyricsBoxMaxHeight = Math.Clamp(h * 0.44, 170, 460);
        LyricsHalfHeight = Math.Round(LyricsBoxMaxHeight * 0.46);

        double scale = Math.Clamp(Math.Min(w / 1080.0, h / 660.0), 1.0, 1.55);
        CoverSize = Math.Clamp(Math.Round(136 * scale), 136, 210);
        TitleFontSize = Math.Clamp(26 * scale, 26, 40);
        MetaFontSize = Math.Clamp(13.5 * scale, 13.5, 19);
        SpecFontSize = Math.Clamp(10.5 * scale, 10.5, 14);
        LyricFontSize = Math.Clamp(15 * scale, 15, 21);
        ActiveLyricFontSize = Math.Clamp(25 * scale, 25, 38);

        // 控制栏按钮按比例放大，上限严格控制为原来的 150%
        double ctrlScale = Math.Clamp(Math.Min(w / 1080.0, h / 660.0), 1.0, 1.50);
        CtrlBtnSize = Math.Round(34 * ctrlScale);
        CtrlPlaySize = Math.Round(42 * ctrlScale);
        CtrlIconSize = Math.Round(15 * ctrlScale);
        CtrlTimeFontSize = Math.Round(11.5 * ctrlScale, 1);
        CtrlSpacing = Math.Round(12 * ctrlScale);
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlaybackService.ActiveLyricLine))
        {
            ScheduleCenterActiveLyric(instant: false);
        }
        else if (e.PropertyName == nameof(PlaybackService.CurrentSong))
        {
            ImmOscilloscope.Clear();
        }
    }

    private void ScheduleCenterActiveLyric(bool instant)
    {
        if (!IsVisible) return;

        Dispatcher.UIThread.Post(() =>
        {
            var active = PlaybackService.Instance.ActiveLyricLine;
            if (active is null) return;

            var container = LyricsItemsControl.ContainerFromItem(active);
            if (container is null) return;

            var pt = container.TranslatePoint(new Point(0, container.Bounds.Height * 0.5), LyricsContentPanel);
            if (pt is null) return;

            double maxScroll = Math.Max(0, LyricsScrollViewer.Extent.Height - LyricsScrollViewer.Viewport.Height);
            _targetLyricScrollY = Math.Clamp(pt.Value.Y - LyricsScrollViewer.Viewport.Height * 0.5, 0, maxScroll);

            if (instant)
            {
                _lyricScrollTimer.Stop();
                LyricsScrollViewer.Offset = new Vector(0, _targetLyricScrollY);
            }
            else if (!_lyricScrollTimer.IsEnabled)
            {
                _lyricScrollTimer.Start();
            }
        }, DispatcherPriority.Loaded);
    }

    private void OnLyricScrollTick(object? sender, EventArgs e)
    {
        double currentY = LyricsScrollViewer.Offset.Y;
        double diff = _targetLyricScrollY - currentY;

        if (Math.Abs(diff) < 0.8)
        {
            LyricsScrollViewer.Offset = new Vector(0, _targetLyricScrollY);
            _lyricScrollTimer.Stop();
            return;
        }

        LyricsScrollViewer.Offset = new Vector(0, currentY + diff * 0.22);
    }

    private void OnLyricItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { Tag: LyricLine line } && DataContext is ImmersiveViewModel vm)
        {
            vm.SeekToLyric(line);
        }
    }

    private void OnWindowDragPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        if (e.Source is Visual source)
        {
            foreach (var visual in source.GetSelfAndVisualAncestors())
            {
                if (visual == sender) break;

                if (visual is Button or TextBox or Slider or ComboBox or ToggleSwitch or ScrollBar or ListBoxItem)
                    return;

                if (visual is InputElement { Cursor: not null })
                    return;
            }
        }

        (TopLevel.GetTopLevel(this) as Window)?.BeginMoveDrag(e);
    }

    private void OnQueueBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ImmersiveViewModel vm) vm.CloseQueueCommand.Execute(null);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window w) w.WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            w.WindowState = w.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    private void OnCloseWindowClick(object? sender, RoutedEventArgs e)
        => (TopLevel.GetTopLevel(this) as Window)?.Close();

    private void OnSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ImmersiveViewModel vm) vm.BeginSeek();
    }

    private void OnSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is ImmersiveViewModel vm) vm.EndSeek(ImmProgressSlider.Value);
    }
}
