"""P11_Cannonball: solid iron ball for the ship cannon (Docs/Design/SHIP_CANNON.md). Low-poly PS1 sphere, 0.36 m across.
Run inside Blender (execute_blender_code: exec(open(path).read()))."""
import bpy, bmesh

OUT = r"F:\unity\My project\Assets\Models\Projectiles" + "\\"
NAME = "P11_Cannonball"

for o in list(bpy.data.objects):
    if o.name == NAME:
        bpy.data.objects.remove(o, do_unlink=True)

m = bpy.data.materials.get("BallIron") or bpy.data.materials.new("BallIron")
m.use_nodes = True
b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
b.inputs["Base Color"].default_value = (0.09, 0.09, 0.10, 1)

bm = bmesh.new()
bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.18)
me = bpy.data.meshes.new(NAME)
bm.to_mesh(me); bm.free()
me.materials.append(m)
for p in me.polygons: p.use_smooth = False
ob = bpy.data.objects.new(NAME, me)
bpy.context.scene.collection.objects.link(ob)

bpy.ops.object.select_all(action='DESELECT')
ob.select_set(True)
bpy.context.view_layer.objects.active = ob
bpy.ops.export_scene.fbx(filepath=OUT + NAME + ".fbx", use_selection=True, object_types={'MESH'},
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', use_mesh_modifiers=True,
                         path_mode='COPY', embed_textures=False, add_leaf_bones=False, bake_anim=False)
print("exported", NAME, len(me.polygons), "faces")
