using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Fonster.Services;

public partial class FolderItem : ObservableObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public DateTime AddedAt { get; set; }

    [ObservableProperty]
    private int _songCount;
}

public partial class SongItem : ObservableObject
{
    public string Id { get; set; } = "";
    public string FolderId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "Unknown Artist";
    public string Album { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Extension { get; set; } = "";
    public string CoverPath { get; set; } = "";

    public double DurationSeconds { get; set; }
    public int SampleRate { get; set; }
    public int BitsPerSample { get; set; }
    public int Bitrate { get; set; }
    public long FileSize { get; set; }
    public long LastWriteTicks { get; set; }

    [ObservableProperty]
    private bool _isFavorite;

    [JsonIgnore]
    public int DisplayIndex { get; set; }

    [JsonIgnore]
    public string IndexText => DisplayIndex.ToString("D2");

    [JsonIgnore]
    public string DurationText
    {
        get
        {
            if (DurationSeconds <= 0) return "--:--";
            var ts = TimeSpan.FromSeconds(DurationSeconds);
            return ts.TotalHours >= 1
                ? ts.ToString(@"h\:mm\:ss")
                : ts.ToString(@"mm\:ss");
        }
    }

    [JsonIgnore]
    public bool IsLossless => Extension is "FLAC" or "WAV" or "ALAC" or "AIFF" or "APE" or "DSF";

    [JsonIgnore]
    public string QualityBadge
    {
        get
        {
            if (IsLossless) return "SQ";
            if (Bitrate >= 256) return "HQ";
            return "";
        }
    }

    [JsonIgnore]
    public bool HasQualityBadge => !string.IsNullOrEmpty(QualityBadge);

    [JsonIgnore]
    public string SampleRateText
    {
        get
        {
            if (SampleRate <= 0) return "";
            double khz = SampleRate / 1000.0;
            string khzStr = (SampleRate % 1000 == 0) ? $"{khz:0}" : $"{khz:0.#}";
            return BitsPerSample > 0
                ? $"{BitsPerSample}bit / {khzStr}kHz"
                : $"{khzStr} kHz";
        }
    }
}

internal class LibraryIndexData
{
    public List<FolderItem> Folders { get; set; } = [];
    public List<SongItem> Songs { get; set; } = [];
}

public sealed record HiddenSongItem(string FilePath, string Title, string Artist, string Album);

public partial class MusicLibraryService : ObservableObject
{
    public static MusicLibraryService Instance { get; } = new();

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".aiff", ".ape"
    };

    private readonly string _storageDir;
    private readonly string _coversDir;
    private readonly string _indexFilePath;
    private readonly string _hiddenSongsFilePath;
    private readonly ConcurrentDictionary<string, object> _coverLocks = new();
    private readonly ObservableCollection<HiddenSongItem> _hiddenSongs = [];
    private readonly HashSet<string> _hiddenSongPaths = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<FolderItem> Folders { get; } = [];
    public List<SongItem> Songs { get; } = [];
    public IEnumerable<SongItem> VisibleSongs => Songs.Where(song => !_hiddenSongPaths.Contains(song.FilePath));
    public ReadOnlyObservableCollection<HiddenSongItem> HiddenSongs { get; }
    public event Action<string>? SongHidden;
    public event Action? FavoritesChanged;

    /// <summary>
    /// 批量扫描/更新完成后统一触发一次（避免逐条触发导致几百次重复解码）
    /// </summary>
    public event Action? LibraryUpdated;

    [ObservableProperty]
    private bool _isScanning;

