"""Boss models B1 Ironback, B2 Spitter, B3 Matron (Docs/Blender/BOSS_MODELS_BRIEF.md).
Headless:  blender.exe -b --python boss_models_a.py -- [B1 B2 B3] [render] [hide=Mod_X]
Everything is built in WORLD coordinates (model faces -Y, Z up, left = +X), then every part is re-centred on its
pivot (object origin = joint) with identity rotation/scale. Each primitive is its own closed shell."""
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix, Euler

V = Vector
OUT_DIR = r"F:\unity\My project\Assets\Models\Bosses" + "\\"
PREVIEW_DIR = r"C:\Users\GigaPC\AppData\Local\Temp\claude\boss_previews_a" + "\\"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

# ----------------------------------------------------------------------------------------------------------------
# materials
# ----------------------------------------------------------------------------------------------------------------
_mat_cache = {}
def mat(name, col, glow=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Roughness"].default_value = 0.7
    if glow > 0:
        for k in ("Emission Color", "Emission"):
            if k in b.inputs:
                b.inputs[k].default_value = (*col, 1); break
        if "Emission Strength" in b.inputs: b.inputs["Emission Strength"].default_value = glow
    m.diffuse_color = (*col, 1)
    return m

def setup_materials(theme):
    """theme: dict name -> (r,g,b[,glow])"""
    _mat_cache.clear()
    for k, c in theme.items():
        _mat_cache[k] = mat(k, c[:3], c[3] if len(c) > 3 else 0.0)

MAT_ORDER = ["Chitin_A", "Chitin_B", "Flesh", "Bone", "Dark", "Glow_Eye", "Glow_Core", "Accent"]

# ----------------------------------------------------------------------------------------------------------------
# math helpers
# ----------------------------------------------------------------------------------------------------------------
def lerp(a, b, t): return a + (b - a) * t
def vlerp(a, b, t): return V(a) + (V(b) - V(a)) * t

def catmull(pts, n):
    """sample a Catmull-Rom spline through pts with n samples total (n>=2)."""
    pts = [V(p) for p in pts]
    if len(pts) == 2:
        return [vlerp(pts[0], pts[1], i / (n - 1)) for i in range(n)]
    ext = [pts[0] * 2 - pts[1]] + pts[:] + [pts[-1] * 2 - pts[-2]]
    out = []
    segs = len(pts) - 1
    for i in range(n):
        u = i / (n - 1) * segs
        s = min(int(u), segs - 1); t = u - s
        p0, p1, p2, p3 = ext[s], ext[s + 1], ext[s + 2], ext[s + 3]
        out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    return out

def prof(vals, n):
    """interpolate a profile list (numbers or (a,b) tuples) to n samples (smoothstep between keys)."""
    out = []
    segs = len(vals) - 1
    for i in range(n):
        u = i / (n - 1) * segs
        s = min(int(u), segs - 1); t = u - s
        t = t * t * (3 - 2 * t)
        a, b = vals[s], vals[s + 1]
        if isinstance(a, (tuple, list)): out.append(tuple(lerp(x, y, t) for x, y in zip(a, b)))
        else: out.append(lerp(a, b, t))
    return out

def rot_between(a, b):
    return V(a).normalized().rotation_difference(V(b).normalized()).to_matrix()

# ----------------------------------------------------------------------------------------------------------------
# Part: one mesh object (bmesh in world space)
# ----------------------------------------------------------------------------------------------------------------
ALL_PARTS = []
ROOT = None

class Part:
    def __init__(self, name, pivot, parent=None):
        self.name = name; self.pivot = V(pivot); self.parent = parent
        self.bm = bmesh.new(); self.obj = None
        ALL_PARTS.append(self)

    # --- internal ---
    def _finish(self, faces, m, smooth):
        mi = MAT_ORDER.index(m)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        for f in faces:
            f.smooth = smooth; f.material_index = mi
        return faces

    # --- primitives ---
    def loft(self, pts, radii, sides=8, m="Chitin_A", smooth=True, caps=("round", "round"), n=None, sq=2.0, roll=0.0, up=None, flat_bottom=0.0, sidehint=None):
        """sweep an ellipse (rw = along 'side', rh = along 'up2') along a path. pts: control points (spline'd to n rings if n given).
        radii: list of float or (rw, rh) keys, interpolated over the rings. sq: superellipse exponent (2 = ellipse, 4 = boxy)."""
        if n is None: n = len(pts)
        path = catmull(pts, n) if (n != len(pts) or len(pts) > 2) else [V(p) for p in pts]
        rr = prof(radii, n) if len(radii) != n else list(radii)
        rr = [(r, r) if not isinstance(r, (tuple, list)) else tuple(r) for r in rr]
        ringsv = []
        for i, c in enumerate(path):
            t = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
            u = V(up) if up is not None else V((0, 0, 1))
            if sidehint is not None:
                hh = V(sidehint); side = (hh - t * hh.dot(t)).normalized(); up2 = t.cross(side).normalized()
            else:
                if abs(t.dot(u)) > 0.95: u = V((1, 0, 0)) if abs(t.x) < 0.9 else V((0, 1, 0))
                side = t.cross(u).normalized(); up2 = side.cross(t).normalized()
            if roll:
                cs, sn = math.cos(roll), math.sin(roll)
                side, up2 = side * cs + up2 * sn, up2 * cs - side * sn
            ringsv.append((c, t, side, up2, rr[i]))
        def ring(c, side, up2, rw, rh, scale=1.0):
            vs = []
            for k in range(sides):
                a = 2 * math.pi * k / sides + (math.pi / sides if sides % 2 == 0 and False else 0)
                ca, sa = math.cos(a), math.sin(a)
                if sq != 2.0:
                    ca = math.copysign(abs(ca) ** (2.0 / sq), ca); sa = math.copysign(abs(sa) ** (2.0 / sq), sa)
                h = sa * rh * scale
                if flat_bottom and sa < 0: h *= (1 - flat_bottom)
                vs.append(self.bm.verts.new(c + side * (ca * rw * scale) + up2 * h))
            return vs
        rings = []
        c0, t0, s0, u0, (w0, h0) = ringsv[0]
        cN, tN, sN, uN, (wN, hN) = ringsv[-1]
        start_apex = end_apex = None
        if caps[0] == "round":
            d = max(w0, h0)
            rings.append(ring(c0 - t0 * d * 0.32, s0, u0, w0, h0, 0.72))
            start_apex = self.bm.verts.new(c0 - t0 * d * 0.6)
        elif caps[0] == "point":
            start_apex = self.bm.verts.new(c0)
        for idx, (c, t, s, u, (w, h)) in enumerate(ringsv):
            if caps[0] == "point" and idx == 0: continue
            if caps[1] == "point" and idx == n - 1: continue
            rings.append(ring(c, s, u, max(w, 1e-4), max(h, 1e-4)))
        if caps[1] == "round":
            d = max(wN, hN)
            rings.append(ring(cN + tN * d * 0.32, sN, uN, wN, hN, 0.72))
            end_apex = self.bm.verts.new(cN + tN * d * 0.6)
        elif caps[1] == "point":
            end_apex = self.bm.verts.new(cN + tN * 0.0)
        faces = []
        for a, b in zip(rings[:-1], rings[1:]):
            for k in range(sides):
                k2 = (k + 1) % sides
                faces.append(self.bm.faces.new((a[k], a[k2], b[k2], b[k])))
        if start_apex is not None:
            for k in range(sides):
                faces.append(self.bm.faces.new((start_apex, rings[0][(k + 1) % sides], rings[0][k])))
        elif caps[0] == "flat":
            faces.append(self.bm.faces.new(list(reversed(rings[0]))))
        if end_apex is not None:
            for k in range(sides):
                faces.append(self.bm.faces.new((end_apex, rings[-1][k], rings[-1][(k + 1) % sides])))
        elif caps[1] == "flat":
            faces.append(self.bm.faces.new(rings[-1]))
        return self._finish(faces, m, smooth)

    def ellipsoid(self, c, r, m="Chitin_A", smooth=True, segs=8, rings=6, rot=None, bottom_cut=0.0, top_cut=0.0):
        """rot: Euler tuple (x,y,z radians) or Matrix3. r: (rx,ry,rz) or float."""
        if not isinstance(r, (tuple, list, V)): r = (r, r, r)
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=segs, v_segments=rings, radius=1.0)
        vs = res["verts"]
        R = Matrix.Identity(3)
        if rot is not None:
            R = rot if isinstance(rot, Matrix) else Euler(rot, "XYZ").to_matrix()
        for v in vs:
            p = V(v.co)
            if bottom_cut and p.z < 0: p.z *= (1 - bottom_cut)
            if top_cut and p.z > 0: p.z *= (1 - top_cut)
            p = V((p.x * r[0], p.y * r[1], p.z * r[2]))
            v.co = R @ p + V(c)
        faces = list({f for v in vs for f in v.link_faces})
        return self._finish(faces, m, smooth)

    def box(self, c, size, m="Chitin_A", rot=None, bevel=0.0, smooth=False, taper=None):
        """bevelled box. size=(x,y,z). taper=(tx,ty): top face scale factors."""
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        vs = res["verts"]
        R = Matrix.Identity(3)
        if rot is not None:
            R = rot if isinstance(rot, Matrix) else Euler(rot, "XYZ").to_matrix()
        for v in vs:
            p = V(v.co)
            if taper and p.z > 0: p.x *= taper[0]; p.y *= taper[1]
            v.co = R @ V((p.x * size[0], p.y * size[1], p.z * size[2])) + V(c)
        faces = list({f for v in vs for f in v.link_faces})
        if bevel > 0:
            edges = list({e for v in vs for e in v.link_edges})
            r = bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=1, affect="EDGES")
            faces = [g for g in r["faces"]] + [f for f in faces if f.is_valid]
            faces = list({f for f in faces if f.is_valid})
        return self._finish(faces, m, smooth)

    def slab(self, outline, thick, m="Chitin_A", smooth=False, bevel=0.0):
        """prism from a closed XY... (3D) polygon: outline = list of world points (planar-ish), extruded along the polygon normal by thick."""
        pts = [V(p) for p in outline]
        nrm = (pts[1] - pts[0]).cross(pts[-1] - pts[0]).normalized()
        vs = [self.bm.verts.new(p - nrm * thick / 2) for p in pts] + [self.bm.verts.new(p + nrm * thick / 2) for p in pts]
        n = len(pts)
        faces = [self.bm.faces.new(vs[:n]), self.bm.faces.new(list(reversed(vs[n:])))]
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new((vs[i], vs[j], vs[n + j], vs[n + i])))
        faces = self._finish(faces, m, smooth)
        return faces

    def spike(self, base, tip, r, m="Bone", sides=4, curve=None, smooth=True, r2=0.0, n=3):
        """tapered horn. curve: world offset applied at the middle (bend). Last ring is the apex (point cap)."""
        b, t = V(base), V(tip)
        mid = (b + t) / 2 + (V(curve) if curve else V((0, 0, 0)))
        if n == 2: rad = [(r, r), (r, r)]
        elif n == 3: rad = [(r, r), (r * 0.5, r * 0.5), (0.0, 0.0)]
        else: rad = [(r, r), (r * 0.7, r * 0.7), (r * 0.35, r * 0.35), (0.0, 0.0)]
        return self.loft([b, mid, t] if curve else [b, t], rad, sides=sides, m=m, smooth=smooth, caps=("flat", "point"), n=n)

    def eye(self, c, r, m="Glow_Eye", segs=6, rings=4):
        return self.ellipsoid(c, r, m=m, smooth=False, segs=segs, rings=rings)

    # --- object creation ---
    def build(self):
        me = bpy.data.meshes.new(self.name)
        p = self.pivot
        for v in self.bm.verts: v.co = v.co - p
        self.bm.to_mesh(me); self.bm.free()
        for k in MAT_ORDER: me.materials.append(_mat_cache[k])
        me.update()
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = p
        self.obj = ob
        return ob

