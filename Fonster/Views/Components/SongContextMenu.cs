using Avalonia;
using Avalonia.Controls;
using Fonster.Services;

namespace Fonster.Views.Components;

public sealed class SongContextMenu : AvaloniaObject
{
    public static readonly AttachedProperty<SongItem?> SongProperty =
        AvaloniaProperty.RegisterAttached<SongContextMenu, Control, SongItem?>("Song");

    static SongContextMenu()
    {
        SongProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (GetSong(control) is null || control.ContextMenu is not null) return;

            var hideItem = new MenuItem();
            var menu = new ContextMenu();
            menu.Items.Add(hideItem);
            menu.Opening += (_, e) =>
            {
                e.Cancel = GetSong(control) is null;
                if (Application.Current is { } app &&
                    app.TryGetResource("Songs.Hide", app.ActualThemeVariant, out var header))
                {
                    hideItem.Header = header;
                }
            };
            hideItem.Click += (_, _) =>
            {
                if (GetSong(control) is { } song)
                    MusicLibraryService.Instance.TryHideSong(song);
            };
            control.ContextMenu = menu;
        });
    }

    public static SongItem? GetSong(Control control) => control.GetValue(SongProperty);

    public static void SetSong(Control control, SongItem? song) => control.SetValue(SongProperty, song);
}
