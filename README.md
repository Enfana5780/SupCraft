# SupCraft v1.0.0

SupCraft 支持批量将 ASS 转换为 SUP、BDN XML + PNG 或两者同时输出，还可以逐条预览 SUP 并把字幕封装进 MKV。

## 下载与安装

| 平台 | 下载渠道 | 系统要求 |
| --- | --- | --- |
| [Windows](docs/DESKTOP.md) | [GitHub Releases · ZIP](https://github.com/Enfana5780/SupCraft/releases/latest) | 64 位系统和 .NET Framework 4.8。兼容模式另需 32 位 AviSynth+。 |
| [macOS](macos/README.md) | [GitHub Releases · DMG](https://github.com/Enfana5780/SupCraft/releases/latest) | Apple Silicon Mac，macOS 15 及以上。 |
| [飞牛 fnOS](fnos/README.md) | **请到飞牛商店下载** | x86_64，fnOS 1.2.0401 及以上，管理员账号。 |

在飞牛应用中心搜索 **SupCraft**，上架时间和可用版本以商店为准。GitHub Releases 仅提供 Windows 和 macOS 安装包。

## 飞牛版界面

![飞牛版转换工作台，左侧选择 ASS 字幕，右侧配置输出和字体](assets/screenshots/fnos-workbench.png)

<details>
<summary>查看 SUP 预览和 MKV 封装</summary>

![按时间码逐条核对 SUP 字幕位图](assets/screenshots/fnos-preview.png)

![批量检查 MKV 视频与 SUP 字幕配对](assets/screenshots/fnos-mux.png)

</details>

## Windows 界面

![SupCraft Windows 转换界面（早期版本）](assets/screenshots/windows-main.png)

## 转换、预览与封装

- **密集特效逐帧加速** 在三端的 libass 路线默认开启。输出 SUP 或 SUP + BDN 时，720p、1080p 的 SDR 字幕若含连续高频特效，且未启用 GPU，程序会并行逐帧编码。普通字幕继续使用 SUPer，加速失败时自动回退。加速模式适合软件播放和 MKV 封装，文件可能更大。制作蓝光光盘请关闭该选项。
- **SUP 预览** 支持按时间码分页查看字幕位图、跳转行号和点击放大。
- **MKV 封装** 使用 MKVToolNix 的 mkvmerge 添加默认、非强制的 PGS 字幕轨，保留原有音视频和字幕轨。提交前请核对配对清单。选择覆盖源视频前请先备份。

Windows 和 macOS 支持指定免安装字体目录、检查缺失字体和批量替换字体。替换前会备份原 ASS。

![SupCraft 字体管理](assets/screenshots/windows-font-manager.png)

## Windows 快速开始

1. 解压运行包，打开 `SupCraft.exe`，保留旁边的 `tools/` 文件夹。
2. 添加或拖入 ASS；输出目录留空时，结果保存到每个 ASS 自己所在的目录。
3. 如有配套字体，选择字体目录，通过“字体管理”检查或替换缺失字体。
4. 选择核心、分辨率、帧率和输出格式，点击“开始批量转换”。

## 文档与开发

- [Mac 说明](macos/README.md)：系统要求、功能限制、本地构建与封装组件准备。
- [飞牛 fnOS 说明](fnos/README.md)：安装升级、转换与封装、数据权限和 FPK 构建。
- [桌面版说明](docs/DESKTOP.md)：三个工作区、本地打包步骤与测试包材料校验值。
- [使用说明](docs/USAGE.md)：参数、字体管理、输出位置与常见问题。
- [核心与选项详解](docs/MODES-AND-OPTIONS.md)：两条路线、输出开关和 GPU 行为。
- [构建与维护](docs/DEVELOPMENT.md)：源码结构、构建、打包与检查命令。

Windows 源码构建：`powershell -ExecutionPolicy Bypass -File .\build.ps1`。输出为 `app/SupCraft.exe`。

## 授权与第三方组件

SupCraft 独立自有部分采用[免费使用与禁止转售许可](LICENSE)：**允许个人及商业项目使用，禁止售卖或收费分发软件及修改版**。源码可查看、修改和免费分发；这是自定义许可，不属于 OSI 定义的开源许可。

第三方组件及其修改版保留原许可，`macos/runtime/` 独立适配文件继续采用 0BSD。此次变更不追溯撤回已授予的旧版许可。

组件、作者及授权范围见[第三方声明](THIRD-PARTY-NOTICES.md)；许可原文、来源索引和修改记录集中在 [legal/](legal/SOURCES.md)。