class Marker:
    def __init__(self, name, loc, parent):
        self.name = name; self.pivot = V(loc); self.parent = parent; self.obj = None
        ALL_PARTS.append(self)
    def build(self):
        ob = bpy.data.objects.new(self.name, None)
        ob.empty_display_type = "PLAIN_AXES"; ob.empty_display_size = 0.4
        bpy.context.scene.collection.objects.link(ob)
        ob.location = self.pivot; self.obj = ob
        return ob

def finalize(root_name):
    """create objects, parent (keep world transform), return root."""
    root = bpy.data.objects.new(root_name, None)
    bpy.context.scene.collection.objects.link(root)
    for p in ALL_PARTS: p.build()
    bpy.context.view_layer.update()
    for p in ALL_PARTS:
        par = p.parent.obj if p.parent is not None else root
        p.obj.parent = par
        p.obj.matrix_parent_inverse = par.matrix_world.inverted()
    bpy.context.view_layer.update()
    return root

# ----------------------------------------------------------------------------------------------------------------
# composite helpers
# ----------------------------------------------------------------------------------------------------------------
# LEGPATCHED
def leg(name, parent, hip, knee, foot, r_hip, r_knee, r_foot, m="Chitin_A", m2="Chitin_B", sides=6, bulge=1.2, hip_ball=True):
    """two-segment leg: Name (hip pivot, upper segment) > Name_Low (knee pivot, lower segment + foot pad). Points are world coords."""
    hip, knee = V(hip), V(knee)
    foot = V((foot[0], foot[1], 0.0))
    padh = r_foot * 0.55
    up = Part(name, hip, parent)
    mid = vlerp(hip, knee, 0.5)
    up.loft([hip, mid, knee], [(r_hip * 0.85, r_hip * 0.8), (r_hip * bulge, r_hip * bulge * 0.9), (r_knee, r_knee * 0.95)], sides=sides, m=m, n=4, caps=("round", "round"))
    if hip_ball:
        up.ellipsoid(hip, r_hip * 1.05, m="Dark", segs=6, rings=4)
    low = Part(name + "_Low", knee, up)
    low.ellipsoid(knee, r_knee * 1.12, m="Dark", segs=6, rings=4)
    ftop = foot + V((0, 0, padh * 1.5))
    mid2 = vlerp(knee, ftop, 0.45)
    low.loft([knee, mid2, ftop], [(r_knee * 0.95, r_knee * 0.9), (r_knee * bulge * 0.9, r_knee * 0.85), (r_foot, r_foot)], sides=sides, m=m2, n=4, caps=("flat", "round"))
    low.ellipsoid((foot.x, foot.y, padh), (r_foot * 1.5, r_foot * 1.9, padh), m="Dark", segs=6, rings=3)
    return up, low

def sym(v, sx):  # mirror x
    v = V(v); return V((v.x * sx, v.y, v.z))

# ----------------------------------------------------------------------------------------------------------------
# export + render
# ----------------------------------------------------------------------------------------------------------------
def stats(root):
    tris = 0
    mn = V((1e9,) * 3); mx = V((-1e9,) * 3)
    per = {}
    for ob in bpy.data.objects:
        if ob.type != "MESH": continue
        t = sum(len(p.vertices) - 2 for p in ob.data.polygons)
        per[ob.name] = t; tris += t
        for c in ob.bound_box:
            w = ob.matrix_world @ V(c)
            mn = V((min(mn.x, w.x), min(mn.y, w.y), min(mn.z, w.z))); mx = V((max(mx.x, w.x), max(mx.y, w.y), max(mx.z, w.z)))
    return tris, mn, mx, per

def export(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for ob in bpy.data.objects: ob.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"EMPTY", "MESH"}, axis_forward="-Z", axis_up="Y",
                             bake_space_transform=False, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False, path_mode="COPY", use_mesh_modifiers=True)

def setup_render(res=700):
    sc = bpy.context.scene
    for eng in ("BLENDER_WORKBENCH", "BLENDER_EEVEE"):
        try: sc.render.engine = eng; break
        except TypeError: pass
    sc.render.resolution_x = res; sc.render.resolution_y = res
    sc.render.image_settings.file_format = "PNG"
    sh = sc.display.shading
    sh.light = "STUDIO"; sh.color_type = "MATERIAL"; sh.show_shadows = True; sh.show_cavity = False
    sh.studio_light = "studio.sl"
    sc.display.render_aa = "8"
    try:
        sc.world = bpy.data.worlds.new("w") if sc.world is None else sc.world
        sc.world.color = (0.18, 0.2, 0.24)
        sc.view_settings.view_transform = "Standard"
    except Exception: pass
    sc.render.film_transparent = False

