"""Blender: give a generated humanoid model a skeleton and its clips, for free (no paid rigging service).

    blender -b --python tools/blender_rig.py -- in.fbx out.fbx [--kind melee|archer|worker] [--preview dir]

The model is the game FBX from tools/blender_fbx.py (standing on the floor, centred, front toward -Y in Blender).
A simple skeleton is fitted to the mesh by proportions measured from it (hips, chest, head, two-bone arms and
legs), the skin is bound with automatic (bone heat) weights, falling back to distance weights where heat fails,
and the actions are keyed: Idle, Walk, Attack, Death (held on its last frame) and, for workers, Work. The FBX keeps
the mesh and all actions; Unity imports them as Generic clips (Editor/LevelForge.cs). --preview renders a few frames per action for checking.
"""
import math
import os
import sys

import bpy
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, dst = argv[0], argv[1]
kind = argv[argv.index("--kind") + 1] if "--kind" in argv else "melee"
preview = argv[argv.index("--preview") + 1] if "--preview" in argv else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
mesh = next(o for o in bpy.context.scene.objects if o.type == "MESH")
for o in [o for o in bpy.context.scene.objects if o is not mesh]:
    bpy.data.objects.remove(o)
bpy.context.view_layer.objects.active = mesh
mesh.select_set(True)
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
# bone heat needs a connected surface at a sane size: weld the FBX's split vertices (UVs live on loops and
# survive), then work at 10 m tall (heat fails on tiny models); Unity rescales the model anyway
height = max(v.co.z for v in mesh.data.vertices)
mesh.scale = (10 / height,) * 3
bpy.ops.object.transform_apply(scale=True)
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.remove_doubles(threshold=.002)
bpy.ops.object.mode_set(mode="OBJECT")

verts = [v.co.copy() for v in mesh.data.vertices]
H = max(v.z for v in verts)


def band(z0, z1):
    return [v for v in verts if z0 * H <= v.z <= z1 * H]


def mean(vs, default):
    return sum(vs, Vector()) / len(vs) if vs else default


# legs: the two feet clusters near the ground
feet = band(0, .12)
left_foot = mean([v for v in feet if v.x > 0], Vector((.08 * H, 0, 0)))
right_foot = mean([v for v in feet if v.x < 0], Vector((-.08 * H, 0, 0)))
hip_x = max(.05 * H, min(.12 * H, (abs(left_foot.x) + abs(right_foot.x)) / 2))
# torso: the chest band without the arms, which in an A-pose already reach out sideways there
torso = [v for v in band(.6, .74) if abs(v.x) < .22 * H]
half_chest = sorted(abs(v.x) for v in torso)[int(len(torso) * .95)] if torso else .16 * H
shoulder_x = min(.2 * H, max(.1 * H, half_chest * .85))
y0 = mean(band(.45, .75), Vector()).y

J = {
    "hips": Vector((0, y0, .50 * H)), "chest": Vector((0, y0, .70 * H)), "neck": Vector((0, y0, .80 * H)),
    "top": Vector((0, y0, H)),
}
ARM = .33 * H
arm_drop = {}
for side, s in (("L", 1), ("R", -1)):
    shoulder = Vector((s * shoulder_x, y0, .77 * H))
    # the arm points along the mass beside the shoulder (a weapon further out is left out by the distance cap)
    mass = [v - shoulder for v in verts if s * v.x > shoulder_x + .05 * H and .3 * H < v.z < .84 * H and (v - shoulder).length < .42 * H]
    d = mean(mass, Vector((s * .7, 0, -.7))).normalized() if mass else Vector((s * .7, 0, -.7))
    d.y = 0
    d.normalize()
    J["shoulder." + side] = shoulder
    J["hand." + side] = shoulder + d * ARM
    J["elbow." + side] = shoulder + d * ARM / 2 + Vector((0, .02 * H, 0))
    # how far the arm is spread from hanging straight down; clips bring it down to a relaxed 10 degrees
    arm_drop[side] = max(0, math.degrees(math.atan2(abs(d.x), -d.z)) - 10)
    J["hip." + side] = Vector((s * hip_x, y0, .48 * H))
    foot = left_foot if s > 0 else right_foot
    J["ankle." + side] = Vector((foot.x, y0, .05 * H))
    J["knee." + side] = (J["hip." + side] + J["ankle." + side]) / 2 + Vector((0, -.03 * H, 0))

