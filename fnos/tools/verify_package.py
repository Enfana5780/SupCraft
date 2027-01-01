#!/usr/bin/env python3
"""Static packaging checks for SupCraft fnOS builds.

Usage:
  verify_package.py stage <staging-dir> --version 1.0.0 --csproj <path>
  verify_package.py fpk <package.fpk> --version 1.0.0 [--cert <cert.pem>]
"""
from __future__ import annotations

import argparse
import base64
import binascii
import fnmatch
import hashlib
import io
import json
import os
import posixpath
import re
import stat
import subprocess
import sys
import tarfile
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

from fix_fpk_modes import expected_mode, normalize_name
import web_assets

TOOLCHAIN = {
    "renderer": "render.sh",
    "encoder": "encode.sh",
    "quantizer": "lib/libimagequant.so",
}
REQUIRED_LIBS = (
    "lib/libass.so.9",
    "lib/libpng16.so.16",
    "lib/libimagequant.so",
    "lib/libimagequant.so.0",
    "lib/libz.so.1",
    "lib/libgomp.so.1",
)
MKVTOOLNIX_DIR = "tools/mkvtoolnix"
MKVTOOLNIX_LIB_PREFIX = f"{MKVTOOLNIX_DIR}/lib/"
MKVTOOLNIX_LOCALE_FILE = f"{MKVTOOLNIX_DIR}/locale/C.utf8/LC_CTYPE"
MKVTOOLNIX_LIBS = (
    "lib/libmatroska.so.7",
    "lib/libebml.so.5",
    "lib/libboost_filesystem.so.1.74.0",
    "lib/libFLAC.so.12",
    "lib/libz.so.1",
    "lib/libpugixml.so.1",
    "lib/libfmt.so.9",
    "lib/libQt5Core.so.5",
    "lib/libgmp.so.10",
    "lib/libstdc++.so.6",
    "lib/libdvdread.so.8",
    "lib/libvorbis.so.0",
    "lib/libogg.so.0",
    "lib/libgcc_s.so.1",
    "lib/libdouble-conversion.so.3",
    "lib/libicui18n.so.72",
    "lib/libicuuc.so.72",
    "lib/libicudata.so.72",
    "lib/libpcre2-16.so.0",
    "lib/libpcre2-8.so.0",
    "lib/libglib-2.0.so.0",
    "lib/libzstd.so.1",
)
QUANTIZER_LINK = "lib/libimagequant.so"
QUANTIZER_SONAME = "lib/libimagequant.so.0"
STAGE_FONT_NAME = "app/fonts/NotoSansCJKsc-Regular.otf"
INNER_FONT_NAME = "fonts/NotoSansCJKsc-Regular.otf"
ELF_MAGIC = b"\x7fELF"
ELF_MACHINE_X86_64 = 62
FONT_MAGICS = (b"OTTO", b"\x00\x01\x00\x00", b"ttcf", b"true")
SIGNATURE_VERSION = 1
SIGNATURE_ALGORITHM = "RSA-SHA256"
SIGNATURE_PREFIX = b"FNPACK-SIGNATURE-V1\n"


class Checker:
    def __init__(self) -> None:
        self.errors: list[str] = []

    def fail(self, message: str) -> None:
        self.errors.append(message)

    def finish(self) -> int:
        if self.errors:
            for error in self.errors:
                print(f"error: {error}", file=sys.stderr)
            return 1
        print("package verification passed")
        return 0


def run_openssl(
    check: Checker,
    arguments: list[str],
    label: str,
    data: bytes | None = None,
) -> bytes | None:
    try:
        result = subprocess.run(
            ["openssl", *arguments],
            input=data,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
        )
    except OSError as error:
        check.fail(f"{label}: cannot run openssl: {error}")
        return None
    if result.returncode != 0:
        detail = result.stderr.decode("utf-8", "replace").strip()
        check.fail(f"{label}: openssl failed: {detail or f'exit {result.returncode}'}")
        return None
    return result.stdout


def certificate_der(check: Checker, data: bytes, label: str, require_pem: bool = False) -> bytes | None:
    is_pem = b"-----BEGIN CERTIFICATE-----" in data
    if require_pem and not is_pem:
        check.fail(f"{label}: certificate must be PEM")
        return None
    inform = "PEM" if is_pem else "DER"
    return run_openssl(check, ["x509", "-inform", inform, "-outform", "DER"], label, data)


def require_outer_file(
    check: Checker,
    outer_members: list[tarfile.TarInfo],
    name: str,
    label: str,
) -> tarfile.TarInfo | None:
    matches = [m for m in outer_members if normalize_name(m.name) == name]
    if len(matches) != 1:
        check.fail(f"{label}: expected exactly one {name}, found {len(matches)}")
        return None
    member = matches[0]
    if not member.isfile():
        check.fail(f"{label}: {name} is not a regular file")
        return None
    return member


