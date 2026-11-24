"""Procedural anthill models H06..H10 (levels 5-9) for the Unity project.

Run inside Blender (exec(open(path).read())). Builds, per level, a root empty with children
Anthill_L<n>_{Intact,Damaged,Ruins,Collider,Collider_Ruins} and markers
_Ground_/_Hole_/_HoleIn_/_Spawn_ <i>, in a collection named HILLS, Z-up, origin on the ground
under the centre. export(level) writes Assets/Models/Ants/H0x_Anthill_Ln.fbx (Unity Y-up, baked).
Conventions copied from H04 (see Docs/Design/ANTHILL_LEVELS_AND_EVOLUTION.md).
v2 (2026-10-28): look matched to L1-L4 - smooth dome with the L4 profile, small round rimmed holes,
needles/twigs/pebbles; no terraces, spires, arch mouths, gate arches or palisade.
v3 (2026-10-28): random hole spots (min spacing), lumpy outline, patchy fresh soil, more and bigger debris.
"""
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

OUT = r"F:/unity/My project/Assets/Models/Ants/"
# D = visible dome diameter (= AnthillSettings diameter), H = dome height, collider cone = D/1.09 x H
LV = {
    5: dict(file="H06_Anthill_L5", D=71, H=25, holes=10, N=72),
    6: dict(file="H07_Anthill_L6", D=83, H=29, holes=11, N=76),
    7: dict(file="H08_Anthill_L7", D=94, H=34, holes=12, N=80),
    8: dict(file="H09_Anthill_L8", D=106, H=38, holes=13, N=84),
    9: dict(file="H10_Anthill_L9", D=118, H=42, holes=14, N=88),
}
# dome profile measured on H04 (x = r / base radius, z / dome peak); the foot dips below the ground like L4
PROFILE = [(0, 1.0), (.13, .96), (.2, .917), (.26, .85), (.33, .774), (.39, .70), (.46, .595), (.52, .48),
           (.59, .376), (.65, .25), (.71, .095), (.78, .05), (.85, 0.0), (.91, -.11), (1.0, -.27)]
MATS = ["H_Soil", "H_Needles", "H_Twig", "H_Stone", "H_Hole", "H_SoilFresh"]
MAT_COL = {"H_Soil": (0.06, 0.05, 0.03), "H_Needles": (0.12, 0.07, 0.03), "H_Twig": (0.16, 0.10, 0.05),
           "H_Stone": (0.09, 0.08, 0.07), "H_Hole": (0.01, 0.0, 0.0), "H_SoilFresh": (0.05, 0.03, 0.02)}
MAT_ROUGH = {"H_Soil": .95, "H_Needles": .85, "H_Twig": .8, "H_Stone": .75, "H_Hole": 1.0, "H_SoilFresh": 1.0}
SOIL, NEEDLE, TWIG, STONE, HOLE, FRESH = range(6)
TAU = math.tau


def ensure_mats():
    out = []
    for n in MATS:
        m = bpy.data.materials.get(n)
        if m is None:
            m = bpy.data.materials.new(n)
            m.use_nodes = True
            b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
            b.inputs["Base Color"].default_value = (*MAT_COL[n], 1)
            b.inputs["Roughness"].default_value = MAT_ROUGH[n]
        out.append(m)
    return out


def sstep(x, a, b):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


