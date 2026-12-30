#!/usr/bin/env python3
"""End-to-end HTTP/socket smoke test for a built SupCraft.Server.dll.

Usage: python3 fnos/tests/smoke.py /path/to/SupCraft.Server.dll

Uses only the Python standard library. Requires dotnet on PATH.
"""
from __future__ import annotations

import argparse
import hashlib
import http.client
import json
import os
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time
import urllib.parse
import xml.etree.ElementTree as ET
from pathlib import Path


ASS_TEMPLATE = """[Script Info]
ScriptType: v4.00+
PlayResX: 1920
PlayResY: 1080

[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: Default,SmokeFont,48,&H00FFFFFF,&H000000FF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,2,0,2,20,20,20,1

[Events]
Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
Dialogue: 0,0:00:00.00,0:00:01.50,Default,,0,0,0,,{\\fnInlineMissing}你好 Smoke
"""

MOCK_RENDERER = r'''#!/usr/bin/env python3
import json, os, struct, sys, time, zlib

def make_png():
    width = height = 4
    raw = b"".join(b"\x00" + b"\xff\x00\x80\xff" * width for _ in range(height))
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff)
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw))
            + chunk(b"IEND", b""))

args = sys.argv[1:]
title = args[args.index("-t") + 1] if "-t" in args else "subtitle"
input_path = args[-1]
with open(input_path, encoding="utf-8-sig") as stream:
    text = stream.read()
trace = os.environ.get("SMOKE_TRACE_FILE")
if trace:
    with open(trace, "a", encoding="utf-8") as stream:
        stream.write(json.dumps({"tool": "renderer", "title": title, "args": args, "input": text}, ensure_ascii=False) + "\n")
hold = os.environ.get("SMOKE_HOLD_FILE")
if hold and os.path.exists(hold):
    started = os.environ.get("SMOKE_STARTED_FILE")
    if started:
        with open(started, "w", encoding="utf-8") as stream:
            stream.write(str(os.getpid()))
    print("mock-renderer: holding for cancel", flush=True)
    while os.path.exists(hold):
        time.sleep(0.05)
with open("img.png", "wb") as stream:
    stream.write(make_png())
xml = """<?xml version="1.0" encoding="UTF-8"?>
<BDN Version="0.93">
  <Description Version="0.93"/>
  <Format VideoFormat="1080p" FrameRate="23.976" DropFrame="false"/>
  <Events>
    <Event InTC="00:00:00:00" OutTC="00:00:05:00" Forced="False">
      <Graphic Width="4" Height="4" X="0" Y="0">img.png</Graphic>
    </Event>
    <Event InTC="00:00:01:00" OutTC="00:00:05:00" Forced="False">
      <Graphic Width="4" Height="4" X="1" Y="1">img.png</Graphic>
    </Event>
  </Events>
</BDN>
"""
with open("bdn.xml", "w", encoding="utf-8") as stream:
    stream.write(xml)
print("mock-renderer: generated bdn.xml and png", flush=True)
'''

MOCK_ENCODER = r'''#!/usr/bin/env python3
import struct, sys

args = sys.argv[1:]
output = args[args.index("-y") + 1] if "-y" in args else args[-1]
payload = b"\x00" * 16
pts = 90000 * 10
segment = struct.pack(">2sI5sH", b"PG", pts, b"\x00" * 5, len(payload)) + payload
with open(output, "wb") as stream:
    stream.write(segment)
print("mock-encoder: generated sup", flush=True)
'''


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def poll(description, probe, timeout=25.0):
    deadline = time.monotonic() + timeout
    last_error = None
    while True:
        try:
            value = probe()
            if value:
                return value
        except (OSError, http.client.HTTPException, ValueError) as exc:
            last_error = exc
        if time.monotonic() >= deadline:
            detail = f" ({last_error})" if last_error else ""
            raise AssertionError(f"timed out waiting for {description}{detail}")
        time.sleep(0.05)


