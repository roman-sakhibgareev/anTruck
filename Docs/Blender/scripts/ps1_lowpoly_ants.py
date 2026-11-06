# Generalized rigid-segment low-poly ant builder.
# usage: blender -b -P lowant2.py -- <rig.fbx> <limbs.fbx or -> <out_rig.fbx> <out_limbs.fbx> [preview.png]
import bpy, bmesh, sys, math, re
from mathutils import Vector, Matrix

args = sys.argv[sys.argv.index("--") + 1:]
RIG, LIMBS, OUT_RIG, OUT_LIMBS = args[0], args[1], args[2], args[3]
PREV = args[4] if len(args) > 4 else None
LIMBISH = ("Leg_", "Antenna_", "Mandible_", "Extra_Leg", "Extra_Claw")
LV = {0: dict(sides=5, seg=(8, 5), taper=0.55, ext=(6, 4)),
      1: dict(sides=4, seg=(6, 4), taper=0.55, ext=(5, 3)),
      2: dict(sides=3, seg=(5, 3), taper=0.6, ext=None)}


def load_rig():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=RIG)
    arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    body = {}
    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        m = re.search(r"_LOD(\d)$", o.name)
        if m and not o.name.startswith("Shield_Disc"):
            body[int(m.group(1))] = o
    return arm, body


def analyse(arm, src):
    """Per-bone vertex clusters (world space) and (bone, material) -> faces, from the original LOD0 mesh."""
    me0 = src.data
    Wm = src.matrix_world
    vb = []
    for v in me0.vertices:
        best = None
        for g in v.groups:
            if best is None or g.weight > best.weight:
                best = g
        vb.append(src.vertex_groups[best.group].name if best is not None and best.weight > .35 else None)
    clusters = {b.name: [] for b in arm.data.bones}
    for v, bn in zip(me0.vertices, vb):
        if bn:
            clusters[bn].append(Wm @ v.co)
    facesets = {}
    mat_count = {}
    for p in me0.polygons:
        cnt = {}
        for vi in p.vertices:
            if vb[vi]:
                cnt[vb[vi]] = cnt.get(vb[vi], 0) + 1
        if not cnt:
            continue
        bn = max(cnt, key=cnt.get)
        facesets.setdefault((bn, p.material_index), []).append(p)
        d = mat_count.setdefault(bn, {})
        d[p.material_index] = d.get(p.material_index, 0) + p.area
    comp_pts = {}
    for (bn, mi), faces in facesets.items():
        lst = []
        for comp in sorted(components(faces), key=len, reverse=True)[:6]:
            if len(comp) >= 6:
                lst.append([Wm @ me0.vertices[vi].co for p in comp for vi in p.vertices])
        comp_pts[(bn, mi)] = lst
    return clusters, comp_pts, mat_count


def frame(arm, b):
    MW = arm.matrix_world
    h, t = MW @ b.head_local, MW @ b.tail_local
    y = (t - h).normalized()
    x = Vector((1, 0, 0))
    x = (x - y * x.dot(y)).normalized() if abs(y.x) < 0.95 else Vector((0, 0, 1))
    z = x.cross(y).normalized()
    return h, t, x, y, z


def prism(bm, h, t, x, z, r0, r1, n, mat):
    a0, a1 = [], []
    for i in range(n):
        ang = 2 * math.pi * i / n
        d = x * math.cos(ang) + z * math.sin(ang)
        a0.append(bm.verts.new(h + d * r0))
        a1.append(bm.verts.new(t + d * r1))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((a0[i], a0[j], a1[j], a1[i])).material_index = mat
    bm.faces.new(a1[::-1]).material_index = mat
    return a0 + a1


