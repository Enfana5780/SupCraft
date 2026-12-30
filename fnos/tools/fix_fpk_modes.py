#!/usr/bin/env python3
"""Normalize executable bits inside an fnOS fpk built on Windows.

fnpack reads NTFS mode bits as 0666/0777, which makes cmd/main and the .NET
apphost non-executable after installation. This script rewrites the inner
app.tgz and/or outer tar with POSIX modes only when their entries are not
already correct. It refuses to touch signed packages.
"""
from __future__ import annotations

import copy
import hashlib
import io
import os
import stat
import sys
import tarfile
from pathlib import Path

EXECUTABLE_NAMES = {
    "bin/SupCraft.Server",
    "app/bin/SupCraft.Server",
    "tools/ass2bdnxml",
    "app/tools/ass2bdnxml",
    "tools/render.sh",
    "app/tools/render.sh",
    "tools/encode.sh",
    "app/tools/encode.sh",
    "tools/mux.sh",
    "app/tools/mux.sh",
    "tools/super/super-cli",
    "app/tools/super/super-cli",
    "tools/mkvtoolnix/mkvmerge",
    "app/tools/mkvtoolnix/mkvmerge",
}


def normalize_name(name: str) -> str:
    while name.startswith("./"):
        name = name[2:]
    return name.rstrip("/") or "."


def mode_for(name: str, is_dir: bool, is_symlink: bool = False) -> int:
    if is_symlink:
        return 0o777
    if is_dir:
        return 0o755
    name = normalize_name(name)
    if name.startswith("cmd/") or "/cmd/" in name:
        return 0o755
    if name in EXECUTABLE_NAMES or any(name.endswith("/" + entry) for entry in EXECUTABLE_NAMES):
        return 0o755
    return 0o644


def expected_mode(member: tarfile.TarInfo) -> int:
    return mode_for(member.name, member.isdir(), member.issym())


def modes_match(members: list[tarfile.TarInfo]) -> bool:
    return all((member.mode & 0o7777) == expected_mode(member) for member in members)


def rewrite_inner(data: bytes) -> bytes:
    entries: list[tuple[tarfile.TarInfo, bytes | None]] = []
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as archive:
        for member in archive.getmembers():
            body = archive.extractfile(member).read() if member.isfile() else None
            updated = copy.copy(member)
            updated.mode = expected_mode(member)
            entries.append((updated, body))
    output = io.BytesIO()
    with tarfile.open(fileobj=output, mode="w:gz", format=tarfile.GNU_FORMAT) as archive:
        for member, body in entries:
            if body is not None:
                member.size = len(body)
                archive.addfile(member, io.BytesIO(body))
            else:
                archive.addfile(member)
    return output.getvalue()


def apply_stage_modes(root: Path) -> int:
    if os.name != "posix":
        print("--stage requires a POSIX host", file=sys.stderr)
        return 1
    if not root.is_dir():
        print(f"staging directory not found: {root}", file=sys.stderr)
        return 1
    for dirpath, dirnames, filenames in os.walk(root, followlinks=False):
        base = Path(dirpath)
        for name in dirnames + filenames:
            path = base / name
            if path.is_symlink():
                continue
            info = path.lstat()
            relative = path.relative_to(root).as_posix()
            mode = mode_for(relative, stat.S_ISDIR(info.st_mode), False)
            os.chmod(path, mode)
    print(f"normalized stage modes: {root}")
    return 0


def manifest_checksum_lines(lines: list[str]) -> list[int]:
    matches: list[int] = []
    for index, line in enumerate(lines):
        raw = line.rstrip("\r\n")
        stripped = raw.strip()
        if not stripped or stripped.startswith("#") or "=" not in stripped:
            continue
        key, _ = stripped.split("=", 1)
        if key.strip() == "checksum":
            matches.append(index)
    return matches


def update_manifest_checksum(text: str, digest: str) -> str:
    lines = text.splitlines(keepends=True)
    indexes = manifest_checksum_lines(lines)
    if len(indexes) != 1:
        raise ValueError("manifest must contain exactly one checksum")
    index = indexes[0]
    line = lines[index]
    raw = line.rstrip("\r\n")
    ending = line[len(raw):]
    head, sep, tail = raw.partition("=")
    lead = tail[: len(tail) - len(tail.lstrip())]
    trail = tail[len(tail.rstrip()):]
    lines[index] = f"{head}{sep}{lead}{digest}{trail}{ending}"
    return "".join(lines)


def fix_package(source: Path) -> int:
    temp = source.with_name(source.name + ".modes.tmp")
    try:
        with tarfile.open(source, "r:gz") as archive:
            members = archive.getmembers()
            for member in members:
                name = normalize_name(member.name)
                if name.startswith("META-INF/signature") or name.startswith("META-INF/developer"):
                    print("refusing to modify a signed package", file=sys.stderr)
                    return 1
            manifest_members = [m for m in members if normalize_name(m.name) == "manifest"]
            if len(manifest_members) != 1 or not manifest_members[0].isfile():
                print("manifest missing or duplicated", file=sys.stderr)
                return 1
            app_members = [m for m in members if normalize_name(m.name) == "app.tgz"]
            if len(app_members) != 1 or not app_members[0].isfile():
                print("app.tgz missing or duplicated", file=sys.stderr)
                return 1
            app_member = app_members[0]
            inner_data = archive.extractfile(app_member).read()
            with tarfile.open(fileobj=io.BytesIO(inner_data), mode="r:gz") as inner:
                inner_members = inner.getmembers()

            inner_ok = modes_match(inner_members)
            outer_ok = modes_match(members)
            if inner_ok and outer_ok:
                print(f"modes already normalized: {source}")
                return 0

            entries: list[tuple[tarfile.TarInfo, bytes | None]] = []
            for member in members:
                body = archive.extractfile(member).read() if member.isfile() else None
                entries.append((member, body))

        manifest_member = manifest_members[0]
        manifest_body = next(body for member, body in entries if member is manifest_member)
        new_inner = inner_data
        new_manifest = manifest_body
        if not inner_ok:
            new_inner = rewrite_inner(inner_data)
            digest = hashlib.md5(new_inner).hexdigest()
            try:
                new_manifest = update_manifest_checksum(
                    manifest_body.decode("utf-8"), digest
                ).encode("utf-8")
            except (AttributeError, UnicodeDecodeError, ValueError) as error:
                print(f"invalid manifest checksum: {error}", file=sys.stderr)
                return 1

        with tarfile.open(temp, "w:gz", format=tarfile.GNU_FORMAT) as archive:
            for member, body in entries:
                updated = copy.copy(member)
                updated.mode = expected_mode(member)
                name = normalize_name(member.name)
                if name == "app.tgz":
                    body = new_inner
                elif name == "manifest":
                    body = new_manifest
                if body is not None:
                    updated.size = len(body)
                    archive.addfile(updated, io.BytesIO(body))
                else:
                    archive.addfile(updated)
        temp.replace(source)
        print(f"normalized modes: {source}")
        return 0
    finally:
        try:
            if temp.exists():
                temp.unlink()
        except OSError:
            pass


def main() -> int:
    args = sys.argv[1:]
    if len(args) == 2 and args[0] == "--stage":
        return apply_stage_modes(Path(args[1]))
    if len(args) != 1:
        print("usage: fix_fpk_modes.py <package.fpk> | --stage <dir>", file=sys.stderr)
        return 2
    return fix_package(Path(args[0]))


if __name__ == "__main__":
    raise SystemExit(main())
