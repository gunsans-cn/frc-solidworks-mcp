import hashlib
import json
import math
from pathlib import Path
import runpy
import tempfile
import unittest

from OCP.BRepPrimAPI import BRepPrimAPI_MakeBox
from OCP.gp import gp_Pnt

ROOT = Path(__file__).resolve().parents[1]
scripts = ROOT / "frc-solidworks/scripts"
belt = runpy.run_path(str(scripts / "belt.py"))["evaluate"]
compare = runpy.run_path(str(scripts / "sweep.py"))["compare"]
mk = runpy.run_path(str(ROOT / "solidworks-mcp/check-mk5n.py"))


class Geometry(unittest.TestCase):
    def test_equal_pulley_limit_and_inverse(self):
        result = belt(5, 24, 24, 115, [70, 1, 70], [115, 120])
        self.assertAlmostEqual(result["target_length_mm"], 350)
        short, exact = result["candidates"]
        self.assertNotIn("center_mm", short)
        self.assertAlmostEqual(exact["center_mm"], 115)
        self.assertTrue(exact["in_range"])

    def test_impossible_inputs(self):
        for distance in [0, True, float("nan"), 20]:
            with self.subTest(distance=distance), self.assertRaises(ValueError):
                belt(5, 24, 24, distance, [70])

    def test_sweep_offsets(self):
        data = dict(ball_d=100, clear_bore_d=110, available_r=65, gap=2,
                    disks=[["roller", 50, 0, 10]], offsets=[[3, 0], [4, 0]])
        touch, collision = compare(data)
        self.assertTrue(touch["fits_2d"])
        self.assertFalse(collision["fits_2d"])
        self.assertEqual(collision["outside_margin"], -1)
        self.assertEqual(collision["bore_margin"], -1)

    def test_offset_axis_encloses_box_corner(self):
        body = BRepPrimAPI_MakeBox(gp_Pnt(13, -5, 0), 4, 3, 2).Solid()
        peak, limit = mk["sweep"](body, 13, -5)
        self.assertLessEqual(peak, 5.00001)
        self.assertGreaterEqual(limit, math.hypot(4, 3))
        self.assertLess(limit, 5.02)


class FrameManifest(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        keys = ["MK5n_A", "MK5n_B", "N_End", "N_Side", "S_Link"] * 2 + ["S_Bridge"]
        self.poses = dict(clashes=0, mates=8, rows=[
            dict(key=k, id=str(i), solids=10 if k.startswith("MK5n") else 1, state=3)
            for i, k in enumerate(keys)
        ])
        for name in mk["EXPECTED"]:
            (self.root / name).write_bytes(b"fixture")

    def prepare(self, skip=None):
        (self.root / "mk5n-poses.json").write_text(json.dumps(self.poses), encoding="utf8")
        hashes = {n: hashlib.sha256((self.root / n).read_bytes()).hexdigest().upper()
                  for n in mk["EXPECTED"] if n != skip}
        (self.root / "mk5n.json").write_text(json.dumps({"sha256": hashes}), encoding="utf8")

    def test_valid_then_modified_part(self):
        self.prepare()
        mk["verify_inputs"](self.root)
        (self.root / "N_End.SLDPRT").write_bytes(b"other revision")
        with self.assertRaisesRegex(ValueError, "Revision mismatch"):
            mk["verify_inputs"](self.root)

    def test_unlisted_native_part(self):
        self.prepare(skip="N_End.SLDPRT")
        with self.assertRaisesRegex(ValueError, "11 MK5n"):
            mk["verify_inputs"](self.root)

    def test_native_clash_even_when_hashes_match(self):
        self.poses["clashes"] = 1
        self.prepare()
        with self.assertRaisesRegex(ValueError, "Native fit"):
            mk["verify_inputs"](self.root)

    def test_unconstrained_module(self):
        self.poses["rows"][0]["state"] = 2
        self.prepare()
        with self.assertRaisesRegex(ValueError, "free module"):
            mk["verify_inputs"](self.root)
