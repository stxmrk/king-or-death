"""FBX export + manifest."""
import datetime
import json
import shutil
from pathlib import Path

import bpy

from . import checks, rockgen

MANIFEST_NAME = "rocks_manifest.json"


def export_fbx(obj, path):
    """Экспорт одного объекта с pivot в начале координат (иначе Unreal сместит вершины)."""
    loc = obj.location.copy()
    obj.location = (0.0, 0.0, 0.0)
    vl = bpy.context.view_layer
    for o in vl.objects:
        try:
            o.select_set(False)
        except Exception:
            pass
    obj.select_set(True)
    vl.objects.active = obj
    try:
        bpy.ops.export_scene.fbx(
            filepath=str(path),
            use_selection=True,
            object_types={"MESH"},
            use_mesh_modifiers=True,
            # FACE пишет smoothing groups: убирает предупреждение Unreal про их отсутствие
            mesh_smooth_type="FACE",
            use_tspace=True,
            add_leaf_bones=False,
            bake_anim=False,
            path_mode="STRIP",
        )
    finally:
        obj.location = loc


def rock_entry(low, bake_result, fbx_path, root):
    mesh = low.data
    textures = {}
    for key, p in bake_result["paths"].items():
        textures[key] = {
            "file": str(Path(p).relative_to(root)).replace("\\", "/"),
            "sha256": checks.sha256_file(p),
        }
    return {
        "name": low.name,
        "fbx": {
            "file": str(Path(fbx_path).relative_to(root)).replace("\\", "/"),
            "sha256": checks.sha256_file(fbx_path),
        },
        "textures": textures,
        "triangles": rockgen.count_tris(mesh),
        "size_m": [round(d, 4) for d in low.dimensions],
        "seed": low.get("gs_seed"),
        "size_class": low.get("gs_size_class"),
        "shape": low.get("gs_shape"),
        "collision": low.get("gs_collision", "none"),
        "bake_reports": bake_result["reports"],
        "license": "original_generated",
        "source": "GREENSHIFT Rock Forge",
    }


def write_manifest(root, entries, ue_path, flip_green, addon_version):
    data = {
        "schema": 1,
        "generated_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds"),
        "blender": bpy.app.version_string,
        "addon_version": addon_version,
        "ue_destination": ue_path,
        "normal_map_convention": "OpenGL",
        "flip_green_in_unreal": bool(flip_green),
        "rocks": entries,
    }
    path = Path(root) / MANIFEST_NAME
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")
    return path


def copy_unreal_script(root):
    src = Path(__file__).parent / "unreal" / "import_rocks.py"
    dst = Path(root) / "import_rocks.py"
    shutil.copyfile(src, dst)
    return dst
