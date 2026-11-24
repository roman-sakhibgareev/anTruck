"""Gun families G01-G10 (x1 / x2 / x4 layouts) for the non-rocket weapon rework (Docs/Design/GUN_FAMILIES.md).
Run inside Blender (execute_blender_code: exec(open(path).read())). Low-poly, PS1 style. Same node convention as the R* rockets:
<name>_Yaw (stub, Unity replaces it with the common cradle), <name>_Pitch (origin on the barrel axis), <name>_Muzzle_N (toward -Y),
<name>_Coax_N (coaxial PKT muzzles, ZU-23 only). Multi-barrel layouts follow the M45 quad mount photo: shared cradle,
columns of barrels left/right, an ammo box outside each column."""
import bpy, math

OUT = r"F:\unity\My project\Assets\Models\Weapons" + "\\"
EXPORT = True

ONLY = globals().get("ONLY")   # set before exec to rebuild just some families, e.g. ["G11_Pump"]
for o in list(bpy.data.objects):
    if (o.name.startswith("G0") or o.name.startswith("G1")) and (not ONLY or any(o.name.startswith(q) for q in ONLY)):
        bpy.data.objects.remove(o, do_unlink=True)

def mat(name, color):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name); m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = color
    return m

MATS = [mat("RocketBody", (0.30, 0.34, 0.23, 1)), mat("RocketDark", (0.07, 0.07, 0.08, 1)), mat("RocketAccent", (0.72, 0.70, 0.55, 1))]

class MB:
    """Mesh builder in the pitch frame (x right, zr up, f forward) -> Blender (x, -f, zr)."""
    def __init__(self): self.v = []; self.f = []; self.m = []
    def _add(self, pts):
        base = len(self.v); self.v += [(x, -f, z) for (x, z, f) in pts]; return base
    def box(self, cx, cz, cf, sx, sz, sf, mt=0):
        hx, hz, hf = sx / 2, sz / 2, sf / 2
        b = self._add([(cx + dx * hx, cz + dz * hz, cf + df * hf) for df in (-1, 1) for dz in (-1, 1) for dx in (-1, 1)])
        for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.f.append(tuple(b + i for i in reversed(q))); self.m.append(mt)   # outward-facing winding
    def cyl(self, cx, cz, f0, f1, r0, r1, sides=8, mt=0, cap0=True, cap1=True):
        pts = []
        for f, r in ((f0, r0), (f1, r1)):
            for i in range(sides):
                a = 2 * math.pi * i / sides
                pts.append((cx + math.cos(a) * r, cz + math.sin(a) * r, f))
        b = self._add(pts)
        for i in range(sides):
            j = (i + 1) % sides
            self.f.append((b + i, b + j, b + sides + j, b + sides + i)); self.m.append(mt)
        if cap0: self.f.append(tuple(b + i for i in reversed(range(sides)))); self.m.append(mt)
        if r1 > 0 and cap1: self.f.append(tuple(b + sides + i for i in range(sides))); self.m.append(mt)
    def build(self, name, location):
        me = bpy.data.meshes.new(name); me.from_pydata(self.v, [], self.f); me.update()
        for m in MATS: me.materials.append(m)
        for p, mi in zip(me.polygons, self.m): p.material_index = mi
        ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); ob.location = location
        return ob

AXIS = 1.65