def ellipsoid(bm, c, x, y, z, rx, ry, rz, seg, mat):
    vs = bmesh.ops.create_uvsphere(bm, u_segments=seg[0], v_segments=seg[1], radius=1.0)["verts"]
    M = Matrix(((x.x * rx, y.x * ry, z.x * rz), (x.y * rx, y.y * ry, z.y * rz), (x.z * rx, y.z * ry, z.z * rz))).to_4x4()
    M.translation = c
    bmesh.ops.transform(bm, matrix=M, verts=vs)
    for f in {f for v in vs for f in v.link_faces}:
        f.material_index = mat
    return vs


def bbox_in(pts, h, x, y, z):
    xs = [(p - h).dot(x) for p in pts]
    ys = [(p - h).dot(y) for p in pts]
    zs = [(p - h).dot(z) for p in pts]
    lo = Vector((min(xs), min(ys), min(zs)))
    hi = Vector((max(xs), max(ys), max(zs)))
    return (lo + hi) / 2, (hi - lo) / 2


def components(faces):
    parent = {}

    def find(i):
        while parent.setdefault(i, i) != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for p in faces:
        r = find(p.vertices[0])
        for vi in p.vertices[1:]:
            parent[find(vi)] = r
    comps = {}
    for p in faces:
        comps.setdefault(find(p.vertices[0]), []).append(p)
    return list(comps.values())


def build(arm, data, level, only=None):
    clusters, comp_pts, mat_count = data
    P = LV[level]
    bm = bmesh.new()
    groups = {}
    for b in arm.data.bones:
        n = b.name
        if only is not None and n not in only:
            continue
        pts = clusters[n]
        h, t, x, y, z = frame(arm, b)
        limb = n.startswith(LIMBISH)
        if not pts and not limb:
            continue
        mc = mat_count.get(n, {})
        mainmat = max(mc, key=mc.get) if mc else 0
        if limb:
            if level == 2 and ("Tarsus" in n or n.startswith("Antenna_")):
                continue
            if pts:
                rs = [((p - h) - y * (p - h).dot(y)).length for p in pts]
                r = max(0.02, sum(rs) / len(rs) * 1.3)
            else:
                r = 0.04
            groups.setdefault(n, []).extend(prism(bm, h, t, x, z, r, r * P["taper"], P["sides"], mainmat))
        else:
            mid, half = bbox_in(pts, h, x, y, z)
            c = h + x * mid.x + y * mid.y + z * mid.z
            hx, hy, hz = max(half.x, .03), max(half.y, .03), max(half.z, .03)
            mainvol = hx * hy * hz
            groups.setdefault(n, []).extend(ellipsoid(bm, c, x, y, z, hx, hy, hz, P["seg"], mainmat))
            if P["ext"]:
                for (bn, mi), plist in comp_pts.items():
                    if bn != n or mi == mainmat:
                        continue
                    for cp in plist:
                        cm, ch = bbox_in(cp, h, x, y, z)
                        big = sum(1 for cv, mv in ((ch.x, hx), (ch.y, hy), (ch.z, hz)) if cv > 0.7 * mv)
                        if ch.x * ch.y * ch.z > 0.2 * mainvol or big >= 2:
                            continue
                        cc = h + x * cm.x + y * cm.y + z * cm.z
                        groups[n] += ellipsoid(bm, cc, x, y, z, max(ch.x, .015), max(ch.y, .015), max(ch.z, .015), P["ext"], mi)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, groups


def tris(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)


