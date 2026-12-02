using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Win32;

namespace Fonster.Services;

public sealed class TrayService
{
    public static TrayService Instance { get; } = new();

    private enum TrayGlyph
    {
        Previous,
        Play,
        Pause,
        Next
    }

    private sealed class TrayMenuHandles
    {
        public required NativeMenu Menu { get; init; }
        public required NativeMenuItem TrackHeader { get; init; }
        public required NativeMenuItem Previous { get; init; }
        public required NativeMenuItem PlayPause { get; init; }
        public required NativeMenuItem Next { get; init; }
        public required NativeMenuItem ShowWindow { get; init; }
        public required NativeMenuItem Exit { get; init; }
    }

    private TrayIcon? _prevTray;
    private TrayIcon? _playPauseTray;
    private TrayIcon? _nextTray;
    private WindowIcon? _prevIcon;
    private WindowIcon? _playIcon;
    private WindowIcon? _pauseIcon;
    private WindowIcon? _nextIcon;
    private readonly List<TrayMenuHandles> _menus = [];
    private bool _lastLightTaskbar;
    private bool _initialized;

    private TrayService() { }

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        _lastLightTaskbar = IsLightTaskbar();
        RebuildIcons();

        _prevTray = CreateTrayIcon(_prevIcon, OnPreviousClicked);
        _playPauseTray = CreateTrayIcon(_playIcon, OnPlayPauseClicked);
        _nextTray = CreateTrayIcon(_nextIcon, OnNextClicked);

        if (Application.Current is { } app)
        {
            // Windows inserts each newly added tray icon to the left, so register Next -> Play/Pause -> Previous
            // to display as [Previous] [Play/Pause] [Next] from left to right.
            TrayIcon.SetIcons(app, new TrayIcons { _nextTray, _playPauseTray, _prevTray });
            if (app.PlatformSettings is { } platformSettings)
                platformSettings.ColorValuesChanged += OnPlatformColorValuesChanged;
        }

        PlaybackService.Instance.PropertyChanged += OnPlaybackPropertyChanged;
        LanguageService.Instance.LanguageChanged += UpdateLocalization;

