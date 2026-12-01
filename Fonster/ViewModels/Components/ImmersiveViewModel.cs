using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Services;
using System;
using static Fonster.Services.PlaybackService;

namespace Fonster.ViewModels.Components;

public partial class ImmersiveViewModel : ViewModelBase
{
    private readonly Action _closeAction;

    public PlaybackService Player => PlaybackService.Instance;
    public WallpaperService Wallpaper => WallpaperService.Instance;
    public SettingViewModel Settings { get; }

    [ObservableProperty]
    private bool _isQueueOpen;

    public ImmersiveViewModel(Action closeAction, SettingViewModel settings)
    {
        _closeAction = closeAction;
        Settings = settings;
    }

    [RelayCommand] private void Close() => _closeAction.Invoke();
    [RelayCommand] private void TogglePlayPause() => Player.TogglePlayPause();
    [RelayCommand] private void Previous() => Player.Previous();
    [RelayCommand] private void Next() => Player.Next();
    [RelayCommand] private void CycleLoopMode() => Player.CycleLoopMode();
    [RelayCommand] private void ToggleShuffle() => Player.ToggleShuffle();
    [RelayCommand] private void ToggleFavorite() => Player.ToggleFavorite();
    [RelayCommand] private void ToggleQueue() => IsQueueOpen = !IsQueueOpen;
    [RelayCommand] private void CloseQueue() => IsQueueOpen = false;
    [RelayCommand] private void ClearQueue() => Player.ClearQueue();

    public void SeekToLyric(LyricLine line) => Player.Seek(line.Time);
    public void PlayQueueItem(SongItem song)
    {
        int idx = Player.Queue.IndexOf(song);
        if (idx >= 0) Player.PlayAtIndex(idx);
    }
    public void RemoveQueueItem(SongItem song) => Player.RemoveFromQueue(song);
    public void BeginSeek() => Player.BeginSeek();
    public void EndSeek(double seconds) => Player.EndSeek(seconds);
}