class Hill:
    def __init__(self, lvl, mode):
        p = LV[lvl]
        self.lvl, self.mode, self.p = lvl, mode, p
        self.Rb = p['D'] / 2
        self.Rs = self.Rb * 1.3
        self.H = p['H']
        self.Hb = 0.76 * self.H
        self.depth = 0.27 * self.Hb + 1.5
        g = random.Random(lvl * 101)          # layout shared by all states
        self.ph = [g.uniform(0, TAU) for _ in range(8)]
        self.ridge_ph = g.uniform(0, TAU)
        self.craters = []
        ncr = {'intact': 0, 'damaged': 5, 'ruins': 7}[mode]
        for _ in range(ncr):
            self.craters.append((g.uniform(0, TAU), g.uniform(0.25, 0.7) * self.Rb, g.uniform(0.1, 0.17) * self.Rb))
        self.scale = {'intact': 1.0, 'damaged': 0.97, 'ruins': 0.3}[mode]

    def nz(self, th, r):
        ph = self.ph
        return (math.sin(3 * th + ph[0] + r * 0.11) * 0.5 + math.sin(5 * th + ph[1] - r * 0.07) * 0.3
                + math.sin(r * 0.23 + 2 * th + ph[2]) * 0.2)

    def height(self, th, r):
        Rb = self.Rb
        if r >= Rb:
            u = min(1.0, (r - Rb) / (self.Rs - Rb))
            return -self.Hb * 0.27 - (self.depth - self.Hb * 0.27) * u ** 1.5 + 1.2 * math.sin(th * 7 + self.ph[3]) * u * (1 - u)
        x = r / Rb
        for (x0, z0), (x1, z1) in zip(PROFILE, PROFILE[1:]):
            if x <= x1:
                t = (x - x0) / (x1 - x0)
                base = z0 + (z1 - z0) * t
                break
        h = base * self.Hb
        fade = 1 - sstep(x, 0.85, 1.0)
        if self.mode != 'ruins':
            h += 0.9 * self.nz(th, r) * fade * (0.3 + x)
        else:
            h = h * self.scale + (1.6 * self.nz(th, r) + 0.8 * math.sin(th * 11 + r)) * fade
        for (ct, cr, cw) in self.craters:
            d = math.hypot(r * math.cos(th) - cr * math.cos(ct), r * math.sin(th) - cr * math.sin(ct))
            h -= (0.13 * self.H if self.mode == 'damaged' else 0.08 * self.H) * math.exp(-(d / cw) ** 2) * fade
        return h

    def pt(self, th, r):
        return Vector((r * math.cos(th), r * math.sin(th), self.height(th, r)))


# ---- bmesh helpers -------------------------------------------------------------------------

def frame(d):
    d = d.normalized()
    up = Vector((0, 0, 1)) if abs(d.z) < 0.95 else Vector((1, 0, 0))
    x = d.cross(up).normalized()
    y = d.cross(x).normalized()
    return x, y, d


def tube(bm, A, d, L, prof, sides, mat, rng, bend=0.0, rot=0.0):
    """Tapered tube from A along d. prof = [(t, radius)], last radius 0 -> apex."""
    mark = len(bm.faces)
    x, y, z = frame(d)
    bdir = (x * rng.uniform(-1, 1) + y * rng.uniform(-1, 1)).normalized()
    rings = []
    for (t, rad) in prof:
        c = A + z * (L * t) + bdir * (bend * L * t * t)
        if rad <= 0:
            rings.append(bm.verts.new(c))
        else:
            ring = []
            for i in range(sides):
                a = rot + TAU * i / sides
                j = 1 + rng.uniform(-0.12, 0.12)
                ring.append(bm.verts.new(c + (x * math.cos(a) + y * math.sin(a)) * rad * j))
            rings.append(ring)
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(sides):
            i2 = (i + 1) % sides
            try:
                if isinstance(b, bmesh.types.BMVert):
                    bm.faces.new((a[i], a[i2], b))
                else:
                    bm.faces.new((a[i], a[i2], b[i2], b[i]))
            except ValueError:
                pass
    last = rings[-1]
    if not isinstance(last, bmesh.types.BMVert):
        try:
            bm.faces.new(list(reversed(last)))
        except ValueError:
            pass
    bm.faces.ensure_lookup_table()
    for f in bm.faces[mark:]:
        f.material_index = mat


def rock(bm, C, size, rng, mat=STONE, flat=False):
    mark = len(bm.faces)
    r = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
    sx, sy, sz = size * rng.uniform(0.7, 1.3), size * rng.uniform(0.7, 1.3), size * (rng.uniform(0.12, 0.2) if flat else rng.uniform(0.5, 0.9))
    rot = Matrix.Rotation(rng.uniform(0, TAU), 3, 'Z') @ Matrix.Rotation(rng.uniform(-0.4, 0.4), 3, 'X')
    for v in r['verts']:
        q = Vector((v.co.x * sx * rng.uniform(0.85, 1.1), v.co.y * sy * rng.uniform(0.85, 1.1), v.co.z * sz))
        v.co = rot @ q + C
    bm.faces.ensure_lookup_table()
    for f in bm.faces[mark:]:
        f.material_index = mat


