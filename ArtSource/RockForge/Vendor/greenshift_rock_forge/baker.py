"""Bake Base Color / Roughness / Normal from the high-poly rock onto the low-poly mesh."""
import numpy as np
import bpy

from . import checks


def _new_image(name, res, srgb):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    img = bpy.data.images.new(name, res, res, alpha=False)
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    return img


def _pixels(img):
    arr = np.empty(len(img.pixels), dtype=np.float32)
    img.pixels.foreach_get(arr)
    return arr


def _save(img, path):
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()


def _final_material(low, name, bc, rg, nm):
    mat = bpy.data.materials.new(f"MI_{name}")
    try:
        mat.use_nodes = True
    except Exception:
        pass
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    t_bc = nt.nodes.new("ShaderNodeTexImage")
    t_bc.image = bc
    t_rg = nt.nodes.new("ShaderNodeTexImage")
    t_rg.image = rg
    t_nm = nt.nodes.new("ShaderNodeTexImage")
    t_nm.image = nm
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(t_bc.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(t_rg.outputs["Color"], bsdf.inputs["Roughness"])
    nt.links.new(t_nm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    low.data.materials.clear()
    low.data.materials.append(mat)


def bake_rock(low, high, tex_dir, res, extrusion_factor, margin, samples):
    """Возвращает dict: пути, отчёты по картам. Бросает RuntimeError при неудаче."""
    scene = bpy.context.scene
    name = low.name
    prev_engine = scene.render.engine
    prev_samples = getattr(scene.cycles, "samples", 4) if hasattr(scene, "cycles") else 4
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    try:
        scene.cycles.device = "CPU"
    except Exception:
        pass

    img_bc = _new_image(f"T_{name}_BC", res, True)
    img_rg = _new_image(f"T_{name}_R", res, False)
    img_nm = _new_image(f"T_{name}_N", res, False)

    # временный материал на low с активным Image Texture узлом
    bake_mat = bpy.data.materials.new(f"_bake_{name}")
    try:
        bake_mat.use_nodes = True
    except Exception:
        pass
    nt = bake_mat.node_tree
    nt.nodes.clear()
    tex = nt.nodes.new("ShaderNodeTexImage")
    low.data.materials.clear()
    low.data.materials.append(bake_mat)

    vl = bpy.context.view_layer
    for o in vl.objects:
        try:
            o.select_set(False)
        except Exception:
            pass
    was_hidden = high.hide_get()
    high.hide_set(False)
    high.select_set(True)
    low.select_set(True)
    vl.objects.active = low

    max_dim = max(high.dimensions)
    extrusion = extrusion_factor * max_dim
    common = dict(
        use_selected_to_active=True,
        cage_extrusion=extrusion,
        max_ray_distance=extrusion * 2.0,
        margin=margin,
        margin_type="EXTEND",
        use_clear=True,
    )

    def run(img, **kw):
        tex.image = img
        nt.nodes.active = tex
        tex.select = True
        bpy.ops.object.bake(**common, **kw)

    try:
        run(img_nm, type="NORMAL", normal_space="TANGENT",
            normal_r="POS_X", normal_g="POS_Y", normal_b="POS_Z")
        run(img_rg, type="ROUGHNESS")
        run(img_bc, type="DIFFUSE", pass_filter={"COLOR"})
    except Exception as e:
        raise RuntimeError(f"bake не удался: {e}")
    finally:
        high.hide_set(was_hidden)
        scene.render.engine = prev_engine
        scene.cycles.samples = prev_samples
        bpy.data.materials.remove(bake_mat)

    rep_n = checks.normal_map_report(_pixels(img_nm))
    rep_c = checks.color_map_report(_pixels(img_bc))
    rep_r = checks.color_map_report(_pixels(img_rg), min_std=0.002)

    paths = {
        "base_color": f"{tex_dir}/T_{name}_BC.png",
        "roughness": f"{tex_dir}/T_{name}_R.png",
        "normal": f"{tex_dir}/T_{name}_N.png",
    }
    result = {"paths": paths, "reports": {"normal": rep_n, "base_color": rep_c, "roughness": rep_r}}
    if not (rep_n["ok"] and rep_c["ok"] and rep_r["ok"]):
        _final_material(low, name, img_bc, img_rg, img_nm)
        raise RuntimeError(f"проверка карт не пройдена: {result['reports']}")

    _save(img_bc, paths["base_color"])
    _save(img_rg, paths["roughness"])
    _save(img_nm, paths["normal"])
    _final_material(low, name, img_bc, img_rg, img_nm)
    return result
