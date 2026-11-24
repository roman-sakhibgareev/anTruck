"""Build isolated level-55 card props; export only the new objects, preserve the user's selection."""
import bpy
import math
from pathlib import Path

out = Path(bpy.path.abspath("F:/unity/My project/Assets/Resources/SupaCards"))
out.mkdir(parents=True, exist_ok=True)
collection_name = "SupaCards_55"
if bpy.data.collections.get(collection_name):
    raise RuntimeError("SupaCards_55 already exists; inspect it instead of overwriting objects")
collection = bpy.data.collections.new(collection_name)
bpy.context.scene.collection.children.link(collection)
old_selection = list(bpy.context.selected_objects)
old_active = bpy.context.view_layer.objects.active

def material(name, color):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    node = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    node.inputs['Base Color'].default_value = (*color, 1)
    node.inputs['Roughness'].default_value = 0.85
    m.diffuse_color = (*color, 1)
    return m

olive = material('Supa55_Olive', (0.26, 0.29, 0.16))
rust = material('Supa55_Rust', (0.36, 0.23, 0.12))
dark = material('Supa55_Dark', (0.055, 0.06, 0.05))
yellow = material('Supa55_Amber', (0.95, 0.58, 0.08))

def box(name, p, size, mat, parent):
    # Author in Unity axes; Blender Z is up and -Y is the vehicle's nose.
    bpy.ops.mesh.primitive_cube_add(size=1, location=(p[0], -p[2], p[1]))
    o = bpy.context.object
    o.name = name
    o.dimensions = (size[0], size[2], size[1])
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    for c in list(o.users_collection): c.objects.unlink(o)
    collection.objects.link(o)
    o.parent = parent
    o.data.materials.append(mat)
    return o

def root(name):
    o = bpy.data.objects.new(name, None)
    collection.objects.link(o)
    return o

def export(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    for child in o.children_recursive: child.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.fbx(filepath=str(out / (o.name + '.fbx')), use_selection=True,
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_anim=False,
        add_leaf_bones=False, use_mesh_modifiers=True)

try:
    buggy = root('EmergencyBuggy')
    box('S55_Frame', (0, .65, 0), (1.35, .22, 2.7), olive, buggy)
    box('S55_Bonnet', (0, .94, .94), (1.25, .42, .9), olive, buggy)
    box('S55_Seat', (0, .88, -.3), (1.1, .2, .65), dark, buggy)
    box('S55_Backrest', (0, 1.1, -.63), (1.1, .5, .15), dark, buggy)
    for x in (-.6, .6):
        box('S55_RollUpright', (x, 1.12, -.68), (.075, .9, .075), olive, buggy)
        box('S55_Sill', (x, .85, -.25), (.09, .18, 1.55), olive, buggy)
        box('S55_Lamp', (x * .7, 1.05, 1.42), (.2, .18, .08), yellow, buggy)
    box('S55_RollTop', (0, 1.55, -.68), (1.25, .075, .075), olive, buggy)
    box('S55_Beacon', (0, 1.64, -.68), (.25, .13, .18), yellow, buggy)
    export(buggy)  # animated wheels are supplied by Unity

    decoy = root('Decoy')
    box('S55_SpeakerBox', (0, .4, 0), (.8, .65, .65), olive, decoy)
    box('S55_SpeakerFace', (0, .42, .34), (.63, .45, .025), dark, decoy)
    for x in (-.23, 0, .23): box('S55_Grille', (x, .42, .36), (.035, .4, .02), olive, decoy)
    box('S55_Antenna', (.23, 1.1, -.15), (.035, 1.1, .035), dark, decoy)
    box('S55_LureTank', (-.24, .9, -.1), (.25, .35, .25), rust, decoy)
    box('S55_DecoyBeacon', (.23, 1.68, -.15), (.14, .14, .14), yellow, decoy)
    export(decoy)

    panel = root('ScrapPanel')
    box('S55_Plate', (0, 0, 0), (.06, .6, .85), rust, panel)
    box('S55_Patch', (.04, -.08, .12), (.035, .27, .32), olive, panel)
    for z in (-.32, .32): box('S55_Rib', (.045, 0, z), (.04, .53, .035), dark, panel)
    export(panel)
    collection.hide_viewport = True
    collection.hide_render = True
    print('Exported 3 models to Assets/Resources/SupaCards; isolated collection SupaCards_55; existing objects untouched.')
finally:
    bpy.ops.object.select_all(action='DESELECT')
    for o in old_selection: o.select_set(True)
    bpy.context.view_layer.objects.active = old_active
