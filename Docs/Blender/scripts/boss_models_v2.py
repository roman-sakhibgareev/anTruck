"""Boss models v2 (Docs/Blender/BOSS_MODELS_BRIEF.md, section "v2 style").
Headless only (reset uses read_factory_settings, never run it in the live MCP session):
  blender.exe -b --factory-startup --python boss_models_v2.py -- [B1..B6] [render] [hide=Mod_X] [noexport]
Reuses the v1 plumbing (Part / Marker / finalize / export) from boss_models_a.py; every body is rebuilt here:
flat-shaded low-poly facets, one big silhouette, 2-3 large mutations, no joint balls / collars / spike spam.
World coords: model faces -Y, Z up, the creature's LEFT is +X. Same node names, pivots and markers as v1."""
import bpy, math, sys, os, random
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import boss_models_a as H

V = Vector
Part, Marker, vlerp, catmull = H.Part, H.Marker, H.vlerp, H.catmull
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW_DIR = os.environ.get("BOSS_PREVIEW", r"C:\Users\GigaPC\AppData\Local\Temp\boss_v2_previews") + "\\"
FLAT = False   # smooth flag: everything is flat-shaded (PS1 facets)


def S(v, sx):
    v = V(v); return V((v.x * sx, v.y, v.z))


def theme(a, b, flesh, bone, dark, eye, core, accent):
    H.setup_materials({"Chitin_A": a, "Chitin_B": b, "Flesh": flesh, "Bone": bone, "Dark": dark,
                       "Glow_Eye": (*eye, 1.5), "Glow_Core": (*core, 1.8), "Accent": accent})   # >2 saturates to white in game


def reset():
    H.reset_scene()
    random.seed(11)


# ---------------------------------------------------------------------------------------------------------------
# shape helpers (all flat)
# ---------------------------------------------------------------------------------------------------------------
def blob(p, c, r, m="Chitin_A", segs=7, rings=5, **kw):
    return p.ellipsoid(c, r, m=m, smooth=FLAT, segs=segs, rings=rings, **kw)


def tube(p, pts, radii, m="Chitin_A", sides=5, n=None, caps=("point", "point"), sq=2.0, **kw):
    n = n or len(pts)
    n = max(n, 2 + sum(1 for c in caps if c == "point"))   # point caps eat a ring each
    return p.loft(pts, radii, sides=sides, m=m, smooth=FLAT, caps=caps, n=n, sq=sq, **kw)


def horn(p, base, tip, r, m="Bone", curve=None, sides=4):
    return p.spike(base, tip, r, m=m, sides=sides, curve=curve, smooth=FLAT, n=3)


def leg2(name, parent, hip, knee, foot, r_hip, r_knee, m="Chitin_A", m2="Chitin_B", sides=5, foot_r=None, blade=None, inset=0.5):
    """Two segments, no joint balls: the upper segment starts inside the body (inset) and overlaps the knee;
    the lower one tapers to a claw tip on the ground. blade=(length, width): a flat bone blade instead of the tip."""
    hip, knee, foot = V(hip), V(knee), V((foot[0], foot[1], 0.0))
    d = (knee - hip).normalized()
    up = Part(name, hip, parent)
    tube(up, [hip - d * r_hip * inset, vlerp(hip, knee, 0.4), knee + d * r_knee * 0.45],
         [(r_hip * 0.95, r_hip * 0.85), (r_hip * 1.1, r_hip), (r_knee * 1.05, r_knee)], m=m, sides=sides, caps=("flat", "flat"))
    low = Part(name + "_Low", knee, up)
    d2 = (foot - knee).normalized()
    fr = foot_r if foot_r is not None else r_knee * 0.35
    if blade:
        bl, bw = blade
        tip = foot
        mid = vlerp(knee, tip, 0.35)
        tube(low, [knee - d2 * r_knee * 0.4, mid], [(r_knee * 0.9, r_knee * 0.85), (r_knee * 0.8, r_knee * 0.7)], m=m2, sides=sides, caps=("flat", "flat"))
        # flat blade: a thin wedge from 'mid' to the tip, wide side facing outwards
        side = d2.cross(V((0, 0, 1))).normalized()
        if side.length < 0.1: side = V((1, 0, 0))
        out = side.cross(d2).normalized()
        a = mid; b = vlerp(mid, tip, 0.45) + out * bw; c = tip
        low.slab([a - out * bw * 0.2, b, c, vlerp(mid, tip, 0.6) - out * bw * 0.25], bw * 0.18, m="Bone")
    else:
        tube(low, [knee - d2 * r_knee * 0.4, vlerp(knee, foot, 0.3), vlerp(knee, foot, 0.8), foot + V((0, 0, fr * 0.2))],
             [(r_knee * 0.9, r_knee * 0.85), (r_knee * 0.95, r_knee * 0.85), (r_knee * 0.5, r_knee * 0.45), (fr, fr)], m=m2, sides=sides, caps=("flat", "point"))
    return up, low


def bands(p, c, r, ys, m="Chitin_A", th=0.12, push=1.04, sides=9):
    """chitin bands wrapped around an ellipsoid (c, r) at local y offsets ys (fractions -1..1 of r.y)."""
    for f in ys:
        k = math.sqrt(max(0.05, 1 - f * f))
        y = c[1] + f * r[1]
        p.loft([(c[0], y - th, c[2]), (c[0], y + th, c[2])], [(r[0] * k * push, r[2] * k * push)] * 2, sides=sides, m=m, smooth=FLAT,
               caps=("flat", "flat"), n=2, sidehint=(1, 0, 0))


def plate(p, c, r, m="Chitin_B", rot=None, top_only=0.55, segs=8):
    """dome-shaped armour plate: upper part of a flattened ellipsoid."""
    return p.ellipsoid(c, r, m=m, smooth=FLAT, segs=segs, rings=4, rot=rot, bottom_cut=top_only)


