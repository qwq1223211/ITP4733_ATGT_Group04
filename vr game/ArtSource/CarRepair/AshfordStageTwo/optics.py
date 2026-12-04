"""Ashford serviceable optics. Inputs use vehicle X/right, Y/up, Z/forward, metres."""
import math
import re
import struct
import zlib
from collections import defaultdict
from pathlib import Path

import bpy
from mathutils import Vector


TEXTURE = (Path(__file__).resolve().parents[3] / "Assets" / "AshfordStageTwo" /
           "Textures" / "AshfordLampFlutes.png")
# sRGB colour, metallic, smoothness, alpha
FINISH = {
    "LampClearFlutedGlass": ((.78, .88, .91), 0, .92, .22),
    "LampAmberFlutedGlass": ((1, .42, .045), 0, .86, .66),
    "LampRedFlutedGlass": ((.80, .024, .032), 0, .86, .68),
    "LampReverseFlutedGlass": ((.88, .92, .89), 0, .86, .41),
    "LampReflectorAlloy": ((.83, .86, .87), .84, .81, 1),
    "LampBrightBezel": ((.55, .59, .60), .78, .73, 1),
    "LampBlackHousing": ((.115, .122, .123), .10, .37, 1),
    "LampSealRubber": ((.056, .061, .062), 0, .24, 1),
    "LampBulbCapsule": ((.94, .85, .62), .18, .70, 1),
    "LampContactBrass": ((.68, .51, .27), .68, .60, 1),
    "LampAmberBacking": ((.72, .245, .020), .53, .60, 1),
    "LampRedBacking": ((.51, .023, .032), .50, .63, 1),
}


def group(name):
    if name.startswith(("LampFront", "LampRear")):
        return name.split("_", 1)[0]
    part = re.fullmatch(r"Body_([LR])(CornerLens|HeadlightLens([01])|TailLens[0-3][01]|TailLampGasket)", name)
    if not part:
        return None
    side, role, index = part.groups()
    if role == "CornerLens":
        return f"LampFront{side}CornerGlass"
    if role.startswith("Headlight"):
        return f"LampFront{side}{('Inner','Outer')[int(index)]}Glass"
    return f"LampRear{side}" + ("Glass" if role.startswith("TailLens") else "")


def flute_texture():
    """Moulded glass zones use vertical prisms, with staggered lower diffusion bands."""
    width, height = 512, 320
    raw = bytearray()
    for j in range(height):
        v = 1 - (j + .5) / height
        row = min(5, int(v * 6))
        raw.append(0)
        for i in range(width):
            u = (i + .5) / width
            phase = u * (16 if row >= 3 else 22) + (row % 2) * .27
            if row <= 1:
                phase += .35 * (1 - min(1, abs(u - .5) * 3)) * (v * 6 - row)
            dx = .48 * math.sin(2 * math.pi * phase) + .09 * math.sin(4 * math.pi * phase)
            dy = .17 * math.sin(2 * math.pi * v * 6) + .06 * math.sin(2 * math.pi * v * 32)
            # Narrow horizontal mould divisions between separately aimed prism fields.
            dy += .28 * math.sin(2 * math.pi * v * 6) * math.cos(math.pi * v * 6) ** 24
            norm = math.sqrt(1 + dx * dx + dy * dy)
            raw.extend(round(127.5 * (1 + c / norm)) for c in (dx, dy, 1))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">2I5B", width, height, 8, 2, 0, 0, 0))
           + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))
    TEXTURE.parent.mkdir(parents=True, exist_ok=True)
    if not TEXTURE.exists() or TEXTURE.read_bytes() != png:
        TEXTURE.write_bytes(png)
    image = bpy.data.images.load(str(TEXTURE), check_existing=True)
    image.colorspace_settings.name = "Non-Color"
    image.pack()
    return image


