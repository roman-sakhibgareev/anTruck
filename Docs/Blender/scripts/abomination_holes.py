"""Replaces the giant maw tubes of H05_Abomination_A/B/C with small round rimmed holes (H01-H04 look).

Run inside Blender after importing the three FBX files (exec(open(path).read())):
  1. strip(k): deletes every island that has ABx_Maw faces (the tube) or is a pure Flesh strip on the
     ground (the 'tongue' in front of each tube) from Intact, LOD1, LOD2 and Damaged.
  2. holes(k): raycasts the dome at each HoleIn, builds a crater hole (dirt/flesh rim, funnel into a dark
     pit) in every state mesh (Damaged: every second one is a closed bump) and moves the Hole/HoleIn markers
     onto it. Spawn/Ground markers are untouched (ants walk down the slope).
  3. export(k): writes Assets/Models/Ants/H05_Abomination_<k>.fbx with the same settings as hills_l5_l9.py.
"""
import bpy, bmesh, math, random
from mathutils import Vector

OUT = r"F:/unity/My project/Assets/Models/Ants/"
STATES = ("Intact", "Intact_LOD1", "Intact_LOD2", "Damaged")
SIDES = {"Intact": 10, "Intact_LOD1": 8, "Intact_LOD2": 6, "Damaged": 10}
WI = 4.5          # hole radius (m)
TAU = math.tau


def islands(bm):
    seen, out = set(), []
    for f in bm.faces:
        if f.index in seen:
            continue
        st, comp = [f], []
        seen.add(f.index)
        while st:
            x = st.pop()
            comp.append(x)
            for e in x.edges:
                for g in e.link_faces:
                    if g.index not in seen:
                        seen.add(g.index)
                        st.append(g)
        out.append(comp)
    return out


def strip(k):
    for s in STATES:
        o = bpy.data.objects[f"Abomination_{k}_{s}"]
        mats = [m.name for m in o.data.materials]
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        kill = []
        for c in islands(bm):
            maw = any(mats[f.material_index].endswith("Maw") for f in c)
            tongue = (len(c) >= 40 and all(mats[f.material_index].endswith("_Flesh") for f in c)
                      and sum(f.calc_center_median().y for f in c) / len(c) < 12)
            if maw or tongue:
                kill += c
        bmesh.ops.delete(bm, geom=kill, context='FACES')
        bm.to_mesh(o.data)
        o.data.update()
        bm.free()


def crater(bm, P, nrm, rng, sides, rim_mat, pit_mat, open_=True):
    x = nrm.cross(Vector((0, 0, 1)) if abs(nrm.z) < 0.95 else Vector((1, 0, 0))).normalized()
    y = nrm.cross(x).normalized()
    rd = [(2.1, -0.5, rim_mat), (1.55, 0.3, rim_mat), (1.15, 0.38, rim_mat), (1.0, 0.1, rim_mat)]
    if open_:
        rd += [(0.95, -1.2, pit_mat), (0.85, -3.0, pit_mat), (0.6, -5.0, pit_mat)]
    rings = []
    for (rf, hz, _m) in rd:
        ring = []
        for i in range(sides):
            a = TAU * i / sides
            j = 1 + rng.uniform(-0.1, 0.1)
            ring.append(bm.verts.new(P + (x * math.cos(a) + y * math.sin(a)) * WI * rf * j + nrm * WI * (hz + rng.uniform(-0.05, 0.05))))
        rings.append(ring)
    for kk in range(len(rings) - 1):
        m = rd[kk + 1][2] if rd[kk + 1][2] == pit_mat else rd[kk][2]
        for i in range(sides):
            i2 = (i + 1) % sides
            try:
                f = bm.faces.new((rings[kk][i], rings[kk][i2], rings[kk + 1][i2], rings[kk + 1][i]))
                f.material_index = m
            except ValueError:
                pass
    try:
        f = bm.faces.new(list(reversed(rings[-1])))
        f.material_index = pit_mat if open_ else rim_mat
    except ValueError:
        pass


def holes(k):
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    body = bpy.data.objects[f"Abomination_{k}_Intact"]
    n = len([o for o in bpy.data.objects if o.name.startswith(f"Abomination_{k}_HoleIn_")])
    spots = []
    for i in range(1, n + 1):
        hi = bpy.data.objects[f"Abomination_{k}_HoleIn_{i}"]
        w = hi.matrix_world.translation
        res, loc, nr, idx, ob, _m = bpy.context.scene.ray_cast(dg, Vector((w.x, w.y, 300)), Vector((0, 0, -1)))
        assert res and ob == body, (k, i)
        mats = [m.name for m in body.data.materials]
        spots.append((i, loc, nr.normalized(), body.data.materials[body.data.polygons[idx].material_index].name))
    for s in STATES:
        o = bpy.data.objects[f"Abomination_{k}_{s}"]
        mats = [m.name for m in o.data.materials]
        pit = next(j for j, m in enumerate(mats) if m.endswith("Maw"))
        inv = o.matrix_world.inverted()
        bm = bmesh.new()
        bm.from_mesh(o.data)
        rng = random.Random(hash(k) % 1000 + len(s))
        for (i, loc, nr, mname) in spots:
            rim = mats.index(mname) if mname in mats else 1
            open_ = s != "Damaged" or i % 2 == 1
            P = inv @ loc
            N = (inv.to_3x3() @ nr).normalized()
            crater(bm, P, N, rng, SIDES[s], rim, pit, open_)
        bm.normal_update()
        bm.to_mesh(o.data)
        o.data.update()
        bm.free()
    for (i, loc, nr, _m) in spots:
        hole = bpy.data.objects[f"Abomination_{k}_Hole_{i}"]
        hin = bpy.data.objects[f"Abomination_{k}_HoleIn_{i}"]
        hole.matrix_world.translation = loc + nr * WI * 0.4
        c = body.matrix_world.translation
        away = Vector((loc.x - c.x, loc.y - c.y, 0)).normalized()
        hin.matrix_world.translation = loc - nr * WI * 2.0 - away * WI * 2.5


def export(k):
    root = bpy.data.objects[f"H05_Abomination_{k}"]
    bpy.ops.object.select_all(action='DESELECT')
    root.select_set(True)
    for c in root.children_recursive:
        c.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=OUT + f"H05_Abomination_{k}.fbx", use_selection=True,
                             object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             mesh_smooth_type='FACE', use_mesh_modifiers=True, path_mode='COPY',
                             embed_textures=False)
