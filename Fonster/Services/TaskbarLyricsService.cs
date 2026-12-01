#if WINDOWS
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Fonster.Services;

public enum TaskbarLyricsStyle
{
    FadeRight,
    CenterOpaque
}

public enum TaskbarLyricsThemeMode
{
    FollowTheme,
    WhiteMist,
    Night
}

public enum TaskbarLyricsAlignment
{
    Center,
    Left
}

public class TaskbarLyricsConfig
{
    public bool IsEnabled { get; set; }
    public TaskbarLyricsStyle Style { get; set; } = TaskbarLyricsStyle.CenterOpaque;
    public TaskbarLyricsThemeMode ThemeMode { get; set; } = TaskbarLyricsThemeMode.FollowTheme;
    public TaskbarLyricsAlignment Alignment { get; set; } = TaskbarLyricsAlignment.Center;
    public double FontSize { get; set; } = 13.5;
    public double HorizontalPosition { get; set; } = 0.50;
    public double Width { get; set; } = 440;
}

public partial class TaskbarLyricsService : ObservableObject
{
    public static TaskbarLyricsService Instance { get; } = new();

    
    private readonly string _configPath;
    private readonly DispatcherTimer _topmostTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

    private IntPtr _hwnd;
    private int _physX, _physY, _physW, _physH;
    private double _scaling = 1.0;