def materials():
    image = flute_texture()
    result = {}
    for name, (rgb, metal, gloss, alpha) in FINISH.items():
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        linear = tuple(c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in rgb)
        mat.diffuse_color = (*linear, alpha)
        mat.metallic = metal
        mat.roughness = 1 - gloss
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        for key, value in (("Base Color", (*linear, 1)), ("Metallic", metal),
                           ("Roughness", 1 - gloss), ("Alpha", alpha)):
            bsdf.inputs[key].default_value = value
        if alpha < 1:
            texture = mat.node_tree.nodes.new("ShaderNodeTexImage")
            texture.image = image
            normal = mat.node_tree.nodes.new("ShaderNodeNormalMap")
            normal.inputs["Strength"].default_value = .70
            mat.node_tree.links.new(texture.outputs["Color"], normal.inputs["Color"])
            mat.node_tree.links.new(normal.outputs["Normal"], bsdf.inputs["Normal"])
            mat.surface_render_method = "DITHERED"
            mat.use_backface_culling = True
        result[name] = mat
    return result


def rounded(cx, cy, w, h, r, horizontal_steps=4):
    """Evenly spaced perimeter points on each side give the end wrap adequate tessellation."""
    points = []
    corners = ((1, -1, -90), (1, 1, 0), (-1, 1, 90), (-1, -1, 180))
    for index, (sx, sy, angle) in enumerate(corners):
        x, y = cx + sx * (w / 2 - r), cy + sy * (h / 2 - r)
        for step in range(4):
            a = math.radians(angle + 30 * step)
            points.append((x + r * math.cos(a), y + r * math.sin(a)))
        xx, yy, start = corners[(index + 1) % 4]
        a = math.radians(start)
        end = (cx + xx * (w / 2 - r) + r * math.cos(a), cy + yy * (h / 2 - r) + r * math.sin(a))
        sx, sy = points[-1]
        count = horizontal_steps if index % 2 else 4
        for step in range(1,count):
            t = step/count
            points.append((sx + t * (end[0] - sx), sy + t * (end[1] - sy)))
    return points


class Parts:
    """One authoring mesh per removable assembly and material."""
    def __init__(self):
        self.buffers = defaultdict(lambda: ([], [], []))

    def patch(self, group_name, material, vertices, faces, smooth=False):
        vv, ff, ss = self.buffers[group_name, material]
        offset = len(vv)
        vv.extend((x, -z, y) for x, y, z in vertices)
        ff.extend(tuple(i + offset for i in f) for f in faces)
        ss.extend([smooth] * len(faces))

    def loft(self, name, material, rows, ends=False, loop=False, smooth=False):
        n = len(rows[0])
        faces = []
        for a in range(len(rows) if loop else len(rows) - 1):
            b = (a + 1) % len(rows)
            for i in range(n):
                j = (i + 1) % n
                faces.append((a*n+i, a*n+j, b*n+j, b*n+i))
        if ends:
            faces.extend([tuple(reversed(range(n))), tuple(range((len(rows)-1)*n, len(rows)*n))])
        self.patch(name, material, [p for row in rows for p in row], faces, smooth)

    def finish(self, mats):
        for (assembly, mat), (vertices, faces, smooth) in self.buffers.items():
            name = assembly + "_" + mat.removeprefix("Lamp")
            mesh = bpy.data.meshes.new(name)
            mesh.from_pydata(vertices, [], faces)
            mesh.update()
            ob = bpy.data.objects.new(name, mesh)
            bpy.context.scene.collection.objects.link(ob)
            mesh.materials.append(mats[mat])
            for poly, value in zip(mesh.polygons, smooth):
                poly.use_smooth = value
            mesh.set_sharp_from_angle(angle=math.radians(46))


def seat_headlamp_back(ob):
    # The approved lens is lofted in nine-vertex cross sections. The first
    # and last points form its rear wall, immediately next to each rolled lip.
    # At the rounded ends that lip rolled behind the original flat rear wall.
    vertices = ob.data.vertices
    for start in range(0,len(vertices),9):
        for rear, lip in ((start,start+1),(start+8,start+7)):
            vertices[rear].co.y = max(vertices[rear].co.y,vertices[lip].co.y+.0015)
    ob.data.update()


def finish_lens(ob, mat):
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    coords = [v.co for v in ob.data.vertices]
    x0, x1 = min(v.x for v in coords), max(v.x for v in coords)
    y0, y1 = min(v.z for v in coords), max(v.z for v in coords)
    layer = ob.data.uv_layers.active or ob.data.uv_layers.new(name="OpticalUV")
    for loop in ob.data.loops:
        p = coords[loop.vertex_index]
        layer.data[loop.index].uv = ((p.x - x0) / (x1 - x0), (p.z - y0) / (y1 - y0))


