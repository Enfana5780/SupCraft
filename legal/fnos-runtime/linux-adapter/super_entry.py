# SPDX-License-Identifier: 0BSD
"""Frozen Linux SUPer entry point for SupCraft on fnOS."""
import multiprocessing
import os
from pathlib import Path
import runpy
import sys


def main():
    multiprocessing.freeze_support()
    cache_root = Path(os.environ.get("TRIM_PKGVAR") or (Path.home() / ".cache"))
    cache = cache_root / "cache"
    cache.mkdir(parents=True, exist_ok=True)
    os.environ.setdefault("NUMBA_CACHE_DIR", str(cache / "numba"))
    os.environ.setdefault("XDG_CACHE_HOME", str(cache))
    os.environ.setdefault("PYOPENCL_COMPILER_OUTPUT", "0")
    from gpu_fallback import install
    install()
    root = Path(getattr(sys, "_MEIPASS", Path(__file__).resolve().parent))
    runpy.run_path(str(root / "supercli.py"), run_name="__main__")


if __name__ == "__main__":
    main()
