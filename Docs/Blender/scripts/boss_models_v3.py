"""Grounded boss insects. Run build(number) through Blender MCP; never reset a live scene.

Reuses only the mesh primitives from boss_models_a. Each build gets its own scene.
export_model exports only that hierarchy and restores names/selection afterwards.
"""
import bpy
import math
import os
import sys
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import boss_models_a as H

V = Vector
Part, Marker = H.Part, H.Marker
NAMES = ('Ironback', 'Spitter', 'Matron', 'Weaver', 'Reaper', 'Leviathan')
PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), '../../..'))


def blob(part, center, radius, material='Chitin_A', segments=12, rings=7):
    part.ellipsoid(center, radius, m=material, smooth=False, segs=segments, rings=rings)


def tube(part, points, radii, material='Chitin_A', sides=8):
    part.loft(points, radii, m=material, sides=sides, smooth=False,
              caps=('flat', 'flat'), n=len(points))


def horn(part, base, tip, radius, material='Chitin_B', curve=None):
    part.spike(base, tip, radius, m=material, sides=8, smooth=False, curve=curve, n=5)


def eye_pair(parent, y, z, x, radius=0.2):
    for side in (-1, 1):
        center = (side*x, y, z)
        eye = Part('Eye_01' if side > 0 else 'Eye_02', center, parent)
        blob(eye, center, (radius, radius*0.72, radius*0.68), 'Glow_Eye', 8, 5)


def antennae(head, y, z, width, length):
    for side in (-1, 1):
        start = V((side*width, y, z))
        bend = start+V((side*length*0.35, -length*0.45, length*0.45))
        tip = bend+V((side*length*0.12, -length*0.6, -length*0.1))
        tube(head, [start, bend, tip], [length*0.055, length*0.038, length*0.015], 'Dark', 6)


def jaws(head, y, z, width, length, prefix='Mandible_'):
    for side, label in ((1, 'L'), (-1, 'R')):
        hinge = V((side*width, y, z))
        part = Part(prefix+label, hinge, head)
        blob(part, hinge, (width*0.4, width*0.45, width*0.32), 'Dark', 8, 5)
        tube(part, [hinge, hinge+V((side*width*0.5, -length*0.5, -0.1)),
                    hinge+V((-side*width*0.5, -length, 0))],
             [width*0.34, width*0.28, 0.035], 'Chitin_B')


def leg(body, side, index, hip, knee, foot, thickness, module=False):
    hip, knee, foot = [V((p[0]*side, p[1], p[2])) for p in (hip, knee, foot)]
    label = ('L' if side > 0 else 'R')+str(index)
    name = 'Mod_Leg'+label if module else 'Leg_'+label
    up = Part(name, hip, body)
    # Both sides of each articulated joint contain geometry centred on the pivot.
    # Rotation therefore cannot open a hole between two tapered segment endpoints.
    blob(body, hip, (thickness*1.35,)*3, 'Dark', 8, 5)
    blob(up, hip, (thickness*1.18,)*3, 'Chitin_A', 8, 5)
    tube(up, [hip, hip.lerp(knee, 0.55), knee],
         [thickness, thickness*0.88, thickness*0.67])
    low = Part(name+'_Low', knee, up)
    blob(low, knee, (thickness*0.79,)*3, 'Dark', 8, 5)
    tube(low, [knee, knee.lerp(foot, 0.48), foot+V((0, 0, 0.07))],
         [thickness*0.72, thickness*0.48, thickness*0.17], 'Chitin_B')
    horn(low, foot+V((0, 0, 0.13)), foot+V((0, -thickness*0.65, 0.025)),
         thickness*0.2, 'Dark')
    return up


def legs(body, count, height, width, spread, length, thickness, modules=()):
    for i in range(count):
        y = -length/2 + length*i/max(1, count-1)
        fan = (i-(count-1)/2)*0.55
        for side in (1, -1):
            leg(body, side, i+1, (width, y, height),
                (spread*0.78, y+fan, height*0.8),
                (spread, y+fan*1.6, 0), thickness, (side, i+1) in modules)


