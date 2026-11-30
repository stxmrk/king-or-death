"""Pure-python / numpy checks. No bpy import, so it can be unit-tested outside Blender."""
import hashlib
import re

import numpy as np


def sanitize_name(s):
    return re.sub(r"[^A-Za-z0-9_]", "_", s)


def sha256_file(path, chunk=1 << 20):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        while True:
            b = f.read(chunk)
            if not b:
                break
            h.update(b)
    return h.hexdigest()


def normal_map_report(pixels, flat_tol=2.0 / 255.0, min_fraction=0.02):
    """pixels: flat or (N,4)/(N,3) float array in 0..1.

    A tangent-space normal map that is (0.5, 0.5, 1.0) everywhere carries no detail.
    The bake background is also (0.5, 0.5, 1.0), so we measure the fraction of pixels
    that differ from it instead of the plain variance over the whole image.
    """
    a = np.asarray(pixels, dtype=np.float32)
    ch = 4 if a.ndim == 1 else a.shape[-1]
    a = a.reshape(-1, ch)[:, :3]
    flat = np.array([0.5, 0.5, 1.0], dtype=np.float32)
    diff = np.abs(a - flat).max(axis=1)
    frac = float((diff > flat_tol).mean())
    finite = bool(np.isfinite(a).all())
    return {
        "ok": finite and frac >= min_fraction,
        "non_flat_fraction": frac,
        "std_rg": float(a[:, :2].std()),
        "finite": finite,
    }


def color_map_report(pixels, min_std=0.01):
    a = np.asarray(pixels, dtype=np.float32)
    ch = 4 if a.ndim == 1 else a.shape[-1]
    a = a.reshape(-1, ch)[:, :3]
    finite = bool(np.isfinite(a).all())
    std = float(a.std())
    mean = float(a.mean())
    return {
        "ok": finite and std >= min_std and 0.02 < mean < 0.98,
        "std": std,
        "mean": mean,
        "finite": finite,
    }


def validate_asset(info):
    """info: name, scale(3), uv_layers, material_slots, tris, tri_budget, dims(3).
    Returns list of (severity, message)."""
    issues = []
    name = info["name"]
    if not name.startswith("SM_"):
        issues.append(("error", f"{name}: имя должно начинаться с SM_"))
    if any(abs(s - 1.0) > 1e-4 for s in info["scale"]):
        issues.append(("error", f"{name}: scale не применён {tuple(round(s, 4) for s in info['scale'])}"))
    if info["uv_layers"] < 1:
        issues.append(("error", f"{name}: нет UV"))
    if info["material_slots"] != 1:
        issues.append(("warning", f"{name}: слотов материала {info['material_slots']}, ожидался 1"))
    if info["tris"] > info["tri_budget"] * 1.25:
        issues.append(("warning", f"{name}: {info['tris']} tris при бюджете {info['tri_budget']}"))
    if min(info["dims"]) < 0.01:
        issues.append(("error", f"{name}: размер меньше 1 см {tuple(round(d, 4) for d in info['dims'])}"))
    return issues
