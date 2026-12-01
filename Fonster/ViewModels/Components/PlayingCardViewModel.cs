using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Services;

namespace Fonster.ViewModels.Components;

public partial class PlayingCardViewModel : ViewModelBase
{
    public PlaybackService Player => PlaybackService.Instance;
    public WallpaperService Appearance => WallpaperService.Instance;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QueueContent))]
    private bool _isQueueOpen;

    public PlayingCardViewModel? QueueContent => IsQueueOpen ? this : null;

    [RelayCommand] private void TogglePlayPause() => Player.TogglePlayPause();
    [RelayCommand] private void Previous() => Player.Previous();
    [RelayCommand] private void Next() => Player.Next();
    [RelayCommand] private void CycleLoopMode() => Player.CycleLoopMode();
    [RelayCommand] private void ToggleShuffle() => Player.ToggleShuffle();
    [RelayCommand] private void ToggleFavorite() => Player.ToggleFavorite();
    [RelayCommand] private void ToggleQueue() => IsQueueOpen = !IsQueueOpen;
    [RelayCommand] private void CloseQueue() => IsQueueOpen = false;
    [RelayCommand] private void ClearQueue() => Player.ClearQueue();

    public void PlayQueueItem(SongItem song)
    {
        int idx = Player.Queue.IndexOf(song);
        if (idx >= 0) Player.PlayAtIndex(idx);
    }

    public void RemoveQueueItem(SongItem song) => Player.RemoveFromQueue(song);
    public void BeginSeek() => Player.BeginSeek();
    public void EndSeek(double seconds) => Player.EndSeek(seconds);
}
