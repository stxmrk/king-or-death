"""Blender: make a generated model game-ready for Unity (run by tools/model_gen.py).

    blender -b --python tools/blender_fbx.py -- in.glb out.fbx [--tris 5000] [--tex 1024]

Joins the meshes, bakes every transform into the vertices, stands the model on the floor centred on the origin,
decimates to ~tris triangles (UVs and textures survive), shrinks textures to tex px and writes an FBX with the
base colour texture beside it (model_gen.py turns it into <name>.jpg). Facing is left as generated; the Unity prefab turns the model (see Editor/LevelForge.cs).
"""
import sys

import bpy
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, dst = argv[0], argv[1]
opts = {"--tris": 5000, "--tex": 1024}
for i, a in enumerate(argv):
    if a in opts:
        opts[a] = int(argv[i + 1])

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in [o for o in bpy.context.scene.objects if o.type != "MESH"]:
    bpy.data.objects.remove(o)
if len(meshes) > 1:
    bpy.ops.object.join()
mesh = bpy.context.view_layer.objects.active
mesh.name = bpy.path.display_name_from_filepath(dst)

pts = [v.co for v in mesh.data.vertices]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
mesh.data.transform(Matrix.Translation(Vector((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z))))

total = sum(len(p.vertices) - 2 for p in mesh.data.polygons)
ratio = min(1.0, opts["--tris"] / max(total, 1))
if ratio < 1.0:
    mod = mesh.modifiers.new("decimate", "DECIMATE")
    mod.ratio = ratio
    bpy.ops.object.modifier_apply(modifier=mod.name)
after = sum(len(p.vertices) - 2 for p in mesh.data.polygons)

# the base colour texture is written next to the FBX as <name>.png (Unity builds the material from it,
# see Editor/LevelForge.cs); FBX embedding does not survive the trip
albedo = None
for mat in mesh.data.materials:
    for node in (mat.node_tree.nodes if mat and mat.use_nodes else []):
        if node.type == "BSDF_PRINCIPLED" and node.inputs["Base Color"].is_linked:
            src_node = node.inputs["Base Color"].links[0].from_node
            if src_node.type == "TEX_IMAGE" and src_node.image:
                albedo = src_node.image
if albedo is None and bpy.data.images:
    albedo = max(bpy.data.images, key=lambda i: i.size[0] * i.size[1])
if albedo is not None:
    w, h = albedo.size
    if max(w, h) > opts["--tex"]:
        k = opts["--tex"] / max(w, h)
        albedo.scale(max(1, int(w * k)), max(1, int(h * k)))
    albedo.filepath_raw = dst[:-4] + ".png"
    albedo.file_format = "PNG"
    albedo.save()

bpy.ops.export_scene.fbx(filepath=dst, use_selection=False, apply_scale_options="FBX_SCALE_ALL",
                         axis_forward="-Z", axis_up="Y", path_mode="STRIP", mesh_smooth_type="FACE",
                         add_leaf_bones=False)
size = hi - lo
print(f"MODEL {dst} tris {total} -> {after}, size {size.x:.2f} x {size.y:.2f} x {size.z:.2f}")
