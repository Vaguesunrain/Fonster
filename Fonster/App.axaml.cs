using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Fonster.Services;
using Fonster.Updates;
using Fonster.ViewModels;
using Fonster.Views;
using System;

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
            var viewModel = new MainWindowViewModel();
            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel,
            };
            desktop.MainWindow.Opened += (_, _) =>
            {
                TrayService.Instance.Initialize();
                if (Array.IndexOf(desktop.Args ?? [], UpdateLayout.ConfirmArgument) >= 0)
                    UpdateService.ConfirmStartup();
                else if (Array.IndexOf(desktop.Args ?? [], UpdateLayout.FailedArgument) < 0)
                    _ = viewModel.Setting.CheckForUpdatesCommand.ExecuteAsync(null);
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
