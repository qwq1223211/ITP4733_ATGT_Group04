"""Generate the inward-facing 4 mm steel liner from the sedan's finished outer skins."""
import math
from collections import defaultdict

import bpy
from mathutils import Vector, geometry


THICKNESS = .004
DAMAGE = "SalvageDamage"


def graphite():
    mat = bpy.data.materials.get("Shell liner graphite")
    if mat is None:
        mat = bpy.data.materials.new("Shell liner graphite")
        mat.use_nodes = True
        mat.diffuse_color = (.027, .032, .038, 1)
        shader = mat.node_tree.nodes.get("Principled BSDF")
        shader.inputs["Base Color"].default_value = mat.diffuse_color
        shader.inputs["Metallic"].default_value = .02
        shader.inputs["Roughness"].default_value = .86
    return mat


def material_faces(obj, names):
    slots = {i for i, m in enumerate(obj.data.materials) if m and m.name in names}
    return [p for p in obj.data.polygons if p.material_index in slots]


def door_sheet(obj):
    # The handle and its two bosses are separate painted islands. Use only
    # the continuous outer door sheet and exclude the narrow edge flanges.
    paint = material_faces(obj, {"SedanExterior"})
    by_edge = defaultdict(list)
    for f in paint:
        for edge in f.edge_keys:
            by_edge[edge].append(f.index)
    left = {f.index for f in paint}
    islands = []
    while left:
        group = [left.pop()]
        for i in group:
            for edge in obj.data.polygons[i].edge_keys:
                for adjacent in by_edge[edge]:
                    if adjacent in left:
                        left.remove(adjacent)
                        group.append(adjacent)
        islands.append(group)
    main = max(islands, key=lambda g: sum(obj.data.polygons[i].area for i in g))
    sign = 1 if obj.name.endswith("L") else -1
    return [obj.data.polygons[i] for i in main if sign*obj.data.polygons[i].normal.x > .11]


def body_sheet(obj):
    def outward(face):
        p, n = face.center, face.normal
        # Front and rear fascia cutouts are already bounded in their painted
        # mesh. Interior duct walls and rolled arch returns face the cavity.
        return ((abs(p.x) > .62 and p.x*n.x > .11) or n.z > .40 or
                (p.y < -1.841 and n.y < -.18) or (p.y > 2.168 and n.y > .18))
    return [p for p in material_faces(obj, {"SedanExterior"}) if outward(p)]


def offset_points(coords, faces):
    # Corner-angle normals keep a small CDT triangle from changing the
    # offset of its neighbour. Re-evaluate these on the damaged shape too.
    sums = [Vector((0, 0, 0)) for _ in coords]
    for face in faces:
        points = [coords[i] for i in face]
        n = geometry.normal(points)
        for j, i in enumerate(face):
            left = points[j-1]-points[j]
            right = points[(j+1) % len(points)]-points[j]
            angle = math.atan2(left.cross(right).length, left.dot(right))
            sums[i] += n*angle
    return [p-n.normalized()*THICKNESS for p, n in zip(coords, sums)]


class LinerMesh:
    def __init__(self, name, parent):
        self.name = name
        self.parent = parent
        self.basis = []
        self.damaged = []
        self.faces = []

    def add(self, donor, selected):
        if not selected:
            raise ValueError("Empty liner skin on " + donor.name)
        mesh = donor.data
        keys = mesh.shape_keys.key_blocks if mesh.shape_keys else None
        key = keys.get(DAMAGE) if keys else None
        to_parent = self.parent.matrix_world.inverted_safe() @ donor.matrix_world
        vert_to_local = {}
        positions, damaged = [], []
        welded = {}
        faces = []
        known = set()
        for polygon in selected:
            face = []
            for index in polygon.vertices:
                if index not in vert_to_local:
                    p = to_parent @ mesh.vertices[index].co
                    # The canopy's adjacent patches have their own boundary
                    # indices. Weld only truly coincident points of this donor.
                    weld = tuple(round(a, 6) for a in p)
                    if weld not in welded:
                        welded[weld] = len(positions)
                        positions.append(p)
                        damaged.append(to_parent @ key.data[index].co if key else p.copy())
                    vert_to_local[index] = welded[weld]
                i = vert_to_local[index]
                if i not in face:
                    face.append(i)
            signature = tuple(sorted(face))
            if len(face) >= 3 and signature not in known and polygon.area > 1.e-10:
                known.add(signature)
                faces.append(face)
        basis = offset_points(positions, faces)
        dent = offset_points(damaged, faces) if key else basis
        start = len(self.basis)
        self.basis.extend(basis)
        self.damaged.extend(dent)
        for face in faces:
            original = geometry.normal([positions[i] for i in face])
            inner = geometry.normal([basis[i] for i in face])
            if original.dot(inner) > .02:
                self.faces.append([i+start for i in reversed(face)])
        return {src: (basis[i], dent[i]) for src, i in vert_to_local.items()}

    def emit(self, mat):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.basis, [], self.faces)
        mesh.materials.append(mat)
        for f in mesh.polygons:
            f.use_smooth = True
        mesh.update()
        obj = bpy.data.objects.new(self.name, mesh)
        self.parent.users_collection[0].objects.link(obj)
        obj.parent = self.parent
        obj.shape_key_add(name="Basis")
        shape = obj.shape_key_add(name=DAMAGE)
        shape.data.foreach_set("co", [v for p in self.damaged for v in p])
        return obj


