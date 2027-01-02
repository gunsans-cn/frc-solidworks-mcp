"""Run only protocol and planning tests. No model generation flags are accepted."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "solidworks-mcp"
CASES = [
    ("design", "robot"), ("ball-path",), ("ball-sweep",), ("mk5n",),
    ("perimeter",), ("compound",), ("lift",), ("spur",), ("corner",),
    ("detail",), ("envelope",), ("fuel",), ("bearing",), ("belt",),
    ("transmission",), ("pivot",), ("vehicle",), ("vehicle", "--guard"),
    ("vehicle", "--drawings"), ("vehicle", "--integrated"),
]


def main():
    if not __debug__ or os.environ.get("PYTHONOPTIMIZE"):
        raise RuntimeError("Run with Python assertions enabled")
    exe = SRC / "SolidWorksMcp.exe"
    if not exe.is_file():
        raise FileNotFoundError("Run solidworks-mcp/build.ps1 first")
    with tempfile.TemporaryDirectory() as temp:
        env = dict(os.environ, FRC_SW_OUTPUT_DIR=temp, FRC_CAD_LIBRARY=temp, PYTHONUTF8="1")
        for case, *flags in CASES:
            print("Plan test", case, *flags, flush=True)
            subprocess.run(
                [sys.executable, "-X", "utf8", SRC / f"test-{case}.py", exe, *flags],
                cwd=ROOT, env=env, timeout=90, check=True,
            )
    print(f"PASS {len(CASES)} planning scenarios")


if __name__ == "__main__":
    main()