# ---------------------------------------------------------------------------------------------------------------
# B2 SPITTER (blue): spindly legs under a hugely swollen acid gaster, long segmented S-neck, funnel mouth
# ---------------------------------------------------------------------------------------------------------------
def build_B2():
    reset()
    theme((0.06, 0.09, 0.18), (0.12, 0.2, 0.36), (0.42, 0.3, 0.45), (0.78, 0.82, 0.85), (0.02, 0.03, 0.05),
          (0.35, 0.9, 1.0), (0.3, 0.75, 1.0), (0.12, 0.45, 0.95))
    # thorax: a hunched, angular armoured block leaning forward (the "shoulders" carrying the neck)
    BC = V((0, 0.2, 3.0))
    body = Part("Body", BC)
    tube(body, [(0, -2.0, 3.7), (0, -0.7, 3.5), (0, 0.8, 3.1), (0, 2.0, 2.9)],
         [(1.1, 1.0), (1.7, 1.5), (1.5, 1.3), (0.85, 0.8)], m="Chitin_A", sides=7, n=5, sq=2.6)
    plate(body, (0, -0.6, 4.2), (1.5, 1.9, 0.9), m="Chitin_B")            # dorsal shield
    plate(body, (0, 1.0, 3.95), (1.15, 1.0, 0.6), m="Chitin_B")
    for i, y in enumerate((-1.2, -0.2, 0.8)):                               # three dorsal spikes, the only ones on the thorax
        horn(body, (0, y, 4.75 - 0.15 * i), (0, y + 0.6, 5.7 - 0.3 * i), 0.22, curve=(0, 0.2, 0))
    blob(body, (1.75, 0.1, 3.7), (0.45, 0.9, 0.6), m="Flesh", segs=6, rings=4)    # sockets under the side sacs
    blob(body, (-1.65, 0.6, 3.7), (0.45, 0.8, 0.6), m="Flesh", segs=6, rings=4)

    # gaster: the swollen acid bag, bigger than the rest of the body; its armour plates are stretched apart
    # and the bright membrane bulges between them
    gas = Part("Gaster", (0, 2.1, 3.0), body)
    GC, GR = V((0, 4.5, 3.6)), V((2.4, 3.0, 2.4))
    tube(gas, [(0, 1.7, 3.1), (0, 2.6, 3.25)], [(0.7, 0.65), (1.1, 1.0)], m="Chitin_A", sides=6, caps=("point", "flat"))   # petiole
    blob(gas, GC, GR, m="Accent", segs=10, rings=7)
    for i, (f, w) in enumerate(((-0.62, 0.5), (-0.15, 0.55), (0.33, 0.5), (0.76, 0.35))):        # segment rings, membrane between
        k = math.sqrt(max(0.05, 1 - f * f))
        blob(gas, (0, GC[1] + f * GR[1], GC[2]), (GR[0] * k * 1.13, w, GR[2] * k * 1.13), m="Chitin_A", segs=10, rings=4)
    plate(gas, (0, 4.6, 1.75), (1.9, 2.6, 0.7), m="Chitin_B", rot=(math.pi, 0, 0))                  # belly plate
    for c, r in (((1.9, 3.7, 4.3), 0.3), ((-2.1, 4.9, 3.4), 0.28), ((1.6, 5.9, 3.0), 0.25)):
        blob(gas, c, r, m="Glow_Core", segs=5, rings=3)                     # acid glowing through the skin
    blob(gas, (0, 4.3, 5.6), (1.2, 1.4, 0.45), m="Flesh", segs=7, rings=4)  # socket under the back sac
    horn(gas, (0, 7.2, 3.3), (0, 8.2, 2.6), 0.4, m="Bone", curve=(0, 0.1, 0.3))   # sting

    # back sac (module): a glowing acid bladder bursting out of the gaster top
    sb = Part("Mod_SacBack", (0, 4.3, 5.6), gas)
    blob(sb, (0, 4.2, 6.1), (1.3, 1.6, 1.0), m="Accent", segs=9, rings=6)
    blob(sb, (0, 4.2, 6.75), (0.6, 0.7, 0.42), m="Glow_Core", segs=7, rings=3)
    plate(sb, (0, 4.95, 6.3), (1.05, 0.55, 0.75), m="Chitin_A", segs=8)
    plate(sb, (0, 3.45, 6.3), (1.0, 0.5, 0.7), m="Chitin_A", segs=8)
    Marker("Mark_Core", (0, 4.2, 6.6), sb)

    # side sacs: pendulous teardrop bags hanging from the shoulders; the right one is torn and drips acid
    def bag(name, top, length, r, burst):
        p = Part(name, top, body)
        t = V(top); bot = t + V((0.55 if t.x > 0 else -0.55, 0.0, -length))
        tube(p, [t, vlerp(t, bot, 0.55), bot], [(r * 0.5, r * 0.5), (r, r * 1.1), (r * 0.6, r * 0.6)], m="Accent", sides=8, n=5, caps=("flat", "round"))
        plate(p, t + V((0.25 if t.x > 0 else -0.25, 0, -0.1)), (r * 0.8, r * 0.9, r * 0.5), m="Chitin_A", segs=7)   # shoulder cap
        blob(p, vlerp(t, bot, 0.6) + V((0.5 if t.x > 0 else -0.5, -0.2, 0)), r * 0.35, m="Glow_Core", segs=5, rings=3)
        if burst:
            hole = vlerp(t, bot, 0.75) + V((-r * 0.9, -0.1, 0))
            blob(p, hole, (0.25, 0.45, 0.4), m="Glow_Core", segs=6, rings=4)
            tube(p, [hole, hole + V((-0.25, -0.1, -0.9)), hole + V((-0.3, -0.15, -1.8))], [(0.16, 0.16), (0.11, 0.11), (0.0, 0.0)], m="Glow_Core", sides=4, caps=("flat", "point"))
        return p
    bag("Mod_SacL", (1.9, 0.0, 3.9), 2.2, 0.95, False)
    bag("Mod_SacR", (-1.8, 0.6, 3.9), 1.9, 0.85, True)

    # neck: S-curve, segmented by alternating radii in one loft per joint
    n1 = Part("Neck_1", (0, -1.8, 3.8), body)
    tube(n1, [(0, -1.4, 3.6), (0, -2.1, 4.6), (0, -2.3, 5.6)], [0.7, 0.55, 0.66, 0.5, 0.6, 0.48, 0.55], m="Chitin_A", sides=6, n=7, caps=("flat", "flat"))
    plate(n1, (0, -2.0, 4.9), (0.55, 0.7, 0.45), m="Chitin_B", segs=6)
    n2 = Part("Neck_2", (0, -2.3, 5.6), n1)
    tube(n2, [(0, -2.3, 5.4), (0, -2.6, 6.2), (0, -3.1, 6.7)], [0.55, 0.42, 0.52, 0.4, 0.48], m="Chitin_A", sides=6, n=5, caps=("flat", "flat"))
    for i, (c, r) in enumerate([((-0.45, -2.6, 6.1), 0.2), ((-0.5, -2.45, 5.8), 0.14), ((-0.42, -2.75, 6.35), 0.11)]):
        Part("Eye_%02d" % (i + 5), c, n2).eye(c, r, segs=5, rings=3)          # spare eye cluster on the neck

    # head: bulb + wide funnel mouth (the acid gun), asymmetric eyes
    head = Marker("Head", (0, -3.0, 6.6), n2)
    mh = Part("Mod_Head", (0, -3.0, 6.6), head)
    blob(mh, (0, -3.5, 6.9), (1.0, 1.25, 0.9), m="Chitin_A", segs=8, rings=5)
    plate(mh, (0, -3.3, 7.3), (0.85, 1.0, 0.5), m="Chitin_B", segs=7)
    # funnel: flares open towards -Y
    tube(mh, [(0, -4.1, 6.75), (0, -4.7, 6.7), (0, -5.25, 6.62)], [(0.6, 0.55), (0.85, 0.8), (1.25, 1.15)], m="Chitin_B", sides=8, caps=("flat", "flat"))
    blob(mh, (0, -5.05, 6.62), (1.0, 0.15, 0.95), m="Glow_Core", segs=8, rings=3)   # acid in the throat
    for a in range(6):                                                              # ring of teeth on the lip
        ang = a * 2 * math.pi / 6 + 0.3
        b = V((math.cos(ang) * 1.15, -5.2, 6.62 + math.sin(ang) * 1.05))
        horn(mh, b, b + V((-math.cos(ang) * 0.3, -0.45, -math.sin(ang) * 0.3)), 0.11)
    for i, (c, r) in enumerate([((0.75, -4.0, 7.3), 0.26), ((0.45, -4.15, 7.6), 0.15), ((-0.7, -4.05, 7.25), 0.12), ((-0.85, -3.7, 7.5), 0.09)]):
        Part("Eye_%02d" % (i + 1), c, mh).eye(c, r, segs=5, rings=3)
    horn(mh, (0.35, -3.0, 7.6), (0.8, -2.7, 8.4), 0.16, curve=(0.1, 0.1, 0.0))     # one antenna-horn, the other broken
    horn(mh, (-0.35, -3.0, 7.6), (-0.6, -3.0, 7.95), 0.14)
    tg = Part("Tongue", (0, -4.7, 6.4), mh)
    tube(tg, [(0, -4.7, 6.4), (0, -5.3, 6.1), (0, -5.5, 5.3), (0, -5.3, 4.6)], [(0.26, 0.12), (0.2, 0.1), (0.14, 0.07), (0.02, 0.02)], m="Flesh", sides=5, n=6, caps=("flat", "point"))
    Marker("Mark_Mouth", (0, -5.3, 6.62), mh)
    Marker("Mark_Top", (0, 0.2, 8.4), body)

    # vestigial arms under the neck
    for sx, nm, sc in ((1, "Arm_L", 1.0), (-1, "Arm_R", 0.7)):
        sh = V((sx * 0.8, -1.9, 2.7)); el = sh + V((sx * 0.45, -0.8, -0.5)) * sc; hand = el + V((-sx * 0.1, -0.8, 0.5)) * sc
        a = Part(nm, sh, body)
        tube(a, [sh - V((sx * 0.2, -0.2, 0)), el], [(0.22, 0.2), (0.15, 0.14)], m="Chitin_B", sides=5, caps=("flat", "point"))
        lw = Part(nm + "_Low", el, a)
        tube(lw, [el, hand], [(0.15, 0.14), (0.08, 0.08)], m="Chitin_A", sides=5, caps=("point", "flat"))
        horn(lw, hand, hand + V((sx * 0.15, -0.55, 0.15)) * sc, 0.09)
        horn(lw, hand, hand + V((-sx * 0.2, -0.45, -0.05)) * sc, 0.07)

    # spindly legs, knees high above the body line (too weak for the weight)
    specs = {
        "Leg_L1": ((1.1, -1.1, 2.7), (3.2, -2.2, 4.6), (3.6, -3.0, 0), 0.3, 0.22),
        "Leg_L2": ((1.1, 1.4, 2.6), (3.3, 2.4, 4.3), (3.7, 3.3, 0), 0.3, 0.22),
        "Leg_R1": ((-1.1, -1.1, 2.7), (-2.6, -2.8, 3.6), (-2.6, -1.4, 0), 0.28, 0.2),      # bent the wrong way
        "Leg_R2": ((-1.1, 1.4, 2.6), (-3.4, 3.2, 4.8), (-2.5, 3.6, 0), 0.28, 0.2),
    }
    for nm, (h, k, f, rh, rk) in specs.items():
        up, low = leg2(nm, body, h, k, f, rh * 1.45, rk * 1.5, sides=5, foot_r=0.08)
        sx = 1 if h[0] > 0 else -1
        horn(up, V(k) + V((0, 0, 0.1)), V(k) + V((sx * 0.25, 0.1, 1.0)), 0.2)      # knee spur
    return H.finalize("B2_Spitter")


