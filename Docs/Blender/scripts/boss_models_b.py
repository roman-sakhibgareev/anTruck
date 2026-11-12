"""Boss models B4 Weaver, B5 Reaper, B6 Leviathan (contract: Docs/Blender/BOSS_MODELS_BRIEF.md).
Headless:  blender.exe -b --python boss_models_b.py -- [B4] [B5] [B6] [nopreview] [noexport]
Builds from an empty scene, renders previews to the scratchpad and exports Assets/Models/Bosses/B<n>_<Name>.fbx.
All geometry is authored in WORLD coordinates (facing -Y, Z up, feet Z=0); P.finish() moves the object origin to the joint pivot
(mesh data made relative, identity rotation/scale) and parents with a pure translation inverse."""
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix

OUT = r"F:\unity\My project\Assets\Models\Bosses" + "\\"
PREV = r"C:\Users\GigaPC\AppData\Local\Temp\claude\boss_previews_b" + "\\"
MATN = ["Chitin_A", "Chitin_B", "Flesh", "Bone", "Dark", "Glow_Eye", "Glow_Core", "Accent"]
MI = {n: i for i, n in enumerate(MATN)}
V = Vector
WP = {}          # node name -> world pivot
OBJS = []        # objects of the boss being built
MODS = []        # module node names (for the hidden render)
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

# ---------------------------------------------------------------- helpers
def reset_scene(colors):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    WP.clear(); OBJS.clear(); MODS.clear()
    for n in MATN:
        m = bpy.data.materials.new(n); m.use_nodes = True
        c = colors[n]
        b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1)
        b.inputs["Roughness"].default_value = 0.8
        if n.startswith("Glow"):
            try:
                b.inputs["Emission Color"].default_value = (c[0], c[1], c[2], 1); b.inputs["Emission Strength"].default_value = 2.0
            except Exception: pass
        m.diffuse_color = (c[0], c[1], c[2], 1)

def catmull(ctrl, n):
    c = [V(p) for p in ctrl]
    if len(c) == 2: return [c[0].lerp(c[1], i / (n - 1)) for i in range(n)]
    ext = [c[0] * 2 - c[1]] + c + [c[-1] * 2 - c[-2]]
    segs = len(c) - 1; out = []
    for i in range(n):
        u = i / (n - 1) * segs; k = min(int(u), segs - 1); t = u - k
        p0, p1, p2, p3 = ext[k], ext[k + 1], ext[k + 2], ext[k + 3]
        out.append(0.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
    return out

def prof(pr, t):
    pr = [(e[0], e[1], e[2] if len(e) > 2 else e[1]) for e in pr]
    if t <= pr[0][0]: return pr[0][1], pr[0][2]
    for (t0, a0, b0), (t1, a1, b1) in zip(pr, pr[1:]):
        if t <= t1:
            u = (t - t0) / max(t1 - t0, 1e-6); return a0 + (a1 - a0) * u, b0 + (b1 - b0) * u
    return pr[-1][1], pr[-1][2]

def along(d, up=(0, 0, 1)):
    """Matrix with local Y along d, X sideways, Z up-ish."""
    y = V(d).normalized(); u = V(up)
    if abs(y.dot(u)) > 0.97: u = V((1, 0, 0))
    x = y.cross(u).normalized(); z = x.cross(y).normalized()
    return Matrix(((x.x, y.x, z.x), (x.y, y.y, z.y), (x.z, y.z, z.z)))

def zdir(d, xh=(1, 0, 0)):
    """Matrix with local Z along d."""
    z = V(d).normalized(); xh = V(xh)
    if abs(z.dot(xh.normalized())) > 0.97: xh = V((0, 1, 0))
    x = (xh - z * xh.dot(z)).normalized(); y = z.cross(x)
    return Matrix(((x.x, y.x, z.x), (x.y, y.y, z.y), (x.z, y.z, z.z)))

def mx(v): return V((-v[0], v[1], v[2]))

def frames(pts, wide=None):
    n = len(pts); out = []; a_ax = None
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        if a_ax is None:
            ref = V(wide) if wide is not None else V((0, 0, 1)).cross(t)
            if wide is None and ref.length < 0.2: ref = V((1, 0, 0))
            a_ax = ref - t * ref.dot(t)
            if a_ax.length < 1e-4: a_ax = t.orthogonal()
        else:
            a_ax = a_ax - t * a_ax.dot(t)
        a_ax = a_ax.normalized(); b_ax = t.cross(a_ax).normalized()
        out.append((p, a_ax, b_ax))
    return out

class P:
    def __init__(s, name, pivot, parent=None, module=False):
        s.name = name; s.pivot = V(pivot); s.parent = parent; s.v = []; s.f = []; s.m = []; s.sm = []
        if module: MODS.append(name)
    def _face(s, idx, mat, smooth): s.f.append(tuple(idx)); s.m.append(MI[mat]); s.sm.append(smooth)
    def rings(s, rl, mat, smooth=True, cap0=True, cap1=True):
        """rl: list of (center, a_axis, b_axis, a, b); a or b ~0 => apex."""
        N = SIDES_TMP[0]; idx = []
        for c, ax, bx, a, b in rl:
            if a < 0.003 or b < 0.003:
                s.v.append(V(c)); idx.append([len(s.v) - 1])
            else:
                base = len(s.v)
                for j in range(N):
                    th = 2 * math.pi * j / N
                    s.v.append(c + ax * (a * math.cos(th)) + bx * (b * math.sin(th)))
                idx.append(list(range(base, base + N)))
        for i in range(len(idx) - 1):
            A, B = idx[i], idx[i + 1]
            for j in range(N):
                j2 = (j + 1) % N
                if len(A) == 1 and len(B) == 1: continue
                if len(A) == 1: s._face((A[0], B[j2], B[j]), mat, smooth)
                elif len(B) == 1: s._face((A[j], A[j2], B[0]), mat, smooth)
                else: s._face((A[j], A[j2], B[j2], B[j]), mat, smooth)
        if cap0 and len(idx[0]) > 1: s._face(idx[0], mat, smooth)
        if cap1 and len(idx[-1]) > 1: s._face(idx[-1], mat, smooth)
    def loft(s, ctrl, profile, mat, n=8, sides=8, smooth=True, wide=None, cap0=True, cap1=True, path=None):
        SIDES_TMP[0] = sides
        pts = path if path is not None else catmull(ctrl, n)
        n = len(pts); rl = []
        for i, (p, a_ax, b_ax) in enumerate(frames(pts, wide)):
            a, b = prof(profile, i / (n - 1))
            rl.append((p, a_ax, b_ax, a, b))
        s.rings(rl, mat, smooth, cap0, cap1)
    def ell(s, c, r, mat, seg=8, rings=5, smooth=True, rot=None):
        rx, ry, rz = r if isinstance(r, (tuple, list)) else (r, r, r)
        c = V(c); R = rot if rot is not None else Matrix.Identity(3)
        def pt(x, y, z): return c + R @ V((x * rx, y * ry, z * rz))
        top = len(s.v); s.v.append(pt(0, 0, 1)); rows = []
        for k in range(1, rings):
            ph = math.pi * k / rings; base = len(s.v)
            for j in range(seg):
                th = 2 * math.pi * j / seg
                s.v.append(pt(math.sin(ph) * math.cos(th), math.sin(ph) * math.sin(th), math.cos(ph)))
            rows.append(list(range(base, base + seg)))
        bot = len(s.v); s.v.append(pt(0, 0, -1))
        for j in range(seg):
            j2 = (j + 1) % seg
            s._face((top, rows[0][j2], rows[0][j]), mat, smooth)
            s._face((bot, rows[-1][j], rows[-1][j2]), mat, smooth)
            for k in range(len(rows) - 1):
                s._face((rows[k][j], rows[k][j2], rows[k + 1][j2], rows[k + 1][j]), mat, smooth)
    def plate(s, c, size, mat, rot=None, taper=0.7, smooth=False):
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2; c = V(c); R = rot if rot is not None else Matrix.Identity(3)
        base = len(s.v)
        for z, tp in ((-hz, 1.0), (hz, taper)):
            for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                s.v.append(c + R @ V((sx * hx * tp, sy * hy * tp, z)))
        for q in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
            s._face([base + i for i in q], mat, smooth)
    def spike(s, base, tip, r, mat, sides=5, bend=(0, 0, 0), smooth=False, r2=0.0):
        base = V(base); tip = V(tip); mid = base.lerp(tip, 0.5) + V(bend)
        s.loft([base, mid, tip], [(0, r), (1, r2)], mat, n=3, sides=sides, smooth=smooth)
    def finish(s):
        me = bpy.data.meshes.new(s.name)
        me.from_pydata([v - s.pivot for v in s.v], [], s.f); me.update()
        for n in MATN: me.materials.append(bpy.data.materials[n])
        for p, mi, sm in zip(me.polygons, s.m, s.sm): p.material_index = mi; p.use_smooth = sm
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me); bm.free(); me.update()
        ob = bpy.data.objects.new(s.name, me); bpy.context.scene.collection.objects.link(ob)
        ob.location = s.pivot; link(ob, s.name, s.pivot, s.parent); return ob

