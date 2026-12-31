#!/bin/bash
# Build the Linux x86_64 toolchain without root on Debian 12 / fnOS.
# It uses the runtime libraries already installed on fnOS and extracts only the
# development headers needed for ass2bdnxml into a user-owned sysroot.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BUILD="${SUPCRAFT_BUILD_DIR:-/vol1/1000/supcraft-build}"
OUT="${ROOT}/package/app/tools"
SRC="${BUILD}/src"
DEBS="${BUILD}/debs"
SYSROOT="${BUILD}/sysroot"
VENV="${BUILD}/venv"
VENV_SU="${BUILD}/venv-su"
JOBS="${JOBS:-$(nproc)}"

ASS2BDNXML_SHA="ce88fd13134beb5403a3759f72a64b8779112da6"
SUPER_SHA="07217ac46cd92bb0b6c65c2889806f2fe6e53024"
SCENARISTREAM_SHA="ed60a11a714728e6e55913b8e9a376ac2fc50288"
PILIQ_SHA="24c41d1cefc980415ef7aa0be90efa6de3c314c0"
BRULE_SHA="2f67b85f8deb614aad6100410b47f3df5a16c42c"

rm -rf "$OUT/lib" "$OUT/super"
mkdir -p "$OUT/lib" "$SRC" "$DEBS" "$SYSROOT" "$BUILD/stubs"
export PATH="${VENV}/bin:${VENV_SU}/bin:${PATH}"

if [ ! -x "${VENV}/bin/meson" ]; then
    python3 -m venv "$VENV"
    "${VENV}/bin/pip" install --upgrade pip meson ninja
fi

for package in libass-dev libimagequant-dev libpng-dev zlib1g-dev; do
    if ! ls "${DEBS}/${package}"*.deb >/dev/null 2>&1; then
        ( cd "$DEBS" && apt-get download "$package" )
    fi
    for deb in "${DEBS}/${package}"*.deb; do dpkg-deb -x "$deb" "$SYSROOT"; done
done

ln -sf /usr/lib/x86_64-linux-gnu/libass.so.9 "${SYSROOT}/usr/lib/x86_64-linux-gnu/libass.so"
ln -sf /usr/lib/x86_64-linux-gnu/libass.so.9 "${SYSROOT}/usr/lib/x86_64-linux-gnu/libass.so.9.2.1"
ln -sf /usr/lib/x86_64-linux-gnu/libimagequant.so.0 "${SYSROOT}/usr/lib/x86_64-linux-gnu/libimagequant.so.0"

make_pc() {
    local name="$1" version="$2" lib="$3"
    cat > "${BUILD}/stubs/${name}.pc" <<EOF
prefix=/usr
exec_prefix=\${prefix}
libdir=\${prefix}/lib/x86_64-linux-gnu
includedir=\${prefix}/include

Name: ${name}
Description: local pkg-config stub for fnOS build
Version: ${version}
Libs: -L\${libdir} -l${lib}
Cflags:
EOF
}
make_pc fontconfig 2.14.1 fontconfig
make_pc harfbuzz 6.0.0 harfbuzz
make_pc fribidi 1.0.8 fribidi
make_pc freetype2 24.3.18 freetype

fetch() {
    local name="$1" sha="$2" target="${SRC}/$1-$2"
    if [ -d "$target" ]; then return 0; fi
    local archive="${SRC}/${name}-${sha}.tgz"
    [ -f "$archive" ] || curl -fsSL --retry 3 --connect-timeout 20 "https://codeload.github.com/cubicibo/${name}/tar.gz/${sha}" -o "$archive"
    tar -xzf "$archive" -C "$SRC"
}
fetch ass2bdnxml "$ASS2BDNXML_SHA"
fetch SUPer "$SUPER_SHA"
fetch ScenariStream "$SCENARISTREAM_SHA"
fetch piliq "$PILIQ_SHA"
fetch brule "$BRULE_SHA"

export PKG_CONFIG_PATH="${BUILD}/stubs:${SYSROOT}/usr/lib/x86_64-linux-gnu/pkgconfig:/usr/lib/x86_64-linux-gnu/pkgconfig:/usr/share/pkgconfig"
export CFLAGS="-I${SYSROOT}/usr/include"
export LDFLAGS="-L${SYSROOT}/usr/lib/x86_64-linux-gnu -L/usr/lib/x86_64-linux-gnu"
rm -rf "${BUILD}/build-ass"
"${VENV}/bin/meson" setup "${BUILD}/build-ass" "${SRC}/ass2bdnxml-${ASS2BDNXML_SHA}" --buildtype=release
"${VENV}/bin/ninja" -C "${BUILD}/build-ass"
install -m 0755 "${BUILD}/build-ass/ass2bdnxml" "${OUT}/ass2bdnxml"