def attach_animated_empties(arm):
    """Animated socket empties (shield Perch / Disc_*): FBX can export one take per clip only for the armature, so attach each empty
    to the bone it follows best (smallest spread of its position in bone space over sample frames) and drop its own animation."""
    sc = bpy.context.scene
    empties = [o for o in bpy.data.objects if o.type == 'EMPTY' and o.animation_data and o.animation_data.action]
    if not empties:
        return
    names = []
    for act in bpy.data.actions:
        if act.name.startswith(arm.name + "|"):
            names.append(act.name.split('|')[-1])
    names = names[:8]
    samples = {e: {b.name: [] for b in arm.data.bones} for e in empties}
    for pl in names:
        arm.animation_data.action = bpy.data.actions.get(arm.name + "|" + pl)
        for e in empties:
            e.animation_data.action = bpy.data.actions.get(e.name + "|" + pl)
        for f in (1, 6, 12, 18, 24):
            sc.frame_set(f)
            for e in empties:
                for b in arm.data.bones:
                    pb = arm.pose.bones[b.name]
                    m = arm.matrix_world @ pb.matrix
                    samples[e][b.name].append(m.inverted() @ e.matrix_world.translation)
    sc.frame_set(1)
    arm.animation_data.action = bpy.data.actions.get(arm.name + "|Idle") or arm.animation_data.action
    for e in empties:
        e.animation_data.action = bpy.data.actions.get(e.name + "|Idle")
    sc.frame_set(1)
    rest_world = {e: e.matrix_world.copy() for e in empties}
    for e in empties:
        best, bv = None, 1e9
        for bn, pts in samples[e].items():
            if len(pts) < 2:
                continue
            c = sum(pts, Vector()) / len(pts)
            v = sum((p - c).length_squared for p in pts) / len(pts)
            if v < bv:
                best, bv = bn, v
        print("SOCKET", e.name, "->", best, "spread", round(bv, 5))
        for act in [a for a in bpy.data.actions if a.name.startswith(e.name + "|")]:
            bpy.data.actions.remove(act)
        e.animation_data_clear()
        e.parent = arm
        e.parent_type = 'BONE'
        e.parent_bone = best
        e.matrix_world = rest_world[e]


def export(path, objs):
    """Project settings (Docs/Blender/scripts/ps1_lowpoly.py export_fbx): Y-up/-Z, FBX_SCALE_ALL, baked space transform;
    actions go out as NLA strips with plain names so the take names stay 'Idle', 'Walk'... like the original FBX."""
    has_anim = bool(bpy.data.actions)
    if has_anim:
        bpy.context.scene.frame_set(1)
        rest = {o: (o.location.copy(), o.rotation_euler.copy(), o.scale.copy()) for o in bpy.data.objects}
        owners = {}
        for act in bpy.data.actions:
            owners.setdefault(act.name.split('|')[0], []).append(act)
        for ob in bpy.data.objects:
            acts = owners.get(ob.name)
            if not acts:
                continue
            ad = ob.animation_data_create()
            ad.action = None
            for t in list(ad.nla_tracks):
                ad.nla_tracks.remove(t)
            for act in acts:
                plain = act.name.split('|')[-1]
                tr = ad.nla_tracks.new()
                tr.name = plain
                st = tr.strips.new(plain, int(act.frame_range[0]), act)
                st.name = plain
        for o, (l, r, sc_) in rest.items():
            o.location, o.rotation_euler, o.scale = l, r, sc_
    vl = bpy.context.view_layer
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    vl.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             mesh_smooth_type='FACE', add_leaf_bones=False, use_armature_deform_only=True,
                             bake_anim=has_anim, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True,
                             bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
                             bake_anim_step=1.0, bake_anim_simplify_factor=0.0)


# ---------------- rig file ----------------
arm, body = load_rig()
src = body[0]
slots = [s.material for s in src.material_slots]
bone_names = [b.name for b in arm.data.bones]
data = analyse(arm, src)
name_of = {lv: o.name for lv, o in body.items()}
for o in list(body.values()):
    bpy.data.objects.remove(o)
new_objs = []
for level in (0, 1, 2):
    bm, groups = build(arm, data, level)
    idx = {v.index: bn for bn, vs in groups.items() for v in vs}
    nm = name_of.get(level, "LOD%d" % level)
    me = bpy.data.meshes.new(nm)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = False
    ob = bpy.data.objects.new(nm, me)
    bpy.context.scene.collection.objects.link(ob)
    for m in slots:
        me.materials.append(m)
    ob.parent = arm
    for bn in bone_names:
        ob.vertex_groups.new(name=bn)
    for vi, bn in idx.items():
        ob.vertex_groups[bn].add([vi], 1.0, 'REPLACE')
    md = ob.modifiers.new("Armature", 'ARMATURE')
    md.object = arm
    new_objs.append(ob)
    print("LOW", level, "tris", tris(me))