def depth_sampler(ob, rear=False):
    coords = [v.co for v in ob.data.vertices]
    lo, hi = min(v.x for v in coords) + .0001, max(v.x for v in coords) - .0001
    low, high = min(v.z for v in coords) + .0001, max(v.z for v in coords) - .0001
    sign = -1 if rear else 1
    def sample(x, y):
        # Cast from outside against the approved curved gasket or fascia face.
        x = min(hi, max(lo, x))
        y = min(high, max(low, y))
        for yy in (y, .5*(high + low)):
            hit, loc, _, _ = ob.ray_cast((x, -3*sign, yy), (0, sign, 0))
            if hit:
                return -loc.y
        raise ValueError(f"Missing optical envelope on {ob.name} at {x}, {y}")
    return sample


def blank(cx, cy, w, h, radius, z, depth=0, horizontal_steps=4):
    return [(x, y, z(x, y) + depth) for x, y in rounded(cx, cy, w, h, radius,horizontal_steps)]


def turned(parts, group_name, material, cx, cy, profile, n=20):
    rows = [[(cx + r*math.cos(i*math.tau/n), cy + r*math.sin(i*math.tau/n), z)
             for i in range(n)] for r, z in profile]
    parts.loft(group_name, material, rows, ends=True, smooth=True)


def front_bowl(parts, group_name, cx, cy, w, h, surface, depth, backing):
    rim = blank(cx, cy, w, h, min(.011, w*.16), surface, .0072)
    back = surface(cx, cy) - depth
    bore = min(.012, w*.16)
    vectors = [(x-cx, y-cy) for x, y, z in rim]
    angles = [math.atan2(y, x) for x, y in vectors]
    # The rectangular aperture transitions to concentric elliptic inner sections.
    # Each facet has a distinct optical normal. The deepest ring receives the bulb.
    rows = []
    for t in (1, .92, .77, .58, .37, .17, 0):
        row = []
        for (x, y, z), a in zip(rim, angles):
            xx = cx + (x-cx)*t + bore*(1-t)*math.cos(a)
            yy = cy + (y-cy)*t + bore*(1-t)*math.sin(a)
            row.append((xx, yy, back + (z - back) * (t * (.26 + .74*t))))
        rows.append(row)
    parts.loft(group_name, backing, rows)
    # Exterior casing, lip return, bulb retaining collar, stepped quartz capsule and nose cap.
    parts.loft(group_name, "LampBlackHousing", [
        [(cx + (x-cx)*.26, cy + (y-cy)*.34, back-.004) for x,y,z in rim],
        [(cx + (x-cx)*.80, cy + (y-cy)*.82, z - depth*.69) for x,y,z in rim],
        [(x, y, z-.004) for x,y,z in rim], rim, rows[1]], smooth=True)
    turned(parts, group_name, "LampBrightBezel", cx, cy,
           [(bore*1.22, back-.004), (bore*1.22, back+.003), (bore*.82, back+.005)])
    turned(parts, group_name, "LampBulbCapsule", cx, cy,
           [(bore*.66, back+.004), (bore*.63, back+.016), (bore*.46, back+.023), (bore*.14, back+.025)])
    turned(parts, group_name, "LampBrightBezel", cx, cy,
           [(bore*.58, back+.019), (bore*.50, back+.024), (bore*.17, back+.026)])
    for dx in (-1, 1):
        x = cx + dx*w*.32
        y = cy - h*.42
        z = surface(x,y) + .0074
        turned(parts, group_name, "LampBrightBezel", x, y, [(.0025,z-.002), (.0025,z), (.0017,z+.0008)], 8)


