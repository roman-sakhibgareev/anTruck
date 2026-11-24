"""Repair authored anthill shells in an isolated Blender scene, preserving the open scene.
L1-L4: close tunnel boundary loops with inset dark backs. L5-L9: rebuild complete shells
from hills_l5_l9.py, retaining authored marker/collider names and ground pivots.
Run repair() through Blender MCP. Exports only H01-H04 and H06-H10.
"""
import bpy, bmesh, math
from pathlib import Path
from mathutils import Vector

PROJECT = Path("F:/unity/My project")

def repair():
    original = bpy.context.window.scene
    selected = list(bpy.context.selected_objects)
    active = bpy.context.view_layer.objects.active
    scene = bpy.data.scenes.new("AgentAnthillShellRepair")
    bpy.context.window.scene = scene
    before_objects = set(bpy.data.objects)
    before_meshes = set(bpy.data.meshes)
    before_materials = set(bpy.data.materials)
    before_collections = set(bpy.data.collections)
    result = []
    try:
        for level in range(1, 5):
            name = f"H0{level}_Anthill_L{level}"
            before = set(bpy.data.objects)
            bpy.ops.import_scene.fbx(filepath=str(PROJECT / "Assets/Models/Ants" / (name + ".fbx")))
            imported = set(bpy.data.objects) - before
            root = next(o for o in imported if o.parent not in imported)
            holes = [o for o in imported if "_Hole_" in o.name]
            count = 0
            for obj in imported:
                if obj.type != 'MESH' or not (obj.name.endswith('_Intact') or obj.name.endswith('_Damaged')):
                    continue
                bm = bmesh.new(); bm.from_mesh(obj.data)
                edges = set(e for e in bm.edges if e.is_boundary)
                groups = []
                while edges:
                    todo = [edges.pop()]; group = []
                    while todo:
                        edge = todo.pop(); group.append(edge)
                        for vert in edge.verts:
                            for linked in vert.link_edges:
                                if linked in edges:
                                    edges.remove(linked); todo.append(linked)
                    groups.append(group)
                mat = next((i for i,m in enumerate(obj.data.materials) if m and m.name.startswith('H_Hole')), 0)
                inverse = obj.matrix_world.inverted()
                for group in groups:
                    if len(group) < 6: continue
                    verts = set(v for e in group for v in e.verts)
                    if any(sum(e in group for e in v.link_edges) != 2 for v in verts): continue
                    center = sum((v.co for v in verts), Vector()) / len(verts)
                    hole = min(holes, key=lambda o: (inverse @ o.matrix_world.translation - center).length)
                    mouth = inverse @ hole.matrix_world.translation
                    radius = max((v.co - center).length for v in verts)
                    if (mouth - center).length > radius * 1.5: continue
                    inner = next((o for o in imported if o.name == hole.name.replace('_Hole_', '_HoleIn_')), None)
                    if inner is None: continue
                    direction = (mouth - inverse @ inner.matrix_world.translation).normalized()
                    tip = bm.verts.new(center - direction * radius * 0.65)
                    for edge in group:
                        face = bm.faces.new((edge.verts[1], edge.verts[0], tip))
                        face.material_index = mat
                    count += 1
                # Back every authored mouth, including holes torn open in the damaged state.
                # The backing lies inside the shell and never forms an outside mound.
                dark_vertices = set(v for f in bm.faces if f.material_index == mat for v in f.verts)
                mouths = [(hole, inverse @ hole.matrix_world.translation) for hole in holes]
                diameter = (13, 24, 40, 59)[level - 1]
                for hole, mouth in mouths:
                    inner = next((o for o in imported if o.name == hole.name.replace('_Hole_', '_HoleIn_')), None)
                    if inner is None: continue
                    direction = (mouth - inverse @ inner.matrix_world.translation).normalized()
                    radii = []
                    for v in dark_vertices:
                        if min(mouths, key=lambda pair: (v.co-pair[1]).length)[0] != hole: continue
                        delta = v.co - mouth
                        radial = (delta - direction * delta.dot(direction)).length
                        if radial < diameter * 0.15: radii.append(radial)
                    radius = min(max(radii, default=diameter * 0.08) * 1.1, diameter * 0.15)
                    axis = Vector((0, 1, 0)) if abs(direction.y) < 0.9 else Vector((1, 0, 0))
                    x = direction.cross(axis).normalized(); y = direction.cross(x).normalized()
                    center = mouth - direction * radius * 0.5
                    ring = [bm.verts.new(center + radius * (x*math.cos(i*math.tau/16) + y*math.sin(i*math.tau/16))) for i in range(16)]
                    face = bm.faces.new(ring); face.material_index = mat
                    tip = bm.verts.new(center - direction * radius)
                    for i in range(16):
                        face = bm.faces.new((ring[(i+1)%16], ring[i], tip)); face.material_index = mat
                bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
                bm.to_mesh(obj.data); bm.free(); obj.data.update()
            for obj in imported:
                if obj.type == 'MESH':
                    for slot in obj.material_slots:
                        if slot.material:
                            canonical = bpy.data.materials.get(slot.material.name.split('.')[0])
                            if canonical: slot.material = canonical
            bpy.ops.object.select_all(action='DESELECT')
            for obj in imported: obj.select_set(True)
            bpy.context.view_layer.objects.active = root
            bpy.ops.export_scene.fbx(filepath=str(PROJECT / "Assets/Models/Ants" / (name + ".fbx")),
                use_selection=True, object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
                bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                mesh_smooth_type='FACE', use_mesh_modifiers=True, path_mode='COPY', embed_textures=False)
            result.append((name, 'inset tunnel backs', count))
        namespace = {}
        source = (PROJECT / "Docs/Blender/scripts/hills_l5_l9.py").read_text(encoding='utf-8')
        exec(compile(source.replace('"HILLS"', '"AgentAnthillShellModels"'), 'hills_l5_l9.py', 'exec'), namespace)
        for level in range(5, 10):
            root, stats = namespace['make'](level)
            namespace['export'](level)
            result.append((root.name, stats))
        return result
    finally:
        bpy.context.window.scene = original
        for obj in set(bpy.data.objects) - before_objects:
            bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.scenes.remove(scene)
        for collection in set(bpy.data.collections) - before_collections:
            if collection.users == 0: bpy.data.collections.remove(collection)
        for mesh in set(bpy.data.meshes) - before_meshes:
            if mesh.users == 0: bpy.data.meshes.remove(mesh)
        for mat in set(bpy.data.materials) - before_materials:
            if mat.users == 0: bpy.data.materials.remove(mat)
        for obj in selected:
            if obj.name in bpy.context.view_layer.objects: obj.select_set(True)
        bpy.context.view_layer.objects.active = active
