"""Идемпотентный импорт камней из rocks_manifest.json в Unreal (Python в редакторе).

Запуск: в консоли редактора  py "C:/GREENSHIFT/ArtSource/Export/Rocks/import_rocks.py"
(манифест ищется рядом со скриптом; можно передать путь аргументом или GS_ROCK_MANIFEST).

Повторный запуск заменяет ассеты на месте: без _001/_002, мастер-материал создаётся один раз.
"""
import json
import os
import sys

import unreal

TOOLS = unreal.AssetToolsHelpers.get_asset_tools()
EAL = unreal.EditorAssetLibrary
MEL = unreal.MaterialEditingLibrary
LOG = []


def log(msg, warn=False):
    (unreal.log_warning if warn else unreal.log)(f"[GS_Rocks] {msg}")
    LOG.append(msg)


def set_prop(obj, name, value):
    try:
        obj.set_editor_property(name, value)
    except Exception as e:
        log(f"не удалось выставить {name}: {e}", warn=True)


def find_manifest():
    cands = []
    if len(sys.argv) > 1:
        cands.append(sys.argv[1])
    if os.environ.get("GS_ROCK_MANIFEST"):
        cands.append(os.environ["GS_ROCK_MANIFEST"])
    try:
        cands.append(os.path.join(os.path.dirname(os.path.abspath(__file__)), "rocks_manifest.json"))
    except NameError:
        pass
    for c in cands:
        if os.path.isfile(c):
            return c
    raise RuntimeError("rocks_manifest.json не найден: " + ", ".join(cands))


def import_file(src, dest_dir, dest_name, options=None):
    t = unreal.AssetImportTask()
    t.filename = src
    t.destination_path = dest_dir
    t.destination_name = dest_name
    t.replace_existing = True
    t.replace_existing_settings = True
    t.automated = True
    t.save = False
    if options is not None:
        t.options = options
    TOOLS.import_asset_tasks([t])
    paths = list(t.imported_object_paths)
    if not paths:
        raise RuntimeError(f"импорт не удался: {src}")
    return paths[0]


def fbx_options():
    o = unreal.FbxImportUI()
    set_prop(o, "import_mesh", True)
    set_prop(o, "import_as_skeletal", False)
    set_prop(o, "import_materials", False)
    set_prop(o, "import_textures", False)
    set_prop(o, "import_animations", False)
    d = o.static_mesh_import_data
    set_prop(d, "combine_meshes", True)
    set_prop(d, "auto_generate_collision", False)
    set_prop(d, "generate_lightmap_u_vs", False)
    set_prop(d, "build_nanite", False)
    try:
        set_prop(d, "normal_import_method",
                 unreal.FBXNormalImportMethod.FBXNIM_IMPORT_NORMALS_AND_TANGENTS)
    except Exception as e:
        log(f"normal_import_method: {e}", warn=True)
    return o


def setup_texture(asset_path, kind, flip_green):
    tex = unreal.load_asset(asset_path)
    if kind == "base_color":
        set_prop(tex, "srgb", True)
    elif kind == "roughness":
        set_prop(tex, "srgb", False)
        set_prop(tex, "compression_settings", unreal.TextureCompressionSettings.TC_MASKS)
    elif kind == "normal":
        set_prop(tex, "compression_settings", unreal.TextureCompressionSettings.TC_NORMALMAP)
        set_prop(tex, "srgb", False)
        set_prop(tex, "flip_green_channel", bool(flip_green))
        set_prop(tex, "lod_group", unreal.TextureGroup.TEXTUREGROUP_WORLD_NORMAL_MAP)
    EAL.save_loaded_asset(tex)
    return tex


