import bpy, sys, re, math
from mathutils import Vector, Matrix
exec(open(r"F:/unity/My project/Docs/Blender/scripts/ps1_lowpoly.py").read())
a = sys.argv[sys.argv.index("--")+1:]
src, out = a[0], a[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
# (regex, ratio, min tris, planar deg)
RULES = [(r"_Body$", 0.30, 1200, 4.0), (r"Glass", 0.5, 40, 6.0), (r"Wheel", 0.07, 110, 8.0),
         (r"Rack|Platform|Sponson", 0.35, 120, 6.0), (r".", 0.35, 100, 5.0)]
tot0 = tot1 = 0
import bmesh
def mat_idx(o, key):
    for i, sl in enumerate(o.material_slots):
        if sl.material and key in sl.material.name: return i
    return 0
def rebuild_wheel(o, seg=14):
    me = o.data
    xs = [v.co.x for v in me.vertices]; r = max(max(v.co.y for v in me.vertices), max(v.co.z for v in me.vertices))
    x0, x1 = min(xs), max(xs)
    ri = mat_idx(o, "Body_"); ti = mat_idx(o, "T_Tire"); ci = mat_idx(o, "Chrome"); bi = mat_idx(o, "BlackPaint")
    sx = [v.co.x for v in me.vertices if any(me.polygons[p].material_index in (ri, ci) for p in [])]
    # outer side: where the rim/chrome faces sit
    rim_x = [sum(me.vertices[i].co.x for i in p.vertices) / len(p.vertices) for p in me.polygons if p.material_index in (ri, ci)]
    outer = 1 if (sum(rim_x) / max(1, len(rim_x))) > (x0 + x1) / 2 else -1
    tw = (x1 - x0)
    # tire body spans x0..x1 minus the rim protrusion
    pr = 0.05
    xa, xb = (x0, x1 - pr) if outer > 0 else (x0 + pr, x1)
    xo = x1 if outer > 0 else x0
    nb = bmesh.new()
    def ring(x, rad, ang0=0.0):
        return [nb.verts.new((x, rad * math.cos(ang0 + 2 * math.pi * k / seg), rad * math.sin(ang0 + 2 * math.pi * k / seg))) for k in range(seg)]
    prof = [(xa, r * 0.72), (xa + tw * 0.1, r), (xb - tw * 0.1, r), (xb, r * 0.72), (xb, r * 0.62)]
    rings = [ring(x, rad) for x, rad in prof]
    def bridge(A, B, mi, flip=False):
        for k in range(seg):
            q = [A[k], A[(k + 1) % seg], B[(k + 1) % seg], B[k]]
            if flip: q.reverse()
            f = nb.faces.new(q); f.material_index = mi
    for i in range(len(rings) - 1): bridge(rings[i], rings[i + 1], ti, flip=outer < 0)
    inner = [nb.verts.new((xa, 0, 0))]
    cap = ring(xa, r * 0.62)
    for i in range(seg):
        f = nb.faces.new([inner[0], cap[i], cap[(i + 1) % seg]] if outer > 0 else [inner[0], cap[(i + 1) % seg], cap[i]]); f.material_index = ti
    # rim disc on the outer face
    rr = r * 0.62
    rimA = ring(xb, rr); rimB = ring(xo, rr * 0.9); hub = ring(xo, rr * 0.3); c = nb.verts.new((xo + 0.02 * outer, 0, 0))
    for k in range(seg):
        for (A, B, mi) in ((rimA, rimB, ri), (rimB, hub, ri)):
            q = [A[k], A[(k + 1) % seg], B[(k + 1) % seg], B[k]]
            if outer < 0: q.reverse()
            f = nb.faces.new(q); f.material_index = mi
        t = [hub[k], hub[(k + 1) % seg], c]
        if outer < 0: t.reverse()
        f = nb.faces.new(t); f.material_index = ci
    bmesh.ops.recalc_face_normals(nb, faces=nb.faces)
    me.clear_geometry(); nb.to_mesh(me); nb.free()
    for p in me.polygons: p.use_smooth = False
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    if "Wheel" in o.name:
        b = tris(o); rebuild_wheel(o); c = tris(o); tot0 += b; tot1 += c; print("TRK", o.name, b, "->", c); continue
    for rx, r, mn, pl in RULES:
        if re.search(rx, o.name):
            b, c = lowpoly_obj(o, r, mn, pl); tot0 += b; tot1 += c
            print("TRK", o.name, b, "->", c); break
print("TRK TOTAL", tot0, "->", tot1)
root = next(o for o in bpy.data.objects if o.type == 'EMPTY' and o.parent is None)
kids = [o for o in bpy.data.objects if o is not root]
worlds = {o: o.matrix_world.copy() for o in kids}
for o in kids:
    o.parent = None
    if o.type == 'MESH':
        o.data.transform(Matrix(worlds[o].to_3x3()).to_4x4()); o.matrix_world = Matrix.Translation(worlds[o].translation)
    else: o.matrix_world = Matrix.Translation(worlds[o].translation)
rn = root.name; root.name = rn + "_old"; bpy.data.objects.remove(root)
root = bpy.data.objects.new(rn, None); bpy.context.scene.collection.objects.link(root)
for o in kids:
    o.parent = root; o.matrix_parent_inverse = root.matrix_world.inverted()
bpy.context.view_layer.update()
export_fbx(list(bpy.data.objects), out, False)