    private MusicLibraryService()
    {
        _storageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Fonster",
            "Library");
        _coversDir = Path.Combine(_storageDir, "Covers");
        _indexFilePath = Path.Combine(_storageDir, "index.json");
        _hiddenSongsFilePath = Path.Combine(_storageDir, "hidden-songs.json");
        HiddenSongs = new ReadOnlyObservableCollection<HiddenSongItem>(_hiddenSongs);
    }

    public void Initialize()
    {
        Directory.CreateDirectory(_storageDir);
        LoadHiddenSongs();
        if (!File.Exists(_indexFilePath)) return;

        try
        {
            var json = File.ReadAllText(_indexFilePath);
            var data = JsonSerializer.Deserialize<LibraryIndexData>(json);
            if (data is null) return;

            Folders.Clear();
            foreach (var folder in data.Folders)
                Folders.Add(folder);

            Songs.Clear();
            int idx = 1;
            foreach (var song in data.Songs)
            {
                song.DisplayIndex = idx++;
                Songs.Add(song);
            }

            LibraryUpdated?.Invoke();
            _ = ExtractThumbnailsInBackgroundAsync(Songs.ToList());
        }
        catch { }
    }

    public bool TryHideSong(SongItem song)
    {
        if (_hiddenSongPaths.Contains(song.FilePath)) return true;

        var hiddenSong = new HiddenSongItem(song.FilePath, song.Title, song.Artist, song.Album);
        if (!TrySaveHiddenSongs(_hiddenSongs.Append(hiddenSong))) return false;

        _hiddenSongPaths.Add(hiddenSong.FilePath);
        _hiddenSongs.Add(hiddenSong);
        SongHidden?.Invoke(hiddenSong.FilePath);
        LibraryUpdated?.Invoke();
        return true;
    }

    public bool IsSongFavorite(SongItem song)
    {
        return Songs.Where(item => string.Equals(item.FilePath, song.FilePath, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.IsFavorite)
            .DefaultIfEmpty(song.IsFavorite)
            .Any(isFavorite => isFavorite);
    }

    public void SetSongFavorite(SongItem song, bool isFavorite)
    {
        song.IsFavorite = isFavorite;
        foreach (var item in Songs)
        {
            if (string.Equals(item.FilePath, song.FilePath, StringComparison.OrdinalIgnoreCase))
                item.IsFavorite = isFavorite;
        }

        SaveIndex();
        FavoritesChanged?.Invoke();
    }

    public bool TryRestoreSong(HiddenSongItem song)
    {
        if (!_hiddenSongPaths.Contains(song.FilePath)) return true;
        if (!TrySaveHiddenSongs(_hiddenSongs.Where(item => item != song))) return false;

        _hiddenSongPaths.Remove(song.FilePath);
        _hiddenSongs.Remove(song);
        LibraryUpdated?.Invoke();
        return true;
    }

    private void LoadHiddenSongs()
    {
        try
        {
            if (!File.Exists(_hiddenSongsFilePath)) return;

            var songs = JsonSerializer.Deserialize<List<HiddenSongItem>>(File.ReadAllText(_hiddenSongsFilePath));
            if (songs is null) return;

            _hiddenSongPaths.Clear();
            _hiddenSongs.Clear();
            foreach (var song in songs)
            {
                if (song is not null && !string.IsNullOrWhiteSpace(song.FilePath) && _hiddenSongPaths.Add(song.FilePath))
                    _hiddenSongs.Add(song);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (JsonException) { }
    }

    private bool TrySaveHiddenSongs(IEnumerable<HiddenSongItem> songs)
    {
        var temporaryPath = _hiddenSongsFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(_storageDir);
            var json = JsonSerializer.Serialize(songs, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _hiddenSongsFilePath, overwrite: true);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public async Task AddFolderAndScanAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return;

        var existing = Folders.FirstOrDefault(f =>
            string.Equals(f.FolderPath, folderPath, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            await RescanFolderAsync(existing);
            return;
        }

        IsScanning = true;
        try
        {
            var folderId = Guid.NewGuid().ToString("N")[..8];
            var scannedSongs = await Task.Run(() => ScanDirectoryMetadataOnly(folderPath, folderId, existingMap: null));

            var folderName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(folderName)) folderName = folderPath;

            var folderItem = new FolderItem
            {
                Id = folderId,
                Name = folderName,
                FolderPath = folderPath,
                SongCount = scannedSongs.Count,
                AddedAt = DateTime.Now
            };

            Folders.Add(folderItem);
            Songs.AddRange(scannedSongs);
            ReindexSongs();
            SaveIndex();

            // 第一阶段完成：立刻通知 UI 显示全部文字列表
            LibraryUpdated?.Invoke();

            // 第二阶段：后台非阻塞生成 400px 封面缩略图
            _ = ExtractThumbnailsInBackgroundAsync(scannedSongs);
        }
        finally
        {
            IsScanning = false;
        }
    }

    public async Task RescanFolderAsync(FolderItem folder)
    {
        if (!Directory.Exists(folder.FolderPath)) return;

        IsScanning = true;
        try
        {
            var existingMap = Songs
                .Where(s => s.FolderId == folder.Id)
                .GroupBy(s => s.FilePath, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var scannedSongs = await Task.Run(() => ScanDirectoryMetadataOnly(folder.FolderPath, folder.Id, existingMap));

            foreach (var song in scannedSongs)
            {
                if (existingMap.TryGetValue(song.FilePath, out var previous))
                    song.IsFavorite = previous.IsFavorite;
            }

            Songs.RemoveAll(s => s.FolderId == folder.Id);
            Songs.AddRange(scannedSongs);
            folder.SongCount = scannedSongs.Count;
            ReindexSongs();
            SaveIndex();

            LibraryUpdated?.Invoke();
            _ = ExtractThumbnailsInBackgroundAsync(scannedSongs);
        }
        finally
        {
            IsScanning = false;
        }
    }

    public void RemoveFolder(FolderItem folder)
    {
        Folders.Remove(folder);
        Songs.RemoveAll(s => s.FolderId == folder.Id);
        ReindexSongs();
        SaveIndex();
        LibraryUpdated?.Invoke();
    }

    public void SaveIndex()
    {
        try
        {
            Directory.CreateDirectory(_storageDir);
            var data = new LibraryIndexData
            {
                Folders = Folders.ToList(),
                Songs = Songs.ToList()
            };
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_indexFilePath, json);
        }
        catch { }
    }

    private void ReindexSongs()
    {
        for (int i = 0; i < Songs.Count; i++)
            Songs[i].DisplayIndex = i + 1;
    }

    private List<SongItem> ScanDirectoryMetadataOnly(
        string rootPath,
        string folderId,
        Dictionary<string, SongItem>? existingMap)
    {
        var filePaths = new List<string>();
        var stack = new Stack<string>();
        stack.Push(rootPath);

        while (stack.Count > 0)
        {
            var currentDir = stack.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(currentDir))
                {
                    if (SupportedExtensions.Contains(Path.GetExtension(file)))
                        filePaths.Add(file);
                }

                foreach (var subDir in Directory.EnumerateDirectories(currentDir))
                    stack.Push(subDir);
            }
            catch { }
        }

        var bag = new ConcurrentBag<(int Order, SongItem Item)>();
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8)
        };

        Parallel.For(0, filePaths.Count, options, i =>
        {
            var item = ReadTextMetadataFast(filePaths[i], folderId, Path.GetExtension(filePaths[i]), existingMap);
            bag.Add((i, item));
        });

        return bag.OrderBy(x => x.Order).Select(x => x.Item).ToList();
    }

    private SongItem ReadTextMetadataFast(
        string filePath,
        string folderId,
        string ext,
        Dictionary<string, SongItem>? existingMap)
    {
        long fileSize = 0;
        long lastWriteTicks = 0;
        try
        {
            var info = new FileInfo(filePath);
            fileSize = info.Length;
            lastWriteTicks = info.LastWriteTimeUtc.Ticks;

            if (existingMap is not null
                && existingMap.TryGetValue(filePath, out var cached)
                && cached.FileSize == fileSize
                && cached.LastWriteTicks == lastWriteTicks
                && cached.DurationSeconds > 0)
            {
                return cached;
            }
        }
        catch { }

        var item = new SongItem
        {
            Id = Guid.NewGuid().ToString("N")[..10],
            FolderId = folderId,
            Title = Path.GetFileNameWithoutExtension(filePath),
            FilePath = filePath,
            Extension = ext.TrimStart('.').ToUpperInvariant(),
            FileSize = fileSize,
            LastWriteTicks = lastWriteTicks
        };

        try
        {
            // PictureLazy：第一阶段彻底跳过图片字节，只读文本标签与采样率
            using var tagFile = TagLib.File.Create(filePath, TagLib.ReadStyle.PictureLazy | TagLib.ReadStyle.Average);

            if (!string.IsNullOrWhiteSpace(tagFile.Tag.Title))
                item.Title = tagFile.Tag.Title.Trim();

            if (!string.IsNullOrWhiteSpace(tagFile.Tag.FirstPerformer))
                item.Artist = tagFile.Tag.FirstPerformer.Trim();

            if (!string.IsNullOrWhiteSpace(tagFile.Tag.Album))
                item.Album = tagFile.Tag.Album.Trim();

            item.DurationSeconds = tagFile.Properties.Duration.TotalSeconds;
            item.SampleRate = tagFile.Properties.AudioSampleRate;
            item.BitsPerSample = tagFile.Properties.BitsPerSample;
            item.Bitrate = tagFile.Properties.AudioBitrate;

            var coverFile = GetCoverCachePath(item.Artist, item.Album);
            if (File.Exists(coverFile))
                item.CoverPath = coverFile;
        }
        catch { }

        return item;
    }

    /// <summary>
    /// 第二阶段：后台生成 400px 缓存，并在 UI 线程回填路径、保存索引和刷新界面。
    /// </summary>
    private async Task ExtractThumbnailsInBackgroundAsync(List<SongItem> songs)
    {
        var availableCovers = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await Task.Run(() =>
        {
            Directory.CreateDirectory(_coversDir);

            // 同专辑只抽样第一首即可，避免重复读取
            var grouped = songs.GroupBy(s => GetCoverCachePath(s.Artist, s.Album));

            Parallel.ForEach(grouped, new ParallelOptions { MaxDegreeOfParallelism = 2 }, group =>
            {
                string coverFile = group.Key;
                var gate = _coverLocks.GetOrAdd(coverFile, _ => new object());

                lock (gate)
                {
                    if (!File.Exists(coverFile))
                    {
                        foreach (var song in group)
                        {
                            try
                            {
                                using var tagFile = TagLib.File.Create(song.FilePath, TagLib.ReadStyle.PictureLazy);
                                if (tagFile.Tag.Pictures is { Length: > 0 } pictures)
                                {
                                    using var ms = new MemoryStream(pictures[0].Data.Data);
                                    using var thumb = Bitmap.DecodeToWidth(ms, 400);
                                    SaveCover(thumb, coverFile);
                                    break;
                                }
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        try
                        {
                            if (new FileInfo(coverFile).Length > 150 * 1024)
                            {
                                using var src = File.OpenRead(coverFile);
                                using var thumb = Bitmap.DecodeToWidth(src, 400);
                                src.Dispose();
                                SaveCover(thumb, coverFile);
                            }
                        }
                        catch { }
                    }

                    if (File.Exists(coverFile))
                    {
                        foreach (var song in group)
                            availableCovers[song.FilePath] = coverFile;
                    }
                }
            });

        });

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            bool changed = false;
            foreach (var song in Songs)
            {
                if (availableCovers.TryGetValue(song.FilePath, out var coverFile)
                    && coverFile == GetCoverCachePath(song.Artist, song.Album)
                    && song.CoverPath != coverFile)
                {
                    song.CoverPath = coverFile;
                    changed = true;
                }
            }

            if (!changed) return;
            SaveIndex();
            LibraryUpdated?.Invoke();
        });
    }

    private static void SaveCover(Bitmap bitmap, string coverFile)
    {
        string temporaryFile = coverFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            bitmap.Save(temporaryFile, 85);
            File.Move(temporaryFile, coverFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryFile)) File.Delete(temporaryFile);
        }
    }

    private string GetCoverCachePath(string artist, string album)
    {
        var coverKey = !string.IsNullOrWhiteSpace(album) ? $"{artist}_{album}" : artist;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(coverKey)))[..12];
        return Path.Combine(_coversDir, $"{hash}.jpg");
    }
}