def render_views(tag, center, size, hide=()):
    setup_render()
    sc = bpy.context.scene
    cam_d = bpy.data.cameras.new("cam"); cam = bpy.data.objects.new("cam", cam_d)
    sc.collection.objects.link(cam); sc.camera = cam
    views = {"front": (V((0, -1, 0.05)), True), "side": (V((1, 0, 0.05)), True), "top": (V((0, -0.001, 1)), True), "q34": (V((0.75, -0.8, 0.55)), False),
             "q34b": (V((-0.8, 0.7, 0.5)), False)}
    def _hid(ob):
        while ob is not None:
            if ob.name in hide: return True
            ob = ob.parent
        return False
    hidden = [ob for ob in bpy.data.objects if _hid(ob)]
    for ob in hidden: ob.hide_render = True; ob.hide_viewport = True
    for vname, (d, ortho) in views.items():
        d = d.normalized()
        cam_d.type = "ORTHO" if ortho else "PERSP"
        cam_d.ortho_scale = size * 1.15
        cam_d.lens = 40; cam_d.clip_end = 500
        dist = size * (3.0 if ortho else 1.6)
        cam.location = V(center) + d * dist
        direction = V(center) - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = PREVIEW_DIR + f"{tag}_{vname}.png"
        bpy.ops.render.render(write_still=True)
    for ob in hidden: ob.hide_render = False; ob.hide_viewport = False
    bpy.data.objects.remove(cam)

def reset_scene():
    ALL_PARTS.clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for blk in (bpy.data.meshes, bpy.data.materials):
        for b in list(blk): blk.remove(b)

