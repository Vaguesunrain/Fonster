using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Models;
using Fonster.Services;
using System.IO;
using System.Text.Json;

namespace Fonster.ViewModels.Components;

public partial class SettingViewModel : ViewModelBase
{
    private readonly Action _closeAction;



    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fonster", "settings.json");
    private bool _enableFadeTransition = true;
    public bool EnableFadeTransition
    {
        get => _enableFadeTransition;
        set
        {
            if (SetProperty(ref _enableFadeTransition, value)) SaveSettings();
        }
    }

    private bool _showImmersiveOscilloscope = true;
    public bool ShowImmersiveOscilloscope
    {
        get => _showImmersiveOscilloscope;
        set
        {
            if (SetProperty(ref _showImmersiveOscilloscope, value)) SaveSettings();
        }
    }

    private AudioVisualizationMode _immersiveVisualizationMode = AudioVisualizationMode.Waveform;
    public AudioVisualizationMode ImmersiveVisualizationMode
    {
        get => _immersiveVisualizationMode;
        private set
        {
            if (!SetProperty(ref _immersiveVisualizationMode, value)) return;
            OnPropertyChanged(nameof(IsWaveformVisualization));
            OnPropertyChanged(nameof(IsSpectrumVisualization));
            SaveSettings();
        }
    }

    public bool IsWaveformVisualization => ImmersiveVisualizationMode == AudioVisualizationMode.Waveform;
    public bool IsSpectrumVisualization => ImmersiveVisualizationMode == AudioVisualizationMode.Spectrum;

    [RelayCommand]
    private void SetImmersiveVisualizationMode(AudioVisualizationMode mode) => ImmersiveVisualizationMode = mode;

    public List<LanguageModel> Languages => LanguageService.Instance.SupportedLanguages;

    [ObservableProperty]
    private LanguageModel _selectedLanguage;

    // 暴露壁纸服务与列表
    public ObservableCollection<WallpaperItem> Wallpapers => WallpaperService.Instance.Wallpapers;
    // 暴露 WallpaperService 供 Slider 双向绑定
    public WallpaperService Wallpaper => WallpaperService.Instance;

    [RelayCommand]
    private void ResetMistOpacity()
    {
        WallpaperService.Instance.ResetMistOpacity();
    }
    public WallpaperItem? SelectedWallpaper
    {
        get => WallpaperService.Instance.SelectedWallpaper;
        set
        {
            if (WallpaperService.Instance.SelectedWallpaper != value)
            {
                WallpaperService.Instance.ApplyWallpaper(value);
                OnPropertyChanged();
            }
        }
    }

    public SettingViewModel(Action closeAction)
    {
        _closeAction = closeAction;
        _selectedLanguage = Languages.First();
        _preparedUpdate = _updates?.FindPrepared();
        LoadSettings();
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var settings = JsonSerializer.Deserialize<PersistedSettings>(File.ReadAllText(SettingsPath));
            if (settings is null) return;
            _enableFadeTransition = settings.EnableFadeTransition;
            _showImmersiveOscilloscope = settings.ShowImmersiveOscilloscope;
            _immersiveVisualizationMode = settings.ImmersiveVisualizationMode == AudioVisualizationMode.Spectrum
                ? AudioVisualizationMode.Spectrum
                : AudioVisualizationMode.Waveform;
            OnPropertyChanged(nameof(EnableFadeTransition));
            OnPropertyChanged(nameof(ShowImmersiveOscilloscope));
        }
        catch { }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var settings = new PersistedSettings
            {
                EnableFadeTransition = EnableFadeTransition,
                ShowImmersiveOscilloscope = ShowImmersiveOscilloscope,
                ImmersiveVisualizationMode = ImmersiveVisualizationMode,
            };
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private sealed class PersistedSettings
    {
        public bool EnableFadeTransition { get; set; } = true;
        public bool ShowImmersiveOscilloscope { get; set; } = true;
        public AudioVisualizationMode ImmersiveVisualizationMode { get; set; } = AudioVisualizationMode.Waveform;
    }

    partial void OnSelectedLanguageChanged(LanguageModel value)
    {
        if (value is not null)
        {
            LanguageService.Instance.SetLanguage(value.Code);
            OnPropertyChanged(nameof(UpdateStatusText));
            OnPropertyChanged(nameof(AboutDescription));
        }
    }

    public async Task ImportWallpaperAsync(IStorageFile file)
    {
        await WallpaperService.Instance.ImportAndApplyAsync(file);
        OnPropertyChanged(nameof(SelectedWallpaper));
    }

    [RelayCommand]
    private void ClearWallpaper()
    {
        WallpaperService.Instance.ClearWallpaper();
        OnPropertyChanged(nameof(SelectedWallpaper));
    }

