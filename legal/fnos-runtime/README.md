# fnOS 0.11.1 本地测试包的组件材料

本记录仅对应此次 x86_64 手动安装构建，用于定位现有材料和缺口。请勿将其他平台的审计记录套用于本包。新增的独立封装程序和运行库见 [mkvmerge 材料](../fnos-mkvtoolnix/README.md)。

| 内容 | 来源与可核对的材料 |
| --- | --- |
| SupCraft.Server、Core 和网页 | 工作区的 fnos/SupCraft.Server、macos/SupCraft.Core、fnos/web。项目许可见根目录 LICENSE。 |
| .NET、ASP.NET Core | 自包含 linux-x64 运行时 10.0.16。dotnet、aspnetcore 子目录保留对应 NuGet 运行时包的许可和第三方声明。 |
| SkiaSharp | 3.119.1。skiasharp 子目录的许可和通知取自 SkiaSharp.NativeAssets.Linux.NoDependencies。 |
| SQLite | Microsoft.Data.Sqlite 10.0.15（MIT）、SQLitePCLRaw 2.1.13（Apache-2.0），版本及依赖见 bin/SupCraft.Server.deps.json。 |
| 飞牛 Web SDK | 原工程内置 trim-web-app.js，随附的 @trimjs/web-app 元数据标为 0.7.0，未见明确的 license 字段。发布前向提供方核对适用的分发条件。 |
| Noto Sans CJK SC Regular | 字体同目录有 OFL.txt 及字体来源。 |
| ass2bdnxml、SUPer 和冻结的 Python 环境 | 沿用原工程 0.8.0 x86 测试包中的 Linux 原生程序。上游源码归档和固定提交见上级目录 upstream-sources、source-index.json。SUPer、brule、piliq 和 ScenariStream 的 dist-info 元数据中构建目录后缀与相应提交一致。 |
| 原生依赖 | libexpat、libgcc_s、libgomp、libimagequant、libstdc++ 和 zlib 来自旧包。其余新增库见上级目录 fnos-debian 的 Debian 12 软件包校验值和版权文本。 |

## 二进制指纹

以下为 SHA-256。旧包取自用户提供的工程压缩包。

- supcraft_0.8.0_x86.fpk — `694d6faad42a712fad568baa823d2130de41d8500b533abb32c2d2e8c2b31a8f`
- tools/ass2bdnxml — `09959c54d7fe6f2b06128cf352948aeed5a644c5fee568f06fa7e3b839edf8c2`
- tools/super/super-cli — `ea9e9a701c8b7159a8721f934e3621d59dc2a398dcdca61c7eaae9d427968c84`

## 源码范围

linux-adapter 保存本版 Linux 构建脚本、依赖清单和 0BSD Python 入口的快照。脚本描述了 SUPer 的任务配置读取和 GPU 回退改动，维护时以工作区的 fnos/tools 与 fnos/runtime 为准。快照中的相对路径按原项目布局解析。

此次没有从源码重编原生程序。已有的源码归档、许可清单和软件包校验值无法证明旧包内每个文件都与所列源码一一对应。尚需核对冻结的 Python 环境、OpenCV 所带的 FFmpeg 等间接依赖、旧包的系统库、字体和 SDK 的确切来源及分发条件，并按适用许可准备对应源码、补丁、构建材料和完整声明。此包未签名，仅供本地验证。
