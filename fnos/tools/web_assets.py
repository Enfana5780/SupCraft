#!/usr/bin/env python3
"""Give staged web assets content-hashed filenames and verify them.

Usage:
  web_assets.py <staged-www-dir>

Only the staged directory is modified. Source files under web/ are never
touched by this tool.
"""
from __future__ import annotations

import hashlib
import posixpath
import re
import sys
from pathlib import Path

ASSET_NAMES = ("style.css", "app.js", "trim-web-app.js", "subforge.png", "pgs-worker.js")
HTML_NAMES = ("index.html", "callback.html")
ASSET_SPECS = {
    "style.css": ("style", ".css"),
    "app.js": ("app", ".js"),
    "trim-web-app.js": ("trim-web-app", ".js"),
    "subforge.png": ("subforge", ".png"),
    "pgs-worker.js": ("pgs-worker", ".js"),
}
EXPECTED_EXT = {base: ext[1:] for base, ext in ASSET_SPECS.values()}
HASHED_RE = re.compile(
    r"^(?P<base>style|app|trim-web-app|subforge|pgs-worker)\.(?P<hash>[0-9a-f]{12})\.(?P<ext>css|js|png)$"
)
REQUIRED_REFS = {
    "index.html": ("style", "app", "subforge"),
    "callback.html": ("style", "subforge", "trim-web-app"),
}
APP_REFS = ("pgs-worker", "trim-web-app")
JS_IMPORT_RE = re.compile(r"""(?:\bimport\s*\(\s*|\bfrom\s+|\bimport\s+)(["'])([^"'\n]+)\1""")
WORKER_ORIG_RE = re.compile(
    r"""(?<![A-Za-z0-9._/-])(?:\./)?pgs-worker\.js(?![A-Za-z0-9_.-])"""
)
WORKER_REF_RE = re.compile(
    r"""(?<![A-Za-z0-9._/-])(?:\./)?pgs-worker(?:\.[0-9a-f]{12})?\.js(?![A-Za-z0-9_.-])"""
)
HTML_ATTR_RE = re.compile(r"""\b(?:href|src)\s*=\s*(["'])([^"']+)\1""", re.IGNORECASE)


