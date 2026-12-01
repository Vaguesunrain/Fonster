using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Fonster.Services;
using Fonster.ViewModels.Pages;

namespace Fonster.Views.Pages;

public partial class FoldersView : UserControl
{
    public FoldersView()
    {
        InitializeComponent();
    }

    private async void OnAddFolderClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || DataContext is not FoldersViewModel vm) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择音乐文件夹",
            AllowMultiple = true
        });

        foreach (var folder in folders)
        {
            var localPath = folder.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
            {
                await vm.AddFolderAsync(localPath);
            }
        }
    }

    private async void OnRescanFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FolderItem item } && DataContext is FoldersViewModel vm)
        {
            await vm.RescanFolderAsync(item);
        }
    }

    private void OnRemoveFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FolderItem item } && DataContext is FoldersViewModel vm)
        {
            vm.RemoveFolder(item);
        }
    }
}