        UpdateLocalization();
        SyncPlaybackState();
    }

    public void Shutdown()
    {
        if (!_initialized) return;
        _initialized = false;

        PlaybackService.Instance.PropertyChanged -= OnPlaybackPropertyChanged;
        LanguageService.Instance.LanguageChanged -= UpdateLocalization;

        if (Application.Current is { } app)
        {
            if (app.PlatformSettings is { } platformSettings)
                platformSettings.ColorValuesChanged -= OnPlatformColorValuesChanged;
            TrayIcon.SetIcons(app, new TrayIcons());
        }

        DisposeTrayIcon(ref _prevTray, OnPreviousClicked);
        DisposeTrayIcon(ref _playPauseTray, OnPlayPauseClicked);
        DisposeTrayIcon(ref _nextTray, OnNextClicked);
        _menus.Clear();
    }

    public void ShowMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;

        var mainWindow = desktop.MainWindow;
        if (mainWindow is null) return;

        if (!mainWindow.IsVisible)
            mainWindow.Show();

        if (mainWindow.WindowState == WindowState.Minimized)
            mainWindow.WindowState = WindowState.Normal;

        mainWindow.Activate();
    }

    private static void ExitApplication()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (desktop.MainWindow is { } mainWindow)
                mainWindow.Close();
            else
                desktop.Shutdown();
        }
    }

    private TrayIcon CreateTrayIcon(WindowIcon? icon, EventHandler clickedHandler)
    {
        var handles = BuildMenu();
        _menus.Add(handles);

        var tray = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "Fonster",
            Menu = handles.Menu,
            IsVisible = true
        };
        tray.Clicked += clickedHandler;
        return tray;
    }

    private static void DisposeTrayIcon(ref TrayIcon? tray, EventHandler clickedHandler)
    {
        if (tray is null) return;
        tray.Clicked -= clickedHandler;
        tray.IsVisible = false;
        tray.Dispose();
        tray = null;
    }

    private TrayMenuHandles BuildMenu()
    {
        var trackHeader = new NativeMenuItem { IsEnabled = false };
        var prev = new NativeMenuItem();
        var playPause = new NativeMenuItem();
        var next = new NativeMenuItem();
        var showWindow = new NativeMenuItem();
        var exit = new NativeMenuItem();

        prev.Click += (_, _) => PlaybackService.Instance.Previous();
        playPause.Click += (_, _) => PlaybackService.Instance.TogglePlayPause();
        next.Click += (_, _) => PlaybackService.Instance.Next();
        showWindow.Click += (_, _) => ShowMainWindow();
        exit.Click += (_, _) => ExitApplication();

        var menu = new NativeMenu();
        menu.Items.Add(trackHeader);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(prev);
        menu.Items.Add(playPause);
        menu.Items.Add(next);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(showWindow);
        menu.Items.Add(exit);

        return new TrayMenuHandles
        {
            Menu = menu,
            TrackHeader = trackHeader,
            Previous = prev,
            PlayPause = playPause,
            Next = next,
            ShowWindow = showWindow,
            Exit = exit
        };
    }

    private static void OnPreviousClicked(object? sender, EventArgs e)
        => PlaybackService.Instance.Previous();

    private static void OnPlayPauseClicked(object? sender, EventArgs e)
        => PlaybackService.Instance.TogglePlayPause();

    private static void OnNextClicked(object? sender, EventArgs e)
        => PlaybackService.Instance.Next();

    private void OnPlaybackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_initialized) return;

        if (e.PropertyName is not (nameof(PlaybackService.CurrentSong) or nameof(PlaybackService.IsPlaying)))
            return;

        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(SyncPlaybackState);
            return;
        }

        SyncPlaybackState();
    }

    private void OnPlatformColorValuesChanged(object? sender, Avalonia.Platform.PlatformColorValues e)
    {
        if (!_initialized) return;

        Dispatcher.UIThread.Post(() =>
        {
            if (!_initialized) return;
            RefreshAdaptiveTheme();
        });
    }

    private void RefreshAdaptiveTheme()
    {
        bool isLight = IsLightTaskbar();
        if (isLight == _lastLightTaskbar) return;

        _lastLightTaskbar = isLight;
        RebuildIcons();

        if (_prevTray is not null) _prevTray.Icon = _prevIcon;
        if (_nextTray is not null) _nextTray.Icon = _nextIcon;
        SyncPlaybackState();
    }

    private void SyncPlaybackState()
    {
        var player = PlaybackService.Instance;
        var song = player.CurrentSong;
        bool active = song is not null;

        string summary = active
            ? FormatTrackSummary(song!)
            : LanguageService.Instance.GetString("Player.NoTrack", "Nothing playing");

        string prevLabel = LanguageService.Instance.GetString("Tray.Previous", "Previous track");
        string playPauseLabel = player.IsPlaying
            ? LanguageService.Instance.GetString("Tray.Pause", "Pause")
            : LanguageService.Instance.GetString("Tray.Play", "Play");
        string nextLabel = LanguageService.Instance.GetString("Tray.Next", "Next track");

        if (_prevTray is not null)
            _prevTray.ToolTipText = Truncate(active ? $"{prevLabel} · {summary}" : $"Fonster · {prevLabel}", 120);

        if (_playPauseTray is not null)
        {
            _playPauseTray.Icon = player.IsPlaying ? _pauseIcon : _playIcon;
            _playPauseTray.ToolTipText = Truncate(active ? $"{playPauseLabel} · {summary}" : $"Fonster · {playPauseLabel}", 120);
        }

        if (_nextTray is not null)
            _nextTray.ToolTipText = Truncate(active ? $"{nextLabel} · {summary}" : $"Fonster · {nextLabel}", 120);

        foreach (var menu in _menus)
        {
            menu.TrackHeader.Header = Truncate(summary, 64);
            menu.Previous.IsEnabled = active;
            menu.PlayPause.IsEnabled = active;
            menu.PlayPause.Header = playPauseLabel;
            menu.Next.IsEnabled = active;
        }
    }

    private void UpdateLocalization()
    {
        string prevLabel = LanguageService.Instance.GetString("Tray.Previous", "Previous track");
        string nextLabel = LanguageService.Instance.GetString("Tray.Next", "Next track");
        string showLabel = LanguageService.Instance.GetString("Tray.ShowWindow", "Show Fonster");
        string exitLabel = LanguageService.Instance.GetString("Tray.Exit", "Exit");

        foreach (var menu in _menus)
        {
            menu.Previous.Header = prevLabel;
            menu.Next.Header = nextLabel;
            menu.ShowWindow.Header = showLabel;
            menu.Exit.Header = exitLabel;
        }

        SyncPlaybackState();
    }

    private void RebuildIcons()
    {
        Color color = _lastLightTaskbar ? Color.FromRgb(24, 24, 24) : Colors.White;
        _prevIcon = RenderGlyphIcon(TrayGlyph.Previous, color);
        _playIcon = RenderGlyphIcon(TrayGlyph.Play, color);
        _pauseIcon = RenderGlyphIcon(TrayGlyph.Pause, color);
        _nextIcon = RenderGlyphIcon(TrayGlyph.Next, color);
    }

    private static bool IsLightTaskbar()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            object? value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme",
                0);
            return value is int intVal && intVal != 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Reading SystemUsesLightTheme failed: {ex.Message}");
            return false;
        }
    }

    private static WindowIcon? RenderGlyphIcon(TrayGlyph glyph, Color color)
    {
        try
        {
            const int size = 32;
            using var rtb = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
            using (var ctx = rtb.CreateDrawingContext())
            {
                var brush = new SolidColorBrush(color);
                switch (glyph)
                {
                    case TrayGlyph.Previous:
                        ctx.FillRectangle(brush, new Rect(6, 6, 4, 20));
                        ctx.DrawGeometry(brush, null, Geometry.Parse("M26 6 L12 16 L26 26 Z"));
                        break;

                    case TrayGlyph.Play:
                        ctx.DrawGeometry(brush, null, Geometry.Parse("M9 6 L26 16 L9 26 Z"));
                        break;

                    case TrayGlyph.Pause:
                        ctx.FillRectangle(brush, new Rect(8, 6, 5, 20));
                        ctx.FillRectangle(brush, new Rect(19, 6, 5, 20));
                        break;

                    case TrayGlyph.Next:
                        ctx.DrawGeometry(brush, null, Geometry.Parse("M6 6 L20 16 L6 26 Z"));
                        ctx.FillRectangle(brush, new Rect(22, 6, 4, 20));
                        break;
                }
            }

            using var pngMs = new MemoryStream();
            rtb.Save(pngMs, PngBitmapEncoderOptions.Default);
            byte[] png = pngMs.ToArray();

            using var icoMs = new MemoryStream(22 + png.Length);
            using (var bw = new BinaryWriter(icoMs, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write((short)0);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write((byte)size);
                bw.Write((byte)size);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(png.Length);
                bw.Write(22);
                bw.Write(png);
            }

            icoMs.Position = 0;
            return new WindowIcon(icoMs);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Rendering tray glyph icon failed: {ex.Message}");
            return null;
        }
    }

    private static string FormatTrackSummary(SongItem song)
    {
        string title = string.IsNullOrWhiteSpace(song.Title)
            ? Path.GetFileNameWithoutExtension(song.FilePath)
            : song.Title;
        return string.IsNullOrWhiteSpace(song.Artist)
            ? title
            : $"{title} — {song.Artist}";
    }

    private static string Truncate(string text, int maxLength)
        => text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";
}
