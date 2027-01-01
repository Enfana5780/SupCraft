# SupCraft for macOS

当前版本 1.0.0 支持 macOS 15 及以上的 Apple Silicon（arm64）Mac。顶部提供转换工作台、SUP 预览和 MKV 封装。使用 libass / ass2bdnxml 渲染，按字幕内容选择逐帧编码或 SUPer。见[新版用法与本地打包步骤](../docs/DESKTOP.md)。

应用保留 macOS 原生标题栏及浅色、深色主题。工作台左侧显示任务和目录，右侧设置转换参数，底部显示日志。

新增字体管理：按字体汇总文件，可查看完整路径、样式和原始行号；支持多选设置替换、自动备份后保存、重新检查、导出报告和收集字体。

## 使用

默认开启「密集特效逐帧加速」。在 720p 或 1080p、SDR、未启用 GPU 的 SUP 或 SUP + BDN 任务中，连续高频特效会使用并行逐帧编码。该模式面向软件播放和 MKV 封装，文件可能更大。制作蓝光光盘请关闭此选项。普通字幕和不支持的场景继续使用 SUPer，加速失败会自动回退。渲染时仅在临时 ASS 中保护淡入起点，源文件保持不变。命令行可加 `--no-fast-effects` 关闭加速。

打开 DMG，将 `SupCraft.app` 拖入“应用程序”，或直接解压 ZIP。程序包内包含 .NET 运行时、ASS 渲染器、Python 编码器与原生依赖，使用时无需安装 Homebrew、Python 或 AviSynth。

本版使用本机临时签名，没有 Apple Developer ID 公证；首次运行可能需要在系统“隐私与安全性”中允许打开。

1. 点击“添加 ASS…”或将 ASS 拖入窗口，支持多选和批量转换。
2. 输出目录默认留空，保存到每个 ASS 各自所在目录；也可选择目录集中输出。按需选择字体目录，然后打开“字体管理”。
3. 设置分辨率、与视频一致的帧率、SUP / BDN / 同时输出。
4. 开始转换，查看任务状态与详细日志；双击任务查看结果或错误。

转换期间参数与队列锁定。取消或关闭窗口会停止当前任务及其子进程，已完成输出保留。每批次重置计时，结束或取消后保留最终时长。清空日志只清空界面内容，磁盘日志仍保留。

字体管理中的替换同时修改样式 Fontname 和行内 `\fn`，保留竖排 `@` 标记、其他参数、换行及 UTF-8 / GBK / UTF-16 原编码。点击“保存替换（自动备份）”后，原文件写入同目录 `backup` 文件夹；已有备份不会覆盖。字体名称无法用原编码表示，或文件在检查后被外部修改时，该文件拒绝保存并显示原因。保存成功的队列任务恢复为等待。替换下拉列表来自系统及所选目录的实际字体家族，支持搜索。

## Mac 版的功能与限制

- 不包含 AviSynth、VSFilterMod 或兼容模式选择。Windows 的原生高分辨率 SUP 与自定义画布依赖 AviSynth，未移植到 Mac。
- **GPU 加速默认关闭，与 Windows v0.8 一致。**输出包含 SUP 时可勾选 OpenCL 加速图像相似度计算；设备不可用或计算失败时记录原因并回退 CPU。仅 BDN 输出禁用该开关；此选项不改变 libass 渲染，也不是 Metal 编码。
- 字体目录递归读取 TTF / OTF / TTC，将字体交给 libass，不安装到系统。使用 CoreText 和系统字体目录检查系统字体；部分系统字体族无法收集为独立文件。
- 分辨率为 720p、1080p，以及仅 BDN 的 1440p、2160p；后两项仍由 1080p 图像与坐标缩放，非原生高分辨率渲染。
- 帧率：23.976、24、25、29.97、50、59.94 fps。
- HDR / BT.2020 和亮度缩减延续 Windows 现代模式的行为，不提供完整 PQ / HLG 色彩管理。
- “调色板 PNG”仅用于 720p / 1080p 的仅 BDN 输出；SUP 与高分辨率 BDN 使用 RGBA 中间图像。兼容模式的裁剪、PG 缓冲优化和严格写出选项不出现在 Mac 版。
- 跳过字段结构正确、Text 为空的 Dialogue；非空时间错误和字段缺失仍报错。临时转换副本统一为 UTF-8，原 ASS 不修改。
- 核对字幕尾部，必要时仅从临时副本尾部移除 `\fad` 后重试。检查 SUP 段结构、尾部时间和 BDN 图像引用。
- 已有同名 SUP / XML 自动增加数字后缀，PNG 使用任务前缀，避免覆盖已有输出。

日志保存到 `~/Library/Logs/SupCraft/`；GPU / Numba 缓存位于 `~/Library/Caches/SupCraft/`。失败或取消的任务目录保留在系统临时目录下的 `SupCraft/`，路径写入日志。任务独立配置存放在该目录，不修改应用包内的文件。

## 从源码构建

需要 Apple Silicon Mac、macOS 15 或以上、原生 arm64 的 .NET 10 SDK、Python 3.11、Xcode Command Line Tools 和 Homebrew。在仓库根目录使用原生 arm64 终端，勿使用 Rosetta。

