#!/usr/bin/env python3
"""Cross-platform packager for the SupCraft Windows desktop build.

Compiles with the Roslyn csc.dll from a local .NET SDK against .NET Framework
4.8 reference assemblies (x86, C# 5), then creates the same portable runtime
ZIP, source snapshot ZIP and SHA-256 checksums as build.ps1 + package.ps1.

The built executable and bundled tools are never run by this script. Windows
runtime/UI tests are NOT run here; run tests/run-checks.ps1 on Windows.
"""

import argparse
import hashlib
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent

REFERENCES = (
    "mscorlib.dll",
    "System.dll",
    "System.Core.dll",
    "System.Data.dll",
    "System.Drawing.dll",
    "System.Runtime.Serialization.dll",
    "System.Windows.Forms.dll",
    "System.Xml.dll",
    "System.Xml.Linq.dll",
)

SOURCES = (
    "src/Program.cs",
    "src/ConversionSupport.cs",
    "src/WindowsUi.cs",
    "src/WindowChrome.cs",
    "src/UiScaling.cs",
    "src/Appearance.cs",
    "src/CleanNumeric.cs",
    "src/AssFonts.cs",
    "src/FontManager.cs",
    "src/MediaPages.cs",
    "desktop/Media/PgsDocument.cs",
    "desktop/Media/DesktopMux.cs",
)

SOURCE_FOLDERS = (
    "src",
    "desktop",
    "third_party",
    "assets",
    "tests",
    "macos",
    ".github",
    "legal",
    "docs",
)

SOURCE_ROOT_NAMES = {
    ".gitignore",
    ".gitattributes",
    "LICENSE",
    "VERSION",
    "desktop-build-win.py",
}

NOTICE_LINE = (
    "Third-party source and build materials: "
    "https://github.com/Enfana5780/SupCraft/tree/main/legal\n"
)


def fail(message):
    raise SystemExit("desktop-build-win.py: error: " + message)


def need_file(path):
    if not path.is_file():
        fail("required file is missing: " + str(path))
    return path


def need_dir(path):
    if not path.is_dir():
        fail("required directory is missing: " + str(path))
    return path


def read_version():
    version = (ROOT / "VERSION").read_text(encoding="utf-8-sig").strip()
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        fail("VERSION must contain major.minor.patch, got: " + repr(version))
    return version


def resolve_references(refs_root):
    refs_root = need_dir(refs_root.expanduser().resolve())
    resolved, missing = [], []
    for name in REFERENCES:
        found = next(
            (p for p in (refs_root / name, refs_root / "Facades" / name) if p.is_file()),
            None,
        )
        if found is None:
            missing.append(name)
        else:
            resolved.append(found.resolve())
    if missing:
        fail(
            "missing .NET Framework 4.8 reference assemblies under %s: %s"
            % (refs_root, ", ".join(missing))
        )
    return resolved


def find_dotnet():
    candidates = [
        Path(value)
        for value in (os.environ.get("DOTNET_HOST_PATH"), shutil.which("dotnet"))
        if value
    ]
    dotnet_root = os.environ.get("DOTNET_ROOT")
    if dotnet_root:
        root = Path(dotnet_root)
        candidates.extend((root / "dotnet", root / "dotnet.exe"))
    candidates.extend(
        (
            Path.home() / ".dotnet" / "dotnet",
            Path("/usr/local/share/dotnet/dotnet"),
            Path("/opt/homebrew/share/dotnet/dotnet"),
            Path("/usr/share/dotnet/dotnet"),
            Path("/usr/local/bin/dotnet"),
            Path("/opt/homebrew/bin/dotnet"),
        )
    )
    for env_name in ("ProgramFiles", "ProgramFiles(x86)"):
        base = os.environ.get(env_name)
        if base:
            candidates.append(Path(base) / "dotnet" / "dotnet.exe")
    for candidate in candidates:
        if candidate.is_file():
            return candidate.resolve()
    fail("dotnet was not found; install the .NET SDK or put dotnet on PATH")


def sdk_key(csc_path):
    version = csc_path.parents[2].name if len(csc_path.parents) > 2 else ""
    return (tuple(int(x) for x in re.findall(r"\d+", version)), "-" not in version, version)