if [ ! -x "${VENV_SU}/bin/pyinstaller" ]; then
    python3 -m venv "$VENV_SU"
    "${VENV_SU}/bin/pip" install --upgrade pip
    "${VENV_SU}/bin/pip" install -r "${ROOT}/tools/requirements-linux.txt"
fi
for spec in "ScenariStream:${SCENARISTREAM_SHA}" "piliq:${PILIQ_SHA}" "brule:${BRULE_SHA}" "SUPer:${SUPER_SHA}"; do
    name="${spec%%:*}"; sha="${spec##*:}"
    "${VENV_SU}/bin/pip" install --no-deps --no-build-isolation "${SRC}/${name}-${sha}"
done

SITE="$("${VENV_SU}/bin/python" -c 'import sysconfig; print(sysconfig.get_path("purelib"))')"
python3 - "${SITE}/SUPer/utils.py" <<'PY'
from pathlib import Path
import sys
path = Path(sys.argv[1])
text = path.read_text()
old = "from SSIM_PIL import compare_ssim"
if text.count(old) != 1:
    raise SystemExit("SUPer SSIM hook changed; update the patch")
path.write_text(text.replace(old, "from gpu_fallback import compare_ssim"))
PY
python3 - "${SRC}/SUPer-${SUPER_SHA}/supercli.py" "${BUILD}/supercli.py" <<'PY'
from pathlib import Path
import sys
text = Path(sys.argv[1]).read_text()
old = "config_file = application_path.joinpath('config.ini')"
if text.count(old) != 1:
    raise SystemExit("SUPer config hook changed; update the patch")
Path(sys.argv[2]).write_text(text.replace(old, "config_file = Path(os.environ['SUPCRAFT_JOB_CONFIG']) if 'SUPCRAFT_JOB_CONFIG' in os.environ else application_path.joinpath('config.ini')"))
PY

"${VENV_SU}/bin/pyinstaller" --noconfirm --clean --onedir --name super-cli \
    --distpath "${BUILD}/frozen" --workpath "${BUILD}/pyinstaller-work" \
    --specpath "${BUILD}" --paths "${ROOT}/runtime" --add-data "${BUILD}/supercli.py:." \
    --collect-all SUPer --collect-all SSIM_PIL --collect-all pyopencl \
    --collect-all brule --collect-all piliq --collect-all scenaristream \
    "${ROOT}/runtime/super_entry.py"
rm -rf "${OUT}/super"
cp -a "${BUILD}/frozen/super-cli" "${OUT}/super"
cp -a "${ROOT}/runtime/gpu_fallback.py" "${OUT}/super/gpu_fallback.py"

# Collect shared-library dependencies by SONAME. Libraries already bundled in
# super/ are left untouched and never duplicated into tools/lib.
LIBSCAN="${BUILD}/libscan"
rm -rf "${LIBSCAN}"
mkdir -p "${LIBSCAN}"
BUNDLED="${LIBSCAN}/bundled.txt"
: > "${BUNDLED}"
find "${OUT}/super" \( -type f -o -type l \) \( -name '*.so' -o -name '*.so.*' \) -print | while IFS= read -r entry; do
    base="${entry##*/}"
    printf '%s\n' "${base}" >> "${BUNDLED}"
    if command -v readelf >/dev/null 2>&1; then
        soname="$(readelf -d "${entry}" 2>/dev/null | awk -F'[][]' '/SONAME/ { print $2; exit }' || true)"
        if [ -n "${soname}" ]; then
            printf '%s\n' "${soname}" >> "${BUNDLED}"
        fi
    fi
done
sort -u -o "${BUNDLED}" "${BUNDLED}" 2>/dev/null || true

