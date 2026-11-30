"""Генерация камней: форма из shapes.py -> high-poly -> прореженный low-poly для игры."""
import math
import random

import bpy
import numpy as np

from . import shapes

COLL_LOW = "GS_Rocks"
COLL_HIGH = "GS_Rocks_HighPoly"

SIZE_PRESETS = {
    # размеры в метрах (наибольшая сторона), бюджет треугольников low-poly
    "SMALL": {"size": (0.15, 0.5), "tris": 200, "collision": "none"},
    "MEDIUM": {"size": (0.5, 1.2), "tris": 600, "collision": "none"},
    "LARGE": {"size": (1.5, 4.0), "tris": 3000, "collision": "simple"},
}

# (тень, середина, свет) в линейном RGB. Тёмная гамма: стилизованный, а не «белый камень»
PALETTES = {
    "GREY_BLUE": ((0.05, 0.07, 0.11), (0.16, 0.21, 0.27), (0.42, 0.48, 0.50)),
    "SANDSTONE": ((0.10, 0.06, 0.045), (0.28, 0.17, 0.10), (0.58, 0.42, 0.27)),
    "BASALT": ((0.03, 0.03, 0.04), (0.09, 0.09, 0.11), (0.22, 0.22, 0.25)),
    "VIOLET": ((0.06, 0.04, 0.10), (0.18, 0.13, 0.26), (0.46, 0.38, 0.52)),
}
MOSS_COLOR = (0.08, 0.17, 0.05)


def palette_colors(p):
    if p.palette == "CUSTOM":
        return tuple(tuple(c) for c in (p.col_shadow, p.col_mid, p.col_light))
    return PALETTES[p.palette]


def ensure_collection(name):
    coll = bpy.data.collections.get(name)
    if coll is None:
        coll = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(coll)
    return coll


# ------------------------------------------------------------------ материал high-poly
def _set(sock, v):
    if isinstance(v, (tuple, list)):
        sock.default_value = tuple(v) + ((1.0,) if len(v) == 3 and len(sock.default_value) == 4 else ())
    else:
        sock.default_value = v


def _mix(nt, fac, a, b, blend="MIX"):
    """ShaderNodeMix (RGBA). Вход 0 = Factor, 6 = A, 7 = B, выход 2 = Result(Color)."""
    n = nt.nodes.new("ShaderNodeMix")
    n.data_type = "RGBA"
    n.blend_type = blend
    for idx, v in ((0, fac), (6, a), (7, b)):
        if hasattr(v, "node"):
            nt.links.new(v, n.inputs[idx])
        else:
            _set(n.inputs[idx], v)
    return n


def _range(nt, value, fmin, fmax, tmin, tmax):
    n = nt.nodes.new("ShaderNodeMapRange")
    n.inputs["From Min"].default_value = fmin
    n.inputs["From Max"].default_value = fmax
    n.inputs["To Min"].default_value = tmin
    n.inputs["To Max"].default_value = tmax
    nt.links.new(value, n.inputs["Value"])
    return n