# ================================================================================================================
# B1 IRONBACK  (green armoured beetle)
# ================================================================================================================
def build_B1():
    reset_scene()
    setup_materials({
        "Chitin_A": (0.12, 0.2, 0.09), "Chitin_B": (0.2, 0.32, 0.13), "Flesh": (0.45, 0.20, 0.17), "Bone": (0.78, 0.76, 0.6),
        "Dark": (0.035, 0.04, 0.035), "Glow_Eye": (0.55, 1.0, 0.2, 3.0), "Glow_Core": (0.35, 1.0, 0.15, 5.0), "Accent": (0.28, 0.9, 0.12)})
    body = Part("Body", (0, 0, 1.6))
    # ---- body core: low wide carapace with layered plates ----
    body.ellipsoid((0, -0.4, 1.5), (2.0, 2.9, 0.8), m="Chitin_A", segs=12, rings=6, bottom_cut=0.3)
    for i, (y, w, d, z) in enumerate([(-2.3, 1.55, 0.85, 2.15), (-1.4, 1.9, 1.0, 2.35), (-0.4, 2.05, 1.1, 2.5)]):
        body.loft([(-w, y, z - 0.55), (-w * 0.6, y, z + 0.0), (0, y, z + 0.22), (w * 0.6, y, z + 0.0), (w, y, z - 0.55)],
                  [(d, 0.17)] * 5, sides=6, m="Chitin_A" if i % 2 == 0 else "Chitin_B", smooth=False, n=7, sq=3.0)
        if i != 1:
            body.loft([(-w * 0.85, y - d * 0.86, z - 0.3), (0, y - d * 0.97, z + 0.2), (w * 0.85, y - d * 0.86, z - 0.3)], [(0.05, 0.04)] * 3, sides=4, m="Accent", smooth=False, n=5)
    for i, y in enumerate([-2.3, -1.4, -0.4]):
        body.spike((0.0, y, 2.5 + 0.05 * i), (0.0, y + 0.08, 2.5 + 0.4 + 0.1 * i), 0.13, m="Bone")
    for sx in (1, -1):
        for i, y in enumerate([-2.1, -1.0]):
            body.spike((sx * 1.7, y, 2.35), (sx * 2.0, y - 0.1, 2.85 + 0.12 * i), 0.1, m="Bone")
        # big shoulder pauldron spike (right one bigger = mutation)
        big = 1.0 if sx < 0 else 0.7
        body.spike((sx * 1.7, -2.7, 2.0), (sx * 2.5, -3.0, 2.0 + 0.8 * big), 0.28, m="Bone", n=3, sides=5)
    # fleshy recessed sockets under every module
    body.ellipsoid((0, -3.0, 1.95), (1.35, 0.35, 0.45), m="Flesh", segs=8, rings=4)
    body.ellipsoid((2.0, 0.0, 2.0), (0.22, 2.2, 0.35), m="Flesh", segs=8, rings=4)
    body.ellipsoid((-2.0, 0.0, 2.0), (0.22, 2.2, 0.35), m="Flesh", segs=8, rings=4)
    body.ellipsoid((0, -0.3, 1.0), (1.6, 2.4, 0.3), m="Dark", segs=8, rings=4)
    # open wound on the left flank
    body.ellipsoid((1.85, -2.3, 1.55), (0.3, 0.55, 0.28), m="Flesh", segs=6, rings=4)
    body.spike((1.95, -1.9, 1.7), (2.35, -2.0, 2.2), 0.09, m="Bone")

    # ---- head: small, below the shield visor ----
    head = Part("Head", (0, -3.1, 1.6), body)
    head.ellipsoid((0, -3.7, 1.5), (1.0, 0.7, 0.6), m="Chitin_B", segs=8, rings=5)
    head.ellipsoid((0, -3.5, 1.78), (0.7, 0.55, 0.32), m="Chitin_A", segs=8, rings=4)
    head.ellipsoid((0, -4.2, 1.28), (0.5, 0.3, 0.28), m="Flesh", segs=8, rings=4)
    for sx, ln in ((1, 1.9), (-1, 1.2)):
        head.loft([(sx * 0.4, -4.05, 1.95), (sx * 0.9, -4.5, 2.2), (sx * (0.9 + 0.4 * ln), -4.75, 2.0)], [0.06, 0.05, 0.02], sides=4, m="Dark", n=4, caps=("round", "point"))
    eyes = [((0.62, -4.1, 1.8), 0.17), ((0.88, -3.9, 1.72), 0.12), ((0.99, -3.65, 1.62), 0.21), ((1.02, -3.35, 1.72), 0.10),
            ((0.84, -4.1, 1.48), 0.09), ((0.97, -3.5, 1.38), 0.13),
            ((-0.62, -4.1, 1.8), 0.15), ((-0.88, -3.9, 1.68), 0.10), ((-0.99, -3.65, 1.6), 0.18), ((-1.0, -3.35, 1.72), 0.08),
            ((-0.82, -4.12, 1.5), 0.12), ((-0.95, -3.55, 1.4), 0.07)]
    for i, (c, r) in enumerate(eyes):
        Part("Eye_%02d" % (i + 1), c, head).eye(c, r, segs=6, rings=4)
    def mandible(sx, longer):
        hinge = V((sx * 0.5, -4.05, 1.3))
        p = Part("Mandible_L" if sx > 0 else "Mandible_R", hinge, head)
        ln = 1.2 if longer else 0.75
        p.loft([hinge, hinge + V((sx * 0.4, -ln * 0.3, -0.05)), hinge + V((sx * 0.3, -ln * 0.7, 0.0)), hinge + V((-sx * 0.1, -ln, 0.12))],
               [(0.2, 0.17), (0.2, 0.15), (0.12, 0.1), (0.0, 0.0)], sides=6, m="Bone", n=6, caps=("round", "point"))
        p.ellipsoid(hinge, 0.22, m="Dark", segs=6, rings=4)
        for k in range(2):
            t = 0.35 + 0.25 * k
            q = hinge + V((sx * 0.35 - sx * 0.4 * t, -ln * t, 0.0))
            p.spike(q + V((-sx * 0.05, 0, 0.1)), q + V((-sx * 0.4, -0.05, 0.2)), 0.07)
        if longer:  # broken jagged tip
            p.spike(hinge + V((-sx * 0.05, -ln * 0.85, 0.05)), hinge + V((sx * 0.4, -ln * 1.1, 0.4)), 0.07)
        return p
    mandible(1, True); mandible(-1, False)
    Marker("Mark_Mouth", (0, -4.5, 1.3), head)

    # ---- gaster (under the elytra) ----
    gas = Part("Gaster", (0, 1.2, 1.9), body)
    gas.ellipsoid((0, 2.4, 1.75), (1.85, 1.8, 0.95), m="Chitin_B", segs=12, rings=6)
    for i, y in enumerate([1.8, 2.5, 3.2]):
        w = 1.75 - 0.2 * i
        gas.loft([(-w, y, 1.1), (-w * 0.95, y, 1.9), (0, y, 2.55), (w * 0.95, y, 1.9), (w, y, 1.1)], [(0.13, 0.09)] * 5, sides=4, m="Accent", smooth=False, n=7)
    gas.ellipsoid((0, 3.75, 1.5), (1.1, 0.7, 0.75), m="Dark", segs=8, rings=4)
    gas.ellipsoid((0, 2.6, 2.55), (0.9, 1.25, 0.28), m="Flesh", segs=8, rings=4)
    gas.ellipsoid((0, 2.7, 2.58), (0.5, 0.8, 0.28), m="Glow_Core", segs=8, rings=4)
    for sx in (1, -1):
        gas.spike((sx * 0.55, 2.1, 2.55), (sx * 0.95, 2.0, 2.95), 0.08)
    Marker("Mark_Core", (0, 2.7, 2.62), gas)
    Marker("Mark_Top", (0, 0.0, 3.9), body)

    # ---- modules ----
    sh = Part("Mod_PlateFront", (0, -2.7, 2.7), body)
    sh.loft([(0, -2.6, 2.8), (0, -3.4, 3.1), (0, -4.1, 2.85), (0, -4.45, 2.25)], [(1.95, 0.2), (2.15, 0.2), (1.9, 0.18), (1.3, 0.14)],
            sides=10, m="Chitin_A", n=8, sq=3.0, sidehint=(1, 0, 0))
    sh.loft([(0, -2.7, 3.0), (0, -3.4, 3.28), (0, -4.0, 3.02)], [(1.4, 0.1), (1.5, 0.1), (1.25, 0.09)], sides=8, m="Chitin_B", n=6, sq=3.0, smooth=False, sidehint=(1, 0, 0))
    for k, (y, z, w) in enumerate([(-3.35, 3.36, 1.5), (-3.85, 3.15, 1.2)]):
        sh.loft([(-w, y + 0.15, z - 0.5), (0, y - 0.1, z), (w, y + 0.15, z - 0.5)], [(0.08, 0.05)] * 3, sides=4, m="Accent", smooth=False, n=5)
    for sx in (1, -1):
        sh.loft([(sx * 1.7, -3.0, 2.85), (sx * 2.25, -3.5, 2.45), (sx * 2.35, -4.0, 2.0)], [(0.5, 0.12), (0.5, 0.1), (0.3, 0.08)], sides=6, m="Chitin_B", n=5, smooth=False, sq=3.0, sidehint=(0, 1, 0))
    # rim teeth along the visor, some broken (left side)
    for i, x in enumerate([-1.5, -0.8, 0.8, 1.5]):
        sh.spike((x, -4.3, 2.4), (x * 1.05, -4.7, 2.0 + (0.1 if i < 2 else -0.25)), 0.13)
    sh.spike((1.2, -3.5, 3.05), (1.45, -3.6, 3.5), 0.1)
    horn = Part("Mod_Horn", (0, -4.2, 2.45), body)
    horn.loft([(0, -4.15, 2.45), (0, -4.75, 2.55), (0, -5.15, 2.95), (0, -5.3, 3.5)], [(0.42, 0.42), (0.33, 0.33), (0.2, 0.2), (0, 0)], sides=8, m="Bone", n=6, caps=("flat", "point"))
    horn.ellipsoid((0, -4.2, 2.45), (0.5, 0.35, 0.5), m="Dark", segs=6, rings=4)
    for k in range(2):
        horn.spike((0.0, -4.55 - 0.35 * k, 2.3 + 0.1 * k), (0.0, -4.6 - 0.35 * k, 1.85 + 0.1 * k), 0.07)
    for sx, nm in ((1, "Mod_PlateL"), (-1, "Mod_PlateR")):
        p = Part(nm, (sx * 2.0, 0.0, 2.7), body)
        L = 2.6 if sx > 0 else 2.3
        p.loft([(sx * 2.0, -L, 2.4), (sx * 2.4, -L * 0.5, 2.25), (sx * 2.6, 0, 2.1), (sx * 2.4, L * 0.5, 2.15), (sx * 2.0, L, 2.25)],
               [(0.5, 0.1), (0.68, 0.12), (0.74, 0.13), (0.68, 0.12), (0.5, 0.1)], sides=6, m="Chitin_B", n=9, sq=3.0, smooth=False, sidehint=(0, 0, 1))
        p.loft([(sx * 2.0, -L * 0.8, 2.85), (sx * 2.35, 0, 2.7), (sx * 2.0, L * 0.8, 2.8)], [(0.2, 0.2), (0.24, 0.22), (0.2, 0.2)], sides=5, m="Chitin_A", n=6, smooth=False, sidehint=(0, 0, 1))
        for k, y in enumerate([-1.5, -0.3, 0.9]):
            p.spike((sx * 2.55, y, 2.35), (sx * 3.05, y - 0.1, 2.5 + 0.15 * k), 0.12 if sx > 0 else 0.09, sides=5)
    ely = Part("Mod_Elytra", (0, 0.5, 2.7), body)
    for sx in (1, -1):
        ely.loft([(sx * 0.95, 0.5, 2.78), (sx * 1.2, 1.7, 3.0), (sx * 1.15, 3.0, 2.95), (sx * 0.85, 4.2, 2.3)],
                 [(0.8, 0.2), (1.05, 0.22), (1.0, 0.22), (0.6, 0.15)], sides=8, m="Chitin_A", n=9, sq=3.0)
        ely.loft([(sx * 0.9, 0.7, 2.55), (sx * 1.7, 1.8, 2.5), (sx * 1.9, 3.0, 2.4), (sx * 1.3, 4.0, 2.1)],
                 [(0.3, 0.14), (0.4, 0.17), (0.4, 0.17), (0.25, 0.1)], sides=6, m="Chitin_B", n=7, sq=3.0, smooth=False)
        ely.loft([(sx * 1.0, 0.9, 3.15), (sx * 1.05, 2.2, 3.22), (sx * 1.0, 3.5, 3.12)], [(0.06, 0.05)] * 3, sides=4, m="Accent", smooth=False, n=5)
    ely.spike((0.9, 2.6, 3.15), (1.1, 2.7, 3.6), 0.1, sides=5)
    ely.spike((-0.7, 3.4, 3.05), (-0.8, 3.5, 3.35), 0.08, sides=5)
    ely.spike((-1.2, 1.6, 3.0), (-1.55, 1.8, 3.3), 0.07)

    # ---- legs ----
    specs = {
        "Leg_L1": ((1.8, -2.0, 1.6), (2.5, -2.1, 1.9), (2.7, -2.1, 0), (0.62, 0.58, 0.52), dict(bulge=1.12, sides=8)),    # giant pillar
        "Leg_R1": ((-1.6, -2.0, 1.15), (-2.0, -2.2, 1.0), (-2.3, -2.5, 0), (0.2, 0.14, 0.07), dict(bulge=0.8)),         # withered stub
        "Leg_L2": ((1.8, -0.4, 1.35), (2.8, -0.45, 2.15), (3.0, -0.5, 0), (0.46, 0.36, 0.22), dict()),
        "Leg_R2": ((-1.8, -0.4, 1.35), (-2.75, -0.5, 2.05), (-2.95, -0.55, 0), (0.44, 0.34, 0.21), dict()),
        "Leg_L3": ((1.7, 1.5, 1.35), (2.7, 2.0, 2.05), (2.9, 2.9, 0), (0.44, 0.34, 0.21), dict()),
        "Leg_R3": ((-1.7, 1.5, 1.35), (-2.65, 2.0, 2.0), (-2.85, 2.9, 0), (0.44, 0.34, 0.21), dict()),
    }
    for nm, (h, k, f, (rh, rk, rf), kw) in specs.items():
        up, low = leg(nm, body, h, k, f, rh, rk, rf, **kw)
        sx = 1 if h[0] > 0 else -1
        kn = V(k); fo = V(f)
        if nm == "Leg_L1":
            up.loft([(2.0, -2.0, 2.0), (2.3, -2.05, 1.85), (2.55, -2.1, 1.65)], [(0.82, 0.72), (0.86, 0.76), (0.78, 0.68)], sides=8, m="Chitin_A", n=4, smooth=False, sq=3.0)
            for a in range(4):
                an = a * math.pi / 2 + 0.4
                low.spike(V((fo.x + math.cos(an) * 0.45, fo.y + math.sin(an) * 0.45, 1.1)), V((fo.x + math.cos(an) * 0.95, fo.y + math.sin(an) * 0.95, 1.45)), 0.13, sides=5)
            low.loft([(fo.x, fo.y, 0.75), (fo.x, fo.y, 0.55)], [(0.7, 0.7), (0.72, 0.72)], sides=8, m="Accent", n=2, caps=("flat", "flat"), smooth=False)
        elif nm == "Leg_R1":
            low.spike(fo + V((0, 0, 0.12)), fo + V((-0.1, -0.4, 0.02)), 0.07, m="Dark", n=2)
        else:
            up.spike(kn + V((0, 0, 0.2)), kn + V((sx * 0.25, 0.0, 0.7)), 0.1, sides=5)
            d = (kn - V(h)).normalized(); low.loft([kn + d * 0.05, kn + d * 0.2], [(rk * 1.5, rk * 1.5)] * 2, sides=6, m="Accent", n=2, caps=("flat", "flat"), smooth=False, sidehint=(0, 1, 0))
            low.spike(kn + V((sx * 0.15, 0, -0.3)), kn + V((sx * 0.35, 0.1, -0.75)), 0.07)
            up.loft([(kn.x - sx * 0.35, kn.y, kn.z + 0.05), (kn.x, kn.y, kn.z + 0.2), (kn.x + sx * 0.15, kn.y, kn.z + 0.1)], [(0.34, 0.24), (0.38, 0.28), (0.28, 0.2)], sides=6, m="Chitin_A", n=3, smooth=False, sq=3.0, sidehint=(0, 1, 0))
    return finalize("B1_Ironback")

