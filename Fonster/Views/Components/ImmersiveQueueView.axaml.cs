using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fonster.Services;
using Fonster.ViewModels.Components;

namespace Fonster.Views.Components;

public partial class ImmersiveQueueView : UserControl
{
    public ImmersiveQueueView()
    {
        InitializeComponent();
    }

    private void OnQueueItemPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (sender is Border { Tag: SongItem song } && DataContext is ImmersiveViewModel vm)
        {
            vm.PlayQueueItem(song);
        }
    }

    private void OnRemoveQueueItemClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { Tag: SongItem song } && DataContext is ImmersiveViewModel vm)
        {
            vm.RemoveQueueItem(song);
        }
    }
}