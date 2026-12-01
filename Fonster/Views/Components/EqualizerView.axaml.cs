using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Fonster.Views.Components;

public partial class EqualizerView : UserControl
{
    public EqualizerView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        CloseButton.Focus();
    }
}
