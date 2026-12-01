using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Services;

namespace Fonster.ViewModels.Pages;

public class AlbumItem
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public int SongCount { get; init; }
    internal Func<Bitmap?>? LoadImage { get; init; }
    public Bitmap? Cover => LoadImage?.Invoke();
    public bool HasCover => Cover is not null;

    public string Initial => string.IsNullOrWhiteSpace(Title)
        ? "A"
        : Title.Trim()[..1].ToUpperInvariant();
}

public class AlbumRow : List<AlbumItem> { }

public partial class AlbumsViewModel : ViewModelBase, IPlayableContext
{
    private readonly MusicLibraryService _library = MusicLibraryService.Instance;
    private readonly Dictionary<string, Bitmap> _coverCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AlbumItem> _allAlbums = [];
    private bool _isActive;
    private int _columnsPerRow = 4;
    private int _featuredIndex;

    // 虚拟化行集合（下层标准抽屉绑定）
    public ObservableCollection<AlbumRow> AlbumRows { get; } = [];

    public SongsViewModel AlbumSongs { get; } = new();

    [ObservableProperty]
    private int _albumCount;

    [ObservableProperty]
    private bool _isShowcaseExpanded = true;

    [ObservableProperty]
    private bool _isDrawerExpanded = true;

    [ObservableProperty]
    private AlbumItem? _previousAlbum;

    [ObservableProperty]
    private AlbumItem? _featuredAlbum;

    [ObservableProperty]
    private AlbumItem? _nextAlbum;

    [ObservableProperty]
    private bool _hasNeighbors;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAlbumOpened))]
    private AlbumItem? _selectedAlbum;

    public bool IsAlbumOpened => SelectedAlbum is not null;

    [ObservableProperty]
    private bool _isEmpty;

    public AlbumsViewModel()
    {
        _library.LibraryUpdated += () => { if (_isActive) RebuildAlbums(); };
    }

    public void OnActivated()
    {
        _isActive = true;
        RebuildAlbums();
    }

    public void OnDeactivated()
    {
        _isActive = false;
        AlbumRows.Clear();
        _allAlbums.Clear();
        FeaturedAlbum = null;
        PreviousAlbum = null;
        NextAlbum = null;

        foreach (var bmp in _coverCache.Values) bmp.Dispose();
        _coverCache.Clear();

    }

    public void SetColumns(int cols)
    {
        cols = Math.Max(2, cols);
        if (_columnsPerRow == cols) return;
        _columnsPerRow = cols;
        if (_isActive) RebuildRows();
    }

    private void RebuildAlbums()
    {
        _allAlbums.Clear();
        AlbumRows.Clear();
        foreach (var bmp in _coverCache.Values) bmp.Dispose();
        _coverCache.Clear();

        var groups = _library.VisibleSongs
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Album) ? "Unknown Album" : s.Album.Trim(),
                     StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var firstSong = group.First();
            var artist = string.IsNullOrWhiteSpace(firstSong.Artist) ? "Unknown Artist" : firstSong.Artist;

            var coverPath = group
                .Select(s => s.CoverPath)
                .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));

            _allAlbums.Add(new AlbumItem
            {
                Title = group.Key,
                Artist = artist,
                SongCount = group.Count(),
                LoadImage = () => GetImage(coverPath)
            });
        }

        AlbumCount = _allAlbums.Count;
        IsEmpty = AlbumCount == 0;
        _featuredIndex = 0;

        RebuildRows();
        UpdateShowcaseItems();

        if (SelectedAlbum is not null)
        {
            var updated = _allAlbums.FirstOrDefault(a =>
                string.Equals(a.Title, SelectedAlbum.Title, StringComparison.OrdinalIgnoreCase));

            if (updated is null)
            {
                SelectedAlbum = null;
            }
            else
            {
                SelectedAlbum = updated;
                ApplyAlbumFilter(updated);
            }
        }
    }

    private Bitmap? GetImage(string? path)
    {
        if (!_isActive || string.IsNullOrEmpty(path)) return null;
        if (_coverCache.TryGetValue(path, out var image)) return image;
        try
        {
            using var stream = File.OpenRead(path);
            image = Bitmap.DecodeToWidth(stream, 220);
            // Visible tiles and the showcase may still reference an evicted image.
            // Drop only the cache reference so those bindings remain valid.
            if (_coverCache.Count >= 64)
                _coverCache.Remove(_coverCache.Keys.First());
            _coverCache[path] = image;
            return image;
        }
        catch { return null; }
    }
    private void RebuildRows()
    {
        AlbumRows.Clear();
        for (int i = 0; i < _allAlbums.Count; i += _columnsPerRow)
        {
            var row = new AlbumRow();
            row.AddRange(_allAlbums.GetRange(i, Math.Min(_columnsPerRow, _allAlbums.Count - i)));
            AlbumRows.Add(row);
        }
    }

    private void UpdateShowcaseItems()
    {
        int count = _allAlbums.Count;
        if (count == 0)
        {
            FeaturedAlbum = null;
            PreviousAlbum = null;
            NextAlbum = null;
            HasNeighbors = false;
            return;
        }

        _featuredIndex = ((_featuredIndex % count) + count) % count;
        FeaturedAlbum = _allAlbums[_featuredIndex];

        if (count > 1)
        {
            HasNeighbors = true;
            PreviousAlbum = _allAlbums[(_featuredIndex - 1 + count) % count];
            NextAlbum = _allAlbums[(_featuredIndex + 1) % count];
        }
        else
        {
            HasNeighbors = false;
            PreviousAlbum = null;
            NextAlbum = null;
        }
    }

    [RelayCommand]
    private void PreviousShowcase()
    {
        if (_allAlbums.Count <= 1) return;
        _featuredIndex--;
        UpdateShowcaseItems();
    }

    [RelayCommand]
    private void NextShowcase()
    {
        if (_allAlbums.Count <= 1) return;
        _featuredIndex++;
        UpdateShowcaseItems();
    }

    [RelayCommand]
    private void ToggleShowcase() => IsShowcaseExpanded = !IsShowcaseExpanded;

    [RelayCommand]
    private void ToggleDrawer() => IsDrawerExpanded = !IsDrawerExpanded;

    [RelayCommand]
    private void OpenFeaturedAlbum()
    {
        if (FeaturedAlbum is not null) OpenAlbum(FeaturedAlbum);
    }

    public void OpenAlbum(AlbumItem album)
    {
        SelectedAlbum = album;
        ApplyAlbumFilter(album);
    }

    private void ApplyAlbumFilter(AlbumItem album)
    {
        AlbumSongs.SetFilter(s =>
        {
            var songAlbum = string.IsNullOrWhiteSpace(s.Album) ? "Unknown Album" : s.Album.Trim();
            return string.Equals(songAlbum, album.Title, StringComparison.OrdinalIgnoreCase);
        });
    }

    [RelayCommand]
    private void BackToAlbums()
    {
        SelectedAlbum = null;
    }

    public IReadOnlyList<SongItem> GetPlayableSongs()
        => IsAlbumOpened ? AlbumSongs.GetPlayableSongs() : _library.VisibleSongs.ToList();
}
