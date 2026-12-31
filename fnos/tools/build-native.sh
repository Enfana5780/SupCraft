#!/bin/bash
# Build the Linux x86_64 native toolchain used by SupCraft on fnOS.
# Run inside a Debian 12 container; see Dockerfile.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${ROOT}/package/app/tools"
VENDOR="${ROOT}/vendor/upstream"
PYTHON="${PYTHON:-python3}"
JOBS="${JOBS:-$(nproc)}"

ASS2BDNXML_SHA="ce88fd13134beb5403a3759f72a64b8779112da6"
SUPER_SHA="07217ac46cd92bb0b6c65c2889806f2fe6e53024"
SCENARISTREAM_SHA="ed60a11a714728e6e55913b8e9a376ac2fc50288"
PILIQ_SHA="24c41d1cefc980415ef7aa0be90efa6de3c314c0"
BRULE_SHA="2f67b85f8deb614aad6100410b47f3df5a16c42c"

rm -rf "${OUT}/lib" "${OUT}/super"
mkdir -p "${OUT}/lib" "${VENDOR}"
fetch() {
    local name="$1" sha="$2" target="${VENDOR}/$1-$2"
    if [ -d "${target}" ]; then return 0; fi
    local archive="${VENDOR}/${name}-${sha}.tar.gz"
    curl -fsSL "https://codeload.github.com/cubicibo/${name}/tar.gz/${sha}" -o "${archive}"
    tar -xzf "${archive}" -C "${VENDOR}"
}
fetch ass2bdnxml "${ASS2BDNXML_SHA}"
fetch SUPer "${SUPER_SHA}"
fetch ScenariStream "${SCENARISTREAM_SHA}"
fetch piliq "${PILIQ_SHA}"
fetch brule "${BRULE_SHA}"

BUILD_TMP="$(mktemp -d)"
trap 'rm -rf "${BUILD_TMP}"' EXIT
builddir="${BUILD_TMP}/ass2bdnxml"
meson setup "${builddir}" "${VENDOR}/ass2bdnxml-${ASS2BDNXML_SHA}" --buildtype=release
ninja -C "${builddir}" -j "${JOBS}"
install -m 0755 "${builddir}/ass2bdnxml" "${OUT}/ass2bdnxml"

"${PYTHON}" -m venv "${ROOT}/vendor/venv-linux"
PIP="${ROOT}/vendor/venv-linux/bin/pip"
"${PIP}" install --upgrade pip
"${PIP}" install -r "${ROOT}/tools/requirements-linux.txt"
for name in ScenariStream piliq brule SUPer; do
    case "${name}" in
        ScenariStream) sha="${SCENARISTREAM_SHA}" ;;
        piliq) sha="${PILIQ_SHA}" ;;
        brule) sha="${BRULE_SHA}" ;;
        SUPer) sha="${SUPER_SHA}" ;;
    esac
    "${PIP}" install --no-deps --no-build-isolation "${VENDOR}/${name}-${sha}"
done

SITE="$("${ROOT}/vendor/venv-linux/bin/python" -c 'import sysconfig; print(sysconfig.get_path("purelib"))')"
"${PYTHON}" - "${SITE}/SUPer/utils.py" <<'PY'
from pathlib import Path
import sys
path = Path(sys.argv[1])
text = path.read_text()
old = "from SSIM_PIL import compare_ssim"
if text.count(old) != 1:
    raise SystemExit("SUPer SSIM hook changed; update the patch")
path.write_text(text.replace(old, "from gpu_fallback import compare_ssim"))
PY

"${PYTHON}" - "${VENDOR}/SUPer-${SUPER_SHA}/supercli.py" "${ROOT}/vendor/supercli.py" <<'PY'
from pathlib import Path
import sys
text = Path(sys.argv[1]).read_text()
old = "config_file = application_path.joinpath('config.ini')"
if text.count(old) != 1:
    raise SystemExit("SUPer config hook changed; update the patch")
Path(sys.argv[2]).write_text(text.replace(old, "config_file = Path(os.environ['SUPCRAFT_JOB_CONFIG']) if 'SUPCRAFT_JOB_CONFIG' in os.environ else application_path.joinpath('config.ini')"))
PY

PYTHONPATH="${ROOT}/runtime" "${ROOT}/vendor/venv-linux/bin/pyinstaller" --noconfirm --clean --onedir --name super-cli \
    --distpath "${ROOT}/vendor/frozen" --workpath "${ROOT}/vendor/pyinstaller-work" \
    --specpath "${ROOT}/vendor" --paths "${ROOT}/runtime" --add-data "${ROOT}/vendor/supercli.py:." \
    --collect-all SUPer --collect-all SSIM_PIL --collect-all pyopencl \
    --collect-all brule --collect-all piliq --collect-all scenaristream \
    "${ROOT}/runtime/super_entry.py"

rm -rf "${OUT}/super"
cp -a "${ROOT}/vendor/frozen/super-cli" "${OUT}/super"
cp -a "${ROOT}/runtime/gpu_fallback.py" "${OUT}/super/gpu_fallback.py"

# Collect the complete shared-library closure for the renderer and super.
# Libraries already bundled inside super/ are left there for super itself, but
# renderer dependencies are always copied into tools/lib because the renderer
# loads its dependencies from there.
LIBSCAN="${BUILD_TMP}/libscan"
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
    local lib="$1" force="${2:-0}" base soname
    [ -n "${lib}" ] || return 0
    [ -f "${lib}" ] || return 0
    case "${lib}" in
        "${OUT}/lib/"*) return 0 ;;
        "${OUT}/super/"*)
            [ "${force}" = "1" ] || return 0
            ;;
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
    if [ "${force}" != "1" ] && grep -Fxq "${soname}" "${BUNDLED}" 2>/dev/null; then
        return 0
    fi
    if [ ! -e "${OUT}/lib/${soname}" ]; then
        cp -Lf "${lib}" "${OUT}/lib/${soname}"
    fi
}

collect() {
    local binary="$1" force="${2:-0}" deps lib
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
        copy_library "${lib}" "${force}"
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
    # Do not skip libraries that also exist inside super/: the renderer's ldd
    # dependencies must be present in tools/lib regardless of SUPer's copies.
    copy_system_soname "${soname}" || {
        echo "error: ${soname} not found" >&2
        exit 1
    }
}

collect "${OUT}/ass2bdnxml" 1
collect "${OUT}/super/super-cli"
while IFS= read -r lib; do
    [ -n "${lib}" ] || continue
    collect "${lib}"
done < <(find "${OUT}/super" \( -type f -o -type l \) \( -name '*.so' -o -name '*.so.*' \) -print)

for soname in libz.so.1 libgomp.so.1 libgcc_s.so.1 libstdc++.so.6 libexpat.so.1; do
    ensure_soname "${soname}"
done

# Keep libimagequant under its SONAME, plus the unversioned name used by the
# toolchain config.
copy_system_soname libimagequant.so.0 || {
    echo "error: libimagequant.so.0 not found" >&2
    exit 1
}
ln -sfn libimagequant.so.0 "${OUT}/lib/libimagequant.so"

# Only patch the renderer. Never rewrite RPATHs inside super/_internal.
if command -v patchelf >/dev/null 2>&1; then
    patchelf --set-rpath '$ORIGIN/lib' "${OUT}/ass2bdnxml"
else
    echo "warning: patchelf not found; renderer relies on render.sh LD_LIBRARY_PATH" >&2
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
