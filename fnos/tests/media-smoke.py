#!/usr/bin/env python3
"""Media listing, PGS download, subtitle matching and MKV mux smoke test.

Usage: python3 fnos/tests/media-smoke.py /path/to/SupCraft.Server.dll

Independent companion to smoke.py. Uses only the Python standard library,
a temporary isolated directory, a mock mkvmerge (SUPCRAFT_MKVMERGE) and dev mode.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import struct
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from smoke import (  # noqa: E402
    ASS_TEMPLATE,
    SmokeTest,
    get_json,
    get_text,
    require,
    wait_job,
    write_text,
)


MOCK_MKVMERGE = r'''#!/usr/bin/env python3
import json, os, sys, time

args = sys.argv[1:]
tool_dir = os.path.dirname(os.path.abspath(__file__))
trace_path = os.path.join(tool_dir, "mkv-trace.jsonl")
fail_file = os.path.join(tool_dir, "mkv-fail.txt")
delay_file = os.path.join(tool_dir, "mkv-delay.txt")
mux_warn_file = os.path.join(tool_dir, "mkv-mux-warn.txt")
identify_issue_file = os.path.join(tool_dir, "mkv-identify-issue.txt")
drop_track_file = os.path.join(tool_dir, "mkv-drop-track.txt")
MOCK_HEADER = b"MOCKMKV\n"
INPUT_MARKER = b"\n--INPUT--\n"


def read_tokens(path):
    try:
        with open(path, encoding="utf-8") as stream:
            return [line.strip() for line in stream.read().splitlines() if line.strip()]
    except OSError:
        return []


def option_value(argv, names):
    value = None
    for index, token in enumerate(argv):
        for name in names:
            if token == name and index + 1 < len(argv):
                value = argv[index + 1]
            elif token.startswith(name + "="):
                value = token.split("=", 1)[1]
    return value


def write_trace(entry):
    record = dict(entry)
    record["tool"] = "mkvmerge"
    with open(trace_path, "a", encoding="utf-8") as stream:
        stream.write(json.dumps(record, ensure_ascii=False) + "\n")


def video_tracks():
    return [
        {
            "id": 0,
            "type": "video",
            "codec": "V_MPEG4/ISO/AVC",
            "properties": {
                "default_track": True,
                "forced_track": False,
                "language": "und",
                "number": 1,
            },
        },
        {
            "id": 1,
            "type": "audio",
            "codec": "A_AAC",
            "properties": {
                "default_track": True,
                "forced_track": False,
                "language": "jpn",
                "number": 2,
            },
        },
        {
            "id": 2,
            "type": "subtitles",
            "codec": "S_TEXT/ASS",
            "properties": {
                "default_track": True,
                "forced_track": False,
                "language": "zho",
                "number": 3,
                "track_name": "旧字幕一",
            },
        },
        {
            "id": 3,
            "type": "subtitles",
            "codec": "S_TEXT/ASS",
            "properties": {
                "default_track": True,
                "forced_track": False,
                "language": "zho",
                "number": 4,
                "track_name": "旧字幕二",
            },
        },
    ]


def sub_tracks():
    return [
        {
            "id": 0,
            "type": "subtitles",
            "codec": "S_HDMV/PGS",
            "properties": {
                "default_track": False,
                "forced_track": False,
                "language": "und",
                "number": 1,
            },
        }
    ]


def muxed_tracks(target):
    try:
        with open(target, "rb") as stream:
            data = stream.read()
    except OSError:
        return None
    if not data.startswith(MOCK_HEADER):
        return None
    body = data[len(MOCK_HEADER):]
    meta_raw = body.split(INPUT_MARKER, 1)[0]
    try:
        meta = json.loads(meta_raw.decode("utf-8"))
    except (UnicodeDecodeError, ValueError):
        meta = {}
    inputs = meta.get("inputs") or []
    mux_args = meta.get("args") or []
    language = (option_value(mux_args, ("--language",)) or "zh-Hans").split(":", 1)[-1].strip() or "zh-Hans"
    track_name = (option_value(mux_args, ("--track-name",)) or "简体中文").split(":", 1)[-1].strip() or "简体中文"
    tracks = video_tracks() if any(str(path).lower().endswith(".mkv") for path in inputs) else []
    for track in tracks:
        if track["type"].startswith("subtitle"):
            track["properties"]["default_track"] = False
    tracks.append(
        {
            "id": len(tracks),
            "type": "subtitles",
            "codec": "S_HDMV/PGS",
            "properties": {
                "default_track": True,
                "forced_track": False,
                "language": "chi" if language.lower().startswith("zh") else language,
                "language_ietf": language,
                "track_name": track_name,
                "number": len(tracks) + 1,
            },
        }
    )
    drop_tokens = read_tokens(drop_track_file)
    if drop_tokens:
        haystack = " ".join(
            [str(target)]
            + [str(path) for path in inputs]
            + [str(token) for token in mux_args]
        )
        if any(token in haystack for token in drop_tokens):
            tracks = [track for track in tracks if track.get("type") != "audio"]
    return tracks


def identify(target):
    size = os.path.getsize(target) if os.path.exists(target) else 0
    if target.lower().endswith(".sup"):
        tracks = sub_tracks()
    else:
        tracks = muxed_tracks(target) if os.path.isfile(target) else None
        if tracks is None:
            tracks = video_tracks()
    payload = {
        "attachments": [
            {
                "id": 0,
                "type": "image",
                "content_type": "image/jpeg",
                "file_name": "cover.jpg",
                "size": 32,
                "properties": {
                    "file_name": "cover.jpg",
                    "mime_type": "image/jpeg",
                    "description": "",
                    "uid": 1,
                },
            }
        ],
        "chapters": 1,
        "container": {
            "recognized": True,
            "supported": True,
            "type": "Matroska",
        },
        "errors": [],
        "file": {"name": target, "size": size},
        "identification_format_version": 18,
        "tracks": tracks,
        "warnings": [],
    }
    for line in read_tokens(identify_issue_file):
        kind, separator, token = line.partition(":")
        kind = kind.strip()
        token = token.strip()
        if separator and kind in ("warnings", "errors") and token and token in target:
            payload[kind].append(f"mock-identify-{kind}: {token}")
    write_trace({"action": "identify", "target": target, "args": args})
    print(json.dumps(payload, ensure_ascii=False), flush=True)


if args and args[0] in ("--version", "-V"):
    print("mkvmerge v82.0 ('mock') 64-bit", flush=True)
    sys.exit(0)

if not args or any(arg in ("-h", "--help") for arg in args):
    print("mkvmerge mock", flush=True)
    sys.exit(0)

identify_mode = any(arg in ("-J", "--identify", "-i") for arg in args) or (
    "--identification-format" in args and "-o" not in args and "--output" not in args
)
if identify_mode:
    candidates = [
        arg
        for arg in args
        if not arg.startswith("-") and arg != "json" and os.path.isfile(arg)
    ]
    identify(candidates[-1] if candidates else "input.mkv")
    sys.exit(0)

output = None
for index, arg in enumerate(args):
    if arg in ("-o", "--output") and index + 1 < len(args):
        output = args[index + 1]
    elif arg.startswith("--output="):
        output = arg.split("=", 1)[1]

inputs = [
    arg
    for arg in args
    if not arg.startswith("-") and os.path.isfile(arg) and arg != output
]

write_trace({"action": "mux", "args": args, "output": output, "inputs": inputs})

if os.path.exists(delay_file):
    try:
        delay_text = open(delay_file, encoding="utf-8").read()
    except OSError:
        delay_text = ""
    delay_tokens = [line.strip() for line in delay_text.splitlines() if line.strip()]
    if delay_tokens and any(token in " ".join(args) for token in delay_tokens):
        time.sleep(0.8)

joined = " ".join(args)
forced_failure = False
if os.path.exists(fail_file):
    try:
        text = open(fail_file, encoding="utf-8").read()
    except OSError:
        text = ""
    tokens = [line.strip() for line in text.splitlines() if line.strip()]
    for token in tokens:
        if token in joined:
            forced_failure = True
            print("mock-mkvmerge: forced failure for " + token, file=sys.stderr, flush=True)
            break

if forced_failure:
    sys.exit(2)

warning_token = None
for token in read_tokens(mux_warn_file):
    if token in joined:
        warning_token = token
        break

if not output:
    print("mock-mkvmerge: missing output path", file=sys.stderr, flush=True)
    sys.exit(1)

parent = os.path.dirname(output)
if parent:
    os.makedirs(parent, exist_ok=True)
payload = bytearray(MOCK_HEADER)
payload.extend(
    json.dumps({"output": output, "args": args, "inputs": inputs}, ensure_ascii=False).encode("utf-8")
)
for path in inputs:
    try:
        data = open(path, "rb").read()
    except OSError:
        data = b""
    payload.extend(INPUT_MARKER)
    payload.extend(data)
with open(output, "wb") as stream:
    stream.write(payload)
print("mock-mkvmerge: wrote " + output, flush=True)
if warning_token is not None:
    print("mock-mkvmerge: warning: forced warning for " + warning_token, file=sys.stderr, flush=True)
    sys.exit(1)
'''


def sup_bytes(payload: bytes, pts: int = 90000 * 10) -> bytes:
    return struct.pack(">2sI5sH", b"PG", pts, b"\x00" * 5, len(payload)) + payload


def expect_api_error(client, method, path, body=None, *, prefix=False, label=None):
    status, _, payload = client.call(method, path, body=body, prefix=prefix)
    if not 400 <= status < 500:
        raise AssertionError(
            f"{label or method + ' ' + path} should be rejected with 4xx, got {status}: {payload[:400]!r}"
        )
    return status


class MediaSmokeTest(SmokeTest):
    def setup(self):
        super().setup()
        self.mkvmerge = self.tools_dir / "mock_mkvmerge.py"
        self.mkv_trace_file = self.tools_dir / "mkv-trace.jsonl"
        self.mkv_fail_file = self.tools_dir / "mkv-fail.txt"
        self.mkv_delay_file = self.tools_dir / "mkv-delay.txt"
        self.mkv_warn_file = self.tools_dir / "mkv-mux-warn.txt"
        self.mkv_identify_issue_file = self.tools_dir / "mkv-identify-issue.txt"
        self.mkv_drop_track_file = self.tools_dir / "mkv-drop-track.txt"
        write_text(self.mkvmerge, MOCK_MKVMERGE)
        os.chmod(self.mkvmerge, 0o755)

        # Outside media files used for ACL and symlink-escape checks.
        self.outside_sup = self.outside / "secret.sup"
        self.outside_sup.write_bytes(sup_bytes(b"OUTSIDE-SECRET-PGS"))
        self.outside_mkv = self.outside / "secret.mkv"
        self.outside_mkv.write_bytes(b"\x1a\x45\xdf\xa3OUTSIDE-SECRET-MKV")
        self.outside_secret_dir.mkdir(parents=True, exist_ok=True)
        (self.outside_secret_dir / "leak.sup").write_bytes(sup_bytes(b"LEAK-PGS"))
        (self.outside_secret_dir / "leak.mkv").write_bytes(b"\x1a\x45\xdf\xa3LEAK-MKV")

        self.escape_sup_link = self.dev_root / "逃逸上标.sup"
        os.symlink(self.outside_sup, self.escape_sup_link)
        self.escape_mkv_link = self.dev_root / "逃逸视频.mkv"
        os.symlink(self.outside_mkv, self.escape_mkv_link)
        self.escape_dir_link = self.dev_root / "逃逸媒体目录"
        os.symlink(self.outside_secret_dir, self.escape_dir_link, target_is_directory=True)

        # Current-directory listing fixtures and the 2000-entry cap fixture.
        self.list_dir = self.dev_root / "列表"
        self.list_dir.mkdir(parents=True, exist_ok=True)
        (self.list_dir / "第一.sup").write_bytes(sup_bytes(b"LIST-SUP-1"))
        (self.list_dir / "第二.sup").write_bytes(sup_bytes(b"LIST-SUP-2"))
        (self.list_dir / "视频一.mkv").write_bytes(b"\x1a\x45\xdf\xa3LIST-MKV-1")
        (self.list_dir / "视频二.mkv").write_bytes(b"\x1a\x45\xdf\xa3LIST-MKV-2")
        write_text(self.list_dir / "忽略.ass", ASS_TEMPLATE)
        nested = self.list_dir / "子目录"
        nested.mkdir(parents=True, exist_ok=True)
        (nested / "嵌套.sup").write_bytes(sup_bytes(b"NESTED-SUP"))
        (nested / "嵌套.mkv").write_bytes(b"\x1a\x45\xdf\xa3NESTED-MKV")
        os.symlink(self.outside_sup, self.list_dir / "外部链接.sup")
        os.symlink(self.outside_mkv, self.list_dir / "外部链接.mkv")
        os.symlink(self.outside_secret_dir, self.list_dir / "外部目录", target_is_directory=True)

        self.cap_dir = self.dev_root / "上限列表"
        self.cap_dir.mkdir(parents=True, exist_ok=True)
        for index in range(2005):
            (self.cap_dir / f"cap_{index:04d}.sup").touch()

        # PGS download fixtures.
        self.sup_dir = self.dev_root / "读取"
        self.sup_dir.mkdir(parents=True, exist_ok=True)
        self.sup_file = self.sup_dir / "原始字幕.sup"
        self.sup_payload = sup_bytes(b"RAW-PGS-PAYLOAD-\x00\x01\x02\xff", pts=90000 * 7)
        self.sup_file.write_bytes(self.sup_payload)
        self.large_sup = self.sup_dir / "超大.sup"
        with open(self.large_sup, "wb") as stream:
            stream.truncate(512 * 1024 * 1024 + 1)

        # Match fixtures: exact, keyword, ambiguous, none and wrong episode.
        self.video_dir = self.dev_root / "媒体" / "视频"
        self.sub_dir = self.dev_root / "媒体" / "字幕"
        self.video_dir.mkdir(parents=True, exist_ok=True)
        self.sub_dir.mkdir(parents=True, exist_ok=True)

        self.exact_video = self.video_dir / "同名.S01E01.mkv"
        self.exact_sub = self.sub_dir / "同名.S01E01.sup"
        self.exact_video.write_bytes(b"\x1a\x45\xdf\xa3EXACT-VIDEO")
        self.exact_sub.write_bytes(sup_bytes(b"EXACT-SUB"))

        self.keyword_video = self.video_dir / "关键词.S01E02.mkv"
        self.keyword_sub = self.sub_dir / "关键词.S01E02.简体.sup"
        self.keyword_video.write_bytes(b"\x1a\x45\xdf\xa3KEYWORD-VIDEO")
        self.keyword_sub.write_bytes(sup_bytes(b"KEYWORD-SUB"))

        self.ambiguous_video = self.video_dir / "歧义.S01E03.mkv"
        self.ambiguous_sub_a = self.sub_dir / "歧义.S01E03.简中.sup"
        self.ambiguous_sub_b = self.sub_dir / "歧义.S01E03.简繁.sup"
        self.ambiguous_video.write_bytes(b"\x1a\x45\xdf\xa3AMBIGUOUS-VIDEO")
        self.ambiguous_sub_a.write_bytes(sup_bytes(b"AMBIGUOUS-SUB-A"))
        self.ambiguous_sub_b.write_bytes(sup_bytes(b"AMBIGUOUS-SUB-B"))

        self.missing_video = self.video_dir / "缺失.S01E04.mkv"
        self.missing_video.write_bytes(b"\x1a\x45\xdf\xa3MISSING-VIDEO")

        self.wrong_video = self.video_dir / "错集.S01E05.1080p.mkv"
        self.wrong_sub = self.sub_dir / "错集.S01E06.sup"
        self.wrong_video.write_bytes(b"\x1a\x45\xdf\xa3WRONG-EPISODE-VIDEO")
        self.wrong_sub.write_bytes(sup_bytes(b"WRONG-EPISODE-SUB"))

        write_text(self.video_dir / "说明.txt", "ignore\n")
        write_text(self.sub_dir / "说明.txt", "ignore\n")
        nested_match = self.sub_dir / "子目录"
        nested_match.mkdir(parents=True, exist_ok=True)
        (nested_match / "嵌套.sup").write_bytes(sup_bytes(b"NESTED-MATCH-SUP"))
        os.symlink(self.outside_mkv, self.video_dir / "逃逸视频.mkv")
        os.symlink(self.outside_sup, self.sub_dir / "逃逸字幕.sup")
        os.symlink(self.outside_secret_dir, self.sub_dir / "逃逸子目录", target_is_directory=True)

        # Mux job fixtures.
        self.mux_input_dir = self.dev_root / "待封装"
        self.mux_input_dir.mkdir(parents=True, exist_ok=True)
        self.mux_video = self.mux_input_dir / "成功一.mkv"
        self.mux_sub = self.mux_input_dir / "成功一.sup"
        self.mux_video.write_bytes(b"\x1a\x45\xdf\xa3" + "PAYLOAD-成功一".encode("utf-8"))
        self.mux_sub.write_bytes(sup_bytes("PAYLOAD-SUB-成功一".encode("utf-8")))
        self.mux_video2 = self.mux_input_dir / "成功二.mkv"
        self.mux_sub2 = self.mux_input_dir / "成功二.sup"
        self.mux_video2.write_bytes(b"\x1a\x45\xdf\xa3" + "PAYLOAD-成功二".encode("utf-8"))
        self.mux_sub2.write_bytes(sup_bytes("PAYLOAD-SUB-成功二".encode("utf-8")))
        self.mux_fail_video = self.mux_input_dir / "需要失败.mkv"
        self.mux_fail_sub = self.mux_input_dir / "需要失败.sup"
        self.mux_fail_video.write_bytes(b"\x1a\x45\xdf\xa3" + "PAYLOAD-需要失败".encode("utf-8"))
        self.mux_fail_sub.write_bytes(sup_bytes("PAYLOAD-SUB-需要失败".encode("utf-8")))

        self.dup_dir_a = self.mux_input_dir / "重复A"
        self.dup_dir_b = self.mux_input_dir / "重复B"
        self.dup_dir_a.mkdir(parents=True, exist_ok=True)
        self.dup_dir_b.mkdir(parents=True, exist_ok=True)
        self.dup_video_a = self.dup_dir_a / "重名.mkv"
        self.dup_sub_a = self.dup_dir_a / "重名.sup"
        self.dup_video_b = self.dup_dir_b / "重名.mkv"
        self.dup_sub_b = self.dup_dir_b / "重名.sup"
        self.dup_video_a.write_bytes(b"\x1a\x45\xdf\xa3PAYLOAD-DUP-A")
        self.dup_sub_a.write_bytes(sup_bytes(b"PAYLOAD-SUB-DUP-A"))
        self.dup_video_b.write_bytes(b"\x1a\x45\xdf\xa3PAYLOAD-DUP-B")
        self.dup_sub_b.write_bytes(sup_bytes(b"PAYLOAD-SUB-DUP-B"))

        self.placeholder_video = self.mux_input_dir / "占位.mkv"
        self.placeholder_sub = self.mux_input_dir / "占位.sup"
        self.placeholder_video.write_bytes(b"\x1a\x45\xdf\xa3" + "PAYLOAD-占位".encode("utf-8"))
        self.placeholder_sub.write_bytes(sup_bytes("PAYLOAD-SUB-占位".encode("utf-8")))

        self.output_parent = self.dev_root / "封装输出"
        self.output_parent.mkdir(parents=True, exist_ok=True)
        self.mux_output_dir = self.output_parent / "已封装"
        self.missing_mux_parent = self.dev_root / "缺少封装目录"

        self.convert_source = self.dev_root / "转换" / "默认转换.ass"
        write_text(self.convert_source, ASS_TEMPLATE)
        self.convert_output_dir = self.dev_root / "转换输出"
        self.convert_output_dir.mkdir(parents=True, exist_ok=True)

    def base_env(self):
        env = super().base_env()
        env["SUPCRAFT_MKVMERGE"] = str(self.mkvmerge)
        return env

    def read_mkv_trace(self):
        if not self.mkv_trace_file.exists():
            return []
        entries = []
        for line in self.mkv_trace_file.read_text(encoding="utf-8").splitlines():
            if line.strip():
                entries.append(json.loads(line))
        return entries

    def trace_has_input(self, entry, path):
        target = os.path.realpath(str(path))
        for token in entry.get("args", []):
            if not isinstance(token, str) or token.startswith("-"):
                continue
            if token == str(path):
                return True
            if os.path.exists(token) and os.path.realpath(token) == target:
                return True
        return False

    def require_source_file(self, entry, *, label="SourceFile"):
        require(isinstance(entry, dict), f"{label} must be an object: {entry!r}")
        for key in ("path", "name", "size", "modified"):
            require(key in entry, f"{label} missing field {key!r}: {entry!r}")
        require(isinstance(entry["path"], str) and os.path.isabs(entry["path"]), f"{label} path must be absolute: {entry!r}")
        path = Path(entry["path"])
        require(entry["name"] == path.name, f"{label} name mismatch: {entry!r}")
        require(isinstance(entry["size"], int) and entry["size"] == path.stat().st_size, f"{label} size mismatch: {entry!r}")
        require(entry["modified"] not in (None, ""), f"{label} modified missing: {entry!r}")

    def option_values(self, args, names):
        values = []
        index = 0
        while index < len(args):
            token = args[index]
            matched = False
            for name in names:
                if token == name and index + 1 < len(args):
                    values.append(args[index + 1])
                    index += 2
                    matched = True
                    break
                if token.startswith(name + "="):
                    values.append(token.split("=", 1)[1])
                    index += 1
                    matched = True
                    break
            if not matched:
                index += 1
        return values

    def last_mux_args(self, video):
        entries = [
            entry for entry in self.read_mkv_trace()
            if entry.get("action") == "mux" and self.trace_has_input(entry, video)
        ]
        require(entries, f"mock mkvmerge was not invoked for {video}: {self.read_mkv_trace()}")
        args = entries[-1].get("args", [])
        require(isinstance(args, list), f"invalid mock mkvmerge args: {args!r}")
        return args

    def verify_new_subtitle_args(self, args, language, track_name):
        languages = self.option_values(args, ("--language",))
        require(
            any(value.split(":", 1)[-1].strip().lower() == language.lower() for value in languages),
            f"new subtitle must be tagged {language}: {args}",
        )
        names = self.option_values(args, ("--track-name",))
        require(
            any(value.split(":", 1)[-1].strip() == track_name for value in names),
            f"new subtitle must be named {track_name}: {args}",
        )
        defaults = self.option_values(args, ("--default-track-flag", "--default-track"))
        require(
            any(re.fullmatch(r"\s*0\s*:\s*(1|yes|true)\s*", value, re.IGNORECASE) for value in defaults),
            f"new subtitle must become the default track: {args}",
        )
        for value in self.option_values(args, ("--forced-display-flag", "--forced-track")):
            match = re.fullmatch(r"\s*(\d+)\s*:\s*(\S+)\s*", value)
            if match and match.group(2).lower() in ("1", "yes", "true"):
                raise AssertionError(f"new subtitle must not be forced: {args}")

    def post_mux_jobs(self, pairs, output_directory, *, prefix=False, mux_language=None, overwrite_original=None):
        body = {
            "pairs": [
                {"videoPath": str(video), "subtitlePath": str(subtitle)}
                for video, subtitle in pairs
            ],
            "outputDirectory": str(output_directory),
        }
        if mux_language is not None:
            body["muxLanguage"] = mux_language
        if overwrite_original is not None:
            body["overwriteOriginal"] = bool(overwrite_original)
        jobs = get_json(self.http, "POST", "/api/mux/jobs", body, prefix=prefix)
        require(isinstance(jobs, list) and len(jobs) == len(pairs), f"mux job creation mismatch: {jobs}")
        expected_language = "zh-Hans" if mux_language is None else mux_language
        expected_overwrite = False if overwrite_original is None else bool(overwrite_original)
        for job, (video, subtitle) in zip(jobs, pairs):
            require(isinstance(job, dict) and job.get("id"), f"mux job record missing id: {job}")
            require(job.get("kind") == "mux", f"mux job kind mismatch: {job}")
            require(job.get("subtitlePath") == str(subtitle), f"mux job subtitlePath mismatch: {job}")
            require(job.get("sourcePath") == str(video), f"mux job sourcePath mismatch: {job}")
            expected_directory = str(Path(video).parent) if expected_overwrite else str(output_directory)
            require(job.get("outputDirectory") == expected_directory, f"mux job outputDirectory mismatch: {job}")
            require(job.get("muxLanguage") == expected_language, f"mux job muxLanguage mismatch: {job}")
            require(job.get("overwriteOriginal") is expected_overwrite, f"mux job overwriteOriginal mismatch: {job}")
        return jobs

    def verify_media_list(self):
        client = self.http

        for extension, expected_names in (
            ("sup", {"第一.sup", "第二.sup"}),
            ("mkv", {"视频一.mkv", "视频二.mkv"}),
        ):
            entries = get_json(
                client,
                "POST",
                "/api/media/list",
                {"directory": str(self.list_dir), "extension": extension},
                prefix=extension == "mkv",
            )
            require(isinstance(entries, list), f"/api/media/list must return a list: {entries!r}")
            require({Path(entry["path"]).name for entry in entries} == expected_names, f"media list mismatch for {extension}: {entries}")
            require(len(entries) == len(expected_names), f"media list must only contain current-directory {extension} files: {entries}")
            for entry in entries:
                self.require_source_file(entry, label="media list")
                require(Path(entry["path"]).parent == self.list_dir, f"media list entry outside directory: {entry}")

        capped = get_json(
            client,
            "POST",
            "/api/media/list",
            {"directory": str(self.cap_dir), "extension": "sup"},
            prefix=True,
        )
        require(len(capped) == 2000, f"media list should cap at 2000 entries, got {len(capped)}")
        require(len({entry["path"] for entry in capped}) == 2000, "media list cap entries must be unique")
        require(all(Path(entry["path"]).parent == self.cap_dir for entry in capped), "media list cap leaked outside directory")

        expect_api_error(
            client, "POST", "/api/media/list",
            {"directory": str(self.list_dir), "extension": "ass"},
            label="media list invalid extension",
        )
        expect_api_error(
            client, "POST", "/api/media/list",
            {"directory": str(self.list_dir / "忽略.ass"), "extension": "sup"},
            prefix=True,
            label="media list file as directory",
        )
        for index, directory in enumerate((self.outside, self.escape_link, self.escape_dir_link, self.list_dir / "外部目录", self.sub_dir / "逃逸子目录", self.dev_root / "不存在目录")):
            expect_api_error(
                client, "POST", "/api/media/list",
                {"directory": str(directory), "extension": "sup"},
                prefix=index % 2 == 1,
                label=f"media list out of bounds: {directory}",
            )

    def verify_media_sup(self):
        client = self.http
        for path, prefix in ((self.sup_file, False), (self.exact_sub, True)):
            status, headers, payload = client.call(
                "POST", "/api/media/sup", {"path": str(path)}, prefix=prefix
            )
            require(status == 200, f"POST /api/media/sup returned {status}: {payload[:300]!r}")
            content_type = headers.get("Content-Type", "")
            require(content_type.lower().startswith("application/octet-stream"), f"sup content type mismatch: {content_type!r}")
            require(payload == path.read_bytes(), f"sup bytes mismatch for {path.name}")

        error_cases = [
            ("sup outside root", self.outside_sup),
            ("sup symlink escape", self.escape_sup_link),
            ("sup inside media symlink escape", self.sub_dir / "逃逸字幕.sup"),
            ("sup missing", self.sup_dir / "不存在.sup"),
            ("sup directory", self.sup_dir),
            ("sup over 512MiB", self.large_sup),
        ]
        for index, (label, path) in enumerate(error_cases):
            expect_api_error(
                client, "POST", "/api/media/sup", {"path": str(path)},
                prefix=index % 2 == 1,
                label=label,
            )

    def verify_mux_match(self):
        client = self.http
        result = get_json(
            client,
            "POST",
            "/api/mux/match",
            {"videoDirectory": str(self.video_dir), "subtitleDirectory": str(self.sub_dir)},
            prefix=True,
        )
        require(isinstance(result, dict), f"mux match must return an object: {result!r}")
        subtitles = result.get("subtitles")
        rows = result.get("rows")
        require(isinstance(subtitles, list), f"mux match subtitles must be a list: {result!r}")
        require(isinstance(rows, list), f"mux match rows must be a list: {result!r}")

        expected_subs = {
            str(self.exact_sub),
            str(self.keyword_sub),
            str(self.ambiguous_sub_a),
            str(self.ambiguous_sub_b),
            str(self.wrong_sub),
        }
        expected_videos = {
            str(self.exact_video),
            str(self.keyword_video),
            str(self.ambiguous_video),
            str(self.missing_video),
            str(self.wrong_video),
        }
        require({entry["path"] for entry in subtitles} == expected_subs, f"mux match subtitles mismatch: {subtitles}")
        require(len(subtitles) == len(expected_subs), f"mux match subtitles duplicated or leaked: {subtitles}")
        for entry in subtitles:
            self.require_source_file(entry, label="mux match subtitle")
            require(Path(entry["path"]).parent == self.sub_dir, f"mux match subtitle outside directory: {entry}")

        require(len(rows) == len(expected_videos), f"mux match row count mismatch: {rows}")
        by_video = {}
        for row in rows:
            require(isinstance(row, dict), f"mux match row must be an object: {row!r}")
            video = row.get("video")
            self.require_source_file(video, label="mux match video")
            require(video["path"] in expected_videos, f"mux match unexpected video: {video}")
            require(video["path"] not in by_video, f"mux match duplicate video row: {video}")
            by_video[video["path"]] = row
            require(row.get("match") in ("exact", "keyword", "ambiguous", "none"), f"invalid match kind: {row}")
            subtitle_path = row.get("subtitlePath")
            require(subtitle_path is None or isinstance(subtitle_path, str), f"invalid subtitlePath: {row}")
            if subtitle_path is not None:
                require(subtitle_path in expected_subs, f"matched subtitle outside expected set: {row}")
            candidates = row.get("candidates")
            require(isinstance(candidates, list) and all(isinstance(item, str) for item in candidates), f"invalid candidates: {row}")
            for candidate in candidates:
                require(os.path.isabs(candidate), f"candidate must be a full path: {candidate!r}")
                require(candidate in expected_subs, f"candidate outside expected subtitle set: {candidate!r}")
        require(set(by_video) == expected_videos, f"mux match video set mismatch: {sorted(by_video)}")

        exact = by_video[str(self.exact_video)]
        require(exact["match"] == "exact", f"same-stem row should be exact: {exact}")
        require(exact["subtitlePath"] == str(self.exact_sub), f"exact subtitle mismatch: {exact}")
        if exact["candidates"]:
            require(str(self.exact_sub) in exact["candidates"], f"exact candidate missing match: {exact}")

        keyword = by_video[str(self.keyword_video)]
        require(keyword["match"] == "keyword", f"keyword row should be keyword: {keyword}")
        require(keyword["subtitlePath"] == str(self.keyword_sub), f"keyword subtitle mismatch: {keyword}")
        if keyword["candidates"]:
            require(str(self.keyword_sub) in keyword["candidates"], f"keyword candidate missing match: {keyword}")

        ambiguous = by_video[str(self.ambiguous_video)]
        require(ambiguous["match"] == "ambiguous", f"ambiguous row should be ambiguous: {ambiguous}")
        require(ambiguous["subtitlePath"] is None, f"ambiguous row must have null subtitlePath: {ambiguous}")
        require(
            set(ambiguous["candidates"]) == {str(self.ambiguous_sub_a), str(self.ambiguous_sub_b)},
            f"ambiguous candidates mismatch: {ambiguous}",
        )

        missing = by_video[str(self.missing_video)]
        require(missing["match"] == "none", f"missing row should be none: {missing}")
        require(missing["subtitlePath"] is None and missing["candidates"] == [], f"missing row should have no candidate: {missing}")

        wrong = by_video[str(self.wrong_video)]
        require(wrong["match"] == "none", f"wrong episode must not match another episode: {wrong}")
        require(wrong["subtitlePath"] is None and wrong["candidates"] == [], f"wrong episode row should have no candidate: {wrong}")
        for row in rows:
            require(row.get("subtitlePath") != str(self.wrong_sub), f"wrong episode subtitle was assigned to a video: {row}")
            require(str(self.wrong_sub) not in row.get("candidates", []), f"wrong episode subtitle was offered as candidate: {row}")

        serialized = json.dumps(result, ensure_ascii=False)
        require(str(self.outside) not in serialized, f"mux match leaked external path: {serialized}")

        acl_cases = [
            ("videoDirectory outside", self.outside, self.sub_dir),
            ("subtitleDirectory outside", self.video_dir, self.outside),
            ("videoDirectory symlink escape", self.escape_link, self.sub_dir),
            ("subtitleDirectory symlink escape", self.video_dir, self.sub_dir / "逃逸子目录"),
            ("videoDirectory missing", self.dev_root / "不存在视频目录", self.sub_dir),
            ("subtitleDirectory missing", self.video_dir, self.dev_root / "不存在字幕目录"),
        ]
        for index, (label, video_directory, subtitle_directory) in enumerate(acl_cases):
            expect_api_error(
                client,
                "POST",
                "/api/mux/match",
                {"videoDirectory": str(video_directory), "subtitleDirectory": str(subtitle_directory)},
                prefix=index % 2 == 0,
                label=f"mux match {label}",
            )

    def verify_mux_job_validation(self):
        client = self.http
        jobs_before = get_json(client, "GET", "/api/jobs")
        ids_before = {job["id"] for job in jobs_before}

        valid_pair = {"videoPath": str(self.mux_video), "subtitlePath": str(self.mux_sub)}

        bad_outputs = [
            ("missing output parent", self.missing_mux_parent),
            ("outside output parent", self.outside),
            ("symlink escape output parent", self.escape_link),
            ("file as output parent", self.source_a),
            ("traversal output parent", self.dev_root / ".." / "outside"),
        ]
        for index, (label, output_directory) in enumerate(bad_outputs):
            expect_api_error(
                client,
                "POST",
                "/api/mux/jobs",
                {"pairs": [valid_pair], "outputDirectory": str(output_directory)},
                prefix=index % 2 == 1,
                label=f"mux jobs {label}",
            )
        require(not self.missing_mux_parent.exists(), "rejected mux job must not create missing output parent")
        require(not (self.outside / "已封装").exists(), "rejected mux job must not write outside root")
        require(not (self.source_a / "已封装").exists(), "rejected mux job must not treat file as output parent")

        bad_pair_cases = [
            ("missing video", self.mux_input_dir / "不存在.mkv", self.mux_sub),
            ("outside video", self.outside_mkv, self.mux_sub),
            ("symlink video", self.escape_mkv_link, self.mux_sub),
            ("missing subtitle", self.mux_video, self.mux_input_dir / "不存在.sup"),
            ("outside subtitle", self.mux_video, self.outside_sup),
            ("symlink subtitle", self.mux_video, self.sub_dir / "逃逸字幕.sup"),
        ]
        for index, (label, video, subtitle) in enumerate(bad_pair_cases):
            expect_api_error(
                client,
                "POST",
                "/api/mux/jobs",
                {
                    "pairs": [{"videoPath": str(video), "subtitlePath": str(subtitle)}],
                    "outputDirectory": str(self.output_parent),
                },
                prefix=index % 2 == 0,
                label=f"mux jobs {label}",
            )

        expect_api_error(
            client,
            "POST",
            "/api/mux/jobs",
            {
                "pairs": [
                    valid_pair,
                    {"videoPath": str(self.mux_video), "subtitlePath": str(self.outside_sup)},
                ],
                "outputDirectory": str(self.output_parent),
            },
            prefix=True,
            label="mux jobs mixed valid and out-of-bounds pair",
        )

        jobs_after = get_json(client, "GET", "/api/jobs")
        require({job["id"] for job in jobs_after} == ids_before, "rejected mux job requests must not enqueue jobs")
        require(not self.mux_output_dir.exists(), "rejected mux job requests must not create 已封装")

    def verify_mux_queue_and_retry(self):
        client = self.http
        write_text(self.mkv_fail_file, "需要失败\n")
        pairs = [
            (self.mux_video, self.mux_sub),
            (self.mux_fail_video, self.mux_fail_sub),
            (self.mux_video2, self.mux_sub2),
        ]
        jobs = self.post_mux_jobs(pairs, self.output_parent, prefix=True)
        success_id, failed_id, success2_id = (job["id"] for job in jobs)

        completed = wait_job(client, success_id, {"completed"}, prefix=True)
        failed = wait_job(client, failed_id, {"failed"})
        completed2 = wait_job(client, success2_id, {"completed"})

        require(self.mux_output_dir.is_dir(), "mux jobs must create the 已封装 subdirectory")
        outputs = [Path(path) for path in completed.get("outputs", [])]
        require(len(outputs) == 1, f"mux success output count mismatch: {completed}")
        main_output = outputs[0]
        require(main_output == self.mux_output_dir / "成功一.mkv", f"mux output path mismatch: {main_output}")
        require(main_output.is_file() and main_output.stat().st_size > 0, f"mux output missing: {main_output}")
        main_bytes = main_output.read_bytes()
        require(main_bytes.startswith(b"MOCKMKV\n"), "mux output was not produced by mock mkvmerge")
        require(b"PAYLOAD-\xe6\x88\x90\xe5\x8a\x9f\xe4\xb8\x80" in main_bytes, "mux output missing original video payload")
        require(b"PAYLOAD-SUB-\xe6\x88\x90\xe5\x8a\x9f\xe4\xb8\x80" in main_bytes, "mux output missing new subtitle payload")

        outputs2 = [Path(path) for path in completed2.get("outputs", [])]
        require(len(outputs2) == 1 and outputs2[0] == self.mux_output_dir / "成功二.mkv", f"second mux output mismatch: {completed2}")
        require(outputs2[0].is_file() and outputs2[0].stat().st_size > 0, f"second mux output missing: {outputs2[0]}")

        require(bool(failed.get("error")), f"failed mux job should expose an error: {failed}")
        require(len(failed.get("outputs") or []) == 0, f"failed mux job should not report outputs: {failed}")
        require(not (self.mux_output_dir / "需要失败.mkv").exists(), "failed mux job must not leave a final output")

        failed_log = get_text(client, f"/api/jobs/{failed_id}/log?tail=200", prefix=True)
        require("mock-mkvmerge" in failed_log and "需要失败.mkv" in failed_log, f"failed mux job log incomplete: {failed_log!r}")
        completed_log = get_text(client, f"/api/jobs/{success_id}/log?tail=200")
        require("mock-mkvmerge" in completed_log and "成功一.mkv" in completed_log, f"completed mux job log incomplete: {completed_log!r}")

        failed_trace = [
            entry for entry in self.read_mkv_trace()
            if entry.get("action") == "mux" and self.trace_has_input(entry, self.mux_fail_video)
        ]
        require(len(failed_trace) == 1, f"mock mkvmerge should have been called once for failed job: {failed_trace}")

        write_text(self.mkv_fail_file, "")
        retry_response = get_json(client, "POST", f"/api/jobs/{failed_id}/retry", {}, prefix=True)
        if isinstance(retry_response, list):
            require(len(retry_response) == 1, f"retry should return one job: {retry_response}")
            retry_response = retry_response[0]
        require(isinstance(retry_response, dict) and retry_response.get("id"), f"retry response missing job id: {retry_response}")
        retry_id = retry_response["id"]
        require(retry_id != failed_id, "retry must create a new job ID")

        old_job = get_json(client, "GET", f"/api/jobs/{failed_id}")
        require(old_job.get("status") == "failed", f"failed job must remain failed after retry: {old_job}")

        retried = wait_job(client, retry_id, {"completed"}, prefix=True)
        retried_outputs = [Path(path) for path in retried.get("outputs", [])]
        require(len(retried_outputs) == 1 and retried_outputs[0] == self.mux_output_dir / "需要失败.mkv", f"retried mux output mismatch: {retried_outputs}")
        require(retried_outputs[0].is_file() and retried_outputs[0].stat().st_size > 0, "retried mux output missing")
        retried_log = get_text(client, f"/api/jobs/{retry_id}/log?tail=200", prefix=True)
        require("mock-mkvmerge" in retried_log and "需要失败.mkv" in retried_log, f"retried mux job log incomplete: {retried_log!r}")

        retried_trace = [
            entry for entry in self.read_mkv_trace()
            if entry.get("action") == "mux" and self.trace_has_input(entry, self.mux_fail_video)
        ]
        require(len(retried_trace) == 2, f"mock mkvmerge should have been called again on retry: {retried_trace}")

        self.main_mux_output = main_output

    def verify_mux_arguments(self):
        entries = [
            entry for entry in self.read_mkv_trace()
            if entry.get("action") == "mux" and self.trace_has_input(entry, self.mux_video)
        ]
        require(entries, f"mock mkvmerge was not invoked for {self.mux_video}: {self.read_mkv_trace()}")
        args = entries[-1].get("args", [])
        require(isinstance(args, list), f"invalid mock mkvmerge args: {args!r}")

        for flag in ("--no-audio", "--no-video", "--no-subtitles", "--no-chapters", "--no-attachments"):
            require(flag not in args, f"mux must preserve existing tracks/attachments/chapters, found {flag}: {args}")

        entry = {"args": args}
        require(self.trace_has_input(entry, self.mux_video), f"mux args missing source video {self.mux_video}: {args}")
        require(self.trace_has_input(entry, self.mux_sub), f"mux args missing source subtitle {self.mux_sub}: {args}")

        languages = self.option_values(args, ("--language",))
        require(
            any(value.split(":", 1)[-1].strip().lower() == "zh-hans" for value in languages),
            f"new subtitle must be tagged zh-Hans: {args}",
        )
        names = self.option_values(args, ("--track-name",))
        require(
            any(value.split(":", 1)[-1].strip() == "简体中文" for value in names),
            f"new subtitle must be named 简体中文: {args}",
        )

        old_unset = set()
        default_enabled = False
        for value in self.option_values(args, ("--default-track-flag", "--default-track")):
            match = re.fullmatch(r"\s*(\d+)\s*:\s*(\S+)\s*", value)
            if not match:
                continue
            track_id = int(match.group(1))
            flag = match.group(2).lower()
            if flag in ("0", "no", "false"):
                old_unset.add(track_id)
            elif flag in ("1", "yes", "true"):
                default_enabled = True
        require({2, 3} <= old_unset, f"old subtitle tracks 2 and 3 must lose default flag: {args}")
        require(default_enabled, f"new subtitle must become the default track: {args}")

        for value in self.option_values(args, ("--forced-display-flag", "--forced-track")):
            match = re.fullmatch(r"\s*(\d+)\s*:\s*(\S+)\s*", value)
            if match and match.group(2).lower() in ("1", "yes", "true"):
                raise AssertionError(f"new subtitle must not be forced: {args}")

    def verify_mux_duplicate_names(self):
        client = self.http
        jobs = self.post_mux_jobs(
            [
                (self.dup_video_a, self.dup_sub_a),
                (self.dup_video_b, self.dup_sub_b),
            ],
            self.output_parent,
            prefix=True,
        )
        completed = [wait_job(client, job["id"], {"completed"}, prefix=True) for job in jobs]
        outputs = []
        for job in completed:
            paths = [Path(path) for path in job.get("outputs", [])]
            require(len(paths) == 1, f"duplicate-name job output mismatch: {job}")
            outputs.append(paths[0])
        require({path.name for path in outputs} == {"重名.mkv", "重名 (1).mkv"}, f"duplicate names must get a unique suffix: {outputs}")
        for path in outputs:
            require(path.parent == self.mux_output_dir and path.is_file(), f"duplicate-name output path invalid: {path}")
        contents = [path.read_bytes() for path in outputs]
        require(any(b"PAYLOAD-DUP-A" in content for content in contents), "first duplicate-name output lost its video payload")
        require(any(b"PAYLOAD-DUP-B" in content for content in contents), "second duplicate-name output lost its video payload")

        third_jobs = self.post_mux_jobs([(self.dup_video_a, self.dup_sub_a)], self.output_parent)
        third = wait_job(client, third_jobs[0]["id"], {"completed"})
        third_outputs = [Path(path) for path in third.get("outputs", [])]
        require(len(third_outputs) == 1 and third_outputs[0].name == "重名 (2).mkv", f"third duplicate output should get the next suffix: {third_outputs}")
        require(third_outputs[0].parent == self.mux_output_dir and third_outputs[0].is_file(), f"third duplicate output missing: {third_outputs}")

        self.mux_output_dir.mkdir(parents=True, exist_ok=True)
        placeholder = self.mux_output_dir / "占位.mkv"
        placeholder_bytes = b"KEEP-EXISTING-PLACEHOLDER"
        placeholder.write_bytes(placeholder_bytes)
        placeholder_jobs = self.post_mux_jobs([(self.placeholder_video, self.placeholder_sub)], self.output_parent, prefix=True)
        placeholder_job = wait_job(client, placeholder_jobs[0]["id"], {"completed"}, prefix=True)
        placeholder_outputs = [Path(path) for path in placeholder_job.get("outputs", [])]
        require(len(placeholder_outputs) == 1 and placeholder_outputs[0].name == "占位 (1).mkv", f"existing output must not be overwritten: {placeholder_outputs}")
        require(placeholder_outputs[0].is_file() and placeholder_outputs[0].read_bytes().startswith(b"MOCKMKV\n"), "placeholder job did not produce a new output")
        require(placeholder.read_bytes() == placeholder_bytes, "existing output file was overwritten")

    def verify_mux_languages(self):
        client = self.http
        cases = [
            ("英语", "en", "英语"),
            ("nl", "nl", "nl"),
            ("pt-BR", "pt-BR", "pt-BR"),
        ]
        for index, (label, language, track_name) in enumerate(cases):
            video = self.mux_input_dir / f"语言-{label}.mkv"
            subtitle = self.mux_input_dir / f"语言-{label}.sup"
            video.write_bytes(b"\x1a\x45\xdf\xa3" + f"PAYLOAD-LANG-{label}".encode("utf-8"))
            subtitle.write_bytes(sup_bytes(f"PAYLOAD-SUB-LANG-{label}".encode("utf-8")))
            jobs = self.post_mux_jobs(
                [(video, subtitle)],
                self.output_parent,
                prefix=index % 2 == 0,
                mux_language=language,
            )
            completed = wait_job(client, jobs[0]["id"], {"completed"}, prefix=True)
            outputs = [Path(path) for path in completed.get("outputs", [])]
            require(
                len(outputs) == 1 and outputs[0] == self.mux_output_dir / video.name,
                f"language mux output mismatch for {language}: {outputs}",
            )
            require(outputs[0].is_file() and outputs[0].stat().st_size > 0, f"language mux output missing: {outputs}")
            args = self.last_mux_args(video)
            self.verify_new_subtitle_args(args, language, track_name)

        jobs_before = get_json(client, "GET", "/api/jobs")
        ids_before = {job["id"] for job in jobs_before}
        for index, bad_language in enumerate(("bad language!", "zh_CN", "123")):
            expect_api_error(
                client,
                "POST",
                "/api/mux/jobs",
                {
                    "pairs": [{"videoPath": str(self.mux_video), "subtitlePath": str(self.mux_sub)}],
                    "outputDirectory": str(self.output_parent),
                    "muxLanguage": bad_language,
                    "overwriteOriginal": False,
                },
                prefix=index % 2 == 1,
                label=f"mux jobs bad language {bad_language!r}",
            )
        jobs_after = get_json(client, "GET", "/api/jobs")
        require({job["id"] for job in jobs_after} == ids_before, "bad language requests must not enqueue jobs")

    def verify_mux_overwrite(self):
        client = self.http
        overwrite_dir = self.dev_root / "覆盖封装"
        overwrite_dir.mkdir(parents=True, exist_ok=True)

        video = overwrite_dir / "覆盖成功.mkv"
        subtitle = overwrite_dir / "覆盖成功.sup"
        video.write_bytes(b"\x1a\x45\xdf\xa3" + "PAYLOAD-覆盖成功".encode("utf-8"))
        subtitle.write_bytes(sup_bytes("PAYLOAD-SUB-覆盖成功".encode("utf-8")))

        fail_video = overwrite_dir / "覆盖失败.mkv"
        fail_subtitle = overwrite_dir / "覆盖失败.sup"
        fail_original = b"\x1a\x45\xdf\xa3" + "PAYLOAD-覆盖失败".encode("utf-8")
        fail_video.write_bytes(fail_original)
        fail_subtitle.write_bytes(sup_bytes("PAYLOAD-SUB-覆盖失败".encode("utf-8")))

        jobs = self.post_mux_jobs(
            [(video, subtitle)],
            self.output_parent,
            prefix=True,
            mux_language="en",
            overwrite_original=True,
        )
        job_id = jobs[0]["id"]
        require(jobs[0].get("outputDirectory") == str(overwrite_dir), f"overwrite must use source directory: {jobs[0]}")
        require(jobs[0].get("muxLanguage") == "en", f"overwrite muxLanguage mismatch: {jobs[0]}")
        require(jobs[0].get("overwriteOriginal") is True, f"overwriteOriginal mismatch: {jobs[0]}")
        completed = wait_job(client, job_id, {"completed"}, prefix=True)
        outputs = [Path(path) for path in completed.get("outputs", [])]
        require(outputs == [video], f"overwrite output must equal source video path: {outputs}")
        overwritten = video.read_bytes()
        require(overwritten.startswith(b"MOCKMKV\n"), "overwrite did not replace source video with muxed output")
        require("PAYLOAD-覆盖成功".encode("utf-8") in overwritten, "overwrite output lost original video payload")
        require("PAYLOAD-SUB-覆盖成功".encode("utf-8") in overwritten, "overwrite output lost subtitle payload")
        require(not (overwrite_dir / "已封装").exists(), "overwrite must not create 已封装 in source directory")
        require(
            not (self.mux_output_dir / "覆盖成功.mkv").exists(),
            "overwrite must ignore outputDirectory and not publish to 已封装",
        )
        args = self.last_mux_args(video)
        self.verify_new_subtitle_args(args, "en", "英语")

        jobs_before = get_json(client, "GET", "/api/jobs")
        expect_api_error(
            client,
            "POST",
            f"/api/jobs/{job_id}/retry",
            {},
            prefix=True,
            label="retry completed overwrite",
        )
        jobs_after = get_json(client, "GET", "/api/jobs")
        require({job["id"] for job in jobs_after} == {job["id"] for job in jobs_before}, "rejected overwrite retry must not enqueue a job")

        write_text(self.mkv_fail_file, "覆盖失败\n")
        fail_jobs = self.post_mux_jobs(
            [(fail_video, fail_subtitle)],
            self.output_parent,
            overwrite_original=True,
        )
        fail_id = fail_jobs[0]["id"]
        failed = wait_job(client, fail_id, {"failed"})
        require(fail_video.read_bytes() == fail_original, "failed overwrite must preserve original source video")
        require(len(failed.get("outputs") or []) == 0, f"failed overwrite should not report outputs: {failed}")
        require(not (overwrite_dir / "已封装").exists(), "failed overwrite must not create 已封装")
        require(not (self.mux_output_dir / "覆盖失败.mkv").exists(), "failed overwrite must not publish to output directory")

        write_text(self.mkv_fail_file, "")
        retry_response = get_json(client, "POST", f"/api/jobs/{fail_id}/retry", {}, prefix=True)
        if isinstance(retry_response, list):
            require(len(retry_response) == 1, f"overwrite retry should return one job: {retry_response}")
            retry_response = retry_response[0]
        require(isinstance(retry_response, dict) and retry_response.get("id"), f"overwrite retry response missing job id: {retry_response}")
        require(retry_response.get("overwriteOriginal") is True, f"overwrite retry must keep overwriteOriginal: {retry_response}")
        require(retry_response.get("outputDirectory") == str(overwrite_dir), f"overwrite retry outputDirectory mismatch: {retry_response}")
        retry_id = retry_response["id"]
        require(retry_id != fail_id, "overwrite retry must create a new job ID")
        retried = wait_job(client, retry_id, {"completed"}, prefix=True)
        retried_outputs = [Path(path) for path in retried.get("outputs", [])]
        require(retried_outputs == [fail_video], f"overwrite retry output must equal source video path: {retried_outputs}")
        require(fail_video.read_bytes().startswith(b"MOCKMKV\n"), "overwrite retry did not replace source video")
        require(not (overwrite_dir / "已封装").exists(), "overwrite retry must not create 已封装")

        warn_video = overwrite_dir / "覆盖警告.mkv"
        warn_subtitle = overwrite_dir / "覆盖警告.sup"
        warn_original = b"\x1a\x45\xdf\xa3" + "PAYLOAD-覆盖警告".encode("utf-8")
        warn_video.write_bytes(warn_original)
        warn_subtitle.write_bytes(sup_bytes("PAYLOAD-SUB-覆盖警告".encode("utf-8")))
        write_text(self.mkv_warn_file, "覆盖警告\n")
        warn_jobs = self.post_mux_jobs([(warn_video, warn_subtitle)], self.output_parent, overwrite_original=True)
        warn_failed = wait_job(client, warn_jobs[0]["id"], {"failed"}, prefix=True)
        require(warn_video.read_bytes() == warn_original, "warning overwrite must preserve original source video")
        require(len(warn_failed.get("outputs") or []) == 0, f"failed warning overwrite should not report outputs: {warn_failed}")
        require(bool(warn_failed.get("error")), f"failed warning overwrite should expose an error: {warn_failed}")
        require(not (overwrite_dir / "已封装").exists(), "failed warning overwrite must not create 已封装")
        require(not (self.mux_output_dir / "覆盖警告.mkv").exists(), "failed warning overwrite must not publish to output directory")
        write_text(self.mkv_warn_file, "")

        drop_video = overwrite_dir / "覆盖缺轨.mkv"
        drop_subtitle = overwrite_dir / "覆盖缺轨.sup"
        drop_original = b"\x1a\x45\xdf\xa3" + "PAYLOAD-覆盖缺轨".encode("utf-8")
        drop_video.write_bytes(drop_original)
        drop_subtitle.write_bytes(sup_bytes("PAYLOAD-SUB-覆盖缺轨".encode("utf-8")))
        write_text(self.mkv_drop_track_file, "覆盖缺轨\n")
        drop_jobs = self.post_mux_jobs([(drop_video, drop_subtitle)], self.output_parent, overwrite_original=True)
        drop_failed = wait_job(client, drop_jobs[0]["id"], {"failed"}, prefix=True)
        require(drop_video.read_bytes() == drop_original, "missing-track overwrite must preserve original source video")
        require(len(drop_failed.get("outputs") or []) == 0, f"failed missing-track overwrite should not report outputs: {drop_failed}")
        require(bool(drop_failed.get("error")), f"failed missing-track overwrite should expose an error: {drop_failed}")
        require(not (overwrite_dir / "已封装").exists(), "failed missing-track overwrite must not create 已封装")
        require(not (self.mux_output_dir / "覆盖缺轨.mkv").exists(), "failed missing-track overwrite must not publish to output directory")
        write_text(self.mkv_drop_track_file, "")

        for kind in ("warnings", "errors"):
            issue_video = overwrite_dir / f"识别-{kind}.mkv"
            issue_subtitle = overwrite_dir / f"识别-{kind}.sup"
            issue_original = b"\x1a\x45\xdf\xa3" + f"PAYLOAD-识别-{kind}".encode("utf-8")
            issue_video.write_bytes(issue_original)
            issue_subtitle.write_bytes(sup_bytes(f"PAYLOAD-SUB-识别-{kind}".encode("utf-8")))
            write_text(self.mkv_identify_issue_file, f"{kind}:{issue_video.name}\n")
            issue_jobs = self.post_mux_jobs([(issue_video, issue_subtitle)], self.output_parent, overwrite_original=True)
            issue_failed = wait_job(client, issue_jobs[0]["id"], {"failed"}, prefix=True)
            require(issue_video.read_bytes() == issue_original, f"identify {kind} overwrite must preserve original source video")
            require(len(issue_failed.get("outputs") or []) == 0, f"failed identify {kind} overwrite should not report outputs: {issue_failed}")
            require(bool(issue_failed.get("error")), f"failed identify {kind} overwrite should expose an error: {issue_failed}")
            require(not (overwrite_dir / "已封装").exists(), f"failed identify {kind} overwrite must not create 已封装")
            write_text(self.mkv_identify_issue_file, "")

    def verify_convert_kind_default(self):
        client = self.http
        get_json(
            client,
            "POST",
            "/api/settings",
            {"sourceDirectories": [str(self.convert_source.parent)]},
            prefix=True,
        )
        jobs = get_json(
            client,
            "POST",
            "/api/jobs",
            {
                "sourcePaths": [str(self.convert_source)],
                "outputDirectory": str(self.convert_output_dir),
                "fontDirectory": str(self.fonts_dir),
                "options": {
                    "height": 1080,
                    "frameRate": 23.976,
                    "format": "sup",
                    "language": "zho",
                    "hdr": False,
                    "dimPercent": 33,
                    "palettePng": False,
                    "useGpu": False,
                    "useBuiltinFallback": False,
                },
                "fontReplacements": {},
            },
            prefix=True,
        )
        require(isinstance(jobs, list) and len(jobs) == 1, f"convert job creation mismatch: {jobs}")
        convert_id = jobs[0]["id"]
        require(jobs[0].get("kind") == "convert", f"existing conversion job must default to kind=convert: {jobs[0]}")
        require(jobs[0].get("subtitlePath") in (None, ""), f"convert job subtitlePath should be empty: {jobs[0]}")
        job = wait_job(client, convert_id, {"completed"}, prefix=True)
        require(job.get("kind") == "convert", f"completed convert job kind mismatch: {job}")
        require(job.get("subtitlePath") in (None, ""), f"completed convert job subtitlePath mismatch: {job}")
        outputs = [Path(path) for path in job.get("outputs", [])]
        require(len(outputs) == 1 and outputs[0] == self.convert_output_dir / "默认转换.sup", f"convert output mismatch: {outputs}")
        require(outputs[0].is_file() and outputs[0].stat().st_size > 0, "convert output missing")
        listed = get_json(client, "GET", "/api/jobs")
        by_id = {item["id"]: item for item in listed}
        require(convert_id in by_id and by_id[convert_id].get("kind") == "convert", "convert kind missing from job list")

    def verify_jobs_clear(self):
        client = self.http
        jobs_before = get_json(client, "GET", "/api/jobs")
        ids_before = {job["id"] for job in jobs_before}
        finished = [job for job in jobs_before if job.get("status") in ("completed", "failed", "canceled")]
        require(finished, "clear regression requires finished jobs")

        for index, body in enumerate(({}, {"confirm": False}, None)):
            expect_api_error(
                client,
                "POST",
                "/api/jobs/clear",
                body,
                prefix=index % 2 == 1,
                label=f"jobs clear without confirmation {body!r}",
            )
        jobs_after_reject = get_json(client, "GET", "/api/jobs")
        require({job["id"] for job in jobs_after_reject} == ids_before, "rejected clear must not remove jobs")
        sample_log = get_text(client, f"/api/jobs/{finished[0]['id']}/log?tail=20", prefix=True)
        require(sample_log != "", "finished job log must exist before clear")

        source_files = []
        output_files = []
        for job in finished:
            for key in ("sourcePath", "subtitlePath"):
                value = job.get(key)
                if value:
                    source_files.append(Path(value))
            output_files.extend(Path(path) for path in (job.get("outputs") or []))

        active_video = self.mux_input_dir / "清理活跃.mkv"
        active_subtitle = self.mux_input_dir / "清理活跃.sup"
        active_video.write_bytes(b"\x1a\x45\xdf\xa3" + "PAYLOAD-清理活跃".encode("utf-8"))
        active_subtitle.write_bytes(sup_bytes("PAYLOAD-SUB-清理活跃".encode("utf-8")))
        write_text(self.mkv_delay_file, "清理活跃\n")
        active_jobs = self.post_mux_jobs([(active_video, active_subtitle)], self.output_parent, prefix=True)
        active_id = active_jobs[0]["id"]
        wait_job(client, active_id, {"running"}, prefix=True)

        first = get_json(client, "POST", "/api/jobs/clear", {"confirm": True}, prefix=True)
        require(isinstance(first, dict), f"jobs clear response must be an object: {first!r}")
        require(
            isinstance(first.get("removed"), int) and not isinstance(first.get("removed"), bool),
            f"jobs clear removed must be an integer: {first!r}",
        )
        require(first.get("removed") == len(finished), f"jobs clear removed count mismatch: {first!r}, expected {len(finished)}")
        require(
            isinstance(first.get("logFailures"), int) and not isinstance(first.get("logFailures"), bool) and first.get("logFailures") == 0,
            f"jobs clear logFailures mismatch: {first!r}",
        )

        second = get_json(client, "POST", "/api/jobs/clear", {"confirm": True})
        require(second.get("removed") == 0, f"jobs clear must be idempotent: {second!r}")
        require(second.get("logFailures") == 0, f"jobs clear logFailures must be zero when idempotent: {second!r}")

        listed = get_json(client, "GET", "/api/jobs")
        listed_ids = {job["id"] for job in listed}
        require(active_id in listed_ids, "jobs clear must preserve active jobs")
        for job in finished:
            job_id = job["id"]
            require(job_id not in listed_ids, f"jobs clear did not remove finished job: {job_id}")
            expect_api_error(client, "GET", f"/api/jobs/{job_id}", label=f"cleared job still readable: {job_id}")
            expect_api_error(client, "GET", f"/api/jobs/{job_id}/log?tail=20", label=f"cleared job log still readable: {job_id}")
        for path in source_files:
            require(path.is_file(), f"jobs clear must not delete source file: {path}")
        for path in output_files:
            require(path.is_file(), f"jobs clear must not delete output file: {path}")

        completed = wait_job(client, active_id, {"completed"}, prefix=True)
        active_outputs = [Path(path) for path in completed.get("outputs", [])]
        require(
            len(active_outputs) == 1 and active_outputs[0] == self.mux_output_dir / active_video.name and active_outputs[0].is_file(),
            f"active job was not preserved through clear: {completed}",
        )
        active_log = get_text(client, f"/api/jobs/{active_id}/log?tail=100", prefix=True)
        require(active_log != "", "active job log must survive clear while running")
        if self.mkv_delay_file.exists():
            self.mkv_delay_file.unlink()

    def run(self):
        self.setup()
        self.start_dev()
        self.verify_media_list()
        self.verify_media_sup()
        self.verify_mux_match()
        self.verify_mux_job_validation()
        self.verify_mux_queue_and_retry()
        self.verify_mux_arguments()
        self.verify_mux_languages()
        self.verify_mux_overwrite()
        self.verify_mux_duplicate_names()
        self.verify_convert_kind_default()
        self.verify_jobs_clear()
        print("MEDIA SMOKE OK")


def main():
    parser = argparse.ArgumentParser(description="SupCraft media/mux integration smoke test")
    parser.add_argument("dll", help="path to built SupCraft.Server.dll")
    args = parser.parse_args()
    dll = Path(args.dll).expanduser().resolve()
    if not dll.is_file():
        parser.error(f"server dll not found: {dll}")
    dotnet = shutil.which("dotnet")
    if not dotnet:
        parser.error("dotnet executable not found on PATH")
    smoke = MediaSmokeTest(dll, dotnet)
    try:
        smoke.run()
    finally:
        smoke.cleanup()


if __name__ == "__main__":
    main()