# bore r (barrel radius), reach (muzzle tip forward), jacket (r, len) or None, brake: 'flash' | 'box' | None,
# rec (w, h, len) receiver, box (w, h, len) ammo box, extra: 'clip' (61-K / 2A11 loader), 'coax' (ZU-23 PKT), 'recoil' sleeve
FAMILIES = {
    "G01_Maxim":  dict(r=0.016, reach=0.95, jacket=(0.042, 0.55), brake=None,    rec=(0.13, 0.15, 0.30), box=(0.14, 0.20, 0.26), counts=(2, 4)),
    "G02_DShK":   dict(r=0.020, reach=1.30, jacket=(0.034, 0.45), brake='box',   rec=(0.14, 0.17, 0.36), box=(0.15, 0.22, 0.28), counts=(1, 2, 4)),
    "G03_72K":    dict(r=0.026, reach=1.80, jacket=None,          brake='flash', rec=(0.18, 0.20, 0.50), box=(0.18, 0.24, 0.30), counts=(1, 2, 4), extra='recoil'),
    "G04_KPVT":   dict(r=0.024, reach=1.50, jacket=(0.036, 0.40), brake='flash', rec=(0.15, 0.18, 0.40), box=(0.16, 0.24, 0.30), counts=(1, 2, 4)),
    "G05_61K":    dict(r=0.036, reach=2.30, jacket=None,          brake='box',   rec=(0.22, 0.24, 0.60), box=(0.20, 0.10, 0.40), counts=(1, 2, 4), extra='clip', recoilSleeve=True),
    "G06_ZU23":   dict(r=0.030, reach=1.70, jacket=(0.040, 0.40), brake='flash', rec=(0.18, 0.20, 0.50), box=(0.20, 0.26, 0.32), counts=(1, 2, 4), extra='coax'),
    "G07_ZK453":  dict(r=0.034, reach=2.00, jacket=None,          brake='flash', rec=(0.20, 0.22, 0.56), box=(0.20, 0.24, 0.34), counts=(1, 2, 4), extra='recoil'),
    "G08_S68":    dict(r=0.048, reach=3.40, jacket=None,          brake='box',   rec=(0.28, 0.28, 0.70), box=(0.26, 0.12, 0.42), counts=(1, 2, 4), extra='clip', recoilSleeve=True),
    "G09_AZP23":  dict(r=0.030, reach=1.60, jacket=(0.040, 0.36), brake='flash', rec=(0.18, 0.20, 0.50), box=(0.22, 0.28, 0.34), counts=(1, 2, 4)),
    "G11_Pump":   dict(r=0.022, reach=1.05, jacket=None,          brake=None,    rec=(0.10, 0.14, 0.34), box=(0.10, 0.14, 0.20), counts=(1, 2, 4), extra='pump'),
    "G10_2A11":   dict(r=0.036, reach=2.10, jacket=None,          brake='flash', rec=(0.20, 0.22, 0.56), box=(0.22, 0.28, 0.36), counts=(1, 2, 4), extra='clip'),
}

def barrel(mb, x, z, p):
    r, reach = p["r"], p["reach"]
    rw, rh, rl = p["rec"]
    f0 = 0.0   # receiver front
    mb.box(x, z, f0 - rl / 2, rw, rh, rl, 0)                         # receiver
    mb.box(x, z, f0 - rl - 0.04, rw * 0.8, rh * 0.8, 0.08, 1)         # back plate
    if p.get("recoilSleeve") or p.get("extra") == "recoil":
        mb.cyl(x, z, f0, f0 + reach * 0.30, r * 1.9, r * 1.7, 8, 1)  # recoil sleeve / cradle tube
        start = f0 + reach * 0.30
    else:
        start = f0
    mb.cyl(x, z, start, reach, r, r * 0.92, 8, 1, True, False)          # barrel
    if p["jacket"]:
        jr, jl = p["jacket"]
        mb.cyl(x, z, start, start + jl, jr, jr, 8, 0)                    # cooling jacket
        mb.cyl(x, z, start + jl * 0.55, start + jl * 0.62, jr * 1.15, jr * 1.15, 8, 2)   # accent band
    if p["brake"] == "flash":
        mb.cyl(x, z, reach - 0.12, reach + 0.04, r * 1.7, r * 1.5, 8, 1)
    elif p["brake"] == "box":
        mb.box(x, z, reach - 0.08, r * 4.2, r * 3.2, 0.2, 1)
    if p.get("extra") == "pump":
        # pump-action: tube magazine under the barrel, wooden forend sliding on it, bead sight, loading-port plate
        mb.cyl(x, z - r * 2.7, f0 + 0.02, reach * 0.72, r * 0.85, r * 0.85, 8, 1)                  # tube magazine
        mb.cyl(x, z - r * 2.7, reach * 0.72 - 0.02, reach * 0.72 + 0.03, r * 1.05, r * 1.05, 8, 1)   # tube cap
        mb.box(x, z - r * 2.1, f0 + reach * 0.34, r * 3.6, r * 3.4, reach * 0.30, 2)               # wooden forend
        mb.box(x, z + r + 0.012, reach - 0.02, 0.014, 0.024, 0.03, 1)                              # bead sight
        mb.box(x, z - rh * 0.55, f0 - rl * 0.45, rw * 0.9, 0.03, rl * 0.45, 1)                     # loading port plate
    if p.get("extra") == "clip":
        mb.box(x, z + rh / 2 + 0.07, f0 - rl * 0.45, rw * 0.7, 0.13, rl * 0.7, 2)   # loading clip on top