def ensure_high_material(name, colors, moss, edge_wear):
    """Стилизованный «рисованный» материал, который потом запекается в Base Color:
    градиент тень -> свет снизу вверх, низкочастотные пятна, светлые выпуклые рёбра,
    тёмные впадины, мох на верхних гранях."""
    shadow, mid, light = colors
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    try:
        mat.use_nodes = True
    except Exception:
        pass
    nt = mat.node_tree
    nt.nodes.clear()
    N, L = nt.nodes.new, nt.links.new

    out = N("ShaderNodeOutputMaterial")
    bsdf = N("ShaderNodeBsdfPrincipled")
    tc = N("ShaderNodeTexCoord")
    geo = N("ShaderNodeNewGeometry")

    # уникальный сдвиг узора на каждый камень
    oi = N("ShaderNodeObjectInfo")
    rnd = N("ShaderNodeMath")
    rnd.operation = "MULTIPLY"
    rnd.inputs[1].default_value = 97.0
    comb = N("ShaderNodeCombineXYZ")
    L(oi.outputs["Random"], rnd.inputs[0])
    L(rnd.outputs[0], comb.inputs["X"])
    L(rnd.outputs[0], comb.inputs["Z"])
    mp = N("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (1.0, 1.0, 0.35)  # вытянуть пятна по вертикали
    L(tc.outputs["Object"], mp.inputs["Vector"])
    L(comb.outputs["Vector"], mp.inputs["Location"])

    # 1) вертикальный градиент по габаритному боксу
    sep_g = N("ShaderNodeSeparateXYZ")
    L(tc.outputs["Generated"], sep_g.inputs["Vector"])
    ramp = N("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.0, (*shadow, 1.0)
    els[1].position, els[1].color = 1.0, (*light, 1.0)
    e = els.new(0.5)
    e.color = (*mid, 1.0)
    L(sep_g.outputs["Z"], ramp.inputs["Fac"])
    col = ramp.outputs["Color"]

    # 2) пятна яркости
    nz = N("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 2.5
    nz.inputs["Detail"].default_value = 3.0
    L(mp.outputs["Vector"], nz.inputs["Vector"])
    var = _range(nt, nz.outputs["Fac"], 0.3, 0.7, 0.80, 1.15)
    col = _mix(nt, 1.0, col, var.outputs["Result"], "MULTIPLY").outputs[2]

    # 3) светлые выпуклые рёбра и тёмные впадины (Pointiness, только Cycles)
    if edge_wear > 0:
        edge = _range(nt, geo.outputs["Pointiness"], 0.52, 0.66, 0.0, 0.6 * edge_wear)
        col = _mix(nt, edge.outputs["Result"], col, light).outputs[2]
        cav = _range(nt, geo.outputs["Pointiness"], 0.48, 0.36, 0.0, 0.5 * edge_wear)
        col = _mix(nt, cav.outputs["Result"], col, shadow).outputs[2]

    # 4) мох: маска хранится в атрибуте вершин "moss" (её же использует рельеф мха в геометрии)
    if moss > 0:
        attr = N("ShaderNodeAttribute")
        attr.attribute_type = "GEOMETRY"
        attr.attribute_name = "moss"
        col = _mix(nt, attr.outputs["Fac"], col, MOSS_COLOR).outputs[2]

    # 5) лёгкая вариация roughness (карта не должна быть однотонной)
    rn = N("ShaderNodeTexNoise")
    rn.inputs["Scale"].default_value = 6.0
    L(mp.outputs["Vector"], rn.inputs["Vector"])
    rough = _range(nt, rn.outputs["Fac"], 0.3, 0.7, 0.72, 0.92)

    L(col, bsdf.inputs["Base Color"])
    L(rough.outputs["Result"], bsdf.inputs["Roughness"])
    L(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


# ------------------------------------------------------------------ меши
def mesh_from_arrays(name, verts, faces, moss_mask=None):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts.tolist(), [], faces.tolist())
    mesh.update()
    if moss_mask is not None:
        a = mesh.attributes.new(name="moss", type="FLOAT", domain="POINT")
        a.data.foreach_set("value", moss_mask.astype(np.float32))
    _smooth(mesh)
    return mesh


def _smooth(mesh):
    try:
        mesh.shade_smooth()
    except Exception:
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
        mesh.update()


def count_tris(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def make_low(high_obj, name, budget):
    """Копия high-poly, прореженная до бюджета треугольников."""
    total = count_tris(high_obj.data)
    ratio = min(1.0, budget / max(total, 1))
    mesh = None
    for _ in range(4):
        mod = high_obj.modifiers.new("gs_dec", "DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = ratio
        mod.use_collapse_triangulate = True
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        ev = high_obj.evaluated_get(dg)
        if mesh is not None:
            bpy.data.meshes.remove(mesh)
        mesh = bpy.data.meshes.new_from_object(ev, depsgraph=dg)
        high_obj.modifiers.remove(mod)
        tris = count_tris(mesh)
        if tris <= budget * 1.1:
            break
        ratio *= budget / tris * 0.95
    mesh.name = name
    _smooth(mesh)
    return bpy.data.objects.new(name, mesh)


def unwrap(obj):
    vl = bpy.context.view_layer
    for o in vl.objects:
        try:
            o.select_set(False)
        except Exception:
            pass
    obj.select_set(True)
    vl.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.015)
    bpy.ops.object.mode_set(mode="OBJECT")


def generate_batch(p):
    """Создаёт p.count камней. Возвращает список low-poly объектов."""
    if p.size_class == "CUSTOM":
        size_rng, budget, collision = (p.size_min, p.size_max), p.tri_budget, "none"
    else:
        pr = SIZE_PRESETS[p.size_class]
        size_rng, budget, collision = pr["size"], pr["tris"], pr["collision"]

    coll_low = ensure_collection(COLL_LOW)
    coll_high = ensure_collection(COLL_HIGH)
    mat_name = f"GS_Rock_HP_{p.prefix}_{p.start_index:02d}"
    hp_mat = ensure_high_material(mat_name, palette_colors(p), p.moss, p.edge_wear)

    made = []
    cursor_x = 0.0
    for i in range(p.count):
        idx = p.start_index + i
        name = f"{p.prefix}_{idx:02d}"
        if bpy.data.objects.get(name):
            raise RuntimeError(f"Объект {name} уже существует. Очистите набор или смените start_index.")
        seed = p.seed * 1000 + idx
        size = random.Random(seed).uniform(*size_rng)

        verts, faces, shape, mask = shapes.make_rock(
            seed, p.shape, size, cuts=p.cuts, soft=p.softness, warp=p.warp,
            strata=p.strata, groove=p.groove, subdiv=5, moss=p.moss)
        high = bpy.data.objects.new(f"{name}_HP", mesh_from_arrays(f"{name}_HP", verts, faces, mask))
        high.data.materials.append(hp_mat)
        coll_high.objects.link(high)
        low = make_low(high, name, budget)
        coll_low.objects.link(low)
        unwrap(low)

        width = max(high.dimensions.x, high.dimensions.y)
        cursor_x += width * 0.8
        high.location.x = low.location.x = cursor_x
        cursor_x += width * 0.8

        low["gs_rock_forge"] = True
        low["gs_high"] = high.name
        low["gs_seed"] = seed
        low["gs_shape"] = shape
        low["gs_size_class"] = p.size_class
        low["gs_tri_budget"] = budget
        low["gs_collision"] = collision
        high["gs_rock_forge_hp"] = True
        made.append(low)
    return made


def asset_info(low):
    return {
        "name": low.name,
        "scale": tuple(low.scale),
        "uv_layers": len(low.data.uv_layers),
        "material_slots": len(low.material_slots),
        "tris": count_tris(low.data),
        "tri_budget": low.get("gs_tri_budget", 600),
        "dims": tuple(low.dimensions),
    }


def clear_generated():
    removed = 0
    for coll_name in (COLL_LOW, COLL_HIGH):
        coll = bpy.data.collections.get(coll_name)
        if not coll:
            continue
        for o in list(coll.objects):
            if o.get("gs_rock_forge") or o.get("gs_rock_forge_hp"):
                mesh = o.data
                bpy.data.objects.remove(o)
                if mesh and mesh.users == 0:
                    bpy.data.meshes.remove(mesh)
                removed += 1
    return removed
