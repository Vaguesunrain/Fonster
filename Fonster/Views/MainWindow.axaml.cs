using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fonster.Services;
using Fonster.ViewModels;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.Media;
namespace Fonster.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        MistLayerBorder.Background = _mistBrush;
        WallpaperService.Instance.MistColorsChanged += ApplyMistColors;
        ApplyMistColors();
        AuroraLayer1.Background = _auroraBrush1;
        AuroraLayer2.Background = _auroraBrush2;
    }

    private readonly RadialGradientBrush _auroraBrush1 = new()
    {
        Center = new RelativePoint(0.58, 0.30, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.58, 0.30, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.72, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.24, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop { Color = Color.Parse("#32FFFFFF"), Offset = 0.0 },
            new GradientStop { Color = Colors.Transparent, Offset = 1.0 }
        }
    };

    private readonly RadialGradientBrush _auroraBrush2 = new()
    {
        Center = new RelativePoint(0.28, 0.40, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.28, 0.40, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.66, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.19, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop { Color = Color.Parse("#28FFFFFF"), Offset = 0.0 },
            new GradientStop { Color = Colors.Transparent, Offset = 1.0 }
        }
    };
    private readonly LinearGradientBrush _mistBrush = new()
    {
        StartPoint = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop { Color = Color.Parse("#FAECF2F6"), Offset = 0.00 },
            new GradientStop { Color = Color.Parse("#CFF1F5F8"), Offset = 0.38 },
            new GradientStop { Color = Color.Parse("#FFF7F8F6"), Offset = 0.58 },
            new GradientStop { Color = Color.Parse("#F2EAE7DF"), Offset = 0.72 },
            new GradientStop { Color = Color.Parse("#FFE1DDD3"), Offset = 1.00 }
        }
    };
    private void ApplyMistColors()
    {
        var ws = WallpaperService.Instance;
        _mistBrush.GradientStops[0].Color = ws.MistSkyTopColor;
        _mistBrush.GradientStops[1].Color = ws.MistSkyMidColor;
        _mistBrush.GradientStops[2].Color = ws.MistHorizonColor;
        _mistBrush.GradientStops[3].Color = ws.MistLandNearColor;
        _mistBrush.GradientStops[4].Color = ws.MistLandBaseColor;
        _auroraBrush1.GradientStops[0].Color = ws.AuroraPrimaryColor;
        _auroraBrush2.GradientStops[0].Color = ws.AuroraSecondaryColor;
        AuroraLayer1.InvalidateVisual();
        AuroraLayer2.InvalidateVisual();
        MistLayerBorder.InvalidateVisual();
    }
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdatePlayingCardHeight(e.NewSize.Height);
    }

    private void UpdatePlayingCardHeight(double windowHeight)
    {
        if (PlayingCardHost is null) return;

        // 扣除顶部标题、导航栏、底部栏与外边距（约 210px），得到主体区最大可用高度
        double availableBodyHeight = Math.Max(340, windowHeight - 210);

        // 播放卡高度占窗口总高的 2/3 左右；小窗口时自动贴合可用高度不裁切
        double targetHeight = Math.Clamp(windowHeight * 0.67, 340, availableBodyHeight);
        PlayingCardHost.Height = targetHeight;
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        if (e.Source is Visual source)
        {
            foreach (var visual in source.GetSelfAndVisualAncestors())
            {
                if (visual == sender) break;

                // 点在交互控件上时不触发拖动
                if (visual is Button or TextBox or Slider or ComboBox or ToggleSwitch or ScrollBar or ListBoxItem)
                    return;

                // 点在带手型光标的自定义可点击卡片（如歌单卡、队列行）上时不触发拖动
                if (visual is InputElement { Cursor: not null })
                    return;
            }
        }

        BeginMoveDrag(e);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void OnCloseClick(object? sender, RoutedEventArgs e)
        => Close();

    private void OnSettingBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseSettingCommand.Execute(null);
        }
    }

    private void OnEqualizerBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.Equalizer.CloseCommand.Execute(null);
    }

    protected override void OnClosed(EventArgs e)
    {
        TrayService.Instance.Shutdown();
        #if WINDOWS
                TaskbarLyricsService.Instance.Shutdown();
        #endif
        WallpaperService.Instance.MistColorsChanged -= ApplyMistColors;
        if (DataContext is MainWindowViewModel vm)
            vm.Equalizer.FlushPendingChanges();
        PlaybackService.Instance.Dispose();
        base.OnClosed(e);
        
    }

}
