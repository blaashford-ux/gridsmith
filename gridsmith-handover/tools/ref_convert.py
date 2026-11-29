"""Independent brute-force reference for the conversion sampling methods (docs/algorithms.md, Conversion 2-5).
Writes tests/golden/convert_golden.json, which Core tests compare against pixel for pixel.
Run: python tools/ref_convert.py
"""
import json, math, os

W, H = 24, 20


def make_image():
    px = []
    s = 12345
    for y in range(H):
        for x in range(W):
            s = (s * 1103515245 + 12345) & 0x7FFFFFFF
            r = (s >> 4) & 255
            s = (s * 1103515245 + 12345) & 0x7FFFFFFF
            g = (s >> 4) & 255
            s = (s * 1103515245 + 12345) & 0x7FFFFFFF
            b = (s >> 4) & 255
            s = (s * 1103515245 + 12345) & 0x7FFFFFFF
            a = [255, 255, 255, 255, 255, 255, 128, 0][(s >> 4) & 7]
            # a smooth ramp region so medians/dominants are non trivial
            if x < 8:
                r, g, b = (x * 30) & 255, (y * 12) & 255, 200
            px.append((r, g, b, a))
    return px


def dec(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def enc(l):
    l = min(1.0, max(0.0, l))
    c = l * 12.92 if l <= 0.0031308 else 1.055 * l ** (1 / 2.4) - 0.055
    return min(255, max(0, int(math.floor(c * 255.0 + 0.5))))


def rhu(v):
    return min(255, max(0, int(math.floor(v + 0.5))))


def oklab(r, g, b):
    r, g, b = dec(r), dec(g), dec(b)
    l = 0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b
    m = 0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b
    s = 0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b
    l_, m_, s_ = [math.copysign(abs(v) ** (1 / 3), v) for v in (l, m, s)]
    return (0.2104542553 * l_ + 0.7936177850 * m_ - 0.0040720468 * s_,
            1.9779984951 * l_ - 2.4285922050 * m_ + 0.4505937099 * s_,
            0.0259040371 * l_ + 0.7827717662 * m_ - 0.8086757660 * s_)


def from_oklab(L, A, B):
    l_ = L + 0.3963377774 * A + 0.2158037573 * B
    m_ = L - 0.1055613458 * A - 0.0638541728 * B
    s_ = L - 0.0894841775 * A - 1.2914855480 * B
    l, m, s = l_ ** 3, m_ ** 3, s_ ** 3
    return (enc(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
            enc(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
            enc(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s))


def cell_pixels(px, x0, y0, x1, y1):
    out = []
    for y in range(max(0, math.floor(y0)), min(H, math.ceil(y1))):
        for x in range(max(0, math.floor(x0)), min(W, math.ceil(x1))):
            wx = min(x + 1, x1) - max(x, x0)
            wy = min(y + 1, y1) - max(y, y0)
            if wx <= 0 or wy <= 0:
                continue
            r, g, b, a = px[y * W + x]
            if a == 0:
                continue
            out.append((wx * wy * a / 255.0, r, g, b, x + 0.5, y + 0.5))
    return out


def mean(items, linear, wf=lambda it: it[0]):
    tw = sum(wf(i) for i in items)
    if tw <= 0:
        return None
    if linear:
        return tuple(enc(sum(wf(i) * dec(i[c]) for i in items) / tw) for c in (1, 2, 3))
    return tuple(rhu(sum(wf(i) * i[c] for i in items) / tw) for c in (1, 2, 3))


def wmedian(vals):
    vals = sorted(vals)
    total = sum(w for _, w in vals)
    cum = 0
    for v, w in vals:
        cum += w
        if cum >= total / 2 - 1e-12:
            return v
    return vals[-1][0]


def sample(px, x0, y0, x1, y1, method, linear, thr):
    items = cell_pixels(px, x0, y0, x1, y1)
    cov = sum(i[0] for i in items) / ((x1 - x0) * (y1 - y0))
    if not items or cov < thr - 1e-12:
        return None
    if method == "average":
        return mean(items, linear)
    if method == "median":
        labs = [(oklab(i[1], i[2], i[3]), i[0]) for i in items]
        return from_oklab(wmedian([(l[0], w) for l, w in labs]), wmedian([(l[1], w) for l, w in labs]), wmedian([(l[2], w) for l, w in labs]))
    if method == "dominant":
        groups = {}
        for w, r, g, b, _, _ in items:
            k = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4)
            e = groups.setdefault(k, [0, 0, 0, 0])
            e[0] += w; e[1] += w * r; e[2] += w * g; e[3] += w * b
        best = None
        for k in sorted(groups):
            w, r, g, b = groups[k]
            lum = 0.299 * r / w + 0.587 * g / w + 0.114 * b / w
            if best is None or w > best[0] + 1e-9 * max(w, best[0]) or (abs(w - best[0]) <= 1e-9 * max(w, best[0]) and lum < best[1]):
                best = (w, lum, (rhu(r / w), rhu(g / w), rhu(b / w)))
        return best[2]
    if method == "center_weighted":
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        half = math.hypot(x1 - x0, y1 - y0) / 2
        def wf(i):
            d = min(1.0, math.hypot(i[4] - cx, i[5] - cy) / half)
            return i[0] * (1 - 0.75 * d)
        return mean(items, linear, wf)
    if method in ("darkest_feature", "lightest_feature"):
        labs = [oklab(i[1], i[2], i[3])[0] for i in items]
        med = wmedian([(l, i[0]) for l, i in zip(labs, items)])
        if method == "darkest_feature":
            hit = [it for l, it in zip(labs, items) if l <= med - 0.15 + 1e-12]
        else:
            hit = [it for l, it in zip(labs, items) if l >= med + 0.15 - 1e-12]
        total = sum(i[0] for i in items)
        if hit and sum(i[0] for i in hit) >= 0.15 * total - 1e-12:
            return mean(hit, linear)
        return mean(items, linear)
    raise ValueError(method)


def main():
    px = make_image()
    cases = []
    grids = [
        {"originX": 1.5, "originY": 0.5, "cellW": 4.25, "cellH": 3.5, "cols": 5, "rows": 5},
        {"originX": -2.0, "originY": -1.0, "cellW": 5.0, "cellH": 5.0, "cols": 5, "rows": 4},  # hangs off the image
    ]
    for gi, g in enumerate(grids):
        for method in ["average", "median", "dominant", "center_weighted", "darkest_feature", "lightest_feature"]:
            for linear in (True, False):
                if linear is False and method not in ("average", "center_weighted"):
                    continue
                cells = []
                for j in range(g["rows"]):
                    for i in range(g["cols"]):
                        x0 = g["originX"] + i * g["cellW"]
                        y0 = g["originY"] + j * g["cellH"]
                        c = sample(px, x0, y0, x0 + g["cellW"], y0 + g["cellH"], method, linear, 0.5)
                        cells.append(None if c is None else list(c))
                cases.append({"grid": g, "method": method, "linear": linear, "alphaThreshold": 0.5, "cells": cells})
    out = {"width": W, "height": H, "image": [list(p) for p in px], "cases": cases}
    path = os.path.join(os.path.dirname(__file__), "..", "tests", "golden", "convert_golden.json")
    with open(path, "w") as f:
        json.dump(out, f, separators=(",", ":"))
    print("wrote", os.path.normpath(path), len(cases), "cases")


if __name__ == "__main__":
    main()