def module_blob(name, parent, center, radii, material='Chitin_B'):
    part = Part(name, center, parent)
    # The parent retains an attachment surface when the module is destroyed.
    blob(parent, center, tuple(r*0.82 for r in radii), 'Flesh', 10, 6)
    blob(part, center, radii, material)
    return part


def base_body(height, radius):
    body = Part('Body', (0, 0, height))
    blob(body, (0, 0, height), radius)
    return body


def ironback():
    body = base_body(1.65, (1.85, 2.55, 1.1))
    gas = Part('Gaster', (0, 1.4, 1.6), body)
    blob(gas, (0, 2.3, 1.6), (1.85, 2.25, 1.18), 'Dark')
    blob(gas, (0, 2.4, 2.17), (0.48, 0.95, 0.36), 'Flesh')
    Marker('Mark_Core', (0, 2.4, 2.5), gas)
    elytra = Part('Mod_Elytra', (0, 1.55, 2.1), gas)
    for side in (-1, 1):
        blob(elytra, (side*0.88, 2.3, 2.05), (0.99, 2.06, 0.97))
    head = Part('Head', (0, -2.0, 1.55), body)
    blob(head, (0, -2.8, 1.55), (1.04, 1.2, 0.72))
    eye_pair(head, -3.25, 1.9, 0.78, 0.17)
    antennae(head, -3.1, 1.85, 0.7, 0.9)
    jaws(head, -3.45, 1.28, 0.58, 1.1)
    shield = module_blob('Mod_PlateFront', body, (0, -1.4, 2.15), (1.8, 1.65, 0.76))
    ram = Part('Mod_Horn', (0, -2.25, 2.65), shield)
    blob(shield, (0, -2.25, 2.62), (0.48, 0.64, 0.27))
    horn(ram, (0, -2.25, 2.62), (0, -4.0, 3.65), 0.48,
         curve=(0, -0.25, -0.35))
    for side, label in ((1, 'L'), (-1, 'R')):
        module_blob('Mod_Plate'+label, body, (side*1.55, 0.15, 1.75), (0.48, 1.75, 0.65))
    legs(body, 3, 1.5, 1.48, 3.25, 3.3, 0.32)
    Marker('Mark_Mouth', (0, -3.7, 1.4), head)
    Marker('Mark_Top', (0, 0, 4.15), body)


def spitter():
    body = base_body(2.5, (1.5, 2.0, 1.18))
    gas = Part('Gaster', (0, 1.2, 2.4), body)
    blob(gas, (0, 2.9, 2.65), (2.05, 2.55, 1.85), 'Chitin_B')
    back = module_blob('Mod_SacBack', gas, (0, 3.0, 3.65), (1.65, 1.95, 1.12), 'Accent')
    Marker('Mark_Core', (0, 3.0, 4.7), back)
    for side, label in ((1, 'L'), (-1, 'R')):
        module_blob('Mod_Sac'+label, body, (side*1.35, 0.5, 2.8), (0.8, 1.25, 0.95), 'Accent')
    n1 = Part('Neck_1', (0, -1.35, 2.95), body)
    blob(n1, (0, -1.35, 2.95), (0.74, 0.85, 0.72))
    tube(n1, [(0, -1.35, 2.95), (0, -1.85, 3.8), (0, -1.9, 4.65)], [0.7, 0.6, 0.53])
    n2 = Part('Neck_2', (0, -1.9, 4.65), n1)
    blob(n2, (0, -1.9, 4.65), (0.57,)*3, 'Dark')
    tube(n2, [(0, -1.9, 4.65), (0, -2.3, 5.35), (0, -2.7, 5.65)], [0.54, 0.53, 0.65])
    head = Marker('Head', (0, -2.7, 5.65), n2)
    mh = Part('Mod_Head', head.pivot, head)
    blob(mh, (0, -3.15, 5.7), (0.96, 1.15, 0.72))
    tube(mh, [(0, -3.65, 5.5), (0, -4.35, 5.35)], [(0.56, 0.42), (0.7, 0.52)], 'Chitin_B')
    blob(mh, (0, -4.37, 5.35), (0.49, 0.045, 0.34), 'Dark', 10, 6)
    eye_pair(mh, -3.45, 6.1, 0.74)
    antennae(mh, -3.1, 6.1, 0.64, 0.9)
    Marker('Mark_Mouth', (0, -4.45, 5.35), mh)
    Marker('Mark_Top', (0, 0, 6.75), body)
    legs(body, 3, 2.35, 1.15, 3.0, 2.65, 0.25)


