import bpy, bmesh, sys, re, math, random
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
exec(open(r"F:/unity/My project/Docs/Blender/scripts/ps1_lowpoly.py").read())
a = sys.argv[sys.argv.index("--")+1:]
src, out = a[0], a[1]
random.seed(11)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
holes = [o.matrix_world.translation.copy() for o in bpy.data.objects if o.type == 'EMPTY' and re.search(r"_Hole_\d+$", o.name)]

def height_dome(o, ang_n, ring_n):
    me = o.data
    names = [s.material.name if s.material else "" for s in o.material_slots]
    slot = {n: i for i, n in enumerate(names)}
    W = o.matrix_world
    bm0 = bmesh.new(); bm0.from_mesh(me); bm0.transform(W)
    bm0.faces.ensure_lookup_table()
    # body = soil + hole + fresh soil (decor excluded from the height query)
    body_ids = {slot[n] for n in names if any(k in n for k in ("Soil", "Hole"))}
    verts = [v.co.copy() for v in bm0.verts]
    xs = [v.x for v in verts]; ys = [v.y for v in verts]; zs = [v.z for v in verts]
    R = max(max(abs(x) for x in xs), max(abs(y) for y in ys))
    top = max(zs) + 5
    bodyfaces = [f for f in bm0.faces if f.material_index in body_ids]
    tmp = bmesh.new()
    vm = {}
    for f in bodyfaces:
        for v in f.verts:
            if v.index not in vm: vm[v.index] = tmp.verts.new(v.co)
        tmp.faces.new([vm[v.index] for v in f.verts]) if len({v.index for v in f.verts}) == len(f.verts) else None
    tmp.verts.ensure_lookup_table()
    bvh = BVHTree.FromBMesh(tmp)
    def h_at(x, y):
        hs = []
        for dx, dy in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
            hit = bvh.ray_cast(Vector((x + dx * R * 0.02, y + dy * R * 0.02, top)), Vector((0, 0, -1)))
            if hit[0] is not None: hs.append(hit[0].z)
        if not hs: return None
        hs.sort(); return hs[len(hs) // 2]
    # polar grid: ring 0 = centre, last ring = outer rim at ground
    nb = bmesh.new()
    rings = []
    cs = [h for h in (h_at(R*0.03*math.cos(t), R*0.03*math.sin(t)) for t in (0, 1.57, 3.14, 4.71)) if h is not None]
    centre_h = sum(cs) / len(cs) if cs else max(zs)
    cv = nb.verts.new(Vector((0, 0, centre_h)))
    for ri in range(1, ring_n + 1):
        r = R * (ri / ring_n)
        ring = []
        for ai in range(ang_n):
            th = 2 * math.pi * ai / ang_n + (0.5 * math.pi / ang_n if ri % 2 else 0)
            x, y = r * math.cos(th), r * math.sin(th)
            h = h_at(x, y)
            if h is None: h = 0.0
            ring.append(nb.verts.new(Vector((x, y, max(0.0, h) if ri < ring_n else 0.0))))
        rings.append(ring)
    sm = slot.get("H_Soil", 0)
    for ai in range(ang_n):
        nb.faces.new((cv, rings[0][(ai + 1) % ang_n], rings[0][ai])).material_index = sm
    for ri in range(ring_n - 1):
        A, B = rings[ri], rings[ri + 1]
        for ai in range(ang_n):
            aj = (ai + 1) % ang_n
            nb.faces.new((A[ai], A[aj], B[aj], B[ai])).material_index = sm
    # hole patches, fresh soil
    hole_slot = slot.get("H_Hole", sm); fresh = slot.get("H_SoilFresh", sm)
    rad = max(1.3, R * 0.055)
    for f in nb.faces:
        c = f.calc_center_median()
        if any((c - h).length < rad * 1.7 for h in holes): f.material_index = hole_slot
        elif random.random() < 0.10: f.material_index = fresh
    # stones and a few needles/twigs from the original (whole components)
    decor = [f for f in bm0.faces if f.material_index not in body_ids]
    parent = {}
    def find(v):
        while parent.setdefault(v, v) != v:
            parent[v] = parent[parent[v]]; v = parent[v]
        return v
    for f in decor:
        r_ = find(f.verts[0].index)
        for v in f.verts[1:]: parent[find(v.index)] = r_
    comp = {}
    for f in decor: comp.setdefault(find(f.verts[0].index), []).append(f)
    for k, fs in comp.items():
        mname = names[fs[0].material_index]
        keep = 0.5 if "Stone" in mname else 0.02
        if len(fs) > 30 or random.random() > keep: continue
        m2 = {}
        for f in fs:
            vs = []
            for v in f.verts:
                if v.index not in m2: m2[v.index] = nb.verts.new(v.co)
                vs.append(m2[v.index])
            try: nb.faces.new(vs).material_index = f.material_index
            except ValueError: pass
    bm0.free(); tmp.free()
    bmesh.ops.recalc_face_normals(nb, faces=nb.faces)
    # to object-local space: world = identity-oriented already (verts are Blender world); keep object transform identity
    nme = bpy.data.meshes.new(o.name)
    nb.to_mesh(nme); nb.free()
    for m in o.data.materials: nme.materials.append(m)
    for p in nme.polygons: p.use_smooth = False
    return nme, R

lvl = int(re.search(r"Anthill_L(\d)", src).group(1)) if re.search(r"Anthill_L(\d)", src) else 0
abom = lvl == 0
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    if "Collider" in o.name: continue
    t = tris(o)
    if t <= 300: continue
    before = t
    if abom:
        lowpoly_obj(o, 0.15, 350, 6.0)
        print("HILL", o.name, before, "->", tris(o)); continue
    ang_n = 16 + 2 * lvl; ring_n = 6 + (lvl // 2)
    nme, R = height_dome(o, ang_n, ring_n)
    o.data = nme
    # the mesh now holds Blender-world coordinates: neutralise the object's own transform later (see below)
    o["worldspace"] = True
    print("HILL", o.name, before, "->", tris(o), "R", round(R, 1))

# identity root with world-orientation verts (same trick as the limbs)
root = next(o for o in bpy.data.objects if o.type == 'EMPTY' and o.parent is None)
kids = [o for o in bpy.data.objects if o is not root]
worlds = {o: o.matrix_world.copy() for o in kids}
for o in kids:
    o.parent = None
    if o.type == 'MESH':
        if "worldspace" in o.keys(): o.data.transform(Matrix.Translation(Vector((0, 0, 0))))
        else: o.data.transform(Matrix(worlds[o].to_3x3()).to_4x4())
        o.matrix_world = Matrix.Translation(Vector((0, 0, 0)) if "worldspace" in o.keys() else worlds[o].translation)
    else:
        o.matrix_world = Matrix.Translation(worlds[o].translation)
rn = root.name; root.name = rn + "_old"; bpy.data.objects.remove(root)
root = bpy.data.objects.new(rn, None); bpy.context.scene.collection.objects.link(root)
for o in kids:
    o.parent = root; o.matrix_parent_inverse = root.matrix_world.inverted()
bpy.context.view_layer.update()
export_fbx(list(bpy.data.objects), out, False)