def find_csc(dotnet):
    roots = {
        dotnet.parent,
        Path.home() / ".dotnet",
        Path("/usr/local/share/dotnet"),
        Path("/opt/homebrew/share/dotnet"),
        Path("/usr/share/dotnet"),
    }
    if os.environ.get("DOTNET_ROOT"):
        roots.add(Path(os.environ["DOTNET_ROOT"]))
    found = [
        p
        for root in roots
        if root.is_dir()
        for p in (root / "sdk").glob("*/Roslyn/bincore/csc.dll")
        if p.is_file()
    ]
    if not found:
        try:
            result = subprocess.run(
                [str(dotnet), "--list-sdks"],
                capture_output=True,
                text=True,
                timeout=30,
                env=compiler_env(),
            )
            for line in result.stdout.splitlines() if result.returncode == 0 else ():
                match = re.match(r"^\s*(\S+)\s+\[(.+)\]\s*$", line)
                if match:
                    path = (
                        Path(match.group(2))
                        / match.group(1)
                        / "Roslyn"
                        / "bincore"
                        / "csc.dll"
                    )
                    if path.is_file():
                        found.append(path)
        except (OSError, subprocess.SubprocessError):
            pass
    if not found:
        fail("Roslyn csc.dll was not found under the local .NET SDK")
    return max((p.resolve() for p in found), key=sdk_key)


def compiler_env():
    env = os.environ.copy()
    env.update(
        {
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_NOLOGO": "1",
            "DOTNET_SKIP_FIRST_TIME_EXPERIENCE": "1",
        }
    )
    return env


def check_common_inputs():
    for relative in SOURCES:
        need_file(ROOT / relative)
    need_file(ROOT / "src" / "app.manifest")
    need_file(ROOT / "assets" / "subforge.ico")


def render_manifest(text, version):
    full_version = version + ".0"
    match = re.search(r"<([A-Za-z_][\w.-]*:)?assemblyIdentity\b[^>]*>", text)
    if not match:
        fail("src/app.manifest does not contain an assemblyIdentity element")
    tag = match.group(0)
    version_attr = re.compile(r'(\bversion\s*=\s*)(["\'])(.*?)\2')
    if version_attr.search(tag):
        new_tag = version_attr.sub(
            lambda m: m.group(1) + m.group(2) + full_version + m.group(2),
            tag,
            count=1,
        )
    else:
        closing = "/>" if tag.endswith("/>") else ">"
        body = tag[: -len(closing)].rstrip()
        new_tag = body + ' version="' + full_version + '"' + closing
    return text[: match.start()] + new_tag + text[match.end() :]


def write_generated_files(build_dir, version):
    full_version = version + ".0"
    version_info = build_dir / "VersionInfo.g.cs"
    version_info.write_bytes(
        (
            '[assembly: System.Reflection.AssemblyVersion("'
            + full_version
            + '")]\r\n'
            '[assembly: System.Reflection.AssemblyFileVersion("'
            + full_version
            + '")]\r\n'
        ).encode("utf-8")
    )
    manifest = (
        (ROOT / "src" / "app.manifest")
        .read_bytes()
        .decode("utf-8-sig")
    )
    manifest_path = build_dir / "app.manifest"
    manifest_path.write_bytes(render_manifest(manifest, version).encode("utf-8"))
    return version_info, manifest_path


def compile_exe(build_dir, version, reference_paths, dotnet, csc):
    version_info, manifest_path = write_generated_files(build_dir, version)
    exe_path = build_dir / "SupCraft.exe"
    icon_path = need_file(ROOT / "assets" / "subforge.ico").resolve()
    command = [
        str(dotnet),
        str(csc),
        "/nologo",
        "/target:winexe",
        "/platform:x86",
        "/langversion:5",
        "/optimize+",
        "/utf8output",
        "/nostdlib+",
        "/noconfig",
    ]
    command.extend("/r:" + str(path) for path in reference_paths)
    command.extend(
        (
            "/win32manifest:" + str(manifest_path),
            "/win32icon:" + str(icon_path),
            "/out:" + str(exe_path),
            str(version_info),
        )
    )
    command.extend(str(ROOT / source) for source in SOURCES)
    print("Compiling SupCraft.exe (x86, C# 5, .NET Framework 4.8 references)...")
    result = subprocess.run(command, env=compiler_env())
    if result.returncode != 0:
        fail("compilation failed (csc exited with status %d)" % result.returncode)
    if not exe_path.is_file():
        fail("compiler did not create " + str(exe_path))
    helper = build_dir / "FramePgs.exe"
    command = [
        str(dotnet), str(csc), "/nologo", "/target:exe", "/platform:x64",
        "/langversion:5", "/optimize+", "/utf8output", "/nostdlib+", "/noconfig",
        "/out:" + str(helper),
    ]
    command.extend("/r:" + str(path) for path in reference_paths)
    command.append(str(ROOT / "src" / "FramePgs" / "FramePgs.cs"))
    print("Compiling FramePgs.exe (x64)...")
    if subprocess.run(command, env=compiler_env()).returncode or not helper.is_file():
        fail("FramePgs compilation failed")
    return exe_path


