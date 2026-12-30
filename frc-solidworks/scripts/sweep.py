"""Compare full-turn envelopes of rigid planar outlines. Inputs in mm."""
import argparse
import json
from math import hypot, isfinite
from pathlib import Path


def number(x):
    if type(x) not in (int, float) or not isfinite(x):
        raise ValueError("Expected a finite number in mm")
    return x


def pair(p):
    x, y = p
    return number(x), number(y)


def compare(data):
    ball, bore, limit, gap = [number(data[k]) for k in
                              ("ball_d", "clear_bore_d", "available_r", "gap")]
    if min(ball, bore, limit) <= 0 or gap < 0:
        raise ValueError("Diameters and available radius must be positive, gap nonnegative")
    # Each disk encloses a component. A vertex is a disk with r=0.
    shapes = []
    for name, x, y, r in data["disks"]:
        if not isinstance(name, str) or not name or number(r) < 0:
            raise ValueError("Expected [name, x, y, nonnegative radius]")
        shapes.append((name, number(x), number(y), r))
    if not shapes or not data["offsets"]:
        raise ValueError("Provide both outlines and offsets")
    result = []
    for offset in data["offsets"]:
        dx, dy = pair(offset)
        outer, part = max((hypot(x + dx, y + dy) + r, name)
                          for name, x, y, r in shapes)
        inner = (bore-ball)/2 - hypot(dx, dy)
        outer_margin = limit - outer - gap
        inner_margin = inner - gap
        result.append(dict(dx=dx, dy=dy, limiting_part=part, sweep_d=2*outer,
                           outside_margin=outer_margin, bore_margin=inner_margin,
                           fits_2d=min(outer_margin, inner_margin) >= 0))
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("layout", type=Path, help="UTF-8 JSON per references/layout.md")
    args = parser.parse_args()
    try:
        rows = compare(json.loads(args.layout.read_text(encoding="utf-8-sig")))
        print(json.dumps(rows, ensure_ascii=False, indent=2, allow_nan=False))
    except (OSError, KeyError, TypeError, ValueError, OverflowError) as exc:
        parser.error(str(exc))