def matron():
    body = base_body(2.35, (1.65, 2.25, 1.4))
    gas = Part('Gaster', (0, 1.1, 2.4), body)
    blob(gas, (0, 3.7, 2.3), (2.45, 3.85, 1.95), 'Flesh', 16, 10)
    # Broad embedded abdominal segments, rather than floating egg beads.
    for y, width in ((1.5, 1.95), (2.8, 2.4), (4.1, 2.4), (5.4, 1.95)):
        blob(gas, (0, y, 2.8), (width, 0.75, 1.32), 'Chitin_B')
    for side, label in ((1, 'L'), (-1, 'R')):
        module_blob('Mod_Sac'+label, gas, (side*1.85, 3.0, 2.55), (0.78, 1.55, 1.02), 'Accent')
    brood = module_blob('Mod_Brood', gas, (0, 5.7, 2.1), (1.55, 1.65, 1.35), 'Flesh')
    Marker('Mark_Core', (0, 4.3, 3.85), gas)
    head = Part('Head', (0, -1.6, 2.6), body)
    blob(head, (0, -2.35, 2.8), (1.0, 1.1, 0.85))
    crown = module_blob('Mod_Crown', head, (0, -2.2, 3.35), (0.95, 0.8, 0.44))
    for x in (-0.52, 0, 0.52):
        horn(crown, (x, -2.2, 3.5), (x*1.1, -2.2, 3.95-abs(x)*0.2), 0.18)
    # Existing detachable secondary-head slot becomes a compact sensory growth.
    bud = module_blob('Mod_Head2', body, (1.2, -1.25, 2.95), (0.59, 0.7, 0.5))
    blob(bud, (1.38, -1.8, 3.1), (0.13, 0.1, 0.13), 'Glow_Eye', 8, 5)
    eye_pair(head, -2.9, 3.04, 0.78, 0.18)
    antennae(head, -2.65, 3.3, 0.65, 1.0)
    jaws(head, -2.95, 2.4, 0.58, 0.85)
    legs(body, 3, 2.2, 1.4, 3.1, 3.6, 0.34)
    Marker('Mark_Mouth', (0, -3.1, 2.55), head)
    Marker('Mark_Top', (0, 1, 4.8), body)


def weaver():
    body = base_body(2.45, (1.28, 1.65, 0.95))
    gas = Part('Gaster', (0, 1.0, 2.4), body)
    blob(gas, (0, 2.3, 2.5), (1.5, 1.95, 1.2), 'Chitin_B')
    head = Part('Head', (0, -1.15, 2.4), body)
    blob(head, (0, -1.9, 2.45), (1.0, 1.0, 0.7))
    eye_pair(head, -2.65, 2.7, 0.43, 0.23)
    for side, label in ((1, 'L'), (-1, 'R')):
        fang = module_blob('Mod_Fang'+label, head, (side*0.61, -2.45, 2.18), (0.3, 0.46, 0.32))
        horn(fang, (side*0.61, -2.6, 2.18), (side*0.4, -3.1, 1.48), 0.25)
        gland = module_blob('Mod_Spin'+label, gas, (side*0.58, 3.5, 2.35), (0.53, 0.72, 0.52), 'Flesh')
        tube(gland, [(side*0.58, 3.7, 2.3), (side*0.65, 4.35, 2.15)], [0.28, 0.11], 'Chitin_B')
    legs(body, 4, 2.4, 1.0, 4.7, 2.3, 0.21, ((1, 2), (-1, 3)))
    Marker('Mark_Mouth', (0, -2.8, 2.25), head)
    Marker('Mark_Core', (0, 2.4, 3.55), gas)
    Marker('Mark_Top', (0, 0.5, 4.0), body)


