# Closes the gaps at ant leg hips and mandible roots on the already low-poly Unity FBX files:
# adds a small flat-shaded ball (skinned 100% to the limb bone) at every Leg_*_Femur / Mandible_* bone head, pushed into the body.
# Run: blender -b --factory-startup --python ant_joint_fix.py -- <SRC.fbx> <OUT.fbx>
import bpy, bmesh, sys, re, math
from mathutils import Vector

SRC, OUT = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
vl = bpy.context.view_layer

def fbx_export(objs, path):
    for o in list(vl.objects): o.select_set(False)
    for o in objs: o.select_set(True)
    vl.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        mesh_smooth_type='FACE', add_leaf_bones=False, use_armature_deform_only=True,
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
        bake_anim_step=1.0, bake_anim_simplify_factor=0.0)

# ---- clips -> NLA strips named like the original takes (no 'Armature|' prefix)
ad = arm.animation_data or arm.animation_data_create()
acts = sorted([a for a in bpy.data.actions if a.name.startswith(arm.name + '|')], key=lambda a: a.frame_range[0])   # skip the animated sockets' own takes
t = 0
for a in acts:
    name = a.name.split('|')[-1]
    tr = ad.nla_tracks.new(); tr.name = name
    st = tr.strips.new(name, int(t), a)
    t = st.frame_end + 20
ad.action = None

# ---- joints
bones = arm.data.bones
body = bones.get('Thorax')
def world(p): return arm.matrix_world @ p
th0, th1 = world(body.head_local), world(body.tail_local)
axis = (th1 - th0).normalized()
targets = [b for b in bones if re.match(r'Leg_[LR]\d_Femur$', b.name) or re.match(r'Mandible_[LR]$', b.name)]

def joint_radius(o, b):
    gi = o.vertex_groups.get(b.name)
    if gi is None: return None
    h, tl = world(b.head_local), world(b.tail_local); d = (tl - h); L = d.length; d.normalize()
    rs = []
    for v in o.data.vertices:
        if any(g.group == gi.index and g.weight > 0.5 for g in v.groups):
            p = o.matrix_world @ v.co; s = (p - h).dot(d)
            if -0.05 * L <= s <= 0.3 * L: rs.append((p - h - d * s).length)
    return (sum(rs) / len(rs)) if rs else 0.12 * L

def add_ball(o, centre_w, r, seg, rings, bone_name, mat_idx):
    bm = bmesh.new(); bm.from_mesh(o.data)
    n0 = len(bm.verts); f0 = len(bm.faces)
    res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=r)
    inv = o.matrix_world.inverted()
    for v in res['verts']: v.co = inv @ (v.co + centre_w)     # sphere was built at origin in world scale
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    new_v = [v.index for v in bm.verts][n0:]
    for f in bm.faces[f0:]: f.material_index = mat_idx; f.smooth = False
    bm.to_mesh(o.data); bm.free()
    gi = o.vertex_groups[bone_name]
    gi.add(list(range(n0, n0 + len(new_v))), 1.0, 'REPLACE')
    o.data.update()

done = 0
for o in [o for o in bpy.data.objects if o.type == 'MESH' and o.parent == arm and not o.name.startswith('Shield_Disc')]:
    m = re.search(r'LOD(\d)$', o.name); lod = int(m.group(1)) if m else 0
    seg, rings = ((8, 5), (6, 4), (5, 3))[min(lod, 2)]
    leg_mat = next((i for i, mt in enumerate(o.data.materials) if mt and 'Leg' in mt.name), 1)
    dark_mat = next((i for i, mt in enumerate(o.data.materials) if mt and 'Dark' in mt.name), 0)
    for b in targets:
        r = joint_radius(o, b)
        if not r: continue
        h = world(b.head_local)
        if b.name.startswith('Leg'):
            foot = h - th0; on = th0 + axis * foot.dot(axis); inward = (on - h).normalized()
            add_ball(o, h + inward * 0.45 * r, r * 1.3, seg, rings, b.name, leg_mat)
        else:
            add_ball(o, h + (-axis).normalized() * 0.5 * r, r * 1.15, seg, rings, b.name, dark_mat)
        done += 1
print('BALLS', done)

objs = [o for o in bpy.data.objects if o.parent is None or o is arm]
objs = [arm] + [o for o in bpy.data.objects if o is not arm]
fbx_export(objs, OUT)
print('EXPORTED', OUT)
