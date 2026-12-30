# 构建工具

在 Debian 12 x86_64 上准备原生组件，或从仓库的 `fnos` 目录使用 Linux amd64 Docker 构建。构建机需能访问上游依赖。

```bash
docker build --platform linux/amd64 -f tools/Dockerfile -t supcraft-builder .
id=$(docker create --platform linux/amd64 supcraft-builder)
docker cp "$id:/src/fnos/package/app/tools/." package/app/tools/
docker rm "$id"
```

- `build-native.sh` 由 Dockerfile 调用，按脚本中固定的源码提交构建渲染器和 SUPer。Python 依赖见 `requirements-linux.txt`。
- `build-native-user.sh` 适合在已具备运行库的 Debian 12 系统上使用，执行前设置可写的 `SUPCRAFT_BUILD_DIR`。
- `package/app/tools/render.sh` 和 `encode.sh` 为单独的转换进程指定运行库，不替换 .NET 宿主的库。
- `verify_package.py` 校验暂存目录和最终归档。外层含 manifest 和 cmd，内层 app.tgz 直接包含 bin、tools、www 等目录。
- `fix_fpk_modes.py` 处理未签名归档的可执行权限，拒绝处理签名包。
- fnpack 不在仓库中。优先通过 `FNPACK_BIN` 指定主机可运行的版本。

## 准备封装组件

在运行 build.sh 或 build.ps1 之前，按 [封装组件清单](../../legal/fnos-mkvtoolnix/SHA256SUMS) 取得对应 amd64 软件包。文件按清单中的 pool 路径存放时可在下载目录用 `sha256sum -c /绝对路径/SHA256SUMS` 核对。用 `dpkg-deb -x` 将各包提取到同一个空的临时根目录。不要覆盖宿主系统文件，也无需运行包的安装脚本。

1. 将临时根下的 `usr/bin/mkvmerge` 放到 `fnos/package/app/tools/mkvtoolnix/mkvmerge`，保留可执行权限。
2. 按 `verify_package.py` 的 `MKVTOOLNIX_LIBS` 列表，从 `usr/lib/x86_64-linux-gnu` 和 `lib/x86_64-linux-gnu` 复制 22 个共享库到该程序同级的 `lib`。跟随软链接复制实际文件，目标文件名使用列表内的 SONAME。
3. 将 `usr/lib/locale/C.utf8` 整个目录放到 `mkvtoolnix/locale/C.utf8`，保留 LC_MESSAGES 子目录。用 `fnos/package/app/tools/mux.sh --version` 和一个中文路径的 `-J` 测试读取。开发模式下支持用 `SUPCRAFT_MKVMERGE` 指定可执行文件或包装脚本的绝对路径。

## 归档完整性

POSIX 构建先在临时目录处理权限，再由 fnpack 生成未签名包。如果归档仍需调整权限，例如主机给软链接写入了不同的模式，脚本会在内层归档内容改变时同步更新清单。最终检查要求 manifest 和 app.tgz 各有且仅有一个，且清单的 checksum 与归档实际内容一致。对整份 FPK 另行生成 SHA-256 供传输核对，不能据此确认发布者的身份。
