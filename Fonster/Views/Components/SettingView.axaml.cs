using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Fonster.ViewModels.Components;

namespace Fonster.Views.Components;

public partial class SettingView : UserControl
{
    public SettingView()
    {
        InitializeComponent();
    }

    private async void OnOpenHiddenSongsClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
            await new HiddenSongsWindow().ShowDialog(owner);
    }

    private async void OnPickWallpaperClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择背景图片",
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll]
        });

        if (files.Count > 0 && DataContext is SettingViewModel vm)
        {
            await vm.ImportWallpaperAsync(files[0]);
        }
    }
}