def replace_trunk_inner(trunk, inner):
    # The original deck lid already has a complete 14 mm inner panel.
    # Bring the existing metal perimeter to the new 4 mm skin and remove
    # the superseded underside with Blender's shape-key-aware mesh edit.
    mesh = trunk.data
    old = material_faces(trunk, {"Underbody graphite"})
    if not old:
        raise ValueError("Trunk underside is missing")
    top = {tuple(round(a, 6) for a in mesh.vertices[i].co[:2]): i for i in inner}
    keys = mesh.shape_keys.key_blocks
    for i in {i for p in old for i in p.vertices}:
        vertex = mesh.vertices[i]
        upper = top[tuple(round(a, 6) for a in vertex.co[:2])]
        pos, dent = inner[upper]
        vertex.co = pos
        keys["Basis"].data[i].co = pos
        keys[DAMAGE].data[i].co = dent
    old_faces = {p.index for p in old}
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = trunk
    trunk.select_set(True)
    trunk.active_shape_key_index = 0
    for v in mesh.vertices:
        v.select = False
    for e in mesh.edges:
        e.select = False
    for p in mesh.polygons:
        p.select = p.index in old_faces
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_mode(type="FACE")
    bpy.ops.mesh.delete(type="FACE")
    bpy.ops.object.mode_set(mode="OBJECT")


def build_liner(root):
    """Add the fixed shell liner and individual liners for the four doors and trunk."""
    if any(o.name == "Shell_Liner" for o in root.children):
        return
    bpy.context.view_layer.update()
    parts = {o.name: o for o in root.children_recursive}
    mat = graphite()
    shell = LinerMesh("Shell_Liner", root)
    shell.add(parts["BodyShell"], body_sheet(parts["BodyShell"]))
    canopy = ("Roof panel", "A pillar left", "A pillar right", "B pillar left",
              "B pillar right", "Sail panel left", "Sail panel right",
              "Window surround left", "Window surround right", "Windscreen surround",
              "Backlight surround")
    for name in canopy:
        donor = parts[name]
        shell.add(donor, material_faces(donor, {"SedanExterior", "Window pillar black"}))
    separate = []
    for tag in ("FL", "FR", "RL", "RR"):
        donor = parts["Door_"+tag]
        liner = LinerMesh("Liner_Door_"+tag, donor)
        liner.add(donor, door_sheet(donor))
        separate.append(liner)
    trunk = parts["TrunkPanel"]
    trunk_liner = LinerMesh("Liner_TrunkPanel", trunk)
    outer = [p for p in material_faces(trunk, {"SedanExterior"}) if p.normal.z > .5]
    trunk_inner = trunk_liner.add(trunk, outer)
    replace_trunk_inner(trunk, trunk_inner)
    # The bonnet has a sound existing inner skin under the hinge. Its painted
    # lip and original damage keys remain, and no second skin is needed.
    hood = parts["HoodPanel"]
    slot = hood.data.materials.find("Underbody graphite")
    if slot < 0:
        raise ValueError("Bonnet underside is missing")
    hood.data.materials[slot] = mat
    for liner in [shell, *separate, trunk_liner]:
        liner.emit(mat)
