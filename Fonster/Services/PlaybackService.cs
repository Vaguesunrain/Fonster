using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Fonster.Services;

public enum LoopMode
{
    ListLoop,
    SingleLoop,
    Sequential
}

public interface IPlayableContext
{
    IReadOnlyList<SongItem> GetPlayableSongs();
}
public partial class LyricLine : ObservableObject
{
    public double Time { get; init; }
    public string Text { get; init; } = "";

    [ObservableProperty]
    private bool _isActive;
}
public partial class PlaybackService : ObservableObject, IDisposable
{
    
    public ObservableCollection<LyricLine> LyricsLines { get; } = [];

    [ObservableProperty]
    private LyricLine? _activeLyricLine;
    public static PlaybackService Instance { get; } = new();

    private readonly MpvPlayer _mpv = new();
    private readonly DispatcherTimer _timer;
    private readonly Random _random = new();
    private List<(double Time, string Text)> _lyrics = [];
    private bool _isUserSeeking;
    private bool _eofHandled;

    public ObservableCollection<SongItem> Queue { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrentSong))]
    [NotifyPropertyChangedFor(nameof(ArtistAlbumText))]
    [NotifyPropertyChangedFor(nameof(SpecSummaryText))]
    [NotifyPropertyChangedFor(nameof(ExpandedSpecText))]
    [NotifyPropertyChangedFor(nameof(HasSpecSummary))]
    private SongItem? _currentSong;

    public bool HasCurrentSong => CurrentSong is not null;

    public string ArtistAlbumText
    {
        get
        {
            if (CurrentSong is null) return "";
            return string.IsNullOrWhiteSpace(CurrentSong.Album)
                ? CurrentSong.Artist
                : $"{CurrentSong.Artist} — {CurrentSong.Album}";
        }
    }

    // 小窗紧凑规格（例如：SQ · 24bit / 96kHz）
    public string SpecSummaryText
    {
        get
        {
            if (CurrentSong is null) return "";
            var parts = new List<string>();
            if (CurrentSong.HasQualityBadge) parts.Add(CurrentSong.QualityBadge);
            else if (!string.IsNullOrEmpty(CurrentSong.Extension)) parts.Add(CurrentSong.Extension);

            if (!string.IsNullOrEmpty(CurrentSong.SampleRateText))
                parts.Add(CurrentSong.SampleRateText);

            return string.Join(" · ", parts);
        }
    }

    // 大窗参考图左上角全大写规格（例如：LOSSLESS · 24BIT / 96KHZ）
    public string ExpandedSpecText
    {
        get
        {
            if (CurrentSong is null) return "";
            var parts = new List<string>();
            if (CurrentSong.IsLossless) parts.Add("LOSSLESS");
            else if (!string.IsNullOrEmpty(CurrentSong.QualityBadge)) parts.Add(CurrentSong.QualityBadge);
            else if (!string.IsNullOrEmpty(CurrentSong.Extension)) parts.Add(CurrentSong.Extension);

            if (!string.IsNullOrEmpty(CurrentSong.SampleRateText))
                parts.Add(CurrentSong.SampleRateText.ToUpperInvariant());

            return string.Join(" · ", parts);
        }
    }

    public bool HasSpecSummary => !string.IsNullOrEmpty(SpecSummaryText);

    [ObservableProperty]
    private bool _isCurrentFavorite;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover))]
    private Bitmap? _currentCover;

    public bool HasCover => CurrentCover is not null;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentTimeText))]
    private double _currentPosition;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalTimeText))]
    private double _duration = 1;

    public string CurrentTimeText => FormatTime(CurrentPosition);
    public string TotalTimeText => HasCurrentSong ? FormatTime(Duration) : "00:00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListLoop))]
    [NotifyPropertyChangedFor(nameof(IsSingleLoop))]
    [NotifyPropertyChangedFor(nameof(IsSequentialLoop))]
    private LoopMode _loopMode = LoopMode.ListLoop;

    public bool IsListLoop => LoopMode == LoopMode.ListLoop;
    public bool IsSingleLoop => LoopMode == LoopMode.SingleLoop;
    public bool IsSequentialLoop => LoopMode == LoopMode.Sequential;

    [ObservableProperty]
    private bool _isShuffle;

    [ObservableProperty] private string _prevLyric = "";
    [ObservableProperty] private string _currentLyric = "";
    [ObservableProperty] private string _nextLyric = "";
    [ObservableProperty] private bool _hasSyncedLyrics;

    [ObservableProperty]
    private double _activeLyricProgress;

    private int _currentIndex = -1;

    private PlaybackService()
    {
        MusicLibraryService.Instance.LibraryUpdated += OnLibraryUpdated;
        MusicLibraryService.Instance.SongHidden += OnSongHidden;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += OnTimerTick;
        _timer.Start();
    }

    private void OnLibraryUpdated()
    {
        if (CurrentSong is null) return;

        var library = MusicLibraryService.Instance;
        IsCurrentFavorite = library.IsSongFavorite(CurrentSong);
        if (CurrentCover is not null) return;

        var updated = library.Songs.FirstOrDefault(
            song => string.Equals(song.FilePath, CurrentSong.FilePath, StringComparison.OrdinalIgnoreCase));
        if (updated is null || string.IsNullOrEmpty(updated.CoverPath)) return;

        CurrentSong.CoverPath = updated.CoverPath;
        LoadCover(CurrentSong);
    }

    public void PlayQueue(IReadOnlyList<SongItem> songs, bool shuffle)
    {
        if (songs.Count == 0) return;

        IsShuffle = shuffle;
        Queue.Clear();
        foreach (var song in songs)
            Queue.Add(song);

        int startIndex = shuffle ? _random.Next(Queue.Count) : 0;
        PlayAtIndex(startIndex);
    }

    public void PlaySongFromContext(SongItem song, IReadOnlyList<SongItem> contextSongs)
    {
        Queue.Clear();
        foreach (var item in contextSongs)
            Queue.Add(item);

        int idx = Queue.IndexOf(song);
        if (idx < 0)
        {
            Queue.Add(song);
            idx = Queue.Count - 1;
        }

        PlayAtIndex(idx);
    }

    public void PlayAtIndex(int index)
    {
        if (index < 0 || index >= Queue.Count) return;

        _currentIndex = index;
        var song = Queue[index];
        CurrentSong = song;
        IsCurrentFavorite = MusicLibraryService.Instance.IsSongFavorite(song);
        _eofHandled = false;

        LoadCover(song);
        LoadLyrics(song);

        Duration = song.DurationSeconds > 0 ? song.DurationSeconds : 1;
        CurrentPosition = 0;

        if (File.Exists(song.FilePath))
        {
            _mpv.LoadFile(song.FilePath);
            IsPlaying = true;
        }
    }

    public void ToggleFavorite()
    {
        if (CurrentSong is null) return;
        IsCurrentFavorite = !IsCurrentFavorite;
        MusicLibraryService.Instance.SetSongFavorite(CurrentSong, IsCurrentFavorite);
    }

    public void TogglePlayPause()
    {
        if (CurrentSong is null)
        {
            if (Queue.Count > 0) PlayAtIndex(0);
            return;
        }

        if (_eofHandled)
        {
            PlayAtIndex(_currentIndex);
            return;
        }

        IsPlaying = !IsPlaying;
        _mpv.SetPause(!IsPlaying);
    }

    public void Next()
    {
        if (Queue.Count == 0) return;

        if (IsShuffle && Queue.Count > 1)
        {
            int next;
            do { next = _random.Next(Queue.Count); } while (next == _currentIndex);
            PlayAtIndex(next);
            return;
        }

        int nextIdx = _currentIndex + 1;
        if (nextIdx >= Queue.Count)
        {
            if (LoopMode == LoopMode.ListLoop)
                PlayAtIndex(0);
            else
            {
                IsPlaying = false;
                _mpv.SetPause(true);
            }
        }
        else
        {
            PlayAtIndex(nextIdx);
        }
    }

    public void Previous()
    {
        if (Queue.Count == 0) return;

        if (CurrentPosition > 3.0)
        {
            Seek(0);
            return;
        }

        int prevIdx = _currentIndex - 1;
        if (prevIdx < 0) prevIdx = Queue.Count - 1;
        PlayAtIndex(prevIdx);
    }

    public void CycleLoopMode()
    {
        LoopMode = LoopMode switch
        {
            LoopMode.ListLoop => LoopMode.SingleLoop,
            LoopMode.SingleLoop => LoopMode.Sequential,
            _ => LoopMode.ListLoop
        };
    }

    public void ToggleShuffle() => IsShuffle = !IsShuffle;

    public bool SetEqualizer(IEnumerable<(int Frequency, double Gain)> bands)
        => _mpv.SetEqualizer(bands);

    internal bool IsUserSeeking => _isUserSeeking;

    public void BeginSeek() => _isUserSeeking = true;

    public void EndSeek(double seconds)
    {
        _isUserSeeking = false;
        Seek(seconds);
    }

    public void Seek(double seconds)
    {
        if (CurrentSong is null) return;
        seconds = Math.Clamp(seconds, 0, Duration);
        CurrentPosition = seconds;
        _eofHandled = false;
        _mpv.Seek(seconds);
        UpdateActiveLyrics(seconds);
    }

    public void RemoveFromQueue(SongItem song)
    {
        int idx = Queue.IndexOf(song);
        if (idx < 0) return;

        RemoveFromQueueAt(idx);
    }

    private void OnSongHidden(string filePath)
    {
        for (int i = Queue.Count - 1; i >= 0; i--)
        {
            if (i != _currentIndex && string.Equals(Queue[i].FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                RemoveFromQueueAt(i);
        }

        if (_currentIndex >= 0 && _currentIndex < Queue.Count &&
            string.Equals(Queue[_currentIndex].FilePath, filePath, StringComparison.OrdinalIgnoreCase))
        {
            RemoveFromQueueAt(_currentIndex);
        }
    }

    private void RemoveFromQueueAt(int idx)
    {
        Queue.RemoveAt(idx);

        if (idx == _currentIndex)
        {
            if (Queue.Count == 0)
            {
                ClearQueue();
            }
            else
            {
                PlayAtIndex(Math.Min(idx, Queue.Count - 1));
            }
        }
        else if (idx < _currentIndex)
        {
            _currentIndex--;
        }
    }

    public void ClearQueue()
    {
        _mpv.Stop();
        Queue.Clear();
        _currentIndex = -1;
        CurrentSong = null;
        IsCurrentFavorite = false;
        CurrentCover = null;
        IsPlaying = false;
        CurrentPosition = 0;
        Duration = 1;
        ClearLyrics();
        WallpaperService.Instance.UpdateDynamicTrackColor(null);
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (!IsPlaying || CurrentSong is null || !_mpv.IsReady) return;

        double dur = _mpv.GetDuration();
        if (dur > 0) Duration = dur;

        if (!_isUserSeeking)
        {
            CurrentPosition = Math.Clamp(_mpv.GetTimePos(), 0, Duration);
            UpdateActiveLyrics(CurrentPosition);
        }

        if (_mpv.IsEofReached() && !_eofHandled)
        {
            _eofHandled = true;
            if (LoopMode == LoopMode.SingleLoop)
            {
                PlayAtIndex(_currentIndex);
            }
            else
            {
                Next();
            }
        }
    }

    private void LoadCover(SongItem song) => LoadCoverInternal(song, highRes: _isImmersiveHighRes);

    private bool _isImmersiveHighRes;

    public void SetImmersiveHighResCover(bool highRes)
    {
        if (_isImmersiveHighRes == highRes) return;
        _isImmersiveHighRes = highRes;
        if (CurrentSong is not null)
        {
            LoadCoverInternal(CurrentSong, highRes);
        }
    }

    private void LoadCoverInternal(SongItem song, bool highRes)
    {
        var old = CurrentCover;
        Bitmap? loaded = null;

        if (highRes && File.Exists(song.FilePath))
        {
            try
            {
                using var tagFile = TagLib.File.Create(song.FilePath);
                if (tagFile.Tag.Pictures is { Length: > 0 } pictures)
                {
                    using var ms = new MemoryStream(pictures[0].Data.Data);
                    loaded = Bitmap.DecodeToWidth(ms, 1080);
                }
            }
            catch { }
        }

        // 平时 PlayingCard 直接复用 400px 缓存图
        if (loaded is null && !string.IsNullOrEmpty(song.CoverPath) && File.Exists(song.CoverPath))
        {
            try
            {
                using var stream = File.OpenRead(song.CoverPath);
                loaded = Bitmap.DecodeToWidth(stream, 400);
            }
            catch { }
        }

        CurrentCover = loaded;
        old?.Dispose();
        WallpaperService.Instance.UpdateDynamicTrackColor(loaded);
    }

    private void LoadLyrics(SongItem song)
    {
        ClearLyrics();
        string? rawLyrics = null;

        var lrcPath = Path.ChangeExtension(song.FilePath, ".lrc");
        if (File.Exists(lrcPath))
        {
            try { rawLyrics = File.ReadAllText(lrcPath); } catch { }
        }

        if (string.IsNullOrWhiteSpace(rawLyrics) && File.Exists(song.FilePath))
        {
            try
            {
                using var tagFile = TagLib.File.Create(song.FilePath);
                rawLyrics = tagFile.Tag.Lyrics;
            }
            catch { }
        }

        if (string.IsNullOrWhiteSpace(rawLyrics)) return;

        var regex = new Regex(@"\[(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?\]");
        var parsed = new List<(double Time, string Text)>();

        foreach (var line in rawLyrics.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var matches = regex.Matches(line);
            if (matches.Count == 0) continue;

            string text = regex.Replace(line, "").Trim();
            if (string.IsNullOrEmpty(text)) continue;

            foreach (Match m in matches)
            {
                int min = int.Parse(m.Groups[1].Value);
                int sec = int.Parse(m.Groups[2].Value);
                double frac = 0;
                if (m.Groups[3].Success)
                {
                    var msStr = m.Groups[3].Value.PadRight(3, '0')[..3];
                    frac = int.Parse(msStr) / 1000.0;
                }
                parsed.Add((min * 60 + sec + frac, text));
            }
        }
        if (parsed.Count > 0)
        {
            _lyrics = parsed.OrderBy(x => x.Time).ToList();
            LyricsLines.Clear();
            foreach (var item in _lyrics)
                LyricsLines.Add(new LyricLine { Time = item.Time, Text = item.Text });

            HasSyncedLyrics = true;
            UpdateActiveLyrics(0);
        }
    }

    private void UpdateActiveLyrics(double position)
    {
        if (!HasSyncedLyrics || _lyrics.Count == 0) return;

        int activeIdx = -1;
        for (int i = 0; i < _lyrics.Count; i++)
        {
            if (_lyrics[i].Time <= position + 0.15)
                activeIdx = i;
            else
                break;
        }

        if (activeIdx < 0)
        {
            PrevLyric = "";
            CurrentLyric = _lyrics[0].Text;
            NextLyric = _lyrics.Count > 1 ? _lyrics[1].Text : "";
        }
        else
        {
            PrevLyric = activeIdx > 0 ? _lyrics[activeIdx - 1].Text : "";
            CurrentLyric = _lyrics[activeIdx].Text;
            NextLyric = activeIdx + 1 < _lyrics.Count ? _lyrics[activeIdx + 1].Text : "";
        }
        for (int i = 0; i < LyricsLines.Count; i++)
        {
            LyricsLines[i].IsActive = (i == activeIdx);
        }
        ActiveLyricLine = activeIdx >= 0 && activeIdx < LyricsLines.Count
            ? LyricsLines[activeIdx]
            : null;
        if (activeIdx >= 0 && activeIdx < _lyrics.Count)
        {
            double start = _lyrics[activeIdx].Time;
            double end = activeIdx + 1 < _lyrics.Count
                ? _lyrics[activeIdx + 1].Time
                : Math.Max(start + 4.0, Duration);
            ActiveLyricProgress = Math.Clamp((position - start) / Math.Max(0.25, end - start), 0.0, 1.0);
        }
        else
        {
            ActiveLyricProgress = 0;
        }
    }

    private void ClearLyrics()
    {
        _lyrics.Clear();
        HasSyncedLyrics = false;
        PrevLyric = "";
        CurrentLyric = "";
        NextLyric = "";
        LyricsLines.Clear();
        ActiveLyricLine = null;
        ActiveLyricProgress = 0;
    }

    private static string FormatTime(double seconds)
    {
        if (seconds < 0 || double.IsNaN(seconds)) seconds = 0;
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    public void Dispose()
    {
        _timer.Stop();
        _mpv.Dispose();
    }
}
