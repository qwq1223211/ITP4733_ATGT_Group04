"""Interior and jamb hardware for the approved Ashford Stage 0 door skins.

Build on an open Stage 0 scene. All dimensions below are in Blender metres.
Profiles use (outboard, rearward, up) and are mirrored onto the two sides.
"""
import math
import bmesh
import bpy
from mathutils import Vector
from mathutils.geometry import tessellate_polygon
from mathutils.bvhtree import BVHTree

TAU = math.tau
DOORS = ("FL", "FR", "RL", "RR")
PIVOTS = {key: ((-1 if key[1] == "L" else 1) * .798,
                -.752 if key[0] == "F" else .347, .650) for key in DOORS}
MATERIALS = {
    "Door Petrol vinyl": ((.055, .111, .116), .49, 0),
    "Door Woven teal cloth": ((.123, .216, .216), .84, 0),
    "Door Deep teal welting": ((.025, .058, .062), .54, 0),
    "Door Grained kick vinyl": ((.034, .061, .065), .70, 0),
    "Door Satin nickel": ((.54, .60, .59), .25, .82),
    "Door Dark bakelite": ((.022, .026, .024), .25, .04),
    "Door Graphite EPDM": ((.025, .029, .027), .77, 0),
    "Door Zinc hardware": ((.29, .32, .31), .39, .73),
    "Door Case black": ((.057, .066, .065), .43, .57),
}
VINYL, CLOTH, WELT, KICK, NICKEL, BAKELITE, RUBBER, ZINC, BLACK = MATERIALS


def _materials():
    for name, (color, roughness, metallic) in MATERIALS.items():
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        mat.diffuse_color = (*color, 1)
        mat.roughness, mat.metallic = roughness, metallic
        mat.use_nodes = True
        shader = mat.node_tree.nodes.get("Principled BSDF")
        shader.inputs["Base Color"].default_value = (*color, 1)
        shader.inputs["Roughness"].default_value = roughness
        shader.inputs["Metallic"].default_value = metallic


def group(name):
    if name.startswith("Body_Door"):
        return name.split("__")[0]
    if len(name) < 8 or name[:4] != "Door" or name[4:6] not in DOORS or name[6] != "_":
        return None
    prefix, part = name.split("_", 1)
    if "__" in part:
        return prefix + "_" + part.split("__")[0]
    if part in ("SideGlass", "MovingSideGlass"):
        return prefix + "_Glass"
    if part == "FixedQuarterGlass":
        return prefix + "_QuarterGlass"
    if part.startswith("Mirror"):
        return prefix + "_Mirror"
    if part == "Pull":
        return prefix + "_OuterHandle"
    return prefix + "_Panel"


def _mesh(name, rings, material, cyclic=False, smooth=True, cap=True):
    """Join matching sections, triangulating concave caps before export."""
    verts = [Vector(p) for ring in rings for p in ring]
    width = len(rings[0])
    count = len(rings)
    faces = []
    for i in range(count if cyclic else count-1):
        base = width*i
        nxt = width*((i+1) % count)
        for j in range(width):
            k = (j+1) % width
            faces.append((base+j, base+k, nxt+k, nxt+j))
    if cap and not cyclic:
        for offset in (((count-1)*width,) if cap=="end" else (0, (count-1)*width)):
            face = verts[offset:offset+width]
            faces.extend(tuple(offset+i for i in triangle) for triangle in tessellate_polygon([face]))
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.update()
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-7)
    bmesh.ops.dissolve_degenerate(bm, edges=list(bm.edges), dist=1e-8)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(data)
    bm.free()
    ob = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(ob)
    data.materials.append(bpy.data.materials[material])
    if smooth:
        for face in data.polygons:
            face.use_smooth = True
        data.set_sharp_from_angle(angle=math.radians(42))
    return ob


def _tube(name, path, radius, material, loop=False, count=10):
    rings = []
    for i, p in enumerate(path):
        p = Vector(p)
        last = Vector(path[(i-1) % len(path)] if loop or i else path[0])
        nxt = Vector(path[(i+1) % len(path)] if loop or i+1 < len(path) else path[-1])
        axis = (nxt-last).normalized()
        ref = Vector((1,0,0)) if abs(axis.x) < .90 else Vector((0,1,0))
        u = (ref-axis*axis.dot(ref)).normalized()
        v = axis.cross(u)
        rings.append([p + radius*(u*math.cos(TAU*k/count)+v*math.sin(TAU*k/count))
                      for k in range(count)])
    return _mesh(name, rings, material, cyclic=loop)