SIDES_TMP = [8]

def link(ob, name, pivot, parent):
    WP[name] = V(pivot); OBJS.append(ob)
    if parent:
        ob.parent = bpy.data.objects[parent]
        ob.matrix_parent_inverse = Matrix.Translation(-WP[parent])

def empty(name, pos, parent=None, kind='PLAIN_AXES', size=0.3):
    e = bpy.data.objects.new(name, None); e.empty_display_type = kind; e.empty_display_size = size
    bpy.context.scene.collection.objects.link(e); e.location = V(pos); link(e, name, pos, parent); return e

def tri_count():
    t = 0
    for o in OBJS:
        if o.type == 'MESH': t += sum(len(p.vertices) - 2 for p in o.data.polygons)
    return t

def bbox():
    bpy.context.view_layer.update()
    lo = V((1e9,) * 3); hi = V((-1e9,) * 3)
    for o in OBJS:
        if o.type != 'MESH': continue
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            for i in range(3): lo[i] = min(lo[i], w[i]); hi[i] = max(hi[i], w[i])
    return lo, hi

# ---------------------------------------------------------------- render / export
def setup_render():
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading; sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = False
    try: sh.studio_light = 'studio.sl'
    except Exception: pass
    sc.render.resolution_x = sc.render.resolution_y = 600; sc.render.film_transparent = False
    try: sc.view_settings.view_transform = 'Standard'
    except Exception: pass
    w = bpy.data.worlds.new("W"); w.color = (0.30, 0.33, 0.37); sc.world = w
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500
    return cam

def shot(cam, direction, ext, path, centre):
    d = V(direction).normalized(); cam.location = centre + d * 120
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.ortho_scale = ext
    bpy.context.scene.render.filepath = path; bpy.ops.render.render(write_still=True)

def previews(tag):
    import numpy as np
    cam = setup_render(); lo, hi = bbox(); c = (lo + hi) / 2; sz = hi - lo
    views = [("front", (0, -1, 0.05), max(sz.x, sz.z)), ("side", (1, 0, 0.05), max(sz.y, sz.z)),
             ("q34", (0.8, -0.9, 0.55), max(sz.x, sz.y, sz.z) * 1.1), ("top", (0, -0.001, 1), max(sz.x, sz.y))]
    files = []
    for nm, d, e in views:
        f = PREV + f"_{tag}_{nm}.png"; shot(cam, d, e * 1.12, f, c); files.append(f)
    stitch(files, PREV + f"{tag}_views.png", 600)
    # modules hidden
    hid = []
    for o in OBJS:
        n = o
        while n is not None:
            if n.name in MODS: hid.append(o); break
            n = n.parent
    for o in hid: o.hide_render = True
    f = PREV + f"_{tag}_nm.png"; shot(cam, (0.8, -0.9, 0.55), max(sz.x, sz.y, sz.z) * 1.23, f, c)
    f2 = PREV + f"_{tag}_nm2.png"; shot(cam, (-0.8, -0.9, 0.55), max(sz.x, sz.y, sz.z) * 1.23, f2, c)
    stitch([f, f2, f, f2], PREV + f"{tag}_nomods.png", 600)
    for o in hid: o.hide_render = False
    bpy.data.objects.remove(cam, do_unlink=True)

def stitch(files, out, tile):
    import numpy as np
    W = tile * 2; arr = np.zeros((W, W, 4), np.float32)
    for k, f in enumerate(files):
        im = bpy.data.images.load(f); px = np.empty(tile * tile * 4, np.float32); im.pixels.foreach_get(px)
        r, c = divmod(k, 2); arr[(1 - r) * tile:(2 - r) * tile, c * tile:(c + 1) * tile] = px.reshape(tile, tile, 4)
    new = bpy.data.images.new("st", W, W, alpha=True); new.pixels.foreach_set(arr.ravel())
    new.filepath_raw = out; new.file_format = 'PNG'; new.save()

