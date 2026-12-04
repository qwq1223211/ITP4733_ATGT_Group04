"""Ashford scuttle wipers and bonnet stay. All authored dimensions are in vehicle metres."""
import math
from mathutils import Matrix, Vector
import bpy
from mathutils.bvhtree import BVHTree
import lids

BASE = Vector((.620, .848, 1.060))
RECEIVER = Vector((.620, .862, 1.610))
PIVOTS = {
    'Wiper16': Vector((.169, 1.014, .858)),
    'WiperCompanion': Vector((-.474, 1.012, .858)),
}
WIPER_SWEEP = 73
WIPER_AXES = {key: Vector((x, .754, .657)).normalized()
              for key, x in [('Wiper16', .015), ('WiperCompanion', -.016)]}
PROP_AXIS = Vector((-1, 0, 0))
STEEL = 'Door Satin nickel'
ZINC = 'Door Zinc hardware'
BLACK = 'Door Case black'
RUBBER = 'Door Graphite EPDM'


def vehicle(p):
    return Vector((p.x, p.z, -p.y))


def orbit(pivot, axis, degrees):
    p = lids.xyz(pivot)
    return Matrix.Translation(p) @ Matrix.Rotation(math.radians(degrees), 4, lids.xyz(axis)) @ Matrix.Translation(-p)


def tagged(obj, group, pivot=None):
    obj['stage3_group'] = group
    if pivot is not None:
        obj['pivot_vehicle'] = list(pivot)
    return obj


def beam(name, centers, widths, thicknesses, across, depth, material):
    rows = []
    for c, w, t in zip(centers, widths, thicknesses):
        rows.append([Vector(c) + across*(i*w/2) + depth*(j*t/2)
                     for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]])
    return lids.rings(name, rows, material)


def rod(name, a, b, r, material, count=12):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    lateral = axis.cross(Vector((1,0,0)) if abs(axis.x)<.8 else Vector((0,1,0))).normalized()
    other = axis.cross(lateral)
    offsets = [r*(lateral*math.cos(i*math.tau/count)+other*math.sin(i*math.tau/count)) for i in range(count)]
    return lids.rings(name, [[p + v for v in offsets] for p in (a,b)], material, smooth=True)


def surface(name):
    o = bpy.data.objects[name]
    return BVHTree.FromPolygons([o.matrix_world@v.co for v in o.data.vertices],
                                [p.vertices[:] for p in o.data.polygons])


def stay_setup():
    deployed = vehicle(lids.pose(True,62) @ lids.xyz(RECEIVER))
    delta = deployed-BASE
    rise = -.052
    stowed = BASE + Vector((0, rise, math.sqrt(delta.length_squared-rise*rise)))
    angle = math.degrees(math.atan2(delta.y,delta.z)-math.atan2(rise,stowed.z-BASE.z))
    return stowed, deployed, angle