def _rounded(points, radius, steps=5):
    result = []
    pts = [Vector(p) for p in points]
    for i, p in enumerate(pts):
        v = pts[i-1]-p
        w = pts[(i+1) % len(pts)]-p
        a = p+v.normalized()*min(radius, .42*v.length)
        b = p+w.normalized()*min(radius, .42*w.length)
        for k in range(steps):
            t = k/(steps-1)
            result.append((1-t)**2*a+2*t*(1-t)*p+t*t*b)
    return result


def _between(z, stations):
    for (a, u), (b, v) in zip(stations, stations[1:]):
        if z <= b:
            return u+(v-u)*max(0,(z-a)/(b-a))
    return stations[-1][1]


def control_datums(key):
    """Centre lines of working inside controls, in their closed-door positions."""
    s = -1 if key[1]=="L" else 1
    y = -.706 if key[0]=="F" else .409
    return {"WindowCrank": (s*.742,y+.134,.713),
            "InsideRelease": (s*.747,y+.214,.818)}


class Door:
    def __init__(self, key):
        self.key = key
        self.name = "Door"+key
        self.side = -1 if key[1]=="L" else 1
        self.front = key[0]=="F"
        self.lead = -.706 if self.front else .409
        self.trail = .241 if self.front else 1.218

    def point(self, x, y, z):
        return (self.side*x, y, z)

    def bound(self,z):
        if self.front:
            return self.trail
        return _between(z,[(.40,.925),(.48,.944),(.57,.982),(.64,1.030),
                           (.70,1.094),(.76,1.170),(.81,1.209),(.96,self.trail)])

    def outline(self, low, high, inset=0):
        ys = [low]+[v for v in (.48,.57,.64,.70,.76,.81) if low < v < high]+[high]
        points = [(self.lead+inset,low),(self.lead+inset,high)]
        points.extend((self.bound(z)-inset,z) for z in reversed(ys))
        return _rounded(points,.023)

    def panel(self, part, outline, sections, material):
        cy = (min(p[0] for p in outline)+max(p[0] for p in outline))/2
        cz = (min(p[1] for p in outline)+max(p[1] for p in outline))/2
        rings = [[self.point(x,cy+(p[0]-cy)*scale_y,cz+(p[1]-cz)*scale_z)
                  for p in outline] for x,scale_y,scale_z in sections]
        return _mesh(self.name+"_"+part,rings,material)

    def rail(self, part, points, radius, mat, loop=False, count=10):
        return _tube(self.name+"_"+part,[self.point(*p) for p in points],
                     radius,mat,loop,count)

    def turned(self,part,y,z,profile,material,steps=24):
        return _mesh(self.name+"_"+part,[[self.point(x,y+r*math.cos(TAU*i/steps),
                    z+r*math.sin(TAU*i/steps)) for i in range(steps)] for x,r in profile],material)

    def lever(self,part,path,material):
        """Cast handle. Sections give two different radii across its tapered arm."""
        rings = []
        for i,(x,y,z,deep,wide) in enumerate(path):
            before,after = path[max(0,i-1)],path[min(len(path)-1,i+1)]
            dy,dz = after[1]-before[1],after[2]-before[2]
            length = math.hypot(dy,dz)
            rings.append([self.point(x+deep*math.cos(k*TAU/14),
                                     y-dz/length*wide*math.sin(k*TAU/14),
                                     z+dy/length*wide*math.sin(k*TAU/14)) for k in range(14)])
        return _mesh(self.name+"_"+part,rings,material)

    def edge(self):
        # Bridge the existing approved skin boundary to the laid-in trim carrier.
        # Keeping the original skin rows preserves both the belt and wheel arch.
        ob = bpy.data.objects[self.name+"_OuterSkin"]
        pos = [ob.matrix_world @ v.co for v in ob.data.vertices]
        w = 8
        n = len(pos)//2
        ids = list(range(w))+list(range(2*w-1,n,w))+list(range(n-2,n-w-1,-1))+list(range(n-2*w,0,-w))
        source = [pos[i] for i in ids]
        skin = BVHTree.FromPolygons(pos, [list(p.vertices) for p in ob.data.polygons])
        rings = []
        for t in (0,.10,.26,.77,.91,1):
            ring = []
            for p in source:
                h = p.z+(.952-p.z)*.025
                location = (p.y-self.lead)/(self.trail-self.lead)
                # Lower return follows the rear wheel tub. Both door hems step
                # up above the sill and away from the B-post flange on closing.
                bottom = (1-min(1,max(0,(p.z-.321)/.654)))
                inner_z = h+.077*bottom**2
                lead = self.lead-.019
                rear = self.bound(inner_z)+.026
                src_lead = -.782 if self.front else .326
                src_rear = .315 if self.front else _between(p.z,[(.321,.981),(.45,1.012),(.55,1.069),(.65,1.211),(.72,1.277),(.98,1.279)])
                u = max(0,min(1,(p.y-src_lead)/(src_rear-src_lead)))
                dogleg_relief = 0 if self.front else .034*math.exp(-((inner_z-.700)/.073)**2)
                inner_y = lead+(rear-lead-dogleg_relief)*u
                # The painted hem lands under the skin, above its bottom lip.
                # Trace the original polished crown to set the lateral datum.
                rim_y = p.y*.17+inner_y*.83
                rim_z = p.z*.17+inner_z*.83
                hit, _, _, _ = skin.ray_cast(Vector(self.point(.96,rim_y,rim_z)),Vector((-self.side,0,0)))
                x = abs(hit.x)-.009 if hit is not None else abs(p.x)-.004
                inside = .783+.005*math.sin(math.pi*max(0,min(1,location)))
                ring.append(self.point(x+(inside-x)*t,rim_y+(inner_y-rim_y)*t,rim_z+(inner_z-rim_z)*t))
            rings.append(ring)
        # The trim carrier spans the inner opening. Tubes of end grain join the
        # retained sheet on their outer side; the skin already closes that side.
        _mesh(self.name+"_Panel__HemmedInnerReturn",rings,"clay",cap="end")

    def trim(self):
        self.panel("Card__Backing",self.outline(.407,.955),
                   [(.785,1,1),(.777,1,1),(.770,.996,.993),(.767,.991,.987)],VINYL)
        # A padded window ledge projects over the pleated insert and rolls
        # away at its ends instead of leaving a shelf with square end caps.
        garnish=[]
        chrome=[]
        for u,roll in ((0,.48),(.006,.74),(.021,.93),(.047,1),(.17,1),(.33,1),
                       (.52,1),(.73,1),(.90,1),(.966,1),(.986,.90),(.997,.67),(1,.52)):
            y=self.lead+.004+(self.trail-self.lead-.008)*u
            lower=.849+.021*u-.012*math.sin(math.pi*u)
            upper=.959
            section=[(.781,upper),(.768,upper+.003),(.757,upper+.001),(.749,upper-.006),
                     (.746,upper-.015),(.747,lower+.032),(.752,lower+.011),
                     (.757,lower+.003),(.765,lower),(.779,lower+.002)]
            mid=(lower+upper)/2
            garnish.append([self.point(.779+(x-.779)*roll,y,mid+(z-mid)*roll) for x,z in section])
            chrome.append((.760,y,mid+(lower-mid)*roll))
        _mesh(self.name+"_Card__RolledGarnish",garnish,VINYL)
        self.rail("Card__GarnishBead",chrome,.0024,NICKEL)
        lock_y=self.trail-.070
        for part,profile,material in (
                ("LockFerrule",[(.962,.011),(.965,.011),(.967,.007)],NICKEL),
                ("LockButton",[(.963,.0045),(.978,.0045),(.980,.007),(.988,.007),(.990,.005)],BAKELITE)):
            rings=[[self.point(.758+r*math.cos(TAU*k/18),lock_y+r*math.sin(TAU*k/18),z)
                    for k in range(18)] for z,r in profile]
            _mesh(self.name+"_Card__"+part,rings,material)
        field=self.outline(.595,.852,.014)
        self.panel("Card__ClothInsert",field,[(.769,1,1),(.765,1,1),(.761,.995,.987)],CLOTH)
        self.rail("Card__InsertPiping",[(.761,p[0],p[1]) for p in field],.0025,WELT,True)
        # Each vertical pleat is a softly padded flute tapering into the inset.
        # Vary the envelope at the wheel arch, shortening the last rear pleats.
        spacing=.043
        for i in range(int((self.trail-self.lead-.075)/spacing)):
            y=self.lead+.048+i*spacing
            bottom=.608
            while y+.014 > self.bound(bottom)-.028 and bottom < .828:
                bottom+=.005
            if bottom>=.812: continue
            mid=(bottom+.843)/2
            rings=[]
            for h,scale in [(bottom,.08),(bottom+.005,.71),(bottom+.012,1),(mid,1),(.831,1),(.840,.65),(.844,.08)]:
                rings.append([self.point(.7612-.0032*math.cos(TAU*k/12)*scale,
                                         y+.0163*math.sin(TAU*k/12)*scale,h) for k in range(12)])
            _mesh(self.name+f"_Card__HeatPleat{i:02}",rings,CLOTH)
        lower=self.outline(.418,.600,.013)
        self.panel("Card__ScuffPad",lower,[(.769,1,1),(.764,1,1),(.758,.988,.949)],KICK)
        for i in range(6):
            h=.448+i*.018
            self.rail(f"Card__ScuffRib{i}",[(.760,self.lead+.029,h),(.757,self.lead+.038,h),
                        (.757,self.bound(h)-.041,h),(.760,self.bound(h)-.031,h)],.0021,WELT)
        for h,label in ((.603,"Lower"),):
            self.rail("Card__"+label+"Reveal",[(.767,self.lead+.018,h-.003),(.758,self.lead+.032,h),
                      (.758,self.bound(h)-.037,h),(.766,self.bound(h)-.021,h-.004)],.0034,NICKEL)
        self.armrest()
        self.controls()

    def armrest(self):
        lead=self.lead+(.272 if self.front else .233)
        # Profile a real hand pocket: the front stanchion and aft bolster
        # touch the backing while the narrow handgrip floats inboard.
        path=[(0,.738,.652,.015,.024),(.013,.725,.658,.029,.027),
              (.037,.701,.671,.030,.027),(.069,.686,.680,.020,.022),
              (.119,.684,.678,.018,.021),(.177,.685,.668,.019,.024),
              (.210,.699,.652,.031,.028),(.240,.710,.640,.044,.035),
              (.282,.709,.638,.045,.036),(.350,.709,.637,.044,.033),
              (.399,.714,.634,.040,.029),(.423,.727,.632,.028,.023),
              (.435,.742,.632,.011,.016)]
        if not self.front:
            path=[(a*.88,b,c,d,e) for a,b,c,d,e in path]
        rings=[]
        for d,x,z,dx,dz in path:
            rings.append([self.point(x+dx*math.copysign(abs(math.cos(TAU*k/20))**.70,math.cos(TAU*k/20)),
                                     lead+d,z+dz*math.copysign(abs(math.sin(TAU*k/20))**.70,math.sin(TAU*k/20)))
                          for k in range(20)])
        _mesh(self.name+"_Armrest__ShapedPad",rings,VINYL)
        self.rail("Armrest__PipedSeam",[(x-dx*.89,lead+d,z-dz*.46) for d,x,z,dx,dz in path],.0018,WELT)
        for i, t in enumerate((.024,.320)):
            center=lead+t*(1 if self.front else .88)
            shape=_rounded([(center-.025,.610),(center+.029,.610),(center+.037,.660),(center+.009,.674),
                            (center-.025,.667)],.009)
            self.panel(f"Armrest__Mount{i}",shape,[(.764,1,1),(.757,1,1),(.729,.90,.86)],BLACK)

    def controls(self):
        y=self.lead+.134
        z=.713
        self.turned("Card__WinderCup",y,z,[(.764,.024),(.759,.030),(.755,.030),(.752,.022),(.751,.015)],NICKEL)
        self.turned("WindowCrank__SpindleBoss",y,z,[(.754,.013),(.747,.017),(.739,.017),(.737,.013)],NICKEL)
        self.lever("WindowCrank__ForgedArm",[(.742,y,z,.005,.012),(.739,y+.009,z-.010,.005,.012),
                   (.728,y+.026,z-.032,.0043,.006),(.720,y+.045,z-.053,.0043,.007),
                   (.719,y+.052,z-.060,.005,.009)],NICKEL)
        self.turned("WindowCrank__Knob",y+.052,z-.060,[(.723,.006),(.717,.008),(.713,.012),
                   (.707,.014),(.698,.0137),(.694,.012),(.692,.008)],BAKELITE)
        self.turned("WindowCrank__Rivet",y+.052,z-.060,[(.692,.004),(.6908,.0035)],NICKEL,16)
        y=self.lead+.214
        z=.818
        # Dished oblong escutcheon with a nickel lip and black Bakelite well.
        lens=_rounded([(y-.029,z-.018),(y+.071,z-.025),(y+.082,z-.011),
                       (y+.077,z+.014),(y+.008,z+.023),(y-.026,z+.018)],.014)
        self.panel("Card__ReleaseEscutcheon",lens,[(.762,1,1),(.756,1,1),(.752,.94,.87)],NICKEL)
        self.panel("Card__ReleaseWell",lens,[(.753,.89,.71),(.751,.89,.71)],BAKELITE)
        self.turned("InsideRelease__Boss",y,z,[(.754,.010),(.747,.013),(.743,.010)],NICKEL)
        self.lever("InsideRelease__Lever",[(.747,y,z,.005,.009),(.744,y+.010,z+.001,.005,.010),
                   (.735,y+.032,z,.004,.0075),(.729,y+.052,z-.003,.005,.008),
                   (.726,y+.069,z-.004,.005,.009),(.727,y+.075,z-.004,.003,.007)],NICKEL)

    def seal(self):
        # Use the rolled flange as a datum. Its eight vertices per section
        # survive the approved roof/quarter reshaping, including the rear dogleg.
        flange=bpy.data.objects["BIW_"+("Front" if self.front else "Rear")+"_opening_flange_"+str(self.side)]
        verts=[flange.matrix_world @ v.co for v in flange.data.vertices]
        path=[]
        for start in range(0,len(verts),8):
            lip=verts[start+4]
            path.append(lip+Vector((-self.side*.004,0,0)))
        _tube("Body_"+self.name+"_Seal__CompressionBulb",path,.0075,RUBBER,True,14)
        path2=[p+Vector((self.side*.006,0,0)) for p in path]
        _tube("Body_"+self.name+"_Seal__PinchweldFoot",path2,.0049,RUBBER,True)

    def jamb_lip(self):
        # The leading shut of a rear door looks across the projecting hinge
        # leaves. A continuous folded steel return on the centre post carries
        # a rubber wiper which shades this gap from both exterior door skins.
        post=bpy.data.objects["BIW_"+self.key[1]+"_B_Outer"]
        lip=[]
        for h,outer in ((.628,.808),(.646,.810),(.700,.811),(.740,.811),
                        (.835,.811),(.865,.809)):
            rubber=[(outer-.004,.331),(outer-.001,.332),(outer+.0006,.330),
                    (outer+.0015,.325),(outer+.001,.319),(outer,.3165),
                    (outer-.0014,.3165),(outer-.001,.322),(outer-.002,.326),
                    (outer-.004,.327)]
            lip.append([self.point(x,y,h) for x,y in rubber])
        _mesh("Body_"+self.name+"_Hinge__ShutLip",lip,RUBBER)
        for j,h in enumerate((.650,.730,.842)):
            foot=[]
            for z in (h-.009,h+.009):
                found,p,_,_=post.ray_cast(Vector(self.point(.90,.329,z)),Vector((-self.side,0,0)))
                if not found: raise ValueError("B post has no seal mounting land")
                base=abs(p.x)
                steel=[(base-.001,.328),(base+.001,.328),(base+.003,.332),
                       (.804,.332),(.807,.330),(.809,.329),(.810,.330),
                       (.808,.332),(.805,.334),(base+.002,.334),(base-.001,.331)]
                foot.append([self.point(x,y,z) for x,y in steel])
            _mesh("Body_"+self.name+f"_Hinge__ShutFlange{j}",foot,BLACK)

    def hinges(self):
        # The original vertical pins pass through three separate annular barrels.
        # Two ears mount on the jamb and one central ear moves with the door.
        _,y,_=PIVOTS[self.key]
        post=bpy.data.objects["BIW_"+self.key[1]+("_A_Outer" if self.front else "_B_Outer")]
        for i,z in enumerate((.505,.795),1):
            pin=bpy.data.objects[self.name+f"_HingePin{i}"]
            # Retain the approved centre line; turn the shaft to working diameter.
            coords=[v.co for v in pin.data.vertices]
            old_x=(min(p.x for p in coords)+max(p.x for p in coords))/2
            old_y=(min(p.y for p in coords)+max(p.y for p in coords))/2
            for vertex in pin.data.vertices:
                vertex.co.x=self.side*.798+(vertex.co.x-old_x)*.68
                vertex.co.y=y+(vertex.co.y-old_y)*.68
            pin.data.update()
            for j,(fixed,dz,half) in enumerate(((True,-.014,.005),(False,0,.0075),(True,.014,.005))):
                root="Body_"+self.name+"_Hinge__" if fixed else self.name+"_Panel__"
                sign=-1 if fixed else 1
                h=z+dz
                rings=[]
                for radius,up in ((.00715,-half),(.0092,-half),(.0097,-half+.0007),
                                  (.0097,half-.0007),(.0092,half),(.00715,half)):
                    rings.append([self.point(.798+radius*math.cos(TAU*k/24),
                                             y+radius*math.sin(TAU*k/24),h+up) for k in range(24)])
                _mesh(root+f"Knuckle{i}_{j}",rings,ZINC,cyclic=True)
                points=[self.point(.798,y+sign*.0093,h),self.point(.800,y+sign*.019,h),
                        self.point(.798 if fixed else .805,y+sign*.030,h),
                        self.point(.778 if fixed else .812,y+sign*.045,h)]
                if fixed:
                    tip=Vector(points[-1])
                    found,closest,_,_=post.closest_point_on_mesh(post.matrix_world.inverted()@tip)
                    if found:
                        point=post.matrix_world@closest
                        if (point-tip).length>.002:
                            points.append(point+(point-tip).normalized()*.0015)
                rings=[]
                for p in points:
                    rings.append([(p[0]+dx,p[1],p[2]+dh*half) for dx,dh in
                                  ((-.004,-1),(.004,-1),(.005,-.70),(.005,.70),
                                   (.003,1),(-.004,1),(-.005,.65),(-.005,-.65))])
                _mesh(root+f"Leaf{i}_{j}",rings,ZINC)

    def latch(self):
        old=bpy.data.objects.get(self.name+"_LatchPin")
        if old:
            bpy.data.objects.remove(old,do_unlink=True)
        y=.275 if self.front else 1.250
        z=.808 if self.front else .844
        # Lateral mouth in the visible end plate accepts the transverse crossbar.
        # The polygon runs around the throat, so the opening is actual geometry.
        shape=[(.777,-.033),(.815,-.033),(.824,-.025),(.824,.027),(.817,.034),
               (.777,.034),(.774,.023),(.778,.012),(.799,.010),(.805,.005),
               (.805,-.005),(.799,-.010),(.778,-.013),(.774,-.021)]
        def endplate(name,profile,stations,mat):
            return _mesh(name,[[self.point(x,yy,z+h) for x,h in profile] for yy in stations],mat)
        endplate(self.name+"_Latch__MouthHousing",shape,[y-.008,y-.002,y+.002],ZINC)
        for i,sz in enumerate((-1,1)):
            jaw=[(.785,sz*.017),(.795,sz*.015),(.802,sz*.010),(.814,sz*.009),
                 (.814,sz*.019),(.802,sz*.024),(.789,sz*.024)]
            endplate(self.name+f"_Latch__Jaw{i}",jaw,[y+.002,y+.005],BLACK)
        def screw(root,xx,yy,zz,r):
            rings=[[self.point(xx+rad*math.cos(TAU*k/16),yy+dy,zz+rad*math.sin(TAU*k/16))
                    for k in range(16)] for dy,rad in ((0,r*.74),(.001,r),(.002,r*.88))]
            _mesh(root,rings,ZINC)
            for i,(dx,dz) in enumerate(((r*.47,0),(0,r*.47))):
                _tube(root+f"Slot{i}",[self.point(xx-dx,yy+.0021,zz-dz),
                      self.point(xx+dx,yy+.0021,zz+dz)],r*.09,BLACK,count=6)
        for i,h in enumerate((-.025,.026)):
            screw(self.name+f"_Latch__Retainer{i}",.815,y+.0022,z+h,.0043)
        body="Body_"+self.name+"_Striker__"
        mount=y+(.031 if self.front else .039)
        plate=[(.759,-.037),(.788,-.037),(.797,-.027),(.797,.026),
               (.788,.037),(.759,.037),(.754,.030),(.754,-.029)]
        endplate(body+"Anchor",plate,[mount,mount+.0035],ZINC)
        rod=[(.758,mount,0),(.758,mount-.010,0),(.759,y+.006,0),
             (.762,y+.002,0),(.767,y+.0005,0),(.788,y+.0005,0),
             (.793,y+.002,0),(.796,y+.006,0),(.797,mount-.010,0),(.797,mount,0)]
        _tube(body+"Bow",[self.point(x,yy,z+h) for x,yy,h in rod],.0040,ZINC,count=14)
        for i,h in enumerate((-.028,.028)):
            screw(body+f"Retainer{i}",.762,mount-.002,z+h,.0044)

    def build(self):
        self.edge()
        self.trim()
        self.seal()
        self.hinges()
        if not self.front:
            self.jamb_lip()
        self.latch()


def build():
    _materials()
    for key in DOORS:
        Door(key).build()
    bpy.context.view_layer.update()