# ---------------------------------------------------------------------------------------------------------------
# B1 IRONBACK (green): a low armoured wedge; one huge cracked front shield with a ram horn, a pillar leg
# ---------------------------------------------------------------------------------------------------------------
def build_B1():
    reset()
    theme((0.035, 0.06, 0.03), (0.16, 0.27, 0.09), (0.42, 0.17, 0.14), (0.8, 0.77, 0.6), (0.02, 0.025, 0.02),
          (0.6, 1.0, 0.2), (0.4, 1.0, 0.15), (0.35, 0.95, 0.1))
    body = Part("Body", (0, 0, 1.6))
    # carapace: wide flat hull, belly dark
    tube(body, [(0, -2.9, 1.65), (0, -1.5, 1.75), (0, 0.4, 1.7), (0, 1.6, 1.55)],
         [(1.6, 0.75), (2.05, 0.95), (2.0, 0.95), (1.5, 0.75)], m="Chitin_A", sides=8, n=5, sq=3.0, caps=("flat", "flat"))
    plate(body, (0, -1.3, 2.25), (1.7, 1.6, 0.55), m="Chitin_B", segs=8)            # pronotum
    plate(body, (0, -0.3, 0.95), (1.6, 2.3, 0.35), m="Dark", rot=(math.pi, 0, 0))    # belly
    blob(body, (0, -2.95, 1.95), (1.3, 0.35, 0.5), m="Flesh", segs=6, rings=4)       # socket behind the shield
    for sx in (1, -1):
        blob(body, (sx * 2.0, -0.3, 1.9), (0.25, 2.0, 0.35), m="Flesh", segs=6, rings=4)   # skirt sockets
    horn(body, (1.6, -2.4, 2.0), (2.6, -2.9, 3.0), 0.35, curve=(0.2, 0, 0.2), sides=5)    # one shoulder horn (left)

    # head: small, hidden under the shield; eyes cluster on the sides
    head = Part("Head", (0, -3.1, 1.6), body)
    blob(head, (0, -3.7, 1.45), (0.95, 0.75, 0.55), m="Chitin_B", segs=7, rings=4)
    for i, (c, r) in enumerate([((0.75, -4.05, 1.65), 0.2), ((0.95, -3.7, 1.5), 0.14), ((0.62, -4.25, 1.4), 0.1),
                                ((-0.78, -4.0, 1.6), 0.15), ((-0.95, -3.65, 1.45), 0.1), ((-0.55, -4.25, 1.75), 0.08)]):
        Part("Eye_%02d" % (i + 1), c, head).eye(c, r, segs=5, rings=3)
    for sx, ln in ((1, 1.5), (-1, 0.95)):                                               # one mandible longer
        hinge = V((sx * 0.45, -4.1, 1.25))
        p = Part("Mandible_L" if sx > 0 else "Mandible_R", hinge, head)
        tube(p, [hinge + V((0, 0.2, 0)), hinge + V((sx * 0.45, -ln * 0.45, -0.05)), hinge + V((-sx * 0.15, -ln, 0.05))],
             [(0.24, 0.18), (0.2, 0.14), (0.02, 0.02)], m="Bone", sides=5, caps=("flat", "point"))
    Marker("Mark_Mouth", (0, -4.5, 1.3), head)

    # gaster under the elytra: dark ribbed, glowing core between the wing cases
    gas = Part("Gaster", (0, 1.2, 1.9), body)
    blob(gas, (0, 2.5, 1.75), (1.8, 2.0, 0.95), m="Chitin_B", segs=9, rings=5)
    blob(gas, (0, 2.6, 2.45), (0.55, 1.6, 0.35), m="Glow_Core", segs=6, rings=3)
    horn(gas, (0, 4.3, 1.6), (0, 5.0, 1.2), 0.3, m="Dark")
    Marker("Mark_Core", (0, 2.7, 2.62), gas)
    Marker("Mark_Top", (0, 0.0, 4.2), body)

    # front shield: one huge curved slab with a glowing crack and a notched lower edge
    sh = Part("Mod_PlateFront", (0, -2.7, 2.7), body)
    tube(sh, [(0, -2.5, 2.9), (0, -3.4, 3.15), (0, -4.2, 2.8), (0, -4.6, 2.0)], [(2.0, 0.24), (2.3, 0.26), (2.1, 0.24), (1.5, 0.2)],
         m="Chitin_B", sides=6, n=6, sq=3.5, sidehint=(1, 0, 0), caps=("flat", "flat"))
    tube(sh, [(0.2, -2.7, 3.12), (0, -3.4, 3.42), (-0.1, -4.1, 3.1)], [(1.5, 0.12), (1.65, 0.13), (1.4, 0.12)],
         m="Chitin_A", sides=6, n=4, sq=3.5, sidehint=(1, 0, 0), caps=("flat", "flat"))
    crack = [(0.9, -2.9, 3.35), (0.5, -3.4, 3.5), (0.75, -3.8, 3.35), (0.35, -4.25, 3.0)]   # glowing seam
    tube(sh, crack, [(0.09, 0.05)] * 4, m="Glow_Core", sides=4, caps=("point", "point"))
    for x in (-1.3, -0.5, 0.6, 1.4):                                                    # lower edge teeth
        horn(sh, (x, -4.55, 2.05), (x * 1.05, -4.85, 1.45), 0.18, sides=4)
    # ram horn: one massive bone horn sweeping up from the shield
    hr = Part("Mod_Horn", (0, -4.2, 2.45), body)
    tube(hr, [(0, -4.0, 2.5), (0, -4.8, 2.6), (0, -5.4, 3.2), (0, -5.5, 4.1)], [(0.55, 0.5), (0.45, 0.42), (0.28, 0.26), (0.0, 0.0)],
         m="Bone", sides=6, n=6, caps=("flat", "point"))
    # side skirts: angled armour slabs with one accent stripe
    for sx, nm in ((1, "Mod_PlateL"), (-1, "Mod_PlateR")):
        p = Part(nm, (sx * 2.0, 0.0, 2.7), body)
        L = 2.6 if sx > 0 else 2.2
        tube(p, [(sx * 2.05, -L, 2.3), (sx * 2.5, -L * 0.3, 2.25), (sx * 2.5, L * 0.4, 2.15), (sx * 2.1, L, 2.05)],
             [(0.75, 0.16), (0.85, 0.18), (0.85, 0.18), (0.6, 0.15)], m="Chitin_A", sides=4, n=5, sq=3.0, sidehint=(sx * 0.4, 0, -1), caps=("flat", "flat"))
        tube(p, [(sx * 2.55, -L * 0.7, 2.45), (sx * 2.75, 0, 2.35), (sx * 2.55, L * 0.7, 2.25)], [(0.08, 0.06)] * 3, m="Accent", sides=4, caps=("point", "point"))
    # elytra: two domed wing cases, parted at the rear to show the glowing core
    ely = Part("Mod_Elytra", (0, 0.5, 2.7), body)
    for sx in (1, -1):
        tube(ely, [(sx * 0.85, 0.3, 2.75), (sx * 1.15, 1.6, 3.05), (sx * 1.25, 3.0, 2.9), (sx * 1.05, 4.1, 2.25)],
             [(0.95, 0.28), (1.1, 0.32), (1.05, 0.3), (0.6, 0.18)], m="Chitin_B", sides=6, n=6, sq=2.6, caps=("flat", "point"))
        tube(ely, [(sx * 0.6, 0.6, 3.25), (sx * 0.75, 2.0, 3.4), (sx * 0.7, 3.4, 3.15)], [(0.07, 0.05)] * 3, m="Accent", sides=4, caps=("point", "point"))

    # legs: left front a massive pillar, right front a withered stub; the rest thick angular chitin
    specs = {
        "Leg_L1": ((1.8, -2.0, 1.6), (2.7, -2.2, 2.2), (2.9, -2.3, 0), 0.75, 0.7),
        "Leg_R1": ((-1.6, -2.0, 1.15), (-2.1, -2.3, 0.9), (-2.4, -2.7, 0), 0.22, 0.16),
        "Leg_L2": ((1.8, -0.4, 1.35), (3.0, -0.4, 2.3), (3.3, -0.5, 0), 0.5, 0.42),
        "Leg_R2": ((-1.8, -0.4, 1.35), (-3.0, -0.5, 2.25), (-3.25, -0.55, 0), 0.48, 0.4),
        "Leg_L3": ((1.7, 1.5, 1.35), (2.9, 2.1, 2.2), (3.2, 3.0, 0), 0.48, 0.4),
        "Leg_R3": ((-1.7, 1.5, 1.35), (-2.85, 2.1, 2.15), (-3.15, 3.0, 0), 0.48, 0.4),
    }
    for nm, (h, k, f, rh, rk) in specs.items():
        sides = 6 if nm == "Leg_L1" else 5
        up, low = leg2(nm, body, h, k, f, rh, rk, sides=sides, foot_r=0.55 if nm == "Leg_L1" else None)
        if nm == "Leg_L1":
            # pillar foot: a wide hoof slab with bone claws
            blob(low, (2.9, -2.3, 0.3), (0.85, 0.85, 0.35), m="Chitin_B", segs=6, rings=3)
            for a in range(3):
                an = a * 0.6 - 0.6
                b = V((2.9 + math.sin(an) * 0.6, -2.3 - math.cos(an) * 0.6, 0.25))
                horn(low, b, b + V((math.sin(an) * 0.4, -math.cos(an) * 0.5, -0.2)), 0.18, sides=4)
            horn(up, (2.6, -2.2, 2.6), (3.0, -2.4, 3.5), 0.3, sides=5)
    return H.finalize("B1_Ironback")