def reaper():
    body = base_body(3.35, (0.94, 1.25, 1.5))
    gas = Part('Gaster', (0, 0.85, 2.9), body)
    blob(gas, (0, 2.0, 2.5), (1.05, 2.0, 1.0))
    neck = Part('Neck_1', (0, -0.6, 4.1), body)
    tube(neck, [(0, -0.6, 4.1), (0, -1.1, 5.3), (0, -1.35, 6.2)], [0.53, 0.42, 0.43])
    head = Marker('Head', (0, -1.35, 6.2), neck)
    mh = Part('Mod_Head', head.pivot, head)
    blob(mh, (0, -1.75, 6.35), (1.0, 0.68, 0.58), 'Chitin_B')
    eye_pair(mh, -2.0, 6.58, 0.81, 0.23)
    antennae(mh, -1.65, 6.7, 0.6, 1.1)
    jaws(mh, -2.1, 6.05, 0.35, 0.6)
    for side, label in ((1, 'L'), (-1, 'R')):
        shoulder = V((side*0.72, -0.75, 4.1))
        elbow = V((side*1.65, -1.4, 4.95))
        arm = Part('Arm_'+label, shoulder, body)
        blob(body, shoulder, (0.38,)*3, 'Dark')
        blob(arm, shoulder, (0.35,)*3)
        tube(arm, [shoulder, elbow], [0.3, 0.26])
        # Module is also the animated forearm: no independently floating blade.
        low = Marker('Arm_'+label+'_Low', elbow, arm)
        blade = Part('Mod_Blade'+label, elbow, low)
        blob(blade, elbow, (0.3,)*3, 'Dark')
        tube(blade, [elbow, (side*1.55, -2.3, 3.7), (side*1.1, -2.8, 2.65)],
             [(0.19, 0.3), (0.16, 0.43), (0.025, 0.04)], 'Chitin_B')
        wing = Part('Mod_Wing'+label, (side*0.35, 0.95, 3.1), gas)
        blob(gas, (side*0.35, 0.95, 3.1), (0.4, 0.65, 0.3), 'Flesh')
        blob(wing, (side*0.62, 1.65, 3.03), (0.55, 1.7, 0.38), 'Chitin_B')
    legs(body, 2, 2.9, 0.72, 2.6, 2.0, 0.24)
    Marker('Mark_Mouth', (0, -2.3, 6.1), mh)
    Marker('Mark_Core', (0, 1.1, 3.25), gas)
    Marker('Mark_Top', (0, 0, 7.1), body)


def leviathan():
    body = base_body(4.7, (3.65, 4.5, 2.45))
    gas = Part('Gaster', (0, 2.6, 4.4), body)
    blob(gas, (0, 4.6, 4.1), (3.55, 3.6, 2.3))
    for y, width in ((-1.7, 3.5), (0.1, 3.75), (1.9, 3.6)):
        blob(body, (0, y, 5.1), (width, 1.25, 2.2), 'Chitin_B')
    mound = module_blob('Mod_Hill', gas, (0, 3.55, 5.6), (2.45, 2.8, 1.65), 'Chitin_B')
    Marker('Mark_Core', (0, 3.55, 6.85), mound)
    head = Marker('Head', (0, -3.1, 4.4), body)
    mh = Part('Mod_Head', head.pivot, head)
    blob(mh, (0, -4.15, 4.1), (2.5, 2.05, 1.5))
    # Broad overlapping digging shields on the head, without loose bone spikes.
    for side in (-1, 1):
        tube(mh, [(side*1.4, -4.8, 4.0), (side*1.7, -5.8, 3.1), (side*0.7, -6.3, 2.7)],
             [(0.7, 0.6), (0.65, 0.55), (0.15, 0.12)], 'Chitin_B')
    eye_pair(mh, -5.45, 4.65, 1.6, 0.3)
    legs(body, 3, 4.1, 3.0, 6.65, 6.0, 0.62,
         ((1, 1), (-1, 1), (1, 3), (-1, 3)))
    Marker('Mark_Mouth', (0, -6.0, 3.6), mh)
    Marker('Mark_Top', (0, 0, 8.15), body)


