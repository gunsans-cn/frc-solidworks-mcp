from pathlib import Path
import re
import runpy
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[1]


class Repository(unittest.TestCase):
    def test_documented_version(self):
        src = ROOT / "solidworks-mcp"
        version = runpy.run_path(str(src / "mcp_version.py"))["VERSION"]
        self.assertIn(f"## v{version}\n", (ROOT / "CHANGELOG.md").read_text("utf8"))
        self.assertIn(f"## {version} 版", (src / "使用指南.md").read_text("utf-8-sig"))

    def test_local_links(self):
        for doc in ROOT.rglob("*.md"):
            if ".git" in doc.parts:
                continue
            for target in re.findall(r"\]\(([^)]+)\)", doc.read_text("utf-8-sig")):
                if target.startswith(("https://", "http://", "#")):
                    continue
                path = (doc.parent / target.split("#")[0]).resolve()
                self.assertTrue(path.is_relative_to(ROOT) and path.exists(), (doc.name, target))

    def test_tracked_artifacts(self):
        names = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode().split("\0")
        for name in filter(None, names):
            self.assertNotRegex(name.lower(), r"\.(sld\w+|step|stp|x_t|x_b|dll|exe|zip|mp4|pdb|pyc)$")
            self.assertFalse(Path(name).name.startswith(".env"), name)