# ---------------------------------------------------------------------------------------------------------------
# B3 MATRON (yellow): a tiny dark armoured front dragging a colossal pale egg-gaster; a second head on the shoulder
# ---------------------------------------------------------------------------------------------------------------
def build_B3():
    reset()
    theme((0.16, 0.1, 0.04), (0.62, 0.42, 0.12), (0.95, 0.76, 0.45), (0.92, 0.88, 0.74), (0.05, 0.035, 0.02),
          (1.0, 0.8, 0.1), (1.0, 0.6, 0.05), (1.0, 0.75, 0.08))
    body = Part("Body", (0, 0.0, 2.9))
    tube(body, [(0, -1.9, 3.3), (0, -0.6, 3.15), (0, 0.9, 2.9), (0, 1.8, 2.8)], [(1.0, 0.9), (1.55, 1.3), (1.45, 1.25), (0.9, 0.85)],
         m="Chitin_A", sides=7, n=5, sq=2.5)
    plate(body, (0, -0.8, 3.9), (1.35, 1.4, 0.7), m="Chitin_B", segs=8)
    plate(body, (0, 0.8, 3.75), (1.2, 0.9, 0.55), m="Chitin_B", segs=8)
    blob(body, (-1.3, -0.5, 3.85), (0.6, 0.6, 0.35), m="Flesh", segs=6, rings=4)     # socket under Head2

    # gaster: huge, pale, segmented, sagging to the ground; eggs glow through the belly
    gas = Part("Gaster", (0, 1.8, 2.9), body)
    GC, GR = V((0, 5.0, 2.7)), V((3.0, 3.6, 2.5))
    tube(gas, [(0, 1.5, 2.9), (0, 2.3, 2.8)], [(0.75, 0.7), (1.0, 0.95)], m="Chitin_A", sides=6, caps=("point", "flat"))
    blob(gas, GC, GR, m="Flesh", segs=11, rings=7, bottom_cut=0.12)
    for f, w in ((-0.68, 0.45), (-0.25, 0.5), (0.2, 0.5), (0.62, 0.42)):           # amber tergites on top
        k = math.sqrt(max(0.05, 1 - f * f))
        plate(gas, (0, GC[1] + f * GR[1], GC[2] + 0.1), (GR[0] * k * 1.06, w, GR[2] * k * 1.06), m="Chitin_B", segs=10, top_only=0.35)
    for c, r in (((1.4, 3.6, 1.0), 0.45), ((-1.2, 4.6, 0.9), 0.5), ((0.9, 6.0, 0.9), 0.45), ((-1.5, 6.6, 1.2), 0.4), ((0.2, 5.0, 0.6), 0.5)):
        blob(gas, c, (r, r * 1.25, r), m="Glow_Core", segs=6, rings=4)               # eggs under the skin
    blob(gas, (0, 4.2, 5.05), (0.9, 0.9, 0.35), m="Glow_Core", segs=7, rings=3)    # heart window
    for k in range(3):                                                              # rib arches over it
        y = 3.7 + k * 0.5
        tube(gas, [(-1.1, y, 4.7), (0, y, 5.45), (1.1, y, 4.7)], [(0.12, 0.12)] * 3, m="Bone", sides=4, caps=("point", "point"))
    for sx in (1, -1):
        blob(gas, (sx * 2.7, 5.0, 2.2), (0.4, 1.4, 0.9), m="Dark", segs=6, rings=4)   # sockets under the egg sacs
    blob(gas, (0, 8.4, 2.4), (1.0, 0.4, 1.0), m="Dark", segs=6, rings=4)             # socket under the brood pod
    Marker("Mark_Core", (0, 4.2, 5.1), gas)
    Marker("Mark_Top", (0, 0.5, 6.4), body)

    # head: tiny under its crown
    head = Part("Head", (0, -2.0, 3.3), body)
    blob(head, (0, -2.7, 3.3), (0.75, 0.85, 0.65), m="Chitin_A", segs=7, rings=5)
    for i, (c, r) in enumerate([((0.45, -3.25, 3.5), 0.17), ((-0.45, -3.25, 3.5), 0.15)]):
        Part("Eye_%02d" % (i + 5), c, head).eye(c, r, segs=5, rings=3)
    for sx, ln in ((1, 1.2), (-1, 0.8)):
        hinge = V((sx * 0.35, -3.1, 3.0))
        p = Part("Mandible_L" if sx > 0 else "Mandible_R", hinge, head)
        tube(p, [hinge + V((0, 0.15, 0)), hinge + V((sx * 0.3, -ln * 0.5, -0.05)), hinge + V((-sx * 0.1, -ln, 0.05))],
             [(0.16, 0.13), (0.13, 0.1), (0.02, 0.02)], m="Bone", sides=5, caps=("flat", "point"))
    Marker("Mark_Mouth", (0, -3.4, 2.95), head)
    cr = Part("Mod_Crown", (0, -2.5, 3.9), head)
    blob(cr, (0, -2.5, 3.95), (0.6, 0.55, 0.18), m="Chitin_B", segs=7, rings=3)
    for i in range(5):                                                              # five tall crown horns
        ang = i * 2 * math.pi / 5 + 0.3
        hgt = [1.6, 1.1, 1.3, 0.9, 1.2][i]
        b = V((math.cos(ang) * 0.45, -2.5 + math.sin(ang) * 0.4, 4.0))
        horn(cr, b, b + V((math.cos(ang) * 0.35, math.sin(ang) * 0.3, hgt)), 0.16, m="Accent" if i == 0 else "Bone", sides=4)

    # second head: a swollen malformed growth bursting from the right shoulder, eyes and a gaping mouth
    h2 = Marker("Head2", (-1.3, -0.5, 3.9), body)
    m2 = Part("Mod_Head2", (-1.3, -0.5, 3.9), h2)
    blob(m2, (-1.8, -0.8, 4.55), (0.85, 0.9, 0.75), m="Flesh", segs=7, rings=5, rot=(0.3, 0.2, 0.5))
    blob(m2, (-2.15, -1.55, 4.45), (0.4, 0.25, 0.35), m="Dark", segs=6, rings=3)
    for i, (c, r) in enumerate([((-1.5, -1.5, 5.0), 0.2), ((-2.1, -1.4, 5.05), 0.13), ((-2.5, -1.0, 4.7), 0.16), ((-1.2, -1.3, 4.7), 0.1)]):
        Part("Eye_%02d" % (i + 1), c, m2).eye(c, r, segs=5, rings=3)
    horn(m2, (-2.25, -1.6, 4.25), (-2.4, -2.1, 3.9), 0.12)
    horn(m2, (-1.85, -1.6, 4.2), (-1.8, -2.1, 3.85), 0.1)

    # egg sacs on the gaster flanks: clustered glowing eggs held in a pale membrane
    for sx, nm in ((1, "Mod_SacL"), (-1, "Mod_SacR")):
        p = Part(nm, (sx * 2.6, 5.0, 2.2), gas)
        blob(p, (sx * 3.1, 5.0, 2.0), (0.9, 1.7, 1.15), m="Flesh", segs=8, rings=5)
        for c in ((3.65, 4.3, 2.4), (3.75, 5.6, 1.8), (3.4, 5.2, 3.0)):
            blob(p, (sx * c[0], c[1], c[2]), (0.55, 0.7, 0.55), m="Glow_Eye", segs=6, rings=4)
    # brood pod at the rear: a ring of glowing pores around an ovipositor
    br = Part("Mod_Brood", (0, 8.4, 2.4), gas)
    blob(br, (0, 9.1, 2.3), (1.5, 1.3, 1.35), m="Chitin_B", segs=8, rings=5)
    for a in range(4):
        ang = a * 2 * math.pi / 4 + 0.78
        blob(br, (math.cos(ang) * 0.9, 10.05, 2.3 + math.sin(ang) * 0.8), (0.38, 0.25, 0.38), m="Glow_Core", segs=5, rings=3)
    horn(br, (0, 10.2, 2.3), (0, 11.2, 1.7), 0.35, m="Dark", sides=5)

    # wings: torn membranes on a bone spar (left full, right a stump)
    for sx, nm, sc in ((1, "Wing_L", 1.0), (-1, "Wing_R", 0.45)):
        r0 = V((sx * 0.9, 0.9, 4.0))
        w = Part(nm, r0, body)
        tip = r0 + V((sx * 2.4, 3.6, 0.6)) * sc
        mid = r0 + V((sx * 1.4, 1.6, 1.0)) * sc
        w.slab([r0, mid + V((sx * 0.6, -0.4, 0)) * sc, tip, mid + V((-sx * 0.3, 1.0, -0.3)) * sc, r0 + V((0, 0.8, -0.1))], 0.05, m="Dark")
        tube(w, [r0, mid, tip], [(0.12 * sc + 0.03, 0.1 * sc + 0.03)] * 3, m="Bone", sides=4, caps=("flat", "point"))

    # arms: left long thin sickle reaching forward, right stunted
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        sh = V((sx * 1.2, -1.5, 3.5))
        if sx > 0: el = V((2.4, -3.2, 4.3)); hand = V((2.7, -4.6, 1.6)); r1 = (0.22, 0.18, 0.08)
        else: el = V((-1.7, -2.0, 3.1)); hand = V((-1.8, -2.6, 2.6)); r1 = (0.24, 0.2, 0.1)
        a = Part(nm, sh, body)
        tube(a, [sh - (el - sh).normalized() * 0.3, el], [(r1[0], r1[0]), (r1[1], r1[1])], m="Chitin_B", sides=5, caps=("flat", "flat"))
        lw = Part(nm + "_Low", el, a)
        tube(lw, [el, vlerp(el, hand, 0.5), hand], [(r1[1], r1[1]), (r1[1] * 0.8, r1[1] * 0.8), (0.02, 0.02)], m="Bone" if sx > 0 else "Chitin_A", sides=5, caps=("flat", "point"))

    # legs: short, thick, buckling under the weight
    specs = {
        "Leg_L1": ((1.2, -1.0, 2.2), (2.9, -1.5, 3.1), (3.3, -1.8, 0), 0.6, 0.52),
        "Leg_L2": ((1.5, 0.4, 2.1), (3.1, 0.6, 3.0), (3.6, 0.9, 0), 0.62, 0.55),
        "Leg_L3": ((1.6, 1.8, 2.1), (3.0, 2.4, 2.8), (3.4, 3.1, 0), 0.6, 0.52),
        "Leg_R1": ((-1.2, -1.0, 2.2), (-2.8, -1.4, 3.1), (-3.2, -1.7, 0), 0.6, 0.52),
        "Leg_R2": ((-1.5, 0.4, 2.1), (-3.1, 0.6, 3.0), (-3.5, 0.9, 0), 0.62, 0.55),
        "Leg_R3": ((-1.6, 1.8, 2.1), (-2.3, 2.7, 1.9), (-3.1, 3.4, 0), 0.52, 0.45),    # buckled
    }
    for nm, (h, k, f, rh, rk) in specs.items():
        leg2(nm, body, h, k, f, rh, rk, sides=5, foot_r=0.15)
    return H.finalize("B3_Matron")