    // 复用 GDI 缓冲与节流记录，避免频繁分配本机内存
    private IntPtr _cachedScreenDc, _cachedMemDc, _cachedHBitmap, _cachedOldBitmap, _cachedDibBits;
    private int _cachedW, _cachedH;
    private bool _isLoadingConfig;
    private bool _lyricRenderQueued;
    private double _lastRenderedProgress = -1;
    private DateTime _lastRenderTime = DateTime.MinValue;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WidthText))]
    private double _barWidth = 440;

    public string WidthText => $"{(int)Math.Round(BarWidth)} px";

    partial void OnBarWidthChanged(double value)
    {
        if (_isLoadingConfig) return;
        UpdatePlacement();
        RenderLayeredLyrics(force: true);
        SaveConfig();
    }
    [ObservableProperty] private bool _isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStyleFadeRight))]
    [NotifyPropertyChangedFor(nameof(IsStyleCenter))]
    private TaskbarLyricsStyle _style = TaskbarLyricsStyle.CenterOpaque;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThemeFollow))]
    [NotifyPropertyChangedFor(nameof(IsThemeWhite))]
    [NotifyPropertyChangedFor(nameof(IsThemeNight))]
    private TaskbarLyricsThemeMode _themeMode = TaskbarLyricsThemeMode.FollowTheme;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAlignCenter))]
    [NotifyPropertyChangedFor(nameof(IsAlignLeft))]
    private TaskbarLyricsAlignment _alignment = TaskbarLyricsAlignment.Center;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FontSizeText))]
    private double _fontSize = 13.5;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HorizontalPositionText))]
    private double _horizontalPosition = 0.50;
    private RenderTargetBitmap? _cachedRtb;
    public bool IsStyleFadeRight => Style == TaskbarLyricsStyle.FadeRight;
    public bool IsStyleCenter => Style == TaskbarLyricsStyle.CenterOpaque;
    public bool IsThemeFollow => ThemeMode == TaskbarLyricsThemeMode.FollowTheme;
    public bool IsThemeWhite => ThemeMode == TaskbarLyricsThemeMode.WhiteMist;
    public bool IsThemeNight => ThemeMode == TaskbarLyricsThemeMode.Night;
    public bool IsAlignCenter => Alignment == TaskbarLyricsAlignment.Center;
    public bool IsAlignLeft => Alignment == TaskbarLyricsAlignment.Left;
    public string FontSizeText => $"{FontSize:0.#}";
    public string HorizontalPositionText => $"{(int)Math.Round(HorizontalPosition * 100)}%";

    private TaskbarLyricsService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Fonster",
            "Library");
        _configPath = Path.Combine(dir, "taskbar.json");
        _topmostTimer.Tick += (_, _) => ReassertTopmost();
    }

    public void Initialize()
    {
        _isLoadingConfig = true;
        if (File.Exists(_configPath))
        {
            try
            {
                var cfg = JsonSerializer.Deserialize<TaskbarLyricsConfig>(File.ReadAllText(_configPath));
                if (cfg is not null)
                {
                    Style = cfg.Style;
                    ThemeMode = cfg.ThemeMode;
                    Alignment = cfg.Alignment;
                    FontSize = Math.Clamp(cfg.FontSize, 10.0, 22.0);
                    HorizontalPosition = Math.Clamp(cfg.HorizontalPosition, 0.0, 1.0);
                    IsEnabled = cfg.IsEnabled;
                    BarWidth = cfg.Width > 0 ? Math.Clamp(cfg.Width, 240, 900) : 440;
                }
            }
            catch { }
        }
        _isLoadingConfig = false;

        PlaybackService.Instance.PropertyChanged += OnDependencyChanged;
        WallpaperService.Instance.PropertyChanged += OnDependencyChanged;

        if (IsEnabled) EnsureWindowCreatedAndShown();
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (value) EnsureWindowCreatedAndShown();
        else HideAndDestroyWindow();
        if (!_isLoadingConfig) SaveConfig();
    }

    partial void OnStyleChanged(TaskbarLyricsStyle value) { if (!_isLoadingConfig) { RenderLayeredLyrics(force: true); SaveConfig(); } }
    partial void OnThemeModeChanged(TaskbarLyricsThemeMode value) { if (!_isLoadingConfig) { RenderLayeredLyrics(force: true); SaveConfig(); } }
    partial void OnAlignmentChanged(TaskbarLyricsAlignment value) { if (!_isLoadingConfig) { RenderLayeredLyrics(force: true); SaveConfig(); } }
    partial void OnFontSizeChanged(double value) { if (!_isLoadingConfig) { RenderLayeredLyrics(force: true); SaveConfig(); } }

    partial void OnHorizontalPositionChanged(double value)
    {
        if (_isLoadingConfig) return;
        UpdatePlacement();
        RenderLayeredLyrics(force: true);
        SaveConfig();
    }

    private void OnDependencyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsEnabled || _hwnd == IntPtr.Zero) return;

        if (e.PropertyName == nameof(PlaybackService.ActiveLyricProgress))
        {
            if (_lyricRenderQueued) return;

            double p = PlaybackService.Instance.ActiveLyricProgress;
            var now = DateTime.UtcNow;
            // 进度重绘节流（约 12fps），大幅降低 CPU 与内存波动
            if (Math.Abs(p - _lastRenderedProgress) >= 0.008 && (now - _lastRenderTime).TotalMilliseconds >= 80)
            {
                RenderLayeredLyrics(force: false);
            }
            return;
        }

        if (e.PropertyName is nameof(PlaybackService.ActiveLyricLine)
            or nameof(PlaybackService.CurrentSong)
            or nameof(PlaybackService.HasSyncedLyrics))
        {
            // The line and its progress are published separately during the same playback update.
            if (_lyricRenderQueued) return;
            _lyricRenderQueued = true;
            Dispatcher.UIThread.Post(() =>
            {
                _lyricRenderQueued = false;
                if (IsEnabled && _hwnd != IntPtr.Zero)
                    RenderLayeredLyrics(force: true);
            }, DispatcherPriority.Render);
        }
        else if (e.PropertyName is nameof(WallpaperService.IsNightMode)
            or nameof(WallpaperService.EnableDynamicMist))
        {
            RenderLayeredLyrics(force: true);
        }
    }

    public bool ResolveUsesDarkText() => ThemeMode switch
    {
        TaskbarLyricsThemeMode.WhiteMist => true,
        TaskbarLyricsThemeMode.Night => false,
        _ => !WallpaperService.Instance.IsNightMode
    };

    private void EnsureWindowCreatedAndShown()
    {
        if (_hwnd == IntPtr.Zero)
        {
            uint exStyle = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TRANSPARENT;
            _hwnd = CreateWindowExW(
                exStyle, "Static", "FonsterTaskbarLyrics", WS_POPUP,
                0, 0, 440, 48, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        if (_hwnd == IntPtr.Zero) return;

        UpdatePlacement();
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        RenderLayeredLyrics(force: true);
        _topmostTimer.Start();
    }

    private void HideAndDestroyWindow()
    {
        _topmostTimer.Stop();
        ReleaseGdiBuffers();
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }

    public void Shutdown()
    {
        PlaybackService.Instance.PropertyChanged -= OnDependencyChanged;
        WallpaperService.Instance.PropertyChanged -= OnDependencyChanged;
        HideAndDestroyWindow();
    }

    private void UpdatePlacement()
    {
        if (_hwnd == IntPtr.Zero) return;

        uint dpi = GetDpiForWindow(_hwnd);
        _scaling = dpi > 0 ? dpi / 96.0 : 1.0;

        if (TryGetSystemTaskbarRect(out var rect))
        {
            _physH = Math.Max(24, rect.Bottom - rect.Top);
            _physW = (int)Math.Round(BarWidth * _scaling);
            int minX = rect.Left;
            int maxX = Math.Max(rect.Left, rect.Right - _physW);
            _physX = (int)Math.Round(minX + (maxX - minX) * HorizontalPosition);
            _physY = rect.Top;
        }
        else
        {
            _physH = (int)Math.Round(48 * _scaling);
            _physW = (int)Math.Round(BarWidth * _scaling);
            _physX = 200;
            _physY = 1000;
        }

        SetWindowPos(_hwnd, HWND_TOPMOST, _physX, _physY, _physW, _physH, SWP_NOACTIVATE);
    }

    private void ReassertTopmost()
    {
        if (!IsEnabled || _hwnd == IntPtr.Zero) return;
        if (GetWindow(_hwnd, GW_HWNDPREV) != IntPtr.Zero)
        {
            SetWindowPos(_hwnd, HWND_TOPMOST, _physX, _physY, _physW, _physH, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    private void RenderLayeredLyrics(bool force)
    {
        EnsureGdiBuffers();
        if (_cachedRtb is null || _cachedDibBits == IntPtr.Zero) return;
        //if (!IsEnabled || _hwnd == IntPtr.Zero || _physW <= 0 || _physH <= 0) return;

        //_lastRenderTime = DateTime.UtcNow;
        //_lastRenderedProgress = PlaybackService.Instance.ActiveLyricProgress;

        double logicalW = _physW / _scaling;
        double logicalH = _physH / _scaling;

        //using var rtb = new RenderTargetBitmap(new PixelSize(_physW, _physH), new Vector(96 * _scaling, 96 * _scaling));
        using (var ctx = _cachedRtb.CreateDrawingContext())
        {
            bool darkText = ResolveUsesDarkText();
            Color baseBg = darkText ? Color.FromRgb(245, 246, 243) : Color.FromRgb(10, 14, 20);

            var bgBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative)
            };

            if (Style == TaskbarLyricsStyle.FadeRight)
            {
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, baseBg.R, baseBg.G, baseBg.B), Offset = 0.00 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, baseBg.R, baseBg.G, baseBg.B), Offset = 0.62 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, baseBg.R, baseBg.G, baseBg.B), Offset = 1.00 });
            }
            else
            {
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, baseBg.R, baseBg.G, baseBg.B), Offset = 0.00 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, baseBg.R, baseBg.G, baseBg.B), Offset = 0.14 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, baseBg.R, baseBg.G, baseBg.B), Offset = 0.86 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, baseBg.R, baseBg.G, baseBg.B), Offset = 1.00 });
            }

            ctx.DrawRectangle(bgBrush, null, new Rect(0, 0, logicalW, logicalH));

            var player = PlaybackService.Instance;
            string text;
            IBrush fgBrush;
            IBrush? highlight = null;
            double progress = 0;

            if (player.CurrentSong is null)
            {
                text = "Fonster";
                fgBrush = new SolidColorBrush(darkText ? Color.FromArgb(145, 26, 26, 26) : Color.FromArgb(145, 237, 242, 245));
            }
            else if (!player.HasSyncedLyrics || player.ActiveLyricLine is null)
            {
                text = $"{player.CurrentSong.Title} — {player.CurrentSong.Artist}";
                fgBrush = new SolidColorBrush(GetCoveredColor(darkText));
            }
            else
            {
                text = player.ActiveLyricLine.Text;
                var covered = new SolidColorBrush(GetCoveredColor(darkText));
                Color uncovered = darkText ? Color.FromArgb(150, 55, 62, 68) : Color.FromArgb(150, 210, 220, 228);
                progress = Math.Clamp(player.ActiveLyricProgress, 0.0, 1.0);
                fgBrush = progress >= 1 ? covered : new SolidColorBrush(uncovered);
                if (progress is > 0 and < 1)
                    highlight = covered;
            }

            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium),
                Math.Clamp(FontSize, 10.0, 22.0),
                fgBrush)
            {
                MaxTextWidth = logicalW - 36,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };

            double x = Alignment == TaskbarLyricsAlignment.Left
                ? 18
                : Math.Max(18, (logicalW - ft.Width) * 0.5);
            double y = (logicalH - ft.Height) * 0.5;
            var origin = new Point(x, y);
            if (highlight is null)
                ctx.DrawText(ft, origin);
            else
                DrawLyricProgress(ctx, ft, origin, new Size(logicalW, logicalH), progress, highlight);
        }

        PushBitmapToLayeredWindow(_cachedRtb);
    }

    private static void DrawLyricProgress(DrawingContext context, FormattedText text, Point origin,
        Size bounds, double progress, IBrush highlight)
    {
        // Use a single edge in taskbar coordinates even when shaping splits the text into several runs.
        double edge = Math.Min(bounds.Width, origin.X + text.Width * progress);
        using (context.PushClip(new Rect(edge, 0, bounds.Width - edge, bounds.Height)))
            context.DrawText(text, origin);

        text.SetForegroundBrush(highlight);
        using (context.PushClip(new Rect(0, 0, edge, bounds.Height)))
            context.DrawText(text, origin);
    }

    private static Color GetCoveredColor(bool darkText)
    {
        if (WallpaperService.Instance.EnableDynamicMist && WallpaperService.Instance.CurrentTrackAccentColor is { } trackColor)
        {
            return darkText
                ? Color.FromRgb((byte)(trackColor.R * 0.65), (byte)(trackColor.G * 0.65), (byte)(trackColor.B * 0.65))
                : Color.FromRgb((byte)Math.Min(255, trackColor.R * 1.2 + 40), (byte)Math.Min(255, trackColor.G * 1.2 + 40), (byte)Math.Min(255, trackColor.B * 1.2 + 40));
        }

        return darkText ? Color.FromRgb(22, 28, 32) : Color.FromRgb(82, 218, 172);
    }

    private void EnsureGdiBuffers()
    {
        if (_cachedW == _physW && _cachedH == _physH && _cachedHBitmap != IntPtr.Zero) return;

        ReleaseGdiBuffers();
        _cachedRtb = new RenderTargetBitmap(new PixelSize(_physW, _physH), new Vector(96 * _scaling, 96 * _scaling));
        _cachedScreenDc = GetDC(IntPtr.Zero);
        _cachedMemDc = CreateCompatibleDC(_cachedScreenDc);

        var bmi = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = _physW,
                biHeight = -_physH,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0
            }
        };

        _cachedHBitmap = CreateDIBSection(_cachedScreenDc, ref bmi, 0, out _cachedDibBits, IntPtr.Zero, 0);
        if (_cachedHBitmap != IntPtr.Zero)
        {
            _cachedOldBitmap = SelectObject(_cachedMemDc, _cachedHBitmap);
            _cachedW = _physW;
            _cachedH = _physH;
        }
    }

    private void ReleaseGdiBuffers()
    {
        if (_cachedOldBitmap != IntPtr.Zero && _cachedMemDc != IntPtr.Zero)
            SelectObject(_cachedMemDc, _cachedOldBitmap);
        if (_cachedHBitmap != IntPtr.Zero) DeleteObject(_cachedHBitmap);
        if (_cachedMemDc != IntPtr.Zero) DeleteDC(_cachedMemDc);
        if (_cachedScreenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, _cachedScreenDc);
        _cachedRtb?.Dispose();
        _cachedRtb = null;
        _cachedOldBitmap = IntPtr.Zero;
        _cachedHBitmap = IntPtr.Zero;
        _cachedMemDc = IntPtr.Zero;
        _cachedScreenDc = IntPtr.Zero;
        _cachedDibBits = IntPtr.Zero;
        _cachedW = 0;
        _cachedH = 0;
    }

    private void PushBitmapToLayeredWindow(RenderTargetBitmap rtb)
    {
        EnsureGdiBuffers();
        if (_cachedDibBits == IntPtr.Zero) return;

        int stride = _physW * 4;
        rtb.CopyPixels(new PixelRect(0, 0, _physW, _physH), _cachedDibBits, stride * _physH, stride);

        var ptDst = new POINT { x = _physX, y = _physY };
        var size = new SIZE { cx = _physW, cy = _physH };
        var ptSrc = new POINT { x = 0, y = 0 };
        var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };

        UpdateLayeredWindow(_hwnd, _cachedScreenDc, ref ptDst, ref size, _cachedMemDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
    }

    private void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
            var json = JsonSerializer.Serialize(new TaskbarLyricsConfig
            {
                IsEnabled = IsEnabled,
                Style = Style,
                ThemeMode = ThemeMode,
                Alignment = Alignment,
                FontSize = Math.Round(FontSize, 1),
                HorizontalPosition = Math.Round(HorizontalPosition, 2),
                Width = Math.Round(BarWidth),
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_configPath, json);
        }
        catch { }
    }

    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TRANSPARENT = 0x00000020;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_TOPMOST = 0x00000008;
    private const uint WS_EX_LAYERED = 0x00080000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_SHOWNOACTIVATE = 4;
    private const uint GW_HWNDPREV = 3;
    private const uint ULW_ALPHA = 0x00000002;
    private const uint ABM_GETTASKBARPOS = 0x00000005;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public int bmiColors; }
    [StructLayout(LayoutKind.Sequential)] private struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public int lParam; }

    [DllImport("shell32.dll", SetLastError = true)] private static extern uint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr bits, IntPtr sec, uint off);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    private static bool TryGetSystemTaskbarRect(out RECT rect)
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        if (SHAppBarMessage(ABM_GETTASKBARPOS, ref data) != 0 && data.rc.Bottom - data.rc.Top >= 20)
        {
            rect = data.rc;
            return true;
        }
        rect = default;
        return false;
    }
}
#endif