def build(prefix, p, n):
    name = f"{prefix}_x{n}"
    rw, rh, rl = p["rec"]
    bw, bh, bl = p["box"]
    jr = p["jacket"][0] if p["jacket"] else p["r"] * 1.7
    coax = p.get("extra") == "coax"
    pitch_w = max(rw, jr * 2 + 0.02)
    sx = pitch_w / 2 + 0.03 + (0.08 if coax else 0.0)      # column offset (n >= 2)
    sz = max(rh, jr * 2) / 2 + 0.03                        # row offset (n == 4)
    if n == 1: pos = [(0.0, 0.0)]
    elif n == 2: pos = [(-sx, 0.0), (sx, 0.0)]
    else: pos = [(-sx, sz), (sx, sz), (-sx, -sz), (sx, -sz)]
    mb = MB()
    for (x, z) in pos: barrel(mb, x, z, p)
    cols = sorted(set(x for x, _ in pos))
    colh = (len(pos) // len(cols)) if len(cols) else 1
    bh_total = bh * (1.0 if colh == 1 else 1.6)
    if n >= 2:
        span = sx * 2 + pitch_w
        # Inset the S-68 quad cradle sides inside the receivers to avoid coplanar faces.
        cradle_span = span - 0.04 if prefix == "G08_S68" and n == 4 else span
        mb.box(0, 0, -rl * 0.5, cradle_span, sz * 2 * (1 if n == 4 else 0) + rh * 0.55, rl * 0.6, 1)   # shared cradle block between the columns
        mb.box(0, 0, -rl - 0.12, span * 0.7, max(rh, sz * 2 + rh * 0.6), 0.1, 1)                # rear yoke
    for x in cols:                                              # ammo box outside each column (one box for a single gun, on the left)
        if n == 1 and x != 0: continue
        side = -1 if x <= 0 else 1
        bx = (x + side * (pitch_w / 2 + bw / 2 + 0.012)) if n >= 2 else (-(rw / 2 + bw / 2 + 0.012))
        mb.box(bx, 0, -rl * 0.55, bw, bh_total, bl, 2)
        mb.box(bx, bh_total / 2 + 0.01, -rl * 0.55, bw * 0.9, 0.02, bl * 0.9, 1)
    if n == 1:                                                  # spade grips behind the receiver
        mb.box(0, -rh * 0.3, -rl - 0.1, rw * 0.5, 0.05, 0.16, 1)
    objs = []
    # Yaw stub: tiny disc at the floor (Unity builds the common cradle over it)
    ymb = MB(); ymb.cyl(0, 0, 0, 0.02, 0.2, 0.2, 8, 0)
    # cyl runs along the built frame's f axis; for the stub only its presence matters.
    yaw = ymb.build(name + "_Yaw", (0, 0, 0)); objs.append(yaw)
    pit = mb.build(name + "_Pitch", (0, 0, AXIS)); objs.append(pit)
    def empty(nm, x, z, f):
        e = bpy.data.objects.new(nm, None); bpy.context.scene.collection.objects.link(e)
        e.location = (x, -f, AXIS + z); objs.append(e)
    k = 1
    order = pos if n < 4 else [pos[0], pos[3], pos[1], pos[2]]   # diagonal order for the quad: alternate sides
    for (x, z) in order:
        empty(f"{name}_Muzzle_{k}", x, z, p["reach"] + 0.05); k += 1
    if coax:
        k = 1
        for (x, z) in order:
            side = -1 if x < 0 else 1
            cx = x + side * (jr + 0.035)
            cmb_len = p["reach"] * 0.62
            mb2 = MB(); mb2.cyl(cx, z, 0, cmb_len, 0.011, 0.01, 6, 1, True, False)
            mb2.box(cx, z, -0.12, 0.06, 0.07, 0.24, 0)
            o = mb2.build(f"{name}_PKT_{k}", (0, 0, AXIS)); objs.append(o)
            empty(f"{name}_Coax_{k}", cx, z, cmb_len + 0.02); k += 1
    return name, objs

def export(name, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=OUT + name + ".fbx", use_selection=True, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', use_mesh_modifiers=True,
                             path_mode='COPY', embed_textures=False, add_leaf_bones=False, bake_anim=False)

def run(only=None):
    done = []
    gx = 0.0
    for prefix, p in FAMILIES.items():
        if only and prefix not in only: continue
        for n in p["counts"]:
            name, objs = build(prefix, p, n)
            # lay the models out in a row for inspection (location of the root only, export uses the same objects)
            if EXPORT: export(name, objs)
            for o in objs: o.location.x += gx
            gx += 2.2
            done.append(name)
    print(done)

run(ONLY)