# ---------------------------------------------------------------------------------------------------------------
# B4 WEAVER (red): spider stance on 8 long angular legs, two of them blades; a cracked bone skull-mask face
# ---------------------------------------------------------------------------------------------------------------
def build_B4():
    reset()
    theme((0.13, 0.015, 0.02), (0.5, 0.06, 0.04), (0.6, 0.22, 0.24), (0.9, 0.85, 0.7), (0.02, 0.01, 0.01),
          (1.0, 0.3, 0.05), (1.0, 0.6, 0.12), (0.95, 0.12, 0.06))
    BZ = 2.6
    body = Part("Body", (0, 0, BZ))
    tube(body, [(0, -1.7, BZ), (0, -0.4, BZ + 0.15), (0, 1.3, BZ)], [(0.5, 0.45), (1.05, 0.85), (0.6, 0.5)], m="Chitin_A", sides=7, n=5, sq=2.3)
    plate(body, (0, -0.3, BZ + 0.55), (0.9, 1.3, 0.5), m="Chitin_B", segs=7)
    tube(body, [(0, -1.1, BZ + 0.98), (0, 0.6, BZ + 0.92)], [(0.12, 0.08), (0.1, 0.06)], m="Accent", sides=4, caps=("point", "point"))
    blob(body, (0.95, -0.35, BZ), (0.2, 0.4, 0.38), m="Flesh", segs=5, rings=3)          # sockets under the blade legs
    blob(body, (-0.95, 0.3, BZ), (0.2, 0.4, 0.38), m="Flesh", segs=5, rings=3)
    Marker("Mark_Top", (0, 0, 6.3), body)

    hipy = [-1.0, -0.35, 0.3, 0.95]
    knees = [(3.0, -3.2, 5.0), (3.5, -1.3, 5.3), (3.5, 1.4, 5.3), (3.0, 3.3, 4.9)]
    feet = [(4.9, -4.8, 0), (5.2, -2.1, 0), (5.2, 2.3, 0), (4.7, 4.8, 0)]
    for sd in (1, -1):
        for i in range(4):
            tag = ("L" if sd > 0 else "R") + str(i + 1)
            mod = tag in ("L2", "R3")
            nm = ("Mod_Leg" + tag) if mod else ("Leg_" + tag)
            hip = (sd * 0.85, hipy[i], BZ - 0.05)
            kn = (sd * knees[i][0], knees[i][1], knees[i][2])
            ft = (sd * feet[i][0], feet[i][1], 0)
            fat = 1.3 if tag == "L1" else (0.85 if tag == "R4" else 1.0)
            up, low = leg2(nm, body, hip, kn, ft, 0.3 * fat, 0.24 * fat, sides=5, foot_r=0.04,
                           blade=(1.8, 0.55) if mod else None, m="Chitin_A", m2="Chitin_B")
            horn(up, V(kn) + V((0, 0, 0.15)), V(kn) + V((sd * 0.2, -0.1, 0.9)), 0.17)      # knee spur
            if tag == "R1":   # fused / twisted leg: a fleshy tumour knot halfway down
                blob(low, vlerp(V(kn), V(ft), 0.45), (0.45, 0.45, 0.5), m="Flesh", segs=6, rings=4)

    # head: cracked bone skull mask, a ring of eyes (4 big + 8 small)
    hp, hc = V((0, -1.7, BZ + 0.05)), V((0, -2.45, BZ))
    head = Part("Head", hp, body)
    blob(head, hc, (0.8, 0.85, 0.7), m="Chitin_A", segs=8, rings=5)
    tube(head, [(0, -2.6, BZ + 0.05), (0, -3.25, BZ - 0.05)], [(0.72, 0.62), (0.55, 0.5)], m="Bone", sides=6, caps=("flat", "flat"))   # mask
    tube(head, [(0.25, -3.27, BZ + 0.3), (0.05, -3.3, BZ), (0.2, -3.28, BZ - 0.3)], [(0.05, 0.04)] * 3, m="Dark", sides=4, caps=("point", "point"))   # crack
    eyes = [((0.32, -3.0, BZ + 0.48), 0.2), ((-0.32, -3.0, BZ + 0.48), 0.2), ((0.62, -2.75, BZ + 0.38), 0.17), ((-0.62, -2.75, BZ + 0.38), 0.17),
            ((0.15, -2.75, BZ + 0.72), 0.1), ((-0.15, -2.75, BZ + 0.72), 0.1), ((0.75, -2.4, BZ + 0.5), 0.1), ((-0.75, -2.4, BZ + 0.5), 0.1),
            ((0.82, -2.6, BZ + 0.1), 0.09), ((-0.82, -2.6, BZ + 0.1), 0.09), ((0.5, -2.3, BZ + 0.72), 0.08), ((-0.5, -2.3, BZ + 0.72), 0.08)]
    for i, (c, r) in enumerate(eyes):
        Part("Eye_%02d" % (i + 1), c, head).eye(c, r, segs=5, rings=3)
    Marker("Mark_Mouth", (0, -3.15, BZ - 0.5), head)
    for sd, ln in ((1, 1.0), (-1, 1.2)):                                                # fangs (modules)
        piv = V((sd * 0.38, -3.05, BZ - 0.42))
        f = Part("Mod_FangL" if sd > 0 else "Mod_FangR", piv, head)
        tube(f, [piv + V((0, 0.2, 0.1)), piv + V((0, -0.3, -0.4 * ln)), piv + V((-sd * 0.25, -0.5, -1.0 * ln)), piv + V((-sd * 0.5, -0.35, -1.6 * ln))],
             [(0.3, 0.28), (0.26, 0.24), (0.15, 0.14), (0.02, 0.02)], m="Bone", sides=5, caps=("flat", "point"))
    for sd in (1, -1):                                                                 # pedipalps
        nm = "Arm_L" if sd > 0 else "Arm_R"
        piv = V((sd * 0.55, -1.7, BZ - 0.4)); k = piv + V((sd * 0.55, -1.0, -0.6)); tip = piv + V((sd * 0.3, -2.3, -1.5))
        a = Part(nm, piv, body)
        tube(a, [piv + V((0, 0.2, 0.1)), k], [(0.2, 0.18), (0.15, 0.14)], m="Chitin_A", sides=5, caps=("flat", "flat"))
        lo = Part(nm + "_Low", k, a)
        tube(lo, [k, vlerp(k, tip, 0.6), tip], [(0.15, 0.14), (0.13, 0.12), (0.02, 0.02)], m="Chitin_B", sides=5, caps=("flat", "point"))

    # gaster: long, with a red hourglass/chevron mark and a glowing core
    g = Part("Gaster", (0, 1.3, BZ), body)
    GC, GR = V((0, 3.1, BZ + 0.2)), V((1.35, 1.75, 1.2))
    tube(g, [(0, 1.1, BZ), (0, 1.6, BZ + 0.05)], [(0.35, 0.32), (0.55, 0.5)], m="Chitin_A", sides=5, caps=("flat", "flat"))
    blob(g, GC, GR, m="Chitin_A", segs=9, rings=6)
    for k in range(3):                                                                 # dorsal chevrons
        y = 2.3 + k * 0.75
        w = 0.95 - k * 0.15
        tube(g, [(-w, y + 0.35, BZ + 1.05 - k * 0.1), (0, y, BZ + 1.42 - k * 0.12), (w, y + 0.35, BZ + 1.05 - k * 0.1)], [(0.14, 0.08)] * 3, m="Accent", sides=4, caps=("point", "point"))
    blob(g, (0, 3.0, BZ + 1.15), (0.5, 0.55, 0.3), m="Glow_Core", segs=6, rings=3)
    for sd in (1, -1):
        blob(g, (sd * 0.4, 4.6, BZ - 0.3), (0.32, 0.3, 0.32), m="Flesh", segs=5, rings=3)   # spinneret sockets
    Marker("Mark_Core", (0, 3.0, BZ + 1.3), g)
    sp = V((0.95, 1.9, BZ + 0.7))
    st = Part("Leg_Stump", sp, g)                                                      # half-formed spare leg
    tube(st, [sp - V((0.2, 0, 0.1)), sp + V((0.6, 0.15, 0.55)), sp + V((1.1, 0.6, 0.3))], [(0.3, 0.28), (0.22, 0.2), (0.02, 0.02)], m="Flesh", sides=5, caps=("flat", "point"))
    for sd in (1, -1):                                                                 # spinnerets (modules)
        piv = V((sd * 0.4, 4.4, BZ - 0.3))
        s = Part("Mod_SpinL" if sd > 0 else "Mod_SpinR", piv, g)
        tube(s, [piv, piv + V((sd * 0.1, 0.6, -0.15)), piv + V((sd * 0.3, 1.1, -0.6))], [(0.32, 0.3), (0.25, 0.23), (0.32, 0.3)], m="Chitin_B", sides=6, caps=("flat", "flat"))
        blob(s, piv + V((sd * 0.3, 1.15, -0.65)), (0.2, 0.12, 0.2), m="Glow_Core", segs=5, rings=3)
    return H.finalize("B4_Weaver")