### 1. 准备依赖

~~~sh
brew install libass libpng libimagequant pkg-config meson ninja
~~~

### 2. 可选，随包提供 MKV 封装工具

如需在应用中内置 mkvmerge，请在构建前准备 [MKVToolNix Mac arm64 104.0](https://mkvtoolnix.download/macos/releases/104.0/MKVToolNix-104.0-1-arm64.dmg)。以下命令会下载并校验镜像，复制程序和 Qt 依赖后卸载镜像。校验值见 [桌面版说明](../docs/DESKTOP.md)。跳过这一步时请勿创建空的 macos/vendor/mkvtoolnix 目录，使用封装功能时可以另行安装 MKVToolNix。

```sh
(
set -e
work="$(mktemp -d)"
dmg="$work/MKVToolNix-104.0-1-arm64.dmg"
curl -fsSL --retry 3 https://mkvtoolnix.download/macos/releases/104.0/MKVToolNix-104.0-1-arm64.dmg -o "$dmg"
echo "ce35092310e8f51a0cc0a1b5ba52fe2ca8fea8af4a8c0e4cf9f07bb70ecd3bd5  $dmg" | shasum -a 256 -c -
hdiutil attach -readonly -nobrowse -mountpoint "$work/mkv" "$dmg"
trap 'hdiutil detach "$work/mkv"' EXIT
mkdir -p macos/vendor/mkvtoolnix/libs
cp -L "$(find "$work/mkv" -name mkvmerge -type f | head -1)" macos/vendor/mkvtoolnix/mkvmerge
cp -L "$(find "$work/mkv" -name libQt6Core.6.dylib | head -1)" macos/vendor/mkvtoolnix/libs/libQt6Core.6.dylib
chmod +x macos/vendor/mkvtoolnix/mkvmerge
macos/vendor/mkvtoolnix/mkvmerge --version
)
```

### 3. 编译、运行测试并生成 DMG

~~~sh
dotnet run --project macos/SupCraft.Checks -c Release
python3.11 macos/build_macos.py
~~~

构建脚本会启动原生界面，验证目录字体、索引 PNG、高分辨率 BDN 和 SUP + BDN 转换，通过后在 macos/dist/ 下生成 ZIP、DMG 和 SHA-256 清单。

GitHub Actions 工作流仅在 Apple Silicon Mac 上执行构建和转换检查，通过后提供 arm64 DMG / ZIP 安装包。构建脚本会拒绝非 arm64 环境；工作流产物保留 30 天。

## 命令行与本地检查

```sh
# --output 可省略，默认输出到 ASS 所在目录；--gpu 显式请求 OpenCL
SupCraft.app/Contents/MacOS/SupCraft --convert --input sample.ass --format both
SupCraft.app/Contents/MacOS/SupCraft --convert --input sample.ass --output result --gpu

dotnet run --project macos/SupCraft.Checks -c Release
python3 macos/test_runtime.py
```

界面截图检查支持 `--self-test-ui --screenshot path.png`，可组合 `--dark`、`--compact`、`--preview-ass sample.ass`、`--font-manager`。实际转换验证：先运行 `python3 macos/prepare_fixture.py macos/vendor/native-fixture`，再执行 `dotnet run --project macos/SupCraft.Checks -c Release -- --native /完整路径/SupCraft.app`。

## 组件与源码

界面使用 Avalonia；图像缩放使用 SkiaSharp。转换组件为 [ass2bdnxml](https://github.com/cubicibo/ass2bdnxml) 和 [SUPer v0.2.8](https://github.com/cubicibo/SUPer/tree/v0.2.8)。准确源码版本见 `upstream-pins.json`。

SUPer 的适配只增加按任务读取配置的入口及 OpenCL 错误回退；回退也适用于独立编码进程，不改变编码参数算法。应用资源中包含适配源码、上游许可和版本记录；完整适配代码位于 `macos/runtime/`。原应用名称和图标保留。

## 授权与鸣谢材料

SupCraft 独立自有部分采用[免费使用与禁止转售许可](../LICENSE)，允许用于商业项目，禁止售卖或收费分发软件及修改版。`runtime/` 独立适配文件继续采用 [0BSD](../legal/SUPCRAFT-0BSD.txt)，GPL 后端及第三方组件保留原许可。此前已授予的旧版许可不被撤回。感谢 libass、ass2bdnxml、SUPer、Avalonia、SkiaSharp 及所有依赖的作者和维护者。

下载包只包含 `SupCraft.app`（DMG 另有“应用程序”安装入口）。README、鸣谢、授权说明、审计与源码归档在 GitHub 查阅，不另附说明文件或 legal ZIP。第三方组件必须保留的许可文本及实际依赖记录保存在应用内部 `Contents/Resources/legal/`，源码位置见其中 `SOURCE-LOCATION.txt`。

准确来源、适用许可和尚需核对的传递依赖见项目的 `legal/SOURCES.md`。已有材料不等于已完成所有历史二进制的对应源码确认；原声明和 GPL / LGPL / MPL 条件保持有效。
