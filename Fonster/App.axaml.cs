using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Fonster.Services;
using Fonster.ViewModels;
using Fonster.Views;

namespace Fonster;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        #if WINDOWS
                TaskbarLyricsService.Instance.Initialize();
        #endif
        LanguageService.Instance.Initialize("zh-CN");
        WallpaperService.Instance.Initialize();
        MusicLibraryService.Instance.Initialize();
        CollectionService.Instance.Initialize(); // 新增：启动时加载歌单索引
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainWindowViewModel(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}