# ---------------------------------------------------------------------------------------------------------------
# B5 REAPER (black + red): tall upright mantis; one giant scythe, one crab claw, ribs open on a red core
# ---------------------------------------------------------------------------------------------------------------
def build_B5():
    reset()
    theme((0.03, 0.03, 0.04), (0.13, 0.12, 0.16), (0.45, 0.07, 0.09), (0.92, 0.9, 0.82), (0.008, 0.008, 0.01),
          (1.0, 0.08, 0.05), (1.0, 0.2, 0.1), (0.85, 0.05, 0.04))
    BP = V((0, 0.1, 5.0))
    body = Part("Body", BP)
    tube(body, [(0, 0.6, 3.2), (0, 0.15, 4.7), (0, -0.3, 6.6)], [(0.45, 0.4), (0.85, 0.7), (0.6, 0.5)], m="Chitin_A", sides=7, n=5, sq=2.3)
    blob(body, (0, -0.4, 4.9), (0.45, 0.35, 0.9), m="Flesh", segs=6, rings=4)
    blob(body, (0, -0.6, 4.9), (0.3, 0.2, 0.35), m="Glow_Core", segs=6, rings=3)
    for z in (4.2, 4.7, 5.2, 5.7):                                                     # exposed ribs
        w = 0.7 - abs(z - 4.95) * 0.15
        tube(body, [(-w, -0.1, z), (-w * 0.6, -0.65, z + 0.05), (0, -0.78, z + 0.08), (w * 0.6, -0.65, z + 0.05), (w, -0.1, z)],
             [(0.07, 0.07)] * 5, m="Bone", sides=4, caps=("point", "point"))
    plate(body, (0, 0.3, 6.1), (0.8, 0.55, 0.45), m="Chitin_B", segs=7, rot=(0.4, 0, 0))   # shoulder yoke
    tube(body, [(0, -0.6, 6.4), (0, -0.55, 3.7)], [(0.06, 0.04)] * 2, m="Accent", sides=4, caps=("point", "point"))
    Marker("Mark_Core", (0, -0.55, 4.9), body)
    Marker("Mark_Top", (0, -1.4, 10.4), body)

    # neck + triangular head, two giant eyes and a ring of tiny ones
    nk, hj = V((0, -0.35, 6.5)), V((0, -1.4, 8.3))
    neck = Part("Neck", nk, body)
    tube(neck, [nk - V((0, -0.2, 0.3)), V((0, -0.65, 7.4)), hj], [0.32, 0.22, 0.26, 0.2, 0.24], m="Chitin_A", sides=5, n=5, caps=("flat", "flat"))
    head = Marker("Head", hj, neck)
    hc = V((0, -1.85, 8.95))
    h = Part("Mod_Head", hj, head)
    tube(h, [hc + V((0, 0.35, 0.25)), hc, hc + V((0, -0.4, -0.55)), hc + V((0, -0.65, -1.05))], [(0.35, 0.3), (0.9, 0.5), (0.45, 0.3), (0.12, 0.1)],
         m="Chitin_A", sides=6, n=5, caps=("flat", "point"), sq=2.5)                  # wedge skull
    horn(h, hc + V((0.3, -0.1, 0.4)), hc + V((0.9, 0.6, 1.4)), 0.07, m="Bone", sides=3)   # antennae (one broken)
    horn(h, hc + V((-0.3, -0.1, 0.4)), hc + V((-0.55, 0.1, 0.85)), 0.07, m="Bone", sides=3)
    for nm, pos in (("Eye_01", hc + V((0.62, -0.25, 0.12))), ("Eye_02", hc + V((-0.62, -0.25, 0.12)))):
        Part(nm, pos, h).ellipsoid(pos, (0.3, 0.24, 0.4), m="Glow_Eye", smooth=False, segs=6, rings=4)
    for i, (dx, dz) in enumerate(((0.2, 0.45), (-0.2, 0.45), (0.38, 0.32), (-0.38, 0.32), (0.0, 0.55), (0.1, 0.3))):
        c = hc + V((dx, -0.42, dz))
        Part("Eye_%02d" % (i + 3), c, h).eye(c, 0.07, segs=4, rings=3)
    for sd in (1, -1):
        piv = hc + V((sd * 0.16, -0.62, -0.95))
        m = Part("Mandible_L" if sd > 0 else "Mandible_R", piv, h)
        tube(m, [piv + V((0, 0.1, 0.1)), piv + V((-sd * 0.05, -0.3, -0.3)), piv + V((-sd * 0.3, -0.5, -0.55))], [(0.11, 0.1), (0.09, 0.08), (0.01, 0.01)], m="Bone", sides=4, caps=("flat", "point"))
    Marker("Mark_Mouth", hc + V((0, -0.8, -1.0)), head)

    # whip tail
    gp = V((0, 0.55, 3.5))
    g = Part("Gaster", gp, body)
    tube(g, [gp - V((0, 0.3, -0.1)), (0, 1.6, 3.25), (0, 3.0, 3.5), (0, 4.4, 4.5), (0, 5.2, 5.7), (0, 4.9, 6.8)],
         [0.42, 0.5, 0.36, 0.22, 0.12, 0.0], m="Chitin_A", sides=5, n=9, caps=("flat", "point"))
    for t, p in ((0.25, (0, 2.0, 3.32)), (0.45, (0, 3.2, 3.6))):
        blob(g, p, (0.45 - t * 0.4, 0.12, 0.45 - t * 0.4), m="Accent", segs=6, rings=3)
    horn(g, (0, 4.95, 6.7), (0, 4.3, 7.4), 0.12)                                       # tail barb

    # walking legs: three thin chitin, R2 replaced by a bone stilt
    spec = {"L1": ((0.55, -0.15, 3.65), (2.0, -1.0, 4.5), (3.4, -2.1, 0.0)), "L2": ((0.55, 0.55, 3.65), (2.1, 1.1, 4.4), (3.6, 2.4, 0.0)),
            "R1": ((-0.55, -0.15, 3.65), (-2.0, -1.0, 4.5), (-3.4, -2.1, 0.0)), "R2": ((-0.55, 0.55, 3.65), (-1.6, 1.0, 3.9), (-2.4, 2.1, 0.0))}
    for tag, (hp_, kn_, ft_) in spec.items():
        stilt = tag == "R2"
        up, low = leg2("Leg_" + tag, body, hp_, kn_, ft_, 0.28, 0.22, sides=5, foot_r=0.05, m="Chitin_A", m2="Bone" if stilt else "Chitin_A")
        if stilt:
            blob(low, (ft_[0], ft_[1], 0.12), (0.5, 0.6, 0.12), m="Bone", segs=5, rings=3)

    # left: giant scythe (a long curved flat blade with a bone cutting edge)
    sh, el = V((0.95, -0.3, 6.0)), V((1.9, -1.8, 5.2))
    a = Part("Mod_BladeL", sh, body)
    tube(a, [sh - V((0.2, -0.1, 0)), el], [(0.42, 0.38), (0.34, 0.3)], m="Chitin_A", sides=6, caps=("flat", "flat"))
    plate(a, vlerp(sh, el, 0.5) + V((0, 0, 0.3)), (0.5, 0.9, 0.3), m="Chitin_B", segs=6)
    lo = Part("Mod_BladeL_Low", el, a)
    arc = [el, V((2.6, -3.6, 6.3)), V((2.7, -5.2, 7.9)), V((2.1, -5.6, 9.3)), V((1.2, -4.8, 10.0))]
    tube(lo, arc, [(0.3, 0.12), (0.75, 0.1), (0.85, 0.08), (0.55, 0.06), (0.0, 0.0)], m="Chitin_A", sides=4, n=8, caps=("flat", "point"), sidehint=(1, 0, 0), sq=1.2)
    edge = [p + V((-0.55, 0, 0)) * (0.2 + 0.8 * math.sin(math.pi * i / 4)) for i, p in enumerate(arc)]
    tube(lo, [vlerp(e, p, 0.1) for e, p in zip(edge, arc)][1:], [(0.12, 0.05), (0.14, 0.05), (0.1, 0.04), (0.0, 0.0)], m="Bone", sides=4, n=7, caps=("flat", "point"), sidehint=(1, 0, 0))
    horn(lo, el + V((0, 0, 0.2)), el + V((0.4, 0.2, 1.2)), 0.18)                       # elbow spike
    # right: crab claw
    sh, el, wr = V((-0.95, -0.3, 6.0)), V((-1.7, -1.5, 5.0)), V((-1.9, -3.1, 4.5))
    b_ = Part("Mod_BladeR", sh, body)
    tube(b_, [sh + V((0.2, 0.1, 0)), el], [(0.36, 0.32), (0.28, 0.26)], m="Chitin_A", sides=6, caps=("flat", "flat"))
    lo = Part("Mod_BladeR_Low", el, b_)
    tube(lo, [el, wr], [(0.28, 0.26), (0.32, 0.3)], m="Chitin_A", sides=6, caps=("flat", "flat"))
    pc = wr + V((0, -0.4, 0))
    blob(lo, pc, (0.5, 0.65, 0.45), m="Chitin_B", segs=6, rings=4)
    tube(lo, [pc + V((-0.15, -0.4, 0.1)), V((-1.7, -4.6, 4.8)), V((-1.35, -5.3, 4.6))], [(0.28, 0.22), (0.22, 0.17), (0.0, 0.0)], m="Bone", sides=5, caps=("flat", "point"))
    tube(lo, [pc + V((0.15, -0.4, -0.15)), V((-2.4, -4.6, 4.2)), V((-1.9, -5.25, 4.3))], [(0.26, 0.2), (0.2, 0.15), (0.0, 0.0)], m="Bone", sides=5, caps=("flat", "point"))
    tube(lo, [vlerp(el, wr, 0.2) + V((0, 0, 0.3)), vlerp(el, wr, 0.8) + V((0, 0, 0.3))], [(0.1, 0.06)] * 2, m="Accent", sides=4, caps=("point", "point"))

    # folded wings along the back (left longer)
    for sd in (1, -1):
        r0 = V((sd * 0.35, 0.4, 6.1)); ln = 1.0 if sd > 0 else 0.7
        w = Part("Mod_WingL" if sd > 0 else "Mod_WingR", r0, body)
        pts = [r0, r0 + V((sd * 0.3, 1.4 * ln, -0.1)), r0 + V((sd * 0.45, 3.2 * ln, -0.7)), r0 + V((sd * 0.3, 4.7 * ln, -1.7))]
        tube(w, pts, [(0.15, 0.05), (0.5, 0.05), (0.55, 0.04), (0.0, 0.0)], m="Chitin_B", sides=4, n=6, caps=("flat", "point"), sidehint=(1, 0, 0), sq=1.2)
        tube(w, [p + V((0, 0, 0.07)) for p in pts[:3]], [(0.06, 0.04)] * 3, m="Accent", sides=4, caps=("flat", "point"))
    return H.finalize("B5_Reaper")