def front(parts, mats, side, sign):
    tag = "LampFront" + side
    pocket = bpy.data.objects[f"Body_{side}LampPocket"]
    surface = depth_sampler(pocket)
    # Each aperture cuts through the entire fascia. The Stage 1 solid pocket used to
    # span the whole bank and would otherwise occlude the recessed optics.
    for j, (cx, outer_low, outer_high, label) in enumerate((
            (.457, .352, .5595, "Inner"), (.662, .5595, .7655, "Outer"),
            (.8005, .7655, .840, "Corner"))):
        corner = j == 2
        w, h, cy = (.065, .172, .7138) if corner else (.190, .131, .7305)
        x = sign*cx
        cc = sign*(outer_high+outer_low)/2
        assembly = tag + label
        casing = tag + "Frame"
        outer = blank(cc,.715,outer_high-outer_low,.191,.004,surface)
        throat = blank(x,cy,w-.002,h-.002,.009,surface,.0008)
        parts.loft(casing, "LampBlackHousing", [
            [(a,b,c-.023) for a,b,c in outer], outer, throat,
            [(a,b,c-.013) for a,b,c in throat]], loop=True)
        bezel_w, bezel_h = (w+.002,h+.003) if corner else (.201,.155)
        parts.loft(assembly, "LampBrightBezel" if not corner else "LampSealRubber", [
            blank(x,cy,bezel_w,bezel_h,.009,surface,.001),
            blank(x,cy,bezel_w-.002,bezel_h-.002,.008,surface,.0057),
            blank(x,cy,w+.001,h+.001,.008,surface,.0073),
            blank(x,cy,w-.003,h-.003,.007,surface,.0048)], loop=True)
        face = bpy.data.objects[f"Body_{side}CornerLens" if corner else f"Body_{side}HeadlightLens{j}"]
        if corner:
            outer_face = depth_sampler(face)
            bowl_surface = lambda xx, yy: outer_face(xx, yy) - .013
        else:
            bowl_surface = surface
        front_bowl(parts, assembly, x,cy,w-.006,h-.006,bowl_surface,.041 if corner else .056,
                   "LampAmberBacking" if corner else "LampReflectorAlloy")
        if not corner:
            seat_headlamp_back(face)
        finish_lens(face, mats["LampAmberFlutedGlass" if corner else "LampClearFlutedGlass"])
        if not corner:
            bpy.data.objects.remove(bpy.data.objects[f"Body_{side}HeadlightBezel{j}"], do_unlink=True)
    bpy.data.objects.remove(pocket, do_unlink=True)


def receiver(parts):
    """The keyed shroud opens toward the loose plug. Datum 15 lies on its mouth plane."""
    name = "LampFrontLReceiver"
    base = Vector((-.457, .791, 1.897))
    axis = Vector((.093, 0, -.013)).normalized()
    up = Vector((0, 1, 0))
    across = up.cross(axis)
    def section(station, width, height, radius):
        return [tuple(base + axis*station + across*x + up*y) for x,y in rounded(0,0,width,height,radius)]
    parts.loft(name, "LampBlackHousing", [section(-.033,.034,.024,.004),
               section(-.028,.040,.031,.005), section(-.002,.041,.031,.004),
               section(0,.039,.030,.004), section(0,.031,.022,.003),
               section(-.019,.030,.021,.003)], loop=False)
    back_plate = section(-.033,.034,.024,.004)
    parts.patch(name, "LampBlackHousing", back_plate, [tuple(reversed(range(len(back_plate))))])
    # Blind keyed recess and two brass contacts, 5 mm below the protective mouth.
    back = section(-.019, .030, .021, .003)
    parts.patch(name, "LampSealRubber", back, [tuple(range(len(back)))])
    for offset in (-.007,.007):
        rows = [[tuple(base + axis*z + across*(offset+x) + up*y)
                 for x,y in rounded(0,0,.004,.0018,.0004)] for z in (-.020,-.005)]
        parts.loft(name,"LampContactBrass",rows,ends=True)
    latch_ridge = [[tuple(base + axis*z + up*.016 + across*x + up*y)
                    for x,y in rounded(0,0,.015,.004,.001)] for z in (-.013,-.005)]
    parts.loft(name,"LampBrightBezel",latch_ridge,ends=True)
    # Three formed sections climb forward of the radiator tie before turning
    # rearward above its top edge to carry the fixed connector.
    rows = []
    for cx,cy,cz,ww,hh in ((-.457,.735,1.929,.032,.030),(-.469,.751,1.925,.030,.024),
                            (-.490,.785,1.920,.026,.020),(-.496,.791,1.907,.026,.019),
                            (-.496,.791,1.897,.026,.019)):
        rows.append([(cx+x,cy+y,cz) for x,y in rounded(0,0,ww,hh,.004)])
    parts.loft(name,"LampBlackHousing",list(reversed(rows)),ends=True,smooth=True)
    # A steel angle remains on the radiator tie when the inner lamp is pulled.
    # Its attachment surface follows the approved pressed-steel tie at this station.
    tie = bpy.data.objects["BIW_Radiator_tie"]
    def tie_height(x,z):
        hit, location, _, _ = tie.ray_cast((x,-z,1.0),(0,0,-1))
        if not hit:
            raise ValueError("Missing receiver mounting surface on radiator tie")
        return location.z
    bracket = []
    for z in (1.897,1.906):
        outer, heel = -.523, -.498
        bracket.append([(outer,tie_height(outer,z)-.0003,z),
                        (heel,tie_height(heel,z)-.0003,z),(heel,.785,z),
                        (heel-.0018,.785,z),(heel-.0018,tie_height(heel-.0018,z)+.0015,z),
                        (outer,tie_height(outer,z)+.0015,z)])
    parts.loft(name,"LampBrightBezel",bracket,ends=True)
    bolt_x, bolt_z = -.516, 1.9015
    seat = tie_height(bolt_x,bolt_z)
    rows = [[(bolt_x + r*math.cos(i*math.tau/6),seat+h,bolt_z - r*math.sin(i*math.tau/6))
             for i in range(6)] for r,h in ((.002,-.003),(.002,.0015),(.004,.0015),(.004,.004))]
    parts.loft(name,"LampBrightBezel",rows,ends=True)


