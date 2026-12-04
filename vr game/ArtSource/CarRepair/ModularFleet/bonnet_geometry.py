"""Pressed bonnet skins and their welded inner frames, in the vehicle mounting frame."""
from functools import partial


def bonnet_surface(car, sedan_profile, raised, t, u):
    # Keep the existing wings, scuttle and grille as the four mating edges.
    W, _, _, front, _, belt = specs[car]
    if car == 'Ashford64':
        x, d, z = sedan_profile(t, u, raised)
        z += .008*t**6*abs(u)**4
        shoulder = .51 - .20*t
        lift = .030
    else:
        rear = (.97 if car == 'CourierVan' else .90) + .052
        d = rear + t*(front-.029-rear) - .026*t**3*u*u
        x = (W-.108-.086*t**5)*u
        z = belt-.122*t+.034*(1-u*u)+.012*sin(pi*t)
        # Radius at the two front corners and a downturned nose above the carrier.
        d -= .021*t**8*abs(u)**8
        z += (.033 if car == 'MarlinHatch' else .023)*(1-u*u)*sin(pi*t)
        shoulder = .66 - (.19 if car == 'MarlinHatch' else .08)*t
        lift = .027 if car == 'MarlinHatch' else .019
    roll = max(0, min(1, (shoulder+.10-abs(u))/.20))
    z += lift*roll*roll*(3-2*roll)*sin(pi*t)**.85
    return x, d, z


def frame_web(path, sample, material, mid):
    # Form four rounded lightening apertures in a single stamped blank. Each
    # triangle shares its outer edges with its neighbours around the latch spine.
    corners = [(-.94,.036),(.94,.036),(.94,.946),(-.94,.946)]
    regions = [[a,b,(0,mid)] for a,b in zip(corners,corners[1:]+corners[:1])]
    verts, faces, lookup = [], [], {}
    def index(p, depth):
        u,t = p
        key = (round(u,5),round(t,5),round(depth,5))
        if key not in lookup:
            x,d,z = sample(t,u)
            lookup[key] = len(verts)
            verts.append((x,d,z-depth))
        return lookup[key]

    for triangle in regions:
        tri = [Vector(p) for p in triangle]
        center = sum(tri,Vector((0,0)))/3
        outline, hole = [], []
        # Sample the straight sides and turn the corner on a quadratic bend.
        for k,a in enumerate(tri):
            b, c = tri[(k+1)%3], tri[(k+2)%3]
            for j in range(24):
                f = j/24
                p = a.lerp(b,f)
                if f < .14:
                    q = .5+.5*f/.14
                    rounded = (1-q)**2*a.lerp(c,.14)+2*q*(1-q)*a+q*q*a.lerp(b,.14)
                elif f > .86:
                    q = .5*(f-.86)/.14
                    rounded = (1-q)**2*b.lerp(a,.14)+2*q*(1-q)*b+q*q*b.lerp(c,.14)
                else:
                    rounded = p
                outline.append(p)
                hole.append(center.lerp(rounded,.77))
        rings = []
        for blend, depth in ((0,.029),(.32,.029),(.57,.0285),(.77,.025),(.90,.018),(1,.014)):
            ring = []
            for p,q in zip(outline,hole):
                # Flatten the crown of each diagonal stamping. Only the outer hem
                # returns to the skin; shared diagonals get a single broad face.
                margin = min((.94-abs(p.x))/.08,(p.y-.036)/.044,(.946-p.y)/.044)
                fade = max(0,min(1,1-margin)) * max(0,1-blend/.50)
                ring.append(index(p.lerp(q,blend),round(depth-.016*fade,7)))
            rings.append(ring)
        for outer, inner in zip(rings,rings[1:]):
            for k in range(len(outer)):
                n = (k+1)%len(outer)
                faces.append((outer[k],outer[n],inner[n],inner[k]))
    ob = mesh(path,'Drawn inner panel with flanged apertures',verts,faces,material)
    for p in ob.data.polygons:
        p.use_smooth = True
    sheet = ob.modifiers.new('Inner steel gauge','SOLIDIFY')
    sheet.thickness = .002


def build_bonnet(car, sedan_profile, raised, path, paint, metal, alloy):
    sample = partial(bonnet_surface, car, sedan_profile, raised)
    rows = [[sample(j/36,i/24-1) for i in range(49)] for j in range(37)]
    skin = pressed_sheet(path+'/Skin','Crowned outer pressing',rows,(0,0,-.010),paint)
    for p in skin.data.polygons:
        p.use_smooth = True
    skin.data.set_sharp_from_angle(angle=.64)
    inner = path+'/Reinforcements'
    inner_finish = surface(car+' bonnet inner',{'Ashford64':'593434','MarlinHatch':'345b5a','CourierVan':'99896b'}[car],.35,.48)
    frame_web(inner,sample,inner_finish,.59 if car=='Ashford64' else .48)
    # Folded hems are attached to the skin, including where the nose turns down.
    def hem(t,u):
        x,d,z = sample(t,u)
        return (x,d,z-.009)
    for side in (-1,1):
        pressed_sheet(inner,'Folded side hem',[[hem(t,side*u) for u in (.945,.973,.998)]
                      for t in [j/36 for j in range(37)]],(0,0,-.005),paint)
    for start,end in ((.002,.037),(.945,.998)):
        pressed_sheet(inner,'Folded end hem',[[hem(start+(end-start)*j/4,.946*(i/24-1)) for i in range(49)]
                      for j in range(5)],(0,0,-.005),paint)
    # The pivot pin is on the body. Each leaf bridges that pin and the inner pressing.
    pin = pivots['Nose/Bonnet']
    for side in (-1,1):
        width = sample(.07,1)[0]
        x,d,z = sample(.07,side*.45/width)
        for delta in (-.019,.019):
            wall(inner,'Flanged hinge leaf',[(x+delta,pin[1],pin[2]-.005),
                 (x+delta,pin[1],pin[2]+.006),(x+delta,d+.026,z-.013),
                 (x+delta,d-.026,z-.013)],(.003,0,0),metal)
        box(inner,'Hinge foot',(x,d,z-.016),(.056,.054,.007),metal,.003)
    # U-shaped striker and its drawn-in mounting pad at the nose.
    x,d,z = sample(.905,0)
    pressed_sheet(inner,'Striker reinforcement',[
        [(px,pd,pz-.017) for u in (-.11,-.07,.07,.11)
         for px,pd,pz in [sample(t,u*scale)]] for t,scale in ((.878,.70),(.888,1),(.932,1.14),(.956,1.44))
    ],(0,0,-.006),inner_finish)
    for side in (-1,1):
        tube(inner,'Striker leg',(side*.023,d,z-.021),(side*.023,d,z-.055),.005,alloy,12)
    tube(inner,'Latch striker',(-.023,d,z-.055),(.023,d,z-.055),.005,alloy,12)
