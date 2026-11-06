# Ants low-poly v2: decimate the ORIGINAL meshes (skin weights kept) instead of rebuilding them from primitives.
import bpy, bmesh, sys, math, re
from mathutils import Vector, Matrix
_s = open(r"F:/unity/My project/Docs/Blender/scripts/ps1_lowpoly_ants.py").read()
exec(_s[:_s.index("# ---------------- rig file")])   # args, LV, load_rig, attach_animated_empties, export, tris(me)
exec(open(r"F:/unity/My project/Docs/Blender/scripts/ps1_lowpoly.py").read())
def T(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
RATIO = {0: (0.30, 700), 1: (0.5, 400), 2: (1.0, 0)}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=RIG)
arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    m = re.search(r"_LOD(\d)$", o.name)
    if m and not o.name.startswith("Shield_Disc"):
        r, mn = RATIO[int(m.group(1))]
        if r < 1: print("LOW", o.name, lowpoly_obj(o, r, mn, 0.0))
        else:
            for p in o.data.polygons: p.use_smooth = False
    else:
        t = T(o)
        if t > 300: print("LOW", o.name, lowpoly_obj(o, 0.5, 300, 0.0))
if arm:
    bpy.context.view_layer.update()
    for o in [o for o in bpy.data.objects if o.type == 'MESH' and o.parent == arm]:
        w = o.matrix_world.copy()
        o.data.transform(arm.matrix_world.inverted() @ w)
        o.parent = arm; o.matrix_parent_inverse = Matrix.Identity(4); o.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()
    attach_animated_empties(arm)
export(OUT_RIG, list(bpy.context.scene.objects))
if LIMBS != "-":
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=LIMBS)
    added = [o for o in bpy.context.scene.objects if o not in before]
    pieces = [o for o in added if o.type == 'MESH']
    worlds = {o: o.matrix_world.copy() for o in pieces}
    for o in pieces:
        o.parent = None
        lowpoly_obj(o, 0.4, 24, 0.0)
        o.data.transform(Matrix(worlds[o].to_3x3()).to_4x4())
        o.matrix_world = Matrix.Translation(worlds[o].translation)
    old_root = next((o for o in added if o.type == 'EMPTY' and not o.parent), None)
    root_name = old_root.name if old_root else "Limbs"
    if old_root: old_root.name = root_name + "_old"
    root = bpy.data.objects.new(root_name, None); bpy.context.scene.collection.objects.link(root)
    for o in pieces:
        mw = o.matrix_world.copy(); o.parent = root; o.matrix_parent_inverse = root.matrix_world.inverted(); o.matrix_world = mw
    if old_root: bpy.data.objects.remove(old_root)
    export(OUT_LIMBS, [root] + pieces)
    print("LIMBS", len(pieces))
