using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fonster.Services;

public partial class CollectionItem : ObservableObject
{
    public string Id { get; set; } = "";

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDescription))]
    private string _description = "";

    public List<string> SongFilePaths { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [JsonIgnore]
    public bool IsFavorites { get; init; }

    [JsonIgnore]
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    [JsonIgnore]
    [ObservableProperty]
    private int _songCount;

    [JsonIgnore]
    [ObservableProperty]
    private Bitmap? _cover;

    [JsonIgnore]
    public bool HasCover => Cover is not null;

    [JsonIgnore]
    public bool ShowIndex => !IsFavorites && !HasCover;

    [JsonIgnore]
    [ObservableProperty]
    private string _indexText = "01";

    partial void OnCoverChanged(Bitmap? value)
    {
        OnPropertyChanged(nameof(HasCover));
        OnPropertyChanged(nameof(ShowIndex));
    }
}

public class CollectionService
{
    public static CollectionService Instance { get; } = new();

    private readonly string _storageDir;
    private readonly string _filePath;

    private readonly ObservableCollection<CollectionItem> _collections;

    public CollectionItem Favorites { get; } = new() { IsFavorites = true };
    public ReadOnlyObservableCollection<CollectionItem> Collections { get; }

    private CollectionService()
    {
        _collections = [Favorites];
        Collections = new ReadOnlyObservableCollection<CollectionItem>(_collections);
        _storageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Fonster",
            "Library");
        _filePath = Path.Combine(_storageDir, "collections.json");
    }

    public void Initialize()
    {
        Directory.CreateDirectory(_storageDir);
        RefreshCollectionMeta(Favorites);
        if (!File.Exists(_filePath)) return;

        try
        {
            var json = File.ReadAllText(_filePath);
            var items = JsonSerializer.Deserialize<List<CollectionItem>>(json);
            if (items is null) return;

            _collections.Clear();
            _collections.Add(Favorites);
            foreach (var item in items)
            {
                RefreshCollectionMeta(item);
                _collections.Add(item);
            }

            ReindexCollections();
        }
        catch
        {
            // 文件损坏时静默忽略
        }
    }

    public CollectionItem CreateCollection(string name, string description)
    {
        var item = new CollectionItem
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = name.Trim(),
            Description = description?.Trim() ?? "",
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };

        _collections.Insert(1, item);
        ReindexCollections();
        Save();
        return item;
    }

    public void DeleteCollection(CollectionItem item)
    {
        if (item.IsFavorites || !_collections.Remove(item)) return;
        ReindexCollections();
        Save();
    }

    public void UpdateDescription(CollectionItem item, string description)
    {
        if (item.IsFavorites) return;
        item.Description = description?.Trim() ?? "";
        item.UpdatedAt = DateTime.Now;
        Save();
    }

    public bool AddSong(CollectionItem collection, SongItem song)
    {
        if (collection.IsFavorites ||
            collection.SongFilePaths.Any(p => string.Equals(p, song.FilePath, StringComparison.OrdinalIgnoreCase)))
            return false;

        collection.SongFilePaths.Add(song.FilePath);
        collection.UpdatedAt = DateTime.Now;
        RefreshCollectionMeta(collection);
        Save();
        return true;
    }

    public bool RemoveSong(CollectionItem collection, SongItem song)
    {
        if (collection.IsFavorites) return false;

        int removed = collection.SongFilePaths.RemoveAll(p =>
            string.Equals(p, song.FilePath, StringComparison.OrdinalIgnoreCase));

        if (removed == 0) return false;

        collection.UpdatedAt = DateTime.Now;
        RefreshCollectionMeta(collection);
        Save();
        return true;
    }

    public List<SongItem> GetSongsForCollection(CollectionItem collection)
    {
        var visibleSongs = MusicLibraryService.Instance.VisibleSongs;
        if (collection.IsFavorites)
        {
            return visibleSongs.Where(song => song.IsFavorite)
                .DistinctBy(song => song.FilePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        var libraryMap = visibleSongs
            .GroupBy(s => s.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var result = new List<SongItem>();
        foreach (var path in collection.SongFilePaths)
        {
            if (libraryMap.TryGetValue(path, out var song))
            {
                result.Add(song);
            }
        }

        return result;
    }

    public void RefreshAllMeta()
    {
        foreach (var col in Collections)
        {
            RefreshCollectionMeta(col);
        }
    }

    public void RefreshCollectionMeta(CollectionItem collection)
    {
        var songs = GetSongsForCollection(collection);
        collection.SongCount = songs.Count;
        if (collection.IsFavorites) return;

        var coverPath = songs
            .Select(s => s.CoverPath)
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));

        if (!string.IsNullOrEmpty(coverPath))
        {
            try
            {
                using var stream = File.OpenRead(coverPath);
                collection.Cover = Bitmap.DecodeToWidth(stream, 200);
            }
            catch
            {
                collection.Cover = null;
            }
        }
        else
        {
            collection.Cover = null;
        }
    }

    private void ReindexCollections()
    {
        for (int i = 1; i < _collections.Count; i++)
        {
            _collections[i].IndexText = i.ToString("D2");
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(_storageDir);
            var json = JsonSerializer.Serialize(_collections.Skip(1), new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // 忽略写入异常
        }
    }
}
