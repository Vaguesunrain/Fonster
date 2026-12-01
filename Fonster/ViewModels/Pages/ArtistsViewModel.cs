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

public class ArtistItem
{
    public string Name { get; init; } = "";
    public int SongCount { get; init; }
    internal Func<Bitmap?>? LoadImage { get; init; }
    public Bitmap? Portrait => LoadImage?.Invoke();
    public bool HasPortrait => Portrait is not null;

    public string Initial => string.IsNullOrWhiteSpace(Name)
        ? "?"
        : Name.Trim()[..1].ToUpperInvariant();
}

public class ArtistRow : List<ArtistItem> { }

public partial class ArtistsViewModel : ViewModelBase, IPlayableContext
{
    private readonly MusicLibraryService _library = MusicLibraryService.Instance;
    private readonly Dictionary<string, Bitmap> _portraitCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ArtistItem> _allArtists = [];
    private bool _isActive;
    private int _columnsPerRow = 4;

    // 供虚拟化 ListBox 按行渲染
    public ObservableCollection<ArtistRow> ArtistRows { get; } = [];

    public SongsViewModel ArtistSongs { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArtistSelected))]
    private ArtistItem? _selectedArtist;

    public bool IsArtistSelected => SelectedArtist is not null;

    [ObservableProperty]
    private bool _isEmpty;

    public ArtistsViewModel()
    {
        _library.LibraryUpdated += () => { if (_isActive) RebuildArtists(); };
    }

    public void OnActivated()
    {
        _isActive = true;
        RebuildArtists();
    }

    public void OnDeactivated()
    {
        _isActive = false;
        ArtistRows.Clear();
        _allArtists.Clear();
        foreach (var bmp in _portraitCache.Values) bmp.Dispose();
        _portraitCache.Clear();

    }

    public void SetColumns(int cols)
    {
        cols = Math.Max(2, cols);
        if (_columnsPerRow == cols) return;
        _columnsPerRow = cols;
        if (_isActive) RebuildRows();
    }

    private void RebuildArtists()
    {
        _allArtists.Clear();
        ArtistRows.Clear();
        foreach (var bmp in _portraitCache.Values) bmp.Dispose();
        _portraitCache.Clear();

        var groups = _library.VisibleSongs
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Artist) ? "Unknown Artist" : s.Artist.Trim(),
                     StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var coverPath = group
                .Select(s => s.CoverPath)
                .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));

            _allArtists.Add(new ArtistItem
            {
                Name = group.Key,
                SongCount = group.Count(),
                LoadImage = () => GetImage(coverPath)
            });
        }

        IsEmpty = _allArtists.Count == 0;
        RebuildRows();

        if (SelectedArtist is not null)
        {
            var updated = _allArtists.FirstOrDefault(a =>
                string.Equals(a.Name, SelectedArtist.Name, StringComparison.OrdinalIgnoreCase));

            if (updated is null)
            {
                SelectedArtist = null;
            }
            else
            {
                SelectedArtist = updated;
                ArtistSongs.SetFilter(s => string.Equals(s.Artist, updated.Name, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    private Bitmap? GetImage(string? path)
    {
        if (!_isActive || string.IsNullOrEmpty(path)) return null;
        if (_portraitCache.TryGetValue(path, out var image)) return image;
        try
        {
            using var stream = File.OpenRead(path);
            image = Bitmap.DecodeToWidth(stream, 160);
            // A visible binding may still own an evicted image. Let its final owner
            // release it instead of disposing a bitmap that is still being rendered.
            if (_portraitCache.Count >= 64)
                _portraitCache.Remove(_portraitCache.Keys.First());
            _portraitCache[path] = image;
            return image;
        }
        catch { return null; }
    }
    private void RebuildRows()
    {
        ArtistRows.Clear();
        for (int i = 0; i < _allArtists.Count; i += _columnsPerRow)
        {
            var row = new ArtistRow();
            row.AddRange(_allArtists.GetRange(i, Math.Min(_columnsPerRow, _allArtists.Count - i)));
            ArtistRows.Add(row);
        }
    }

    public void OpenArtist(ArtistItem artist)
    {
        SelectedArtist = artist;
        ArtistSongs.SetFilter(s => string.Equals(s.Artist, artist.Name, StringComparison.OrdinalIgnoreCase));
    }

    [RelayCommand]
    private void BackToArtists()
    {
        SelectedArtist = null;
    }

    public IReadOnlyList<SongItem> GetPlayableSongs()
        => IsArtistSelected ? ArtistSongs.GetPlayableSongs() : _library.VisibleSongs.ToList();
}