def ensure_master(mat_dir):
    path = f"{mat_dir}/M_GS_Rock_Master"
    if EAL.does_asset_exist(path):
        return unreal.load_asset(path)
    mat = TOOLS.create_asset("M_GS_Rock_Master", mat_dir, unreal.Material, unreal.MaterialFactoryNew())

    def param(name, x, y, sampler):
        e = MEL.create_material_expression(mat, unreal.MaterialExpressionTextureSampleParameter2D, x, y)
        set_prop(e, "parameter_name", name)
        set_prop(e, "sampler_type", sampler)
        return e

    bc = param("BaseColorTex", -600, -200, unreal.MaterialSamplerType.SAMPLERTYPE_COLOR)
    rg = param("RoughnessTex", -600, 100, unreal.MaterialSamplerType.SAMPLERTYPE_MASKS)
    nm = param("NormalTex", -600, 400, unreal.MaterialSamplerType.SAMPLERTYPE_NORMAL)
    MEL.connect_material_property(bc, "RGB", unreal.MaterialProperty.MP_BASE_COLOR)
    MEL.connect_material_property(rg, "R", unreal.MaterialProperty.MP_ROUGHNESS)
    MEL.connect_material_property(nm, "RGB", unreal.MaterialProperty.MP_NORMAL)
    MEL.recompile_material(mat)
    EAL.save_loaded_asset(mat)
    log("создан M_GS_Rock_Master")
    return mat


def ensure_instance(mat_dir, name, master, textures):
    path = f"{mat_dir}/{name}"
    if EAL.does_asset_exist(path):
        mi = unreal.load_asset(path)
    else:
        mi = TOOLS.create_asset(name, mat_dir, unreal.MaterialInstanceConstant,
                                unreal.MaterialInstanceConstantFactoryNew())
    set_prop(mi, "parent", master)
    MEL.set_material_instance_texture_parameter_value(mi, "BaseColorTex", textures["base_color"])
    MEL.set_material_instance_texture_parameter_value(mi, "RoughnessTex", textures["roughness"])
    MEL.set_material_instance_texture_parameter_value(mi, "NormalTex", textures["normal"])
    EAL.save_loaded_asset(mi)
    return mi


def main():
    manifest_path = find_manifest()
    root = os.path.dirname(manifest_path)
    with open(manifest_path, encoding="utf-8") as f:
        m = json.load(f)

    base = m["ue_destination"].rstrip("/")
    mesh_dir, tex_dir, mat_dir = f"{base}/Meshes", f"{base}/Textures", f"{base}/Materials"
    for d in (mesh_dir, tex_dir, mat_dir):
        if not EAL.does_directory_exist(d):
            EAL.make_directory(d)

    master = ensure_master(mat_dir)
    report = []
    for r in m["rocks"]:
        name = r["name"]
        row = {"name": name, "ok": False}
        try:
            textures = {}
            for kind, info in r["textures"].items():
                tname = os.path.splitext(os.path.basename(info["file"]))[0]
                import_file(os.path.join(root, info["file"]), tex_dir, tname)
                textures[kind] = setup_texture(f"{tex_dir}/{tname}", kind, m["flip_green_in_unreal"])

            import_file(os.path.join(root, r["fbx"]["file"]), mesh_dir, name, fbx_options())
            sm = unreal.load_asset(f"{mesh_dir}/{name}")
            mi = ensure_instance(mat_dir, f"MI_{name}", master, textures)
            sm.set_material(0, mi)

            if r.get("collision") == "simple":
                unreal.EditorStaticMeshLibrary.remove_collisions(sm)
                unreal.EditorStaticMeshLibrary.add_simple_collisions(
                    sm, unreal.ScriptingCollisionShapeType.NDOP26)
            EAL.save_loaded_asset(sm)

            # контроль масштаба: размеры в Unreal (см) против манифеста (м)
            box = sm.get_bounding_box()
            got = [box.max.x - box.min.x, box.max.y - box.min.y, box.max.z - box.min.z]
            want = [v * 100.0 for v in r["size_m"]]
            # оси Blender/Unreal переставлены (Y инвертируется, но размеры по осям совпадают)
            err = max(abs(g - w) / max(w, 1e-3) for g, w in zip(got, want))
            row.update(ok=err < 0.03, size_cm=[round(g, 1) for g in got],
                       expected_cm=[round(w, 1) for w in want], max_rel_error=round(err, 4))
            if err >= 0.03:
                log(f"{name}: размеры не совпали с манифестом {got} vs {want}", warn=True)
            else:
                log(f"{name}: OK {row['size_cm']} см")
        except Exception as e:
            row["error"] = str(e)
            log(f"{name}: ОШИБКА {e}", warn=True)
        report.append(row)

    out = os.path.join(root, "import_report.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump({"manifest": manifest_path, "results": report}, f, indent=2, ensure_ascii=False)
    log(f"готово: {sum(r['ok'] for r in report)}/{len(report)} без замечаний; отчёт {out}")


main()