arm_data = bpy.data.armatures.new("Rig")
rig = bpy.data.objects.new("Rig", arm_data)
bpy.context.scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")


def bone(name, head, tail, parent=None):
    b = arm_data.edit_bones.new(name)
    b.head, b.tail = head, tail
    b.roll = 0
    if parent:
        b.parent = arm_data.edit_bones[parent]
    return b


bone("root", Vector((0, y0, 0)), Vector((0, y0, .12 * H)))
bone("hips", Vector((0, y0, .42 * H)), J["hips"], "root")
bone("spine", J["hips"], J["chest"], "hips")
bone("chest", J["chest"], J["neck"], "spine")
bone("head", J["neck"], J["top"], "chest")
for side in ("L", "R"):
    bone("upper_arm." + side, J["shoulder." + side], J["elbow." + side], "chest")
    bone("forearm." + side, J["elbow." + side], J["hand." + side], "upper_arm." + side)
    bone("thigh." + side, J["hip." + side], J["knee." + side], "hips")
    bone("shin." + side, J["knee." + side], J["ankle." + side], "thigh." + side)
bpy.ops.object.mode_set(mode="OBJECT")
# the hips bone must not deform the legs' upper parts away from the thighs: it only carries the pelvis
for b in arm_data.bones:
    b.use_deform = b.name != "root"

def select(active, *others):
    bpy.ops.object.select_all(action="DESELECT")
    for o in others + (active,):
        o.select_set(True)
    bpy.context.view_layer.objects.active = active


# Generated meshes are not watertight, which defeats bone heat: weigh a voxel-remeshed shell of the model
# instead and copy its weights onto the real mesh. The finest shell heat can solve wins: finer keeps a weapon
# hanging by the leg apart from the thigh, but too fine splits off pieces with no bone inside and heat gives up.
def shell(voxel):
    proxy = mesh.copy()
    proxy.data = mesh.data.copy()
    bpy.context.scene.collection.objects.link(proxy)
    remesh = proxy.modifiers.new("shell", "REMESH")
    remesh.mode = "VOXEL"
    remesh.voxel_size = voxel * H / 10
    select(proxy)
    bpy.ops.object.modifier_apply(modifier=remesh.name)
    select(rig, proxy)
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    names = {g.index for g in proxy.vertex_groups}
    empty = sum(1 for v in proxy.data.vertices if sum(g.weight for g in v.groups if g.group in names) < 1e-3)
    return proxy, empty / max(1, len(proxy.data.vertices))


proxy, best = None, 2.0
for voxel in (.06, .09, .13, .18, .25, .35):
    candidate, empty = shell(voxel)
    print(f"SHELL voxel {voxel} unweighted {empty:.0%}")
    if empty < best:
        if proxy:
            bpy.data.objects.remove(proxy)
        proxy, best = candidate, empty
    else:
        bpy.data.objects.remove(candidate)
    if best < .02:
        break
# the best shell is kept even if heat missed parts of it: distance weights below fill the gaps
for name in [b.name for b in arm_data.bones if b.use_deform]:
    if not mesh.vertex_groups.get(name):
        mesh.vertex_groups.new(name=name)
transfer = mesh.modifiers.new("weights", "DATA_TRANSFER")
transfer.object = proxy
transfer.use_vert_data = True
transfer.data_types_verts = {"VGROUP_WEIGHTS"}
transfer.vert_mapping = "POLYINTERP_NEAREST"
transfer.layers_vgroup_select_src = "ALL"
transfer.layers_vgroup_select_dst = "NAME"
select(mesh)
bpy.ops.object.modifier_apply(modifier=transfer.name)
bpy.data.objects.remove(proxy)
# crisp limbs: at most two bones per vertex, no faint pulls from far bones
bpy.ops.object.vertex_group_clean(group_select_mode="ALL", limit=.2)
bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=2)
bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
select(rig, mesh)
bpy.ops.object.parent_set(type="ARMATURE")

# where bone heat left vertices without weights, weigh them by distance to the nearest bones
groups = {g.index: g.name for g in mesh.vertex_groups}
bones = [(b.name, b.head_local, b.tail_local) for b in arm_data.bones if b.use_deform]


