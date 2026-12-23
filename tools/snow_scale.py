"""The snow's, dirt's and dust's scale on the trailers (spec 50): prints the table of src/TestTrailer/Pure/SnowScale.cs.

    ../oth-long-protector/.venv/bin/python tools/snow_scale.py

The car shader lays its snow, dirt, sand and dust by noise read at UV0 x _Tiling_Offset.xy + zw, sheared round (0.5, 0.25)
(x' = x + 0.1 dy d2, y' = y - dx d2); nothing else reads that vector. On the Protector's body the noise runs 0.23 along
and 0.147 across a metre of surface; on the trailers, at the game's (1, 1.5, 0, 0), half to a third of that, so its
patches came two to three times the car's. Per part of a model the vector is looked for that brings the noise's run
over the part's surface, by area, nearest to the car's. The models' own layout (the liveries and the shadow map lie on
it) is not touched. What unfolds has a layout of its own, near the car's in scale, and keeps the game's vector.

SPLIT: a part one vector cannot serve, its triangles of two very different texture scales, drawn as two submeshes: those
under so much uv a metre are the "~" one. No triangle that unfolds (Fold/*.bin) may be among them.
"""
import io
import struct
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
CAR = (0.232, 0.147)              # the stock Protector's body, the medians by area
SPLIT = {("S", "Dark_Green_Greyw/Wrap"): 0.11, ("L", "Material.004"): 0.06}


def load(path):
    f = io.BytesIO(path.read_bytes())
    r = lambda fmt: struct.unpack("<" + fmt, f.read(struct.calcsize("<" + fmt)))
    assert f.read(4) == b"OTHM"
    r("i10f")
    r(f"{r('i')[0]}f"), r(f"{3 * r('i')[0]}f"), r(f"{10 * r('i')[0]}f")
    n, = r("i")
    a = np.frombuffer(f.read(32 * n), "<f4").reshape(n, 8).astype(np.float64)
    parts = []
    for _ in range(r("i")[0]):
        r("6f")
        name = f.read(r("i")[0]).decode()
        parts.append((name, np.frombuffer(f.read(4 * r("i")[0]), "<i4").reshape(-1, 3)))
    return a[:, :3], a[:, 6:], parts


def surface(P, U, T):
    """Per face: its area, its middle's uv, d uv / d metre, the uv's run a metre"""
    e1, e2 = P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]]
    n = np.cross(e1, e2)
    A = np.linalg.norm(n, axis=1) / 2
    d = np.stack([U[T[:, 1]] - U[T[:, 0]], U[T[:, 2]] - U[T[:, 0]]], 1)
    run = np.sqrt(abs(np.linalg.det(d)) / 2 / np.maximum(A, 1e-9))
    ok = (A > 1e-6) & (run > 1e-4)
    T, e1, e2, n, d = T[ok], e1[ok], e2[ok], n[ok], d[ok]
    n = n / np.linalg.norm(n, axis=1, keepdims=True)
    a = e1 / np.linalg.norm(e1, axis=1, keepdims=True)
    b = np.cross(n, a)
    m = np.stack([np.stack([(e1 * a).sum(1), (e1 * b).sum(1)], 1), np.stack([(e2 * a).sum(1), (e2 * b).sum(1)], 1)], 1)
    return A[ok], U[T].mean(1), np.swapaxes(np.linalg.solve(m, d), 1, 2)


def runs(at, jac, v):
    """The noise's run a metre along its fastest and its slowest way, per face"""
    c = at * v[:2] + v[2:]
    dx, dy = c[:, 0] - .5, c[:, 1] - .25
    d2 = dx * dx + dy * dy
    s = np.empty_like(jac)
    s[:, 0, 0], s[:, 0, 1] = 1 + .2 * dx * dy, .1 * (d2 + 2 * dy * dy)
    s[:, 1, 0], s[:, 1, 1] = -(d2 + 2 * dx * dx), 1 - 2 * dx * dy
    sv = np.linalg.svd(s @ (jac * np.array(v[:2])[None, :, None]), compute_uv=False)
    return sv[:, 0], sv[:, 1]


def cost(A, at, jac, v):
    f, c = runs(at, jac, v)
    return float((A * (np.log(np.maximum(f, 1e-5) / CAR[0]) ** 2 + np.log(np.maximum(c, 1e-5) / CAR[1]) ** 2)).sum() / A.sum())


def best(A, at, jac):
    mid = (at * A[:, None]).sum(0) / A.sum()
    ks = [1, 1.25, 1.5, 1.75, 2, 2.5, 3, 3.5, 4, 4.5]
    shifts = [-.75, -.5, -.25, 0, .25, .5, .75]
    top = (1e9, None)
    for k in ks:
        for ratio in (1, 1.25, 1.5):
            for sx in shifts:
                for sy in shifts:
                    v = np.array([k, k * ratio, .5 + sx - k * mid[0], .25 + sy - k * ratio * mid[1]])
                    top = min(top, (cost(A, at, jac, v), tuple(v)))
    v, step = np.array(top[1]), .2
    now = top[0]
    while step > .01:             # then downhill from there
        moved = False
        for i in range(4):
            for sign in (1, -1):
                w = v.copy()
                w[i] += sign * step
                if w[0] < .8 or w[1] < .8:
                    continue
                c = cost(A, at, jac, w)
                if c < now - 1e-5:
                    v, now, moved = w, c, True
        if not moved:
            step /= 2
    return v, now


def median(v, A):
    o = np.argsort(v)
    return float(v[o][np.searchsorted(np.cumsum(A[o]) / A.sum(), .5)])


def line(size, label, A, at, jac):
    game = np.array([1, 1.5, 0, 0])
    v, c = best(A, at, jac)
    (f0, c0), (f, co) = runs(at, jac, game), runs(at, jac, v)
    print(f'            [("{size}", "{label}")] = ({", ".join(f"{x:.2f}f" for x in v)}),'.ljust(82)
          + f"// {A.sum():.1f} m2: {median(f0, A):.2f} / {median(c0, A):.3f} -> {median(f, A):.2f} / {median(co, A):.3f}")


def main():
    for size in "SML":
        P, U, parts = load(ROOT / f"src/TestTrailer/Models/{size}.bin")
        for name, T in parts:
            if name.startswith("LAMP_"):
                continue
            sets = [(name, T)]
            if (size, name) in SPLIT:
                e1, e2 = P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]]
                d1, d2 = U[T[:, 1]] - U[T[:, 0]], U[T[:, 2]] - U[T[:, 0]]
                run = np.sqrt(abs(d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]) / np.maximum(np.linalg.norm(np.cross(e1, e2), axis=1), 1e-9))
                low = run < SPLIT[size, name]
                sets = [(name, T[~low]), (name + "~", T[low])]
            for label, t in sets:
                A, at, jac = surface(P, U, t)
                if A.sum() >= 0.05:       # less, or on the spare corner of the atlas (one value all over): as the game's
                    line(size, label, A, at, jac)


if __name__ == "__main__":
    main()
