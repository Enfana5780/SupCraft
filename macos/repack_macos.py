#!/usr/bin/env python3
"""Repack a verified SupCraft macOS app with fresh publish output."""
import argparse
import hashlib
import os
from pathlib import Path
import platform
import plistlib
import re
import shutil
import stat
import subprocess
import sys

from bundle_dylibs import audit, macho

ROOT = Path(__file__).resolve().parent
PROJECT = ROOT.parent
ENTITLEMENTS = ROOT / "entitlements.plist"


def run(*args):
    print("+", " ".join(str(arg) for arg in args), flush=True)
    subprocess.run([str(arg) for arg in args], check=True)


def project_version():
    version = (PROJECT / "macos" / "VERSION").read_text(encoding="utf8").strip()
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError("VERSION must contain major.minor.patch")
    return version


def sign(path, *extra):
    mode = path.stat().st_mode
    if not mode & stat.S_IWUSR:
        path.chmod(mode | stat.S_IWUSR)
    try:
        try:
            run("codesign", "--force", "--sign", "-", *extra, path)
        except subprocess.CalledProcessError:
            # Retry after clearing detritus or a stale nested signature in the new copy.
            try:
                for attribute in os.listxattr(path):
                    try:
                        os.removexattr(path, attribute)
                    except OSError:
                        pass
            except (AttributeError, OSError):
                pass
            subprocess.run(["codesign", "--remove-signature", str(path)], check=False)
            run("codesign", "--force", "--sign", "-", *extra, path)
    finally:
        if path.stat().st_mode != mode:
            path.chmod(mode)


def sign_bundle(app, contents):
    audit(app)
    main = contents / "MacOS/SupCraft"
    signed = set()
    for binary in sorted(app.rglob("*")):
        if binary == main or binary.is_symlink() or not macho(binary):
            continue
        resolved = binary.resolve()
        if resolved in signed:
            continue
        signed.add(resolved)
        sign(binary, "--entitlements", ENTITLEMENTS)
    for framework in sorted(app.rglob("*.framework"), key=lambda path: len(path.parts), reverse=True):
        if framework.is_dir() and not framework.is_symlink():
            sign(framework)
    sign(app, "--entitlements", ENTITLEMENTS)
    run("codesign", "--verify", "--deep", "--strict", app)


def repack(base, publish, output, mkv_dir=None):
    if sys.platform != "darwin":
        raise RuntimeError("Signing requires macOS.")
    if platform.machine() != "arm64":
        raise RuntimeError("SupCraft for macOS supports only native Apple Silicon (arm64) builds.")
    version = project_version()
    base = base.resolve()
    publish = publish.resolve()
    output = output.resolve()
    mkv_dir = mkv_dir.resolve() if mkv_dir is not None else None
    base_contents = base / "Contents"
    if not (base_contents / "Resources").is_dir() or not (base_contents / "Info.plist").is_file():
        raise RuntimeError("--base must be a verified SupCraft.app")
    if not (publish / "SupCraft").is_file():
        raise RuntimeError("--publish must contain SupCraft")
    if mkv_dir is not None and not (mkv_dir / "mkvmerge").is_file():
        raise RuntimeError("--mkv-dir must contain mkvmerge")
    if output.exists() and not output.is_dir():
        raise RuntimeError("--output must be a directory")
    app = output / "SupCraft.app"
    if app.exists() or app.is_symlink():
        raise FileExistsError("Refusing to overwrite existing " + str(app))
    output.mkdir(parents=True, exist_ok=True)
    try:
        app.mkdir()
        contents = app / "Contents"
        contents.mkdir()
        resources = contents / "Resources"
        shutil.copytree(base_contents / "Resources", resources, symlinks=True)
        info = plistlib.loads((base_contents / "Info.plist").read_bytes())
        info["CFBundleVersion"] = version
        info["CFBundleShortVersionString"] = version
        (contents / "Info.plist").write_bytes(plistlib.dumps(info))
        (resources / "VERSION").write_text(version + "\n", encoding="utf8")
        shutil.copytree(publish, contents / "MacOS", symlinks=True)
        if mkv_dir is not None:
            tools = resources / "tools"
            tools.mkdir(parents=True, exist_ok=True)
            shutil.copytree(mkv_dir, tools / "mkvtoolnix", symlinks=True)
        legal = resources / "legal"
        legal.mkdir(exist_ok=True)
        shutil.copy2(PROJECT / "THIRD-PARTY-NOTICES.md", legal / "THIRD-PARTY-NOTICES.md")
        shutil.copy2(PROJECT / "docs/DESKTOP.md", legal / "DESKTOP.md")
        manifest = legal / "SHA256SUMS.txt"
        entries = []
        for file in sorted(legal.rglob("*"), key=lambda path: path.relative_to(legal).as_posix()):
            if file.is_file() and file != manifest:
                relative = file.relative_to(legal).as_posix()
                entries.append(hashlib.sha256(file.read_bytes()).hexdigest() + "  " + relative + "\n")
        manifest.write_text("".join(entries), encoding="utf8")
        sign_bundle(app, contents)
    except BaseException:
        if app.exists() and not app.is_symlink():
            shutil.rmtree(app, ignore_errors=True)
        raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--base", type=Path, required=True)
    parser.add_argument("--publish", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--mkv-dir", type=Path)
    args = parser.parse_args()
    repack(args.base, args.publish, args.output, args.mkv_dir)