# ---------------------------------------------------------------------------------------------------------------
# B6 LEVIATHAN (bone + brown): a walking colossus carrying a living anthill; hammer head, pillar legs
# ---------------------------------------------------------------------------------------------------------------
def build_B6():
    reset()
    theme((0.7, 0.66, 0.54), (0.3, 0.22, 0.15), (0.5, 0.3, 0.3), (0.95, 0.93, 0.85), (0.03, 0.025, 0.02),
          (0.7, 0.9, 1.0), (0.55, 0.85, 1.0), (0.55, 0.85, 1.0))
    body = Part("Body", (0, 0, 6.2))
    # hull: one long heavy barrel, dark belly, three big back plates ahead of the hill
    tube(body, [(0, -7.8, 6.1), (0, -5.0, 6.5), (0, 0.5, 6.6), (0, 5.5, 6.2), (0, 6.8, 6.0)],
         [(2.2, 1.8), (3.4, 2.3), (3.9, 2.5), (3.3, 2.2), (2.3, 1.7)], m="Chitin_A", sides=9, n=7, sq=2.4, caps=("flat", "flat"))
    plate(body, (0, -0.5, 4.6), (3.3, 6.5, 0.7), m="Dark", rot=(math.pi, 0, 0), segs=8)          # belly
    for i, y in enumerate((-6.6, -5.0, -3.4)):
        plate(body, (0, y, 8.2 - i * 0.05), (2.3 + i * 0.3, 1.1, 0.75), m="Chitin_B", segs=7)
        horn(body, (0, y, 8.6), (0, y - 0.25, 9.8 - i * 0.25), 0.3, sides=4)                    # spine ridge (3 only)
    for sd in (1, -1):                                                                          # flank plates
        plate(body, (sd * 3.6, -1.5, 6.6), (1.4, 3.6, 0.55), m="Chitin_B", rot=(0, sd * 1.2, 0), segs=6)
    blob(body, (0, -5.9, 8.75), (0.6, 0.6, 0.35), m="Glow_Core", segs=6, rings=3)               # weak point between plates
    Marker("Mark_Core", (0, -5.9, 8.9), body)
    Marker("Mark_Top", (0, 0.8, 12.3), body)

    # the hill: a lumpy earth dome with dark tunnel mouths, a few glowing
    hp_ = V((0, 0.8, 7.6))
    hill = Part("Mod_Hill", hp_, body)
    rx, ry, rz = 3.9, 4.8, 3.6
    hill.ellipsoid(hp_, (rx, ry, rz), m="Chitin_B", smooth=FLAT, segs=10, rings=6, bottom_cut=0.5)
    blob(hill, hp_ + V((0.9, 1.2, 2.4)), (1.6, 1.8, 1.2), m="Chitin_B", segs=6, rings=4)        # lumps
    blob(hill, hp_ + V((-1.4, -1.6, 2.0)), (1.4, 1.5, 1.0), m="Chitin_B", segs=6, rings=4)
    def on_hill(th, ph, push=0.0):
        th, ph = math.radians(th), math.radians(ph)
        n = V((math.sin(ph) * math.cos(th) / rx, math.sin(ph) * math.sin(th) / ry, math.cos(ph) / rz)).normalized()
        p = hp_ + V((rx * math.sin(ph) * math.cos(th), ry * math.sin(ph) * math.sin(th), rz * math.cos(ph)))
        return p + n * push, n
    for th, ph, glow in ((200, 55, True), (300, 60, False), (20, 50, True), (110, 62, False), (250, 25, False), (60, 30, True)):
        p, n = on_hill(th, ph)
        hill.ellipsoid(p, (0.85, 0.85, 0.35), m="Chitin_A", smooth=FLAT, segs=6, rings=3, rot=n.to_track_quat('Z', 'Y').to_euler())   # tunnel lip
        hill.ellipsoid(p + n * 0.12, (0.6, 0.6, 0.25), m="Glow_Eye" if glow else "Dark", smooth=FLAT, segs=6, rings=3,
                       rot=n.to_track_quat('Z', 'Y').to_euler())
    p, _ = on_hill(0, 0)
    horn(hill, p - V((0, 0, 0.3)), p + V((0.3, 0.2, 1.6)), 0.35, m="Dark", sides=4)              # crooked chimney

    # neck socket + hammer head (Head empty, Mod_Head mesh)
    blob(body, (0, -7.7, 6.1), (1.7, 0.7, 1.5), m="Flesh", segs=6, rings=4)
    hj = V((0, -7.6, 6.2))
    head = Marker("Head", hj, body)
    h = Part("Mod_Head", hj, head)
    tube(h, [hj, (0, -9.0, 6.0), (0, -9.6, 6.0)], [(1.3, 1.2), (1.2, 1.1), (1.1, 1.0)], m="Chitin_A", sides=7, caps=("flat", "flat"))
    tube(h, [(-2.8, -9.75, 6.3), (0, -9.75, 6.5), (2.8, -9.75, 6.3)], [(0.75, 0.65), (0.95, 0.8), (0.75, 0.65)],
         m="Chitin_A", sides=6, n=5, sidehint=(0, 1, 0), caps=("flat", "flat"))                   # hammer bar
    plate(h, (0, -9.6, 7.0), (2.9, 0.9, 0.4), m="Chitin_B", segs=7)
    tube(h, [(-2.0, -10.6, 6.45), (2.0, -10.6, 6.45)], [(0.08, 0.06)] * 2, m="Accent", sides=4, caps=("point", "point"))
    blob(h, (0, -10.1, 5.35), (0.9, 0.45, 0.45), m="Dark", segs=6, rings=3)                     # mouth
    for i, (x, z, r) in enumerate(((2.65, 6.5, 0.36), (-2.65, 6.5, 0.36), (1.85, 6.6, 0.22), (-1.85, 6.6, 0.22), (1.15, 6.65, 0.14), (-1.15, 6.65, 0.14))):
        c = V((x, -10.35, z))
        Part("Eye_%02d" % (i + 1), c, h).eye(c, r, segs=5, rings=3)
    for sd, ln in ((1, 1.0), (-1, 0.75)):                                                          # hanging tusk mandibles
        piv = V((sd * 1.0, -10.0, 5.6))
        m = Part("Mandible_L" if sd > 0 else "Mandible_R", piv, h)
        tube(m, [piv + V((0, 0.3, 0.2)), piv + V((sd * 0.35, -0.5, -1.3 * ln)), piv + V((sd * 0.15, -0.9, -2.7 * ln)), piv + V((-sd * 0.5, -0.8, -3.8 * ln))],
             [(0.5, 0.45), (0.45, 0.4), (0.3, 0.26), (0.0, 0.0)], m="Bone", sides=5, n=6, caps=("flat", "point"))
    Marker("Mark_Mouth", (0, -10.5, 5.3), head)

    # gaster: short heavy plated stern with one glowing seam
    gp = V((0, 6.0, 6.1))
    g = Part("Gaster", gp, body)
    tube(g, [gp - V((0, 0.5, 0)), (0, 8.0, 6.0), (0, 9.8, 5.3), (0, 11.0, 4.6)], [(2.3, 1.8), (3.2, 2.4), (2.7, 2.1), (0.6, 0.5)],
         m="Chitin_A", sides=8, n=6, sq=2.4, caps=("flat", "flat"))
    for i, y in enumerate((7.2, 8.6)):
        plate(g, (0, y, 8.0 - i * 0.5), (2.6 - i * 0.4, 0.9, 0.6), m="Chitin_B", segs=7)
    tube(g, [(1.6, 7.0, 7.5), (1.9, 8.4, 7.1), (1.5, 9.6, 6.4)], [(0.12, 0.08)] * 3, m="Glow_Core", sides=4, caps=("point", "point"))

    # pillar legs: thick, short, wide hooves; R2 a broken stump overgrown by the hive
    legs = {"L1": (2.7, -4.5), "L2": (3.1, 0.5), "L3": (2.5, 5.4)}
    for tag, (x, y) in list(legs.items()) + [("R" + k[1], (-x, y)) for k, (x, y) in legs.items()]:
        sd = 1 if tag[0] == "L" else -1
        hip = V((x, y, 4.9))
        name = ("Mod_Leg" + tag) if tag in ("L1", "R1", "L3", "R3") else ("Leg_" + tag)
        if tag == "R2":
            kn = V((x - 1.5, y, 3.4))
            up, low = leg2(name, body, hip, kn, (x - 1.65, y, 0), 1.15, 1.05, m="Chitin_A", m2="Chitin_A", sides=6, foot_r=0.9)
            blob(low, (x - 1.9, y, 1.4), (1.9, 1.8, 1.5), m="Flesh", segs=7, rings=4)            # hive growth instead of a foot
            blob(low, (x - 3.0, y - 0.6, 1.9), (0.4, 0.4, 0.4), m="Glow_Core", segs=5, rings=3)
            blob(low, (x - 2.6, y + 1.0, 1.6), (0.5, 0.5, 0.25), m="Dark", segs=5, rings=3)
            continue
        kn = V((x + sd * 2.0, y, 3.1))
        ft = V((x + sd * 2.3, y + (0.5 if tag[1] == "3" else 0.0), 0.0))
        up, low = leg2(name, body, hip, kn, ft, 0.95, 0.85, m="Chitin_A", m2="Chitin_A", sides=6, foot_r=0.8)
        plate(up, vlerp(hip, kn, 0.5) + V((sd * 0.6, 0, 0.6)), (1.0, 1.4, 0.4), m="Chitin_B", rot=(0, sd * 0.9, 0), segs=6)
        blob(low, ft + V((0, 0, 0.4)), (1.5, 1.5, 0.45), m="Chitin_B", segs=7, rings=3)          # hoof
        for k in (-1, 0, 1):
            b = ft + V((sd * 1.0, k * 0.8, 0.35))
            horn(low, b, b + V((sd * 0.6, k * 0.25, -0.3)), 0.22, sides=4)
    return H.finalize("B6_Leviathan")


