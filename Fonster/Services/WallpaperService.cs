using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
namespace Fonster.Services;

public class WallpaperItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string FilePath { get; set; } = "";
    public DateTime AddedAt { get; set; }
}
public enum ImmersiveGlassMode
{
    FollowTheme,
    White,
    Black
}
public enum PlayingCardStyle
{
    Card,       // 悬浮卡片
    Borderless, // 无界分栏
    Frameless   // 完全无界
}
internal class WallpaperIndexData
{
    public string? ActiveId { get; set; }
    public double MistOpacity { get; set; } = WallpaperService.DefaultMistOpacity;
    public List<WallpaperItem> Items { get; set; } = [];
    public PlayingCardStyle CardStyle { get; set; } = PlayingCardStyle.Card;
    public bool EnableDynamicMist { get; set; } = false;
    public double DynamicMistIntensity { get; set; } = 0.50;
    public bool IsNightMode { get; set; } = false;
    public ImmersiveGlassMode GlassMode { get; set; } = ImmersiveGlassMode.FollowTheme;
    public double GlassAlpha { get; set; } = 0.45;
}

public partial class WallpaperService : ObservableObject
{
    public const double DefaultMistOpacity = 0.85;

    public static WallpaperService Instance { get; } = new();

    private readonly string _storageDir;
    private readonly string _indexFilePath;
    private CancellationTokenSource? _saveDebounceCts;

    public ObservableCollection<WallpaperItem> Wallpapers { get; } = [];

    [ObservableProperty]
    private Bitmap? _currentWallpaper;

    [ObservableProperty]
    private WallpaperItem? _selectedWallpaper;

