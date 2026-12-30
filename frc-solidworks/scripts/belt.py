"""Two open timing pulleys, ideal pitch-line model in millimeters. No dependencies."""
import argparse
import json
from math import asin, degrees, isfinite, pi, sqrt


def positive(x, label):
    if type(x) not in (int, float) or not isfinite(x) or x <= 0:
        raise ValueError(f"{label} must be finite and positive")
    return x


def teeth(z):
    if type(z) is not int or z < 1:
        raise ValueError("Tooth counts must be positive integers")
    return z


def evaluate(pitch, driver, driven, center, belts, limits=None):
    positive(pitch, "pitch")
    positive(center, "center distance")
    r1, r2 = [pitch * teeth(z) / (2 * pi) for z in (driver, driven)]
    lower, delta = r1 + r2, abs(r1 - r2)
    if center <= lower:
        raise ValueError("Pitch circles touch or overlap at the requested center distance")
    if limits is not None:
        lo, hi = limits
        if positive(lo, "minimum center") > positive(hi, "maximum center"):
            raise ValueError("Reversed center distance limits")

    def length(c):
        return 2 * sqrt((c - delta) * (c + delta)) + pi * lower + 2 * delta * asin(delta / c)

    def wrap(c):
        return 180 - 2 * degrees(asin(delta / c))

    requested = length(center)
    result = {"pitch_diameters_mm": [2*r1, 2*r2], "output_per_input_rev": driver/driven,
              "target_length_mm": requested, "target_teeth": requested/pitch,
              "target_small_wrap_deg": wrap(center), "candidates": []}
    for z in sorted(set(teeth(i) for i in belts)):
        target = z * pitch
        row = {"teeth": z, "length_mm": target}
        result["candidates"].append(row)
        if target <= length(lower):
            row["status"] = "no separated pitch-circle solution"
            continue
        # Length increases monotonically for c > r1+r2. Half the belt length
        # is an upper bound on the center distance.
        left, right = lower, target / 2
        for _ in range(70):
            mid = (left + right) / 2
            if length(mid) < target:
                left = mid
            else:
                right = mid
        c = (left + right) / 2
        row.update(center_mm=c, move_mm=c-center, small_wrap_deg=wrap(c),
                   nominal_teeth_in_contact=min(driver, driven)*wrap(c)/360)
        if limits is not None:
            row.update(in_range=lo-1e-9 <= c <= hi+1e-9,
                       to_min_mm=c-lo, to_max_mm=hi-c)
    return result


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--pitch", type=float, required=True, help="pitch in mm")
    ap.add_argument("--pulleys", nargs=2, type=int, required=True, metavar=("DRIVER", "DRIVEN"))
    ap.add_argument("--center", type=float, required=True, help="desired shaft spacing in mm")
    ap.add_argument("--belts", type=int, nargs="+", default=[], help="candidate belt tooth counts")
    ap.add_argument("--range", dest="limits", type=float, nargs=2, metavar=("MIN_MM", "MAX_MM"))
    args = ap.parse_args()
    try:
        data = evaluate(args.pitch, *args.pulleys, args.center, args.belts, args.limits)
        print(json.dumps(data, allow_nan=False, indent=2))
    except (OverflowError, ValueError, ArithmeticError) as e:
        ap.error(str(e))