def segment_distance(p, a, b):
    ab = b - a
    t = max(0, min(1, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
    return (p - (a + ab * t)).length


unweighted = [v for v in mesh.data.vertices if sum(g.weight for g in v.groups if g.group in groups) < 1e-3]
for v in unweighted:
    near = sorted(((segment_distance(v.co, a, b), n) for n, a, b in bones))[:2]
    w = [1 / max(d, 1e-3) ** 3 for d, _ in near]
    for (d, n), wi in zip(near, w):
        group = mesh.vertex_groups.get(n) or mesh.vertex_groups.new(name=n)
        group.add([v.index], wi / sum(w), "REPLACE")
print(f"RIG {os.path.basename(dst)} height {H:.2f} unweighted-by-heat {len(unweighted)}/{len(verts)}")

# ---- actions. Keys give each bone a rotation about the WORLD axes in degrees: x swings forward (negative) or
# back, y spreads or drops the arms sideways, z turns about the vertical. They are converted into each bone's own
# frame, so the same numbers work whatever the bone's rest direction. Arms first drop from the A-pose.
from mathutils import Quaternion

pose = rig.pose.bones
for pb in pose:
    pb.rotation_mode = "QUATERNION"
rig.animation_data_create()


def local(pb, x, y, z):
    rest = pb.bone.matrix_local.to_quaternion()
    world = Quaternion((1, 0, 0), math.radians(x)) @ Quaternion((0, 1, 0), math.radians(y)) @ Quaternion((0, 0, 1), math.radians(z))
    return rest.inverted() @ world @ rest


def act(name, length, keys):
    """keys(frame_fraction) -> {bone: (x, y, z[, twist]) degrees}, plus 'lift': root height as a share of H.
    twist turns a bone about its own length, after the world-axis rotation is worked out."""
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    rig.animation_data.action = action
    for f in range(0, length + 1, 2):
        t = f / length
        k = keys(t)
        for pb in pose:
            x, y, z, *twist = k.get(pb.name, (0, 0, 0))
            if pb.name == "upper_arm.L":
                y += arm_drop["L"]
            elif pb.name == "upper_arm.R":
                y -= arm_drop["R"]
            pb.rotation_quaternion = local(pb, x, y, z) @ Quaternion((0, 1, 0), math.radians(twist[0] if twist else 0))
            pb.keyframe_insert("rotation_quaternion", frame=f + 1)
        # pose location is in the bone's rest frame, where an upright bone's Z points forward: lift along world up
        pose["root"].location = pose["root"].bone.matrix_local.to_quaternion().inverted() @ Vector((0, 0, k.get("lift", 0) * H))
        pose["root"].keyframe_insert("location", frame=f + 1)
    return action


S = lambda t, p=0: math.sin((t + p) * 2 * math.pi)


def idle(t):
    return {"spine": (S(t) * 2, 0, 0), "chest": (S(t) * 1.5, 0, 0), "head": (S(t, .25) * 2, 0, S(t) * 4),
            "upper_arm.L": (S(t) * 3, 0, 0), "upper_arm.R": (-S(t) * 3, 0, 0), "lift": S(t) * .004}


def walk(t):
    swing = 26 * S(t)
    k = {"thigh.L": (swing, 0, 0), "thigh.R": (-swing, 0, 0),
         "shin.L": (-max(0, -S(t, .1)) * 38, 0, 0), "shin.R": (-max(0, S(t, .1)) * 38, 0, 0),
         "upper_arm.L": (-swing * .7, 0, 0), "upper_arm.R": (swing * .7, 0, 0),
         "forearm.L": (-12, 0, 0), "forearm.R": (-12, 0, 0),
         "spine": (4, 0, S(t) * 5), "hips": (0, 0, -S(t) * 4), "lift": abs(S(t)) * .03 - .015}
    if kind == "archer":  # bow held low and steady in the left hand
        k["upper_arm.L"] = (-15 - swing * .2, 0, 0)
    return k


def attack(t):
    # wind up over the first 55%, strike to 75%, recover
    w = min(1, t / .55)
    s = 0 if t < .55 else min(1, (t - .55) / .2)
    r = 0 if t < .75 else (t - .75) / .25
    if kind == "archer":
        # bow arm up and forward, string hand drawn back across the chest, body turned side-on
        draw = min(1, t / .6) * (1 - r)
        return {"upper_arm.L": (-85 * draw, 0, 0), "upper_arm.R": (-80 * draw, 0, 0), "forearm.R": (0, 0, 100 * draw),
                "spine": (0, 0, -22 * draw), "head": (0, 0, 18 * draw)}
    raise_r = -150 * w * (1 - s) + 30 * s * (1 - r)
    return {"upper_arm.R": (raise_r, 0, 0), "forearm.R": (-40 * w * (1 - s), 0, 0),
            "upper_arm.L": (-35 * w * (1 - r), 0, 0),
            "spine": (8 * s * (1 - r), 0, -18 * w * (1 - s) + 20 * s * (1 - r)), "chest": (8 * s * (1 - r), 0, 0),
            "thigh.L": (-12 * w * (1 - r), 0, 0), "thigh.R": (14 * w * (1 - r), 0, 0), "lift": -.025 * s * (1 - r)}


def work(t):
    # both hands raise a tool overhead and bring it down in front: chopping, hammering
    up = max(0, S(t, .25))
    down = 1 - up
    return {"upper_arm.L": (-150 * up - 45 * down, 0, 0), "upper_arm.R": (-150 * up - 45 * down, 0, 0),
            "forearm.L": (-30 * up, 0, 0), "forearm.R": (-30 * up, 0, 0),
            "spine": (25 * down - 6 * up, 0, 0), "chest": (10 * down, 0, 0), "head": (-10 * down, 0, 0),
            "thigh.L": (8, 0, 0), "thigh.R": (-8, 0, 0), "lift": -.02 * down}


TWIST = 90


def death(t):
    # struck: the knees give and the body sways back, then it topples backward about the feet, gathering speed,
    # lands flat with a small rebound and lies still, arms flung out and head rolled aside; the last key holds
    give = min(1, t / .3)
    fall = min(1, max(0, t - .15) / .55) ** 2
    rebound = math.sin(min(1, max(0, t - .7) / .15) * math.pi) * (t > .7)
    bend = give * (1 - fall)
    return {"root": (-90 * fall + 5 * rebound, 0, 0),
            "thigh.L": (-35 * bend, 0, 0), "thigh.R": (-22 * bend, 0, 0),
            "shin.L": (55 * bend, 0, 0), "shin.R": (38 * bend, 0, 0),
            "spine": (-12 * give * (1 - fall), 0, 0), "chest": (-8 * give * (1 - fall), 0, 0),
            "head": (-18 * give * (1 - fall), 0, 30 * fall),
            "upper_arm.L": (-45 * give * (1 - fall), -55 * fall, 0), "upper_arm.R": (-30 * give * (1 - fall), 60 * fall, 0),
            # whatever the hands hold points forward, which is skyward once on the back: turn it flat
            "forearm.L": (-25 * give, 0, 0, TWIST * fall), "forearm.R": (-35 * give, 0, 0, -TWIST * fall),
            "lift": -.07 * bend + .045 * fall}


actions = [act("Idle", 48, idle), act("Walk", 24, walk), act("Attack", 20, attack), act("Death", 32, death)]
if os.environ.get("RIG_TEST"):  # one bone at a time, to check sides and swing directions
    actions = [act("Test", 6, lambda t: {"upper_arm.R": (-90 * (t > .2), 0, 0), "thigh.L": (-45 * (t > .5), 0, 0),
                                         "upper_arm.L": (40 * (t > .8), 0, 0)})]
if kind == "worker":
    actions.append(act("Work", 30, work))
rig.animation_data.action = actions[0]

if preview:
    os.makedirs(preview, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "TEXTURE"
    scene.render.resolution_x = scene.render.resolution_y = 256
    scene.world = bpy.data.worlds.new("w")
    scene.world.color = (.3, .3, .3)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    d = Vector((-1, -.15, .25)).normalized() if os.environ.get("RIG_SIDE") else Vector((-.6, -1, .5)).normalized()
    cam.location = Vector((0, 0, H / 2)) + d * H * 2.6
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    for a in actions:
        rig.animation_data.action = a
        end = int(a.frame_range[1])
        frames = [1 + end * k // 8 for k in range(8)] if os.environ.get("RIG_FRAMES") else [1, end // 4, end // 2, end * 3 // 4]
        for i, f in enumerate(frames):
            scene.frame_set(max(1, f))
            scene.render.filepath = os.path.join(preview, f"{os.path.basename(dst)[:-4]}_{a.name}_{i}.png")
            bpy.ops.render.render(write_still=True)
    rig.animation_data.action = actions[0]

bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(filepath=dst, use_selection=False, object_types={"ARMATURE", "MESH"},
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                         mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=True,
                         bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                         bake_anim_force_startend_keying=True)
print(f"RIGGED {dst} actions {[a.name for a in actions]}")
