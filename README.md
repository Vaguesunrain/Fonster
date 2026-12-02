# Fonster

[简体中文](README.zh-CN.md)

Fonster is a Nordic-inspired desktop music player for Windows. It scans your local music folders into a searchable library and gives you a quiet interface for browsing albums, following lyrics, and managing what plays next.

## Design

The light theme layers sea mist over your wallpaper. Aurora night mode brings out colors from the current album cover when dynamic cover colors are enabled. Choose a floating player card, a borderless layout with a divider, or a frameless layout that removes both the player divider and the line below the navigation.

## Features

- **Local music library** — Add and rescan folders, browse by song, artist, or album, and search by title, artist, or album. The library indexes formats including FLAC, MP3, WAV, M4A, AAC, Ogg, Opus, WMA, AIFF, and APE.
- **Playlists and liked songs** — Create your own playlists. Tracks marked with the heart appear automatically in the built-in **Liked songs** playlist, which stays at the top of the list.
- **Hidden tracks** — Right-click a track and choose **Hide track**. Restore it later from **Settings → Library → Hidden tracks**. Hiding a track leaves the audio file on disk.
- **Playback controls** — Manage the queue, play in order or shuffle, repeat a track or list, and shape the sound with a ten-band equalizer.
- **Lyrics and visualization** — Use immersive view for album art, synchronized lyrics, and a waveform or FFT spectrum. Fonster reads timed lyrics from a matching `.lrc` file or embedded tags and can display lyrics in the Windows taskbar.
- **Interface languages** — English and Simplified Chinese.
- **System Tray control bar** — You need to Turn them on in Settings → Personalization → Taskbar → Other system tray icons in windows system setting(v0.2.0 add)

## Run from source

Use Windows x64 and the x64 .NET 8 SDK. From the repository root, run the following command.

~~~powershell
dotnet run --project .\Fonster\Fonster.csproj --configuration Release
~~~

Open **Folders → Add folder** and select a directory containing your music. Fonster scans its subfolders as well.

## Dependencies

- **Avalonia UI 12.1.6** renders the desktop interface. Fonster uses Avalonia XAML (`.axaml`), Fluent controls, and theme resources to define its views and light and dark appearance. [Avalonia documentation](https://docs.avaloniaui.net/docs/get-started/)
- **libmpv-2** is the native playback engine. Fonster calls the libmpv C API from C# for audio decoding and playback, seeking, and equalizer filters. The Windows build copies the bundled `libmpv-2.dll` into the output's `Libs` folder. Keep that folder with the executable when moving a build. [libmpv documentation](https://github.com/mpv-player/mpv/blob/master/DOCS/man/libmpv.rst) · [Bundled library notices](Fonster/Libs)

For questions or bug reports, contact [rsun3506@gmail.com](mailto:rsun3506@gmail.com).

## Looking
<img width="1410" height="792" alt="image" src="https://github.com/user-attachments/assets/b17d05bf-0aaf-4134-b469-4bb410930f73" />
<img width="1200" height="743" alt="Screenshot 2026-12-01 044902" src="https://github.com/user-attachments/assets/7fa724cd-3ac0-4bff-9a4f-e1fa665a255f" />
<img width="487" height="534" alt="Screenshot 2026-12-01 044947" src="https://github.com/user-attachments/assets/f6496fa5-3dbf-45bf-9014-61374a61fb27" />

<img width="1157" height="744" alt="Screenshot 2026-12-01 044914" src="https://github.com/user-attachments/assets/83a45375-d54a-47f3-923a-86bc3a678d18" />
<img width="1195" height="771" alt="image" src="https://github.com/user-attachments/assets/3e46f888-d273-45a6-8b58-4dd225c701c1" />
