#!/bin/bash
# Assemble the fnOS application package in a fresh staging tree and build an unsigned .fpk.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT="$(cd "${ROOT}/.." && pwd)"
PKG="${ROOT}/package"
DIST="${ROOT}/dist"
VERSION="0.11.1"

die() {
    printf 'error: %s\n' "$*" >&2
    exit 1
}

command -v python3 >/dev/null 2>&1 || die "python3 is required for packaging checks"

FNPACK="${FNPACK_BIN:-}"
if [ -z "${FNPACK}" ]; then
    for candidate in \
        "${ROOT}/tools/fnpack-linux-amd64" \
        "${ROOT}/tools/fnpack" \
        "$(command -v fnpack 2>/dev/null || true)"; do
        if [ -n "${candidate}" ] && [ -f "${candidate}" ]; then
            FNPACK="${candidate}"
            break
        fi
    done
fi
[ -n "${FNPACK}" ] || die "fnpack not found; set FNPACK_BIN"
[ -x "${FNPACK}" ] || die "fnpack is not executable: ${FNPACK}"
case "${FNPACK}" in
    /*) ;;
    *) FNPACK="$(cd "$(dirname "${FNPACK}")" && pwd)/$(basename "${FNPACK}")" ;;
esac

[ -d "${PKG}/cmd" ] || die "package cmd directory missing: ${PKG}/cmd"
[ -d "${PKG}/config" ] || die "package config directory missing: ${PKG}/config"
[ -d "${PKG}/app/ui" ] || die "package ui directory missing: ${PKG}/app/ui"
[ -d "${PKG}/app/tools" ] || die "package tools directory missing: ${PKG}/app/tools"
[ -d "${ROOT}/assets/fonts" ] || die "built-in fonts directory missing: ${ROOT}/assets/fonts"
[ -d "${ROOT}/web" ] || die "web directory missing: ${ROOT}/web"
[ -f "${PKG}/app/tools/mux.sh" ] || die "package mux wrapper missing: ${PKG}/app/tools/mux.sh"
[ -f "${PKG}/app/tools/mkvtoolnix/mkvmerge" ] || die "mkvmerge missing: ${PKG}/app/tools/mkvtoolnix/mkvmerge"
compgen -G "${PKG}/app/tools/mkvtoolnix/lib/*.so*" >/dev/null || die "mkvtoolnix private libraries missing: ${PKG}/app/tools/mkvtoolnix/lib/*.so*"

if [ "${SKIP_PUBLISH:-0}" != "1" ]; then
    command -v dotnet >/dev/null 2>&1 || die "dotnet not found; install the SDK or use SKIP_PUBLISH=1 with package/app/bin prebuilt"
fi

mkdir -p "${DIST}"
STAGE="$(mktemp -d "${DIST}/.stage.XXXXXX")" || die "unable to create staging directory"
TMP_FPK="${DIST}/.supcraft_${VERSION}_x86.$$.fpk"
cleanup() {
    if [ -n "${STAGE:-}" ] && [ -d "${STAGE}" ]; then
        rm -rf "${STAGE}" 2>/dev/null || true
    fi
    if [ -n "${TMP_FPK:-}" ] && [ -e "${TMP_FPK}" ]; then
        rm -f "${TMP_FPK}" 2>/dev/null || true
    fi
}
trap cleanup EXIT
trap 'exit 130' INT TERM

# Start every build from a clean staging tree. Only declarative package files,
# current web/font assets and the native tools input are copied; old
# package/app/bin, www, fonts, legal and *.fpk artifacts are never reused.
mkdir -p "${STAGE}/app/bin" "${STAGE}/app/www" "${STAGE}/app/fonts" "${STAGE}/app/legal" "${STAGE}/app/tools"
cp -a "${PKG}/manifest" "${STAGE}/manifest"
for dir in cmd config wizard; do
    if [ -d "${PKG}/${dir}" ]; then
        cp -a "${PKG}/${dir}" "${STAGE}/${dir}"
    fi
done
cp -a "${PKG}/app/ui" "${STAGE}/app/ui"
cp -a "${PKG}/app/tools/." "${STAGE}/app/tools/"

if [ "${SKIP_PUBLISH:-0}" = "1" ]; then
    [ -f "${PKG}/app/bin/SupCraft.Server" ] || die "SKIP_PUBLISH=1 requires an existing publish output at package/app/bin"
    cp -a "${PKG}/app/bin/." "${STAGE}/app/bin/"
else
    dotnet publish "${ROOT}/SupCraft.Server/SupCraft.Server.csproj" \
        -c Release -r linux-x64 --self-contained true \
        -p:PublishSingleFile=false -p:DebugType=embedded \
        -o "${STAGE}/app/bin"
fi

cp -a "${ROOT}/web/." "${STAGE}/app/www/"
python3 "${ROOT}/tools/web_assets.py" "${STAGE}/app/www" \
    || die "unable to fingerprint staged web assets"
cp -a "${ROOT}/assets/fonts/." "${STAGE}/app/fonts/"

if [ -f "${PROJECT}/LICENSE" ]; then
    cp -a "${PROJECT}/LICENSE" "${STAGE}/app/legal/"
fi
if [ -f "${PROJECT}/THIRD-PARTY-NOTICES.md" ]; then
    cp -a "${PROJECT}/THIRD-PARTY-NOTICES.md" "${STAGE}/app/legal/"
fi
if [ -d "${PROJECT}/legal" ]; then
    cp -a "${PROJECT}/legal/." "${STAGE}/app/legal/"
fi

if [ -f "${STAGE}/app/ui/images/icon_256.png" ]; then
    cp -f "${STAGE}/app/ui/images/icon_256.png" "${STAGE}/ICON.PNG"
    cp -f "${STAGE}/app/ui/images/icon_256.png" "${STAGE}/ICON_256.PNG"
fi

cat > "${STAGE}/app/tools/toolchain.json" <<'JSON'
{
  "renderer": "render.sh",
  "encoder": "encode.sh",
  "quantizer": "lib/libimagequant.so"
}
JSON

python3 "${ROOT}/tools/fix_fpk_modes.py" --stage "${STAGE}" \
    || die "unable to normalize staging permissions"

python3 "${ROOT}/tools/verify_package.py" stage "${STAGE}" \
    --version "${VERSION}" \
    --csproj "${ROOT}/SupCraft.Server/SupCraft.Server.csproj"

echo "Using fnpack: ${FNPACK}"
( cd "${STAGE}" && "${FNPACK}" build --nosign )

FPK=""
FPK_COUNT=0
for candidate in "${STAGE}/"*.fpk; do
    [ -f "${candidate}" ] || continue
    FPK="${candidate}"
    FPK_COUNT=$((FPK_COUNT + 1))
done
[ "${FPK_COUNT}" -eq 1 ] || die "fnpack produced ${FPK_COUNT} fpk files (expected 1)"
[ -n "${FPK}" ] || die "fnpack did not produce an fpk"

mv -f "${FPK}" "${TMP_FPK}"
python3 "${ROOT}/tools/fix_fpk_modes.py" "${TMP_FPK}"
python3 "${ROOT}/tools/verify_package.py" fpk "${TMP_FPK}" --version "${VERSION}"

TARGET="${DIST}/supcraft_${VERSION}_x86.fpk"
mv -f "${TMP_FPK}" "${TARGET}"
TMP_FPK=""
echo "Built: ${TARGET}"
