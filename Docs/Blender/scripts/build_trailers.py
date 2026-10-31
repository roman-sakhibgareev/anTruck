# Builds the gun trailers (Docs/Design/TRAILERS.md) in a separate Blender scene "TrailerV2" and exports them to
# Assets/Resources/Trailer/. Run inside Blender: exec(open(r"<this file>").read()).
# Axes: Blender -Y = Unity forward (+Z), Z up. Root origin = axle ground point (tandem: midway between axles).
# Hierarchy per trailer:
#   <root> (empty)
#     Hitch, Hitch_Rear          empties, NOT sprung (keep the train geometry steady)
#     Axle                       unsprung: axle tubes, leaf springs
#     Wheel_* (L/R, L1/R1/L2/R2) unsprung, origin at the wheel centre (spin pivot)
#     TR_Body, Armor_1..3, Sock_TrailerGun: the sprung part. Unity moves them under a runtime "Body" pivot at Hitch
# Unity rotates Body about the hitch (pitch = heave at the axle) and rolls it (TruckTrailers suspension).
import bpy, bmesh, math
from mathutils import Vector, Matrix

OUT = r"F:\unity\My project\Assets\Resources\Trailer"

sc = bpy.data.scenes.get("TrailerV2") or bpy.data.scenes.new("TrailerV2")
bpy.context.window.scene = sc
for o in list(sc.collection.all_objects):
    bpy.data.objects.remove(o)


def mat(name, rgb, rough=0.8, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    n = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    n.inputs["Base Color"].default_value = (*rgb, 1)
    n.inputs["Roughness"].default_value = rough
    n.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1)
    return m


# Army olive as dark as the truck bodies (Body_GAZ_AA 0.07/0.10/0.06). v2 used 0.125/0.15/0.07, which came out pale
# mint-olive in Unity next to the trucks, with an orange deck. At runtime TruckTrailers repaints Trailer_Olive /
# Trailer_OliveDark with the towing truck's body colour, so these values are the fallback / Blender look.
M = {
    'olive': mat("Trailer_Olive", (0.072, 0.092, 0.05)),
    'olive2': mat("Trailer_OliveDark", (0.042, 0.052, 0.03)),
    'steel': mat("Trailer_Steel", (0.055, 0.055, 0.052), 0.55, 0.5),
    'black': mat("Trailer_Black", (0.015, 0.015, 0.015)),
    'tyre': mat("Trailer_Tyre", (0.02, 0.02, 0.02), 0.95),
    'hub': mat("Trailer_Hub", (0.05, 0.062, 0.035)),
    'wood': mat("Trailer_Wood", (0.075, 0.058, 0.04)),
    'red': mat("Trailer_RedLamp", (0.6, 0.03, 0.02), 0.3),
    'amber': mat("Trailer_Amber", (0.75, 0.38, 0.03), 0.3),
    'white': mat("Trailer_Plate", (0.45, 0.45, 0.42)),
    'armor': mat("Trailer_Armor", (0.06, 0.07, 0.045), 0.7, 0.2),
    'canvas': mat("Trailer_Canvas", (0.10, 0.095, 0.06), 0.95),
    'stripe': mat("Trailer_Stripe", (0.30, 0.28, 0.24)),
}


