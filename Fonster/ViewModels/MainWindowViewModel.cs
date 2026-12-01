using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Services;
using Fonster.ViewModels.Components;
using Fonster.ViewModels.Pages;

namespace Fonster.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly SongsViewModel _songsPage = new();
    private readonly ArtistsViewModel _artistsPage = new();
    private readonly CollectionsViewModel _collectionsPage = new();
    private readonly AlbumsViewModel _albumsPage = new();
    private readonly FoldersViewModel _foldersPage = new();

    [ObservableProperty]
    private ViewModelBase _currentPage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingContent))]
    private bool _isSettingOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EqualizerContent))]
    private bool _isEqualizerOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ImmersiveContent))]
    private bool _isImmersiveOpen;

    public PlayingCardViewModel PlayingCard { get; } = new();
    public SettingViewModel Setting { get; }
    public EqualizerViewModel Equalizer { get; }
    public ImmersiveViewModel Immersive { get; }
    public SettingViewModel? SettingContent => IsSettingOpen ? Setting : null;
    public EqualizerViewModel? EqualizerContent => IsEqualizerOpen ? Equalizer : null;
    public ImmersiveViewModel? ImmersiveContent => IsImmersiveOpen ? Immersive : null;
    public WallpaperService Wallpaper => WallpaperService.Instance;

    public MainWindowViewModel()
    {
        _currentPage = _songsPage;
        Setting = new SettingViewModel(() => IsSettingOpen = false);
        Equalizer = new EqualizerViewModel(() => IsEqualizerOpen = false);

        Immersive = new ImmersiveViewModel(CloseImmersive, Setting);
    }
    [RelayCommand]
    private void Navigate(string pageName)
    {
        if (CurrentPage == _artistsPage && pageName != "Artists") _artistsPage.OnDeactivated();
        if (CurrentPage == _albumsPage && pageName != "Albums") _albumsPage.OnDeactivated();

        if (pageName == "Artists")
        {
            _artistsPage.BackToArtistsCommand.Execute(null);
            _artistsPage.OnActivated();
        }
        else if (pageName == "Albums")
        {
            _albumsPage.BackToAlbumsCommand.Execute(null);
            _albumsPage.OnActivated();
        }

        CurrentPage = pageName switch
        {
            "Songs" => _songsPage,
            "Artists" => _artistsPage,
            "Collections" => _collectionsPage,
            "Albums" => _albumsPage,
            "Folders" => _foldersPage,
            _ => _songsPage
        };
    }

    [RelayCommand]
    private void PlayPageSequential()
    {
        if (CurrentPage is IPlayableContext context)
        {
            PlaybackService.Instance.PlayQueue(context.GetPlayableSongs(), shuffle: false);
        }
    }

    [RelayCommand]
    private void PlayPageShuffle()
    {
        if (CurrentPage is IPlayableContext context)
        {
            PlaybackService.Instance.PlayQueue(context.GetPlayableSongs(), shuffle: true);
        }
    }




    [RelayCommand]
    private void OpenImmersive()
    {
        WallpaperService.Instance.LoadImmersiveWallpaper();
        PlaybackService.Instance.SetImmersiveHighResCover(true);
        IsImmersiveOpen = true;
    }

    [RelayCommand]
    private void CloseImmersive()
    {
        IsImmersiveOpen = false;
        WallpaperService.Instance.ReleaseImmersiveWallpaper();
        PlaybackService.Instance.SetImmersiveHighResCover(false);
    }
    [RelayCommand]
    private void OpenSetting() => IsSettingOpen = true;

    [RelayCommand]
    private void CloseSetting() => IsSettingOpen = false;

    [RelayCommand]
    private void OpenEqualizer() => IsEqualizerOpen = true;
}
