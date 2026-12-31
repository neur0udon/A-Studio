# A Studio

Windows x64 谱面编辑器。支持 3D 预览、音频对位、长键和 AIR 编辑、工程读写与谱面导出。

[下载最新版](https://github.com/neur0udon/A-Studio/releases/latest) · [使用说明](readme.txt) · [许可证](LICENSE)

## 首次使用

1. 在发布页的 Assets 中下载文件名以 `-Clean-win-x64.zip` 结尾的程序包。GitHub 自动生成的 Source code 压缩包用于编译。
2. 解压到本机可写的新目录。双击 `A Studio.exe`，选择已有的 `.astudio`，或取消选择后新建工程。
3. 建议把工程保存在程序目录外。每次启动手选文件，保存和自动保存会写回所选工程。

## 从程序内更新

从 R9.3.fix5 起，点顶栏「检查更新」，看到更高版本后点「下载并安装」。首次打开更新窗口默认读取本仓库最新正式版的 `latest.json`。无需登录，不随启动检查，不上传谱面或音乐。

程序校验 ZIP 和其中的文件，解压到旧版旁的新目录，复制键位、音量等偏好。保存并关闭旧版后，从「打开新版目录」找到新的 `A Studio.exe` 启动。已有同名目录不会被覆盖。只存在于旧版工作台里的稿件需要先按 F8 导出到程序目录外。

离线可选本地 ZIP，或指定同时包含清单与对应 ZIP 的共享目录。点「GitHub」可切回在线更新源。R9.3.fix4 及更早的版本需要先从发布页手动下载一次。

## 在 Windows 上构建

需要 x64 .NET 10 SDK 和 Python 3.11 或更高版本，构建测试使用 SDK 10.0.401 和 Python 3.13。无需安装第三方 Python 模块。在仓库根目录运行

```powershell
python -B .\build.py
```

首次构建从 NuGet 获取锁定的依赖和 .NET 10.0.12 运行库，逐个校验，下载缓存保存在 `.cache`。如有多个 SDK，可将进程环境变量 `DOTNET_EXE` 指向要使用的 dotnet.exe。构建脚本会在临时目录内先编译两个模型库，生成其校验值并注入编译副本，随后构建编辑器和根目录启动器。单独编译 Desk.csproj 不包含这些准备步骤。

构建完成会运行启动器自检并生成 `out/latest.json` 和配套纯净 ZIP。已有同名 ZIP 内容不同时会停下，请先移走原包，或为新版本更新版本号。打包仅收集程序、说明、许可和校验表。

## 目录与发布

- `src/Editor` 包含编辑器、渲染、音频、读写和更新界面。
- `src/Chuni.Core` 和 `src/Chuni.Browse` 包含谱面解析及工程模型。
- `src/Editor/Origins` 内的三个小型自制测试模板用于读取旧工程。
- `dependencies.json` 记录依赖来源、包内路径和校验值。

发布新版本时，保持项目版本、DeskIdentity 和说明一致。用对应源码提交创建正式 Release，先在草稿中上传同一次构建的 ZIP 与 `latest.json`，核对后发布为 Latest。不要上传运行过的工作目录。分支项目在自行发布前请更换 ManualUpdate935.cs 中的更新源、仓库 ID 及界面中的仓库标识。

## 许可

自有代码采用 [GPL-3.0-only](LICENSE)。分发修改版本时请遵循该许可，提供对应源码及构建脚本。第三方库和字体保留各自许可，见 [依赖声明](licenses/Packages.txt)、[字体许可](src/Editor/Desk/Fonts/OFL.txt) 及程序包内的 `Release/licenses`。

公开版使用程序绘制的矢量键面与合成按键音，不附带游戏资源、曲库和个人工程。
