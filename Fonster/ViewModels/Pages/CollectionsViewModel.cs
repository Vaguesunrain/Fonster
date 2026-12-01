using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Fonster.ViewModels.Pages;

public partial class SongPickerItem : ObservableObject
{
    public SongItem Song { get; }

    [ObservableProperty]
    private bool _isInCollection;

    public SongPickerItem(SongItem song, bool isInCollection)
    {
        Song = song;
        _isInCollection = isInCollection;
    }
}

public partial class CollectionsViewModel : ViewModelBase, IPlayableContext
{
    // 顶层：所有歌单包含的歌曲（去重）；进入某个歌单内页：只播该歌单里的歌
    public IReadOnlyList<SongItem> GetPlayableSongs()
    {
        if (IsCollectionOpened) return CollectionSongs.ToList();

        return Collections
            .SelectMany(c => _collectionService.GetSongsForCollection(c))
            .GroupBy(s => s.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }
    private readonly CollectionService _collectionService = CollectionService.Instance;
    private readonly MusicLibraryService _library = MusicLibraryService.Instance;

    public ReadOnlyObservableCollection<CollectionItem> Collections => _collectionService.Collections;
    public ObservableCollection<SongItem> CollectionSongs { get; } = [];
    public ObservableCollection<SongPickerItem> PickerCandidates { get; } = [];

    // 当前打开的歌单
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCollectionOpened))]
    private CollectionItem? _selectedCollection;

    public bool IsCollectionOpened => SelectedCollection is not null;

    [ObservableProperty]
    private bool _isSelectedCollectionEmpty;

    // 详情页中可即时编辑的描述
    [ObservableProperty]
    private string _editableDescription = "";

    // 新建歌单弹窗状态
    [ObservableProperty]
    private bool _isCreateDialogOpen;

    [ObservableProperty]
    private string _newCollectionName = "";

    [ObservableProperty]
    private string _newCollectionDescription = "";

    // 删除警告弹窗状态
    [ObservableProperty]
    private bool _isDeleteDialogOpen;

    [ObservableProperty]
    private CollectionItem? _pendingDeleteCollection;

    // 添加歌曲浮层状态
    [ObservableProperty]
    private bool _isAddSongsOpen;

    [ObservableProperty]
    private string _pickerSearchQuery = "";

    private bool _isLoadingDescription;

    public CollectionsViewModel()
    {
        _library.LibraryUpdated += OnLibraryUpdated;
        _library.FavoritesChanged += OnFavoritesChanged;
    }

    private void OnLibraryUpdated()
    {
        _collectionService.RefreshAllMeta();
        if (SelectedCollection is not null) LoadCollectionSongs();
        if (IsAddSongsOpen) RefreshPickerCandidates();
    }

    private void OnFavoritesChanged()
    {
        _collectionService.RefreshCollectionMeta(_collectionService.Favorites);
        if (SelectedCollection is { IsFavorites: true }) LoadCollectionSongs();
    }

    // ================ 新建歌单 ================

    [RelayCommand]
    private void OpenCreateDialog()
    {
        NewCollectionName = "";
        NewCollectionDescription = "";
        IsCreateDialogOpen = true;
    }

    [RelayCommand]
    private void CancelCreate()
    {
        IsCreateDialogOpen = false;
    }

    [RelayCommand]
    private void ConfirmCreate()
    {
        if (string.IsNullOrWhiteSpace(NewCollectionName)) return;

        _collectionService.CreateCollection(NewCollectionName, NewCollectionDescription);
        IsCreateDialogOpen = false;
    }

    // ================ 删除歌单（带二次警告确认） ================

    public void RequestDelete(CollectionItem item)
    {
        if (item.IsFavorites) return;

        PendingDeleteCollection = item;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private void RequestDeleteCurrent()
    {
        if (SelectedCollection is not null)
        {
            RequestDelete(SelectedCollection);
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteDialogOpen = false;
        PendingDeleteCollection = null;
    }

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (PendingDeleteCollection is null or { IsFavorites: true }) return;

        var target = PendingDeleteCollection;
        _collectionService.DeleteCollection(target);

        if (SelectedCollection == target)
        {
            SelectedCollection = null;
            IsAddSongsOpen = false;
        }

        IsDeleteDialogOpen = false;
        PendingDeleteCollection = null;
    }

    // ================ 进入 / 返回歌单详情 ================

    public void OpenCollection(CollectionItem item)
    {
        SelectedCollection = item;

        _isLoadingDescription = true;
        EditableDescription = item.Description;
        _isLoadingDescription = false;

        LoadCollectionSongs();
    }

    [RelayCommand]
    private void BackToCollections()
    {
        IsAddSongsOpen = false;
        SelectedCollection = null;
    }

    // 描述即时编辑并自动保存
    partial void OnEditableDescriptionChanged(string value)
    {
        if (_isLoadingDescription || SelectedCollection is null) return;
        _collectionService.UpdateDescription(SelectedCollection, value);
    }

    private void LoadCollectionSongs()
    {
        CollectionSongs.Clear();
        if (SelectedCollection is null) return;

        var songs = _collectionService.GetSongsForCollection(SelectedCollection);
        int idx = 1;
        foreach (var song in songs)
        {
            song.DisplayIndex = idx++;
            CollectionSongs.Add(song);
        }

        IsSelectedCollectionEmpty = CollectionSongs.Count == 0;
    }

    // ================ 添加 / 移除歌曲 ================

    public void RemoveSong(SongItem song)
    {
        if (SelectedCollection is null) return;
        if (_collectionService.RemoveSong(SelectedCollection, song))
        {
            LoadCollectionSongs();
        }
    }

    [RelayCommand]
    private void OpenAddSongs()
    {
        if (SelectedCollection is null or { IsFavorites: true }) return;
        PickerSearchQuery = "";
        RefreshPickerCandidates();
        IsAddSongsOpen = true;
    }

    [RelayCommand]
    private void CloseAddSongs()
    {
        IsAddSongsOpen = false;
    }

    partial void OnPickerSearchQueryChanged(string value)
    {
        if (IsAddSongsOpen)
        {
            RefreshPickerCandidates();
        }
    }

    private void RefreshPickerCandidates()
    {
        PickerCandidates.Clear();
        if (SelectedCollection is null) return;

        var existingPaths = SelectedCollection.SongFilePaths
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var query = PickerSearchQuery?.Trim() ?? "";
        var matches = string.IsNullOrEmpty(query)
            ? _library.VisibleSongs
            : _library.VisibleSongs.Where(s =>
                s.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.Artist.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.Album.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var song in matches)
        {
            PickerCandidates.Add(new SongPickerItem(song, existingPaths.Contains(song.FilePath)));
        }
    }

    public void ToggleCandidateSong(SongPickerItem candidate)
    {
        if (SelectedCollection is null or { IsFavorites: true }) return;

        if (candidate.IsInCollection)
        {
            _collectionService.RemoveSong(SelectedCollection, candidate.Song);
            candidate.IsInCollection = false;
        }
        else
        {
            _collectionService.AddSong(SelectedCollection, candidate.Song);
            candidate.IsInCollection = true;
        }

        LoadCollectionSongs();
    }
}
