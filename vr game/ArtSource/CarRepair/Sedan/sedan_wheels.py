"""Separate the four original textured wheel islands and author the exposed brakes."""
import math

import bmesh
import bpy
from mathutils import Vector, kdtree
from mathutils.bvhtree import BVHTree


TYRE_RADIUS = .325
ARCH_RADIUS = .357


def shape_stock_rim(mesh, center):
    # Undo the vertical stretch of the donor wheel before cutting away its old tyre.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for v in bm.verts:
        v.co -= center
    y_radius = max(abs(v.co.y) for v in bm.verts)
    z_radius = max(abs(v.co.z) for v in bm.verts)
    for v in bm.verts:
        v.co.x *= .82
        v.co.y *= TYRE_RADIUS / y_radius
        v.co.z *= TYRE_RADIUS / z_radius
    for i in range(64):
        angle = math.tau * i / 64
        normal = Vector((0, math.cos(angle), math.sin(angle)))
        bmesh.ops.bisect_plane(bm, geom=[*bm.verts, *bm.edges, *bm.faces],
                               plane_co=normal * .264, plane_no=normal,
                               dist=.000001, clear_outer=True)
    bm.to_mesh(mesh)
    bm.free()


def add_tyre(mesh, material):
    # Closed axial profile. The outboard and inboard beads overlap the stock
    # rim lip. Shallow tread cuts stop before reaching the round sidewall.
    half_profile = [
        (0, .325), (.021, .325), (.022, .321), (.025, .321), (.026, .325),
        (.057, .324), (.058, .320), (.061, .320), (.062, .324),
        (.080, .322), (.091, .319), (.099, .313), (.105, .303),
        (.110, .286), (.111, .276), (.111, .270), (.110, .269),
        (.110, .266), (.108, .265), (.105, .261), (.103, .257), (.098, .255),
    ]
    profile = [(-x, r) for x, r in reversed(half_profile[1:])] + half_profile
    steps = 192
    bm = bmesh.new()
    bm.from_mesh(mesh)
    slot = len(mesh.materials)
    mesh.materials.append(material)
    rings = []
    for x, r in profile:
        ring = []
        for i in range(steps):
            theta = math.tau * i / steps
            shoulder = max(0., 1. - abs(abs(x) - .082) / .022)
            sipe = max(0., math.cos(48 * theta + 48 * abs(x))) ** 4
            radius = r - .0025 * shoulder * sipe
            ring.append(bm.verts.new((x, radius*math.cos(theta), radius*math.sin(theta))))
        rings.append(ring)
    for j, ring in enumerate(rings):
        next_ring = rings[(j + 1) % len(rings)]
        for i in range(steps):
            k = (i + 1) % steps
            face = bm.faces.new((ring[i], ring[k], next_ring[k], next_ring[i]))
            face.material_index = slot
            face.smooth = True
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()


def fair_arch_lips(body, mounts):
    # Measure the existing lip from inside each empty wheelhouse. Blend the
    # small radial corrections through the adjacent fender and preserve UVs.
    mesh = body.data
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices],
                                [p.vertices[:] for p in mesh.polygons])
    for center in mounts:
        sign = 1 if center.x > 0 else -1
        origin = (.735 * sign, center.y, center.z)
        corrections = []
        for degree in range(-10, 191):
            theta = math.radians(degree)
            hit = tree.ray_cast(origin, (0, math.cos(theta), math.sin(theta)), .5)
            fade = min(1., (degree + 10) / 10, (190 - degree) / 10)
            corrections.append((ARCH_RADIUS - hit[3]) * fade if hit[0] is not None else 0.)
        for v in mesh.vertices:
            x, y, z = v.co
            if sign*x <= .57 or abs(y-center.y) > .50:
                continue
            dy, dz = y - center.y, z - center.z
            radius = math.hypot(dy, dz)
            if not .27 < radius < .49:
                continue
            angle = math.degrees(math.atan2(dz, dy))
            if angle < -90:
                angle += 360
            sample = angle + 10
            if not 0 <= sample < len(corrections) - 1:
                continue
            i = int(sample)
            delta = corrections[i] + (corrections[i+1] - corrections[i]) * (sample-i)
            weight = min(1., (sign*x - .57)/.06, max(0., (.105-abs(radius-ARCH_RADIUS))/.08))
            v.co.y += dy / radius * delta * weight
            v.co.z += dz / radius * delta * weight
    mesh.update()


