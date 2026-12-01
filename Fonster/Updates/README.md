# 发布支持组件更新的 Fonster

在 Windows x64 上安装 .NET 8 SDK 和 PowerShell 7。从包含 `Fonster.csproj` 的目录运行以下命令。

```powershell
pwsh -File ./Updates/Publish-Release.ps1 -Version 0.2.0
```

也可以传入 `-PublishDirectory`，使用从 Visual Studio 发布到全新目录的 Windows x64 单文件产物。发布目录应包含 `Fonster.exe` 以及 `Libs/libmpv-2.dll`。

将 `bin/Releases/0.2.0` 中的四个文件一起上传到 GitHub Release，标签必须是 `v0.2.0`。完成上传后再发布，并将正式版本设为最新版本。每次发布使用新的版本号。

| 文件 | 用途 |
| --- | --- |
| `Fonster-win-x64.zip` | 首次安装和更新回退。用户解压后运行顶层的 `Fonster.exe`。 |
| `Fonster-app-win-x64.zip` | 应用和随应用发布的文件。 |
| `Fonster-libmpv-win-x64.zip` | 播放引擎和随附许可文件。 |
| `update.json` | 发布版本和三份 ZIP 的 SHA-256，供设置中的更新功能读取。 |

已有的便携版需手动解压一次完整包，建议放在有写权限的独立目录。新版本沿用 `%LOCALAPPDATA%\Fonster` 下的曲库、歌单、收藏和设置。若新版启动失败，启动器会打开上一版，并将原因记录到便携目录中的 `fonster-update.log`。
