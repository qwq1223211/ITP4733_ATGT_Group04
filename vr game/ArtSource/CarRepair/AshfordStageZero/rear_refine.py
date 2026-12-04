"""Ashford rear light panel, quarter transitions and deck edge, in authoring metres."""

import math


def refine_rear():
    def blend(lo, hi, value):
        t = max(0, min(1, (value - lo) / (hi - lo)))
        return t * t * (3 - 2 * t)

    def interpolate(value, points):
        for (lo, a), (hi, b) in zip(points, points[1:]):
            if value <= hi:
                return a + (b - a) * max(0, (value - lo) / (hi - lo))
        return points[-1][1]

    def edge_width(y):
        return interpolate(y, [(.27, .773), (.34, .793), (.43, .827),
                               (.57, .853), (.74, .862), (.85, .858),
                               (.92, .850), (1.02, .823)]) - .007

    def rear_surface(x, y):
        # Elliptical ends bring the transverse pressing tangent to the quarter.
        width = edge_width(y)
        arc = max(0, min(1, (abs(x) - width + .112) / .112))
        roll = 1 - math.sqrt(max(0, 1 - arc * arc))
        face = -2.267 + .006 * (x / width) ** 2 + .016 * (1 - blend(.600, .634, y))
        return face + (-2.160 - face) * roll

    def remove_legacy(name):
        obj = bpy.data.objects.get(name)
        if obj:
            data = obj.data
            bpy.data.objects.remove(obj, do_unlink=True)
            if not data.users:
                bpy.data.meshes.remove(data)

    for name in ('Body_RearLightPanel', 'Deck_TrailingReturn'):
        remove_legacy(name)
    for side in ('L', 'R'):
        remove_legacy('Body_' + side + 'RearCornerReturn')
        remove_legacy('Body_' + side + 'TailLampGasket')
        for i in range(4):
            for j in range(2):
                remove_legacy(f'Body_{side}TailLens{i}{j}')

    # Move matching aft stations on the deck, crown and side skin together.
    # The cargo tub, deck ribs and hinge points are forward of this formed edge.
    for name in ('Body_RearQuarterL', 'Body_RearQuarterR',
                 'Body_RearQuarterCrownL', 'Body_RearQuarterCrownR', 'Deck_OuterPressing'):
        obj = bpy.data.objects[name]
        side_skin = 'Quarter' in name and 'Crown' not in name
        deck = name.startswith('Deck')
        # Both halves of each sheet receive the same displacement as its visible skin.
        vertices = obj.data.vertices
        half = len(vertices) // 2
        for i in range(half):
            v = vertices[i]
            x, back, y = v.co
            end = -2.251 if deck else -2.258
            weight = blend(2.060, -end, back)
            if weight == 0:
                continue
            gain = 1 if side_skin else (0 if deck else blend(.731, edge_width(.975) - .027, abs(x)))
            dx = math.copysign(.027 * gain, x)
            dip = 0 if side_skin else .006 * (1 - gain)
            # The terminal edge of the top sheet rolls down into the rear face.
            finish = -2.160 if side_skin else rear_surface(x + dx, y - dip) + .016 * (1 - gain)
            shift = Vector(xyz((dx * weight, -dip * weight, (finish - end) * weight)))
            v.co += shift
            vertices[i + half].co += shift
        obj.data.update()

    def outline(x0, x1, y0, y1, radius, long_steps=24):
        # Straight runs are sampled too, so even a long lens follows the curved steel.
        result = []
        corners = ((x1-radius, y0+radius, -90), (x1-radius, y1-radius, 0),
                   (x0+radius, y1-radius, 90), (x0+radius, y0+radius, 180))
        for i, (cx, cy, start) in enumerate(corners):
            for j in range(5):
                a = math.radians(start + 90*j/4)
                result.append((cx + radius*math.cos(a), cy + radius*math.sin(a)))
            nx, ny, na = corners[(i+1) % 4]
            a = math.radians(na)
            ex, ey = nx + radius*math.cos(a), ny + radius*math.sin(a)
            sx, sy = result[-1]
            divisions = long_steps if i % 2 else 4
            for j in range(1, divisions):
                t = (1 - math.cos(math.pi*j/divisions)) / 2
                result.append((sx+(ex-sx)*t, sy+(ey-sy)*t))
        return result

    def bridge(faces, start, end, count):
        for i in range(count):
            j = (i+1) % count
            faces.append((start+i, start+j, end+j, end+i))

    # A single, continuous pressed sheet: mouth radius, sloping draw walls,
    # bottom radius and mounting floor. Its reverse face follows the actual draw.
    rings = []
    specs = [(.851, .600, .872, .010, 0), (.844, .604, .871, .012, 0),
             (.831, .610, .870, .014, 0), (.808, .614, .869, .016, 0),
             (.780, .618, .868, .018, 0), (.737, .620, .867, .020, 0),
             (.640, .624, .865, .023, 0), (.495, .629, .861, .026, 0),
             (.362, .634, .854, .031, 0),
             (.341, .639, .850, .024, 0), (.333, .642, .847, .022, .003),
             (.310, .657, .832, .017, .048), (.304, .661, .828, .015, .053),
             (.297, .664, .825, .013, .054)]
    for index, (half_width, low, high, radius, depth) in enumerate(specs):
        ring = []
        for x, y in outline(-half_width, half_width, low, high, radius):
            if index == 0:
                x *= edge_width(y) / half_width
            ring.append((x, y, rear_surface(x, y) + depth))
        rings.append(ring)
    count = len(rings[0])
    vertices = [p for ring in rings for p in ring]
    faces = []
    for i in range(len(rings)-1):
        bridge(faces, i*count, (i+1)*count, count)
    center = len(vertices)
    vertices.append((0, .745, rear_surface(0, .745) + specs[-1][-1]))
    for i in range(count):
        faces.append((center, center-count+i, center-count+(i+1)%count))
    n = len(vertices)
    vertices += [(x, y, z+.003) for x, y, z in vertices]
    faces += [tuple(n+j for j in reversed(face)) for face in faces]
    bridge(faces, 0, n, count)
    mesh('Body_RearLightPanel', vertices, faces, 'clay', True)

    # The separate deck trailing skin and fixed cheeks have a 5 mm shut line.
    # Read the actual terminal row of each top skin to seat the return precisely.
    for label, side in (('Deck', 0), ('L', -1), ('R', 1)):
        name = 'Deck_OuterPressing' if not side else 'Body_RearQuarterCrown' + label
        source = bpy.data.objects[name].data.vertices
        edge = sorted([(v.co.x, v.co.z, -v.co.y) for v in list(source)[:9 if not side else 4]])
        # Crown stations run inwards. At their outer edge the final side station
        # supplies the true tangent and belt height.
        x_low, x_high = edge[0][0], edge[-1][0]
        rows = []
        for i in range(49 if not side else 19):
            t = (1-math.cos(math.pi*i/(48 if not side else 18))) / 2
            x = x_low + (x_high-x_low)*t
            top = interpolate(x, [(a,b) for a,b,c in edge])
            lip = interpolate(x, [(a,c) for a,b,c in edge])
            tip = blend(.727, max(abs(x_low), abs(x_high)), abs(x)) if side else 0
            row = []
            for step, fall in ((0, 0), (.32,.002), (.64,.006), (.86,.012),
                               (1,.019), (1,.026), (1,top-.876)):
                y = top-fall
                # Flare the fixed cheek as it descends, like the quarter skin.
                xx = x + side*tip*(edge_width(y)-edge_width(top))
                zz = rear_surface(xx, y)
                row.append((xx, y, lip + step*(zz-lip)))
            rows.append(row)
        closed_grid('Deck_TrailingReturn' if not side else f'Body_{label}RearCornerReturn',
                    rows, (0, -.002, .003), 'clay')

    def lamp_piece(name, x0, x1, low, high, radius, profile, side, material):
        # Front and rear faces are ruled strips. The end segments remain on the
        # same swept surface as the gasket instead of bridging the corner.
        rings = []
        for inset, stand in profile:
            ring = outline(x0+inset, x1-inset, low+inset, high-inset, max(.001, radius-inset),
                           18 if x1-x0 > .3 else 8)
            rings.append([(side*x, y, rear_surface(x,y)-stand) for x,y in ring])
        count = len(rings[0])
        vertices = [p for ring in rings for p in ring]
        faces = []
        for i in range(len(rings)-1):
            bridge(faces, i*count, (i+1)*count, count)
        for offset in (0, (len(rings)-1)*count):
            # Match columns at the same X on the opposing long runs. Short end
            # arcs collapse into single ribs and retain their rolled silhouette.
            coords = vertices[offset:offset+count]
            columns = {}
            for i,(x,y,z) in enumerate(coords):
                columns.setdefault(round(x, 7), []).append((y, offset+i))
            ordered = [sorted(items) for _,items in sorted(columns.items())]
            for a,b in zip(ordered, ordered[1:]):
                face = [a[0][1], b[0][1]]
                face += [j for _,j in b[1:]] if b is ordered[-1] else [b[-1][1]]
                face += [j for _,j in reversed(a[1:])] if a is ordered[0] else [a[-1][1]]
                face = tuple(dict.fromkeys(face))
                if len(face)==4:
                    faces.append(face)
                else:
                    # Split the rounded end cap around an interior point. A flat
                    # n-gon with several collinear end vertices triangulates poorly.
                    middle = len(vertices)
                    vertices.append(tuple(sum(vertices[j][k] for j in face)/len(face) for k in range(3)))
                    faces.extend((middle, j, face[(i+1)%len(face)]) for i,j in enumerate(face))
        mesh(name, vertices, faces, material, True)

    for side, sign in (('L',-1), ('R',1)):
        lamp_piece(f'Body_{side}TailLampGasket', .354, .839, .676, .836, .013,
                   [(0,-.001), (0,.007), (.003,.010)], sign, 'trim')
        for i,(lo,hi) in enumerate(((.361,.439), (.445,.580), (.586,.717), (.723,.832))):
            for j,(low,high) in enumerate(((.683,.751), (.757,.829))):
                lamp_piece(f'Body_{side}TailLens{i}{j}', lo,hi,low,high,.006,
                           [(0,.008), (0,.013), (.003,.017)],
                           sign, 'lamp' if i==0 else 'structure')
