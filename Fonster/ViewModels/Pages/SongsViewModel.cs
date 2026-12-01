using CommunityToolkit.Mvvm.ComponentModel;
using Fonster.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;

namespace Fonster.ViewModels.Pages;

public partial class SongsViewModel : ViewModelBase, IPlayableContext
{
    public IReadOnlyList<SongItem> GetPlayableSongs() => FilteredSongs.ToList();
    private readonly MusicLibraryService _library = MusicLibraryService.Instance;
    private Func<SongItem, bool>? _baseFilter;

    public ObservableCollection<SongItem> FilteredSongs { get; } = [];

    [ObservableProperty]
    private string _searchQuery = "";

    [ObservableProperty]
    private SongItem? _selectedSong;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private bool _isEmpty;

    public SongsViewModel()
    {
        _library.LibraryUpdated += RefreshList;
        RefreshList();
    }

    /// <summary>
    /// 设置基础过滤条件（供歌手、专辑、歌单详情页复用）
    /// </summary>
    public void SetFilter(Func<SongItem, bool>? filter)
    {
        _baseFilter = filter;
        SearchQuery = "";
        RefreshList();
    }

    /// <summary>
    /// 页面重新显示时确保序号连续（01, 02, 03...）
    /// </summary>
    public void EnsureIndices()
    {
        for (int i = 0; i < FilteredSongs.Count; i++)
        {
            FilteredSongs[i].DisplayIndex = i + 1;
        }
    }

    partial void OnSearchQueryChanged(string value)
    {
        RefreshList();
    }

    private void OnLibrarySongsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshList();
    }

    private void RefreshList()
    {
        FilteredSongs.Clear();

        var source = _baseFilter is null
            ? _library.VisibleSongs
            : _library.VisibleSongs.Where(_baseFilter);

        var query = SearchQuery?.Trim() ?? "";
        var items = string.IsNullOrEmpty(query)
            ? source
            : source.Where(s =>
                s.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.Artist.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.Album.Contains(query, StringComparison.OrdinalIgnoreCase));

        int idx = 1;
        foreach (var item in items)
        {
            item.DisplayIndex = idx++;
            FilteredSongs.Add(item);
        }

        TotalCount = FilteredSongs.Count;
        IsEmpty = _baseFilter is null ? !_library.VisibleSongs.Any() : TotalCount == 0;
    }
}