BUILDERS = {"B1": (build_B1, "B1_Ironback"), "B2": (build_B2, "B2_Spitter"), "B3": (build_B3, "B3_Matron"), "B4": (build_B4, "B4_Weaver"),
            "B5": (build_B5, "B5_Reaper"), "B6": (build_B6, "B6_Leviathan")}


def render_views(tag, center, size, hide=()):
    H.setup_render(380)
    sc = bpy.context.scene
    sc.display.shading.color_type = "MATERIAL"
    cam_d = bpy.data.cameras.new("cam"); cam = bpy.data.objects.new("cam", cam_d)
    sc.collection.objects.link(cam); sc.camera = cam
    views = {"front": V((0, -1, 0.15)), "side": V((1, 0, 0.12)), "q34": V((0.75, -0.8, 0.55)), "game": V((-0.6, -1, 0.8)), "back": V((-0.6, 0.9, 0.5))}
    if "top" in ARGS: views["top"] = V((0, -0.001, 1))
    hidden = []
    for ob in bpy.data.objects:
        o = ob
        while o is not None:
            if o.name in hide: hidden.append(ob); break
            o = o.parent
    for ob in hidden: ob.hide_render = True
    for vname, d in views.items():
        d = d.normalized()
        cam_d.type = "PERSP"; cam_d.lens = 40; cam_d.clip_end = 500
        cam.location = V(center) + d * size * 1.25
        cam.rotation_euler = (V(center) - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = PREVIEW_DIR + f"{tag}_{vname}.png"
        bpy.ops.render.render(write_still=True)
    for ob in hidden: ob.hide_render = False
    bpy.data.objects.remove(cam)
    contact_sheet(tag, list(views))


def contact_sheet(tag, names, cols=3):
    """tile the view renders into one PNG (cheaper to inspect)."""
    import numpy as np
    imgs = [bpy.data.images.load(PREVIEW_DIR + f"{tag}_{n}.png") for n in names]
    w, h = imgs[0].size
    rows = (len(imgs) + cols - 1) // cols
    sheet = np.zeros((rows * h, cols * w, 4), dtype=np.float32)
    for i, im in enumerate(imgs):
        px = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
        r, c = rows - 1 - i // cols, i % cols
        sheet[r * h:(r + 1) * h, c * w:(c + 1) * w] = px
    out = bpy.data.images.new(tag + "_sheet", cols * w, rows * h, alpha=True)
    out.pixels = sheet.ravel()
    out.filepath_raw = PREVIEW_DIR + f"{tag}_sheet.png"; out.file_format = "PNG"; out.save()


if __name__ == "__main__":
    which = [a for a in ARGS if a in BUILDERS] or list(BUILDERS)
    hide = tuple(a.split("=")[1] for a in ARGS if a.startswith("hide="))
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    for k in which:
        fn, nm = BUILDERS[k]
        root = fn()
        tris, mn, mx, per = H.stats(root)
        print(f"{k}: tris={tris} size={tuple(round(mx[i]-mn[i],2) for i in range(3))} min={tuple(round(x,2) for x in mn)}")
        if "pertris" in ARGS: print(sorted(per.items(), key=lambda kv: -kv[1])[:10])
        if "render" in ARGS:
            render_views(nm + ("_hide" if hide else ""), (mn + mx) / 2, max(mx - mn), hide)
        if "noexport" not in ARGS and not hide:
            H.export(root, H.OUT_DIR + nm + ".fbx")
