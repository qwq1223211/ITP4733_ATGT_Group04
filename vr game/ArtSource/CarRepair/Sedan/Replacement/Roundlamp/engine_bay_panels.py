"""Stamped steel and loom mounted to the round-headlamp sedan. Units are metres."""
import math
import bpy
import bmesh
from mathutils import Vector


def make_bay_panels(guide, pieces, finishes):
    inner, steel, rubber, iron = finishes
    fixed, moving = [], []

    def skin_height(x, depth):
        hit = guide.ray_cast((x, -depth, 2), (0, 0, -1))[0]
        if hit is None or hit.z < .76:
            raise ValueError(f"No bonnet skin at {x}, {depth}")
        return hit.z

    def panel(group, name, rings, material, smooth=False):
        count = len(rings[0])
        vertices = [v for ring in rings for v in ring]
        faces = [tuple(reversed(range(count)))]
        for k in range(len(rings) - 1):
            for j in range(count):
                a = k * count + j
                b = k * count + (j + 1) % count
                faces.append((a, b, b + count, a + count))
        faces.append(tuple(range(len(vertices) - count, len(vertices))))
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], faces)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(material)
        for face in mesh.polygons:
            face.use_smooth = smooth
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        group.append(obj)

    def rib(start, end, width, drop):
        direction = Vector((end[0] - start[0], end[1] - start[1])).normalized()
        side = Vector((-direction.y, direction.x))
        rings = []
        for k in range(17):
            t = k / 16
            center = Vector(start).lerp(Vector(end), t)
            taper = .55 + .45 * min(1, 8*t, 8*(1-t))
            ring = []
            for span, inset in ((-1,.0095), (-.75,.013), (-.43,drop), (.43,drop), (.75,.013), (1,.0095), (.97,.0073), (-.97,.0073)):
                x, depth = center + side * (span * width * taper)
                ring.append((x, -depth, skin_height(x, depth) - inset))
            rings.append(ring)
        panel(moving, "Pressed bonnet channel", rings, inner)

    for sign in (-1, 1):
        rib((sign*.49,1.09), (sign*.085,1.85), .033, .031)
        rib((sign*.49,1.16), (sign*.43,1.90), .020, .024)
    rib((-.49,1.035), (.49,1.035), .027, .027)
    rib((-.42,1.97), (.42,1.97), .023, .025)

    # A folded transverse panel closes the space behind the existing vent grille.
    rings = []
    for k in range(33):
        x = -.682 + 1.364*k/32
        top = skin_height(x,.95) - .022
        rings.append([(x,-.927,top+.004), (x,-.969,top), (x,-.990,top-.022),
                      (x,-.997,.852), (x,-1.012,.840), (x,-1.012,.405),
                      (x,-.996,.405), (x,-.980,.835), (x,-.953,top-.018),
                      (x,-.927,top-.013)])
    panel(fixed, "Cowl bulkhead return", rings, inner)

    for sign in (-1, 1):
        rings = []
        for k in range(37):
            depth = .948 + 1.096*k/36
            width = .685 - .108*(depth-.955)
            top = skin_height(sign*(width+.007),depth)-.053
            # Deep-drawn wheel tub shoulder stays outboard of the repair hardware.
            dome = max(0, 1 - ((depth-1.419)/.455)**2)**.5
            shoulder = .44 + .312*dome
            profile = [(width+.012,top), (width-.012,top-.015),
                       (width-.014,shoulder+.044), (width-.058,shoulder+.020),
                       (width-.095,.385), (width-.095,.305),
                       (width-.081,.305), (width-.043,shoulder+.010),
                       (width+.004,shoulder+.032), (width+.021,top-.009)]
            rings.append([(sign*x,-depth,h) for x,h in profile])
        panel(fixed, "Wheel tub and wing apron", rings, steel)

    # Flanged radiator tie bar, with two pressed saddles seating it on the upper tank.
    rings = []
    for k in range(27):
        x = -.585 + 1.17*k/26
        depth = 2.026 - .048*(abs(x)/.585)**2
        top = .735 + .014*(abs(x)/.585)**2
        rings.append([(x,-depth,top),(x,-depth+.058,top-.004),
                      (x,-depth+.070,top-.018),(x,-depth+.070,top-.030),
                      (x,-depth+.059,top-.028),(x,-depth+.053,top-.012),
                      (x,-depth+.003,top-.008),(x,-depth-.004,top-.021),
                      (x,-depth-.013,top-.019),(x,-depth-.009,top-.008)])
    panel(fixed,"Radiator upper tie bar",rings,steel)
    for x in (-.42,.42):
        ring=[(x-.031,-1.965,.737),(x-.031,-1.93,.737),(x-.025,-1.882,.717),
              (x-.025,-1.868,.700),(x-.025,-1.885,.700),(x-.031,-1.934,.726),(x-.031,-1.965,.726)]
        panel(fixed,"Radiator mounting saddle",[ring,[(a+.062,b,c) for a,b,c in ring]],inner)
        for depth in (1.947,1.892):
            h=.735 if depth>1.9 else .718
            base=[(x+.010*math.cos(j*math.tau/6),-depth+.010*math.sin(j*math.tau/6),h-.001) for j in range(6)]
            panel(fixed,"Saddle fastener",[base,[(a,b,c+.005) for a,b,c in base]],steel)

    def tube(name, points, radius, material, sections=10):
        points = [Vector(p) for p in points]
        rings = []
        for i, center in enumerate(points):
            axis = (points[min(i+1,len(points)-1)]-points[max(0,i-1)]).normalized()
            u = axis.cross(Vector((0,0,1))).normalized()
            v = axis.cross(u).normalized()
            rings.append([center+radius*(u*math.cos(j*math.tau/sections)+v*math.sin(j*math.tau/sections)) for j in range(sections)])
        panel(fixed, name, rings, material, True)

    route = [(-.57,-1.015,.815),(-.51,-1.020,.843),(-.44,-1.020,.848),
             (.11,-1.020,.848),(.19,-1.020,.830),(.36,-1.020,.830),(.43,-1.014,.811)]
    tube("Bulkhead cable loom",route,.0075,rubber,12)
    for x,h in [(-.39,.848),(-.12,.848),(.27,.830)]:
        tube("Harness saddle",[(x-.007,-1.020,h),(x+.007,-1.020,h)],.0097,iron)
        # Return the saddle to the bulkhead on both sides of the cable.
        ring = [(x-.006,-1.024,h-.011),(x+.006,-1.024,h-.011),
                (x+.006,-1.024,h+.011),(x-.006,-1.024,h+.011)]
        panel(fixed,"Saddle mounting foot",[ring,[(a,-.994,c) for a,b,c in ring]],iron)
    for group, name in ((fixed,"Engine bay inner panels"),(moving,"Bonnet reinforcement")):
        bpy.ops.object.select_all(action='DESELECT')
        for obj in group:
            obj.select_set(True)
        bpy.context.view_layer.objects.active=group[0]
        bpy.ops.object.join()
        group[0].name=name
        pieces.append(group[0])
