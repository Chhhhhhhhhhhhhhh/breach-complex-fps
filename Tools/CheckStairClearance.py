"""Check the visible mesh as well as precise collision in the three packed districts.

Run with Python, NumPy and SciPy. Collision-only checks miss non-solid beams.
The clearance volume follows the actual incline, so the test is independent
of map orientation, batch indices and where triangle vertices are placed.
"""
import gzip
import json
import struct
from pathlib import Path

import numpy as np
from scipy.spatial.transform import Rotation


def number(stream):
    return struct.unpack("<i", stream.read(4))[0]


def survey(stream):
    stamp = number(stream)
    if stamp not in (20261227, 20261228, 20261229):
        raise ValueError("unsupported Encore map format")
    size = 0
    for bit in range(0, 35, 7):
        byte = stream.read(1)[0]
        size |= (byte & 127) << bit
        if byte < 128:
            break
    info = json.loads(stream.read(size))
    side = number(stream)
    stream.seek(side * side * 4, 1)
    return info["bounds"], 36 if stamp == 20261227 else 44


def sections(stream, stride):
    for index in range(number(stream)):
        kind, n, count = struct.unpack("<iii", stream.read(12))
        if kind < 0:  # Local-space props have independent scene transforms.
            stream.seek(stride * n + 4 * count, 1)
            continue
        data = stream.read(stride * n)
        points = np.frombuffer(data, "<f4").reshape(n, -1)[:, :3]
        triangles = np.frombuffer(stream.read(count * 4), "<i4").reshape(-1, 3)
        material = np.frombuffer(data, np.uint8).reshape(n, stride)[:, 27]
        yield index, points, triangles, material
    count = number(stream)
    if count:
        points = np.frombuffer(stream.read(36 * count), "<f4").reshape(-1, 3)
        yield "collision", points, np.arange(3 * count).reshape(-1, 3), None
    if stream.read(1):
        raise ValueError("extra map data")


def stair(box):
    right, _, along = Rotation.from_quat(box["rotation"]).as_matrix().T
    width, thickness, length = box["size"]
    up = np.array([0., 1., 0.])
    horizontal = along.copy()
    horizontal[1] = 0
    cosine = np.linalg.norm(horizontal)
    horizontal /= cosine
    top = np.array(box["pos"]) + up * (thickness * .5 / cosine)
    basis = np.stack((right, horizontal, up - horizontal * (along[1] / cosine)), axis=1)
    # Leave room for stringers on both sides, the jambs at landings and tread noses.
    half = np.array([width / 2 - .25, length * cosine / 2 - .30, .90])
    center = top + up * 1.12
    extent = half @ abs(np.linalg.inv(basis))
    return center, basis, half, center - extent, center + extent


def crosses(polygon, half):
    # Clip against all six planes. A beam can span the whole opening without
    # a single vertex falling inside the stair volume.
    for axis in range(3):
        for sign in (-1, 1):
            result = []
            for i, p in enumerate(polygon):
                prev = polygon[i-1]
                a = half[axis] - sign * prev[axis]
                b = half[axis] - sign * p[axis]
                if a * b < 0:
                    result.append(prev + (p - prev) * (a / (a-b)))
                if b >= 0:
                    result.append(p)
            if not result:
                return False
            polygon = result
    return True


def check(path):
    issues = 0
    with gzip.open(path) as stream:
        boxes, stride = survey(stream)
        ramps = [(i, stair(b)) for i, b in enumerate(boxes) if b["name"] == "Ramp"]
        if not ramps:
            raise ValueError(f"No ramps in {path.name}")
        for section, points, tri, tag in sections(stream, stride):
            low, high = points.min(0), points.max(0)
            for key, (center, basis, half, lower, upper) in ramps:
                if any(low > upper) or any(high < lower):
                    continue
                local = (points - center) @ basis
                a, b, c = (local[t] for t in tri.T)
                test = ((np.minimum(np.minimum(a, b), c) < half) &
                        (np.maximum(np.maximum(a, b), c) > -half)).all(axis=1)
                if tag is not None:
                    test &= tag[tri[:, 0]] != 9  # Foliage overhanging outdoor stairs.
                for face in np.flatnonzero(test):
                    if crosses(local[tri[face]], half):
                        print(f"{path.name} ramp {key} near {center.round(2)}: section {section}, face {face}")
                        issues += 1
                        break
        print(f"{path.name}: {len(ramps)} slopes, {issues} obstructed sections")
    return issues


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1] / "Assets" / "TacOps" / "Maps"
    raise SystemExit(int(sum(check(root / f"{n}.tacmap") for n in ("09", "07", "03")) > 0))