def crater_hole(bm, P, nrm, wi, rng, open_=True):
    """Round hole like on H01-H04: raised dirt rim, funnel down into a dark pit. P on the surface."""
    x, y, z = frame(nrm)
    # Remove only the surface below this rim; the funnel closes at its dark bottom.
    cut = []
    for face in bm.faces:
        delta = face.calc_center_median() - P
        if abs(delta.dot(z)) < wi * 2 and (delta.dot(x) ** 2 + delta.dot(y) ** 2) < (wi * 1.3) ** 2:
            cut.append(face)
    if cut:
        bmesh.ops.delete(bm, geom=cut, context='FACES')
    n = 10
    # (radius factor, height along the normal in units of wi, material)
    ringsdef = [(2.1, -0.5, SOIL), (1.55, 0.3, SOIL), (1.15, 0.38, SOIL), (1.0, 0.1, SOIL)]
    if open_:
        ringsdef += [(0.95, -1.2, HOLE), (0.85, -3.0, HOLE), (0.6, -5.0, HOLE)]
    rings = []
    for (rf, hz, _m) in ringsdef:
        ring = []
        for i in range(n):
            a = TAU * i / n
            j = 1 + rng.uniform(-0.1, 0.1)
            ring.append(bm.verts.new(P + (x * math.cos(a) + y * math.sin(a)) * wi * rf * j + z * wi * (hz + rng.uniform(-0.05, 0.05))))
        rings.append(ring)
    for k in range(len(rings) - 1):
        m = ringsdef[k + 1][2] if ringsdef[k + 1][2] == HOLE else ringsdef[k][2]
        for i in range(n):
            i2 = (i + 1) % n
            try:
                f = bm.faces.new((rings[k][i], rings[k][i2], rings[k + 1][i2], rings[k + 1][i]))
                f.material_index = m
            except ValueError:
                pass
    try:
        f = bm.faces.new(list(reversed(rings[-1])))
        f.material_index = HOLE if open_ else FRESH
    except ValueError:
        pass
    bm.faces.ensure_lookup_table()


# ---- layout ----------------------------------------------------------------------------------

def layout(lvl):
    """Random hole spots (angle, radius fraction of the dome) with a minimum spacing, so no two holes overlap."""
    p = LV[lvl]
    g = random.Random(lvl * 977)
    Rb = p['D'] / 2
    wi = 0.055 * Rb
    spots = []
    pts = []
    while len(spots) < p['holes']:
        best = None
        for _ in range(80):          # best-of-N random candidates: irregular but never overlapping
            th, x = g.uniform(0, TAU), g.uniform(0.22, 0.74)
            q = (x * Rb * math.cos(th), x * Rb * math.sin(th))
            d = min([math.hypot(q[0] - o[0], q[1] - o[1]) for o in pts] or [1e9])
            if best is None or d > best[0]:
                best = (d, th, x, q)
        spots.append((best[1], best[2]))
        pts.append(best[3])
    return spots


def vnoise(seed, a, b, ca=9, cb=7):
    """Cheap smooth value noise in 0..1 on a coarse random lattice (a in 0..TAU periodic, b in 0..1)."""
    g = random.Random(seed)
    lat = [[g.random() for _ in range(cb + 2)] for _ in range(ca)]
    fa, fb = (a % TAU) / TAU * ca, min(max(b, 0.0), 1.0) * cb
    i, j = int(fa) % ca, int(fb)
    u, v = sstep(fa - int(fa), 0, 1), sstep(fb - int(fb), 0, 1)
    i2 = (i + 1) % ca
    return (lat[i][j] * (1 - u) + lat[i2][j] * u) * (1 - v) + (lat[i][j + 1] * (1 - u) + lat[i2][j + 1] * u) * v