def make_prop():
    stowed, deployed, angle = stay_setup()
    s = (stowed-BASE).normalized()
    cross = Vector((1,0,0))
    def fixed(o): return tagged(o,'HoodPropFixed')
    def moving(o): return tagged(o,'HoodPropRod',BASE)
    def lid(o): return tagged(o,'HoodMoving')
    # A short clevis and pin bolt the stay to the right inner apron. The rod
    # remains in a rubber-lined clip until the bonnet reaches its end stop.
    for side in (-1,1):
        x = BASE.x + side*.009
        fixed(lids.extrusion('Stay_ClevisEar'+str(side),lids.stadium((BASE.z,BASE.y-.020),(BASE.z,BASE.y),.007,8),
                             (2,1,0), x-.0017,x+.0017,ZINC))
    foot = fixed(lids.box('Stay_ClevisFoot',BASE.x-.012,BASE.x+.023,BASE.y-.027,BASE.y-.024,BASE.z-.011,BASE.z+.011,ZINC))
    fixed(lids.grounded_strap('Stay_ClevisApronLeg',(BASE.x+.018,BASE.y-.026,BASE.z),'BIW_Inner_apron_1'))
    fixed(rod('Stay_PivotPin', BASE-cross*.013, BASE+cross*.013, .003, BLACK))
    moving(lids.bore_plate('Stay_PivotEye',lids.circle((BASE.z,BASE.y),.007,16),lids.circle((BASE.z,BASE.y),.0032,16),
                           (2,1,0),BASE.x-.003,BASE.x+.003,STEEL))
    moving(rod('Stay_BrightRod', BASE+s*.005, stowed, .0036, STEEL))
    moving(rod('Stay_InsulatedGrip', BASE+s*.49, BASE+s*.57, .006, RUBBER))
    moving(rod('Stay_TipCrossPin', stowed-cross*.010, stowed+cross*.010, .0032, ZINC))
    c = BASE+s*.65
    # U opening is aligned with the direction of the first degrees of lift.
    clip = [(c.x-.008,c.y+.004),(c.x-.006,c.y+.006),(c.x-.0043,c.y+.004),
            (c.x-.0045,c.y-.002),(c.x-.0035,c.y-.0041),(c.x+.0035,c.y-.0041),
            (c.x+.0045,c.y-.002),(c.x+.0043,c.y+.004),(c.x+.006,c.y+.006),
            (c.x+.008,c.y+.004),(c.x+.008,c.y-.008),(c.x-.008,c.y-.008)]
    fixed(lids.extrusion('Stay_RubberStorageClip',clip,(0,1,2),c.z-.006,c.z+.006,RUBBER))
    fixed(lids.grounded_strap('Stay_StorageClipApronLeg',(c.x,c.y-.008,c.z),'BIW_Inner_apron_1'))
    # Invert the 62-degree pose to draw the saddle in the hood's own frame.
    # The pin approaches the open end of each J-shaped pressed-metal hook.
    def on_lid(p): return vehicle(lids.pose(True,62).inverted() @ lids.xyz(p))
    radial = (deployed-BASE).normalized()
    tangent = PROP_AXIS.cross(radial).normalized()
    outline = [(-.010,-.0065),(.0065,-.0065),(.0065,.010),(.004,.010),
               (.0034,.000),(.0025,-.0025),(0,-.0034),(-.010,-.0034)]
    for side in (-1,1):
        x = side*.0068
        yz = [on_lid(deployed+tangent*u+radial*v) for u,v in outline]
        name = 'Stay_ReceiverHook'+str(side)
        lid(lids.extrusion(name,[(p.y,p.z) for p in yz],(1,2,0),BASE.x+x-.0015,BASE.x+x+.0015,ZINC))
        start = on_lid(deployed+tangent*.005+radial*.008)
        start.x += x
        lid(lids.grounded_strap('Stay_ReceiverLeg'+str(side),start,'Hood_DrawnInnerPanel'))
    return angle


