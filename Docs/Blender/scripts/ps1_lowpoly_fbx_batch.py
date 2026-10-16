# Pass 2: FBX-in -> decimate -> FBX-out batch (for assets that exist only as FBX, no .blend). Run in Blender via MCP.
# Needs ps1_lowpoly.py exec'd first (tris, lowpoly_obj, export_fbx). Writes to a STAGING dir, then copy into Assets/Models.
# Round trip checked: re-importing the exported FBX gives the same object names, world positions, UV/colour/material counts.
# Not for armatures/animated FBX (giants A06-A09): use their source libs instead.
import bpy, os, shutil, glob, re
M = r"F:\unity\My project\Assets\Models"; ST = r"<staging dir>"
def clear():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    for m in list(bpy.data.meshes):
        if m.users == 0: bpy.data.meshes.remove(m)
def snap():
    return {o.name: (o.type, tuple(round(x, 3) for x in o.matrix_world.translation),
        len(o.data.color_attributes) if o.type == 'MESH' else 0, len(o.data.uv_layers) if o.type == 'MESH' else 0,
        len(o.material_slots) if o.type == 'MESH' else 0) for o in bpy.data.objects}
def process(p, rules):   # rules: (name regex, ratio, min tris, planar deg); Collider meshes and <=200 tri meshes skipped
    clear(); bpy.ops.import_scene.fbx(filepath=p); s0 = snap(); t0 = sum(tris(o) for o in bpy.data.objects if o.type == 'MESH')
    for o in [o for o in bpy.data.objects if o.type == 'MESH']:
        if 'Collider' in o.name or tris(o) <= 200: continue
        for rx, ratio, mn, pl in rules:
            if re.search(rx, o.name): lowpoly_obj(o, ratio, mn, pl); break
    t1 = sum(tris(o) for o in bpy.data.objects if o.type == 'MESH')
    tmp = ST + r"\tmp.fbx"; export_fbx(list(bpy.data.objects), tmp, False)
    clear(); bpy.ops.import_scene.fbx(filepath=tmp); s1 = snap()
    return t0, t1, [k for k in s0 if k not in s1 or s0[k] != s1[k]], tmp
# rules used: hills LOD1/2 30% (min 80), other hill meshes 20% (min 150); Base 35% min 40 planar 4; Props 40% min 120 planar 4;
# Loot 40% min 60 planar 4; Upgrades 40% min 60 planar 4; Projectiles 50% min 40 (all <=200 tris, nothing changed).