    // 薄雾浓度（0.30 ~ 1.00，默认 0.85）
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MistOpacityText))]
    private double _mistOpacity = DefaultMistOpacity;

    // 供 UI 显示的百分比文字（例如 "85%"）
    public string MistOpacityText => $"{(int)Math.Round(MistOpacity * 100)}%";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardStyle))]
    [NotifyPropertyChangedFor(nameof(IsBorderlessCard))]
    [NotifyPropertyChangedFor(nameof(IsFramelessCard))]
    [NotifyPropertyChangedFor(nameof(UsesBorderlessCardLayout))]
    private PlayingCardStyle _cardStyle = PlayingCardStyle.Card;

    public bool IsCardStyle => CardStyle == PlayingCardStyle.Card;
    public bool IsBorderlessCard => CardStyle == PlayingCardStyle.Borderless;
    public bool IsFramelessCard => CardStyle == PlayingCardStyle.Frameless;
    public bool UsesBorderlessCardLayout => IsBorderlessCard || IsFramelessCard;

    // change color
    public event Action? MistColorsChanged;
    private static readonly Color BaseSkyTop = Color.Parse("#FAECF2F6");
    private static readonly Color BaseSkyMid = Color.Parse("#CFF1F5F8");
    private static readonly Color BaseHorizon = Color.Parse("#FFF7F8F6");
    private static readonly Color BaseLandNear = Color.Parse("#F2EAE7DF");
    private static readonly Color BaseLandBase = Color.Parse("#FFE1DDD3");

    private Color? _currentTrackColor;
    private readonly DispatcherTimer _mistTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _mistStopwatch = new();
    private Color[] _startMist = [BaseSkyTop, BaseSkyMid, BaseHorizon, BaseLandNear, BaseLandBase, DayGlowPrimary, DayGlowSecondary];
    private Color[] _targetMist = [BaseSkyTop, BaseSkyMid, BaseHorizon, BaseLandNear, BaseLandBase, DayGlowPrimary, DayGlowSecondary];

    [ObservableProperty] private Color _mistSkyTopColor = BaseSkyTop;
    [ObservableProperty] private Color _mistSkyMidColor = BaseSkyMid;
    [ObservableProperty] private Color _mistHorizonColor = BaseHorizon;
    [ObservableProperty] private Color _mistLandNearColor = BaseLandNear;
    [ObservableProperty] private Color _mistLandBaseColor = BaseLandBase;

    [ObservableProperty]
    private bool _enableDynamicMist;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DynamicMistIntensityText))]
    private double _dynamicMistIntensity = 0.50;

    public string DynamicMistIntensityText => $"{(int)Math.Round(DynamicMistIntensity * 100)}%";



    //night mode
    // 夜间极夜基底
    private static readonly Color NightSkyTop = Color.Parse("#F208101A");
    private static readonly Color NightSkyMid = Color.Parse("#D40B1622");
    private static readonly Color NightHorizon = Color.Parse("#E40E1C28");
    private static readonly Color NightLandNear = Color.Parse("#F20A1017");
    private static readonly Color NightLandBase = Color.Parse("#FA06090E");

    private static readonly Color DayGlowPrimary = Color.Parse("#32FFFFFF");
    private static readonly Color DayGlowSecondary = Color.Parse("#28FFFFFF");
    private static readonly Color NightAuroraDefault1 = Color.Parse("#721BB888"); // 经典翡翠极光
    private static readonly Color NightAuroraDefault2 = Color.Parse("#546846B8"); // 远空紫罗兰极光

    [ObservableProperty] private Color _auroraPrimaryColor = DayGlowPrimary;
    [ObservableProperty] private Color _auroraSecondaryColor = DayGlowSecondary;

    [ObservableProperty]
    private bool _isNightMode;


    // 供沉浸式窗口使用的清晰高分辨率壁纸
    [ObservableProperty]
    private Bitmap? _immersiveWallpaper;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGlassFollowTheme))]
    [NotifyPropertyChangedFor(nameof(IsGlassWhite))]
    [NotifyPropertyChangedFor(nameof(IsGlassBlack))]
    [NotifyPropertyChangedFor(nameof(ImmersiveUsesDarkText))]
    [NotifyPropertyChangedFor(nameof(ImmersiveGlassBrush))]
    private ImmersiveGlassMode _glassMode = ImmersiveGlassMode.FollowTheme;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GlassAlphaText))]
    [NotifyPropertyChangedFor(nameof(ImmersiveGlassBrush))]
    private double _glassAlpha = 0.45;

    public bool IsGlassFollowTheme => GlassMode == ImmersiveGlassMode.FollowTheme;
    public bool IsGlassWhite => GlassMode == ImmersiveGlassMode.White;
    public bool IsGlassBlack => GlassMode == ImmersiveGlassMode.Black;
    public string GlassAlphaText => $"{(int)Math.Round(GlassAlpha * 100)}%";
    public Color? CurrentTrackAccentColor => _currentTrackColor is { } c
        ? NormalizeAtmosphericColor(c)
        : null;
    // 决定沉浸模式下文字用深色还是浅色（白玻璃用黑字，黑玻璃用白字）
    public bool ImmersiveUsesDarkText => GlassMode switch
    {
        ImmersiveGlassMode.White => true,
        ImmersiveGlassMode.Black => false,
        _ => !IsNightMode
    };

    public SolidColorBrush ImmersiveGlassBrush
    {
        get
        {
            byte alpha = (byte)Math.Round(Math.Clamp(GlassAlpha, 0.0, 1.0) * 255);
            byte rgb = ImmersiveUsesDarkText ? (byte)255 : (byte)0;
            return new SolidColorBrush(Color.FromArgb(alpha, rgb, rgb, rgb));
        }
    }
    partial void OnGlassModeChanged(ImmersiveGlassMode value) => SaveIndex();
    partial void OnGlassAlphaChanged(double value) => SaveIndexDebounced();
    partial void OnCardStyleChanged(PlayingCardStyle value)
    {
        SaveIndex();
    }
    private WallpaperService()
    {
        _mistTimer.Tick += OnMistTransitionTick;
        _storageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Fonster",
            "Wallpapers");
        _indexFilePath = Path.Combine(_storageDir, "index.json");
    }

    partial void OnMistOpacityChanged(double value)
    {
        SaveIndexDebounced();
    }

    public void Initialize()
    {
        Directory.CreateDirectory(_storageDir);
        if (!File.Exists(_indexFilePath)) return;

        try
        {
            var json = File.ReadAllText(_indexFilePath);
            var data = JsonSerializer.Deserialize<WallpaperIndexData>(json);
            if (data is null) return;

            // 恢复上次保存的海雾浓度
            MistOpacity = Math.Clamp(data.MistOpacity, 0.30, 1.00);

            Wallpapers.Clear();
            foreach (var item in data.Items.Where(x => File.Exists(x.FilePath)))
            {
                Wallpapers.Add(item);
            }

            if (!string.IsNullOrEmpty(data.ActiveId))
            {
                var active = Wallpapers.FirstOrDefault(x => x.Id == data.ActiveId);
                if (active is not null)
                {
                    ApplyWallpaper(active, saveIndex: false);
                }
            }
            CardStyle = data.CardStyle;
            // Initialize() 中：
            EnableDynamicMist = data.EnableDynamicMist;
            DynamicMistIntensity = Math.Clamp(data.DynamicMistIntensity, 0.20, 0.80);
            IsNightMode = data.IsNightMode;
            ApplyThemeVariant(IsNightMode);
            ApplyMistColors(ComputeTargetMistColors());
            GlassMode = data.GlassMode;
            GlassAlpha = Math.Clamp(data.GlassAlpha, 0.0, 1.0);
        }
        catch
        {
            // 索引损坏时静默回退到默认配置
        }
    }

    public Task ImportAndApplyAsync(IStorageFile file)
    {
        var localPath = file.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath))
            return Task.CompletedTask;

        var existing = Wallpapers.FirstOrDefault(w =>
            string.Equals(w.FilePath, localPath, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            ApplyWallpaper(existing, saveIndex: true);
            return Task.CompletedTask;
        }

        var item = new WallpaperItem
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = Path.GetFileNameWithoutExtension(localPath),
            FilePath = localPath,
            AddedAt = DateTime.Now
        };

        Wallpapers.Insert(0, item);
        ApplyWallpaper(item, saveIndex: true);
        return Task.CompletedTask;
    }

    public void ApplyWallpaper(WallpaperItem? item, bool saveIndex = true)
    {
        SelectedWallpaper = item;

        var oldBlur = CurrentWallpaper;
        if (item is null || !File.Exists(item.FilePath))
        {
            CurrentWallpaper = null;
            ReleaseImmersiveWallpaper();
        }
        else
        {
            using var stream = File.OpenRead(item.FilePath);
            // 主界面薄雾底图只解码 120px 极小图，内存占用不足 50KB
            CurrentWallpaper = Bitmap.DecodeToWidth(stream, 120);
        }
        oldBlur?.Dispose();

        if (saveIndex) SaveIndex();
    }

    /// <summary>
    /// 进入沉浸式窗口时再加载原图
    /// </summary>
    public void LoadImmersiveWallpaper()
    {
        var old = ImmersiveWallpaper;
        if (SelectedWallpaper is { } item && File.Exists(item.FilePath))
        {
            using var stream = File.OpenRead(item.FilePath);
            ImmersiveWallpaper = new Bitmap(stream);
        }
        else
        {
            ImmersiveWallpaper = null;
        }
        old?.Dispose();
    }

    /// <summary>
    /// 退出沉浸式窗口时立刻释放原图内存
    /// </summary>
    public void ReleaseImmersiveWallpaper()
    {
        var old = ImmersiveWallpaper;
        ImmersiveWallpaper = null;
        old?.Dispose();
    }

    public void ClearWallpaper()
    {
        ApplyWallpaper(null, saveIndex: true);
    }

    public void ResetMistOpacity()
    {
        MistOpacity = DefaultMistOpacity;
        SaveIndex();
    }

    /// <summary>
    /// 拖动滑动条后延迟 250ms 写入磁盘，避免频繁 IO
    /// </summary>
    private async void SaveIndexDebounced()
    {
        _saveDebounceCts?.Cancel();
        var cts = new CancellationTokenSource();
        _saveDebounceCts = cts;

        try
        {
            await Task.Delay(250, cts.Token);
            SaveIndex();
        }
        catch (TaskCanceledException)
        {
            // 拖动过程中被新的变化取代，正常忽略
        }
    }
    partial void OnEnableDynamicMistChanged(bool value)
    {
        SaveIndex();
        StartMistTransition(animate: true);
    }

    partial void OnDynamicMistIntensityChanged(double value)
    {
        SaveIndexDebounced();
        // 拖动滑块时实时反馈，不延迟 1.5s
        StartMistTransition(animate: false);
    }

    /// <summary>
    /// 切歌时调用：提取封面颜色并在 1.5 秒内线性过渡到主背景雾气
    /// </summary>
    public void UpdateDynamicTrackColor(Bitmap? coverBitmap)
    {
        _currentTrackColor = coverBitmap is not null
            ? ExtractAtmosphericColor(coverBitmap)
            : null;

        StartMistTransition(animate: true);
    }

    private void StartMistTransition(bool animate)
    {
        _targetMist = ComputeTargetMistColors();

        if (!animate)
        {
            _mistTimer.Stop();
            ApplyMistColors(_targetMist);
            return;
        }

        _startMist =
        [
            MistSkyTopColor,
            MistSkyMidColor,
            MistHorizonColor,
            MistLandNearColor,
            MistLandBaseColor,
            AuroraPrimaryColor,
            AuroraSecondaryColor
        ];

        _mistStopwatch.Restart();
        if (!_mistTimer.IsEnabled)
        {
            _mistTimer.Start();
        }
    }

    private void OnMistTransitionTick(object? sender, EventArgs e)
    {
        double t = Math.Clamp(_mistStopwatch.Elapsed.TotalMilliseconds / 1500.0, 0.0, 1.0);

        MistSkyTopColor = LerpColor(_startMist[0], _targetMist[0], t);
        MistSkyMidColor = LerpColor(_startMist[1], _targetMist[1], t);
        MistHorizonColor = LerpColor(_startMist[2], _targetMist[2], t);
        MistLandNearColor = LerpColor(_startMist[3], _targetMist[3], t);
        MistLandBaseColor = LerpColor(_startMist[4], _targetMist[4], t);
        AuroraPrimaryColor = LerpColor(_startMist[5], _targetMist[5], t);
        AuroraSecondaryColor = LerpColor(_startMist[6], _targetMist[6], t);

        MistColorsChanged?.Invoke();

        if (t >= 1.0)
        {
            _mistTimer.Stop();
        }
    }

    private void ApplyMistColors(Color[] c)
    {
        MistSkyTopColor = c[0];
        MistSkyMidColor = c[1];
        MistHorizonColor = c[2];
        MistLandNearColor = c[3];
        MistLandBaseColor = c[4];
        AuroraPrimaryColor = c[5];
        AuroraSecondaryColor = c[6];
        MistColorsChanged?.Invoke();
    }

    private Color[] ComputeTargetMistColors()
    {
        // ================= 夜间极光模式 =================
        if (IsNightMode)
        {
            if (!EnableDynamicMist || _currentTrackColor is not { } rawNight)
            {
                return
                [
                    NightSkyTop, NightSkyMid, NightHorizon, NightLandNear, NightLandBase,
                    NightAuroraDefault1, NightAuroraDefault2
                ];
            }

            double kNight = Math.Clamp(DynamicMistIntensity, 0.20, 0.80);
            var (h, s, _) = RgbToHsl(rawNight);

            // 极光需要更通透高饱和的霓虹辉光，并在色相环偏移 +52° 生成第二道伴生极光
            double auroraS = s > 0.06 ? Math.Clamp(s * 1.45, 0.60, 0.90) : 0.35;
            var aurora1Rgb = HslToRgb(h, auroraS, 0.55);
            var aurora2Rgb = HslToRgb((h + 0.145) % 1.0, Math.Clamp(auroraS * 0.92, 0.45, 0.85), 0.52);

            byte alpha1 = (byte)Math.Round(95 + 75 * kNight);
            byte alpha2 = (byte)Math.Round(70 + 60 * kNight);

            return
            [
                NightSkyTop,
                BlendKeepingAlpha(NightSkyMid, aurora1Rgb, kNight * 0.20),
                BlendKeepingAlpha(NightHorizon, aurora1Rgb, kNight * 0.28),
                BlendKeepingAlpha(NightLandNear, aurora2Rgb, kNight * 0.12),
                NightLandBase,
                Color.FromArgb(alpha1, aurora1Rgb.R, aurora1Rgb.G, aurora1Rgb.B),
                Color.FromArgb(alpha2, aurora2Rgb.R, aurora2Rgb.G, aurora2Rgb.B)
            ];
        }

        // ================= 白天海雾模式 =================
        if (!EnableDynamicMist || _currentTrackColor is not { } rawColor)
        {
            return [BaseSkyTop, BaseSkyMid, BaseHorizon, BaseLandNear, BaseLandBase, DayGlowPrimary, DayGlowSecondary];
        }

        var trackColor = NormalizeAtmosphericColor(rawColor);
        double k = Math.Clamp(DynamicMistIntensity, 0.20, 0.80);

        var skyTint = LerpRgb(trackColor, Colors.White, 0.12);
        var horizonTint = LerpRgb(trackColor, Colors.White, 0.38);
        var landTint = LerpRgb(trackColor, Color.Parse("#6E685C"), 0.18);

        return
        [
            BlendKeepingAlpha(BaseSkyTop, skyTint, k),
            BlendKeepingAlpha(BaseSkyMid, skyTint, Math.Min(1.0, k * 1.05)),
            BlendKeepingAlpha(BaseHorizon, horizonTint, k * 0.85),
            BlendKeepingAlpha(BaseLandNear, landTint, k * 0.92),
            BlendKeepingAlpha(BaseLandBase, landTint, k * 0.90),
            DayGlowPrimary,
            DayGlowSecondary
        ];
    }

    private static (double H, double S, double L) RgbToHsl(Color c)
    {
        double r = c.R / 255.0;
        double g = c.G / 255.0;
        double b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) * 0.5;
        double d = max - min;
        if (d < 0.001) return (0, 0, l);

        double s = d / (1.0 - Math.Abs(2.0 * l - 1.0));
        double h;
        if (max == r) h = ((g - b) / d + (g < b ? 6 : 0)) / 6.0;
        else if (max == g) h = ((b - r) / d + 2) / 6.0;
        else h = ((r - g) / d + 4) / 6.0;

        return (h, s, l);
    }

    private static Color NormalizeAtmosphericColor(Color c)
    {
        double r = c.R / 255.0;
        double g = c.G / 255.0;
        double b = c.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) * 0.5;
        double d = max - min;

        if (d < 0.001) return c;

        double s = d / (1.0 - Math.Abs(2.0 * l - 1.0));
        double h;
        if (max == r) h = ((g - b) / d + (g < b ? 6 : 0)) / 6.0;
        else if (max == g) h = ((b - r) / d + 2) / 6.0;
        else h = ((r - g) / d + 4) / 6.0;

        // 对非纯黑白灰封面做柔和提纯，确保暗色封面也能染出漂亮的天空/大地雾色
        if (s > 0.06)
        {
            s = Math.Clamp(s * 1.30, 0.42, 0.78);
            l = Math.Clamp(l, 0.48, 0.70);
        }

        return HslToRgb(h, s, l);
    }

    private static Color HslToRgb(double h, double s, double l)
    {
        if (s < 0.001)
        {
            byte v = (byte)Math.Round(l * 255);
            return Color.FromRgb(v, v, v);
        }

        double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double p = 2 * l - q;

        static double HueToChannel(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }

        return Color.FromRgb(
            (byte)Math.Clamp(Math.Round(HueToChannel(p, q, h + 1.0 / 3.0) * 255), 0, 255),
            (byte)Math.Clamp(Math.Round(HueToChannel(p, q, h) * 255), 0, 255),
            (byte)Math.Clamp(Math.Round(HueToChannel(p, q, h - 1.0 / 3.0) * 255), 0, 255));
    }

    private static Color? ExtractAtmosphericColor(Bitmap source)
    {
        try
        {
            using var ms = new MemoryStream();
            source.Save(ms);
            ms.Position = 0;
            using var tiny = Bitmap.DecodeToWidth(ms, 32);

            int w = tiny.PixelSize.Width;
            int h = tiny.PixelSize.Height;
            if (w <= 0 || h <= 0) return null;

            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                tiny.CopyPixels(new PixelRect(0, 0, w, h), handle.AddrOfPinnedObject(), pixels.Length, stride);
            }
            finally
            {
                handle.Free();
            }

            bool isRgba = tiny.Format == PixelFormat.Rgba8888;
            double sumR = 0, sumG = 0, sumB = 0, totalWeight = 0;
            double fallbackR = 0, fallbackG = 0, fallbackB = 0;
            int count = 0;

            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                byte r = isRgba ? pixels[i] : pixels[i + 2];
                byte g = pixels[i + 1];
                byte b = isRgba ? pixels[i + 2] : pixels[i];
                byte a = pixels[i + 3];
                if (a < 128) continue;

                count++;
                fallbackR += r;
                fallbackG += g;
                fallbackB += b;

                double max = Math.Max(r, Math.Max(g, b)) / 255.0;
                double min = Math.Min(r, Math.Min(g, b)) / 255.0;
                double delta = max - min;
                double lightness = (max + min) * 0.5;
                double saturation = delta < 0.001 ? 0 : delta / (1.0 - Math.Abs(2.0 * lightness - 1.0));

                // 过滤掉过黑与过白区域，优先提取封面主题色彩
                if (lightness < 0.12 || lightness > 0.90) continue;

                double weight = Math.Pow(saturation + 0.08, 1.8) * (1.0 - Math.Abs(lightness - 0.52));
                sumR += r * weight;
                sumG += g * weight;
                sumB += b * weight;
                totalWeight += weight;
            }

            if (totalWeight > 0.01)
            {
                return Color.FromRgb(
                    (byte)Math.Clamp(sumR / totalWeight, 0, 255),
                    (byte)Math.Clamp(sumG / totalWeight, 0, 255),
                    (byte)Math.Clamp(sumB / totalWeight, 0, 255));
            }

            if (count > 0)
            {
                return Color.FromRgb(
                    (byte)Math.Clamp(fallbackR / count, 0, 255),
                    (byte)Math.Clamp(fallbackG / count, 0, 255),
                    (byte)Math.Clamp(fallbackB / count, 0, 255));
            }
        }
        catch
        {
            // 采样异常时回退默认雾色
        }

        return null;
    }



    private static Color BlendKeepingAlpha(Color baseColor, Color tint, double amount)
    {
        return Color.FromArgb(
            baseColor.A,
            (byte)Math.Round(baseColor.R + (tint.R - baseColor.R) * amount),
            (byte)Math.Round(baseColor.G + (tint.G - baseColor.G) * amount),
            (byte)Math.Round(baseColor.B + (tint.B - baseColor.B) * amount));
    }

    private static Color LerpRgb(Color from, Color to, double t)
    {
        return Color.FromRgb(
            (byte)Math.Round(from.R + (to.R - from.R) * t),
            (byte)Math.Round(from.G + (to.G - from.G) * t),
            (byte)Math.Round(from.B + (to.B - from.B) * t));
    }

    private static Color LerpColor(Color from, Color to, double t)
    {
        return Color.FromArgb(
            (byte)Math.Round(from.A + (to.A - from.A) * t),
            (byte)Math.Round(from.R + (to.R - from.R) * t),
            (byte)Math.Round(from.G + (to.G - from.G) * t),
            (byte)Math.Round(from.B + (to.B - from.B) * t));
    }
    partial void OnIsNightModeChanged(bool value)
    {
        ApplyThemeVariant(value);
        SaveIndex();
        StartMistTransition(animate: true);
        OnPropertyChanged(nameof(ImmersiveUsesDarkText)); OnPropertyChanged(nameof(ImmersiveGlassBrush));
    }

    private static void ApplyThemeVariant(bool night)
    {
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = night ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }
    private void SaveIndex()
    {
        try
        {
            Directory.CreateDirectory(_storageDir);
            var data = new WallpaperIndexData
            {
                ActiveId = SelectedWallpaper?.Id,
                MistOpacity = Math.Round(MistOpacity, 2),
                Items = Wallpapers.ToList(),
                CardStyle = CardStyle,
                EnableDynamicMist = EnableDynamicMist,
                DynamicMistIntensity = Math.Round(DynamicMistIntensity, 2),
                IsNightMode = IsNightMode,
                GlassMode = GlassMode,
                GlassAlpha = Math.Round(GlassAlpha, 2),
            };
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_indexFilePath, json);
        }
        catch
        {
            // 忽略写入异常
        }
    }
}
