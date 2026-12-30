# 飞牛 x86_64 封装组件

本地测试构建使用 Debian 12 amd64 提供的 MKVToolNix 74.0.0-1。只提取命令行程序 mkvmerge，作为独立子进程运行。原程序遵循 GPL-2+，详见 mkvtoolnix.txt。没有附带 Windows 脚本、桌面 GUI、Subtitle Edit 或外部用户素材。SUP 预览使用项目自己的浏览器代码。

本目录的 SHA256SUMS 记录了相对于 https://deb.debian.org/debian/ 的软件包路径以及整份 deb 的 SHA-256。共 23 项，包括 mkvmerge、20 个依赖包、提供 C.utf8 数据的 libc-bin 和用于取得版权声明的 gcc-12-base。libgcc-s1、libstdc++6 使用 gcc-12-base.txt，libc-bin 使用 glibc.txt。其余版权声明以 Debian 二进制包名命名。部分版权文件覆盖整个上游源码包，实际安装范围见下文。

FPK 的 tools/mkvtoolnix 目录包含 mkvmerge、22 个共享库及 C.utf8 区域数据。运行时依赖系统提供 x86_64 动态加载器及兼容的 glibc。tools/mux.sh 仅在启动子进程时设置其库和区域数据目录。详见 [构建步骤](../../fnos/tools/README.md)。

当前清单和版权文件用于记录来源。源码快照没有打入这些 deb 或全部对应源码。公开分发前应核对各组件的许可全文、适用的源代码提供要求、对应 Debian 源码版本、补丁和构建材料。可用 Debian 的源包索引和历史快照定位相应版本。若镜像已更新，切勿以新二进制替换旧版并继续沿用原哈希。
