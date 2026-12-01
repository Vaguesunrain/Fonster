using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fonster.Services;
using Fonster.ViewModels.Pages;

namespace Fonster.Views.Pages;

public partial class CollectionsView : UserControl
{
    public CollectionsView()
    {
        InitializeComponent();
    }

    private void OnCollectionCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (sender is Border { Tag: CollectionItem item } && DataContext is CollectionsViewModel vm)
        {
            vm.OpenCollection(item);
        }
    }

    private void OnDeleteCollectionClick(object? sender, RoutedEventArgs e)
    {
        // 阻止事件冒泡，避免误触打开歌单
        e.Handled = true;
        if (sender is Button { Tag: CollectionItem item } && DataContext is CollectionsViewModel vm)
        {
            vm.RequestDelete(item);
        }
    }

    private void OnRemoveSongClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SongItem song } && DataContext is CollectionsViewModel vm)
        {
            vm.RemoveSong(song);
        }
    }

    private void OnToggleCandidateSongClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SongPickerItem candidate } && DataContext is CollectionsViewModel vm)
        {
            vm.ToggleCandidateSong(candidate);
        }
    }
}