    [RelayCommand]
    private void Close()
    {
        _closeAction.Invoke();
    }
    [RelayCommand]
    private void SetCardStyle(string style)
    {
        WallpaperService.Instance.CardStyle = style switch
        {
            "Borderless" => PlayingCardStyle.Borderless,
            "Frameless" => PlayingCardStyle.Frameless,
            _ => PlayingCardStyle.Card
        };
    }
    [RelayCommand]
    private void SetGlassMode(string mode)
    {
        WallpaperService.Instance.GlassMode = mode switch
        {
            "White" => ImmersiveGlassMode.White,
            "Black" => ImmersiveGlassMode.Black,
            _ => ImmersiveGlassMode.FollowTheme
        };
    }
    public bool IsTaskbarLyricsSupported =>
#if WINDOWS
        true;
#else
        false;
#endif

    public bool EnableTaskbarLyrics
    {
#if WINDOWS
        get => TaskbarLyricsService.Instance.IsEnabled;
        set { TaskbarLyricsService.Instance.IsEnabled = value; OnPropertyChanged(); }
#else
        get => false;
        set { }
#endif
    }

    public double TaskbarHorizontalPosition
    {
#if WINDOWS
        get => TaskbarLyricsService.Instance.HorizontalPosition;
        set { TaskbarLyricsService.Instance.HorizontalPosition = value; OnPropertyChanged(); OnPropertyChanged(nameof(TaskbarHorizontalPositionText)); }
#else
        get => 0.5;
        set { }
#endif
    }

    public string TaskbarHorizontalPositionText =>
#if WINDOWS
        TaskbarLyricsService.Instance.HorizontalPositionText;
#else
        "50%";
#endif

    public bool IsTaskbarStyleFadeRight =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsStyleFadeRight;
#else
        false;
#endif

    public bool IsTaskbarStyleCenter =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsStyleCenter;
#else
        true;
#endif

    public bool IsTaskbarThemeFollow =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsThemeFollow;
#else
        true;
#endif

    public bool IsTaskbarThemeWhite =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsThemeWhite;
#else
        false;
#endif

    public bool IsTaskbarThemeNight =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsThemeNight;
#else
        false;
#endif

    [RelayCommand]
    private void SetTaskbarStyle(string style)
    {
#if WINDOWS
        TaskbarLyricsService.Instance.Style = style == "FadeRight"
            ? TaskbarLyricsStyle.FadeRight
            : TaskbarLyricsStyle.CenterOpaque;
        OnPropertyChanged(nameof(IsTaskbarStyleFadeRight));
        OnPropertyChanged(nameof(IsTaskbarStyleCenter));
#endif
    }

    [RelayCommand]
    private void SetTaskbarTheme(string mode)
    {
#if WINDOWS
        TaskbarLyricsService.Instance.ThemeMode = mode switch
        {
            "White" => TaskbarLyricsThemeMode.WhiteMist,
            "Night" => TaskbarLyricsThemeMode.Night,
            _ => TaskbarLyricsThemeMode.FollowTheme
        };
        OnPropertyChanged(nameof(IsTaskbarThemeFollow));
        OnPropertyChanged(nameof(IsTaskbarThemeWhite));
        OnPropertyChanged(nameof(IsTaskbarThemeNight));
#endif
    }
    public bool IsTaskbarAlignCenter =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsAlignCenter;
#else
        true;
#endif

    public bool IsTaskbarAlignLeft =>
#if WINDOWS
        TaskbarLyricsService.Instance.IsAlignLeft;
#else
        false;
#endif

    public double TaskbarFontSize
    {
#if WINDOWS
        get => TaskbarLyricsService.Instance.FontSize;
        set { TaskbarLyricsService.Instance.FontSize = value; OnPropertyChanged(); OnPropertyChanged(nameof(TaskbarFontSizeText)); }
#else
        get => 13.5;
        set { }
#endif
    }

    public string TaskbarFontSizeText =>
#if WINDOWS
        TaskbarLyricsService.Instance.FontSizeText;
#else
        "13.5";
#endif

    [RelayCommand]
    private void SetTaskbarAlign(string align)
    {
#if WINDOWS
        TaskbarLyricsService.Instance.Alignment = align == "Left"
            ? TaskbarLyricsAlignment.Left
            : TaskbarLyricsAlignment.Center;
        OnPropertyChanged(nameof(IsTaskbarAlignCenter));
        OnPropertyChanged(nameof(IsTaskbarAlignLeft));
#endif
    }
    public double TaskbarBarWidth
    {
#if WINDOWS
        get => TaskbarLyricsService.Instance.BarWidth;
        set
        {
            TaskbarLyricsService.Instance.BarWidth = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TaskbarBarWidthText));
        }
#else
        get => 440;
        set { }
#endif
    }

    public string TaskbarBarWidthText =>
#if WINDOWS
        TaskbarLyricsService.Instance.WidthText;
#else
        "440 px";
#endif
}
