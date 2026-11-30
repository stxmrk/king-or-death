"""Стилизованные формы камней на чистом numpy (без bpy): можно тестировать и рендерить вне Blender.

Идея стиля: крупные скруглённые плоскости вместо мелких острых граней, слои-ступени,
вертикальные борозды, неровный силуэт. Мягкие срезы делаются через smooth_relu.
"""
import numpy as np


# ---------------------------------------------------------------- базовая сфера
def icosphere(subdiv=4, radius=0.5):
    t = (1 + 5 ** 0.5) / 2
    v = np.array([[-1, t, 0], [1, t, 0], [-1, -t, 0], [1, -t, 0],
                  [0, -1, t], [0, 1, t], [0, -1, -t], [0, 1, -t],
                  [t, 0, -1], [t, 0, 1], [-t, 0, -1], [-t, 0, 1]], dtype=np.float64)
    f = np.array([[0, 11, 5], [0, 5, 1], [0, 1, 7], [0, 7, 10], [0, 10, 11],
                  [1, 5, 9], [5, 11, 4], [11, 10, 2], [10, 7, 6], [7, 1, 8],
                  [3, 9, 4], [3, 4, 2], [3, 2, 6], [3, 6, 8], [3, 8, 9],
                  [4, 9, 5], [2, 4, 11], [6, 2, 10], [8, 6, 7], [9, 8, 1]], dtype=np.int64)
    v /= np.linalg.norm(v, axis=1, keepdims=True)
    for _ in range(subdiv):
        n, m = len(v), len(f)
        a, b, c = f[:, 0], f[:, 1], f[:, 2]

        def key(i, j):
            return np.minimum(i, j) * n + np.maximum(i, j)

        keys = np.concatenate([key(a, b), key(b, c), key(c, a)])
        uk, inv = np.unique(keys, return_inverse=True)
        mid = (v[uk // n] + v[uk % n]) * 0.5
        mid /= np.linalg.norm(mid, axis=1, keepdims=True)
        ab, bc, ca = inv[:m] + n, inv[m:2 * m] + n, inv[2 * m:] + n
        v = np.vstack([v, mid])
        f = np.concatenate([np.stack([a, ab, ca], 1), np.stack([b, bc, ab], 1),
                            np.stack([c, ca, bc], 1), np.stack([ab, bc, ca], 1)])
    return v * radius, f


# ---------------------------------------------------------------- шум
def _hash3(ix, iy, iz, seed):
    h = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (int(seed) * 2654435761)
    h &= 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    h ^= h >> 16
    return (h & 0xFFFF) / 32767.5 - 1.0


def noise3(p, seed=0):
    p = np.asarray(p, dtype=np.float64)
    i = np.floor(p).astype(np.int64)
    f = p - i
    u = f * f * f * (f * (f * 6 - 15) + 10)

    def h(dx, dy, dz):
        return _hash3(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz, seed)

    def lerp(a, b, t):
        return a + (b - a) * t

    x00 = lerp(h(0, 0, 0), h(1, 0, 0), u[:, 0])
    x10 = lerp(h(0, 1, 0), h(1, 1, 0), u[:, 0])
    x01 = lerp(h(0, 0, 1), h(1, 0, 1), u[:, 0])
    x11 = lerp(h(0, 1, 1), h(1, 1, 1), u[:, 0])
    return lerp(lerp(x00, x10, u[:, 1]), lerp(x01, x11, u[:, 1]), u[:, 2])


def fbm(p, seed=0, octaves=4):
    total, amp, norm, freq = 0.0, 1.0, 0.0, 1.0
    for o in range(octaves):
        total = total + amp * noise3(p * freq, seed + o * 17)
        norm += amp
        amp *= 0.5
        freq *= 2.0
    return total / norm


# ---------------------------------------------------------------- утилиты
def _norm(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def smooth_relu(x, k):
    """Гладкий max(x, 0). Для среза плоскостью даёт скруглённое ребро вместо острого."""
    return 0.5 * (x + np.sqrt(x * x + k * k))


def _rot(axis, ang):
    axis = _norm(np.asarray(axis, dtype=np.float64))
    c, s = np.cos(ang), np.sin(ang)
    x, y, z = axis
    return np.array([[c + x * x * (1 - c), x * y * (1 - c) - z * s, x * z * (1 - c) + y * s],
                     [y * x * (1 - c) + z * s, c + y * y * (1 - c), y * z * (1 - c) - x * s],
                     [z * x * (1 - c) - y * s, z * y * (1 - c) + x * s, c + z * z * (1 - c)]])


def _planes(rng, cuts, vertical):
    planes = []
    for i in range(cuts):
        if vertical:
            a = (i + rng.uniform(-0.3, 0.3)) * 2 * np.pi / cuts
            n = np.array([np.cos(a), np.sin(a), rng.uniform(-0.12, 0.12)])
            d = rng.uniform(0.20, 0.30)
        else:
            n = rng.normal(size=3)
            d = rng.uniform(0.24, 0.33)
        planes.append((_norm(n), d))
    if vertical:  # наклонный верх, как у плит в референсе
        n = _norm(np.array([rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 1.0]))
        planes.append((n, rng.uniform(0.30, 0.38)))
    return planes


# ---------------------------------------------------------------- один камень
def make_piece(seed, dims, cuts=5, soft=0.06, warp=0.14, strata=0.0, groove=0.2,
               vertical=False, subdiv=5):
    rng = np.random.default_rng(seed)
    v, f = icosphere(subdiv, 0.5)
    off = rng.uniform(-40, 40, 3)
    p = v.copy()

    # неровный силуэт: низкочастотное смещение вдоль радиуса
    p += _norm(p) * (fbm(p * 1.5 + off, seed, 3)[:, None] * warp)

    # крупные скруглённые плоскости
    for nrm, d in _planes(rng, cuts, vertical):
        p -= nrm[None, :] * smooth_relu(p @ nrm - d, soft)[:, None]

    xy = lambda q: _norm(q[:, :2])
    if strata > 0:  # слои-ступени
        ph = p[:, 2] * 4.0 + fbm(p * 2 + off, seed + 1, 2) * 0.6
        fr = ph - np.floor(ph)
        step = fr * fr * (3 - 2 * fr)
        p[:, :2] += xy(p) * ((step - 0.5) * 0.10 * strata)[:, None]
    if groove > 0:  # вертикальные борозды и мелкие сколы
        g = noise3(p * np.array([5.0, 5.0, 0.9]) + off, seed + 2)
        p[:, :2] += xy(p) * (g * 0.045 * groove)[:, None]
        p += _norm(p) * (fbm(p * 7 + off, seed + 3, 3)[:, None] * 0.012 * groove)

    p *= np.asarray(dims, dtype=np.float64)
    p[:, 2] = np.maximum(p[:, 2], -0.5 * dims[2] * 0.62)  # плоское основание
    return p, f


def _finalize(p):
    """Pivot: центр по XY, низ камня по Z = 0."""
    lo, hi = p.min(axis=0), p.max(axis=0)
    p = p.copy()
    p[:, 0] -= (lo[0] + hi[0]) / 2
    p[:, 1] -= (lo[1] + hi[1]) / 2
    p[:, 2] -= lo[2]
    return p


def _join(parts):
    verts, faces, base = [], [], 0
    for p, f in parts:
        verts.append(p)
        faces.append(f + base)
        base += len(p)
    return np.vstack(verts), np.vstack(faces)


# ---------------------------------------------------------------- формация (как в референсе)
def make_formation(seed, size, cuts, soft, warp, strata, groove, subdiv=5):
    rng = np.random.default_rng(seed)
    parts = []

    def place(dims, pos, lean, vertical, sd, sub):
        p, f = make_piece(seed * 7 + sd, dims, cuts, soft, warp, strata, groove, vertical, sub)
        p = p.copy()
        p[:, 2] -= p[:, 2].min()
        if lean:
            ax = np.array([rng.uniform(-1, 1), rng.uniform(-1, 1), 0.0])
            p = p @ _rot(ax, np.radians(lean)).T
        p[:, 2] -= p[:, 2].min() + 0.02 * size
        p[:, 0] += pos[0]
        p[:, 1] += pos[1]
        parts.append((p, f))

    s = size
    place((0.55 * s, 0.48 * s, 1.0 * s), (0, 0), 0, True, 1, subdiv)
    nside = int(rng.integers(2, 4))
    base_ang = rng.uniform(0, 2 * np.pi)
    for i in range(nside):
        a = base_ang + i * 2 * np.pi / nside + rng.uniform(-0.4, 0.4)
        r = s * rng.uniform(0.30, 0.38)
        h = s * rng.uniform(0.50, 0.80)
        place((rng.uniform(0.34, 0.48) * s, rng.uniform(0.28, 0.40) * s, h),
              (np.cos(a) * r, np.sin(a) * r), rng.uniform(3, 9), True, 2 + i, subdiv - 1)
    a = base_ang + np.pi / nside + rng.uniform(-0.3, 0.3)  # низкая широкая плита спереди
    place((0.62 * s, 0.38 * s, 0.22 * s), (np.cos(a) * 0.52 * s, np.sin(a) * 0.52 * s),
          0, False, 9, subdiv - 1)
    a2 = a + rng.uniform(1.6, 2.4)  # мелкий камешек отдельно
    place((0.16 * s, 0.14 * s, 0.10 * s), (np.cos(a2) * 0.7 * s, np.sin(a2) * 0.7 * s),
          0, False, 10, max(subdiv - 2, 2))
    return _join(parts)


# ---------------------------------------------------------------- мох
def vertex_normals(v, f):
    fn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    vn = np.zeros_like(v)
    for i in range(3):
        np.add.at(vn, f[:, i], fn)
    return _norm(vn)


def _smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def apply_moss(v, f, seed, amount, size):
    """Маска мха по нормали (верхние грани) и пятнам шума + рельеф: вершины выдавливаются
    вдоль нормали, поэтому bake в карту нормалей получает объём мха.
    Возвращает (новые вершины, маска 0..1 на вершину)."""
    if amount <= 0:
        return v, np.zeros(len(v))
    size = max(size, 1e-3)
    n = vertex_normals(v, f)
    up = _smoothstep(0.55 - 0.15 * amount, 0.95, n[:, 2])
    off = np.random.default_rng(seed + 99).uniform(-40, 40, 3)
    patch = fbm(v / size * 3.5 + off, seed + 5, 4) * 0.5 + 0.5
    lo = 0.60 - 0.30 * amount
    mask = up * _smoothstep(lo, lo + 0.18, patch)
    lump = fbm(v / size * 16 + off, seed + 6, 3) * 0.5 + 0.5
    amp = size * 0.035 * (0.4 + 0.6 * amount)
    return v + n * (mask * (0.35 + 0.65 * lump) * amp)[:, None], mask


# ---------------------------------------------------------------- вход для rockgen
SHAPES = ("BOULDER", "SLAB", "FORMATION", "MIXED")


def make_rock(seed, shape, size, cuts=5, soft=0.06, warp=0.14, strata=0.0, groove=0.2, subdiv=5, moss=0.0):
    """Возвращает (verts, faces, shape_name, moss_mask). size — наибольший размер в метрах."""
    rng = np.random.default_rng(seed)
    if shape == "MIXED":
        shape = "SLAB" if rng.uniform() < 0.35 else "BOULDER"

    if shape == "FORMATION":
        v, f = make_formation(seed, size, cuts, soft, warp, max(strata, 0.5), groove, subdiv)
    elif shape == "SLAB":
        dims = (size * rng.uniform(0.42, 0.58), size * rng.uniform(0.34, 0.48), size)
        v, f = make_piece(seed, dims, cuts, soft, warp, max(strata, 0.5), groove, True, subdiv)
    else:
        dims = (size * rng.uniform(0.9, 1.3), size * rng.uniform(0.75, 1.1), size * rng.uniform(0.5, 0.8))
        v, f = make_piece(seed, dims, cuts, soft, warp, strata, groove, False, subdiv)
    v, mask = apply_moss(v, f, seed, moss, float(np.ptp(v, axis=0).max()))  # до pivot, иначе центр уедет
    return _finalize(v), f, shape, mask