def copy_tree(source, destination, skip_dir=None, skip_file=None):
    source = need_dir(source)
    destination.mkdir(parents=True, exist_ok=True)
    for dirpath, dirnames, filenames in os.walk(source):
        current = Path(dirpath)
        relative = current.relative_to(source)
        if skip_dir:
            dirnames[:] = sorted(
                name
                for name in dirnames
                if not skip_dir((relative / name).as_posix())
            )
        else:
            dirnames.sort()
        (destination / relative).mkdir(parents=True, exist_ok=True)
        for filename in sorted(filenames):
            if skip_file and skip_file(filename):
                continue
            source_file = current / filename
            if source_file.is_file():
                shutil.copy2(source_file, destination / relative / filename)


def skip_lock(filename):
    return filename.lower() == "subforge-config.lock"


def skip_source_file(filename):
    return filename.lower() in (".ds_store", "subforge-config.lock")


def resolve_mkv_dir():
    value = os.environ.get("SUPCRAFT_MKV_DIR")
    if not value:
        return None
    path = Path(value).expanduser()
    if not path.is_dir():
        fail("SUPCRAFT_MKV_DIR does not exist or is not a directory: " + str(path))
    return path.resolve()


def skip_source_dir(path):
    parts = path.split("/")
    if any(part in (".git", "__pycache__", "bin", "obj") for part in parts):
        return True
    return any(
        parts[index] == "macos" and parts[index + 1] in ("vendor", "dist")
        for index in range(len(parts) - 1)
    )


def copy_exact(source, destination):
    shutil.copy2(need_file(source), destination)


def stage_runtime(app, exe_path, mkv_dir=None):
    app.mkdir(parents=True, exist_ok=True)
    shutil.copy2(exe_path, app / "SupCraft.exe")
    copy_exact(ROOT / "docs" / "DESKTOP.md", app / "DESKTOP.md")
    if mkv_dir is None:
        mkv_dir = resolve_mkv_dir()
    tools = app / "tools"
    tools.mkdir()
    third_party = ROOT / "third_party"

    copy_exact(third_party / "avs2bdnxml" / "avs2bdnxml.exe", tools / "avs2bdnxml.exe")
    copy_exact(
        third_party / "VSFilterMod" / "S-VSFilterMod.dll",
        tools / "S-VSFilterMod.dll",
    )
    copy_exact(
        third_party / "avs2bdnxml" / "COPYING",
        tools / "COPYING-avs2bdnxml-GPLv3.txt",
    )

    modern = tools / "modern"
    copy_tree(
        third_party / "ass2bdnxml-v0.7h" / "ass2bdnxml_v07h",
        modern,
        skip_file=skip_lock,
    )
    shutil.copy2(
        need_file(modern / "libunibreak-6.dll"),
        modern / "libunibreak-7.dll",
    )

    copy_tree(
        third_party / "SUPer-v0.2.8" / "CLI_win_x64_SUPer",
        tools / "super",
        skip_file=skip_lock,
    )

    copy_exact(exe_path.with_name("FramePgs.exe"), tools / "super" / "lib" / "FramePgs.exe")

    if mkv_dir is not None:
        copy_tree(mkv_dir, tools / "mkvtoolnix")

    notices = tools / "licenses"
    copy_tree(ROOT / "legal" / "licenses", notices, skip_file=skip_lock)
    copy_exact(ROOT / "legal" / "source-index.json", notices / "source-index.json")
    copy_exact(ROOT / "legal" / "license-index.json", notices / "license-index.json")
    copy_exact(ROOT / "LICENSE", notices / "SupCraft-LICENSE.txt")
    copy_exact(
        ROOT / "legal" / "SUPCRAFT-0BSD.txt",
        notices / "SupCraft-runtime-0BSD.txt",
    )

    notice = (
        need_file(ROOT / "THIRD-PARTY-NOTICES.md")
        .read_bytes()
        .decode("utf-8-sig")
    )
    notice = (
        notice.replace("(legal/SUPCRAFT-0BSD.txt)", "(SupCraft-runtime-0BSD.txt)")
        .replace("(legal/licenses/", "(")
        .replace(
            "(legal/",
            "(https://github.com/Enfana5780/SupCraft/tree/main/legal/",
        )
        .replace(
            "(third_party/",
            "(https://github.com/Enfana5780/SupCraft/tree/main/third_party/",
        )
        .replace("(LICENSE)", "(SupCraft-LICENSE.txt)")
    )
    (notices / "THIRD-PARTY-NOTICES.md").write_bytes(notice.encode("utf-8"))
    (notices / "SOURCE-LOCATION.txt").write_bytes(NOTICE_LINE.encode("utf-8"))