def write_text(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as stream:
        stream.write(text)


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def parse_json(payload):
    return json.loads(payload.decode("utf-8"))


class UnixHTTPConnection(http.client.HTTPConnection):
    def __init__(self, socket_path, timeout=15):
        super().__init__("localhost", timeout=timeout)
        self._socket_path = str(socket_path)

    def connect(self):
        sock = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        sock.settimeout(self.timeout)
        try:
            sock.connect(self._socket_path)
        except Exception:
            sock.close()
            raise
        self.sock = sock


class HttpClient:
    def __init__(self, *, port=None, socket_path=None, timeout=15):
        require((port is None) != (socket_path is None), "provide exactly one of port or socket_path")
        self.port = port
        self.socket_path = socket_path
        self.timeout = timeout

    def call(self, method, path, body=None, *, headers=None, prefix=False):
        url = "/app/supcraft" + path if prefix else path
        request_headers = dict(headers or {})
        data = None
        if body is not None:
            data = json.dumps(body, ensure_ascii=False).encode("utf-8")
            request_headers.setdefault("Content-Type", "application/json")
        if self.socket_path is not None:
            connection = UnixHTTPConnection(self.socket_path, timeout=self.timeout)
        else:
            connection = http.client.HTTPConnection("127.0.0.1", self.port, timeout=self.timeout)
        try:
            connection.request(method, url, body=data, headers=request_headers)
            response = connection.getresponse()
            return response.status, response.headers, response.read()
        finally:
            connection.close()


def get_json(client, method, path, body=None, *, prefix=False, headers=None):
    status, _, payload = client.call(method, path, body=body, headers=headers, prefix=prefix)
    if not 200 <= status < 300:
        raise AssertionError(f"{method} {path} returned {status}: {payload[:400]!r}")
    try:
        return parse_json(payload)
    except ValueError as exc:
        raise AssertionError(f"{method} {path} returned invalid JSON: {payload[:400]!r}") from exc


def get_text(client, path, *, prefix=False, headers=None):
    status, _, payload = client.call("GET", path, headers=headers, prefix=prefix)
    if status != 200:
        raise AssertionError(f"GET {path} returned {status}: {payload[:400]!r}")
    return payload.decode("utf-8", errors="replace")


def expect_rejected(client, method, path, body=None, *, prefix=False, headers=None, label=None):
    status, _, payload = client.call(method, path, body=body, headers=headers, prefix=prefix)
    if not 400 <= status < 500:
        raise AssertionError(f"{label or method + ' ' + path} should be rejected with 4xx, got {status}: {payload[:400]!r}")


class ServerProcess:
    def __init__(self, dotnet, dll, env, args, log_path, cwd):
        self.dotnet = dotnet
        self.dll = dll
        self.env = env
        self.args = list(args)
        self.log_path = log_path
        self.cwd = cwd
        self.proc = None

    def start(self):
        self.log_path.parent.mkdir(parents=True, exist_ok=True)
        with open(self.log_path, "ab") as output:
            self.proc = subprocess.Popen(
                [self.dotnet, str(self.dll), *self.args],
                cwd=str(self.cwd),
                env=self.env,
                stdin=subprocess.DEVNULL,
                stdout=output,
                stderr=subprocess.STDOUT,
                start_new_session=True,
            )

    def alive(self):
        return self.proc is not None and self.proc.poll() is None

    def stop(self):
        proc = self.proc
        if proc is None:
            return
        try:
            if proc.poll() is None:
                try:
                    os.killpg(proc.pid, signal.SIGTERM)
                except ProcessLookupError:
                    pass
                try:
                    proc.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    try:
                        os.killpg(proc.pid, signal.SIGKILL)
                    except ProcessLookupError:
                        pass
                    try:
                        proc.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        pass
        finally:
            self.proc = None

    def tail(self, lines=50):
        try:
            text = self.log_path.read_text(encoding="utf-8", errors="replace")
        except OSError:
            return ""
        return "\n".join(text.splitlines()[-lines:])


def wait_ready(server, client, timeout=30.0):
    def probe():
        if not server.alive():
            raise AssertionError("server exited before becoming ready:\n" + server.tail())
        try:
            status, _, payload = client.call("GET", "/api/health")
        except (OSError, http.client.HTTPException):
            return None
        if status != 200:
            return None
        try:
            return parse_json(payload)
        except ValueError:
            return None
    return poll("server /api/health", probe, timeout=timeout)


def wait_job(client, job_id, statuses, *, prefix=False, timeout=30.0):
    wanted = set(statuses)

    def probe():
        status, _, payload = client.call("GET", f"/api/jobs/{job_id}", prefix=prefix)
        if status != 200:
            raise AssertionError(f"GET job {job_id} returned {status}: {payload[:400]!r}")
        job = parse_json(payload)
        current = job.get("status")
        if current in wanted:
            return job
        if current in ("failed", "canceled") and current not in wanted:
            raise AssertionError(f"job {job_id} ended as {current}: {job.get('error')}")
        return None

    return poll(f"job {job_id} -> {sorted(wanted)}", probe, timeout=timeout)


def free_port():
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def validate_sup(path, expected_end):
    data = Path(path).read_bytes()
    position = 0
    segments = 0
    last_pts = 0
    while position < len(data):
        require(position + 13 <= len(data), f"truncated SUP header in {path}")
        require(data[position:position + 2] == b"PG", f"bad SUP segment marker in {path}")
        pts = int.from_bytes(data[position + 2:position + 6], "big")
        length = int.from_bytes(data[position + 11:position + 13], "big")
        position += 13 + length
        require(position <= len(data), f"truncated SUP payload in {path}")
        segments += 1
        last_pts = max(last_pts, pts)
    require(segments > 0 and position == len(data), f"invalid SUP segment layout in {path}")
    require(last_pts / 90000.0 + 1 >= expected_end, f"SUP ends too early in {path}")


def assert_health_safe(health, forbidden_paths):
    text = json.dumps(health, ensure_ascii=False)
    for path in forbidden_paths:
        require(str(path) not in text, f"/api/health leaks path {path}: {text}")

    def walk(value):
        if isinstance(value, dict):
            for key, item in value.items():
                lower = str(key).lower()
                require(
                    not any(token in lower for token in ("dir", "path", "root", "folder", "socket", "location")),
                    f"/api/health exposes path-like key {key!r}: {text}",
                )
                walk(item)
        elif isinstance(value, list):
            for item in value:
                walk(item)
        elif isinstance(value, str):
            require(not os.path.isabs(value), f"/api/health exposes absolute path {value!r}: {text}")

    walk(health)


class SmokeTest:
    def __init__(self, dll, dotnet):
        self.dll = dll
        self.dotnet = dotnet
        self.base = None
        self._owned_base = None
        self.servers = []
        self.expected_jobs = {}
        self.expected_outputs = {}
        self.expected_source_paths = set()

    def cleanup(self):
        for server in reversed(self.servers):
            try:
                server.stop()
            except Exception:
                pass
        self.servers.clear()
        base = self._owned_base
        self._owned_base = None
        if base is not None:
            temp_root = Path(os.path.realpath("/private/tmp" if sys.platform == "darwin" else "/tmp"))
            if base.parent == temp_root and base.name.startswith("supcraft-smoke-") and base.is_dir():
                shutil.rmtree(base, ignore_errors=True)
                if self.base == base:
                    self.base = None

    def setup(self):
        temp_root = "/private/tmp" if sys.platform == "darwin" else "/tmp"
        raw_base = tempfile.mkdtemp(prefix="supcraft-smoke-", dir=temp_root)
        self.base = Path(os.path.realpath(raw_base))
        self._owned_base = self.base
        require(str(self.base) == os.path.realpath(str(self.base)), "temp base must be a real absolute path")
        require(self.base.parent == Path(os.path.realpath(temp_root)), "temp base must be a direct child of the system temp directory")
        self.web_root = Path(__file__).resolve().parent.parent / "web"
        require((self.web_root / "index.html").is_file(), f"web root not found: {self.web_root}")

        self.dev_root = self.base / "devroot"
        self.outside = self.base / "outside"
        self.data_dir = self.base / "data"
        self.app_dir = self.base / "app"
        self.builtin_fonts = self.base / "empty_builtin_fonts"
        self.tools_dir = self.base / "tools"
        self.trace_file = self.base / "trace.jsonl"
        self.hold_file = self.base / "hold.flag"
        self.started_file = self.base / "started.flag"
        for directory in (self.dev_root, self.outside, self.builtin_fonts, self.tools_dir):
            directory.mkdir(parents=True, exist_ok=True)

        self.toolchain = self.write_mock_tools()

        self.source_root = self.dev_root / "字幕"
        self.source_a = self.source_root / "dir_a" / "字幕一.ass"
        self.source_b = self.source_root / "dir_b" / "字幕一.ass"
        self.source_c = self.source_root / "等待取消.ass"
        for path in (self.source_a, self.source_b, self.source_c):
            write_text(path, ASS_TEMPLATE)
            self.expected_source_paths.add(str(path))

        self.outside_secret = self.outside / "secret.ass"
        write_text(self.outside_secret, ASS_TEMPLATE)
        self.outside_secret_dir = self.outside / "secret_dir"
        self.outside_secret_dir.mkdir(parents=True, exist_ok=True)
        write_text(self.outside_secret_dir / "leak.ass", ASS_TEMPLATE)

        self.escape_link = self.dev_root / "escape_link"
        os.symlink(self.outside, self.escape_link, target_is_directory=True)
        os.symlink(self.outside_secret, self.source_root / "linked_file.ass")
        os.symlink(self.outside_secret_dir, self.source_root / "linked_dir")

        self.fonts_dir = self.dev_root / "fonts"
        self.fonts_dir.mkdir(parents=True, exist_ok=True)
        fake_font = b"\x00\x01\x00\x00" + b"\x00" * 12
        (self.fonts_dir / "SmokeFont.ttf").write_bytes(fake_font)
        (self.fonts_dir / "ReplacementFont.ttf").write_bytes(fake_font)

        self.browse_dir = self.dev_root / "浏览"
        for name in ("alpha", "beta"):
            (self.browse_dir / name).mkdir(parents=True, exist_ok=True)
        (self.browse_dir / "alpha" / "inner").mkdir(exist_ok=True)
        write_text(self.browse_dir / "note.txt", "not a directory\n")

        self.output_dir = self.dev_root / "输出"
        self.missing_source_dir = self.dev_root / "缺少字幕目录"
        self.missing_output_dir = self.dev_root / "缺少输出目录"
        self.missing_font_dir = self.dev_root / "缺少字体目录"
        self.output_dir.mkdir(parents=True, exist_ok=True)
        self.prod_root = self.base / "prodroot"
        (self.prod_root / "docs").mkdir(parents=True, exist_ok=True)
        self.prod_data = self.base / "prod_data"
        self.prod_app = self.base / "prod_app"
        self.socket_path = self.base / "p.sock"

    def write_mock_tools(self):
        renderer = self.tools_dir / "mock_renderer.py"
        encoder = self.tools_dir / "mock_encoder.py"
        quantizer = self.tools_dir / "libmockimagequant.so"
        write_text(renderer, MOCK_RENDERER)
        write_text(encoder, MOCK_ENCODER)
        quantizer.write_bytes(b"mock quantizer")
        os.chmod(renderer, 0o755)
        os.chmod(encoder, 0o755)
        manifest = self.tools_dir / "toolchain.json"
        write_text(manifest, json.dumps({
            "renderer": renderer.name,
            "encoder": encoder.name,
            "quantizer": quantizer.name,
        }))
        return manifest

    def base_env(self):
        env = os.environ.copy()
        for key in (
            "TRIM_APPDEST", "TRIM_PKGVAR", "TRIM_PKGTMP", "TRIM_DATA_ACCESSIBLE_PATHS",
            "TRIM_API_TOKEN", "SUPCRAFT_DEV", "SUPCRAFT_DEV_ROOTS", "SUPCRAFT_PORT",
            "SUPCRAFT_SOCKET", "SUPCRAFT_APP_DIR", "SUPCRAFT_DATA_DIR", "SUPCRAFT_WEB_ROOT",
            "SUPCRAFT_BUILTIN_FONTS", "SUPCRAFT_TOOLCHAIN", "SUPCRAFT_FONTCONFIG_BUILTIN",
            "ASPNETCORE_URLS", "DOTNET_URLS",
        ):
            env.pop(key, None)
        env.update({
            "DOTNET_NOLOGO": "1",
            "SUPCRAFT_WEB_ROOT": str(self.web_root),
            "SUPCRAFT_BUILTIN_FONTS": str(self.builtin_fonts),
            "SUPCRAFT_TOOLCHAIN": str(self.toolchain),
            "SMOKE_TRACE_FILE": str(self.trace_file),
            "SMOKE_HOLD_FILE": str(self.hold_file),
            "SMOKE_STARTED_FILE": str(self.started_file),
        })
        return env

    def start_dev(self):
        self.port = free_port()
        env = self.base_env()
        env.update({
            "SUPCRAFT_DEV": "1",
            "SUPCRAFT_DEV_ROOTS": str(self.dev_root),
            "SUPCRAFT_APP_DIR": str(self.app_dir),
            "SUPCRAFT_DATA_DIR": str(self.data_dir),
            "SUPCRAFT_PORT": str(self.port),
        })
        server = ServerProcess(self.dotnet, self.dll, env, [], self.base / "server-dev.log", self.base)
        self.servers.append(server)
        self.dev_server = server
        server.start()
        self.http = HttpClient(port=self.port)
        health = wait_ready(server, self.http)
        require(health.get("development") is True, f"dev health should report development=true: {health}")

    def read_trace(self):
        if not self.trace_file.exists():
            return []
        entries = []
        for line in self.trace_file.read_text(encoding="utf-8").splitlines():
            if line.strip():
                entries.append(json.loads(line))
        return entries

    def wait_hold_started(self):
        poll("mock renderer to enter hold", lambda: True if self.started_file.exists() else None, timeout=20)

    def verify_dev_http(self):
        client = self.http

        # Health works both under the gateway prefix and when the prefix is stripped.
        plain_status, _, plain_body = client.call("GET", "/api/health")
        prefixed_status, _, prefixed_body = client.call("GET", "/api/health", prefix=True)
        require(plain_status == 200 and prefixed_status == 200, "health must work with and without /app/supcraft prefix")
        require(parse_json(plain_body) == parse_json(prefixed_body), "prefixed and plain health responses differ")

        auth_paths = get_json(client, "GET", "/api/auth/paths", prefix=True)
        require(auth_paths.get("development") is True, f"dev auth paths should report development=true: {auth_paths}")
        require(str(self.dev_root) in [str(p) for p in auth_paths.get("roots", [])], f"dev root missing from authorized roots: {auth_paths}")

        # --- Settings and path boundary validation ---
        valid_settings = {
            "sourceDirectories": [str(self.source_root)],
            "outputDirectory": str(self.output_dir),
            "fontDirectory": str(self.fonts_dir),
            "useBuiltinFallback": False,
        }
        initial = get_json(client, "GET", "/api/settings")
        require(initial.get("settings", {}).get("sourceDirectories") == [], f"unexpected initial settings: {initial}")

        traversal = self.source_root / ".." / ".." / "outside"
        invalid_settings = [
            ("source outside root", {**valid_settings, "sourceDirectories": [str(self.outside)]}),
            ("output outside root", {**valid_settings, "outputDirectory": str(self.outside / "out")}),
            ("font outside root", {**valid_settings, "fontDirectory": str(self.outside)}),
            ("source symlink escape", {**valid_settings, "sourceDirectories": [str(self.escape_link)]}),
            ("source traversal escape", {**valid_settings, "sourceDirectories": [str(traversal)]}),
            ("output does not exist", {**valid_settings, "outputDirectory": str(self.missing_output_dir)}),
            ("source does not exist", {**valid_settings, "sourceDirectories": [str(self.missing_source_dir)]}),
            ("font does not exist", {**valid_settings, "fontDirectory": str(self.missing_font_dir)}),
        ]
        for index, (label, body) in enumerate(invalid_settings):
            expect_rejected(client, "POST", "/api/settings", body, prefix=index % 2 == 1, label=label)
        unchanged = get_json(client, "GET", "/api/settings", prefix=True)
        require(unchanged.get("settings", {}).get("sourceDirectories") == [], "rejected settings must not persist")
        require(
            not self.missing_output_dir.exists() and not self.missing_source_dir.exists() and not self.missing_font_dir.exists(),
            "rejected settings must not create missing directories",
        )

        saved = get_json(client, "POST", "/api/settings", valid_settings, prefix=True)
        require(saved.get("settings", {}).get("sourceDirectories") == [str(self.source_root)], f"saved settings mismatch: {saved}")
        require(saved.get("settings", {}).get("outputDirectory") == str(self.output_dir), f"saved output mismatch: {saved}")
        require(saved.get("settings", {}).get("fontDirectory") == str(self.fonts_dir), f"saved font mismatch: {saved}")
        require(saved.get("settings", {}).get("useBuiltinFallback") is False, f"saved fallback mismatch: {saved}")
        require(saved.get("issues") == [], f"saved settings should have no issues: {saved}")
        require(self.output_dir.is_dir(), "configured output directory must already exist")

        put_view = get_json(client, "PUT", "/api/settings", valid_settings)
        require(put_view.get("settings", {}).get("sourceDirectories") == [str(self.source_root)], "PUT settings failed")
        fetched = get_json(client, "GET", "/api/settings", prefix=True)
        require(fetched.get("settings", {}).get("sourceDirectories") == [str(self.source_root)], "GET settings lost saved sources")

        bad_after_valid = {**valid_settings, "outputDirectory": str(self.outside / "out")}
        expect_rejected(client, "PUT", "/api/settings", bad_after_valid, prefix=True, label="invalid PUT settings")
        missing_after_valid = {**valid_settings, "outputDirectory": str(self.missing_output_dir)}
        expect_rejected(client, "PUT", "/api/settings", missing_after_valid, label="missing PUT output directory")
        still_valid = get_json(client, "GET", "/api/settings")
        require(still_valid.get("settings", {}).get("outputDirectory") == str(self.output_dir), "rejected PUT changed saved settings")

        # --- Folder browsing endpoint ---
        query = urllib.parse.quote(str(self.browse_dir), safe="")
        folders = get_json(client, "GET", f"/api/folders?path={query}", prefix=True)
        require(isinstance(folders, list) and all(isinstance(item, str) for item in folders), f"/api/folders must return string array: {folders!r}")
        expected_folders = {str(self.browse_dir / "alpha"), str(self.browse_dir / "beta")}
        require(set(folders) == expected_folders, f"/api/folders returned {folders!r}, expected {sorted(expected_folders)!r}")
        for index, path in enumerate((self.outside, self.escape_link)):
            query = urllib.parse.quote(str(path), safe="")
            expect_rejected(client, "GET", f"/api/folders?path={query}", prefix=index % 2 == 1, label="folder browse out of bounds")

        # --- Scan files, recursive discovery, ignore symlinks, reject unauthorized paths ---
        files = get_json(client, "GET", "/api/files", prefix=True)
        require(isinstance(files, list), f"/api/files must return a list: {files!r}")
        scanned = {entry["path"] for entry in files}
        expected_sources = {str(self.source_a), str(self.source_b), str(self.source_c)}
        require(scanned == expected_sources, f"scan mismatch: got {sorted(scanned)!r}, expected {sorted(expected_sources)!r}")
        for entry in files:
            path = Path(entry["path"])
            require(entry.get("name") == path.name, f"scan name mismatch: {entry}")
            require(entry.get("size") == path.stat().st_size, f"scan size mismatch: {entry}")

        sub_query = urllib.parse.quote(str(self.source_a.parent), safe="")
        subset = get_json(client, "GET", f"/api/files?path={sub_query}")
        require({entry["path"] for entry in subset} == {str(self.source_a)}, f"subdirectory scan mismatch: {subset}")

        for index, path in enumerate((self.outside, self.browse_dir, self.escape_link)):
            query = urllib.parse.quote(str(path), safe="")
            expect_rejected(client, "GET", f"/api/files?path={query}", prefix=index % 2 == 0, label="file scan out of bounds")

        # --- Font analysis ---
        analysis = get_json(client, "POST", "/api/fonts/analyze", {
            "sourcePaths": [str(self.source_a)],
            "fontDirectory": str(self.fonts_dir),
            "useBuiltinFallback": False,
        })
        require(analysis.get("fileCount") == 1, f"font analysis fileCount mismatch: {analysis}")
        require(analysis.get("fontCount") == 2 and analysis.get("missingCount") == 1, f"font analysis counts mismatch: {analysis}")
        require(analysis.get("errors") == [], f"font analysis errors: {analysis.get('errors')}")
        fonts = {str(item["name"]).lower(): item for item in analysis.get("fonts", [])}
        require(fonts.get("smokefont", {}).get("available") is True, f"SmokeFont should be available: {analysis}")
        require(fonts.get("inlinemissing", {}).get("available") is False, f"InlineMissing should be missing: {analysis}")
        require(
            any(usage.get("path") == str(self.source_a) for usage in fonts["smokefont"].get("usages", [])),
            f"font usage path mismatch: {analysis}",
        )

        # --- Job A: both outputs, duplicate graphics pointing at one PNG, replacement in copy only ---
        source_a_hash = sha256(self.source_a)
        trace_before = len(self.read_trace())
        jobs = get_json(client, "POST", "/api/jobs", {
            "sourcePaths": [str(self.source_a)],
            "outputDirectory": str(self.output_dir),
            "fontDirectory": str(self.fonts_dir),
            "options": {
                "height": 1080, "frameRate": 23.976, "format": "both", "language": "zho",
                "hdr": False, "dimPercent": 33, "palettePng": True, "useGpu": False, "useBuiltinFallback": False,
            },
            "fontReplacements": {"SmokeFont": "ReplacementFont"},
        })
        require(isinstance(jobs, list) and len(jobs) == 1, f"job creation should return one job: {jobs}")
        job_a_id = jobs[0]["id"]
        job_a = wait_job(client, job_a_id, {"completed"}, prefix=True)
        require(sha256(self.source_a) == source_a_hash, "source ASS bytes changed after conversion")
        require("SmokeFont" in self.source_a.read_text(encoding="utf-8"), "source ASS should retain original font name")
        new_trace = self.read_trace()[trace_before:]
        require(
            any("ReplacementFont" in item.get("input", "") and "SmokeFont" not in item.get("input", "") for item in new_trace),
            f"font replacement was not applied to the conversion copy: {new_trace}",
        )

        outputs_a = [Path(output) for output in job_a.get("outputs", [])]
        require({path.name for path in outputs_a} == {"字幕一.sup", "字幕一.xml"}, f"both-format outputs mismatch: {outputs_a}")
        for path in outputs_a:
            require(path.is_file() and path.parent == self.output_dir, f"missing output or wrong directory: {path}")
        validate_sup(self.output_dir / "字幕一.sup", expected_end=1.5)

        bdn = ET.parse(self.output_dir / "字幕一.xml").getroot()
        graphic_values = [((node.text or "").strip()) for node in bdn.iter() if node.tag.rsplit("}", 1)[-1] == "Graphic"]
        require(len(graphic_values) >= 2, f"BDN should contain duplicate graphic references: {graphic_values}")
        require(len(set(graphic_values)) == 1, f"duplicate BDN references should share one published PNG: {graphic_values}")
        published_png = graphic_values[0]
        require(not os.path.isabs(published_png) and ".." not in Path(published_png).parts, f"BDN graphic must be local: {published_png}")
        png_files = {path.name for path in self.output_dir.glob("*.png")}
        require(published_png in png_files and len(png_files) == 1, f"published PNG mismatch: refs={graphic_values}, files={png_files}")
        require((self.output_dir / published_png).stat().st_size > 0, "published PNG is empty")

        log_a = get_text(client, f"/api/jobs/{job_a_id}/log?tail=200", prefix=True)
        require("mock-renderer" in log_a and "字幕一.ass" in log_a, f"job log missing renderer/source entries: {log_a!r}")

        # --- Job B: same basename gets a unique output name ---
        source_b_hash = sha256(self.source_b)
        jobs_b = get_json(client, "POST", "/api/jobs", {
            "sourcePaths": [str(self.source_b)],
            "outputDirectory": str(self.output_dir),
            "fontDirectory": str(self.fonts_dir),
            "options": {
                "height": 1080, "frameRate": 23.976, "format": "sup", "language": "zho",
                "hdr": False, "dimPercent": 33, "palettePng": False, "useGpu": False, "useBuiltinFallback": False,
            },
            "fontReplacements": {},
        }, prefix=True)
        require(len(jobs_b) == 1, f"second job creation mismatch: {jobs_b}")
        job_b = wait_job(client, jobs_b[0]["id"], {"completed"})
        outputs_b = [Path(output) for output in job_b.get("outputs", [])]
        require(len(outputs_b) == 1 and outputs_b[0].name == "字幕一_2.sup", f"duplicate source basename should produce _2 output: {outputs_b}")
        require(outputs_b[0].is_file() and sha256(self.source_b) == source_b_hash, f"second conversion output/source invalid: {outputs_b}")

        # --- Invalid job options are rejected before enqueue ---
        jobs_before = get_json(client, "GET", "/api/jobs", prefix=True)
        ids_before = {job["id"] for job in jobs_before}
        base_options = {
            "height": 1080, "frameRate": 23.976, "format": "sup", "language": "zho",
            "hdr": False, "dimPercent": 33, "palettePng": False, "useGpu": False, "useBuiltinFallback": False,
        }
        bad_options = [
            ("height", {"height": 999}),
            ("frameRate", {"frameRate": 12}),
            ("format", {"format": "mkv"}),
            ("language", {"language": "zh"}),
            ("dimPercent", {"dimPercent": 101}),
            ("high resolution sup", {"height": 1440, "format": "sup"}),
            ("high resolution both", {"height": 2160, "format": "both"}),
        ]
        base_job = {
            "sourcePaths": [str(self.source_a)],
            "outputDirectory": str(self.output_dir),
            "fontDirectory": str(self.fonts_dir),
            "options": base_options,
            "fontReplacements": {},
        }
        for index, (label, overrides) in enumerate(bad_options):
            body = {**base_job, "options": {**base_options, **overrides}}
            expect_rejected(client, "POST", "/api/jobs", body, prefix=index % 2 == 1, label=f"invalid job {label}")
        jobs_after = get_json(client, "GET", "/api/jobs")
        require({job["id"] for job in jobs_after} == ids_before, "invalid job request must not enqueue a job")

        # Also reject out-of-bounds paths at enqueue time.
        expect_rejected(client, "POST", "/api/jobs", {**base_job, "sourcePaths": [str(self.outside_secret)]}, label="job source outside root")
        expect_rejected(client, "POST", "/api/jobs", {**base_job, "outputDirectory": str(self.outside / "out")}, prefix=True, label="job output outside root")
        expect_rejected(client, "POST", "/api/jobs", {**base_job, "fontDirectory": str(self.outside)}, label="job font outside root")

        # --- Job C: cancel a held running job, retry creates a new ID and succeeds ---
        write_text(self.hold_file, "hold")
        if self.started_file.exists():
            self.started_file.unlink()
        source_c_hash = sha256(self.source_c)
        jobs_c = get_json(client, "POST", "/api/jobs", {
            "sourcePaths": [str(self.source_c)],
            "outputDirectory": str(self.output_dir),
            "fontDirectory": str(self.fonts_dir),
            "options": base_options,
            "fontReplacements": {},
        })
        require(len(jobs_c) == 1, f"cancel job creation mismatch: {jobs_c}")
        canceled_id = jobs_c[0]["id"]
        self.wait_hold_started()
        running = get_json(client, "GET", f"/api/jobs/{canceled_id}", prefix=True)
        require(running.get("status") == "running", f"held job should be running before cancel: {running}")

        get_json(client, "POST", f"/api/jobs/{canceled_id}/cancel", {}, prefix=True)
        canceled = wait_job(client, canceled_id, {"canceled"})
        require(canceled.get("status") == "canceled", f"job did not become canceled: {canceled}")
        require(self.hold_file.exists(), "hold marker disappeared before cancel completed")
        self.hold_file.unlink()

        canceled_log = get_text(client, f"/api/jobs/{canceled_id}/log?tail=100")
        require("等待取消.ass" in canceled_log, f"canceled job log missing source: {canceled_log!r}")

        retry_response = get_json(client, "POST", f"/api/jobs/{canceled_id}/retry", {})
        if isinstance(retry_response, list):
            require(len(retry_response) == 1, f"retry should return one job: {retry_response}")
            retry_response = retry_response[0]
        require(isinstance(retry_response, dict) and retry_response.get("id"), f"retry response missing job id: {retry_response}")
        new_id = retry_response["id"]
        require(new_id != canceled_id, "retry must create a new job ID")
        old_job = get_json(client, "GET", f"/api/jobs/{canceled_id}")
        require(old_job.get("status") == "canceled", "canceled job record must remain canceled after retry")
        retried = wait_job(client, new_id, {"completed"}, prefix=True)
        retried_outputs = [Path(output) for output in retried.get("outputs", [])]
        require(len(retried_outputs) == 1 and retried_outputs[0].name == "等待取消.sup", f"retried job outputs mismatch: {retried_outputs}")
        require(retried_outputs[0].is_file() and sha256(self.source_c) == source_c_hash, "retried job output/source invalid")
        retried_log = get_text(client, f"/api/jobs/{new_id}/log?tail=200", prefix=True)
        require("等待取消.ass" in retried_log and "mock-renderer" in retried_log, f"retried job log incomplete: {retried_log!r}")

        self.expected_jobs = {
            job_a_id: "completed",
            jobs_b[0]["id"]: "completed",
            canceled_id: "canceled",
            new_id: "completed",
        }
        self.expected_outputs = {
            job_a_id: sorted(str(path) for path in outputs_a),
            jobs_b[0]["id"]: sorted(str(path) for path in outputs_b),
            canceled_id: [],
            new_id: sorted(str(path) for path in retried_outputs),
        }
        self.job_a_id = job_a_id
        self.new_id = new_id

    def verify_special_filenames(self):
        client = self.http
        regression_root = self.source_root / "回归"

        def write_source(path):
            write_text(path, ASS_TEMPLATE)
            self.expected_source_paths.add(str(path))

        def run_job(source, output_format):
            options = {
                "height": 1080, "frameRate": 23.976, "format": output_format, "language": "zho",
                "hdr": False, "dimPercent": 33, "palettePng": True, "useGpu": False, "useBuiltinFallback": False,
            }
            jobs = get_json(client, "POST", "/api/jobs", {
                "sourcePaths": [str(source)],
                "outputDirectory": str(self.output_dir),
                "fontDirectory": str(self.fonts_dir),
                "options": options,
                "fontReplacements": {},
            })
            require(isinstance(jobs, list) and len(jobs) == 1, f"regression job creation mismatch: {jobs}")
            job_id = jobs[0]["id"]
            job = wait_job(client, job_id, {"completed"})
            outputs = [Path(output) for output in job.get("outputs", [])]
            require(all(path.is_file() and path.parent == self.output_dir for path in outputs), f"invalid regression outputs: {outputs}")
            self.expected_jobs[job_id] = "completed"
            self.expected_outputs[job_id] = sorted(str(path) for path in outputs)
            return outputs

        def check_bdn(xml_path, png_name):
            require(xml_path.is_file(), f"missing BDN XML: {xml_path}")
            require(len(png_name.encode("utf-8")) <= 255, f"published PNG name exceeds filesystem byte limit: {png_name!r}")
            root = ET.parse(xml_path).getroot()
            refs = [((node.text or "").strip()) for node in root.iter() if node.tag.rsplit("}", 1)[-1] == "Graphic"]
            require(len(refs) >= 2, f"BDN should contain duplicate graphic references: {refs}")
            require(set(refs) == {png_name}, f"BDN Graphic references mismatch: refs={refs!r}, expected={png_name!r}")
            for ref in refs:
                require(not os.path.isabs(ref) and ".." not in Path(ref).parts, f"BDN graphic must be local: {ref}")
                png_path = self.output_dir / ref
                require(png_path.is_file() and png_path.stat().st_size > 0, f"published PNG mismatch: {ref}")

        def utf8_prefix(text, max_bytes):
            result = []
            used = 0
            for char in text:
                size = len(char.encode("utf-8"))
                if used + size > max_bytes:
                    break
                result.append(char)
                used += size
            return "".join(result)

        # Special punctuation and trailing dots must be preserved verbatim; literal ? and *
        # in a name must not act as wildcards against unrelated existing files.
        special_stem = "特殊 空格 [方括号] (圆括号) ＋，。！？ #&+?* -— 😀."
        special_a = regression_root / "a" / (special_stem + ".ass")
        special_b = regression_root / "b" / (special_stem + ".ass")
        write_source(special_a)
        write_source(special_b)
        decoy_stem = special_stem.replace("?", "Q").replace("*", "X")
        decoy_png = self.output_dir / (decoy_stem + "_000000.png")
        decoy_bytes = b"decoy-not-ours"
        decoy_png.write_bytes(decoy_bytes)

        outputs = run_job(special_a, "both")
        require(
            {path.name for path in outputs} == {special_stem + ".sup", special_stem + ".xml"},
            f"special punctuation in output name was altered: {outputs}",
        )
        validate_sup(self.output_dir / (special_stem + ".sup"), expected_end=1.5)
        check_bdn(self.output_dir / (special_stem + ".xml"), special_stem + "_000000.png")
        require(decoy_png.read_bytes() == decoy_bytes, "wildcard-looking decoy PNG was overwritten")

        outputs = run_job(special_b, "both")
        duplicate_base = special_stem + "_2"
        require(
            {path.name for path in outputs} == {duplicate_base + ".sup", duplicate_base + ".xml"},
            f"duplicate special-character basename should use _2 suffix: {outputs}",
        )
        validate_sup(self.output_dir / (duplicate_base + ".sup"), expected_end=1.5)
        check_bdn(self.output_dir / (duplicate_base + ".xml"), duplicate_base + "_000000.png")

        # Existing files/directories at target paths must force a suffix rather than be overwritten.
        conflict_stem = "目录冲突 ?*"
        conflict_source = regression_root / "conflict" / (conflict_stem + ".ass")
        write_source(conflict_source)
        conflict_dirs = [self.output_dir / (conflict_stem + suffix + ".sup") for suffix in ("", "_2")]
        for directory in conflict_dirs:
            directory.mkdir(parents=True, exist_ok=True)
            write_text(directory / "keep.txt", "keep\n")
        xml_blocker = self.output_dir / (conflict_stem + ".xml")
        xml_blocker.mkdir(parents=True, exist_ok=True)
        outputs = run_job(conflict_source, "sup")
        require(
            {path.name for path in outputs} == {conflict_stem + "_3.sup"},
            f"directory conflicts should produce _3 suffix: {outputs}",
        )
        validate_sup(self.output_dir / (conflict_stem + "_3.sup"), expected_end=1.5)
        require(all(directory.is_dir() and (directory / "keep.txt").read_text(encoding="utf-8") == "keep\n" for directory in conflict_dirs), "existing .sup directories were overwritten")
        require(xml_blocker.is_dir(), "existing .xml directory was overwritten")

        png_stem = "PNG目录冲突 ?*"
        png_source = regression_root / "png_conflict" / (png_stem + ".ass")
        write_source(png_source)
        png_blocker = self.output_dir / (png_stem + "_000000.png")
        png_blocker.mkdir(parents=True, exist_ok=True)
        write_text(png_blocker / "keep.txt", "keep\n")
        outputs = run_job(png_source, "bdn")
        png_conflict_base = png_stem + "_2"
        require(
            {path.name for path in outputs} == {png_conflict_base + ".xml"},
            f"directory conflict at PNG target should produce _2 suffix: {outputs}",
        )
        check_bdn(self.output_dir / (png_conflict_base + ".xml"), png_conflict_base + "_000000.png")
        require(png_blocker.is_dir() and (png_blocker / "keep.txt").read_text(encoding="utf-8") == "keep\n", "existing PNG directory was overwritten")

        # SUP-only may use the full 251-byte stem; BDN must reserve room for _000000.png and _2.
        long_stem = "长" * 83 + "ab"
        require(len(long_stem.encode("utf-8")) == 251, "long filename fixture must have a 251-byte stem")
        long_source = regression_root / "long" / (long_stem + ".ass")
        path_max = 1024 if sys.platform == "darwin" else 4096
        require(len(str(long_source).encode("utf-8")) < path_max, "long source path exceeds platform PATH_MAX")
        write_source(long_source)

        outputs = run_job(long_source, "sup")
        long_sup = long_stem + ".sup"
        require(len(long_sup.encode("utf-8")) == 255, "long SUP fixture must fit the 255-byte filename limit")
        require(
            {path.name for path in outputs} == {long_sup},
            f"SUP-only output should keep the complete 251-byte stem: {outputs}",
        )
        require(len(str(self.output_dir / long_sup).encode("utf-8")) < path_max, "long SUP path exceeds platform PATH_MAX")
        validate_sup(self.output_dir / long_sup, expected_end=1.5)

        bdn_base = utf8_prefix(long_stem, 244)
        require(bdn_base and long_stem.startswith(bdn_base) and len(bdn_base.encode("utf-8")) <= 244, f"invalid BDN truncation: {bdn_base!r}")
        outputs = run_job(long_source, "bdn")
        require(
            {path.name for path in outputs} == {bdn_base + ".xml"},
            f"long BDN output name mismatch: {outputs}",
        )
        check_bdn(self.output_dir / (bdn_base + ".xml"), bdn_base + "_000000.png")

        bdn_duplicate_base = utf8_prefix(long_stem, 244 - len("_2")) + "_2"
        outputs = run_job(long_source, "bdn")
        require(
            {path.name for path in outputs} == {bdn_duplicate_base + ".xml"},
            f"long duplicate BDN output name mismatch: {outputs}",
        )
        require(len(bdn_duplicate_base.encode("utf-8")) <= 244, "conflict suffix exceeded reserved BDN stem budget")
        check_bdn(self.output_dir / (bdn_duplicate_base + ".xml"), bdn_duplicate_base + "_000000.png")

    def verify_restart(self):
        self.dev_server.stop()
        env = self.base_env()
        env.update({
            "SUPCRAFT_DEV": "1",
            "SUPCRAFT_DEV_ROOTS": str(self.dev_root),
            "SUPCRAFT_APP_DIR": str(self.app_dir),
            "SUPCRAFT_DATA_DIR": str(self.data_dir),
            "SUPCRAFT_PORT": str(self.port),
        })
        server = ServerProcess(self.dotnet, self.dll, env, [], self.base / "server-dev-restart.log", self.base)
        self.servers.append(server)
        self.dev_server = server
        server.start()
        wait_ready(server, self.http)

        settings_view = get_json(self.http, "GET", "/api/settings", prefix=True)
        saved = settings_view.get("settings", {})
        require(saved.get("sourceDirectories") == [str(self.source_root)], f"settings sources not persisted: {saved}")
        require(saved.get("outputDirectory") == str(self.output_dir), f"settings output not persisted: {saved}")
        require(saved.get("fontDirectory") == str(self.fonts_dir), f"settings font not persisted: {saved}")
        require(saved.get("useBuiltinFallback") is False, f"settings fallback not persisted: {saved}")

        jobs = get_json(self.http, "GET", "/api/jobs")
        by_id = {job["id"]: job for job in jobs}
        for job_id, status in self.expected_jobs.items():
            require(job_id in by_id, f"job {job_id} missing after restart")
            require(by_id[job_id].get("status") == status, f"job {job_id} status changed after restart: {by_id[job_id]}")
            expected_outputs = self.expected_outputs.get(job_id)
            require(expected_outputs is not None, f"missing expected outputs for job {job_id}")
            actual_outputs = sorted(str(Path(output)) for output in (by_id[job_id].get("outputs") or []))
            require(actual_outputs == expected_outputs, f"job {job_id} outputs changed after restart: {actual_outputs!r} != {expected_outputs!r}")
            require(all(Path(output).is_file() for output in actual_outputs), f"job {job_id} outputs missing after restart")
        require(all(Path(output).is_file() for output in by_id[self.job_a_id].get("outputs", [])), "job outputs missing after restart")
        require(all(Path(output).is_file() for output in by_id[self.new_id].get("outputs", [])), "retried outputs missing after restart")

        restart_log = get_text(self.http, f"/api/jobs/{self.job_a_id}/log?tail=200", prefix=True)
        require("mock-renderer" in restart_log and "字幕一.ass" in restart_log, f"job log not persisted: {restart_log!r}")
        rescan = get_json(self.http, "GET", "/api/files")
        rescanned = {entry["path"] for entry in rescan}
        require(rescanned == self.expected_source_paths, f"scan state changed after restart: {sorted(rescanned)!r} != {sorted(self.expected_source_paths)!r}")

    def verify_production_socket(self):
        env = self.base_env()
        env.update({
            "TRIM_APPDEST": str(self.prod_app),
            "TRIM_PKGVAR": str(self.prod_data),
            "TRIM_DATA_ACCESSIBLE_PATHS": str(self.prod_root),
            "SUPCRAFT_SOCKET": str(self.socket_path),
        })
        server = ServerProcess(self.dotnet, self.dll, env, [], self.base / "server-prod.log", self.base)
        self.servers.append(server)
        server.start()
        client = HttpClient(socket_path=self.socket_path)
        health = wait_ready(server, client)
        require(health.get("development") is False, f"production health should report development=false: {health}")

        forbidden = [
            self.base, self.dev_root, self.prod_root, self.prod_data, self.prod_app,
            self.socket_path, self.dll.parent, self.web_root, self.tools_dir,
        ]
        for prefix in (False, True):
            status, _, payload = client.call("GET", "/api/health", prefix=prefix)
            require(status == 200, f"production /api/health failed: {status} {payload[:300]!r}")
            body = parse_json(payload)
            require(body.get("development") is False, f"production health development mismatch: {body}")
            assert_health_safe(body, forbidden)

        for prefix in (False, True):
            status, _, payload = client.call("GET", "/api/settings", prefix=prefix)
            require(status == 403, f"production /api/settings without admin must be 403, got {status}: {payload[:300]!r}")

        production_auth_cases = [
            ("missing admin", {"X-Trim-Userid": "1000"}),
            ("missing uid", {"X-Trim-Isadmin": "true"}),
            ("missing token", {"X-Trim-Isadmin": "true", "X-Trim-Userid": "1000"}),
        ]
        for label, headers in production_auth_cases:
            for prefix in (False, True):
                status, _, payload = client.call("GET", "/api/settings", prefix=prefix, headers=headers)
                require(
                    status == 403,
                    f"production /api/settings with {label} must be 403, got {status}: {payload[:300]!r}",
                )

    def run(self):
        self.setup()
        self.start_dev()
        self.verify_dev_http()
        self.verify_special_filenames()
        self.verify_restart()
        self.verify_production_socket()
        print("SMOKE OK")


def main():
    parser = argparse.ArgumentParser(description="SupCraft.Server integration smoke test")
    parser.add_argument("dll", help="path to built SupCraft.Server.dll")
    args = parser.parse_args()
    dll = Path(args.dll).expanduser().resolve()
    if not dll.is_file():
        parser.error(f"server dll not found: {dll}")
    dotnet = shutil.which("dotnet")
    if not dotnet:
        parser.error("dotnet executable not found on PATH")
    smoke = SmokeTest(dll, dotnet)
    try:
        smoke.run()
    finally:
        smoke.cleanup()


if __name__ == "__main__":
    main()