def export(name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in OBJS: o.select_set(True)
    bpy.context.view_layer.objects.active = OBJS[0]
    bpy.ops.export_scene.fbx(filepath=OUT + name + ".fbx", use_selection=True, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', bake_space_transform=False, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', use_mesh_modifiers=True,
                             path_mode='COPY', embed_textures=False, add_leaf_bones=False, bake_anim=False)

def finish_boss(name, tag):
    lo, hi = bbox(); sz = hi - lo
    print(f"== {name}: tris={tri_count()} bbox x={sz.x:.2f} y={sz.y:.2f} z={sz.z:.2f} min=({lo.x:.2f},{lo.y:.2f},{lo.z:.2f}) max=({hi.x:.2f},{hi.y:.2f},{hi.z:.2f})")
    print("   top:", sorted(((sum(len(p.vertices)-2 for p in o.data.polygons),o.name) for o in OBJS if o.type=="MESH"),reverse=True)[:8])
    print("   nodes:", ", ".join(o.name for o in OBJS))
    if "nopreview" not in ARGS: previews(tag)
    if "noexport" not in ARGS: export(name)

def eye_on(P_, name, parent, centre, rad3, az, el, r, pushed=1.0, mat="Glow_Eye"):
    """Eye sphere on an ellipsoid skull (centre, radii) at azimuth from front(-Y) toward +X, elevation."""
    a = math.radians(az); e = math.radians(el)
    pos = V(centre) + V((rad3[0] * math.cos(e) * math.sin(a), -rad3[1] * math.cos(e) * math.cos(a), rad3[2] * math.sin(e))) * 1.0
    # push along the outward normal
    nrm = V((math.cos(e) * math.sin(a) / rad3[0], -math.cos(e) * math.cos(a) / rad3[1], math.sin(e) / rad3[2])).normalized()
    pos = pos + nrm * (r * (pushed - 0.6))
    p = P(name, pos, parent); p.ell(pos, r, mat, 6, 3); return p

# ================================================================= B4 WEAVER (red spider-ant)
def build_B4():
    reset_scene({"Chitin_A": (0.26, 0.03, 0.035), "Chitin_B": (0.60, 0.07, 0.05), "Flesh": (0.62, 0.24, 0.26), "Bone": (0.88, 0.82, 0.66),
                 "Dark": (0.025, 0.015, 0.015), "Glow_Eye": (1.0, 0.25, 0.05), "Glow_Core": (1.0, 0.65, 0.15), "Accent": (0.95, 0.10, 0.07)})
    root = bpy.data.objects.new("B4_Weaver", None); bpy.context.scene.collection.objects.link(root); link(root, "B4_Weaver", (0, 0, 0), None)
    BZ = 2.6
    # ---- Body (thorax)
    hipy = [-1.0, -0.35, 0.3, 0.95]
    knees = [(3.0, -3.0, 4.8), (3.4, -1.2, 5.0), (3.4, 1.4, 5.0), (3.0, 3.2, 4.7)]
    feet = [(4.8, -4.6, 0), (5.0, -2.0, 0), (5.0, 2.2, 0), (4.6, 4.6, 0)]
    b = P("Body", (0, 0, BZ), "B4_Weaver")
    b.loft([(0, -1.6, BZ), (0, -0.3, BZ + 0.1), (0, 1.3, BZ)], [(0, .35, .32), (.3, .85, .72), (.65, .85, .7), (1, .45, .4)], "Chitin_A", n=9, sides=10, wide=(1, 0, 0))
    for i, y in enumerate((-0.9, -0.1, 0.7)):      # dorsal armour plates
        b.plate((0, y, BZ + 0.62), (1.0 - i * 0.1, 0.7, 0.28), "Chitin_B", taper=0.7)
        b.plate((0, y, BZ + 0.78), (0.28, 0.6, 0.12), "Accent", taper=0.6)
    for i in range(6): b.spike((0, -1.1 + i * 0.42, BZ + 0.62), (0, -1.0 + i * 0.42, BZ + 1.0 - i * 0.03), 0.07, "Bone", 4)
    b.ell((0, -1.55, BZ + 0.05), (0.42, 0.28, 0.4), "Dark", 8, 5)          # neck joint
    for side in (1, -1):
        for i, y in enumerate(hipy):
            leg = ("L" if side > 0 else "R") + str(i + 1)
            flesh = leg in ("L2", "R3")                                 # socket under module legs
            b.ell((side * 0.82, y, BZ - 0.05), (0.34, 0.34, 0.34), "Dark", 8, 5)
            if flesh: b.ell((side * 0.98, y, BZ - 0.02), (0.2, 0.42, 0.42), "Flesh", 8, 5)
        b.ell((side * 0.55, -1.7, BZ - 0.4), (0.25, 0.22, 0.25), "Dark", 7, 4)  # palp sockets
    b.finish()
    empty("Mark_Top", (0, 0, 6.3), "Body")

    # ---- legs
    def leg(side, i, mod=False, blade=False, twist=False, fat=1.0):
        tag = ("L" if side > 0 else "R") + str(i + 1)
        nm = ("Mod_Leg" + tag) if mod else ("Leg_" + tag)
        hip = V((side * 0.88, hipy[i], BZ - 0.05)); kn = V((side * knees[i][0], knees[i][1], knees[i][2])); ft = V((side * feet[i][0], feet[i][1], 0.0))
        r = 0.25 * fat
        up = P(nm, hip, "Body", module=mod)
        mid = hip.lerp(kn, 0.5) + V((side * 0.12, 0, 0.35))
        up.loft([hip, mid, kn], [(0, r * 1.3), (.15, r * 1.35), (.55, r * 1.0), (.9, r * 0.85), (1, r * 0.8)], "Chitin_A", n=5, sides=6)
        d = (kn - hip).normalized()
        for t in (0.3, 0.62):
            c = hip.lerp(kn, t) + V((0, 0, r * 1.0)) + V((side * 0.1, 0, 0.18))
            up.plate(c, (r * 2.1, (kn - hip).length * 0.22, r * 0.8), "Chitin_B", rot=along(d), taper=0.55)
        up.ell(kn, r * 1.45, "Dark", 6, 3)
        up.spike(kn + V((0, 0, r)), kn + V((side * 0.15, -0.1, r * 3.0)), r * 0.9, "Bone", 5)
        up.finish()
        lo = P(nm + "_Low", kn, nm, module=False)
        if twist:
            d2 = (ft - kn).normalized(); u = d2.cross(V((0, 0, 1))).normalized(); v = d2.cross(u).normalized()
            for ph in (0.0, math.pi):
                pts = []
                for k in range(10):
                    t = k / 9; off = 0.34 * math.sin(math.pi * t) ** 0.7
                    pts.append(kn.lerp(ft, t) + (u * math.cos(ph + t * 8.5) + v * math.sin(ph + t * 8.5)) * off)
                lo.loft(None, [(0, r * 0.8), (.5, r * 0.55), (1, r * 0.2)], "Chitin_A" if ph == 0 else "Flesh", sides=6, path=pts)
            lo.ell(kn + (ft - kn) * 0.5, (0.32, 0.32, 0.3), "Dark", 7, 4)
        else:
            m2 = kn.lerp(ft, 0.5) + V((side * 0.35, 0, 0.1))
            path = catmull([kn, m2, ft], 9)
            ic = int(len(path) * (0.4 if blade else 0.88))
            lo.loft(None, [(0, r * 0.8), (.25, r * 0.75), (.7, r * 0.5), (1, r * 0.3)], "Chitin_A", sides=6, path=path[:ic + 1])
            if blade:
                bp = path[ic:]
                lo.ell(bp[0], r * 0.7, "Dark", 6, 4)
                lo.loft(None, [(0, 0.16, 0.08), (.3, 0.42, 0.07), (.75, 0.3, 0.05), (1, 0, 0)], "Bone", sides=4, smooth=False, wide=(0, 1, 0), path=bp)
            else:
                lo.loft(None, [(0, r * 0.4), (1, 0)], "Bone", sides=5, smooth=False, path=path[ic:])
        if not twist:
            lo.spike(kn.lerp(ft, 0.25), kn.lerp(ft, 0.25) + V((side * 0.3, 0.2, 0.5)), r * 0.35, "Bone", 4)
        lo.finish()
    for side in (1, -1):
        for i in range(4):
            tag = ("L" if side > 0 else "R") + str(i + 1)
            leg(side, i, mod=tag in ("L2", "R3"), blade=tag in ("L2", "R3"), twist=(tag == "R1"), fat=1.25 if tag == "L1" else (0.9 if tag == "R4" else 1.0))

    # ---- Head
    hp = V((0, -1.7, BZ + 0.05)); hc = V((0, -2.45, BZ + 0.0)); hr = (0.78, 0.85, 0.7)
    h = P("Head", hp, "Body")
    h.ell(hc, hr, "Chitin_A", 10, 6)
    h.plate(hc + V((0, -0.7, -0.12)), (0.5, 0.3, 0.5), "Bone", rot=Matrix.Rotation(math.radians(90), 3, 'X'), taper=0.6)
    h.plate(hc + V((0, 0.0, 0.62)), (0.5, 1.2, 0.2), "Chitin_B", taper=0.6)
    for k, (dx, ang) in enumerate(((0.0, 0), (-0.3, 25), (0.28, -30), (0.12, 55))):
        h.plate(hc + V((dx, -0.78, 0.05 + 0.14 * k)), (0.04, 0.05, 0.5 - 0.05 * k), "Dark", rot=Matrix.Rotation(math.radians(ang), 3, 'Y'), taper=1.0)
    h.plate(hc + V((0.0, -0.8, -0.18)), (0.2, 0.08, 0.28), "Dark", taper=0.7)   # nose slit
    h.ell(hc + V((0.5, -0.38, -0.32)), (0.12, 0.16, 0.12), "Flesh", 6, 3)
    for sd in (1, -1):
        h.ell(V((sd * 0.38, -3.05, BZ - 0.42)), (0.26, 0.26, 0.24), "Dark", 7, 4)  # fang hinge sockets
        h.spike(V((sd * 0.7, -2.2, BZ + 0.45)), V((sd * 1.05, -2.0, BZ + 1.05)), 0.09, "Bone", 4)
    h.finish()
    big = [(18, 22), (-18, 22), (46, 18), (-46, 18)]
    small = [(25, 60), (-25, 60), (62, 52), (-62, 52), (84, 28), (-84, 28), (80, -8), (-80, -8)]
    for i, (az, el) in enumerate(big + small):
        rr = 0.19 if i < 4 else 0.1
        eye_on(h, "Eye_%02d" % (i + 1), "Head", hc, hr, az, el, rr, 1.0).finish()
    empty("Mark_Mouth", (0, -3.15, BZ - 0.5), "Head")

    # ---- fangs (modules)
    for sd, ln in ((1, 1.0), (-1, 1.18)):
        nm = "Mod_FangL" if sd > 0 else "Mod_FangR"
        piv = V((sd * 0.38, -3.05, BZ - 0.42)); f = P(nm, piv, "Head", module=True)
        pts = [V((0, 0, 0)), V((-sd * 0.02, -0.3, -0.4 * ln)), V((-sd * 0.22, -0.5, -1.0 * ln)), V((-sd * 0.5, -0.4, -1.6 * ln))]
        f.loft([piv + p for p in pts], [(0, 0.3), (.2, 0.26), (.6, 0.17), (1, 0)], "Bone", n=10, sides=6)
        f.ell(piv, (0.33, 0.33, 0.3), "Chitin_B", 8, 5)
        f.ell(piv + V((0, -0.18, -0.5)), (0.17, 0.17, 0.22), "Flesh", 6, 4)
        for k in range(3): f.spike(piv + V((sd * 0.12, -0.35, -0.5 - 0.45 * k)), piv + V((sd * 0.3, -0.6, -0.5 - 0.45 * k)), 0.05, "Bone", 3)
        f.finish()

    # ---- pedipalps
    for sd in (1, -1):
        nm = "Arm_L" if sd > 0 else "Arm_R"
        piv = V((sd * 0.55, -1.7, BZ - 0.4)); k = piv + V((sd * 0.55, -1.0, -0.6)); tip = piv + V((sd * 0.3, -2.3, -1.5))
        a = P(nm, piv, "Body"); a.loft([piv, piv.lerp(k, 0.5) + V((0, 0, 0.1)), k], [(0, 0.2), (.5, 0.17), (1, 0.14)], "Chitin_A", n=6, sides=6)
        a.ell(k, 0.2, "Dark", 6, 4); a.finish()
        lo = P(nm + "_Low", k, nm)
        lo.loft([k, k.lerp(tip, 0.5), tip], [(0, 0.16), (.6, 0.12 if sd > 0 else 0.1), (1, 0.05)], "Chitin_B", n=6, sides=6)
        if sd < 0: lo.ell(k.lerp(tip, 0.82), (0.3, 0.34, 0.3), "Flesh", 7, 4)
        else:
            lo.spike(tip, tip + V((-0.2, -0.45, -0.4)), 0.07, "Bone", 4)
            lo.spike(tip, tip + V((0.25, -0.4, -0.45)), 0.07, "Bone", 4)
        lo.finish()

    # ---- Gaster
    gp = V((0, 1.3, BZ)); g = P("Gaster", gp, "Body")
    g.loft([(0, 1.3, BZ), (0, 2.3, BZ + 0.25), (0, 3.4, BZ + 0.1), (0, 4.4, BZ - 0.25)],
           [(0, .14), (.12, .75, .7), (.45, 1.35, 1.25), (.8, 1.1, 1.0), (1, .4, .4)], "Chitin_A", n=9, sides=10, wide=(1, 0, 0))
    g.ell((0, 1.4, BZ), (0.3, 0.3, 0.3), "Dark", 6, 4)
    for i, y in enumerate((1.9, 2.4, 2.9, 3.4)):                    # dorsal ridges
        hh = 1.38 - abs(y - 2.7) * 0.5
        g.plate((0, y, BZ + hh - 0.2), (1.0, 0.4, 0.3), "Chitin_B", taper=0.6)
        g.plate((0, y + 0.1, BZ + hh - 0.02), (0.3, 0.2, 0.12), "Accent", taper=0.6)
    g.ell((0, 3.0, BZ + 1.15), (0.55, 0.6, 0.35), "Flesh", 8, 5)
    g.ell((0, 3.0, BZ + 1.28), (0.34, 0.34, 0.28), "Glow_Core", 8, 5)
    for k in range(6):
        a = k * math.pi / 3 + 0.3; g.spike(V((math.cos(a) * 0.6, 3.0 + math.sin(a) * 0.65, BZ + 1.1)), V((math.cos(a) * 0.85, 3.0 + math.sin(a) * 0.95, BZ + 1.75 + 0.1 * (k % 2))), 0.1, "Bone", 4, bend=(0, 0, 0.1))
    for (x, y, z, rr) in ((1.1, 3.0, BZ + 0.2, 0.42), (-1.15, 2.6, BZ + 0.1, 0.5), (1.0, 3.8, BZ - 0.1, 0.32), (-0.95, 3.6, BZ - 0.25, 0.28)):   # silk glands
        g.ell((x, y, z), (rr * 0.8, rr * 1.3, rr), "Flesh", 8, 5)
    for sd in (1, -1):
        g.ell((sd * 0.4, 4.2, BZ - 0.3), (0.34, 0.3, 0.34), "Flesh", 7, 4)      # sockets under the spinnerets
        g.ell((sd * 0.4, 4.34, BZ - 0.3), (0.2, 0.2, 0.2), "Dark", 6, 4)
    g.ell((0, 4.35, BZ - 0.3), (0.2, 0.3, 0.2), "Dark", 7, 4)                   # fixed central nozzle
    g.finish()
    empty("Mark_Core", (0, 3.0, BZ + 1.3), "Gaster")
    sp = V((0.95, 1.9, BZ + 0.7)); st = P("Leg_Stump", sp, "Gaster")
    st.loft([sp, sp + V((0.55, 0.1, 0.5)), sp + V((0.95, 0.35, 0.65)), sp + V((1.15, 0.7, 0.35))], [(0, 0.33), (.5, 0.24), (.85, 0.16), (1, 0.1)], "Flesh", n=8, sides=6)
    st.ell(sp, (0.34, 0.34, 0.3), "Dark", 6, 4)
    st.spike(sp + V((1.15, 0.7, 0.35)), sp + V((1.2, 1.05, 0.05)), 0.1, "Bone", 4); st.spike(sp + V((0.9, 0.35, 0.65)), sp + V((1.05, 0.2, 1.05)), 0.07, "Bone", 4)
    st.finish()
    for sd in (1, -1):
        nm = "Mod_SpinL" if sd > 0 else "Mod_SpinR"
        piv = V((sd * 0.4, 4.2, BZ - 0.3)); s = P(nm, piv, "Gaster", module=True)
        pts = [piv + V((0, 0, 0)), piv + V((sd * 0.05, 0.5, -0.1)), piv + V((sd * 0.25, 0.95, -0.45)), piv + V((sd * 0.35, 1.2, -0.95))]
        s.loft(pts, [(0, 0.3), (.4, 0.22), (.85, 0.24), (1, 0.34)], "Flesh", n=9, sides=7, cap1=False)
        s.ell(pts[-1] + V((0, 0.02, -0.05)), (0.24, 0.24, 0.22), "Dark", 7, 4)
        s.ell(pts[0], (0.3, 0.3, 0.3), "Chitin_B", 7, 4)
        s.ell(pts[-1] + V((sd * 0.05, 0.1, -0.25)), (0.14, 0.14, 0.14), "Bone", 6, 3)
        for k in range(2): s.spike(pts[1] + V((0, 0.1, 0.2)), pts[1] + V((sd * 0.3, 0.3, 0.55 + k * 0.1)), 0.06, "Bone", 3)
        s.finish()
    finish_boss("B4_Weaver", "B4")

# ================================================================= B5 REAPER (black mantis-ant)
def build_B5():
    reset_scene({"Chitin_A": (0.035, 0.035, 0.045), "Chitin_B": (0.14, 0.13, 0.17), "Flesh": (0.48, 0.08, 0.10), "Bone": (0.93, 0.91, 0.83),
                 "Dark": (0.008, 0.008, 0.01), "Glow_Eye": (1.0, 0.08, 0.05), "Glow_Core": (1.0, 0.22, 0.12), "Accent": (0.85, 0.04, 0.04)})
    root = bpy.data.objects.new("B5_Reaper", None); bpy.context.scene.collection.objects.link(root); link(root, "B5_Reaper", (0, 0, 0), None)
    BP = V((0, 0.1, 5.0))
    # ---- Body: upright slim thorax with exposed ribs
    b = P("Body", BP, "B5_Reaper")
    b.loft([(0, 0.5, 3.3), (0, 0.15, 4.8), (0, -0.3, 6.5)], [(0, .32, .32), (.22, .72, .6), (.55, .8, .66), (.9, .55, .45), (1, .3, .3)], "Chitin_A", n=9, sides=10, wide=(1, 0, 0))
    b.ell((0, -0.25, 4.9), (0.48, 0.35, 1.05), "Flesh", 8, 6)                               # rib window interior
    b.ell((0, -0.55, 4.9), (0.3, 0.2, 0.3), "Glow_Core", 8, 5)
    for k, z in enumerate((4.15, 4.5, 4.85, 5.2, 5.55)):                                    # ribs
        w = 0.66 - abs(z - 4.85) * 0.12
        arc = [V((-w, -0.1, z)), V((-w * 0.6, -0.56, z + 0.04)), V((0, -0.7, z + 0.07)), V((w * 0.6, -0.56, z + 0.04)), V((w, -0.1, z))]
        b.loft(arc, [(0, 0.06), (.5, 0.075), (1, 0.06)], "Bone", n=9, sides=5)
    for sd in (1, -1):
        b.ell((sd * 0.92, -0.3, 6.0), (0.42, 0.42, 0.42), "Dark", 8, 5)                    # shoulder sockets
        b.ell((sd * 0.55, 0.2, 3.65), (0.3, 0.3, 0.3), "Dark", 7, 4)                       # hips
        b.ell((sd * 0.33, 0.42, 6.05), (0.22, 0.22, 0.22), "Dark", 6, 4)                   # wing roots
        b.ell((sd * 0.5, 0.3, 5.9), (0.16, 0.16, 0.5), "Flesh", 6, 4)
    b.ell((0, -0.35, 6.55), (0.34, 0.3, 0.2), "Flesh", 7, 4)                              # neck socket
    for k in range(5): b.spike((0, 0.55 - k * 0.04, 4.0 + k * 0.5), (0, 0.9 - k * 0.04, 4.15 + k * 0.5), 0.07, "Bone", 4)   # spine
    for z, w in ((6.15, 0.55), (5.6, 0.7)):
        b.plate((0, 0.15, z), (w * 1.5, 0.5, 0.22), "Chitin_B", taper=0.6)
    b.plate((0, -0.48, 6.3), (0.5, 0.12, 0.1), "Accent", taper=0.7)
    b.plate((0, -0.5, 3.8), (0.7, 0.12, 0.14), "Accent", taper=0.7)
    b.finish()
    empty("Mark_Core", (0, -0.55, 4.9), "Body"); empty("Mark_Top", (0, -1.4, 10.4), "Body")

    # ---- Neck, Head
    hj = V((0, -1.4, 8.3)); nk = V((0, -0.35, 6.5))
    n_ = P("Neck", nk, "Body")
    n_.loft([nk, V((0, -0.65, 7.4)), hj], [(0, 0.3), (.5, 0.2), (1, 0.22)], "Chitin_A", n=8, sides=8)
    for t in (0.15, 0.35, 0.55, 0.75):
        c = nk.lerp(hj, t) + V((0, -0.05, 0)); n_.ell(c, (0.3, 0.12, 0.3), "Chitin_B", 7, 3)
    for sd in (1, -1): n_.spike(nk.lerp(hj, 0.5) + V((sd * 0.18, 0.0, 0)), nk.lerp(hj, 0.5) + V((sd * 0.5, 0.35, 0.1)), 0.06, "Bone", 4)
    n_.ell(hj, (0.3, 0.3, 0.26), "Dark", 7, 4)
    n_.finish()
    he = empty("Head", hj, "Neck")
    hc = V((0, -1.85, 8.95)); hr = (0.8, 0.5, 0.56)
    h = P("Mod_Head", hj, "Head", module=True)
    h.ell(hc, hr, "Chitin_A", 11, 6)
    h.loft([hc, hc + V((0, -0.35, -0.55)), hc + V((0, -0.6, -1.0))], [(0, 0.55, 0.4), (.6, 0.3, 0.22), (1, 0.12, 0.1)], "Chitin_A", n=6, sides=8, wide=(1, 0, 0))
    h.plate(hc + V((0, -0.2, 0.5)), (0.6, 0.8, 0.14), "Chitin_B", taper=0.6)
    h.plate(hc + V((0, -0.52, 0.2)), (0.1, 0.1, 0.5), "Accent", taper=0.8)
    h.ell(hc + V((0, -0.62, -0.95)), (0.2, 0.16, 0.14), "Dark", 7, 4)                      # mouth
    for k in range(3): h.spike(hc + V((0, 0.2 + 0.1 * k, 0.45 + 0.02 * k)), hc + V((0, 0.9 + 0.1 * k, 0.8 - 0.1 * k)), 0.09 - 0.01 * k, "Bone", 4)
    for sd in (1, -1):
        h.spike(hc + V((sd * 0.3, -0.2, 0.5)), hc + V((sd * 1.0, 0.4, 1.25)), 0.035, "Bone", 3, bend=(sd * 0.25, -0.1, 0.1))   # antennae
    h.finish()
    # eyes: two giants + twelve tiny
    p1 = hc + V((0.58, -0.28, 0.12)); p2 = hc + V((-0.58, -0.28, 0.12))
    for nm, pos, sd in (("Eye_01", p1, 1), ("Eye_02", p2, -1)):
        e = P(nm, pos, "Mod_Head"); e.ell(pos, (0.26, 0.2, 0.36), "Glow_Eye", 8, 5); e.finish()
    ring = [(15, 42), (-15, 42), (42, 40), (-42, 40), (68, 36), (-68, 36), (24, 62), (-24, 62), (52, 58), (-52, 58), (8, 78), (-8, 78)]
    for i, (az, el) in enumerate(ring):
        eye_on(h, "Eye_%02d" % (i + 3), "Mod_Head", hc, hr, az, el, 0.075, 1.0).finish()
    for sd in (1, -1):
        nm = "Mandible_L" if sd > 0 else "Mandible_R"
        piv = hc + V((sd * 0.16, -0.62, -0.95)); m = P(nm, piv, "Mod_Head")
        m.loft([piv, piv + V((-sd * 0.05, -0.3, -0.3)), piv + V((-sd * 0.3, -0.5, -0.55))], [(0, 0.1), (.5, 0.085), (1, 0)], "Bone", n=6, sides=5)
        m.finish()
    empty("Mark_Mouth", hc + V((0, -0.8, -1.0)), "Head")

    # ---- Gaster: thin whip tail
    gp = V((0, 0.55, 3.5)); g = P("Gaster", gp, "Body")
    path = catmull([gp, (0, 1.6, 3.25), (0, 3.0, 3.5), (0, 4.4, 4.5), (0, 5.2, 5.7), (0, 4.9, 6.8)], 16)
    g.loft(None, [(0, 0.4), (.1, 0.5), (.3, 0.36), (.6, 0.2), (.9, 0.085), (1, 0.0)], "Chitin_A", sides=7, path=path)
    g.ell((0, 1.05, 3.5), (0.5, 0.75, 0.5), "Chitin_B", 8, 5)
    for k, t in enumerate((0.14, 0.26, 0.38, 0.5, 0.62, 0.74)):
        i = int(t * 15); a, bb = prof([(0, 0.4), (.1, 0.5), (.3, 0.36), (.6, 0.2), (.9, 0.085), (1, 0.0)], t)
        d = path[i + 1] - path[i - 1]
        g.ell(path[i], (a * 1.15, 0.05, a * 1.15), "Accent" if k % 2 == 0 else "Chitin_B", 8, 3, rot=along(d))
    g.spike(path[-1] + V((0, 0.0, 0.05)), path[-1] + V((0, -0.5, 0.55)), 0.05, "Bone", 4)
    g.spike(path[-2], path[-2] + V((0, 0.35, 0.45)), 0.05, "Bone", 3)
    g.finish()

    # ---- walking legs (4): L1 L2 R1 R2 (R2 = bone stilt)
    spec = {"L1": ((0.55, -0.15, 3.65), (2.0, -1.0, 4.35), (3.4, -2.1, 0.0)), "L2": ((0.55, 0.55, 3.65), (2.1, 1.1, 4.25), (3.6, 2.4, 0.0)),
            "R1": ((-0.55, -0.15, 3.65), (-2.0, -1.0, 4.35), (-3.4, -2.1, 0.0)), "R2": ((-0.55, 0.55, 3.65), (-1.6, 1.0, 3.9), (-2.4, 2.1, 0.0))}
    for tag, (hp_, kn_, ft_) in spec.items():
        hip, kn, ft = V(hp_), V(kn_), V(ft_); nm = "Leg_" + tag; sd = 1 if tag[0] == "L" else -1
        stilt = tag == "R2"
        up = P(nm, hip, "Body")
        up.loft([hip, hip.lerp(kn, 0.5) + V((0, 0, 0.3)), kn], [(0, 0.26), (.3, 0.23), (1, 0.17)], "Chitin_A" if not stilt else "Chitin_B", n=5, sides=6)
        up.plate(hip.lerp(kn, 0.5) + V((0, 0, 0.3)), (0.4, 1.0, 0.18), "Chitin_B", rot=along(kn - hip), taper=0.6)
        up.ell(kn, 0.28, "Dark", 6, 3)
        up.spike(kn + V((0, 0, 0.2)), kn + V((sd * 0.1, -0.1, 1.0)), 0.12, "Bone", 4)
        up.finish()
        lo = P(nm + "_Low", kn, nm)
        if stilt:
            lo.loft([kn, kn.lerp(ft, 0.5), ft + V((0, 0, 0.15))], [(0, 0.2), (.5, 0.17), (1, 0.2)], "Bone", n=8, sides=6)
            for t in (0.2, 0.4, 0.6, 0.8):
                c = kn.lerp(ft, t); lo.ell(c, (0.24, 0.24, 0.07), "Dark", 7, 3)
            lo.ell(kn + (ft - kn) * 0.12, (0.3, 0.28, 0.28), "Flesh", 7, 4)
            lo.plate(ft + V((0, 0, 0.05)), (0.7, 0.9, 0.1), "Bone", taper=0.6)
        else:
            mid = kn.lerp(ft, 0.5) + V((sd * 0.3, 0, 0.2)); path = catmull([kn, mid, ft], 9)
            lo.loft(None, [(0, 0.17), (.3, 0.14), (.8, 0.09), (1, 0.0)], "Chitin_A", sides=6, path=path)
            for t in (0.15, 0.3):
                i = int(t * 8); lo.spike(path[i], path[i] + V((sd * 0.2, 0.15, 0.4)), 0.06, "Bone", 3)
            lo.ell(path[-1] + V((0, 0, 0.12)), (0.12, 0.12, 0.12), "Bone", 5, 3)
        lo.finish()

    # ---- blades
    def scythe(sd):
        sh = V((sd * 0.95, -0.3, 6.0)); el = V((sd * 1.9, -1.8, 5.2))
        a = P("Mod_BladeL", sh, "Body", module=True)
        a.loft([sh, sh.lerp(el, 0.5) + V((0, 0, 0.15)), el], [(0, 0.4), (.4, 0.4), (1, 0.32)], "Chitin_A", n=6, sides=8)
        a.plate(sh.lerp(el, 0.45) + V((0, 0, 0.45)), (0.6, 1.0, 0.2), "Chitin_B", rot=along(el - sh), taper=0.6)
        a.ell(el, 0.4, "Dark", 7, 4)
        for k, (dx, dy, dz) in enumerate(((0.3, 0.1, 0.9), (0.55, -0.1, 0.7), (0.75, -0.3, 0.45))):
            a.spike(el + V((dx * 0.2, dy * 0.2, 0.25)), el + V((dx, dy - 0.2, dz)), 0.14 - 0.02 * k, "Bone", 4)
        a.finish()
        lo = P("Mod_BladeL_Low", el, "Mod_BladeL")
        pts = catmull([el, (1.9 + 0.7, -3.8, 6.2), (2.6, -5.2, 7.8), (2.0, -5.5, 9.2), (1.2, -4.7, 9.95)], 20)
        pts = [V((sd * p.x, p.y, p.z)) for p in pts]
        prf = [(0, 0.28, 0.12), (.1, 0.5, 0.12), (.35, 0.78, 0.09), (.7, 0.55, 0.07), (1, 0, 0)]
        lo.loft(None, prf, "Chitin_A", sides=6, smooth=False, wide=(0, 0, 1), path=pts)
        fr = frames(pts, (0, 0, 1)); N = len(fr)
        edge = [fr[i][0] + fr[i][1] * (prof(prf, i / (N - 1))[0] * 0.85) for i in range(N)]
        lo.loft(None, [(0, 0.07, 0.05), (.5, 0.09, 0.05), (1, 0, 0)], "Bone", sides=4, smooth=False, wide=(0, 0, 1), path=edge)
        for i in range(3, N - 2, 2):
            q = fr[i]; w = prof(prf, i / (N - 1))[0]
            lo.spike(q[0] + q[1] * w * 0.8, q[0] + q[1] * (w * 0.8 + 0.45), 0.07, "Accent", 3, smooth=False)
        lo.ell(el, 0.36, "Dark", 7, 4)
        lo.finish()
    scythe(1)
    sh = V((-0.95, -0.3, 6.0)); el = V((-1.7, -1.5, 5.0)); wr = V((-1.9, -3.1, 4.5))
    a = P("Mod_BladeR", sh, "Body", module=True)
    a.loft([sh, sh.lerp(el, 0.5) + V((0, 0, 0.1)), el], [(0, 0.33), (.5, 0.3), (1, 0.27)], "Chitin_A", n=5, sides=8)
    a.ell(el, 0.33, "Dark", 7, 4); a.plate(sh.lerp(el, 0.5) + V((0, 0, 0.35)), (0.45, 0.8, 0.16), "Chitin_B", rot=along(el - sh), taper=0.6)
    a.spike(el + V((0, 0.1, 0.2)), el + V((-0.2, 0.3, 0.95)), 0.1, "Bone", 4); a.spike(el + V((-0.1, 0, 0.1)), el + V((-0.55, 0.0, 0.6)), 0.09, "Bone", 4)
    a.finish()
    lo = P("Mod_BladeR_Low", el, "Mod_BladeR")
    lo.loft([el, el.lerp(wr, 0.5) + V((0, 0, 0.1)), wr], [(0, 0.27), (.6, 0.28), (1, 0.3)], "Chitin_A", n=5, sides=8)
    lo.plate(el.lerp(wr, 0.5) + V((0, 0, 0.3)), (0.4, 0.9, 0.14), "Accent", rot=along(wr - el), taper=0.6)
    pc = wr + V((0, -0.35, -0.05)); lo.ell(pc, (0.42, 0.55, 0.4), "Chitin_B", 8, 5)
    fx = catmull([pc + V((-0.2, -0.3, 0.05)), V((-1.7, -4.6, 4.7)), V((-1.3, -5.3, 4.5))], 8)           # fixed finger
    mv = catmull([pc + V((0.2, -0.3, -0.1)), V((-2.5, -4.6, 4.2)), V((-1.9, -5.3, 4.35))], 8)           # moving finger (curls in)
    lo.loft(None, [(0, 0.26, 0.2), (.5, 0.22, 0.17), (1, 0, 0)], "Bone", sides=6, path=fx)
    lo.loft(None, [(0, 0.26, 0.2), (.5, 0.2, 0.15), (1, 0, 0)], "Bone", sides=6, path=mv)
    for p in fx[2:7:2]: lo.spike(p + V((0.1, 0, -0.1)), p + V((0.35, -0.1, -0.25)), 0.06, "Bone", 3)
    for p in mv[2:7:2]: lo.spike(p + V((-0.05, 0, 0.1)), p + V((-0.3, -0.1, 0.3)), 0.06, "Bone", 3)
    lo.ell(wr, 0.32, "Dark", 7, 4)
    lo.finish()

    # ---- wings (folded)
    for sd in (1, -1):
        nm = "Mod_WingL" if sd > 0 else "Mod_WingR"
        root_ = V((sd * 0.35, 0.4, 6.1)); w = P(nm, root_, "Body", module=True)
        ln = 1.0 if sd > 0 else 0.72
        ctrl = [root_, root_ + V((sd * 0.25, 1.4 * ln, -0.1)), root_ + V((sd * 0.4, 3.2 * ln, -0.7)), root_ + V((sd * 0.25, 4.7 * ln, -1.7))]
        pts = catmull(ctrl, 11)
        prf = [(0, 0.12, 0.05), (.2, 0.5, 0.04), (.6, 0.55, 0.035), (.9, 0.3, 0.03), (1, 0, 0)]
        w.loft(None, prf, "Chitin_B", sides=6, smooth=False, wide=(1, 0, 0), path=pts)
        w.loft(None, [(0, 0.06, 0.07), (.9, 0.05, 0.06), (1, 0, 0)], "Accent", sides=4, smooth=False, wide=(1, 0, 0), path=[p + V((0, 0, 0.06)) for p in pts])
        w.ell(root_, (0.2, 0.2, 0.18), "Dark", 6, 3)
        w.finish()
    finish_boss("B5_Reaper", "B5")

# ================================================================= B6 LEVIATHAN (white colossus with a live hill)
def dome(s, c, rx, ry, h, mat, seg=14, rings=6, smooth=True):
    """Lumpy mound with flat base (closed). Returns surface function (theta,phi)->(point, normal)."""
    c = V(c)
    def m(th, ph): return 1 + 0.06 * math.sin(2 * th + 1.0) + 0.05 * math.sin(5 * th + 3 * ph) + 0.04 * math.sin(3 * ph + th)
    def pt(th, ph):
        k = m(th, ph) if ph > 0 else 1.0
        return c + V((rx * k * math.sin(ph) * math.cos(th), ry * k * math.sin(ph) * math.sin(th), h * math.cos(ph) * (0.96 + 0.04 * k)))
    apex = len(s.v); s.v.append(pt(0, 0)); rows = []
    for k in range(1, rings + 1):
        ph = (math.pi / 2) * k / rings; base = len(s.v)
        for j in range(seg): s.v.append(pt(2 * math.pi * j / seg, ph))
        rows.append(list(range(base, base + seg)))
    for j in range(seg):
        j2 = (j + 1) % seg
        s._face((apex, rows[0][j2], rows[0][j]), mat, smooth)
        for k in range(rings - 1): s._face((rows[k][j], rows[k][j2], rows[k + 1][j2], rows[k + 1][j]), mat, smooth)
    s._face(list(reversed(rows[-1])), mat, smooth)
    def surf(thd, phd):
        th, ph = math.radians(thd), math.radians(phd); p = pt(th, ph); d = p - c
        n = V((d.x / rx ** 2, d.y / ry ** 2, d.z / h ** 2)).normalized(); return p, n
    return surf

def mush(s, pos, h, r, up=(0, 0, 1)):
    pos = V(pos); u = V(up).normalized()
    s.loft([pos - u * 0.1, pos + u * h * 0.5, pos + u * h], [(0, r * 0.35), (1, r * 0.25)], "Bone", n=3, sides=5)
    s.ell(pos + u * (h + r * 0.1), (r, r, r * 0.55), "Flesh", 7, 3, rot=zdir(u))

BODYCTRL = [(0, -7.5, 6.0), (0, -3, 6.5), (0, 2, 6.6), (0, 6.5, 6.0)]
BODYPROF = [(0, 2.0, 1.8), (.15, 3.4, 2.1), (.5, 4.2, 2.45), (.85, 3.8, 2.2), (1, 2.4, 1.8)]
_BP = catmull(BODYCTRL, 90)

def bsurf(y):
    i = min(range(len(_BP)), key=lambda k: abs(_BP[k].y - y)); a, b = prof(BODYPROF, i / (len(_BP) - 1)); return _BP[i].z, a, b

def side_x(y, z):
    cz, a, b = bsurf(y); q = max(0.0, 1 - ((z - cz) / b) ** 2); return a * math.sqrt(q)

def build_B6():
    reset_scene({"Chitin_A": (0.84, 0.80, 0.68), "Chitin_B": (0.42, 0.33, 0.24), "Flesh": (0.56, 0.36, 0.38), "Bone": (0.96, 0.94, 0.86),
                 "Dark": (0.03, 0.025, 0.025), "Glow_Eye": (0.85, 0.95, 1.0), "Glow_Core": (0.65, 0.9, 1.0), "Accent": (0.62, 0.55, 0.38)})
    root = bpy.data.objects.new("B6_Leviathan", None); bpy.context.scene.collection.objects.link(root); link(root, "B6_Leviathan", (0, 0, 0), None)
    BP = V((0, 0, 6.2))
    legs = [("L1", -4.5), ("L2", 0.5), ("L3", 5.4)]
    HZ = 4.9
    # ---- Body
    b = P("Body", BP, "B6_Leviathan")
    b.loft(BODYCTRL, BODYPROF, "Chitin_A", n=12, sides=12, wide=(1, 0, 0))
    # head socket (flesh)
    b.ell((0, -7.6, 6.1), (1.7, 0.6, 1.5), "Flesh", 8, 5); b.ell((0, -7.85, 6.1), (1.0, 0.4, 0.9), "Dark", 7, 4)
    # crater under the hill
    b.ell((0, 0.8, 8.95), (3.1, 4.0, 0.5), "Flesh", 12, 4); b.ell((0, 0.8, 9.2), (1.4, 1.8, 0.35), "Dark", 8, 3)
    for k in range(6):
        a = k * math.pi / 3; b.spike((math.cos(a) * 3.0, 0.8 + math.sin(a) * 3.9, 9.05), (math.cos(a) * 3.2, 0.8 + math.sin(a) * 4.2, 9.9), 0.22, "Bone", 3)
    # leg sockets
    HIP = {}
    for tag, y in legs:
        for sd in (1, -1):
            x = side_x(y, HZ) * 0.92; name = ("L" if sd > 0 else "R") + tag[1]; HIP[name] = V((sd * x, y, HZ))
            b.ell(HIP[name], (1.35, 1.35, 1.35), "Dark", 7, 4)
            if tag[1] in ("1", "3"): b.ell(V((sd * (x + 0.7), y, HZ + 0.1)), (0.6, 1.5, 1.5), "Flesh", 8, 5)
    for y in (-6.6, -5.0, -3.4, -1.8, -0.2, 1.4, 3.0, 4.6):
        cz, a, bb = bsurf(y); b.ell((0, y, cz), (a * 1.04, 0.34, bb * 1.05), "Chitin_B" if int(y * 10) % 3 else "Bone", 10, 3)
    # armour plates on the back and flanks
    for y in (-6.7, -5.9, -5.1, 6.1):
        cz, a, bb = bsurf(y); b.plate((0, y, cz + bb * 0.92), (a * 1.7, 0.95, 0.55), "Chitin_B" if int(y * 10) % 2 else "Chitin_A", taper=0.75)
        b.plate((0, y, cz + bb * 0.92 + 0.28), (a * 0.5, 0.5, 0.18), "Bone", taper=0.6)
    for y in (-5.3, -2.2, 1.6, 4.6):
        for sd in (1, -1):
            cz, a, bb = bsurf(y); x = side_x(y, cz + 0.5) * 1.0
            b.plate((sd * x, y, cz + 0.4), (1.2, 1.7, 0.5), "Chitin_B", rot=zdir((sd, 0, 0.35)), taper=0.7)
            b.plate((sd * (x + 0.2), y, cz + 0.55), (0.5, 0.6, 0.3), "Bone", rot=zdir((sd, 0, 0.35)), taper=0.6)
    for y in (-3.6, 3.3):        # crack lines on plates
        b.plate((0.8, y, bsurf(y)[0] + bsurf(y)[2] * 0.4), (0.06, 1.4, 0.06), "Dark", taper=1.0)
    # glowing weak point in a cracked window ahead of the hill
    cz, a, bb = bsurf(-5.9)
    b.ell((0, -5.9, cz + bb * 0.97), (0.9, 0.9, 0.3), "Dark", 8, 3); b.ell((0, -5.9, cz + bb * 0.97 + 0.12), (0.62, 0.62, 0.4), "Glow_Core", 8, 5)
    # spine spikes ahead of / behind the hill
    for i, y in enumerate((-6.9, -6.2, -5.5, -4.8, 5.8, 6.3)):
        cz, a, bb = bsurf(y); top = cz + bb * 0.95
        b.spike((0.0, y, top), (0.0, y - 0.15, top + 1.1 + 0.3 * math.sin(i * 1.7)), 0.28, "Bone", 5, smooth=False)
    # roots and fungus
    for k, (sd, y0, z0) in enumerate(((1, -3.0, 5.0), (-1, -4.8, 5.4), (1, 2.5, 5.2), (-1, 3.8, 5.0), (1, -6, 5.9))):
        x0 = side_x(y0, z0)
        pts = catmull([V((sd * x0 * 0.95, y0, z0 + 1.8)), V((sd * (x0 + 0.15), y0 + 0.5, z0 + 0.9)), V((sd * (x0 + 0.1), y0 - 0.3, z0 - 0.2)), V((sd * (x0 - 0.3), y0 + 0.4, z0 - 1.0))], 8)
        b.loft(None, [(0, 0.16), (1, 0.05)], "Dark", sides=4, path=pts)
    for (x, y, zz, hh, rr) in ((2.6, -5.5, None, 0.9, 0.5), (-2.4, -6.0, None, 0.7, 0.4), (2.2, 5.6, None, 1.0, 0.55), (-1.9, 5.9, None, 0.6, 0.4), (-3.3, -1.0, None, 0.8, 0.45)):
        cz, a, bb = bsurf(y); zz = cz + bb * math.sqrt(max(0.05, 1 - (x / a) ** 2)) - 0.1; mush(b, (x, y, zz), hh, rr)
    b.finish()
    empty("Mark_Core", (0, -5.9, bsurf(-5.9)[0] + bsurf(-5.9)[2] * 0.97 + 0.15), "Body"); empty("Mark_Top", (0, 0.8, 12.3), "Body")

    # ---- Hill (module)
    hp_ = V((0, 0.8, 7.6)); hl = P("Mod_Hill", hp_, "Body", module=True)
    surf = dome(hl, hp_, 3.9, 5.0, 3.4, "Chitin_B", 14, 6)
    holes = [(200, 52, 1), (300, 58, 0), (20, 50, 1), (95, 62, 0), (255, 30, 1), (140, 32, 0), (55, 18, 1), (165, 78, 1), (335, 76, 0)]
    for thd, phd, glow in holes:
        p, n = surf(thd, phd)
        hl.ell(p - n * 0.1, (1.0, 1.0, 0.5), "Chitin_A", 8, 3, rot=zdir(n))               # lip of the tunnel
        hl.ell(p + n * 0.12, (0.68, 0.68, 0.3), "Dark", 8, 3, rot=zdir(n))
        if glow: hl.ell(p + n * 0.05, (0.2, 0.2, 0.2), "Glow_Eye", 5, 3)
    for thd, phd in ((160, 62), (350, 62), (75, 66)):
        p, n = surf(thd, phd); mush(hl, p - n * 0.15, 0.6, 0.45, up=n)
    for thd, phd in ((230, 45), (340, 40), (40, 70), (120, 45), (280, 20)):               # roots / grass tufts
        p, n = surf(thd, phd); hl.spike(p, p + n * 1.1 + V((0.2, 0.1, 0)), 0.1, "Dark", 3, bend=(0.3, 0, 0.1))
    hl.finish()

    # ---- Head (hammer) : empty `Head` + module mesh `Mod_Head`
    hj = V((0, -7.6, 6.2)); empty("Head", hj, "Body")
    h = P("Mod_Head", hj, "Head", module=True)
    h.loft([hj, hj + V((0, -0.8, -0.1)), V((0, -9.0, 6.0))], [(0, 1.3, 1.2), (.5, 1.2, 1.1), (1, 1.15, 1.05)], "Chitin_A", n=4, sides=10, wide=(1, 0, 0))
    h.ell((0, -9.3, 6.0), (1.35, 1.05, 1.1), "Chitin_A", 10, 6)
    bar = [V((-2.6, -9.75, 6.35)), V((-1.2, -9.7, 6.45)), V((0, -9.7, 6.5)), V((1.2, -9.7, 6.45)), V((2.6, -9.75, 6.35))]
    h.loft(bar, [(0, 0.3, 0.3), (.12, 0.75, 0.62), (.5, 0.85, 0.7), (.88, 0.75, 0.62), (1, 0.3, 0.3)], "Chitin_A", n=9, sides=8, wide=(0, 1, 0))
    h.plate((0, -9.65, 7.05), (3.0, 0.9, 0.3), "Chitin_B", taper=0.6)
    h.plate((0.0, -10.2, 6.5), (1.8, 0.1, 0.12), "Accent", taper=1.0)
    for k, x in enumerate((-0.8, 0.0, 0.8)): h.spike((x, -9.4, 7.0), (x, -9.0, 8.1 - 0.25 * abs(x)), 0.2, "Bone", 4)
    h.ell((0, -10.0, 5.35), (0.9, 0.5, 0.45), "Dark", 8, 4)
    h.plate((-0.6, -10.2, 6.9), (0.06, 0.1, 0.8), "Dark", rot=Matrix.Rotation(0.5, 3, 'Y'), taper=1.0)    # crack
    for sd in (1, -1): h.ell((sd * 1.0, -10.0, 5.6), (0.5, 0.4, 0.5), "Dark", 6, 4)                      # mandible sockets
    h.finish()
    for i, (x, z, r) in enumerate(((2.55, 6.5, 0.32), (-2.55, 6.5, 0.32), (1.8, 6.55, 0.22), (-1.8, 6.55, 0.22), (1.1, 6.6, 0.15), (-1.1, 6.6, 0.15))):
        pos = V((x, -10.3, z)); e = P("Eye_%02d" % (i + 1), pos, "Mod_Head"); e.ell(pos, (r, r * 0.7, r), "Glow_Eye", 6, 4); e.finish()
    for sd, ln in ((1, 1.0), (-1, 0.72)):
        nm = "Mandible_L" if sd > 0 else "Mandible_R"
        piv = V((sd * 1.0, -10.0, 5.6)); m = P(nm, piv, "Mod_Head")
        pts = [piv, piv + V((sd * 0.35, -0.5, -1.3 * ln)), piv + V((sd * 0.2, -0.9, -2.7 * ln)), piv + V((-sd * 0.55, -0.8, -3.9 * ln))]
        m.loft(pts, [(0, 0.55), (.4, 0.5), (.8, 0.3), (1, 0.0 if sd > 0 else 0.22)], "Bone", n=10, sides=7, cap1=sd < 0)
        for k in range(4):
            q = piv + V((sd * 0.2 * (1 - k * 0.2) - sd * 0.1 * k, -0.7 - 0.05 * k, -(0.9 + 0.7 * k) * ln)); m.spike(q, q + V((-sd * 0.55, -0.1, -0.2)), 0.11, "Bone", 3)
        m.ell(piv, (0.65, 0.6, 0.6), "Chitin_B", 7, 4)
        if sd < 0: m.ell(pts[-1], (0.26, 0.26, 0.2), "Flesh", 6, 3)
        m.finish()
    empty("Mark_Mouth", (0, -10.5, 5.3), "Head")

    # ---- Gaster
    gp = V((0, 6.0, 6.1)); g = P("Gaster", gp, "Body")
    g.loft([gp, (0, 7.8, 6.0), (0, 9.6, 5.4), (0, 11.0, 4.7)], [(0, 2.3, 1.8), (.25, 3.3, 2.5), (.6, 2.9, 2.3), (.88, 1.5, 1.4), (1, 0.4, 0.4)], "Chitin_A", n=8, sides=10, wide=(1, 0, 0))
    for y in (7.0, 8.0, 9.0, 10.0):
        a_, b_ = prof([(0, 2.3, 1.8), (.25, 3.3, 2.5), (.6, 2.9, 2.3), (.88, 1.5, 1.4), (1, 0.4, 0.4)], (y - 6.0) / 5.0)
        cz_ = 6.1 - (y - 6.0) * 0.28
        g.ell((0, y, cz_), (a_ * 1.05, 0.3, b_ * 1.06), "Chitin_B", 10, 3)
    for i, y in enumerate((7.0, 8.3, 9.5)):
        cz = 6.0 - (y - 7.8) * 0.2 if y > 7.8 else 6.05; hh = 2.45 - 0.45 * i
        g.plate((0, y, cz + hh * 0.9), (hh * 2.0, 1.0, 0.5), "Chitin_B", taper=0.7)
        g.spike((0, y, cz + hh * 0.9 + 0.25), (0, y + 0.25, cz + hh * 0.9 + 1.5 - 0.25 * i), 0.26, "Bone", 5, smooth=False)
    for sd in (1, -1):
        g.ell((sd * 2.4, 8.2, 5.5), (0.8, 1.2, 1.0), "Flesh", 7, 4)
        g.plate((sd * 2.9, 7.6, 6.0), (1.0, 1.4, 0.4), "Chitin_B", rot=zdir((sd, 0, 0.3)), taper=0.7)
    g.ell((1.4, 7.6, 7.7), (0.5, 0.9, 0.18), "Glow_Core", 7, 3)
    for (x, y) in ((-1.6, 9.0), (1.0, 10.2)): mush(g, (x, y, 5.55 + (11 - y) * 0.1 if y < 10 else 5.2), 0.8, 0.45)
    g.finish()

    # ---- legs
    def pillar(tag, mod=False, stump=False, glowknee=True):
        sd = 1 if tag[0] == "L" else -1; hip = HIP[tag]
        r = 0.9; nm = ("Mod_Leg" + tag) if mod else ("Leg_" + tag)
        kn = V((hip.x + sd * 2.0, hip.y, 3.1)); ft = V((hip.x + sd * 2.3, hip.y + (0.5 if tag[1] == "3" else 0), 0.0))
        if stump: kn = V((hip.x + sd * 1.5, hip.y, 3.4)); r = 1.25
        up = P(nm, hip, "Body", module=mod)
        up.loft([hip, hip.lerp(kn, 0.5) + V((sd * 0.2, 0, 0.1)), kn], [(0, r * 1.15), (.5, r * 1.1), (1, r * 0.95)], "Chitin_A", n=4, sides=8)
        d = kn - hip
        up.plate(hip.lerp(kn, 0.45) + V((sd * 0.75, 0, 0.55)), (r * 1.1, 1.5, 0.45), "Chitin_B", rot=zdir((sd, 0, 0.7)), taper=0.7)
        up.ell(hip.lerp(kn, 0.7), (r * 1.25, r * 1.25, 0.2), "Bone", 8, 3, rot=along(d))
        up.ell(kn, r * 1.05, "Dark", 7, 4)
        if glowknee: up.ell(kn + V((sd * r * 0.85, 0, 0.1)), r * 0.5, "Glow_Core", 6, 4)
        up.spike(kn + V((sd * 0.3, -0.4, 0.8)), kn + V((sd * 1.0, -0.7, 2.0)), 0.3, "Bone", 5, smooth=False)
        up.spike(kn + V((sd * 0.3, 0.4, 0.8)), kn + V((sd * 1.0, 0.7, 1.9)), 0.28, "Bone", 5, smooth=False)
        up.finish()
        lo = P(nm + "_Low", kn, nm)
        if stump:
            end = V((kn.x + sd * 0.15, kn.y, 1.8))
            lo.loft([kn, end], [(0, r * 0.95), (1, r * 0.8)], "Chitin_A", n=3, sides=8)
            lo.ell(end + V((0, 0, 0.05)), (1.1, 1.1, 0.4), "Bone", 8, 3)                  # broken edge
            lo.ell(V((end.x + sd * 0.25, end.y, 1.5)), (1.9, 1.8, 1.55), "Flesh", 10, 6)      # hive growth reaches the ground
            lo.ell(V((end.x + sd * 1.3, end.y - 0.9, 0.8)), (0.9, 0.9, 0.8), "Flesh", 7, 4)
            lo.ell(V((end.x - sd * 0.9, end.y + 1.1, 0.7)), (0.8, 0.8, 0.7), "Flesh", 7, 4)
            for k, (ax, ay, az) in enumerate(((0.9, -1.4, 1.9), (-0.4, -1.7, 1.2), (1.5, 0.2, 2.0), (-1.2, 1.2, 1.9), (0.4, 1.8, 0.9))):
                c = V((end.x + sd * ax, end.y + ay, az)); n = (c - V((end.x + sd * 0.25, end.y, 1.5))).normalized()
                lo.ell(c + n * 0.1, (0.5, 0.5, 0.22), "Dark", 7, 3, rot=zdir(n))
            lo.ell(V((end.x + sd * 1.7, end.y, 2.3)), (0.35, 0.35, 0.35), "Glow_Core", 6, 3)
            for k in range(3): lo.spike(V((end.x + sd * 0.2 * k, end.y - 0.3 + 0.3 * k, 2.8)), V((end.x + sd * (0.3 + 0.3 * k), end.y - 0.3 + 0.3 * k, 3.6)), 0.2, "Bone", 4)
        else:
            lo.loft([kn, kn.lerp(ft, 0.5), ft + V((0, 0, 0.4))], [(0, r * 0.95), (.5, r * 0.85), (1, r * 0.8)], "Chitin_A", n=5, sides=8)
            for t in (0.25, 0.55):
                c = kn.lerp(ft, t); lo.ell(c, (r * 1.05, r * 1.05, 0.18), "Bone", 8, 3)
            lo.plate(kn.lerp(ft, 0.35) + V((sd * 0.8, 0, 0)), (0.5, 1.4, 1.2), "Chitin_B", rot=zdir((sd, 0, 0)), taper=0.7)
            lo.ell(ft + V((0, 0, 0.45)), (r * 1.7, r * 1.7, 0.45), "Chitin_B", 10, 4)
            for k in range(4):
                a = (k - 1.5) * 0.7 + (0 if sd > 0 else math.pi) - math.pi / 2 * 0 ; dx = math.cos(a * 0.6) * sd;
                tip = ft + V((sd * 1.0, (k - 1.5) * 0.75, 0.0)); base = ft + V((sd * 0.5, (k - 1.5) * 0.45, 0.7))
                lo.spike(base, tip + V((sd * 0.5, 0, 0.0)), 0.22, "Bone", 4, smooth=False)
        lo.finish()
    modl = {"L1", "R1", "L3", "R3"}
    for tag in ("L1", "L2", "L3", "R1", "R2", "R3"):
        pillar(tag, mod=tag in modl, stump=(tag == "R2"))
    finish_boss("B6_Leviathan", "B6")

# ================================================================= main
want = [a for a in ARGS if a in ("B4", "B5", "B6")] or ["B4", "B5", "B6"]
for _k in want:
    globals()["build_" + _k]()
