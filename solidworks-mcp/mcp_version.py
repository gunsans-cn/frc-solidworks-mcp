"""Read the server version expected by the source-tree protocol tests."""
from pathlib import Path
import re

_source = Path(__file__).with_name("Server.cs").read_text(encoding="utf-8-sig")
VERSION, = re.findall(r'const string Version="(\d+\.\d+\.\d+)"', _source)