def stage_source(stage):
    source = stage / "SupCraft-source"
    source.mkdir(parents=True)
    for folder in SOURCE_FOLDERS:
        base = ROOT / folder
        if base.is_dir():
            copy_tree(
                base,
                source / folder,
                skip_dir=lambda path, folder=folder: skip_source_dir(folder + "/" + path),
                skip_file=skip_source_file,
            )
    for entry in sorted(ROOT.iterdir()):
        if (
            entry.is_file()
            and not skip_source_file(entry.name)
            and (
                entry.suffix.lower() in (".ps1", ".md")
                or entry.name in SOURCE_ROOT_NAMES
            )
        ):
            shutil.copy2(entry, source / entry.name)
    return source


def write_zip(source_root, destination, prefix=""):
    count = 0
    with zipfile.ZipFile(
        destination, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9
    ) as archive:
        for path in sorted(source_root.rglob("*")):
            if path.is_file():
                relative = path.relative_to(source_root).as_posix()
                archive.write(path, (prefix + "/" + relative) if prefix else relative)
                count += 1
    if not count:
        fail("refusing to write an empty archive: " + str(destination))


def sha256_file(path):
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def prepare_output(path):
    output = path.expanduser()
    if not output.is_absolute():
        output = Path.cwd() / output
    if output.exists():
        if not output.is_dir():
            fail("--output is not a directory: " + str(output))
        if any(output.iterdir()):
            fail("--output directory must be empty: " + str(output))
    else:
        output.mkdir(parents=True)
    return output.resolve()


def parse_args():
    parser = argparse.ArgumentParser(
        description=(
            "Cross-compile SupCraft for Windows (x86, C# 5, .NET Framework 4.8 "
            "reference assemblies) and optionally build portable/source ZIPs. "
            "Windows runtime/UI tests are NOT run by this script."
        ),
        epilog=(
            "Example: python3 desktop-build-win.py "
            "--refs /path/to/.NETFramework/v4.8 --output /tmp/supcraft-out"
        ),
    )
    parser.add_argument(
        "--refs",
        required=True,
        help="root directory of the .NET Framework 4.8 reference assemblies",
    )
    parser.add_argument(
        "--output",
        required=True,
        help="existing empty (or not-yet-created) output directory",
    )
    parser.add_argument(
        "--compile-only",
        action="store_true",
        help="only compile SupCraft.exe and FramePgs.exe into --output; skip staging and ZIPs",
    )
    parser.add_argument(
        "--suffix",
        default="",
        help="optional package name suffix (letters, digits and hyphens)",
    )
    return parser.parse_args()


def main():
    args = parse_args()
    if args.suffix and not re.fullmatch(r"[A-Za-z0-9-]+", args.suffix):
        fail("invalid --suffix; use letters, digits and hyphens only")
    version = read_version()
    mkv_dir = resolve_mkv_dir()
    check_common_inputs()
    references = resolve_references(Path(args.refs))
    dotnet = find_dotnet()
    csc = find_csc(dotnet)
    output = prepare_output(Path(args.output))

    with tempfile.TemporaryDirectory(prefix="supcraft-build-") as temp_name:
        temp = Path(temp_name)
        build_dir = temp / "build"
        build_dir.mkdir()
        exe_path = compile_exe(build_dir, version, references, dotnet, csc)

        if args.compile_only:
            shutil.copy2(exe_path, output / "SupCraft.exe")
            shutil.copy2(exe_path.with_name("FramePgs.exe"), output / "FramePgs.exe")
            print("Compile-only: skipped tool staging and ZIP packaging.")
            print("Windows runtime/UI tests were NOT run.")
            print("Wrote " + str(output / "SupCraft.exe"))
            return

        release = "SupCraft-v" + version + (
            "-" + args.suffix if args.suffix else ""
        )
        runtime_name = release + ".zip"
        source_name = release + "-source.zip"
        sums_name = release + "-SHA256SUMS.txt"

        stage = temp / "stage"
        stage.mkdir()
        runtime_dir = stage / release
        stage_runtime(runtime_dir, exe_path, mkv_dir)
        artifacts = temp / "artifacts"
        artifacts.mkdir()
        runtime_zip = artifacts / runtime_name
        write_zip(runtime_dir, runtime_zip)
        source_zip = artifacts / source_name
        write_zip(stage_source(stage), source_zip, prefix="SupCraft-source")

        sums = artifacts / sums_name
        sums.write_bytes(
            "".join(
                "%s  %s\n" % (sha256_file(path), path.name)
                for path in (runtime_zip, source_zip)
            ).encode("ascii")
        )
        for artifact in (runtime_zip, source_zip, sums):
            shutil.copy2(artifact, output / artifact.name)
        print("Windows runtime/UI tests were NOT run.")
        for artifact in (runtime_zip, source_zip, sums):
            print("Wrote " + str(output / artifact.name))


if __name__ == "__main__":
    main()