def content_hash(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()[:12]


def hashed_name(original: str, data: bytes) -> str:
    base, ext = ASSET_SPECS[original]
    return f"{base}.{content_hash(data)}{ext}"


def replace_refs(text: str, mapping: dict[str, str]) -> tuple[str, int]:
    total = 0
    for original, hashed in mapping.items():
        pattern = re.compile(
            r"(?<![A-Za-z0-9._-])\./" + re.escape(original) + r"(?![A-Za-z0-9_.-])"
        )
        text, count = pattern.subn("./" + hashed, text)
        total += count
    return text, total


def read_www_directory(root: Path) -> dict[str, bytes | None]:
    files: dict[str, bytes | None] = {}
    for path in sorted(root.rglob("*")):
        if path.is_dir() and not path.is_symlink():
            continue
        relative = path.relative_to(root).as_posix()
        if path.is_symlink():
            files[relative] = None
        elif path.is_file():
            files[relative] = path.read_bytes()
    return files


def _extract_js_refs(text: str) -> list[str]:
    refs = [match.group(2) for match in JS_IMPORT_RE.finditer(text)]
    refs.extend(match.group(0) for match in WORKER_REF_RE.finditer(text))
    return refs


def _extract_html_refs(text: str) -> list[str]:
    refs = [match.group(2) for match in HTML_ATTR_RE.finditer(text)]
    refs.extend(_extract_js_refs(text))
    return refs


def _normalize_ref(raw: str) -> str | None:
    ref = raw.strip()
    if not ref or ref.startswith("#"):
        return None
    if re.match(r"^[A-Za-z][A-Za-z0-9+.-]*:", ref) or ref.startswith("//"):
        return None
    if ref.startswith("/"):
        return None
    ref = ref.split("#", 1)[0].split("?", 1)[0]
    if ref.startswith("./"):
        ref = ref[2:]
    if not ref:
        return None
    return posixpath.normpath(ref)


def _looks_like_asset(target: str) -> bool:
    name = posixpath.basename(target).lower()
    return (
        name in ASSET_NAMES
        or bool(HASHED_RE.match(name))
        or name.endswith((".css", ".js", ".png"))
    )


def verify_files(files: dict[str, bytes | None]) -> list[str]:
    errors: list[str] = []

    def fail(message: str) -> None:
        errors.append(message)

    for original in ASSET_NAMES:
        if original in files:
            fail(f"stale original web asset must not be shipped: {original}")

    variants: dict[str, list[str]] = {base: [] for base in EXPECTED_EXT}
    for path in sorted(files):
        if "/" in path:
            continue
        match = HASHED_RE.match(path)
        if not match:
            continue
        base, digest, ext = match.group("base"), match.group("hash"), match.group("ext")
        if ext != EXPECTED_EXT[base]:
            fail(f"invalid hashed web asset name: {path}")
            continue
        variants[base].append(path)
        data = files[path]
        if data is None:
            fail(f"web asset is not a regular file: {path}")
            continue
        actual = content_hash(data)
        if digest != actual:
            fail(f"hash mismatch for {path}: filename has {digest}, content has {actual}")

    expected: dict[str, str] = {}
    for base, names in variants.items():
        if not names:
            fail(f"missing hashed web asset for {base}")
        elif len(names) > 1:
            fail(f"multiple hashed web assets for {base}: {', '.join(names)}")
        else:
            expected[base] = names[0]

    def check_document(
        document: str,
        data: bytes | None,
        required_bases: tuple[str, ...],
        is_html: bool,
    ) -> None:
        if data is None:
            fail(f"web file is not a regular file: {document}")
            return
        try:
            text = data.decode("utf-8")
        except UnicodeDecodeError as error:
            fail(f"{document} is not valid UTF-8: {error}")
            return

        refs = _extract_html_refs(text) if is_html else _extract_js_refs(text)
        targets: set[str] = set()
        for raw in refs:
            stripped = raw.strip()
            if stripped.startswith("/") and not stripped.startswith("//"):
                path_part = stripped.split("#", 1)[0].split("?", 1)[0]
                if _looks_like_asset(path_part):
                    fail(f"{document}: asset reference must stay relative: {raw}")
                    continue
            target = _normalize_ref(stripped)
            if target is None or not _looks_like_asset(target):
                continue
            if target == ".." or target.startswith("../"):
                fail(f"{document}: asset reference escapes www: {raw}")
                continue
            if target in ASSET_NAMES:
                fail(f"{document}: stale reference to original web asset: {raw}")
                continue
            if target not in files:
                fail(f"{document}: referenced web asset is missing: {raw}")
                continue
            if files[target] is None:
                fail(f"{document}: referenced web asset is not a regular file: {raw}")
                continue
            targets.add(target)
            match = HASHED_RE.match(posixpath.basename(target))
            if match:
                actual = content_hash(files[target] or b"")
                if match.group("hash") != actual:
                    fail(f"{document}: referenced web asset hash mismatch: {raw}")

        for original in ASSET_NAMES:
            if f"./{original}" in text:
                fail(f"{document}: stale reference to original web asset: ./{original}")

        for base in required_bases:
            expected_name = expected.get(base)
            if expected_name and expected_name not in targets:
                fail(f"{document}: missing reference to hashed web asset {expected_name}")

    for document, required_bases in REQUIRED_REFS.items():
        if document not in files:
            fail(f"missing required web file: {document}")
            continue
        check_document(document, files[document], required_bases, True)

    app_document = expected.get("app")
    if app_document:
        check_document(app_document, files.get(app_document), APP_REFS, False)

    return list(dict.fromkeys(errors))


def verify_directory(root: Path) -> list[str]:
    root = Path(root)
    if not root.is_dir():
        return [f"web directory missing: {root}"]
    return verify_files(read_www_directory(root))


def process_directory(root: Path) -> None:
    root = Path(root)
    staged_names = (*ASSET_NAMES, *HTML_NAMES)
    paths = {name: root / name for name in staged_names}
    missing = [name for name, path in paths.items() if not path.is_file()]
    if missing:
        raise ValueError("missing staged web file(s): " + ", ".join(missing))
    data = {name: path.read_bytes() for name, path in paths.items()}

    mapping: dict[str, str] = {}
    for name in ("style.css", "subforge.png", "trim-web-app.js", "pgs-worker.js"):
        mapping[name] = hashed_name(name, data[name])

    try:
        app_text = data["app.js"].decode("utf-8")
        index_text = data["index.html"].decode("utf-8")
        callback_text = data["callback.html"].decode("utf-8")
    except UnicodeDecodeError as error:
        raise ValueError(f"staged web file is not valid UTF-8: {error}") from error

    app_text, sdk_refs = replace_refs(app_text, {"trim-web-app.js": mapping["trim-web-app.js"]})
    if sdk_refs == 0:
        raise ValueError("app.js does not reference ./trim-web-app.js")
    app_text, worker_refs = WORKER_ORIG_RE.subn("./" + mapping["pgs-worker.js"], app_text)
    if worker_refs == 0:
        raise ValueError("app.js does not reference pgs-worker.js")
    app_text, _ = replace_refs(
        app_text,
        {name: mapping[name] for name in ("style.css", "subforge.png")},
    )
    app_bytes = app_text.encode("utf-8")
    mapping["app.js"] = hashed_name("app.js", app_bytes)

    index_text, _ = replace_refs(index_text, mapping)
    callback_text, _ = replace_refs(callback_text, mapping)
    generated: dict[str, bytes] = {
        mapping["style.css"]: data["style.css"],
        mapping["trim-web-app.js"]: data["trim-web-app.js"],
        mapping["subforge.png"]: data["subforge.png"],
        mapping["pgs-worker.js"]: data["pgs-worker.js"],
        mapping["app.js"]: app_bytes,
        "index.html": index_text.encode("utf-8"),
        "callback.html": callback_text.encode("utf-8"),
    }
    errors = verify_files(generated)
    if errors:
        raise ValueError("generated web assets failed verification: " + "; ".join(errors))

    for name, body in generated.items():
        (root / name).write_bytes(body)
    for original in ASSET_NAMES:
        paths[original].unlink()


def main(argv: list[str] | None = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    if len(args) != 1:
        print("usage: web_assets.py <staged-www-dir>", file=sys.stderr)
        return 2
    try:
        process_directory(Path(args[0]))
    except (OSError, ValueError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