def rear(parts, mats, side, sign):
    assembly = "LampRear"+side
    gasket = bpy.data.objects[f"Body_{side}TailLampGasket"]
    gasket.data.materials.clear()
    gasket.data.materials.append(mats["LampSealRubber"])
    surface = depth_sampler(gasket, rear=True)
    # A continuous pressed retaining rim follows the rear panel around the quarter.
    cx = sign*.5965
    rear_frame = [
        blank(cx,.756,.482,.157,.012,surface,-.0003,32),
        blank(cx,.756,.480,.155,.011,surface,-.0018,32),
        blank(cx,.756,.474,.149,.009,surface,-.0018,32),
        blank(cx,.756,.473,.148,.009,surface,-.0004,32)]
    parts.loft(assembly, "LampBrightBezel", list(reversed(rear_frame)), loop=True)
    for i, (lo, hi, glass, backing) in enumerate((
            (.361,.439,"LampReverseFlutedGlass","LampReflectorAlloy"),
            (.445,.580,"LampRedFlutedGlass","LampRedBacking"),
            (.586,.717,"LampRedFlutedGlass","LampRedBacking"),
            (.723,.832,"LampAmberFlutedGlass","LampAmberBacking"))):
        for j, (low, high) in enumerate(((.683,.751),(.757,.829))):
            lens = bpy.data.objects[f"Body_{side}TailLens{i}{j}"]
            finish_lens(lens, mats[glass])
            # Embossed reflector facets sit between gasket and coloured lens.
            # Each four-sided cell differs in normal, so reflections move across it.
            vertices, faces = [], []
            count = max(5, round((hi-lo)/.012))
            for col in range(count):
                for row in range(4):
                    a = lo+.003+(hi-lo-.006)*col/count
                    b = lo+.003+(hi-lo-.006)*(col+1)/count
                    c = low+.003+(high-low-.006)*row/4
                    d = low+.003+(high-low-.006)*(row+1)/4
                    start = len(vertices)
                    xy = [(a,c),(b,c),(b,d),(a,d),((a+b)/2,(c+d)/2)]
                    vertices.extend((sign*x,y,surface(sign*x,y)-(.0037 if k==4 else .0011))
                                    for k,(x,y) in enumerate(xy))
                    for k in range(4):
                        tri = (start+k,start+(k+1)%4,start+4)
                        faces.append(tuple(reversed(tri)) if sign==1 else tri)
            parts.patch(assembly,backing,vertices,faces)


def build():
    """Run once on the registered Stage 1 scene. No other bodywork is edited."""
    mats = materials()
    parts = Parts()
    for side, sign in (("L",-1),("R",1)):
        front(parts,mats,side,sign)
        rear(parts,mats,side,sign)
    receiver(parts)
    parts.finish(mats)
    bpy.context.view_layer.update()