class MB:
    """Mesh builder: boxes / cylinders / beams with a material each, merged into one mesh object."""

    def __init__(s, name):
        s.name = name
        s.bm = bmesh.new()
        s.mats = []

    def mi(s, key):
        m = M[key]
        if m not in s.mats:
            s.mats.append(m)
        return s.mats.index(m)

    def _paint(s, vs, key):
        idx = s.mi(key)
        for f in {f for v in vs for f in v.link_faces}:
            f.material_index = idx

    def box(s, c, size, key, rot=None):
        vs = bmesh.ops.create_cube(s.bm, size=1.0)['verts']
        T = Matrix.Translation(Vector(c)) @ (rot.to_4x4() if rot else Matrix()) @ Matrix.Diagonal((*size, 1))
        bmesh.ops.transform(s.bm, matrix=T, verts=vs)
        s._paint(vs, key)

    def beam(s, a, b, w, h, key):
        a, b = Vector(a), Vector(b)
        d = b - a
        rot = d.to_track_quat('Y', 'Z').to_matrix()
        s.box((a + b) / 2, (w, d.length, h), key, rot)

    def cyl(s, c, r, depth, key, axis='X', seg=10, r2=None):
        vs = bmesh.ops.create_cone(s.bm, cap_ends=True, segments=seg, radius1=r,
                                   radius2=r2 if r2 is not None else r, depth=depth)['verts']
        rot = {'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(math.pi / 2, 4, 'X'), 'Z': Matrix()}[axis]
        bmesh.ops.transform(s.bm, matrix=Matrix.Translation(Vector(c)) @ rot, verts=vs)
        s._paint(vs, key)

    def arc(s, x, cy, cz, r, width, thick, key, a0=15, a1=165, seg=6):
        """Fender: an arc of boxes in the YZ plane over a wheel at (cy, cz)."""
        for k in range(seg):
            t0 = math.radians(a0 + (a1 - a0) * k / seg)
            t1 = math.radians(a0 + (a1 - a0) * (k + 1) / seg)
            p0 = Vector((x, -math.cos(t0) * r + cy, math.sin(t0) * r + cz))
            p1 = Vector((x, -math.cos(t1) * r + cy, math.sin(t1) * r + cz))
            s.beam(p0, p1, width, thick, key)

    def obj(s, parent=None, origin=(0, 0, 0)):
        bmesh.ops.translate(s.bm, vec=-Vector(origin), verts=s.bm.verts)
        me = bpy.data.meshes.new(s.name)
        s.bm.to_mesh(me)
        s.bm.free()
        for m in s.mats:
            me.materials.append(m)
        o = bpy.data.objects.new(s.name, me)
        sc.collection.objects.link(o)
        place(o, origin, parent)
        return o


def place(o, loc, parent):
    if parent is not None:
        o.parent = parent
        o.location = Vector(loc) - parent_world(parent)
    else:
        o.location = loc


def parent_world(p):
    v = Vector(p.location)
    while p.parent is not None:
        p = p.parent
        v += p.location
    return v


def empty(name, loc, parent=None, size=0.15):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = size
    sc.collection.objects.link(e)
    place(e, loc, parent)
    return e


def wheel(name, c, r, w, parent):
    b = MB(name)
    b.cyl((0, 0, 0), r, w, 'tyre', 'X', 12)
    side = 1 if c[0] > 0 else -1
    b.cyl((side * (w / 2 + 0.005), 0, 0), r * 0.6, 0.03, 'hub', 'X', 10)
    b.cyl((side * (w / 2 + 0.03), 0, 0), r * 0.18, 0.05, 'steel', 'X', 8)
    for k in range(6):  # wheel nuts
        a = k * math.pi / 3
        b.box((side * (w / 2 + 0.025), math.cos(a) * r * 0.36, math.sin(a) * r * 0.36), (0.03, 0.035, 0.035), 'steel')
    for k in range(10):  # tread lugs (also make the spin visible)
        a = k * math.pi / 5
        b.box((0, math.cos(a) * r, math.sin(a) * r), (w * 0.92, 0.07, 0.035), 'tyre', Matrix.Rotation(a + math.pi / 2, 3, 'X'))
    bmesh.ops.translate(b.bm, vec=Vector(c), verts=b.bm.verts)   # built around 0, obj() expects world coords
    return b.obj(parent, c)


def turret_ring(b, c, r):
    """Gun ring on the deck: base disc, raised race, a circle of bolts."""
    x, y, z = c
    b.cyl((x, y, z), r, 0.035, 'olive2', 'Z', 16)
    b.cyl((x, y, z + 0.015), r * 0.86, 0.02, 'steel', 'Z', 16)   # top ~1 cm over the socket: the gun stands on it
    b.cyl((x, y, z + 0.018), r * 0.7, 0.02, 'black', 'Z', 16)
    for k in range(12):
        a = k * math.pi / 6
        b.box((x + math.cos(a) * r * 0.93, y + math.sin(a) * r * 0.93, z + 0.022), (0.04, 0.04, 0.025), 'steel')


def lights(b, y, z, half):
    for sx in (-1, 1):
        b.box((sx * half, y, z), (0.18, 0.05, 0.09), 'red')
        b.box((sx * (half - 0.2), y, z), (0.07, 0.04, 0.07), 'amber')
    b.box((0, y + 0.01, z - 0.13), (0.36, 0.02, 0.13), 'white')


# ------------------------------------------------------------------ small gun trailer
def build_small():
    root = empty("TR_Gun_Trailer", (0, 0, 0), None, 0.3)
    hitch = (0, -2.62, 0.55)
    empty("Hitch", hitch, root)
    empty("Hitch_Rear", (0, 1.55, 0.52), root)
    body = root   # sprung parts sit directly under the root (nested empties break the FBX axis bake); Unity builds the Body pivot
    empty("Sock_TrailerGun", (0, 0.1, 0.69), body)

    b = MB("TR_Body")
    # frame: rails, cross members
    for sx in (-1, 1):
        b.box((sx * 0.42, 0.15, 0.52), (0.1, 2.55, 0.14), 'olive2')
    for y in (-1.05, -0.35, 0.45, 1.3):
        b.box((0, y, 0.52), (0.94, 0.08, 0.1), 'olive2')
    # deck: steel plate + wooden planks (top 0.69 = gun socket)
    b.box((0, 0.15, 0.62), (1.72, 2.5, 0.04), 'olive2')
    for k in range(6):
        b.box((-0.71 + k * 0.284, 0.15, 0.665), (0.26, 2.44, 0.05), 'wood')
    for y in (-0.75, 0.95):   # steel straps across the planks
        b.box((0, y, 0.693), (1.7, 0.07, 0.008), 'steel')
    turret_ring(b, (0, 0.1, 0.675), 0.48)
    # low side boards with a stake pocket rib, front board, tailgate
    for sx in (-1, 1):
        b.box((sx * 0.875, 0.15, 0.74), (0.04, 2.5, 0.16), 'olive')
        for y in (-0.8, 0.15, 1.1):
            b.box((sx * 0.9, y, 0.72), (0.03, 0.05, 0.2), 'olive2')
    b.box((0, -1.08, 0.76), (1.79, 0.05, 0.2), 'olive')
    b.box((0, 1.38, 0.74), (1.79, 0.05, 0.16), 'olive')
    b.box((0, 1.41, 0.74), (1.6, 0.012, 0.035), 'stripe')
    # A-frame drawbar and coupler
    for sx in (-1, 1):
        b.beam((sx * 0.42, -1.05, 0.52), (sx * 0.05, -2.3, 0.55), 0.09, 0.1, 'olive')
    b.box((0, -2.43, 0.55), (0.14, 0.28, 0.12), 'steel')
    b.cyl((0, -2.6, 0.55), 0.075, 0.04, 'steel', 'Z', 10)
    b.beam((0.3, -1.6, 0.53), (-0.3, -1.6, 0.53), 0.06, 0.06, 'olive')
    # jockey wheel swung up along the drawbar (v2 hung it down to the ground) + safety chains
    b.box((0.27, -1.85, 0.56), (0.1, 0.1, 0.1), 'steel')
    b.cyl((0.27, -1.65, 0.6), 0.035, 0.4, 'steel', 'Y', 8)
    b.cyl((0.27, -1.4, 0.6), 0.09, 0.05, 'black', 'X', 10)
    b.box((0.27, -1.97, 0.62), (0.03, 0.16, 0.03), 'black')
    for sx in (-1, 1):
        for k in range(4):
            b.box((sx * (0.07 + k * 0.012), -2.25 - k * 0.07, 0.47 - abs(k - 1.5) * 0.02), (0.025, 0.06, 0.025), 'steel')
    # toolbox under the deck between the rails, side reflectors
    b.box((0, -0.7, 0.4), (0.7, 0.4, 0.22), 'olive2')
    b.box((0, -0.91, 0.4), (0.12, 0.02, 0.05), 'steel')
    for sx in (-1, 1):
        b.box((sx * 0.9, -0.95, 0.74), (0.012, 0.08, 0.05), 'amber')
        b.box((sx * 0.9, 1.25, 0.74), (0.012, 0.08, 0.05), 'red')
    # fenders + mudflaps
    for sx in (-1, 1):
        b.arc(sx * 0.98, 0, 0.42, 0.52, 0.32, 0.03, 'olive')
        # (a 'fender plate' box at z 0.67 used to sit inside the tyre and poke out of its face: removed)
        b.box((sx * 0.98, 0.56, 0.32), (0.3, 0.02, 0.3), 'black')
    # rear bumper, lights, plate, stabiliser legs
    b.box((0, 1.47, 0.48), (1.72, 0.08, 0.1), 'steel')
    lights(b, 1.52, 0.5, 0.72)
    for sx in (-1, 1):   # stabiliser legs wound up (v2 had them almost on the ground)
        b.box((sx * 0.62, 1.32, 0.42), (0.08, 0.08, 0.14), 'steel')
        b.box((sx * 0.62, 1.32, 0.36), (0.05, 0.05, 0.08), 'steel')
        b.box((sx * 0.62, 1.32, 0.31), (0.14, 0.14, 0.02), 'steel')
    # ammo boxes at the front corners, jerrycan at the back
    for sx in (-1, 1):
        b.box((sx * 0.62, -0.86, 0.82), (0.38, 0.3, 0.26), 'olive2')
        b.box((sx * 0.62, -0.86, 0.96), (0.4, 0.32, 0.03), 'olive')
        b.box((sx * 0.62, -1.0, 0.86), (0.08, 0.02, 0.05), 'steel')
    b.box((0.66, 1.12, 0.88), (0.16, 0.32, 0.4), 'olive')
    b.box((0.66, 1.12, 1.1), (0.06, 0.12, 0.04), 'black')
    b.obj(body)

    # armor tiers (TruckTrailers shows Armor_1..N for armor tier N)
    a1 = MB("Armor_1")       # wheel skirts
    for sx in (-1, 1):
        a1.box((sx * 1.16, 0.0, 0.66), (0.03, 1.15, 0.46), 'armor')
        for y in (-0.45, 0.0, 0.45):
            a1.box((sx * 1.18, y, 0.84), (0.02, 0.04, 0.04), 'steel')
    a1.obj(body)
    a2 = MB("Armor_2")       # front glacis over the drawbar, rear plate
    a2.box((0, -1.25, 0.82), (1.8, 0.035, 0.5), 'armor', Matrix.Rotation(math.radians(-35), 3, 'X'))
    a2.box((0, 1.43, 0.86), (1.8, 0.03, 0.22), 'armor')
    a2.obj(body)
    a3 = MB("Armor_3")       # bulwarks along the deck edges
    for sx in (-1, 1):
        a3.box((sx * 0.9, 0.15, 0.95), (0.04, 2.5, 0.34), 'armor')
        a3.box((sx * 0.86, 0.15, 1.13), (0.1, 2.5, 0.03), 'armor')
    a3.obj(body)

    ax = MB("Axle")          # unsprung
    ax.cyl((0, 0, 0.42), 0.05, 1.86, 'steel', 'X', 8)
    for sx in (-1, 1):
        for i, ln in enumerate((0.95, 0.75, 0.55)):
            ax.box((sx * 0.42, 0, 0.44 - i * 0.022), (0.07, ln, 0.02), 'steel')
        ax.box((sx * 0.42, 0, 0.41), (0.1, 0.1, 0.08), 'black')
        ax.beam((sx * 0.6, 0.12, 0.40), (sx * 0.6, 0.3, 0.6), 0.05, 0.05, 'black')
    ax.obj(root, (0, 0, 0))
    wheel("Wheel_L", (-0.98, 0, 0.42), 0.42, 0.26, root)
    wheel("Wheel_R", (0.98, 0, 0.42), 0.42, 0.26, root)
    return root


# ------------------------------------------------------------------ heavy tandem trailer (MLRS, howitzers)
def build_big():
    root = empty("TR_Heavy_Trailer", (0, 0, 0), None, 0.3)
    hitch = (0, -5.0, 0.6)
    empty("Hitch", hitch, root)
    empty("Hitch_Rear", (0, 3.45, 0.62), root)
    body = root   # sprung parts sit directly under the root (nested empties break the FBX axis bake); Unity builds the Body pivot
    empty("Sock_TrailerGun", (0, 0.45, 1.05), body)
    R, AX = 0.5, 0.75          # wheel radius, axle offset from the centre

    b = MB("TR_Body")
    for sx in (-1, 1):
        b.box((sx * 0.5, 0.0, 0.84), (0.14, 6.4, 0.22), 'olive2')
        b.box((sx * 0.5, 0.0, 0.95), (0.3, 6.4, 0.03), 'olive2')
    for y in (-3.1, -2.0, -0.9, 0.0, 0.9, 2.0, 3.1):
        b.box((0, y, 0.86), (1.0, 0.1, 0.16), 'olive2')
    for y in (-2.6, -1.4, 1.4, 2.6):
        b.beam((-0.5, y, 0.93), (-1.18, y, 0.95), 0.08, 0.08, 'olive2')
        b.beam((0.5, y, 0.93), (1.18, y, 0.95), 0.08, 0.08, 'olive2')
    b.box((0, 0.0, 0.985), (2.4, 6.5, 0.05), 'olive2')
    for k in range(8):
        b.box((-1.05 + k * 0.3, 0.0, 1.025), (0.28, 6.42, 0.04), 'wood')
    for y in (-2.2, -1.1, 1.6, 2.4):   # steel straps across the planks
        b.box((0, y, 1.049), (2.36, 0.08, 0.008), 'steel')
    turret_ring(b, (0, 0.45, 1.035), 0.7)
    for sx in (-1, 1):   # side marker reflectors
        for y in (-2.8, 0.0, 2.9):
            b.box((sx * 1.23, y, 1.13), (0.012, 0.08, 0.05), 'amber' if y < 2 else 'red')
    for sx in (-1, 1):
        b.box((sx * 1.21, 0.0, 1.08), (0.04, 6.5, 0.16), 'olive')
        b.box((sx * 1.235, 0.0, 1.08), (0.012, 6.3, 0.035), 'stripe')
    b.box((0, 3.26, 1.08), (2.46, 0.05, 0.16), 'olive')
    # headboard with a tarp-covered reload rack
    b.box((0, -3.2, 1.35), (2.46, 0.08, 0.7), 'olive')
    b.box((0, -2.75, 1.32), (2.1, 0.75, 0.55), 'canvas')
    for x in (-0.7, 0.0, 0.7):
        b.box((x, -2.75, 1.6), (0.05, 0.78, 0.04), 'black')
    # A-frame drawbar dropping to the coupler
    for sx in (-1, 1):
        b.beam((sx * 0.5, -3.2, 0.82), (sx * 0.06, -4.7, 0.6), 0.12, 0.14, 'olive')
    b.box((0, -4.82, 0.6), (0.18, 0.32, 0.16), 'steel')
    b.cyl((0, -4.98, 0.6), 0.09, 0.05, 'steel', 'Z', 10)
    b.beam((0.42, -3.75, 0.74), (-0.42, -3.75, 0.74), 0.08, 0.08, 'olive')
    # jockey wheel swung up along the drawbar, safety chains
    b.box((0.33, -4.15, 0.66), (0.12, 0.12, 0.12), 'steel')
    b.cyl((0.33, -3.9, 0.7), 0.045, 0.5, 'steel', 'Y', 8)
    b.cyl((0.33, -3.62, 0.7), 0.11, 0.06, 'black', 'X', 10)
    for sx in (-1, 1):
        for k in range(5):
            b.box((sx * (0.09 + k * 0.012), -4.55 - k * 0.07, 0.5 - abs(k - 2) * 0.02), (0.03, 0.065, 0.03), 'steel')
    # spare wheel under the front
    b.cyl((0, -1.9, 0.62), R, 0.3, 'tyre', 'Z', 12)
    b.cyl((0, -1.9, 0.62), R * 0.6, 0.32, 'hub', 'Z', 10)
    # tandem fenders, mudflaps
    for sx in (-1, 1):
        b.box((sx * 1.02, 0.0, 1.15), (0.42, 2.8, 0.04), 'olive')
        b.box((sx * 1.22, 0.0, 1.06), (0.03, 2.8, 0.16), 'olive')
        b.box((sx * 1.02, AX + 0.62, 0.42), (0.4, 0.02, 0.42), 'black')
    # four outrigger jacks (stowed) like an MLRS carrier
    for sx in (-1, 1):
        for y in (-2.3, 2.5):
            b.box((sx * 1.22, y, 0.86), (0.18, 0.18, 0.2), 'steel')
            b.box((sx * 1.22, y, 0.68), (0.1, 0.1, 0.2), 'steel')     # wound up: v2 legs hung to 0.29 m
            b.box((sx * 1.22, y, 0.57), (0.28, 0.28, 0.03), 'steel')
    # rear bumper, lights, plate
    b.box((0, 3.36, 0.72), (2.3, 0.1, 0.12), 'steel')
    lights(b, 3.42, 0.76, 1.0)
    # crates and cans along the rear
    for sx in (-1, 1):
        b.box((sx * 0.85, 2.75, 1.22), (0.5, 0.5, 0.36), 'olive2')
        b.box((sx * 0.85, 2.75, 1.41), (0.52, 0.52, 0.03), 'olive')
    for x in (-0.15, 0.15):
        b.box((x, 3.05, 1.24), (0.16, 0.3, 0.4), 'olive')
    b.obj(body)

    a1 = MB("Armor_1")       # skirts over the bogie
    for sx in (-1, 1):
        a1.box((sx * 1.27, 0.0, 0.85), (0.035, 3.2, 0.55), 'armor')
        for y in (-1.2, -0.4, 0.4, 1.2):
            a1.box((sx * 1.29, y, 1.07), (0.02, 0.04, 0.04), 'steel')
    a1.obj(body)
    a2 = MB("Armor_2")       # front glacis, rear plate
    a2.box((0, -3.45, 1.15), (2.5, 0.04, 0.7), 'armor', Matrix.Rotation(math.radians(-35), 3, 'X'))
    a2.box((0, 3.38, 1.15), (2.5, 0.04, 0.3), 'armor')
    a2.obj(body)
    a3 = MB("Armor_3")       # bulwarks along the deck
    for sx in (-1, 1):
        a3.box((sx * 1.24, 0.0, 1.35), (0.05, 6.5, 0.45), 'armor')
        a3.box((sx * 1.2, 0.0, 1.58), (0.13, 6.5, 0.035), 'armor')
    a3.obj(body)

    ax = MB("Axle")
    for y in (-AX, AX):
        ax.cyl((0, y, R), 0.06, 2.0, 'steel', 'X', 8)
    for sx in (-1, 1):
        for i, ln in enumerate((2.0, 1.7, 1.4)):
            ax.box((sx * 0.5, 0, 0.66 - i * 0.025), (0.08, ln, 0.024), 'steel')
        ax.box((sx * 0.5, 0, 0.7), (0.14, 0.2, 0.12), 'black')
    ax.obj(root, (0, 0, 0))
    for i, y in enumerate((-AX, AX)):
        wheel("Wheel_L%d" % (i + 1), (-1.02, y, R), R, 0.34, root)
        wheel("Wheel_R%d" % (i + 1), (1.02, y, R), R, 0.34, root)
    return root


def export(root, name):
    objs = [root] + list(root.children_recursive)
    vl = bpy.context.view_layer
    for o in list(vl.objects):
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    vl.objects.active = root
    bpy.ops.export_scene.fbx(filepath=OUT + "\\" + name + ".fbx", use_selection=True, object_types={'MESH', 'EMPTY'},
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)


def clear():
    for o in list(sc.collection.all_objects):
        bpy.data.objects.remove(o)


# Object names are unique per .blend: the two trailers share node names (Hitch, Body, ...), so they are built
# one at a time. WHICH = "small" / "big" builds one (kept for a look); DO_EXPORT = True exports both.
if globals().get("DO_EXPORT"):
    for fn, name in ((build_small, "TR_Gun_Trailer"), (build_big, "TR_Heavy_Trailer")):
        clear()
        r = fn()
        bpy.context.view_layer.update()
        export(r, name)
        print("exported", name)
else:
    r = build_big() if globals().get("WHICH") == "big" else build_small()
    print("tris", r.name, sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in r.children_recursive if o.type == 'MESH'))