def split_wheels(body):
    # UV seams split vertices in the source GLB. Weld a temporary topology copy
    # for island detection while retaining the original UVs and normals for export.
    study = bmesh.new()
    study.from_mesh(body.data)
    bmesh.ops.remove_doubles(study, verts=list(study.verts), dist=.0001)
    remaining = set(study.verts)
    islands = {}
    while remaining:
        seed = remaining.pop()
        queue, island = [seed], [seed]
        while queue:
            vertex = queue.pop()
            for edge in vertex.link_edges:
                other = edge.other_vert(vertex)
                if other in remaining:
                    remaining.remove(other)
                    queue.append(other)
                    island.append(other)
        if len(island) < 100:
            continue
        low = Vector([min(v.co[i] for v in island) for i in range(3)])
        high = Vector([max(v.co[i] for v in island) for i in range(3)])
        center = (low + high) / 2
        if not (low.z < .04 and high.z < .75 and abs(center.x) > .55
                and .55 < high.y - low.y < .75):
            continue
        # The car faces Blender -Y, so the driver's left is positive X.
        corner = ("F" if center.y < 0 else "R") + ("L" if center.x > 0 else "R")
        if corner in islands:
            raise ValueError("Multiple wheel islands at " + corner)
        islands[corner] = (center, [v.co.copy() for v in island])
    study.free()
    if set(islands) != {"FL", "FR", "RL", "RR"}:
        raise ValueError("Expected one wheel per corner")
    wheels, removed = {}, set()
    rubber = finish("Tyre rubber", (.025, .029, .031), .0, .80)
    for corner, (center, points) in islands.items():
        tree = kdtree.KDTree(len(points))
        for index, co in enumerate(points):
            tree.insert(co, index)
        tree.balance()
        ids = {v.index for v in body.data.vertices if tree.find(v.co)[2] <= .00011}
        mesh = body.data.copy()
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in ids], context="VERTS")
        bm.to_mesh(mesh)
        bm.free()
        shape_stock_rim(mesh, center)
        add_tyre(mesh, rubber)
        wheel = bpy.data.objects.new("Wheel_" + corner, mesh)
        bpy.context.collection.objects.link(wheel)
        removed.update(ids)
        # Both hubs on an axle share the center measured from the shell opening.
        axle_y = -1.419 if corner[0] == "F" else 1.186
        wheels[corner] = (wheel, Vector((.707 if corner[1] == "L" else -.707, axle_y, .372)))
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index in removed], context="VERTS")
    bm.to_mesh(body.data)
    bm.free()
    fair_arch_lips(body, [mount for _, mount in wheels.values()])
    return wheels


def finish(name, rgb, metal, roughness):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb, 1)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def add_axles(root, wheels):
    steel = finish("Brake rotor steel", (.35, .38, .41), .85, .36)
    hub = finish("Hub casting", (.12, .13, .14), .63, .46)
    caliper = finish("Brake caliper", (.22, .18, .15), .58, .47)
    liner_mat = finish("Wheel arch liner", (.024, .028, .031), .02, .83)
    for corner, (wheel, center) in wheels.items():
        mount = bpy.data.objects.new("Mount_Wheel_" + corner, None)
        bpy.context.collection.objects.link(mount)
        mount.parent = root
        mount.location = center
        sign = 1 if center.x > 0 else -1
        pieces = []

        def cylinder(name, dx, y, z, radius, depth, material, sides=64):
            at = center + Vector((dx * sign, y, z))
            bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=radius, depth=depth,
                                                 location=at, rotation=(0, math.pi/2, 0))
            part = bpy.context.object
            part.name = name
            part.data.materials.append(material)
            for face in part.data.polygons:
                face.use_smooth = len(face.vertices) == 4 and sides >= 32
            pieces.append(part)
        # Bucket behind the brake prevents a clear view through the empty wheel arch.
        profile = [(math.cos(i*math.pi/48)*.352, math.sin(i*math.pi/48)*.352) for i in range(49)]
        profile.extend([(-.352,-.16),(.352,-.16)])
        inner_x = center.x - sign*.142
        outer_x = center.x + sign*.048
        verts = [(x,center.y+y,center.z+z) for x in (inner_x,outer_x) for y,z in profile]
        n=len(profile)
        faces=[tuple(range(n))]
        faces.extend((i,i+1,n+i+1,n+i) for i in range(48))
        mesh=bpy.data.meshes.new("Arch lining")
        mesh.from_pydata(verts,[],faces);mesh.update()
        liner=bpy.data.objects.new("Arch lining",mesh)
        bpy.context.collection.objects.link(liner);mesh.materials.append(liner_mat)
        # The back of each liner faces outward and the arch surface faces into the wheel well.
        for face in mesh.polygons:
            if (face.index==0 and face.normal.x*sign < 0) or (
                face.index>0 and face.normal.dot(Vector((0,center.y-face.center.y,center.z-face.center.z))) < 0):
                face.flip()
        pieces.append(liner)
        cylinder("Axle stub", -.116, 0, 0, .095, .18, hub)
        cylinder("Rotor", -.035, 0, 0, .164, .024, steel)
        cylinder("Hub flange", -.012, 0, 0, .079, .036, hub)
        cylinder("Center spigot", .016, 0, 0, .032, .026, steel)
        for i in range(5):
            theta = 2 * math.pi * i / 5
            cylinder("Wheel stud", .02, .056 * math.cos(theta), .056 * math.sin(theta),
                     .007, .042, steel, 12)
        at = center + Vector((-.035 * sign, .135, .045))
        bpy.ops.mesh.primitive_cube_add(size=1, location=at)
        part = bpy.context.object
        part.dimensions = (.086, .070, .128)
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        bevel = part.modifiers.new("Rounded casting", "BEVEL")
        bevel.width = .015
        bevel.segments = 3
        bpy.ops.object.modifier_apply(modifier=bevel.name)
        part.data.materials.append(caliper)
        pieces.append(part)
        bpy.ops.object.select_all(action="DESELECT")
        for part in pieces:
            part.select_set(True)
        bpy.context.view_layer.objects.active = pieces[0]
        bpy.ops.object.join()
        brake = bpy.context.object
        brake.name = "Brake_" + corner
        brake.parent = root
        # Reinforced rocker contact ties the flat rubber saddle to the floorpan.
        # VehicleLift's pad height is .465 m with the chassis raised by .310 m.
        station_y = -.72 if corner[0] == "F" else .72
        bpy.ops.mesh.primitive_cube_add(size=1, location=(sign*.695, station_y, .189))
        reinforcement = bpy.context.object
        reinforcement.name = "JackingPoint_" + corner
        reinforcement.dimensions = (.167, .19, .068)
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        edge = reinforcement.modifiers.new("Pressed edge", "BEVEL")
        edge.width = .006
        edge.segments = 3
        bpy.ops.object.modifier_apply(modifier=edge.name)
        reinforcement.data.materials.append(hub)
        reinforcement.parent = brake
        yield wheel, mount
