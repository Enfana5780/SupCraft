# SupCraft 桌面版 1.0.0

Windows 请在 64 位系统上解压整个目录后启动 SupCraft.exe，保留 tools 文件夹。需要 .NET Framework 4.8。只有兼容路线另需 32 位 AviSynth+。Mac 适用 Apple Silicon 和 macOS 15 以上，采用本机临时签名，未经 Apple 公证。

右上角的 GitHub 图标在系统浏览器中打开 [SupCraft 仓库](https://github.com/Enfana5780/SupCraft)，旁边的月亮或太阳按钮切换深浅色主题。

## Windows 字幕转换

兼容核心会把提交给 AviSynth 的临时 ASS 统一写成带 BOM 的 UTF-8，避免 VSFilter 误读中文。原文件保持不变。

现代核心默认开启「密集特效逐帧加速」。只有 720p 或 1080p 的 SDR 字幕检测到连续高频画面时才使用并行编码，保留每次画面变化，生成的 SUP 可能更大。此模式面向软件播放和 MKV 封装。制作蓝光光盘请取消勾选，使用 SUPer。普通字幕、HDR、GPU 模式和不支持的输入仍走 SUPer。

## 三个工作区

- **转换工作台** 支持 SUP、BDN 或两者同时输出。留空输出目录时保存到每个 ASS 旁边。保留方括号、中文标点、连续空格等合法字符。遇到同名结果自动加序号。超长名称会截短，非法字符会替换。旧文件保持原名。
- **SUP 预览** 默认使用工作台输出目录，留空时优先取首个 ASS 所在目录。也可以直接打开 SUP。每页显示 20 条时间码和字幕位图，支持跳行及点击放大。大文件按需读取图像，保护上限为 3 万条、累计 512 MiB 压缩图像数据。
- **MKV 封装** 选定视频和 SUP 目录后扫描。请核对配对清单，可手动选字幕。默认语言为简体中文（zh-Hans），可选其他语言或输入 BCP 47 标签。原有字幕轨保留并取消默认标志，新增 PGS 为默认、非强制。封装无需重新编码视频。

默认另存到输出父目录的「已封装」文件夹。勾选覆盖后请逐个核对确认框的路径。**覆盖后，原文件无法恢复。** 封装需要能容纳成品的临时空间。取消不会撤销已经完成的文件。

## 本地构建

Windows 使用 build.ps1 和 package.ps1。设置环境变量 SUPCRAFT_MKV_DIR 指向含 mkvmerge.exe 及许可材料的目录。跨平台构建需 .NET SDK、Python 和 .NET Framework 4.8 引用程序集。

```sh
python3 desktop-build-win.py --refs /path/to/.NETFramework/v4.8 --output /path/to/new-output --suffix win
```

Mac 上请按 [本机构建说明](../macos/README.md#从源码构建) 准备可选的 MKVToolNix 组件，再运行 python3.11 macos/build_macos.py 生成 DMG。以下命令仅用于复用已验证的旧应用资源，输出目录须为空。

```sh
dotnet publish macos/SupCraft.Mac -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -p:DebugType=embedded -o /path/to/publish
python3 macos/repack_macos.py --base /path/to/old/SupCraft.app --publish /path/to/publish --output /path/to/new --mkv-dir /path/to/mkvtoolnix
python3 macos/verify_bundle.py /path/to/new/SupCraft.app
dotnet run --project desktop/MediaChecks -c Release -- /path/to/seven.sup /path/to/demo.mkv /path/to/demo.sup /path/to/mkvmerge
```

测试使用七条字幕样本、带一条 SRT 及附件和章节的 MKV、单条 SUP。封装测试只处理临时副本。Windows 本机回归入口为 tests/run-checks.ps1。

## 测试包材料

| 上游包 | SHA-256 |
| --- | --- |
| [SupCraft Mac 0.8.0](https://github.com/Enfana5780/SupCraft/releases/download/v0.8/SupCraft-macOS-0.8.0-arm64.dmg) | a48632458f461cfd2bc29cad63ada6f4170e72b8b80afceb98eb3a8ce0ef5e3b |
| [MKVToolNix Mac arm64](https://mkvtoolnix.download/macos/releases/104.0/MKVToolNix-104.0-1-arm64.dmg) | ce35092310e8f51a0cc0a1b5ba52fe2ca8fea8af4a8c0e4cf9f07bb70ecd3bd5 |
| [MKVToolNix Windows x64](https://mkvtoolnix.download/windows/releases/104.0/mkvtoolnix-64-bit-104.0.7z) | 4d14b615819d2e106893d68114e45f7bbe8092dcb4c7c3599a0c0a52313321a9 |

桌面打包脚本生成的源码快照含桌面项目、构建脚本和 third_party 预编译组件。飞牛工程保存在仓库的 fnos 目录。历史二进制、[MKVToolNix 源码](https://mkvtoolnix.download/sources/) 和 Qt 等依赖的完整对应源码与构建材料尚需在公开分发前补齐核对。详见 THIRD-PARTY-NOTICES.md 和 legal/SOURCES.md。