def verify_checksums(
    check: Checker,
    outer: tarfile.TarFile,
    outer_members: list[tarfile.TarInfo],
    checksums_raw: bytes,
) -> None:
    label = "signed fpk: META-INF/checksums.json"
    try:
        data = json.loads(checksums_raw.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        check.fail(f"{label}: invalid JSON: {error}")
        return
    if not isinstance(data, dict):
        check.fail(f"{label}: must be an object")
        return
    if type(data.get("version")) is not int or data.get("version") != SIGNATURE_VERSION:
        check.fail(f"{label}: version must be 1, got {data.get('version')!r}")
    if data.get("hash") != "sha256":
        check.fail(f"{label}: hash must be 'sha256', got {data.get('hash')!r}")
    files = data.get("files")
    if not isinstance(files, list):
        check.fail(f"{label}: files must be a list")
        return

    listed: dict[str, str | None] = {}
    for index, entry in enumerate(files):
        item_label = f"{label}: files[{index}]"
        if not isinstance(entry, dict):
            check.fail(f"{item_label}: must be an object")
            continue
        raw_path = entry.get("path")
        digest = entry.get("sha256")
        if not isinstance(raw_path, str) or not raw_path:
            check.fail(f"{item_label}: path must be a non-empty string")
            continue
        if raw_path.startswith("/") or ".." in raw_path.split("/"):
            check.fail(f"{item_label}: invalid path {raw_path!r}")
            continue
        path = normalize_name(raw_path)
        if not path or path in (".", "..") or path.startswith("../"):
            check.fail(f"{item_label}: invalid path {raw_path!r}")
            continue
        if path in listed:
            check.fail(f"{label}: duplicate path {path!r}")
            continue
        if not isinstance(digest, str) or re.fullmatch(r"[0-9a-f]{64}", digest) is None:
            check.fail(f"{item_label}: sha256 must be 64 lowercase hex characters")
            listed[path] = None
            continue
        listed[path] = digest

    actual: dict[str, tarfile.TarInfo] = {}
    for member in outer_members:
        if not member.isfile():
            continue
        name = normalize_name(member.name)
        if name in actual:
            check.fail(f"outer tar: duplicate path {name!r}")
            continue
        actual[name] = member

    for name in actual:
        if name == "META-INF" or name.startswith("META-INF/"):
            continue
        if name not in listed:
            check.fail(f"{label}: file is not covered by checksums: {name}")

    for name, digest in listed.items():
        member = actual.get(name)
        if member is None:
            check.fail(f"{label}: listed file is missing or not a regular file: {name}")
            continue
        if digest is None:
            continue
        actual_digest = hashlib.sha256(read_member(outer, member)).hexdigest()
        if actual_digest != digest:
            check.fail(
                f"{label}: sha256 mismatch for {name} "
                f"(manifest {digest!r}, actual {actual_digest!r})"
            )


def verify_signature(
    check: Checker,
    cert_path: Path,
    outer: tarfile.TarFile,
    outer_members: list[tarfile.TarInfo],
) -> None:
    label = "signed fpk"
    try:
        cert_data = cert_path.read_bytes()
    except OSError as error:
        check.fail(f"{label}: cannot read certificate {cert_path}: {error}")
        return
    cert_der = certificate_der(check, cert_data, f"{label}: --cert {cert_path}")
    if cert_der is None:
        return

    sig_member = require_outer_file(check, outer_members, "META-INF/signature.json", label)
    dev_member = require_outer_file(check, outer_members, "META-INF/developer.crt", label)
    sums_member = require_outer_file(check, outer_members, "META-INF/checksums.json", label)
    if sig_member is None or dev_member is None or sums_member is None:
        return

    dev_der = certificate_der(
        check,
        read_member(outer, dev_member),
        f"{label}: META-INF/developer.crt",
        require_pem=True,
    )
    if dev_der is not None and dev_der != cert_der:
        check.fail(f"{label}: META-INF/developer.crt does not match --cert certificate (DER)")

    checksums_raw = read_member(outer, sums_member)
    verify_checksums(check, outer, outer_members, checksums_raw)

    try:
        signature_data = json.loads(read_member(outer, sig_member).decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        check.fail(f"{label}: META-INF/signature.json is invalid JSON: {error}")
        return
    if not isinstance(signature_data, dict):
        check.fail(f"{label}: META-INF/signature.json must be an object")
        return
    if type(signature_data.get("version")) is not int or signature_data.get("version") != SIGNATURE_VERSION:
        check.fail(
            f"{label}: signature.json version must be 1, "
            f"got {signature_data.get('version')!r}"
        )
    if signature_data.get("algorithm") != SIGNATURE_ALGORITHM:
        check.fail(
            f"{label}: signature.json algorithm must be {SIGNATURE_ALGORITHM!r}, "
            f"got {signature_data.get('algorithm')!r}"
        )
    cert_sha256 = hashlib.sha256(cert_der).hexdigest()
    declared_sha256 = signature_data.get("certificate_sha256")
    if not isinstance(declared_sha256, str) or declared_sha256 != cert_sha256:
        check.fail(
            f"{label}: signature.json certificate_sha256 does not match --cert "
            f"(expected {cert_sha256!r}, got {declared_sha256!r})"
        )
    payload_sha256 = declared_sha256 if isinstance(declared_sha256, str) else cert_sha256

    signature_text = signature_data.get("signature")
    signature_bytes: bytes | None = None
    if not isinstance(signature_text, str) or not signature_text:
        check.fail(f"{label}: signature.json signature must be a non-empty base64 string")
    else:
        try:
            signature_bytes = base64.b64decode(signature_text, validate=True)
        except (binascii.Error, ValueError) as error:
            check.fail(f"{label}: signature.json signature is not valid base64: {error}")
        else:
            if not signature_bytes:
                check.fail(f"{label}: signature.json signature is empty")
                signature_bytes = None
    if signature_bytes is None:
        return

    public_key = run_openssl(
        check,
        ["x509", "-inform", "DER", "-pubkey", "-noout"],
        f"{label}: trusted certificate",
        cert_der,
    )
    if public_key is None:
        return
    if run_openssl(
        check,
        ["rsa", "-pubin", "-noout"],
        f"{label}: certificate public key must be RSA",
        public_key,
    ) is None:
        return

    with tempfile.TemporaryDirectory() as directory:
        temp = Path(directory)
        key_path = temp / "public.pem"
        sig_path = temp / "signature.bin"
        try:
            key_path.write_bytes(public_key)
            sig_path.write_bytes(signature_bytes)
        except OSError as error:
            check.fail(f"{label}: cannot prepare openssl input: {error}")
            return
        payload = SIGNATURE_PREFIX + payload_sha256.encode("utf-8") + b"\n" + checksums_raw
        run_openssl(
            check,
            [
                "dgst",
                "-sha256",
                "-verify",
                str(key_path),
                "-signature",
                str(sig_path),
            ],
            f"{label}: META-INF/signature.json RSA-SHA256 signature",
            payload,
        )


def read_manifest(text: str) -> dict[str, str]:
    values: dict[str, str] = {}
    for line in text.splitlines():
        line = line.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        values[key.strip()] = value.strip()
    return values


def check_manifest(check: Checker, text: str, version: str, label: str) -> None:
    manifest = read_manifest(text)
    if manifest.get("version") != version:
        check.fail(f"{label}: manifest version is {manifest.get('version')!r}, expected {version!r}")
    if manifest.get("appname") != "supcraft":
        check.fail(f"{label}: manifest appname must stay 'supcraft', got {manifest.get('appname')!r}")
    if manifest.get("platform") != "x86":
        check.fail(f"{label}: manifest platform must stay 'x86', got {manifest.get('platform')!r}")


def check_csproj(check: Checker, path: Path, version: str) -> None:
    if not path.is_file():
        check.fail(f"csproj not found: {path}")
        return
    try:
        root = ET.parse(path).getroot()
    except ET.ParseError as error:
        check.fail(f"csproj is not valid XML: {error}")
        return
    props: dict[str, str] = {}
    for element in root.iter():
        tag = element.tag.rsplit("}", 1)[-1]
        if tag in ("Version", "AssemblyVersion", "FileVersion"):
            props[tag] = (element.text or "").strip()
    if props.get("Version") != version:
        check.fail(f"csproj Version is {props.get('Version')!r}, expected {version!r}")
    expected_assembly = f"{version}.0"
    if props.get("AssemblyVersion") != expected_assembly:
        check.fail(f"csproj AssemblyVersion is {props.get('AssemblyVersion')!r}, expected {expected_assembly!r}")
    if props.get("FileVersion") != expected_assembly:
        check.fail(f"csproj FileVersion is {props.get('FileVersion')!r}, expected {expected_assembly!r}")


def check_toolchain(check: Checker, text: str, label: str) -> None:
    try:
        data = json.loads(text)
    except json.JSONDecodeError as error:
        check.fail(f"{label}: toolchain.json is invalid JSON: {error}")
        return
    if not isinstance(data, dict):
        check.fail(f"{label}: toolchain.json must be an object")
        return
    for key, expected in TOOLCHAIN.items():
        if data.get(key) != expected:
            check.fail(f"{label}: toolchain.json {key} is {data.get(key)!r}, expected {expected!r}")
    for value in data.values():
        if isinstance(value, str) and (value.startswith("/") or ".." in value.split("/")):
            check.fail(f"{label}: toolchain.json must use relative paths, got {value!r}")


def check_gateway_config(check: Checker, text: str, label: str) -> None:
    try:
        data = json.loads(text)
        entry = data[".url"]["supcraft.main"]
    except (json.JSONDecodeError, KeyError, TypeError) as error:
        check.fail(f"{label}: invalid ui/config: {error}")
        return
    if entry.get("gatewayPrefix") != "/app/supcraft":
        check.fail(f"{label}: gatewayPrefix changed to {entry.get('gatewayPrefix')!r}")
    if entry.get("gatewaySocket") != "app.sock":
        check.fail(f"{label}: gatewaySocket changed to {entry.get('gatewaySocket')!r}")
    if entry.get("url") != "/app/supcraft":
        check.fail(f"{label}: gateway url changed to {entry.get('url')!r}")


def check_wrapper_script(check: Checker, text: str, label: str, target: str) -> None:
    if text.startswith("#!") is False:
        check.fail(f"{label}: needs a shebang")
    if "LD_LIBRARY_PATH" not in text or target not in text or "exec" not in text:
        check.fail(f"{label}: must scope LD_LIBRARY_PATH and exec {target}")


def check_render_script(check: Checker, text: str, label: str) -> None:
    check_wrapper_script(check, text, label, "ass2bdnxml")


def check_encode_script(check: Checker, text: str, label: str) -> None:
    check_wrapper_script(check, text, label, "super/super-cli")


def check_mux_script(check: Checker, text: str, label: str) -> None:
    if not text.startswith("#!/bin/sh"):
        check.fail(f"{label}: must use #!/bin/sh")
    check_wrapper_script(check, text, label, "mkvtoolnix/mkvmerge")
    if not re.search(r"(?m)^\s*unset\s+TRIM_API_TOKEN(?:\s|$)", text):
        check.fail(f"{label}: must clear TRIM_API_TOKEN")
    if not re.search(r"LD_LIBRARY_PATH\s*=\s*[\"']?[^\n]*mkvtoolnix/lib", text):
        check.fail(f"{label}: LD_LIBRARY_PATH must point to mkvtoolnix/lib")
    if re.search(r"LD_LIBRARY_PATH\s*=\s*[^\n]*\$\{?LD_LIBRARY_PATH", text):
        check.fail(f"{label}: must not inherit external LD_LIBRARY_PATH")
    for name in ("LC_ALL", "LANG"):
        if not re.search(rf"""\b{name}\s*=\s*["']?C\.UTF-8""", text):
            check.fail(f"{label}: must set {name}=C.UTF-8")
    if not re.search(r"(?m)^\s*(?:export\s+)?LOCPATH\s*=", text):
        check.fail(f"{label}: must set LOCPATH")
    if not re.search(r"--command-line-charset\s+UTF-8(?:\s|$)", text):
        check.fail(f"{label}: must pass --command-line-charset UTF-8")
    if '"$@"' not in text:
        check.fail(f"{label}: must forward arguments unchanged")


def check_elf(check: Checker, head: bytes, label: str) -> None:
    if head[:4] != ELF_MAGIC:
        check.fail(f"{label}: expected a Linux ELF file")
        return
    if len(head) < 20:
        check.fail(f"{label}: truncated ELF header")
        return
    if head[4] != 2:
        check.fail(f"{label}: expected a 64-bit ELF file")
    if head[5] != 1:
        check.fail(f"{label}: expected a little-endian ELF file")
    machine = int.from_bytes(head[18:20], "little")
    if machine != ELF_MACHINE_X86_64:
        check.fail(f"{label}: expected an x86_64 ELF file (machine {ELF_MACHINE_X86_64}), got {machine}")


def check_font(check: Checker, head: bytes, label: str) -> None:
    if head[:4] not in FONT_MAGICS:
        check.fail(f"{label}: does not look like a TrueType/OpenType font")


def file_mode(path: Path) -> int:
    return stat.S_IMODE(path.stat().st_mode)


def read_head(path: Path, size: int = 20) -> bytes:
    with path.open("rb") as handle:
        return handle.read(size)


def check_stage_exec(check: Checker, path: Path, allow_missing_exec: bool) -> None:
    if not path.is_file() or allow_missing_exec:
        return
    mode = file_mode(path)
    if (mode & 0o111) == 0:
        check.fail(f"missing executable bit: {path}")
    if mode & 0o6000:
        check.fail(f"setuid/setgid bit is not allowed: {path}")
    if mode & 0o002:
        check.fail(f"world-writable mode is not allowed: {path}")


def check_stage_file(check: Checker, root: Path, relative: str, allow_missing_exec: bool = False) -> Path | None:
    path = root / relative
    if path.is_symlink():
        target = os.readlink(path)
        if os.path.isabs(target):
            check.fail(f"absolute symlink is not portable: {relative} -> {target}")
        if not path.exists():
            check.fail(f"dangling symlink: {relative} -> {target}")
            return None
    if not path.is_file():
        check.fail(f"required file missing: {relative}")
        return None
    if path.stat().st_size == 0:
        check.fail(f"required file is empty: {relative}")
    if not allow_missing_exec:
        mode = file_mode(path)
        if mode & 0o6000 or mode & 0o002:
            check.fail(f"insecure permissions on {relative}: {oct(mode)}")
    return path


def validate_fs_symlinks(check: Checker, root: Path) -> None:
    root_real = root.resolve()
    for dirpath, dirnames, filenames in os.walk(root, followlinks=False):
        for name in list(dirnames) + list(filenames):
            path = Path(dirpath) / name
            if not path.is_symlink():
                continue
            relative = path.relative_to(root).as_posix()
            target = os.readlink(path)
            if os.path.isabs(target):
                check.fail(f"absolute symlink is not portable: {relative} -> {target}")
            if not path.exists():
                check.fail(f"dangling symlink: {relative} -> {target}")
                continue
            resolved = Path(os.path.realpath(path))
            try:
                resolved.relative_to(root_real)
            except ValueError:
                check.fail(f"symlink escapes package root: {relative} -> {target}")


def check_stage_quantizer_link(check: Checker, root: Path, label: str) -> None:
    soname_rel = f"app/tools/{QUANTIZER_SONAME}"
    link_rel = f"app/tools/{QUANTIZER_LINK}"
    soname_path = root / soname_rel
    link_path = root / link_rel
    if soname_path.is_symlink():
        check.fail(f"{label}: {QUANTIZER_SONAME} must be a regular file, not a symlink")
    elif not soname_path.is_file():
        check.fail(f"{label}: missing required file: app/tools/{QUANTIZER_SONAME}")
    if not link_path.is_symlink():
        check.fail(f"{label}: app/tools/{QUANTIZER_LINK} must be a relative symlink to libimagequant.so.0")
        return
    target = os.readlink(link_path)
    if os.path.isabs(target):
        check.fail(f"{label}: absolute symlink is not portable: app/tools/{QUANTIZER_LINK} -> {target}")
        return
    resolved = posixpath.normpath(posixpath.join(posixpath.dirname(link_rel), target))
    if resolved != soname_rel:
        check.fail(f"{label}: app/tools/{QUANTIZER_LINK} must point to libimagequant.so.0, got {target!r}")
    if not link_path.exists():
        check.fail(f"{label}: dangling symlink: app/tools/{QUANTIZER_LINK} -> {target}")


def check_tar_quantizer_link(check: Checker, entries: dict[str, tarfile.TarInfo], label: str) -> None:
    soname_name = f"tools/{QUANTIZER_SONAME}"
    link_name = f"tools/{QUANTIZER_LINK}"
    soname_member = entries.get(soname_name)
    if soname_member is None:
        check.fail(f"{label}: missing {soname_name}")
    elif not soname_member.isfile():
        check.fail(f"{label}: {soname_name} must be a regular file")
    link_member = entries.get(link_name)
    if link_member is None:
        check.fail(f"{label}: missing {link_name}")
        return
    if not link_member.issym():
        check.fail(f"{label}: {link_name} must be a relative symlink to libimagequant.so.0")
        return
    target = link_member.linkname
    if os.path.isabs(target) or target.startswith("/"):
        check.fail(f"{label}: absolute symlink is not portable: {link_name} -> {target}")
        return
    resolved = posixpath.normpath(posixpath.join(posixpath.dirname(link_name), target))
    if resolved != soname_name:
        check.fail(f"{label}: {link_name} must point to libimagequant.so.0, got {target!r}")
    if not tar_path_exists(entries, resolved):
        check.fail(f"{label}: dangling symlink {link_name} -> {target}")


def verify_stage(args: argparse.Namespace) -> int:
    check = Checker()
    root = Path(args.path).resolve()
    if not root.is_dir():
        print(f"error: staging directory not found: {root}", file=sys.stderr)
        return 1
    allow = bool(args.allow_missing_exec)

    manifest_path = check_stage_file(check, root, "manifest")
    if manifest_path:
        check_manifest(check, manifest_path.read_text(encoding="utf-8"), args.version, "stage")
    check_csproj(check, Path(args.csproj), args.version)

    # No stale package output may be inside a fresh staging tree.
    for fpk in root.rglob("*.fpk"):
        check.fail(f"stale fpk inside staging tree: {fpk.relative_to(root)}")

    cmd_dir = root / "cmd"
    cmd_entries = sorted(cmd_dir.glob("*")) if cmd_dir.is_dir() else []
    if not cmd_dir.is_dir():
        check.fail("required directory missing: cmd")
    for name in cmd_entries:
        if not name.is_file():
            check.fail(f"cmd entry is not a regular file: {name.relative_to(root)}")
        check_stage_exec(check, name, allow)

    ui_config = check_stage_file(check, root, "app/ui/config")
    if ui_config:
        check_gateway_config(check, ui_config.read_text(encoding="utf-8"), "stage")

    server = check_stage_file(check, root, "app/bin/SupCraft.Server", allow)
    if server:
        check_elf(check, read_head(server), "stage app/bin/SupCraft.Server")
        check_stage_exec(check, server, allow)
    dll = check_stage_file(check, root, "app/bin/SupCraft.Server.dll", allow)
    if dll:
        pass

    index = check_stage_file(check, root, "app/www/index.html", allow)
    if index:
        pass

    www_dir = root / "app/www"
    if not www_dir.is_dir():
        check.fail("stage: missing app/www directory")
    else:
        for error in web_assets.verify_directory(www_dir):
            check.fail(f"stage: {error}")

    font = check_stage_file(check, root, STAGE_FONT_NAME, allow)
    if font:
        if font.stat().st_size < 1024 * 1024:
            check.fail(f"built-in font is unexpectedly small: {STAGE_FONT_NAME}")
        check_font(check, read_head(font), f"stage {STAGE_FONT_NAME}")

    toolchain = check_stage_file(check, root, "app/tools/toolchain.json", allow)
    if toolchain:
        check_toolchain(check, toolchain.read_text(encoding="utf-8"), "stage")

    render = check_stage_file(check, root, "app/tools/render.sh", allow)
    if render:
        check_render_script(check, render.read_text(encoding="utf-8"), "stage render.sh")
        check_stage_exec(check, render, allow)

    encode = check_stage_file(check, root, "app/tools/encode.sh", allow)
    if encode:
        check_encode_script(check, encode.read_text(encoding="utf-8"), "stage encode.sh")
        check_stage_exec(check, encode, allow)

    mux = check_stage_file(check, root, "app/tools/mux.sh", allow)
    if mux:
        check_mux_script(check, mux.read_text(encoding="utf-8"), "stage mux.sh")
        check_stage_exec(check, mux, allow)

    mkvmerge = check_stage_file(check, root, "app/tools/mkvtoolnix/mkvmerge", allow)
    if mkvmerge:
        check_elf(check, read_head(mkvmerge), "stage app/tools/mkvtoolnix/mkvmerge")
        check_stage_exec(check, mkvmerge, allow)

    mkv_locale = check_stage_file(check, root, f"app/{MKVTOOLNIX_LOCALE_FILE}", allow)
    if mkv_locale:
        if mkv_locale.stat().st_size == 0:
            check.fail(f"stage: locale file is empty: {MKVTOOLNIX_LOCALE_FILE}")

    mkv_lib_dir = root / "app" / MKVTOOLNIX_DIR / "lib"
    if not mkv_lib_dir.is_dir():
        check.fail("stage: missing app/tools/mkvtoolnix/lib directory")
    else:
        mkv_libs = sorted(
            path.relative_to(root).as_posix()
            for path in mkv_lib_dir.iterdir()
            if fnmatch.fnmatchcase(path.name, "*.so*")
        )
        if not mkv_libs:
            check.fail("stage: missing app/tools/mkvtoolnix/lib/*.so*")
        for relative in mkv_libs:
            lib = check_stage_file(check, root, relative, allow)
            if lib:
                check_elf(check, read_head(lib), f"stage {relative}")
    for relative in MKVTOOLNIX_LIBS:
        relative_path = f"app/{MKVTOOLNIX_DIR}/{relative}"
        if not (root / relative_path).exists():
            check.fail(f"stage: missing required file: {relative_path}")

    renderer = check_stage_file(check, root, "app/tools/ass2bdnxml", allow)
    if renderer:
        check_elf(check, read_head(renderer), "stage app/tools/ass2bdnxml")
        check_stage_exec(check, renderer, allow)

    encoder = check_stage_file(check, root, "app/tools/super/super-cli", allow)
    if encoder:
        check_elf(check, read_head(encoder), "stage app/tools/super/super-cli")
        check_stage_exec(check, encoder, allow)

    for relative in REQUIRED_LIBS:
        lib = check_stage_file(check, root, f"app/tools/{relative}", allow)
        if lib:
            check_elf(check, read_head(lib), f"stage app/tools/{relative}")

    check_stage_quantizer_link(check, root, "stage")
    validate_fs_symlinks(check, root)
    return check.finish()


def tar_entries(archive: tarfile.TarFile):  # type: ignore[no-untyped-def]
    return {normalize_name(member.name): member for member in archive.getmembers()}


def tar_path_exists(entries: dict[str, tarfile.TarInfo], path: str) -> bool:
    path = path.rstrip("/")
    if path in ("", "."):
        return True
    if path in entries:
        return True
    prefix = path + "/"
    return any(name.startswith(prefix) for name in entries)


def validate_tar_symlinks(check: Checker, entries: dict[str, tarfile.TarInfo], label: str) -> None:
    for name, member in entries.items():
        if member.issym():
            target = member.linkname
            if os.path.isabs(target) or target.startswith("/"):
                check.fail(f"{label}: absolute symlink {name} -> {target}")
                continue
            resolved = posixpath.normpath(posixpath.join(posixpath.dirname(name), target))
            if resolved == ".." or resolved.startswith("../"):
                check.fail(f"{label}: symlink escapes package root: {name} -> {target}")
                continue
            seen = {name}
            current = resolved
            while True:
                if not tar_path_exists(entries, current):
                    check.fail(f"{label}: dangling symlink {name} -> {target}")
                    break
                target_member = entries.get(current)
                if target_member is None or not target_member.issym():
                    break
                if current in seen:
                    check.fail(f"{label}: symlink loop at {name}")
                    break
                seen.add(current)
                next_target = target_member.linkname
                if os.path.isabs(next_target) or next_target.startswith("/"):
                    check.fail(f"{label}: absolute symlink {current} -> {next_target}")
                    break
                current = posixpath.normpath(posixpath.join(posixpath.dirname(current), next_target))
                if current == ".." or current.startswith("../"):
                    check.fail(f"{label}: symlink escapes package root: {current}")
                    break
        elif member.islnk():
            target = normalize_name(member.linkname)
            if member.linkname.startswith("/") or target == ".." or target.startswith("../"):
                check.fail(f"{label}: hardlink escapes package root: {name} -> {member.linkname}")
            elif not tar_path_exists(entries, target):
                check.fail(f"{label}: dangling hardlink {name} -> {member.linkname}")


def check_tar_modes(
    check: Checker,
    entries: dict[str, tarfile.TarInfo],
    label: str,
    allow_signed_symlink_modes: bool = False,
) -> None:
    for name, member in entries.items():
        expected = expected_mode(member)
        actual = member.mode & 0o7777
        if allow_signed_symlink_modes and member.issym() and actual in (0o755, 0o777):
            continue
        if actual != expected:
            check.fail(f"{label}: {name or '.'} has mode {oct(actual)}, expected {oct(expected)}")


def read_member(archive: tarfile.TarFile, member: tarfile.TarInfo) -> bytes:
    handle = archive.extractfile(member)
    return handle.read() if handle is not None else b""


def resolve_tar_member(entries: dict[str, tarfile.TarInfo], member: tarfile.TarInfo) -> tarfile.TarInfo | None:
    current: tarfile.TarInfo | None = member
    seen: set[str] = set()
    while current is not None and current.issym():
        name = normalize_name(current.name)
        if name in seen:
            return None
        seen.add(name)
        target = current.linkname
        if os.path.isabs(target) or target.startswith("/"):
            return None
        resolved = posixpath.normpath(posixpath.join(posixpath.dirname(name), target))
        current = entries.get(resolved)
    return current


def require_tar_file(
    check: Checker,
    entries: dict[str, tarfile.TarInfo],
    name: str,
    label: str,
    allow_symlink: bool = False,
) -> tarfile.TarInfo | None:
    member = entries.get(name)
    if member is None:
        check.fail(f"{label}: missing {name}")
        return None
    if member.isfile():
        return member
    if allow_symlink and member.issym():
        target = resolve_tar_member(entries, member)
        if target is not None and target.isfile():
            return target
        check.fail(f"{label}: {name} is a symlink that does not resolve to a regular file")
        return None
    check.fail(f"{label}: {name} is not a regular file")
    return None


def require_tar_dir(check: Checker, entries: dict[str, tarfile.TarInfo], name: str, label: str) -> None:
    member = entries.get(name)
    if member is not None and member.isdir():
        return
    if any(entry.startswith(name + "/") for entry in entries):
        return
    check.fail(f"{label}: missing {name}/ directory")


def verify_fpk(args: argparse.Namespace) -> int:
    check = Checker()
    path = Path(args.path)
    if not path.is_file():
        print(f"error: fpk not found: {path}", file=sys.stderr)
        return 1
    cert_path = Path(args.cert) if args.cert is not None else None
    if cert_path is not None and not cert_path.is_file():
        print(f"error: certificate not found: {cert_path}", file=sys.stderr)
        return 1
    try:
        with tarfile.open(path, "r:gz") as outer:
            outer_members = outer.getmembers()
            for member in outer_members:
                name = normalize_name(member.name)
                if cert_path is None and (
                    name.startswith("META-INF/signature") or name.startswith("META-INF/developer")
                ):
                    check.fail("fpk must be unsigned (run fnpack build --nosign)")
            outer_entries = {normalize_name(member.name): member for member in outer_members}
            if cert_path is not None:
                verify_signature(check, cert_path, outer, outer_members)
            check_tar_modes(check, outer_entries, "outer tar")
            validate_tar_symlinks(check, outer_entries, "outer tar")

            for name in outer_entries:
                if name == "app" or name.startswith("app/"):
                    check.fail(f"outer tar: unexpected app/ path: {name}")

            manifest_members = [
                member for member in outer_members if normalize_name(member.name) == "manifest"
            ]
            if len(manifest_members) != 1:
                check.fail(
                    "outer tar: expected exactly one manifest, "
                    f"found {len(manifest_members)}"
                )
            checksum_value = None
            manifest_entry = require_tar_file(check, outer_entries, "manifest", "outer tar")
            if manifest_entry:
                manifest_text = read_member(outer, manifest_entry).decode("utf-8", "replace")
                check_manifest(check, manifest_text, args.version, "fpk")
                checksum_lines = []
                for line in manifest_text.splitlines():
                    stripped = line.strip()
                    if stripped and not stripped.startswith("#") and "=" in stripped:
                        if stripped.split("=", 1)[0].strip() == "checksum":
                            checksum_lines.append(line)
                if len(checksum_lines) != 1:
                    check.fail(
                        "fpk manifest: expected exactly one checksum, "
                        f"found {len(checksum_lines)}"
                    )
                else:
                    checksum_value = checksum_lines[0].split("=", 1)[1].strip().lower()

            cmd_main = require_tar_file(check, outer_entries, "cmd/main", "outer tar")
            if cmd_main:
                pass

            require_tar_dir(check, outer_entries, "config", "outer tar")

            app_members = [
                member for member in outer_members if normalize_name(member.name) == "app.tgz"
            ]
            if len(app_members) != 1:
                check.fail(
                    "outer tar: expected exactly one app.tgz, "
                    f"found {len(app_members)}"
                )
            app_member = outer_entries.get("app.tgz")
            if app_member is None:
                check.fail("outer tar: missing app.tgz")
                return check.finish()
            if not app_member.isfile():
                check.fail("outer tar: app.tgz is not a regular file")
                return check.finish()
            inner_data = read_member(outer, app_member)
            expected_checksum = hashlib.md5(inner_data).hexdigest()
            if checksum_value is not None and checksum_value != expected_checksum:
                check.fail(
                    "fpk manifest: checksum does not match app.tgz "
                    f"(manifest {checksum_value!r}, actual {expected_checksum!r})"
                )
    except (tarfile.TarError, OSError, EOFError) as error:
        print(f"error: cannot read fpk archive: {error}", file=sys.stderr)
        return 1

    try:
        with tarfile.open(fileobj=io.BytesIO(inner_data), mode="r:gz") as inner:
            inner_members = inner.getmembers()
            entries = {normalize_name(member.name): member for member in inner_members}
            check_tar_modes(
                check,
                entries,
                "inner app.tgz",
                allow_signed_symlink_modes=cert_path is not None,
            )
            validate_tar_symlinks(check, entries, "inner app.tgz")

            for name in entries:
                if name == "app" or name.startswith("app/"):
                    check.fail(f"inner app.tgz: unexpected app/ prefix: {name}")

            for directory in ("bin", "www", "ui", "tools", "fonts"):
                require_tar_dir(check, entries, directory, "inner app.tgz")

            ui_entry = require_tar_file(check, entries, "ui/config", "inner app.tgz")
            if ui_entry:
                check_gateway_config(check, read_member(inner, ui_entry).decode("utf-8", "replace"), "fpk")

            server_entry = require_tar_file(check, entries, "bin/SupCraft.Server", "inner app.tgz")
            if server_entry:
                data = read_member(inner, server_entry)
                check_elf(check, data[:20], "fpk bin/SupCraft.Server")

            www_entry = require_tar_file(check, entries, "www/index.html", "inner app.tgz")
            if www_entry and len(read_member(inner, www_entry)) == 0:
                check.fail("inner app.tgz: www/index.html is empty")

            www_files: dict[str, bytes | None] = {}
            for name, member in entries.items():
                if not name.startswith("www/"):
                    continue
                relative = name[len("www/"):]
                if member.isfile():
                    www_files[relative] = read_member(inner, member)
                elif not member.isdir():
                    www_files[relative] = None
            for error in web_assets.verify_files(www_files):
                check.fail(f"fpk inner app.tgz: {error}")

            font_entry = require_tar_file(check, entries, INNER_FONT_NAME, "inner app.tgz")
            if font_entry:
                if font_entry.size < 1024 * 1024:
                    check.fail(f"inner app.tgz: built-in font is unexpectedly small: {INNER_FONT_NAME}")
                handle = inner.extractfile(font_entry)
                head = handle.read(4) if handle is not None else b""
                check_font(check, head, f"fpk {INNER_FONT_NAME}")

            toolchain_entry = require_tar_file(check, entries, "tools/toolchain.json", "inner app.tgz")
            if toolchain_entry:
                check_toolchain(check, read_member(inner, toolchain_entry).decode("utf-8", "replace"), "fpk")

            render_entry = require_tar_file(check, entries, "tools/render.sh", "inner app.tgz")
            if render_entry:
                check_render_script(check, read_member(inner, render_entry).decode("utf-8", "replace"), "fpk render.sh")

            encode_entry = require_tar_file(check, entries, "tools/encode.sh", "inner app.tgz")
            if encode_entry:
                check_encode_script(check, read_member(inner, encode_entry).decode("utf-8", "replace"), "fpk encode.sh")

            mux_entry = require_tar_file(check, entries, "tools/mux.sh", "inner app.tgz")
            if mux_entry:
                check_mux_script(check, read_member(inner, mux_entry).decode("utf-8", "replace"), "fpk mux.sh")

            mkvmerge_entry = require_tar_file(
                check, entries, "tools/mkvtoolnix/mkvmerge", "inner app.tgz", allow_symlink=True
            )
            if mkvmerge_entry:
                data = read_member(inner, mkvmerge_entry)
                check_elf(check, data[:20], "fpk tools/mkvtoolnix/mkvmerge")

            mkv_locale_entry = require_tar_file(
                check, entries, MKVTOOLNIX_LOCALE_FILE, "inner app.tgz", allow_symlink=True
            )
            if mkv_locale_entry:
                if len(read_member(inner, mkv_locale_entry)) == 0:
                    check.fail(f"inner app.tgz: locale file is empty: {MKVTOOLNIX_LOCALE_FILE}")

            mkv_lib_names = sorted(
                name
                for name in entries
                if name.startswith(MKVTOOLNIX_LIB_PREFIX)
                and "/" not in name[len(MKVTOOLNIX_LIB_PREFIX):]
                and fnmatch.fnmatchcase(posixpath.basename(name), "*.so*")
            )
            if not mkv_lib_names:
                check.fail("inner app.tgz: missing tools/mkvtoolnix/lib/*.so*")
            for name in mkv_lib_names:
                lib_entry = require_tar_file(check, entries, name, "inner app.tgz", allow_symlink=True)
                if lib_entry:
                    data = read_member(inner, lib_entry)
                    if not data:
                        check.fail(f"inner app.tgz: shared library is empty: {name}")
                    else:
                        check_elf(check, data[:20], f"fpk {name}")
            for relative in MKVTOOLNIX_LIBS:
                name = f"{MKVTOOLNIX_DIR}/{relative}"
                if name not in entries:
                    check.fail(f"inner app.tgz: missing {name}")

            renderer_entry = require_tar_file(check, entries, "tools/ass2bdnxml", "inner app.tgz")
            if renderer_entry:
                data = read_member(inner, renderer_entry)
                check_elf(check, data[:20], "fpk tools/ass2bdnxml")

            encoder_entry = require_tar_file(check, entries, "tools/super/super-cli", "inner app.tgz", allow_symlink=True)
            if encoder_entry:
                data = read_member(inner, encoder_entry)
                check_elf(check, data[:20], "fpk tools/super/super-cli")

            for relative in REQUIRED_LIBS:
                name = f"tools/{relative}"
                lib_entry = require_tar_file(check, entries, name, "inner app.tgz", allow_symlink=True)
                if lib_entry:
                    data = read_member(inner, lib_entry)
                    check_elf(check, data[:20], f"fpk {name}")

            check_tar_quantizer_link(check, entries, "inner app.tgz")
    except (tarfile.TarError, OSError, EOFError) as error:
        print(f"error: cannot read inner app.tgz: {error}", file=sys.stderr)
        return 1

    return check.finish()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)

    stage = subparsers.add_parser("stage")
    stage.add_argument("path")
    stage.add_argument("--version", required=True)
    stage.add_argument("--csproj", required=True)
    stage.add_argument("--allow-missing-exec", action="store_true")
    stage.set_defaults(func=verify_stage)

    fpk = subparsers.add_parser("fpk")
    fpk.add_argument("path")
    fpk.add_argument("--version", required=True)
    fpk.add_argument("--cert", help="developer certificate; require and verify a signed FPK")
    fpk.set_defaults(func=verify_fpk)

    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
