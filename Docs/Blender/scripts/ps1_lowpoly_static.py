import bpy, sys, re, math
from mathutils import Vector, Matrix
exec(open(r"F:/unity/My project/Docs/Blender/scripts/ps1_lowpoly.py").read())
a = sys.argv[sys.argv.index("--")+1:]
src, out = a[0], a[1]; RATIO = float(a[2])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
# (regex, ratio, min tris, planar deg)
RULES = [(r".", RATIO, 60, 6.0)]
_OLD = [(r"_Body$", 0.30, 1200, 4.0), (r"Glass", 0.5, 40, 6.0), (r"Wheel", 0.07, 110, 8.0),
         (r"Rack|Platform|Sponson", 0.35, 120, 6.0), (r".", 0.35, 100, 5.0)]
tot0 = tot1 = 0
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    for rx, r, mn, pl in RULES:
        if re.search(rx, o.name):
            b, c = lowpoly_obj(o, r, mn, pl); tot0 += b; tot1 += c
            print("TRK", o.name, b, "->", c); break
print("TRK TOTAL", tot0, "->", tot1)
tops = [o for o in bpy.data.objects if o.parent is None]
root = tops[0] if len(tops) == 1 and tops[0].type == 'EMPTY' else None
if root is None:
    for o in bpy.data.objects:
        w = o.matrix_world.copy(); sc_ = w.to_scale()
        if o.type == 'MESH':
            o.data.transform(Matrix(w.to_3x3()).to_4x4()); o.matrix_world = Matrix.Translation(w.translation)
        else:
            o.rotation_euler = (math.radians(90), 0, 0) if 'Hangar_Light' in o.name else (0, 0, 0); o.scale = (sc_.x, sc_.z, sc_.y); o.location = w.translation
    bpy.context.view_layer.update()
    export_fbx(list(bpy.data.objects), out, False); raise SystemExit
kids = [o for o in bpy.data.objects if o is not root]
worlds = {o: o.matrix_world.copy() for o in kids}
for o in kids:
    o.parent = None
    if o.type == 'MESH':
        o.data.transform(Matrix(worlds[o].to_3x3()).to_4x4()); o.matrix_world = Matrix.Translation(worlds[o].translation)
    else:
        sc_ = worlds[o].to_scale()
        o.matrix_world = Matrix.Translation(worlds[o].translation) @ Matrix.Diagonal((sc_.x, sc_.z, sc_.y, 1.0)) if max(abs(sc_.x-1), abs(sc_.y-1), abs(sc_.z-1)) > 1e-4 else Matrix.Translation(worlds[o].translation)
rn = root.name; root.name = rn + "_old"; bpy.data.objects.remove(root)
root = bpy.data.objects.new(rn, None); bpy.context.scene.collection.objects.link(root)
for o in kids:
    o.parent = root; o.matrix_parent_inverse = root.matrix_world.inverted()
bpy.context.view_layer.update()
export_fbx(list(bpy.data.objects), out, False)
