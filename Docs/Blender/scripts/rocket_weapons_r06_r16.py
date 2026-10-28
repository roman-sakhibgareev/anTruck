import bpy, math

OUT = r"F:\unity\My project\Assets\Models\Weapons" + "\\"
AXIS = 1.65

# ---- cleanup of anything imported earlier for inspection
for o in list(bpy.data.objects):
    if o.name.startswith(("R0", "R1")):
        bpy.data.objects.remove(o, do_unlink=True)

def mat(name, color):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = color
    return m

MATS = [mat("RocketBody", (0.30, 0.34, 0.23, 1)), mat("RocketDark", (0.07, 0.07, 0.08, 1)), mat("RocketAccent", (0.72, 0.70, 0.55, 1))]

class MB:
    """Mesh builder in the pitch frame (x right, zr up, f forward) -> Blender (x, -f, zr)."""
    def __init__(self):
        self.v = []; self.f = []; self.m = []
    def _add(self, pts, quads_mat):
        base = len(self.v)
        self.v += [(x, -f, z) for (x, z, f) in pts]
        return base
    def box(self, cx, cz, cf, sx, sz, sf, mt=0):
        hx, hz, hf = sx / 2, sz / 2, sf / 2
        pts = [(cx + dx * hx, cz + dz * hz, cf + df * hf) for df in (-1, 1) for dz in (-1, 1) for dx in (-1, 1)]
        b = self._add(pts, mt)
        for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.f.append(tuple(b + i for i in q)); self.m.append(mt)
    def cyl(self, cx, cz, f0, f1, r0, r1, sides=10, mt=0, cap0=True, cap1=True):
        pts = []
        for f, r in ((f0, r0), (f1, r1)):
            for i in range(sides):
                a = 2 * math.pi * i / sides
                pts.append((cx + math.cos(a) * r, cz + math.sin(a) * r, f))
        b = self._add(pts, mt)
        for i in range(sides):
            j = (i + 1) % sides
            self.f.append((b + i, b + j, b + sides + j, b + sides + i)); self.m.append(mt)
        if cap0:
            self.f.append(tuple(b + i for i in reversed(range(sides)))); self.m.append(mt)
        if r1 > 0 and cap1:
            self.f.append(tuple(b + sides + i for i in range(sides))); self.m.append(mt)
    def disc(self, cx, cz, f, r, sides=10, mt=1):
        self.cyl(cx, cz, f, f + 0.004, r, r, sides, mt, True, True)
    def cone(self, cx, cz, f0, f1, r, sides=8, mt=2):
        b = self._add([(cx + math.cos(2 * math.pi * i / sides) * r, cz + math.sin(2 * math.pi * i / sides) * r, f0) for i in range(sides)] + [(cx, cz, f1)], mt)
        for i in range(sides):
            self.f.append((b + i, b + (i + 1) % sides, b + sides)); self.m.append(mt)
        self.f.append(tuple(b + i for i in reversed(range(sides)))); self.m.append(mt)
    def build(self, name, location):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        me.update()
        for m in MATS: me.materials.append(m)
        for p, mi in zip(me.polygons, self.m): p.material_index = mi
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = location
        return ob

def rocket(L, r, blunt=False, fin=1.0):
    mb = MB()
    nose = r * (2.0 if blunt else 5.0)
    nose = min(nose, L * 0.3)
    mb.cyl(0, 0, -L / 2, L / 2 - nose, r, r, 8, 0, True, False)
    if blunt:
        mb.cyl(0, 0, L / 2 - nose, L / 2, r, r * 0.35, 8, 2, False, True)
    else:
        mb.cone(0, 0, L / 2 - nose, L / 2, r, 8, 2)
    mb.cyl(0, 0, -L / 2 - 0.05, -L / 2, r * 0.7, r * 0.7, 8, 1, True, False)
    fl = min(0.3, L * 0.18)
    w = r * 2 + r * 1.2 * fin
    mb.box(0, 0, -L / 2 + fl / 2, w, 0.01, fl, 1)
    mb.box(0, 0, -L / 2 + fl / 2, 0.01, w, fl, 1)
    return mb

def pedestal(name, baseR, saddleTop, width, sf):
    mb = MB()
    # built in the yaw frame: origin at the floor, so zr is height above the base
    mb.cyl(0, 0, 0, 0, 0, 0, 3, 0, False, False) if False else None
    sides = 12
    # flange (axis up): cylinder along Z needs its own vertex order, build by hand
    pts = []
    for z, r in ((0, baseR), (0.14, baseR * 0.95)):
        for i in range(sides):
            a = 2 * math.pi * i / sides
            pts.append((math.cos(a) * r, z, math.sin(a) * r))   # (x, zr, f) with f = Blender -Y
    b = mb._add(pts, 0)
    for i in range(sides):
        j = (i + 1) % sides
        mb.f.append((b + i, b + sides + i, b + sides + j, b + j)); mb.m.append(0)
    mb.f.append(tuple(b + sides + i for i in reversed(range(sides)))); mb.m.append(0)
    mb.f.append(tuple(b + i for i in range(sides))); mb.m.append(0)
    colr = baseR * 0.34
    pts = []
    for z, r in ((0.14, colr), (saddleTop - 0.06, colr * 0.8)):
        for i in range(8):
            a = 2 * math.pi * i / 8
            pts.append((math.cos(a) * r, z, math.sin(a) * r))
    b = mb._add(pts, 0)
    for i in range(8):
        j = (i + 1) % 8
        mb.f.append((b + i, b + 8 + i, b + 8 + j, b + j)); mb.m.append(0)
    mb.box(0, saddleTop - 0.03, 0, min(width, baseR * 1.6), 0.06, min(sf, baseR * 1.4), 1)
    return mb.build(name + "_Yaw", (0, 0, 0))