# ================================================================================================================
# B2 SPITTER  (blue bloated acid-sac creature on a snake neck)
# ================================================================================================================
def onell(c, r, az, el, push=1.0):
    """point on an ellipsoid surface: az around Z (0 = +X), el elevation (radians)."""
    return V((c[0] + r[0] * math.cos(el) * math.cos(az) * push, c[1] + r[1] * math.cos(el) * math.sin(az) * push, c[2] + r[2] * math.sin(el) * push))

def vein(part, c, r, a0, e0, a1, e1, th=0.05, m="Dark", n=6, bend=0.25):
    pts = []
    for i in range(4):
        t = i / 3
        pts.append(onell(c, r, lerp(a0, a1, t) + math.sin(t * 6.28) * bend, lerp(e0, e1, t), 1.03))
    part.loft(pts, [th * 0.6, th, th, th * 0.5], sides=4, m=m, n=n, smooth=False, caps=("round", "round"))

def build_B2():
    reset_scene()
    setup_materials({
        "Chitin_A": (0.07, 0.12, 0.22), "Chitin_B": (0.13, 0.22, 0.38), "Flesh": (0.5, 0.35, 0.5), "Bone": (0.78, 0.8, 0.82),
        "Dark": (0.03, 0.035, 0.06), "Glow_Eye": (0.3, 0.85, 1.0, 3.0), "Glow_Core": (0.2, 0.7, 1.0, 5.0), "Accent": (0.15, 0.5, 1.0)})
    body = Part("Body", (0, 0.2, 3.0))
    BC, BR = (0, 0.2, 3.0), (2.0, 2.4, 1.8)
    body.ellipsoid(BC, BR, m="Chitin_A", segs=12, rings=7)
    for i, y in enumerate([-1.5, -0.6, 0.3, 1.2, 2.0]):
        sc = math.sqrt(max(0.05, 1 - ((y - 0.2) / 2.4) ** 2))
        hoop(body, y, 2.0 * sc, 1.8 * sc, 3.0, "Chitin_B" if i % 2 else "Accent", 0.12)
    body.ellipsoid((0, 0.0, 1.5), (1.4, 2.0, 0.45), m="Flesh", segs=8, rings=4)
    body.ellipsoid((2.0, 0.2, 3.7), (0.5, 1.3, 0.8), m="Flesh", segs=8, rings=4)          # socket L
    body.ellipsoid((-2.0, 0.7, 3.7), (0.5, 1.2, 0.8), m="Flesh", segs=8, rings=4)         # socket R
    for i, y in enumerate([-1.3, -0.4, 0.5]):
        body.spike((0, y, 4.75 - 0.1 * i), (0, y + 0.1, 5.15 - 0.1 * i), 0.1)
    body.spike((-1.2, -1.3, 4.0), (-1.9, -1.6, 4.6), 0.12)
    body.ellipsoid((0, -1.9, 3.6), (0.9, 0.4, 0.8), m="Chitin_B", segs=8, rings=4)       # neck collar base

    # ---- gaster ----
    gas = Part("Gaster", (0, 2.1, 3.0), body)
    GC, GR = (0, 3.3, 2.9), (1.7, 1.7, 1.5)
    gas.ellipsoid(GC, GR, m="Chitin_B", segs=10, rings=6)
    for y in (2.7, 3.5, 4.2):
        sc = math.sqrt(max(0.05, 1 - ((y - 3.3) / 1.7) ** 2))
        hoop(gas, y, 1.7 * sc, 1.5 * sc, 2.9, "Accent", 0.1)
    gas.ellipsoid((0, 3.0, 3.8), (1.1, 1.6, 0.45), m="Flesh", segs=8, rings=4)             # socket back
    gas.loft([(0, 4.7, 2.8), (0, 5.1, 2.65), (0, 5.4, 2.4)], [(0.45, 0.45), (0.28, 0.28), (0.06, 0.06)], sides=6, m="Bone", n=4, caps=("flat", "point"))
    Marker("Mark_Top", (0, 0.2, 7.9), body)

    # ---- neck chain ----
    n1 = Part("Neck_1", (0, -1.7, 3.9), body)
    path1 = [(0, -1.7, 3.9), (0, -2.0, 4.8), (0, -2.4, 5.5)]
    n1.loft(path1, [(0.58, 0.58), (0.5, 0.5), (0.45, 0.45)], sides=8, m="Chitin_A", n=6, caps=("round", "round"))
    for p in catmull(path1, 5)[1:]:
        n1.ellipsoid(p, (0.68, 0.68, 0.14), m="Chitin_B", segs=8, rings=3, smooth=False)
    for sx, y in ((1, -1.9), (-1, -2.1)):
        n1.spike((sx * 0.45, y, 4.5), (sx * 0.9, y - 0.2, 4.9), 0.08)
    n2 = Part("Neck_2", (0, -2.4, 5.5), n1)
    path2 = [(0, -2.4, 5.5), (0, -2.6, 6.1), (0, -3.0, 6.6)]
    n2.loft(path2, [(0.45, 0.45), (0.4, 0.4), (0.38, 0.38)], sides=8, m="Chitin_A", n=5, caps=("round", "round"))
    for p in catmull(path2, 4)[1:]:
        n2.ellipsoid(p, (0.55, 0.55, 0.12), m="Chitin_B", segs=8, rings=3, smooth=False)
    for i, (c, r) in enumerate([((-0.42, -2.72, 6.15), 0.17), ((-0.5, -2.6, 5.85), 0.12), ((-0.36, -2.52, 5.65), 0.09)]):
        Part("Eye_%02d" % (i + 5), c, n2).eye(c, r, segs=6, rings=4)

    # ---- head ----
    head = Marker("Head", (0, -3.0, 6.6), n2)
    mh = Part("Mod_Head", (0, -3.0, 6.6), head)
    mh.ellipsoid((0, -3.4, 6.85), (0.95, 1.25, 0.9), m="Chitin_A", segs=10, rings=6)
    mh.ellipsoid((0, -3.2, 7.35), (0.65, 0.8, 0.35), m="Chitin_B", segs=8, rings=4)
    mh.loft([(0, -4.2, 6.75), (0, -4.7, 6.7), (0, -5.15, 6.62)], [(0.55, 0.55), (0.8, 0.8), (1.15, 1.15)], sides=10, m="Chitin_B", n=5, caps=("flat", "flat"))
    mh.ellipsoid((0, -5.1, 6.62), (0.95, 0.12, 0.95), m="Flesh", segs=10, rings=3)
    for a in range(7):
        ang = a * 2 * math.pi / 7
        if a == 3: continue  # one tooth missing
        mh.spike((math.cos(ang) * 1.1, -5.1, 6.62 + math.sin(ang) * 1.1), (math.cos(ang) * 0.8, -5.7, 6.62 + math.sin(ang) * 0.8), 0.1)
    for i, (c, r) in enumerate([((0.78, -4.0, 7.3), 0.2), ((-0.78, -4.0, 7.3), 0.2), ((0.5, -4.05, 7.6), 0.12), ((-0.5, -4.05, 7.6), 0.14)]):
        Part("Eye_%02d" % (i + 1), c, mh).eye(c, r, segs=6, rings=4)
    mh.spike((0.4, -3.1, 7.6), (0.7, -3.4, 8.2), 0.12, curve=(0.1, -0.1, 0.0))
    mh.spike((-0.4, -3.1, 7.6), (-0.9, -3.0, 8.0), 0.1)
    tg = Part("Tongue", (0, -4.7, 6.6), mh)
    tg.loft([(0, -4.7, 6.6), (0, -5.3, 6.3), (0, -5.4, 5.5), (0, -5.2, 4.9)], [(0.24, 0.1), (0.18, 0.08), (0.14, 0.06), (0.0, 0.0)], sides=5, m="Flesh", n=8, caps=("round", "point"))
    Marker("Mark_Mouth", (0, -5.3, 6.62), mh)

    # ---- modules: acid sacs ----
    def sac(name, parent, c, r, burst=False):
        p = Part(name, V(c) + V((0, 0, -0.3)), parent)
        p.ellipsoid(c, r, m="Accent", segs=10, rings=6)
        p.ellipsoid((c[0], c[1] - r[1] * 0.2, c[2] + r[2] * 0.2), (r[0] * 0.6, r[1] * 0.5, r[2] * 0.6), m="Glow_Core", segs=8, rings=4) if False else None
        for az0, az1 in ((0.3, 1.8), (2.6, 3.8), (4.2, 5.4)):
            vein(p, c, r, az0, 0.2, az1, 1.2, th=r[0] * 0.04)
        for az in (0.6, 2.2, 4.0):
            nc = onell(c, r, az, 0.5, 1.0)
            p.ellipsoid(nc, r[0] * 0.2, m="Glow_Eye", segs=5, rings=3)
        if burst:
            top = V(c) + V((0, 0, r[2] * 0.85))
            p.ellipsoid(top, (r[0] * 0.5, r[1] * 0.5, r[2] * 0.28), m="Dark", segs=8, rings=4)
            p.ellipsoid(top + V((0, 0, 0.04)), (r[0] * 0.38, r[1] * 0.38, r[2] * 0.24), m="Glow_Core", segs=8, rings=4)
            for a in range(5):
                ang = a * 2 * math.pi / 5
                b = top + V((math.cos(ang) * r[0] * 0.5, math.sin(ang) * r[1] * 0.5, -0.05))
                p.spike(b, b + V((math.cos(ang) * 0.35, math.sin(ang) * 0.35, 0.4)), 0.1, m="Flesh")
            p.loft([(c[0] - r[0] * 0.85, c[1], c[2] + r[2] * 0.4), (c[0] - r[0] * 1.15, c[1], c[2] - 0.1), (c[0] - r[0] * 1.25, c[1] + 0.1, c[2] - r[2] * 0.8)], [(0.2, 0.2), (0.14, 0.14), (0.0, 0.0)], sides=5, m="Glow_Core", n=4, caps=("round", "point"))
        return p
    sac("Mod_SacL", body, (2.15, 0.1, 4.0), (1.25, 1.5, 1.25))
    sac("Mod_SacR", body, (-2.0, 0.7, 3.95), (1.0, 1.3, 1.0), burst=True)
    sb = sac("Mod_SacBack", gas, (0, 3.1, 4.15), (1.5, 2.0, 1.3))
    sb.ellipsoid((0, 3.0, 4.6), (0.8, 1.0, 0.55), m="Glow_Core", segs=8, rings=5)
    Marker("Mark_Core", (0, 3.0, 4.7), sb)

    # ---- vestigial arms ----
    for sx, nm, sc in ((1, "Arm_L", 1.0), (-1, "Arm_R", 0.7)):
        sh = V((sx * 0.9, -1.8, 2.7)); el = sh + V((sx * 0.4, -0.7, -0.5)) * sc; hand = el + V((-sx * 0.05, -0.7, 0.5)) * sc
        a = Part(nm, sh, body)
        a.loft([sh, vlerp(sh, el, 0.5), el], [0.2, 0.17, 0.14], sides=6, m="Chitin_B", n=4)
        a.ellipsoid(sh, 0.24, m="Dark", segs=6, rings=4)
        lw = Part(nm + "_Low", el, a)
        lw.ellipsoid(el, 0.17, m="Dark", segs=6, rings=4)
        lw.loft([el, vlerp(el, hand, 0.5), hand], [0.14, 0.12, 0.09], sides=6, m="Chitin_A", n=4)
        lw.spike(hand, hand + V((sx * 0.1, -0.5, 0.2)), 0.07)
        lw.spike(hand + V((0.05, 0, 0)), hand + V((-sx * 0.15, -0.4, 0.1)), 0.06)

    # ---- spindly legs ----
    specs = {
        "Leg_L1": ((1.5, -1.2, 2.6), (3.0, -1.8, 4.3), (3.4, -2.3, 0), (0.24, 0.17, 0.11)),
        "Leg_L2": ((1.4, 1.6, 2.6), (3.0, 2.6, 3.9), (3.3, 2.0, 0), (0.24, 0.17, 0.11)),
        "Leg_R1": ((-1.5, -1.2, 2.6), (-2.4, -2.9, 3.2), (-2.0, -1.0, 0), (0.22, 0.16, 0.1)),
        "Leg_R2": ((-1.4, 1.6, 2.6), (-3.2, 3.6, 4.5), (-2.0, 3.0, 0), (0.22, 0.15, 0.1)),
    }
    for nm, (h, k, f, (rh, rk, rf)) in specs.items():
        up, low = leg(nm, body, h, k, f, rh, rk, rf, sides=5, bulge=1.3, m="Chitin_A", m2="Chitin_B")
        sx = 1 if h[0] > 0 else -1
        up.spike(V(k) + V((0, 0, 0.1)), V(k) + V((sx * 0.2, 0, 0.6)), 0.09)
    return finalize("B2_Spitter")

