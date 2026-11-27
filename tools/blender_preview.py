"""Blender: render a contact sheet frame per model to check generated models without Unity.

    blender -b --python tools/blender_preview.py -- out_dir model1.fbx model2.fbx ...

Each model is rendered from the RTS camera angle (55 degrees down) and from the side, with its own textures.
"""
import math
import os
import sys

import bpy
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out, models = argv[0], argv[1:]
os.makedirs(out, exist_ok=True)
for path in models:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    pts = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    center, size = (lo + hi) / 2, max((hi - lo).length, .01)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.light = "STUDIO"
    scene.render.resolution_x = scene.render.resolution_y = 384
    scene.world = bpy.data.worlds.new("w")
    scene.world.color = (.3, .3, .3)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    name = os.path.splitext(os.path.basename(path))[0]
    for view, (pitch, yaw) in {"rts": (55, 0), "side": (12, 90)}.items():
        # look at the centre from pitch degrees above the horizon, yaw around the vertical
        d = Vector((math.sin(math.radians(yaw)) * math.cos(math.radians(pitch)),
                    -math.cos(math.radians(yaw)) * math.cos(math.radians(pitch)),
                    math.sin(math.radians(pitch))))
        cam.location = center + d * size * 1.6
        cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(out, f"{name}_{view}.png")
        bpy.ops.render.render(write_still=True)
    print("PREVIEW", name, tuple(round(v, 2) for v in hi - lo))