def build(lvl, mode):
    p = LV[lvl]
    h = Hill(lvl, mode)
    Rb, Rs, H = h.Rb, h.Rs, h.H
    holes = layout(lvl)
    rng = random.Random(lvl * 31 + {'intact': 1, 'damaged': 2, 'ruins': 3}[mode])
    bm = bmesh.new()
    N = p['N']
    nr = 34 + 2 * lvl
    radii = [Rb * (i / nr) for i in range(1, nr + 1)] + [Rb + (Rs - Rb) * (j / 6) for j in range(1, 7)]
    c = bm.verts.new(Vector((0, 0, h.height(0, 0))))
    prev = None
    allrings = []
    for ri, r in enumerate(radii):
        ring = []
        for i in range(N):
            th = TAU * i / N
            rr = r * (1 + 0.012 * math.sin(th * 5 + ri) + 0.05 * math.sin(2 * th + h.ph[4]) + 0.035 * math.sin(3 * th + h.ph[5]))
            ring.append(bm.verts.new(h.pt(th, rr)))
        allrings.append(ring)
    def bodymat(th, r, z):
        x = r / Rb
        if mode == 'ruins':
            return FRESH if vnoise(lvl * 7 + 1, th, x) > 0.5 else SOIL
        if x > 1.0:
            return SOIL
        pf = vnoise(lvl * 7 + 2, th, x, 14, 10)
        if mode == 'damaged' and pf > 0.55:
            return FRESH
        if pf > 0.7:
            return FRESH
        if 0.1 < x < 0.9 and vnoise(lvl * 7 + 3, th, x, 18, 12) > 0.42:
            return NEEDLE
        return SOIL
    ring0 = allrings[0]
    for i in range(N):
        f = bm.faces.new((c, ring0[i], ring0[(i + 1) % N]))
        f.material_index = SOIL
    for k in range(len(allrings) - 1):
        a, b = allrings[k], allrings[k + 1]
        for i in range(N):
            i2 = (i + 1) % N
            f = bm.faces.new((a[i], b[i], b[i2], a[i2]))
            th = TAU * (i + 0.5) / N
            f.material_index = bodymat(th, radii[k + 1], 0)
    # skirt underside closing is not needed (hidden below the ground plane)
    # entrances (hill states other than ruins)
    markers = {'Hole': [], 'HoleIn': [], 'Spawn': [], 'Ground': []}
    wi = 0.055 * Rb
    for i, (th, xr) in enumerate(holes):
        rh = xr * Rb
        P = h.pt(th, rh)
        u = Vector((math.cos(th), math.sin(th), 0))
        slope = (h.height(th, rh - 1.0) - h.height(th, rh + 1.0)) / 2.0
        nrm = (u * slope + Vector((0, 0, 1))).normalized()
        if mode == 'intact' or (mode == 'damaged' and i % 5 != 0):
            crater_hole(bm, P, nrm, wi, rng)
        elif mode == 'damaged':
            rock(bm, P, wi * 1.2, rng)
            rock(bm, P + u * 2, wi * 0.8, rng)
        markers['Hole'].append(P + nrm * wi * 0.4)
        markers['HoleIn'].append(P - u * (0.1 * Rb * 0.5) - Vector((0, 0, 0.08 * H * 0.5)) + Vector((0, 0, 0.35 * wi)))
        markers['Spawn'].append(h.pt(th, 0.75 * Rb))
        markers['Ground'].append(Vector((1.2 * Rb * math.cos(th), 1.2 * Rb * math.sin(th), 0)))
    # scatter: needles, twigs, stones (more and bigger than on L4, random sizes, clustered near the holes)
    sc = {'intact': 1.0, 'damaged': 1.15, 'ruins': 1.2}[mode]
    gs = (Rb / 27.0) ** 0.8
    def spot(xmin, xmax):
        if holes and rng.random() < 0.35:
            th0, x0 = rng.choice(holes)
            th = th0 + rng.uniform(-0.25, 0.25)
            x = min(max(x0 + rng.uniform(-0.12, 0.12), xmin), xmax)
            return th, x
        return rng.uniform(0, TAU), rng.uniform(xmin, xmax)
    for _ in range(int((200 + 40 * lvl) * (1 if mode != 'ruins' else 0.4))):
        th, x = spot(0.06, 0.97)
        A = h.pt(th, x * Rb) + Vector((0, 0, -0.3))
        d = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(0.2, 1.4)))
        L = rng.uniform(1.5, 3.8) * gs
        tube(bm, A, d, L, [(0, 0.15 * gs), (1, 0.0)], 3, NEEDLE, rng)
    for _ in range(int((70 + 25 * lvl) * sc)):
        th, x = spot(0.1, 1.1)
        A = h.pt(th, x * Rb) + Vector((0, 0, 0.1))
        d = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.15, 0.5)))
        L = rng.uniform(2.0, 6.0) * gs
        tube(bm, A, d, L, [(0, 0.2 * gs), (0.5, 0.18 * gs), (1, 0.09 * gs)], 4, TWIG, rng)
    # dark clods / rocks (soil colour, like L4) and flat light stone plates lying on the dome
    nst = int((30 + 8 * lvl) * (2.2 if mode == 'ruins' else sc))
    for _ in range(nst):
        th, x = spot(0.15 if mode == 'ruins' else 0.2, 1.5 if mode == 'ruins' else 1.28)
        r = min(x * Rb, Rs * 1.12)
        size = Rb * rng.uniform(0.02, 0.045) * (1.7 if rng.random() < 0.18 else 1.0)
        rock(bm, h.pt(th, r) + Vector((0, 0, 0.2)), size * (1.4 if mode == 'ruins' else 1), rng, SOIL)
    if mode != 'ruins':
        for _ in range(int((20 + 5 * lvl) * sc)):
            th, x = spot(0.12, 0.9)
            P = h.pt(th, x * Rb)
            rock(bm, P + Vector((0, 0, 0.1)), Rb * rng.uniform(0.035, 0.07), rng, STONE, flat=True)
    # flat shading
    for f in bm.faces:
        f.smooth = False
    bm.normal_update()
    return bm, markers


