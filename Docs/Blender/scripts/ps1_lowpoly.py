# PS1 low-poly pass helper. Run inside Blender (live via MCP or `blender -b file.blend -P`):
#   exec(open(r"F:\unity\My project\Docs\Blender\scripts\ps1_lowpoly.py").read())
#   lowpoly_scene([(r"^Worker_LOD0$", 0.18, 120), ...])      # (name regex, ratio, min tris)
#   export_fbx(objs, path, anim)                              # same settings as build_ants.py / project import
# Per mesh: planar dissolve (hard surface) -> collapse decimate -> flat shading. Decimate is moved BEFORE the
# armature modifier so skin weights are interpolated and kept. UVs, vertex colours, materials, empties,
# armatures and actions are not touched. Always work on a copy of the .blend / FBX (originals are in git).
import bpy, re

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

def lowpoly_obj(o, ratio, min_tris=0, planar_deg=0.0):
    before = tris(o)
    if o.type != 'MESH' or before == 0: return before, before
    if o.data.users > 1: o.data = o.data.copy()
    if o.data.shape_keys: o.shape_key_clear()
    vl = bpy.context.view_layer
    for x in vl.objects: x.select_set(False)
    o.select_set(True); vl.objects.active = o
    def add(kind, **kw):
        m = o.modifiers.new(kind.title(), kind)
        for k, v in kw.items(): setattr(m, k, v)
        return m
    mods = []
    if planar_deg > 0:
        mods.append(add('DECIMATE', decimate_type='DISSOLVE', angle_limit=planar_deg * 3.14159265 / 180, delimit={'MATERIAL', 'UV'}))
    target = max(min_tris, int(before * ratio))
    r = min(1.0, target / before)
    mods.append(add('DECIMATE', decimate_type='COLLAPSE', ratio=r, use_collapse_triangulate=True))
    for m in mods:                                   # run before Armature so weights survive
        while o.modifiers.find(m.name) > 0: bpy.ops.object.modifier_move_up(modifier=m.name)
        bpy.ops.object.modifier_apply(modifier=m.name)
    for p in o.data.polygons: p.use_smooth = False
    o.data.update()
    return before, tris(o)

def lowpoly_scene(rules, planar_deg=0.0, log=print):
    out = {}
    for o in list(bpy.data.objects):
        if o.type != 'MESH': continue
        for rx, ratio, mn in rules:
            if re.search(rx, o.name):
                out[o.name] = lowpoly_obj(o, ratio, mn, planar_deg)
                break
    for k, (a, b) in out.items(): log(f"{k}: {a} -> {b}")
    return out

def export_fbx(objs, path, anim=False):
    """Same settings as blenderAgentDirectory/Ants/build_ants.py (Unity import settings expect these)."""
    vl = bpy.context.view_layer
    for o in list(vl.objects): o.select_set(False)
    for o in objs: o.select_set(True)
    vl.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        mesh_smooth_type='FACE', add_leaf_bones=False, use_armature_deform_only=True,
        bake_anim=anim, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
        bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