def finish(name, pitch_mb, rockets, muzzles, ped_args):
    """rockets: list of (x, zr, f_center); muzzles: list of (x, zr, f)."""
    ped = pedestal(name, *ped_args)
    pit = pitch_mb.build(name + "_Pitch", (0, 0, AXIS))
    objs = [ped, pit]
    L, r, blunt, fin = rockets["spec"]
    rmesh = rocket(L, r, blunt, fin).build("tmp", (0, 0, 0)).data
    for i, (x, zr, f) in enumerate(rockets["pos"], 1):
        o = bpy.data.objects.new(f"{name}_Rocket_{i}", rmesh.copy())
        bpy.context.scene.collection.objects.link(o)
        o.location = (x, -f, AXIS + zr)
        objs.append(o)
    bpy.data.objects.remove(bpy.data.objects["tmp"], do_unlink=True)
    for i, (x, zr, f) in enumerate(muzzles, 1):
        e = bpy.data.objects.new(f"{name}_Muzzle_{i}", None)
        bpy.context.scene.collection.objects.link(e)
        e.location = (x, -f, AXIS + zr)
        objs.append(e)
    return objs

def order(n):
    step = max(1, round(n * 0.38))
    def gcd(a, b):
        while b: a, b = b, a % b
        return a
    while gcd(step, n) != 1: step += 1
    return [(k * step) % n for k in range(n)]

def grid(cols, rows, px, py):
    return [((x - (cols - 1) / 2) * px, (y - (rows - 1) / 2) * py) for y in range(rows) for x in range(cols)]

def tube_pack(name, tubes, tr, rr, rocketL, body_len, protrude, baseR, blunt=False, armour=False, clamps=3, fin=1.0, square=False):
    zF = body_len * 0.6; zB = -body_len * 0.4
    xs = [t[0] for t in tubes]; zs = [t[1] for t in tubes]
    w = max(xs) - min(xs) + 2 * tr * 1.25; h = max(zs) - min(zs) + 2 * tr * 1.25
    cx = (max(xs) + min(xs)) / 2; cz = (max(zs) + min(zs)) / 2
    mb = MB()
    if armour:
        mb.box(cx, cz, (zF + zB) / 2, w, h, body_len, 0)
        mb.box(cx, cz, zF - 0.03, w + 0.05, h + 0.05, 0.06, 1)
        mb.box(cx, cz, zB + 0.04, w + 0.04, h + 0.04, 0.08, 1)
        for (x, z) in tubes:
            if square: mb.box(x, z, zF + 0.002, tr * 1.7, tr * 1.7, 0.008, 1)
            else: mb.disc(x, z, zF + 0.004, tr * 0.92, 10, 1)
    else:
        for (x, z) in tubes:
            mb.cyl(x, z, zB, zF, tr, tr, 10, 0, True, False)
            mb.cyl(x, z, zF - 0.02, zF + 0.02, tr * 1.12, tr * 1.12, 10, 1, False, False)   # muzzle lip
            mb.disc(x, z, zF + 0.022, tr * 0.8, 10, 1)
        for k in range(clamps):
            f = zB + 0.12 + (body_len - 0.24) * k / max(1, clamps - 1)
            mb.box(cx, cz, f, w + 0.04, h + 0.04, 0.05, 1)
        mb.box(cx, min(zs) - tr * 1.6, (zF + zB) / 2, w * 0.7, 0.05, body_len * 0.9, 2)   # cradle beam
    rpos = []; mz = []
    for idx in order(len(tubes)):
        x, z = tubes[idx]
        rpos.append((x, z, zF + protrude - rocketL / 2))
        mz.append((x, z, zF + protrude + 0.3))
    halfH = h / 2 - cz
    return finish(name, mb, {"spec": (rocketL, rr, blunt, fin), "pos": rpos}, mz, (baseR, AXIS - halfH - 0.03 - 0.0, w, body_len * 0.5))

def hexrows(counts, px):
    out = []
    n = len(counts)
    for y, c in enumerate(counts):
        for x in range(c):
            out.append(((x - (c - 1) / 2) * px, (y - (n - 1) / 2) * px * 0.87))
    return out