def build(number):
    if number not in range(1, 7):
        raise ValueError('Boss number must be 1..6')
    scene = bpy.data.scenes.new('Boss_v3_B%d' % number)
    bpy.context.window.scene = scene
    H.ALL_PARTS.clear()
    H.setup_materials({
        'Chitin_A': (0.13, 0.075, 0.043), 'Chitin_B': (0.24, 0.15, 0.075),
        'Flesh': (0.29, 0.18, 0.12), 'Bone': (0.39, 0.32, 0.19),
        'Dark': (0.045, 0.032, 0.022), 'Glow_Eye': (0.65, 0.28, 0.055, 0.35),
        'Glow_Core': (0.34, 0.22, 0.08, 0.2),
        'Accent': ((0.29, 0.25, 0.11), (0.23, 0.34, 0.26), (0.49, 0.36, 0.18),
                   (0.32, 0.18, 0.12), (0.2, 0.15, 0.09), (0.36, 0.28, 0.16))[number-1]})
    (ironback, spitter, matron, weaver, reaper, leviathan)[number-1]()
    root_name = 'B%d_%s' % (number, NAMES[number-1])
    root = bpy.data.objects.new(root_name, None)
    scene.collection.objects.link(root)
    root['boss_node'] = root_name
    for part in H.ALL_PARTS:
        part.build()
    for part in H.ALL_PARTS:
        parent = part.parent.obj if part.parent else root
        part.obj.parent = parent
        part.obj.matrix_parent_inverse = Matrix.Identity(4)
        part.obj.location = part.pivot - (part.parent.pivot if part.parent else V((0, 0, 0)))
        part.obj['boss_node'] = part.name
    bpy.context.view_layer.update()
    return root


def hierarchy(root):
    return [root]+list(root.children_recursive)


def export_model(root):
    objects = hierarchy(root)
    names = {o: o.name for o in objects}
    blockers = {}
    selected = list(bpy.context.selected_objects)
    active = bpy.context.view_layer.objects.active
    try:
        for ob in objects:
            desired = ob['boss_node']
            other = bpy.data.objects.get(desired)
            if other is not None and other != ob:
                blockers[other] = other.name
                other.name = '__boss_preserved_'+other.name
            ob.name = desired
        bpy.ops.object.select_all(action='DESELECT')
        for ob in objects:
            ob.select_set(True)
        bpy.context.view_layer.objects.active = root
        path = os.path.join(PROJECT, 'Assets', 'Models', 'Bosses', root['boss_node']+'.fbx')
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True,
            object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
            bake_space_transform=False, apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE',
            add_leaf_bones=False, bake_anim=False, path_mode='COPY', use_mesh_modifiers=True)
        return path
    finally:
        for ob in objects:
            ob.name = '__boss_restore_'+ob.name
        for ob, name in blockers.items():
            ob.name = name
        for ob, name in names.items():
            ob.name = name
        bpy.ops.object.select_all(action='DESELECT')
        for ob in selected:
            ob.select_set(True)
        bpy.context.view_layer.objects.active = active


def report(root):
    objects = hierarchy(root)
    return {'model': root['boss_node'], 'meshes': sum(o.type == 'MESH' for o in objects),
            'triangles': sum(sum(len(p.vertices)-2 for p in o.data.polygons)
                             for o in objects if o.type == 'MESH'),
            'transforms_clean': all(V(o.rotation_euler).length < 0.00001 and
                                    (o.scale-V((1, 1, 1))).length < 0.00001 and
                                    o.matrix_parent_inverse == Matrix.Identity(4) for o in objects)}
