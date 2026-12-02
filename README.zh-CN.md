# Fonster

[English](README.md)

Fonster 是一款北欧风格的 Windows 桌面音乐播放器。它将本地音乐文件夹扫描成可搜索的曲库，在简洁的界面里提供专辑浏览、同步歌词和播放队列管理。

## 界面风格

浅色主题将壁纸融入柔和的海雾。开启封面动态色彩后，夜间模式会把当前专辑封面的色彩融入极光。播放区提供悬浮卡片、带分隔线的无界分栏，以及同时隐藏播放区竖线和导航栏下方横线的完全无界模式。

## 功能

- **本地曲库** — 添加或重新扫描音乐文件夹，按单曲、歌手或专辑浏览，也可以按歌名、歌手或专辑搜索。曲库可索引 FLAC、MP3、WAV、M4A、AAC、Ogg、Opus、WMA、AIFF 和 APE 等格式。
- **歌单与喜欢的歌曲** — 可以新建歌单。点亮歌曲的爱心后，它会自动出现在置顶的内置歌单「喜欢的歌曲」中。
- **隐藏曲目** — 右键歌曲并选择「加入隐藏」，之后可以在「设置 → 曲库 → 隐藏曲目列表」中恢复。隐藏操作会保留磁盘上的音频文件。
- **播放控制** — 支持队列管理、顺序和随机播放、单曲和列表循环，以及十段均衡器。
- **歌词和音频可视化** — 沉浸式界面显示专辑封面、同步歌词，并可在波形和 FFT 频谱之间切换。Fonster 可读取同名 `.lrc` 文件或音频标签中的带时间戳歌词，也支持在 Windows 任务栏显示歌词。
- **界面语言** — 支持简体中文和英文。
- **系统托盘控制栏** — 你要在windows的设置里把它移动到折叠区外面： 设置 → 个性化 → 任务栏 → 其他系统托盘图标
## 从源码运行

使用 Windows x64 和 x64 版 .NET 8 SDK。在仓库根目录运行以下命令。

~~~powershell
dotnet run --project .\Fonster\Fonster.csproj --configuration Release
~~~

启动后进入「文件夹 → 添加文件夹」，选择存放音乐的目录。Fonster 也会扫描其中的子目录。

## 主要依赖

- **Avalonia UI 12.1.6** 负责桌面界面。Fonster 使用 Avalonia XAML（`.axaml`）、Fluent 控件和主题资源来定义视图和明暗样式。 [Avalonia 官方文档](https://docs.avaloniaui.net/docs/get-started/)
- **libmpv-2** 是原生播放引擎。Fonster 通过 C# 调用 libmpv 的 C API，实现音频解码和播放、进度跳转及均衡器滤镜。Windows 构建会把随项目提供的 `libmpv-2.dll` 复制到输出目录的 `Libs` 文件夹。移动构建产物时，请将该文件夹与可执行文件一起移动。 [libmpv 官方文档](https://github.com/mpv-player/mpv/blob/master/DOCS/man/libmpv.rst) · [随附库的许可声明](Fonster/Libs)

如有问题或想反馈错误，请联系 [rsun3506@gmail.com](mailto:rsun3506@gmail.com)。

## 展示

<img width="1410" height="792" alt="image" src="https://github.com/user-attachments/assets/b17d05bf-0aaf-4134-b469-4bb410930f73" />
<img width="1200" height="743" alt="Screenshot 2026-12-01 044902" src="https://github.com/user-attachments/assets/7fa724cd-3ac0-4bff-9a4f-e1fa665a255f" />
<img width="487" height="534" alt="Screenshot 2026-12-01 044947" src="https://github.com/user-attachments/assets/f6496fa5-3dbf-45bf-9014-61374a61fb27" />

<img width="1157" height="744" alt="Screenshot 2026-12-01 044914" src="https://github.com/user-attachments/assets/83a45375-d54a-47f3-923a-86bc3a678d18" />
<img width="1195" height="771" alt="image" src="https://github.com/user-attachments/assets/3e46f888-d273-45a6-8b58-4dd225c701c1" />