for o in [o for o in bpy.context.scene.objects if o.type == 'MESH' and o not in new_objs]:
    t = tris(o.data)
    if t > 300:
        d = o.modifiers.new("Dec", 'DECIMATE')
        d.ratio = min(1.0, 300.0 / t)
        bpy.context.view_layer.objects.active = o
        while o.modifiers[0] != d:
            bpy.ops.object.modifier_move_up(modifier="Dec")
        bpy.ops.object.modifier_apply(modifier="Dec")
        print("DISC", o.name, t, "->", tris(o.data))

if PREV:
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'MATERIAL'
    sc.render.resolution_x = 900
    sc.render.resolution_y = 600
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    ext = max(arm.dimensions)
    MW = arm.matrix_world
    ctr = sum(((MW @ b.head_local) for b in arm.data.bones), Vector()) / len(arm.data.bones)
    cam.location = ctr + Vector((1.1, -1.1, 0.9)) * ext
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    for o in new_objs[1:]:
        o.hide_render = True
    sc.render.filepath = PREV
    bpy.ops.render.render(write_still=True)
    for o in new_objs[1:]:
        o.hide_render = False

attach_animated_empties(arm)
export(OUT_RIG, list(bpy.context.scene.objects))
print("TAKEPREFIX", arm.name)

# ---------------- limbs file ----------------
if LIMBS != "-":
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=LIMBS)
    added = [o for o in bpy.context.scene.objects if o not in before]
    pieces = [o for o in added if o.type == 'MESH' and "_Limb_" in o.name]
    ok = 0
    locs = {}
    for o in pieces:
        grp = o.name.split("_Limb_")[1]
        only = {n for n in bone_names if n == grp or n.startswith(grp + "_")}
        if not only:
            print("NOGROUP", o.name)
            continue
        bm, groups = build(arm, data, 0, only)
        if not bm.verts:
            print("EMPTY", o.name)
            bm.free()
            continue
        oldc = sum((o.matrix_world @ v.co for v in o.data.vertices), Vector()) / len(o.data.vertices)
        newc = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
        print("ALIGN", o.name, round((newc - oldc).length, 3), "size", round(max(o.dimensions), 2))
        locs[o] = o.matrix_world.translation.copy()
        bm.transform(Matrix.Translation(-locs[o]))   # keep world orientation in the vertices; the piece itself gets no rotation
        me = bpy.data.meshes.new(o.name)
        bm.to_mesh(me)
        bm.free()
        for p in me.polygons:
            p.use_smooth = False
        for m in slots:
            me.materials.append(m)
        o.data = me
        ok += 1
    print("LIMBS rebuilt", ok, "of", len(pieces))
    # root empty with identity transform (the game reads each piece's LOCAL position under it); pieces keep their world place
    old_root = next((o for o in added if o.type == 'EMPTY' and not o.parent), None)
    root_name = old_root.name if old_root else "Limbs"
    mats = {o: Matrix.Translation(locs[o]) for o in pieces if o in locs}
    pieces = [o for o in pieces if o in locs]
    if old_root:
        old_root.name = root_name + "_old"
    root = bpy.data.objects.new(root_name, None)
    bpy.context.scene.collection.objects.link(root)
    for o in pieces:
        o.parent = None
        o.matrix_world = mats[o]
        o.parent = root
        o.matrix_parent_inverse = root.matrix_world.inverted()
    if old_root:
        bpy.data.objects.remove(old_root)
    export(OUT_LIMBS, [root] + pieces)