# ================================================================================================================
# B3 MATRON  (amber/pale queen mother)
# ================================================================================================================
def hoop(part, y, a, b, cz, m, th, push=1.03, a0=-0.3, a1=math.pi + 0.3, n=9, cx=0.0):
    """arch band around an elliptical cross-section (x half-width a, z half-height b, centre z=cz) at world y."""
    pts = [(cx + a * math.cos(t) * push, y, cz + b * math.sin(t) * push) for t in [lerp(a0, a1, i / (n - 1)) for i in range(n)]]
    part.loft(pts, [(th, th * 0.45)] * n, sides=4, m=m, smooth=False, n=n, sidehint=(0, 1, 0))

def build_B3():
    reset_scene()
    setup_materials({
        "Chitin_A": (0.42, 0.30, 0.13), "Chitin_B": (0.88, 0.76, 0.5), "Flesh": (0.75, 0.48, 0.36), "Bone": (0.92, 0.88, 0.74),
        "Dark": (0.07, 0.05, 0.03), "Glow_Eye": (1.0, 0.8, 0.1, 3.0), "Glow_Core": (1.0, 0.55, 0.05, 5.0), "Accent": (1.0, 0.72, 0.05)})
    body = Part("Body", (0, 0.0, 2.9))
    body.ellipsoid((0, 0.0, 2.9), (1.7, 2.0, 1.35), m="Chitin_A", segs=12, rings=7)
    body.ellipsoid((0, -1.2, 3.3), (1.3, 1.0, 1.0), m="Chitin_B", segs=10, rings=5)             # pronotum hump
    for i, y in enumerate([-1.6, -0.6, 0.4]):
        w = 1.5 - 0.1 * i
        body.loft([(-w, y, 2.7), (-w * 0.85, y, 3.7), (0, y, 4.1 - 0.05 * i), (w * 0.85, y, 3.7), (w, y, 2.7)], [(0.14, 0.09)] * 5, sides=4, m="Accent" if i != 1 else "Chitin_B", smooth=False, n=7)
    body.ellipsoid((0, 0.2, 1.7), (1.2, 1.6, 0.4), m="Flesh", segs=8, rings=4)
    body.ellipsoid((-1.3, -0.5, 3.8), (0.6, 0.6, 0.35), m="Flesh", segs=8, rings=4)              # socket under Head2
    for sx in (1, -1):
        body.spike((sx * 1.0, -1.3, 4.0), (sx * 1.5, -1.5, 4.6 if sx > 0 else 4.2), 0.14, sides=5)
    # ---- gaster: huge, ribbed, egg chambers ----
    gas = Part("Gaster", (0, 1.8, 2.9), body)
    GC, GR = (0, 4.4, 2.6), (2.8, 3.0, 2.4)
    gas.ellipsoid(GC, GR, m="Chitin_B", segs=12, rings=7)
    gas.ellipsoid((0, 1.9, 2.7), (1.0, 0.8, 0.9), m="Chitin_A", segs=8, rings=4)                 # petiole
    for i in range(6):
        y = 2.8 + i * 0.9
        sc = math.sqrt(max(0.02, 1 - ((y - 4.4) / 3.0) ** 2))
        hoop(gas, y, 2.8 * sc, 2.4 * sc, 2.6, "Chitin_A" if i % 2 == 0 else "Accent", 0.15)
    gas.ellipsoid((0, 4.4, 0.7), (1.8, 2.4, 0.45), m="Flesh", segs=8, rings=4)
    # heart window: rib arches over a recess
    gas.ellipsoid((0, 3.7, 4.7), (1.0, 1.0, 0.35), m="Flesh", segs=8, rings=4)
    gas.ellipsoid((0, 3.7, 4.9), (0.7, 0.7, 0.45), m="Glow_Core", segs=8, rings=5)
    for k in range(4):
        y = 3.0 + k * 0.45
        gas.loft([(-1.3, y, 4.3), (-0.7, y, 5.25), (0.7, y, 5.25), (1.3, y, 4.3)], [(0.09, 0.09)] * 4, sides=5, m="Bone", n=7, caps=("round", "round"))
    gas.ellipsoid((2.55, 4.4, 1.9), (0.45, 1.6, 1.1), m="Flesh", segs=8, rings=4)                 # socket SacL (flesh patch)
    gas.ellipsoid((-2.55, 4.4, 1.9), (0.45, 1.6, 1.1), m="Flesh", segs=8, rings=4)
    gas.ellipsoid((0, 7.2, 2.2), (1.1, 0.5, 1.1), m="Flesh", segs=8, rings=4)                     # socket brood
    for i, (a, y) in enumerate([(1, -0.5), (-1, 1.5)]):
        gas.spike((a * 1.2, 3.2 + y, 5.0), (a * 1.6, 3.2 + y, 5.7), 0.1)
    Marker("Mark_Core", (0, 3.7, 4.9), gas)
    Marker("Mark_Top", (0, 0.5, 6.2), body)
    # brood pores (eggs): 4 per side along the flanks
    n = 1
    for sx in (1, -1):
        for yo in (-2.0, -0.7, 0.6, 1.9):
            s = math.sqrt(1 - (yo / 3.0) ** 2)
            c = V((sx * 2.8 * math.cos(0.55) * s * 1.0, 4.4 + yo, 2.6 + 2.4 * math.sin(0.55) * s))
            c = V((c.x * 1.04, c.y, c.z + 0.02))
            e = Part("Egg_%02d" % n, c, gas); n += 1
            e.ellipsoid(c, (0.38, 0.45, 0.4) if sx > 0 else (0.36, 0.42, 0.36), m="Glow_Eye", segs=7, rings=4)
    # ---- head (tiny) + crown ----
    head = Part("Head", (0, -2.0, 3.3), body)
    head.ellipsoid((0, -2.7, 3.3), (0.75, 0.8, 0.65), m="Chitin_B", segs=10, rings=6)
    head.ellipsoid((0, -3.1, 3.0), (0.4, 0.3, 0.3), m="Flesh", segs=8, rings=4)
    head.ellipsoid((0, -2.5, 3.85), (0.55, 0.5, 0.2), m="Flesh", segs=8, rings=3)                # crown socket
    for i, (c, r) in enumerate([((0.45, -3.2, 3.5), 0.17), ((-0.45, -3.2, 3.5), 0.15)]):
        Part("Eye_%02d" % (i + 5), c, head).eye(c, r, segs=6, rings=4)
    for sx, ln in ((1, 1.3), (-1, 0.8)):
        head.loft([(sx * 0.3, -3.1, 3.7), (sx * 0.6, -3.7, 3.9), (sx * (0.6 + ln * 0.5), -4.0, 3.6)], [0.05, 0.04, 0.02], sides=4, m="Dark", n=4, caps=("round", "point"))
    def mand(sx, short):
        hinge = V((sx * 0.35, -3.1, 3.0))
        p = Part("Mandible_L" if sx > 0 else "Mandible_R", hinge, head)
        ln = 0.8 if short else 1.2
        p.loft([hinge, hinge + V((sx * 0.25, -ln * 0.5, -0.05)), hinge + V((-sx * 0.1, -ln, 0.05))], [(0.15, 0.13), (0.12, 0.1), (0.0, 0.0)], sides=6, m="Bone", n=5, caps=("round", "point"))
        p.ellipsoid(hinge, 0.16, m="Dark", segs=6, rings=3)
        return p
    mand(1, False); mand(-1, True)
    Marker("Mark_Mouth", (0, -3.4, 2.95), head)
    cr = Part("Mod_Crown", (0, -2.5, 3.9), head)
    cr.loft([(-0.6, -2.5, 3.95), (0, -2.9, 4.0), (0.6, -2.5, 3.95), (0, -2.1, 3.95), (-0.6, -2.5, 3.95)], [(0.12, 0.1)] * 5, sides=5, m="Bone", n=10, caps=("round", "round")) if False else None
    cr.ellipsoid((0, -2.5, 3.95), (0.55, 0.5, 0.12), m="Chitin_A", segs=8, rings=3)
    for i, a in enumerate(range(7)):
        ang = a * 2 * math.pi / 7 + 0.2
        hgt = [1.0, 1.3, 0.7, 1.5, 0.9, 0.5, 1.1][i]
        b = V((math.cos(ang) * 0.5, -2.5 + math.sin(ang) * 0.45, 3.98))
        cr.spike(b, b + V((math.cos(ang) * 0.25, math.sin(ang) * 0.25 - 0.0, hgt)), 0.11, m="Bone" if i % 2 else "Accent", sides=5, curve=(math.cos(ang) * 0.1, 0, 0))
    # ---- head2: malformed growth on the right shoulder ----
    h2 = Marker("Head2", (-1.3, -0.5, 3.9), body)
    m2 = Part("Mod_Head2", (-1.3, -0.5, 3.9), h2)
    m2.ellipsoid((-1.75, -0.8, 4.5), (0.6, 0.7, 0.5), m="Flesh", segs=8, rings=5, rot=(0.4, 0.3, 0.5))
    m2.ellipsoid((-1.6, -0.6, 4.25), (0.8, 0.55, 0.5), m="Chitin_A", segs=8, rings=4)
    m2.ellipsoid((-1.95, -1.25, 4.35), (0.3, 0.3, 0.2), m="Dark", segs=6, rings=3)                # mouth hole
    for i, (c, r) in enumerate([((-1.5, -1.25, 4.8), 0.16), ((-2.0, -1.15, 4.85), 0.1), ((-2.2, -0.8, 4.55), 0.13), ((-1.25, -1.15, 4.55), 0.08)]):
        Part("Eye_%02d" % (i + 1), c, m2).eye(c, r, segs=6, rings=4)
    m2.spike((-1.7, -0.5, 4.95), (-2.0, -0.4, 5.6), 0.1, curve=(-0.15, 0, 0))
    m2.spike((-2.15, -0.7, 4.7), (-2.7, -0.7, 4.9), 0.08)
    # ---- modules on the gaster ----
    for sx, nm in ((1, "Mod_SacL"), (-1, "Mod_SacR")):
        p = Part(nm, (sx * 2.4, 4.3, 2.0), gas)
        for (c, r, mt) in [((3.0, 3.7, 1.9), 0.95, "Flesh"), ((3.1, 4.9, 2.2), 0.85, "Flesh"), ((2.85, 4.3, 1.2), 0.65, "Chitin_B"), ((3.05, 4.4, 2.8), 0.6, "Flesh")]:
            p.ellipsoid((sx * c[0], c[1], c[2]), r if sx > 0 else r * 0.88, m=mt, segs=8, rings=5)
        for c in [(3.7, 3.6, 2.1), (3.75, 5.0, 2.4), (3.4, 4.3, 3.1)]:
            p.ellipsoid((sx * c[0], c[1], c[2]), 0.28, m="Glow_Eye", segs=5, rings=3)
        p.spike((sx * 3.2, 4.4, 3.2), (sx * 3.8, 4.4, 3.9), 0.12)
    br = Part("Mod_Brood", (0, 7.0, 2.3), gas)
    br.ellipsoid((0, 8.0, 2.3), (1.4, 1.4, 1.3), m="Flesh", segs=10, rings=6)
    br.ellipsoid((0, 8.7, 1.95), (0.8, 0.7, 0.7), m="Chitin_A", segs=8, rings=4)
    for a in range(6):
        ang = a * 2 * math.pi / 6
        c = V((math.cos(ang) * 1.0, 8.05, 2.3 + math.sin(ang) * 0.95))
        br.ellipsoid(c, 0.3, m="Glow_Eye", segs=6, rings=3)
        br.ellipsoid(c + V((0, 0.12, 0)), (0.42, 0.18, 0.42), m="Dark", segs=6, rings=3)
    br.spike((0, 9.1, 2.0), (0, 9.8, 1.6), 0.22, sides=6)
    # ---- vestigial wings: thin veined membrane on a bone spar (left one full, right one stunted) ----
    for sx, nm, sc in ((1, "Wing_L", 1.0), (-1, "Wing_R", 0.45)):
        r0 = V((sx * 0.9, 0.9, 4.0))
        w = Part(nm, r0, body)
        tip = r0 + V((sx * 2.6, 3.4, 0.5 if sx > 0 else -0.2)) * sc
        mid = r0 + V((sx * 1.5, 1.4, 1.1)) * sc
        w.loft([r0, mid, tip], [(0.35 * sc, 0.035), (0.8 * sc, 0.03), (0.25 * sc, 0.025)], sides=6, m="Dark", n=6, sq=4.0, smooth=False, sidehint=(0, 0, 1))
        w.loft([r0 + V((0, 0, 0.04)), mid + V((0, 0, 0.06)), tip + V((0, 0, 0.04))], [0.09 * sc + 0.02] * 3, sides=4, m="Bone", n=5, caps=("round", "round"))
        for k in (0.35, 0.65):   # ribs
            a0 = r0 + (mid - r0) * k * 1.4
            w.spike(a0 + V((0, 0, 0.05)), a0 + V((-sx * 0.2 * sc, 0.9 * sc, 0.08)), 0.05 * sc + 0.02, "Bone", 4)
        if sx > 0:  # torn second lobe
            w.loft([r0 + V((0.1, 0.2, 0)), r0 + V((1.4, 0.5, -0.6)), r0 + V((1.9, 1.3, -1.0))], [(0.3, 0.03), (0.45, 0.03), (0.15, 0.025)], sides=6, m="Dark", n=5, sq=4.0, smooth=False, sidehint=(0, 0, 1))
    # ---- arms: L long thin, R stunted ----
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        sh = V((sx * 1.2, -1.5, 3.5))
        if sx > 0: el = V((2.3, -3.0, 4.0)); hand = V((2.6, -4.0, 1.8)); r1 = (0.16, 0.12, 0.07)
        else: el = V((-1.7, -2.0, 3.1)); hand = V((-1.8, -2.5, 2.7)); r1 = (0.2, 0.16, 0.1)
        a = Part(nm, sh, body)
        a.loft([sh, vlerp(sh, el, 0.5), el], [r1[0], r1[1] * 1.1, r1[1]], sides=6, m="Chitin_B", n=4)
        a.ellipsoid(sh, r1[0] * 1.4, m="Dark", segs=6, rings=4)
        lw = Part(nm + "_Low", el, a)
        lw.ellipsoid(el, r1[1] * 1.3, m="Dark", segs=6, rings=4)
        lw.loft([el, vlerp(el, hand, 0.5), hand], [r1[1], r1[1] * 0.8, r1[2]], sides=6, m="Chitin_A", n=5)
        if sx > 0:
            for dx in (-0.12, 0.0, 0.12):
                lw.spike(hand + V((dx, 0, 0)), hand + V((dx * 2, -0.5, -0.45)), 0.06, sides=4)
            lw.spike(el + V((0, 0.1, 0.15)), el + V((0.3, 0.2, 0.7)), 0.07)
        else:
            lw.spike(hand, hand + V((-0.2, -0.35, -0.1)), 0.09)
            lw.spike(hand, hand + V((0.1, -0.35, -0.2)), 0.07)
    # ---- thick short legs ----
    specs = {
        "Leg_L1": ((1.2, -1.0, 2.2), (2.9, -1.4, 3.0), (3.3, -1.6, 0), (0.55, 0.5, 0.4)),
        "Leg_L2": ((1.5, 0.4, 2.1), (3.1, 0.6, 2.9), (3.5, 0.9, 0), (0.58, 0.52, 0.42)),
        "Leg_L3": ((1.6, 1.8, 2.1), (3.0, 2.3, 2.7), (3.3, 3.0, 0), (0.55, 0.5, 0.4)),
        "Leg_R1": ((-1.2, -1.0, 2.2), (-2.8, -1.3, 3.0), (-3.2, -1.5, 0), (0.55, 0.5, 0.4)),
        "Leg_R2": ((-1.5, 0.4, 2.1), (-3.1, 0.6, 2.9), (-3.4, 0.9, 0), (0.58, 0.52, 0.42)),
        "Leg_R3": ((-1.6, 1.8, 2.1), (-2.2, 2.6, 1.9), (-3.0, 3.3, 0), (0.5, 0.42, 0.34)),   # buckling, malformed
    }
    for nm, (h, k, f, (rh, rk, rf)) in specs.items():
        up, low = leg(nm, body, h, k, f, rh, rk, rf, sides=6, bulge=1.25, m="Chitin_A", m2="Chitin_B")
        sx = 1 if h[0] > 0 else -1
        kn = V(k)
        up.spike(kn + V((0, 0, 0.35)), kn + V((sx * 0.3, 0.0, 0.95)), 0.13, sides=5)
        d = (kn - V(h)).normalized()
        low.loft([kn + d * 0.05, kn + d * 0.22], [(rk * 1.45, rk * 1.45)] * 2, sides=6, m="Accent", n=2, caps=("flat", "flat"), smooth=False, sidehint=(0, 1, 0))
    return finalize("B3_Matron")