def make_wiper(key):
    p = PIVOTS[key]
    normal = WIPER_AXES[key]
    u = Vector((1,0,0))
    u = (u - normal*normal.dot(u)).normalized()
    v = normal.cross(u).normalized()
    def fixed(o): return tagged(o,key+'Fixed')
    def arm(o): return tagged(o,key+'Arm',p)
    def blade(o): return tagged(o,key+'Blade',p)
    def point(dx,dy,h):
        return p + dx*u + dy*v + h*normal
    # The fixed vertical pedestal meets the original scuttle pressing. On #16
    # its flange spans the punched 29 mm hole, with the journal projecting above.
    apron = surface('BonnetFixed_ScuttleBridge')
    flange = []
    for i in range(32):
        a = i*math.tau/32
        x,z = p.x+.017*math.cos(a),p.z+.017*math.sin(a)
        hit = apron.ray_cast(lids.xyz((x,1.08,z)),(0,0,-1))[0]
        flange.append(Vector((x,hit.z if hit else p.y-.007,z)))
    inner = [Vector((p.x+(q.x-p.x)*.42,q.y,p.z+(q.z-p.z)*.42)) for q in flange]
    fixed(lids.rings(key+'_ScuttleFlange',[[q+Vector((0,dy,0)) for q in profile]
        for profile,dy in [(flange,-.0005),(flange,.002),(inner,.002),(inner,-.0005)]],ZINC,close=True))
    bottom = [Vector((p.x+.007*math.cos(i*math.tau/24),p.y-.017,p.z-.007*math.sin(i*math.tau/24))) for i in range(24)]
    def journal_loop(h, radius):
        return [point(radius*math.cos(i*math.tau/24),radius*math.sin(i*math.tau/24),h) for i in range(24)]
    fixed(lids.rings(key+'_Pedestal',[bottom,journal_loop(-.006,.007)],BLACK,smooth=True))
    fixed(lids.rings(key+'_RakedJournal',[journal_loop(h,r) for h,r in
        [(-.006,.0075),(.0016,.0075),(.0016,.0036),(-.006,.0036)]],ZINC,close=True,smooth=True))
    arm(rod(key+'_SpindleShaft',p-normal*.002,p+normal*.005,.0033,ZINC))
    arm(rod(key+'_SpindleCap',p+normal*.002,p+normal*.009,.009,STEEL))
    arm(rod(key+'_SpindleNut',p+normal*.009,p+normal*.012,.005,BLACK,6))
    # Straight sprung blade under a stamped main yoke, two leaf bridges and
    # captive clips. The arm ends at the detachable cross-pin on the yoke.
    def height(dx):
        return -.02365 if key == 'Wiper16' else -.0265 - .00040*(dx-.069)/.346
    def edge(dx,h=0):
        return point(dx, .089 + .035*(dx-.241),height(dx)+h)
    yoke_center = edge(.241,.0145)
    center = (Vector((.410, 1.046, .788)) if key=='Wiper16'
              else point(.241,.074,height(.241)+.006))
    cp = [p+normal*.009,point(.052,.013,.011),point(.095,.026,.0105),
          point(.208,.064,.001),center-u*.008+normal*.001]
    arm(beam(key+'_TaperedArm',cp,[.017,.013,.012,.008,.007],[.006,.008,.005,.0035,.0035],v,normal,STEEL))
    arm(beam(key+'_ArmSpringCover',cp[0:3],[.019,.017,.012],[.007,.009,.006],v,normal,ZINC))
    # Two curled cheeks capture the blade's transverse trunnion. The spring
    # tongue covers the mouth of the hooks and can be identified separately.
    socket = [(.0045,-.0038),(-.0045,-.0038),(-.0085,-.0012),(-.0085,.0024),
              (-.0045,.0041),(.0045,.0041),(.0045,.0026),(-.0008,.0026),
              (-.0025,.0014),(-.0027,-.0008),(-.0015,-.0024),(.0045,-.0024)]
    for side in (-1,1):
        arm(lids.rings(key+'_ArmHook'+str(side),[[center+u*x+normal*y+v*(side*.0045+w)
             for x,y in socket] for w in (-.00075,.00075)],ZINC))
    arm(beam(key+'_LockSpring',[center-u*.009+normal*.003,center-u*.004+normal*.005,
            center+u*.004+normal*.005,center+u*.005+normal*.0028],
            [.005,.005,.004,.003],[.0008]*4,v,normal,BLACK))
    blade(rod(key+'_BladeLockPin',center-v*.0065,center+v*.0065,.0023,STEEL))
    blade(beam(key+'_BladeCoupler',[center+v*.0063,center+v*.009+normal*.003,yoke_center],
               [.006,.006,.006],[.0022,.0024,.003],u,normal,BLACK))
    positions = [.069,.106,.154,.204,.241,.292,.337,.377,.415]
    # Triangular wiping lip and upper stainless backing have separate materials.
    rows=[]
    for dx in positions:
        c=edge(dx)
        rows.append([c+v*a+normal*b for a,b in [(0,0),(.0025,.0048),(.0022,.0068),(-.0022,.0068),(-.0025,.0048)]])
    blade(lids.rings(key+'_RubberSqueegee',rows,RUBBER))
    blade(beam(key+'_BladeSpine',[edge(x,.007) for x in positions],[.007]*len(positions),[.0016]*len(positions),v,normal,STEEL))
    for number, (a,b,c) in enumerate([(.080,.143,.198),(.287,.341,.404)]):
        blade(beam(key+'_BladeBridge'+str(number),[edge(a,.0075),edge(b,.0125),edge(c,.0075)],
                   [.0045,.007,.0045],[.0018]*3,v,normal,ZINC))
    blade(beam(key+'_BladeYoke',[edge(.143,.0125),edge(.220,.0148),yoke_center,edge(.263,.0148),edge(.341,.0125)],
               [.004,.008,.009,.008,.004],[.0024]*5,v,normal,STEEL))


def build():
    make_prop()
    for key in PIVOTS: make_wiper(key)
    bpy.context.view_layer.update()






