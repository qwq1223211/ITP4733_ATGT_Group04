"""Rear door drop lights, fixed quarter lights, and their body-side rebates.

The authoring coordinates are lateral, up, longitudinal, in metres.
"""


def refine_glazing():
    low, high = .985, 1.435
    # The trailing corner rounds over the rear door hem before turning up to
    # the roof. Sample glass, sash and sail from the same styling stations.
    edge = [(0, -1.395), (.025, -1.407), (.060, -1.415), (.095, -1.417),
            (.135, -1.414), (.20, -1.401), (.32, -1.368), (.50, -1.309),
            (.70, -1.237), (.88, -1.172), (.96, -1.142), (1, -1.128)]

    def trailing(t):
        for (ta, za), (tb, zb) in zip(edge, edge[1:]):
            if t <= tb:
                return za + (zb - za) * max(0, (t - ta) / (tb - ta))
        return edge[-1][1]

    def division(t):
        return -.999 + .052 * t

    def remove_original(name):
        ob = bpy.data.objects[name]
        data = ob.data
        bpy.data.objects.remove(ob, do_unlink=True)
        if data.users == 0:
            bpy.data.meshes.remove(data)

    for tag, side in (('L', -1), ('R', 1)):
        door = 'DoorR' + tag + '_'
        biw = 'BIW_' + tag + '_C_'
        for name in ('SideGlass', 'GlassRunFront', 'GlassRunRear', 'GlassRunTop',
                     'BeltSeal', 'UpperHem'):
            remove_original(door + name)

        def point(t, z):
            # Both panes lie on one mildly crowned glass guide surface.
            u = (z - trailing(t)) / (-.345 - trailing(t))
            x = .805 - .123 * t + .005 * math.sin(math.pi * t) * math.sin(math.pi * u)
            return Vector((side * x, low + (high - low) * t, z))

        ts = [t for t, _ in edge]
        for fixed in (False, True):
            rows = []
            for t in ts:
                back, front = ((trailing(t), division(t) - .005) if fixed
                               else (division(t) + .005, -.345))
                rows.append([point(t, back + (front - back) * i / 8) for i in range(9)])
            name = 'FixedQuarterGlass' if fixed else 'MovingSideGlass'
            closed_grid(door + name, rows, (-side * .004, 0, 0), 'glass')

        def channel(name, path, half_width, metal=True):
            # A deep rubber mounting channel receives the glass edge. The
            # narrow, proud face is a separately shaded stainless insert.
            section = [(-1, -.006), (1, -.006), (1, .0025), (.78, .0045),
                       (.48, .0045), (.36, .0065), (-.36, .0065),
                       (-.48, .0045), (-.78, .0045), (-1, .0025)]
            points, faces = [], []
            n = len(section)
            for i, center in enumerate(path):
                axis = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
                normal = Vector((side, .273, 0))
                normal = (normal - axis * normal.dot(axis)).normalized()
                width_axis = axis.cross(normal).normalized()
                points.extend(center + width_axis * (w * half_width) + normal * d
                              for w, d in section)
                if i:
                    a = (i - 1) * n
                    for j in range(n):
                        k = (j + 1) % n
                        faces.append((a+j, a+k, a+n+k, a+n+j))
            faces.extend([tuple(reversed(range(n))), tuple(range(len(points)-n, len(points)))])
            ob = mesh(door + name, points, faces, 'trim', True)
            if metal:
                ob.data.materials.append(materials['rim'])
                for i in range(len(path)-1):
                    for j in (4, 5, 6):
                        ob.data.polygons[i*n+j].material_index = 1

        channel('DivisionChannel', [point(t, division(t)) for t in ts], .014)
        channel('GlassRunRear', [point(t, trailing(t)) for t in ts], .0115)
        channel('GlassRunFront', [point(t, -.345) for t in ts], .009)
        for t, name in ((0, 'BeltSeal'), (1, 'GlassRunTop')):
            path = [point(t, trailing(t) + (-.345 - trailing(t)) * i / 14)
                    for i in range(15)]
            channel(name, path, .010, metal=(t == 1))

        hem = []
        for z in (-1.400, -1.36, -1.00, -.67, -.345):
            rise = max(0, (-1.36-z) / .11) * .007
            hem.append([(side*x, y+rise, z) for x, y in
                        ((.804, .981), (.817, .986), (.833, .980), (.837, .972))])
        closed_grid(door + 'UpperHem', hem, (0, -.007, 0), 'clay')

        # Keep the closed hat, doubled flanges and sheet gauges of Stage 0.
        # Narrow the lower crown inside the extended quarter light; the foot
        # still laps the existing dogleg and the roof end meets its former rail.
        widths = [.224, .223, .199, .182, .170, .155]
        offsets = [.005, .015, .021, .017, .008, 0]
        # As the outer sail turns toward the backlight, the hat crown runs
        # inside the painted skin and lands on the inner side of the roof rail.
        insets = [0, .024, .033, .037, .041, .044]
        path = []
        for (y, z, x, _), width, shift, inset in zip(stations['C'], widths, offsets, insets):
            setback = .045 if y < .84 else .031 if y < 1.32 else .021
            path.append((y - (.027 if y > 1.40 else 0), z - shift, x - setback - inset, width))
        for label, section, mat in (('Outer', gauge(outer, .002), 'clay'),
                                    ('Inner', gauge(inner, -.0018), 'structure')):
            remove_original(biw + label)
            shell_section(biw + label, path, side, section, mat)

        remove_original(biw + 'glazing_rebate')
        rows = []
        cross = [(0, 0), (.11, .003), (.32, .012), (.63, .014), (.86, .007), (1, 0)]
        for y in sorted({.982, 1.460, *(low + (high-low)*t for t in ts)}):
            t = min(1, max(0, (y-low) / (high-low)))
            s = (y-.982) / (1.460-.982)
            x = .809 - .123*t - .007*max(0, (y-high)/.025)
            z = trailing(t) - .004
            xf = .689 + (.625-.689)*s
            yf = 1.033 + (1.467-1.033)*s
            zf = -1.790 + (-1.280+1.790)*s
            rows.append([(side * (x + (xf-x)*u + crown), y + (yf-y)*u, z + (zf-z)*u)
                         for u, crown in cross])
        # Turn the foot downward/outward into the quarter-panel crown.
        foot = [(x+side*(.015+.004*u), y-.014, z-.002)
                for (x,y,z), (u,_) in zip(rows[0], cross)]
        closed_grid(biw + 'glazing_rebate', [foot] + rows, (-side*.004, -.001, 0), 'clay')

        # Carry the existing rolled aperture flange with the new sash shape.
        flange = bpy.data.objects['BIW_Rear_opening_flange_' + str(side)]
        for vertex in flange.data.vertices:
            _, by, y = vertex.co
            z = -by
            t = min(1, max(0, (y-low)/(high-low)))
            blend = min(1, max(0, (-z-1.03)/.10)) * min(1, max(0, (y-.875)/.110))
            vertex.co.y -= blend * (trailing(t) - (-1.36+.207*t))
        flange.data.update()

    # The backlight header terminates against the inboard C reinforcement.
    # Draw both end tabs under the sail skin while retaining the centre bow.
    header = bpy.data.objects['BIW_Backlight_header']
    for vertex in header.data.vertices:
        x = vertex.co.x
        inset = .045 * max(0, (abs(x) - .55) / (.683 - .55))
        vertex.co.x -= math.copysign(inset, x)
    header.data.update()