# ================================================================================================================
if __name__ == "__main__":
    which = [a for a in ARGS if a in ("B1", "B2", "B3")] or ["B1", "B2", "B3"]
    render = "render" in ARGS
    hide = tuple(a.split("=")[1] for a in ARGS if a.startswith("hide="))
    os.makedirs(OUT_DIR, exist_ok=True); os.makedirs(PREVIEW_DIR, exist_ok=True)
    builders = {"B1": (build_B1, "B1_Ironback"), "B2": (globals().get("build_B2"), "B2_Spitter"), "B3": (globals().get("build_B3"), "B3_Matron")}
    for k in which:
        fn, nm = builders[k]
        if fn is None: continue
        root = fn()
        tris, mn, mx, per = stats(root)
        print(f"{k}: tris={tris} bbox min={tuple(round(x,2) for x in mn)} max={tuple(round(x,2) for x in mx)} size={tuple(round(mx[i]-mn[i],2) for i in range(3))}")
        if "pertris" in ARGS: print(sorted(per.items(), key=lambda kv: -kv[1])[:12])
        if render:
            c = (mn + mx) / 2; size = max(mx - mn)
            render_views(nm + ("_hide" if hide else ""), c, size, hide)
        if "noexport" not in ARGS and not hide:
            export(root, OUT_DIR + nm + ".fbx")