copy_library() {
    local lib="$1" skip_bundled="${2:-0}" base soname
    [ -n "${lib}" ] || return 0
    [ -f "${lib}" ] || return 0
    case "${lib}" in
        "${OUT}/super/"*|"${OUT}/lib/"*) return 0 ;;
    esac
    base="${lib##*/}"
    soname=""
    if command -v readelf >/dev/null 2>&1; then
        soname="$(readelf -d "${lib}" 2>/dev/null | awk -F'[][]' '/SONAME/ { print $2; exit }' || true)"
    fi
    [ -n "${soname}" ] || soname="${base}"
    case "${soname}" in
        libc.so*|libm.so*|libpthread.so*|libdl.so*|librt.so*|ld-linux*|linux-vdso*) return 0 ;;
    esac
    if [ "${skip_bundled}" = "1" ] && grep -Fxq "${soname}" "${BUNDLED}" 2>/dev/null; then
        return 0
    fi
    if [ ! -e "${OUT}/lib/${soname}" ]; then
        cp -Lf "${lib}" "${OUT}/lib/${soname}"
    fi
}

collect() {
    local binary="$1" skip_bundled="${2:-0}" deps lib
    [ -f "${binary}" ] || return 0
    # PyInstaller adds _internal to the child loader path at runtime.
    # Use the same search path when inspecting bundled OpenCV/FFmpeg libs.
    local search="${LD_LIBRARY_PATH:-}"
    if [[ "$binary" == "${OUT}/super/"* ]]; then
        search="${OUT}/super/_internal${search:+:$search}"
    fi
    deps="$(LD_LIBRARY_PATH="$search" ldd "${binary}" 2>&1)" || {
        echo "error: ldd failed for ${binary}: ${deps}" >&2
        return 1
    }
    if printf '%s\n' "${deps}" | grep -q '=> not found'; then
        echo "error: missing shared library for ${binary}:" >&2
        printf '%s\n' "${deps}" | grep '=> not found' >&2
        return 1
    fi
    while IFS= read -r lib; do
        [ -n "${lib}" ] || continue
        copy_library "${lib}" "${skip_bundled}"
    done < <(printf '%s\n' "${deps}" | awk '
        /=> \// { print $3; next }
        /^[[:space:]]*\// {
            line = $0
            sub(/^[[:space:]]+/, "", line)
            sub(/[[:space:]].*$/, "", line)
            print line
            next
        }
    ')
}

copy_system_soname() {
    local soname="$1" path=""
    [ -e "${OUT}/lib/${soname}" ] && return 0
    if command -v ldconfig >/dev/null 2>&1; then
        path="$(ldconfig -p 2>/dev/null | awk -v s="${soname}" '$1 == s { print $NF; exit }' || true)"
    fi
    if [ -z "${path}" ] || [ ! -f "${path}" ]; then
        path="$(find /usr/lib /lib \( -name "${soname}" -type f -o -name "${soname}" -type l \) -print -quit 2>/dev/null || true)"
    fi
    [ -n "${path}" ] && [ -f "${path}" ] || return 1
    cp -Lf "${path}" "${OUT}/lib/${soname}"
}

ensure_soname() {
    local soname="$1"
    [ -e "${OUT}/lib/${soname}" ] && return 0
    if grep -Fxq "${soname}" "${BUNDLED}" 2>/dev/null; then
        return 0
    fi
    copy_system_soname "${soname}" || {
        echo "error: ${soname} not found" >&2
        exit 1
    }
}

collect "${OUT}/ass2bdnxml" 0
collect "${OUT}/super/super-cli" 1
while IFS= read -r lib; do
    [ -n "${lib}" ] || continue
    collect "${lib}" 1
done < <(find "${OUT}/super" \( -type f -o -type l \) \( -name '*.so' -o -name '*.so.*' \) -print)

ensure_soname libz.so.1
ensure_soname libgomp.so.1

copy_system_soname libimagequant.so.0 || {
    echo "error: libimagequant.so.0 not found" >&2
    exit 1
}
ln -sfn libimagequant.so.0 "${OUT}/lib/libimagequant.so"

if command -v patchelf >/dev/null 2>&1; then
    patchelf --set-rpath '$ORIGIN/lib' "${OUT}/ass2bdnxml" || true
fi

for wrapper in render.sh encode.sh; do
    [ -f "${OUT}/${wrapper}" ] || {
        echo "error: missing wrapper ${OUT}/${wrapper}" >&2
        exit 1
    }
    chmod 0755 "${OUT}/${wrapper}"
done
if [ -e "${OUT}/super/super-cli" ]; then
    chmod 0755 "${OUT}/super/super-cli"
fi

cat > "${OUT}/toolchain.json" <<'JSON'
{
  "renderer": "render.sh",
  "encoder": "encode.sh",
  "quantizer": "lib/libimagequant.so"
}
JSON

echo "Native toolchain written to ${OUT}"