def cone(R, Hh, n=64):
    bm = bmesh.new()
    ring = [bm.verts.new(Vector((R * math.cos(TAU * i / n), R * math.sin(TAU * i / n), 0))) for i in range(n)]
    apex = bm.verts.new(Vector((0, 0, Hh)))
    for i in range(n):
        bm.faces.new((ring[i], ring[(i + 1) % n], apex))
    bm.faces.new(list(reversed(ring)))
    return bm


def to_obj(bm, name, col, mats, parent):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    for pl in me.polygons:
        pl.use_smooth = False
    o = bpy.data.objects.new(name, me)
    col.objects.link(o)
    o.parent = parent
    return o


def make(lvl):
    p = LV[lvl]
    col = bpy.data.collections.get("HILLS")
    if col is None:
        col = bpy.data.collections.new("HILLS")
        bpy.context.scene.collection.children.link(col)
    mats = ensure_mats()
    root = bpy.data.objects.new(p['file'], None)
    col.objects.link(root)
    pre = f"Anthill_L{lvl}_"
    Rb, H = p['D'] / 2, p['H']
    stats = {}
    for mode, suffix in (('intact', 'Intact'), ('damaged', 'Damaged'), ('ruins', 'Ruins')):
        bm, markers = build(lvl, mode)
        stats[suffix] = len(bm.faces)
        o = to_obj(bm, pre + suffix, col, mats, root)
        if mode == 'intact':
            for kind, lst in markers.items():
                for i, pos in enumerate(lst, 1):
                    e = bpy.data.objects.new(f"{pre}{kind}_{i}", None)
                    e.location = pos
                    e.empty_display_size = 1
                    col.objects.link(e)
                    e.parent = root
    rc = p['D'] / 2 / 1.09
    # Smaller than the dome so the convex collider stays hidden inside it, like H04's.
    to_obj(cone(rc * 0.72, 0.76 * H * 0.8), pre + "Collider", col, [], root)
    to_obj(cone(rc * 1.12, H * 0.3), pre + "Collider_Ruins", col, [], root)
    return root, stats


def export(lvl):
    p = LV[lvl]
    root = bpy.data.objects[p['file']]
    bpy.ops.object.select_all(action='DESELECT')
    root.select_set(True)
    for c in root.children_recursive:
        c.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=OUT + p['file'] + ".fbx", use_selection=True,
                             object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             mesh_smooth_type='FACE', use_mesh_modifiers=True, path_mode='COPY',
                             embed_textures=False)


def clear(lvl):
    p = LV[lvl]
    root = bpy.data.objects.get(p['file'])
    if not root:
        return
    for c in list(root.children_recursive) + [root]:
        me = c.data if c.type == 'MESH' else None
        bpy.data.objects.remove(c, do_unlink=True)
        if me and me.users == 0:
            bpy.data.meshes.remove(me)
