# SupCraft macOS 0.9.2

适用于 macOS 15 及以上的 Apple Silicon Mac。构建版本取自 `macos/VERSION`。

右上角的 GitHub 图标在系统浏览器中打开 [SupCraft 仓库](https://github.com/Enfana5780/SupCraft)，旁边的月亮或太阳按钮切换深浅色主题。

## 三个工作区

- **转换工作台** 支持 SUP、BDN 或两者同时输出。留空输出目录时保存到每个 ASS 旁边。保留方括号、中文标点、连续空格等合法字符。遇到同名结果自动加序号。超长名称会截短，非法字符会替换。旧文件保持原名。
- **SUP 预览** 默认使用工作台输出目录，留空时优先取首个 ASS 所在目录。也可以直接打开 SUP。每页显示 20 条时间码和字幕位图，支持跳行及点击放大。大文件按需读取图像，保护上限为 3 万条、累计 512 MiB 压缩图像数据。
- **MKV 封装** 选定视频和 SUP 目录后扫描。请核对配对清单，可手动选字幕。默认语言为简体中文（zh-Hans），可选其他语言或输入 BCP 47 标签。原有字幕轨保留并取消默认标志，新增 PGS 为默认、非强制。封装无需重新编码视频。

默认另存到输出父目录的「已封装」文件夹。勾选覆盖后请逐个核对确认框的路径。**覆盖后，原文件无法恢复。** 封装需要能容纳成品的临时空间。取消不会撤销已经完成的文件。

## 本地构建


Mac 完整工具链构建见 macos/README.md。本地测试包使用已核对的 0.8.0 应用资源，替换主程序并加入 mkvmerge 及其 libs/libQt6Core.6.dylib。应用输出目录须为空。未打入封装工具时，可单独安装 MKVToolNix。

```sh
dotnet publish macos/SupCraft.Mac -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -p:DebugType=embedded -o /path/to/publish
python3 macos/repack_macos.py --base /path/to/old/SupCraft.app --publish /path/to/publish --output /path/to/new --mkv-dir /path/to/mkvtoolnix
python3 macos/verify_bundle.py /path/to/new/SupCraft.app
dotnet run --project desktop/MediaChecks -c Release -- /path/to/seven.sup /path/to/demo.mkv /path/to/demo.sup /path/to/mkvmerge
```

## 测试包材料

| 上游包 | SHA-256 |
| --- | --- |
| [SupCraft Mac 0.8.0](https://github.com/Enfana5780/SupCraft/releases/download/v0.8/SupCraft-macOS-0.8.0-arm64.dmg) | a48632458f461cfd2bc29cad63ada6f4170e72b8b80afceb98eb3a8ce0ef5e3b |
| [MKVToolNix Mac arm64](https://mkvtoolnix.download/macos/releases/104.0/MKVToolNix-104.0-1-arm64.dmg) | ce35092310e8f51a0cc0a1b5ba52fe2ca8fea8af4a8c0e4cf9f07bb70ecd3bd5 |

MKV 封装通过独立进程调用 MKVToolNix 的 mkvmerge 104.0（Moritz Bunkus 及贡献者，GPL v2 或更高版本）。测试包另含 Qt 6 Core。分发二进制前请核对各组件的许可和对应源码材料。