def rack(name, cols, px, rr, rocketL, body_len, baseR):
    zF = body_len * 0.6; zB = -body_len * 0.4
    zMid = (zF + zB) / 2
    off = rr + 0.05
    xs = [(c - (cols - 1) / 2) * px for c in range(cols)]
    w = xs[-1] - xs[0] + 0.3
    mb = MB()
    mb.box(0, -off - rr - 0.07, zMid, w, 0.05, body_len, 0)
    for x in xs:
        mb.box(x, 0, zMid, 0.05, 0.04, body_len, 1)                       # guide rail between upper and lower rocket
        mb.box(x, -off * 0.5 - 0.02, zMid, 0.03, off + 0.03, body_len * 0.9, 1)
    for f in (zF - 0.05, zB + 0.05):
        mb.box(0, -0.02, f, w, off * 2 + rr * 2 + 0.15, 0.05, 2)       # tall frame boards
    rpos = []; mz = []
    cells = [(x, z) for z in (off, -off) for x in xs]
    for idx in order(len(cells)):
        x, z = cells[idx]
        rpos.append((x, z, zMid + 0.05))
        mz.append((x, z, zMid + 0.05 + rocketL / 2 + 0.25))
    halfH = off + rr + 0.1
    return finish(name, mb, {"spec": (rocketL, rr, False, 1.0), "pos": rpos}, mz, (baseR, AXIS - halfH - 0.03, w, body_len * 0.5))

def launcher(name, centers, ro, rr, rocketL, body_len, protrude, baseR, seeker=True):
    """Ataka / Vikhr-style square transport-launch containers (1 = Harpy, 2 = twin)."""
    zF = body_len * 0.6; zB = -body_len * 0.4
    mb = MB()
    xs = [c for c in centers]
    for x in xs:
        mb.box(x, 0, (zF + zB) / 2, ro * 2, ro * 2, body_len, 0)
        mb.box(x, 0, zB - 0.1, ro * 2.5, ro * 2.5, 0.2, 1)
        mb.box(x, 0, zF, ro * 2.25, ro * 2.25, 0.05, 1)
        mb.box(x, 0, zF + 0.002, ro * 1.7, ro * 1.7, 0.01, 1)
        mb.box(x, ro + 0.03, zB * 0.3, ro * 0.9, 0.04, 0.5, 2)   # top rail
    if len(xs) > 1:
        mb.box(0, 0, 0.1, xs[-1] - xs[0], 0.08, 0.12, 1)
    mb.box(0, ro + 0.1, 0.15, 0.09, 0.09, 0.3, 1)      # sight
    mb.box(0, -ro - 0.1, 0.1, 0.07, 0.2, 0.09, 1)      # grip
    if seeker:
        mb.box(xs[0] - ro - 0.1, 0.02, 0.05, 0.16, 0.24, 0.4, 1)
        mb.box(xs[0] - ro - 0.1, 0.16, 0.2, 0.08, 0.06, 0.1, 2)
    rpos = []; mz = []
    for x in xs:
        rpos.append((x, 0, zF + protrude - rocketL / 2))
        mz.append((x, 0, zF + protrude + 0.4))
    w = xs[-1] - xs[0] + ro * 2
    return finish(name, mb, {"spec": (rocketL, rr, False, 1.4), "pos": rpos}, mz, (baseR, AXIS - ro * 1.25 - 0.03, w, body_len * 0.5))

WEAPONS = {}
WEAPONS["R06_Block_UR16"] = lambda n: tube_pack(n, grid(4, 4, 0.16, 0.16), 0.07, 0.045, 1.5, 1.35, 0.25, 0.72, armour=True, fin=1.5, square=True)
WEAPONS["R07_Launcher_Garpiya"] = lambda n: launcher(n, [0.0], 0.135, 0.075, 1.2, 1.3, 0.12, 0.5)
WEAPONS["R08_Rails_Yastreb"] = lambda n: launcher(n, [-0.3, 0.3], 0.135, 0.075, 1.2, 1.3, 0.12, 0.72)
WEAPONS["R12_Pod_UB32"] = lambda n: tube_pack(n, hexrows([4, 6, 6, 6, 6, 4], 0.095), 0.045, 0.034, 0.55, 0.45, 0.15, 0.3, clamps=2)
WEAPONS["R13_Rails_BM13"] = lambda n: rack(n, 8, 0.16, 0.052, 1.1, 1.25, 0.72)
WEAPONS["R14_Pod_BM21"] = lambda n: tube_pack(n, hexrows([10, 10, 10, 10], 0.105), 0.052, 0.038, 1.8, 1.65, 0.25, 0.72, clamps=4)
WEAPONS["R15_Block_TOS1A"] = lambda n: tube_pack(n, grid(8, 3, 0.215, 0.215), 0.1, 0.078, 1.9, 1.7, 0.25, 1.0, blunt=True, armour=True, fin=0.5)
WEAPONS["R16_Pod_Uragan"] = lambda n: tube_pack(n, grid(8, 2, 0.2, 0.2), 0.092, 0.074, 2.6, 2.4, 0.3, 1.0, clamps=4, fin=1.3)

done = []
for name, fn in WEAPONS.items():
    objs = fn(name)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=OUT + name + ".fbx", use_selection=True, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', use_mesh_modifiers=True,
                             path_mode='COPY', embed_textures=False, add_leaf_bones=False, bake_anim=False)
    done.append((name, len(objs)))
print(done)
