"""Ashford body proportion and body-in-white study. Blender usage: -P <this file> -- <output FBX>."""
import bpy
import bmesh
import math
import sys
from pathlib import Path
from mathutils import Vector

HERE = Path(__file__).resolve().parent
OUT = Path(sys.argv[-1]).resolve()
OUT.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
colors = {'clay':(.63,.65,.65), 'trim':(.21,.23,.23), 'glass':(.27,.34,.36),
          'rubber':(.09,.10,.11), 'rim':(.42,.44,.44), 'lamp':(.79,.80,.78),
          'structure':(.43,.47,.48), 'inside':(.21,.26,.27)}
materials={}
for key,rgb in colors.items():
    mat=bpy.data.materials.new(key)
    mat.diffuse_color=(*rgb,1)
    materials[key]=mat

def xyz(p):
    return (p[0],-p[2],p[1])

def mesh(name,verts,faces,mat,smooth=False,bevel=0):
    data=bpy.data.meshes.new(name)
    data.from_pydata([xyz(v) for v in verts],[],faces)
    data.update()
    bm=bmesh.new();bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(data);bm.free()
    ob=bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(ob)
    data.materials.append(materials[mat] if isinstance(mat,str) else mat)
    if smooth:
        for poly in data.polygons:poly.use_smooth=True
        data.set_sharp_from_angle(angle=math.radians(37))
    if bevel:
        mod=ob.modifiers.new('Tool radius','BEVEL')
        mod.width=bevel;mod.segments=3
        ob.modifiers.new('Weighted corners','WEIGHTED_NORMAL')
    return ob

def anchor(name,p):
    ob=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(ob)
    ob.location=xyz(p);ob.empty_display_size=.025

def closed_grid(name,rows,offset,material,smooth=True):
    points=[Vector(v) for row in rows for v in row]
    w=len(rows[0]);n=len(points);faces=[]
    for j in range(len(rows)-1):
        for i in range(w-1):
            a=j*w+i
            faces.append((a,a+1,a+w+1,a+w))
    faces.extend([tuple(v+n for v in reversed(f)) for f in faces[:]])
    edge=list(range(w))+list(range(w*2-1,n,w))+list(range(n-2,n-w-1,-1))+list(range(n-w*2,0,-w))
    faces.extend((a,b,b+n,a+n) for a,b in zip(edge,edge[1:]+edge[:1]))
    return mesh(name,points+[v+Vector(offset) for v in points],faces,material,smooth)

def shell_section(name,stations,side,section,material):
    # Each station stores y, z, outer x and total section width. The lateral
    # return is measured inward from the exterior skin. Press two separate sheets.
    rings=[]
    for i,(y,z,x,width) in enumerate(stations):
        prev=stations[max(0,i-1)];nxt=stations[min(len(stations)-1,i+1)]
        dy,dz=nxt[0]-prev[0],nxt[1]-prev[1]
        length=math.hypot(dy,dz);ny,nz=-dz/length,dy/length
        if nz<0 and name.split('_')[-1] not in ('Rail','Sill'):ny,nz=-ny,-nz
        ring=[]
        for u,depth in section:
            height=y+ny*u*width
            if name.startswith('BIW_') and y>1.414:
                height=min(height,1.461+(.0018 if 'Outer' in name else 0))
            ring.append((side*(x-depth),height,z+nz*u*width))
        rings.append(ring)
    k=len(section);faces=[]
    for j in range(len(rings)-1):
        for i in range(k):
            a=j*k+i;b=j*k+(i+1)%k
            faces.append((a,b,b+k,a+k))
    faces.extend([tuple(range(k-1,-1,-1)),tuple(range((len(rings)-1)*k,len(rings)*k))])
    return mesh(name,[p for row in rings for p in row],faces,material,True)

# Cross sections run from the lip on one side of the opening to the lip on
# the other. The inner panel closes the hat section and meets the lap flanges.
outer=[(-.50,.052),(-.40,.052),(-.38,.049),(-.33,.020),(-.27,.004),(-.19,.000),
       (.19,.000),(.27,.004),(.33,.020),(.38,.049),(.40,.052),(.50,.052)]
inner=[(-.50,.055),(-.36,.055),(-.31,.060),(-.23,.072),(-.15,.075),
       (.15,.075),(.23,.072),(.31,.060),(.36,.055),(.50,.055)]
def gauge(profile,thickness):
    return profile+[(u,v+thickness) for u,v in reversed(profile)]

# y,z,outer x,full crown-and-flange width. A and C flare into the
# cowl and rear quarter; the B post transitions into a wider sill foot.
stations={
 'A':[(.345,.838,.824,.126),(.73,.848,.833,.116),(.962,.833,.820,.110),
      (1.03,.767,.796,.087),(1.22,.548,.747,.072),(1.42,.317,.694,.074),(1.465,.274,.673,.087)],
 'B':[(.344,-.313,.823,.146),(.45,-.317,.829,.125),(.82,-.320,.836,.097),
      (.973,-.320,.824,.083),(1.19,-.320,.762,.072),(1.43,-.320,.694,.073),(1.466,-.320,.674,.077)],
 'C':[(.831,-1.597,.831,.265),(.974,-1.561,.823,.282),(1.10,-1.489,.785,.245),
      (1.24,-1.385,.747,.216),(1.38,-1.277,.708,.183),(1.463,-1.212,.675,.155)],
 'Sill':[(.333,.884,.824,.135),(.333,.65,.828,.128),(.334,.16,.831,.128),
         (.334,-.32,.831,.128),(.334,-.82,.831,.128),(.338,-1.22,.819,.133)],
 'Rail':[(1.444,.285,.677,.072),(1.455,.15,.686,.070),(1.465,-.32,.691,.071),
         (1.465,-.80,.691,.071),(1.449,-1.265,.680,.081)]}
def roof_pressing(rows):
    """Roll the roof edges down into both cant rails, then back over their weld lands."""
    rings=[]
    for station,row in enumerate(rows):
        # Roll the visible edge into the A/C glazing rebates at each end. The
        # inner lap continues its full depth where the outside radius dies out.
        t=station/(len(rows)-1)
        end=max(0,1-min(t,1-t)/.105)
        end=end*end*(3-2*end)
        def returned(edge,side):
            x,y,z=edge
            return [(x+side*(delta-.062*end*min(1,drop/.028)),y-drop,z) for delta,drop in
                    ((.0025,.0015),(.0038,.0055),(.0034,.011),
                     (-.003,.026),(-.008,.0335),(-.014,.0365),(-.030,.0365))]
        rings.append(list(reversed(returned(row[0],-1)))+row+returned(row[-1],1))
    outer=[Vector(v) for row in rings for v in row]
    inner=[]
    for row in rings:
        for i,v in enumerate(row):
            left=row[max(0,i-1)];right=row[min(len(row)-1,i+1)]
            dx,dy=right[0]-left[0],right[1]-left[1]
            length=math.hypot(dx,dy)
            inner.append((v[0]+.002*dy/length,v[1]-.002*dx/length,v[2]))
    n=len(outer);w=len(rings[0]);faces=[]
    for j in range(len(rings)-1):
        for i in range(w-1):
            a=j*w+i;q=(a,a+1,a+w+1,a+w)
            faces.extend([q,tuple(n+k for k in reversed(q))])
    rim=list(range(w))+list(range(2*w-1,n,w))+list(range(n-2,n-w-1,-1))+list(range(n-2*w,0,-w))
    faces.extend((a,b,n+b,n+a) for a,b in zip(rim,rim[1:]+rim[:1]))
    return mesh('BIW_Roof_skin',outer+inner,faces,'clay',True)

def structure():
    for side,label in ((-1,'L'),(1,'R')):
        for post,path in stations.items():
            # Tuck load paths under the door skin and roof crown. The sail skins below
            # span from the fixed glazing rebate to the side-glass opening.
            adjusted=[]
            for y,z,x,width in path:
                if post=='Rail':
                    y-=.030
                    x-=.009
                elif post!='Sill':
                    x-=.045 if y<.84 else .031 if y<1.32 else .021
                    if y>1.40:y-=.027
                elif post=='Sill':x-=.047
                adjusted.append((y,z,x,width))
            path=adjusted
            for suffix,section,mat in [('Outer',gauge(outer,.002),'clay'),('Inner',gauge(inner,-.0018),'structure')]:
                shell_section('BIW_'+label+'_'+post+'_'+suffix,path,side,section,mat)
        # Blend the outer windscreen rails and rear sail panels around the glass
        # corners. Their inner edges return into the fixed-glass seal channels.
        for is_front,tag in ((True,'A'),(False,'C')):
            rows=[]
            for i in range(24):
                t=i/23
                ys=.982+(1.460-.982)*t
                side_t=min(1,max(0,(ys-.985)/.45))
                xs=.813-.123*side_t-.007*max(0,(ys-1.435)/.025)
                zs=(.759+(.214-.759)*side_t) if is_front else (-1.370+(-1.165+1.370)*side_t)
                xf=.689+(.625-.689)*t
                yf=(.984 if is_front else 1.033)+(1.467-(.984 if is_front else 1.033))*t
                zf=(.840+(.285-.840)*t) if is_front else (-1.790+(-1.280+1.790)*t)
                section=[]
                for u,disp in [(0,0),(.11,.003),(.32,.012),(.63,.014),(.86,.007),(1,0)]:
                    section.append((side*(xs+(xf-xs)*u+disp),ys+(yf-ys)*u,zs+(zf-zs)*u))
                rows.append(section)
            closed_grid('BIW_'+label+'_'+tag+'_glazing_rebate',rows,(-side*.004,-.001,0),'clay')
    roof=[]
    for j in range(27):
        t=j/26;row=[]
        for k in range(37):
            u=k/18-1;end=-1.293+.013*abs(u)**2
            front=.298-.013*abs(u)**2
            z=front+(end-front)*t
            x=u*(.672+.023*math.sin(math.pi*t))
            y=1.464+.026*(1-u*u)*math.sin(math.pi*t)**.65+.010*(1-u*u)+.009*math.sin(math.pi*t)
            row.append((x,y,z))
        roof.append(row)
    roof_pressing(roof)
    # Pressed cross bows and headers curved to meet the longitudinal rails.
    for z,key in ((.269,'Windscreen_header'),(-.41,'Roof_bow'),(-1.249,'Backlight_header')):
        rows=[]
        for i in range(31):
            u=i/15-1
            y=1.432+.026*(1-u*u)
            rows.append([(u*.683,y+rise,z+offset) for offset,rise in
                        ((-.036,0),(-.026,0),(-.020,-.012),(.020,-.012),(.026,0),(.036,0))])
        closed_grid('BIW_'+key,rows,(0,-.002,0),'structure')
    rows=[]
    for z in (-1.34,-1.15,-.73,-.27,.30,.65,.82):
        span=.775-.032*max(0,abs(z)-1.)
        rows.append([(x,.318+height,z) for x,height in ((-span,.036),(-span+.037,.005),(-.29,.005),
                    (-.21,.009),(-.17,.081),(-.12,.116),(.12,.116),(.17,.081),(.21,.009),(.29,.005),
                    (span-.037,.005),(span,.036))])
    closed_grid('BIW_Floor_tunnel',rows,(0,-.004,0),'structure')
    rows=[[(u*.798,yy,zz-.035*u*u) for u in [i/14-1 for i in range(29)]]
          for yy,zz in ((.32,.81),(.38,.88),(.60,.93),(.90,.85),(.96,.82))]
    closed_grid('BIW_Cowl_toe_board',rows,(0,0,.005),'structure')
    for side in (-1,1):
        # Dogleg closes the rear door aperture at the front side of the rear tub.
        section=[(.34,-1.025,.819,.083),(.52,-1.034,.82,.082),(.68,-1.147,.825,.089),
                 (.78,-1.317,.829,.093),(.88,-1.491,.831,.112)]
        for profile,key,mat in ((gauge(outer,.002),'Outer','clay'),(gauge(inner,-.0018),'Inner','structure')):
            shell_section('BIW_'+('L' if side<0 else 'R')+'_Dogleg_'+key,section,side,profile,mat)


def end_structures():
    # Spot-welded upper apron rails rest on the wheelhouse returns. The upper
    # front tie bar frames the void; the lower bolt-on cradle is separate.
    for side in (-1,1):
        apron=[]
        for z,x,y in ((.85,.732,.930),(1.04,.712,.907),(1.35,.699,.881),(1.68,.702,.857),(1.945,.700,.831)):
            apron.append([(side*xx,hh,z) for xx,hh in
                          ((.575,.377),(.575,.655),(.580,.714),(x-.033,y-.024),(x-.020,y),(x+.024,y))])
        closed_grid('BIW_Inner_apron_'+str(side),apron,(-side*.003,-.0015,.0004),'structure')
        rails=[]
        for z,y in ((.862,.910),(1.20,.878),(1.58,.855),(1.95,.814)):
            rails.append([(side*x,y+dy,z) for x,dy in ((.705,0),(.720,.012),(.737,.010),(.745,-.014),(.744,-.047),(.719,-.050),(.702,-.028))])
        closed_grid('BIW_Upper_rail_'+str(side),rails,(side*.003,0,0),'structure')
        rear=[]
        for z,y in ((-1.30,.890),(-1.58,.897),(-1.79,.922),(-2.04,.902),(-2.178,.855)):
            rear.append([(side*x,y+dy,z) for x,dy in ((.655,-.004),(.670,.009),(.691,.009),(.707,.001),(.708,-.025))])
        closed_grid('BIW_Luggage_gutter_'+str(side),rear,(0,-.003,0),'structure')
    shield=[]
    for z,w,y in ((.820,.595,.296),(.92,.610,.276),(1.16,.618,.255),(1.56,.617,.251),
                  (1.77,.603,.263),(1.905,.568,.309),(1.963,.515,.335)):
        row=[]
        for u in (-1,-.95,-.85,-.69,-.55,-.52,-.48,-.38,-.20,0,.20,.38,.48,.52,.55,.69,.85,.95,1):
            raised=.011*max(0,1-abs(abs(u)-.52)/.05)
            row.append((u*w,y+.102*abs(u)**4+raised,z))
        shield.append(row)
    closed_grid('Underbody_Formed_engine_splash_tray',shield,(0,-.004,0),'inside')
    for side in (-1,1):
        # The continuously rolled inner flange follows the door aperture down
        # into the wheel arch. It provides the seat for the eventual door seal.
        front=[(.365,.771),(.366,-.255),(.400,-.276),(1.395,-.277),(1.419,-.252),
               (1.419,.185),(1.394,.235),(1.01,.690),(.932,.762),(.42,.778)]
        back=[(.367,-.374),(.366,-.954),(.410,-1.010),(.565,-1.039),(.69,-1.137),
              (.79,-1.295),(.878,-1.418),(.98,-1.405),(1.39,-1.161),(1.417,-1.116),
              (1.417,-.382),(1.389,-.365)]
        for name,profile in (('Front',front),('Rear',back)):
            rounded=[]
            for j,(y,z) in enumerate(profile):
                cur=Vector((y,z));last=Vector(profile[j-1]);nxt=Vector(profile[(j+1)%len(profile)])
                a=cur+(last-cur).normalized()*min(.032,(last-cur).length*.24)
                b=cur+(nxt-cur).normalized()*min(.032,(nxt-cur).length*.24)
                for k in range(5):
                    t=k/4
                    rounded.append((1-t)**2*a+2*(1-t)*t*cur+t*t*b)
            rings=[]
            for j,pt in enumerate(rounded):
                axis=(rounded[(j+1)%len(rounded)]-rounded[j-1]).normalized()
                normal=Vector((-axis[1],axis[0]))
                y,z=pt
                x=.774-.129*max(0,(y-.97)/.46)
                ring=[]
                for recess,across in ((0,-.008),(.003,-.012),(.015,-.012),(.018,-.006),(.018,.009),(.016,.009),(.015,-.006),(.002,-.006)):
                    yy,zz=pt+normal*across
                    ring.append((side*(x-recess),yy,zz))
                rings.append(ring)
            count=len(rings[0]);faces=[]
            for j in range(len(rings)):
                for k in range(count):
                    faces.append((j*count+k,j*count+(k+1)%count,((j+1)%len(rings))*count+(k+1)%count,((j+1)%len(rings))*count+k))
            mesh('BIW_'+name+'_opening_flange_'+str(side),[p for row in rings for p in row],faces,'structure',True)
    tie=[]
    for x in (-.715,-.57,-.38,0,.38,.57,.715):
        y=.796+.019*(abs(x)/.715)**2
        tie.append([(x,y+dy,z) for dy,z in ((-.005,1.920),(.013,1.924),(.015,1.955),(.004,1.965),(-.027,1.961))])
    closed_grid('BIW_Radiator_tie',tie,(0,-.002,-.002),'structure')
    shelf=[]
    for z,y in ((-1.41,.881),(-1.46,.905),(-1.57,.920),(-1.725,.933)):
        shelf.append([(x,y-.021*(x/.716)**2,z) for x in (-.716,-.64,-.42,-.20,0,.20,.42,.64,.716)])
    closed_grid('BIW_Parcel_shelf',shelf,(0,-.004,0),'structure')
    rows=[]
    for y,z in ((.32,-1.25),(.45,-1.34),(.64,-1.388),(.872,-1.416)):
        rows.append([(x,y,z+.012*(x/.725)**2) for x in (-.725,-.53,-.31,0,.31,.53,.725)])
    closed_grid('BIW_Rear_seat_bulkhead',rows,(0,-.002,-.002),'structure')

def body_cage(p, longitudinal_panel=False):
    # Side-view registration against the four-panel reference, with the axle
    # datums and boot lip held fixed. One deformation covers both sides of each seam.
    def ramp(a,b,v):
        t=max(0,min(1,(v-a)/(b-a)))
        return t*t*(3-2*t)
    x,y,z=p
    roof=.145*ramp(.30,1.16,-z)*(1-ramp(1.82,2.23,-z))*ramp(.78,1.03,y)
    nose=.057*ramp(1.71,2.04,z)*ramp(.60,.86,y)
    return refine_ashford_nose(x,y,z,z+roof-nose,longitudinal_panel)

def fit_exterior_envelope():
    for ob in bpy.context.scene.objects:
        if ob.type!='MESH' or ob.name.startswith('Cut_'):continue
        longitudinal = ob.name.startswith(('Body_FrontFender','Hood_OuterPressing','Hood_InnerRib',
                                           'BIW_Inner_apron_','BIW_Upper_rail_'))
        for v in ob.data.vertices:
            x,by,y=v.co
            x,y,z=body_cage((x,y,-by),longitudinal)
            if 'FrontValance' in ob.name:
                y-=.026*max(0,min(1,(.475-y)/.14))
            v.co=xyz((x,y,z))
        ob.data.update()

def cut_physical_sections():
    # Slice existing left-side stampings after the proportion correction. The
    # generated inspection coupons retain both skins, the actual curvature and gauge.
    axes={'A':((-.747,1.22,.548),(-.14,.48,-.55)),
          'B':((-.750,1.19,-.320),(-.14,.48,0)),
          'C':((-.746,1.24,-1.385),(-.14,.48,.36)),
          'Sill':((-.801,.334,.16),(0,0,1))}
    for name,(point,direction) in axes.items():
        tangent=Vector(direction).normalized();start=Vector(point)
        # Left side grows less negative towards roof height.
        if name!='Sill':tangent.x=abs(tangent.x)
        c=Vector(xyz(body_cage(start)))
        delta=Vector(xyz(body_cage(start+tangent*.035)))-c
        axis=delta.normalized();x=Vector((1,0,0));x=(x-axis*x.dot(axis)).normalized()
        up=axis.cross(x).normalized()
        for layer in ('Outer','Inner'):
            original=bpy.data.objects['BIW_L_'+name+'_'+layer]
            bm=bmesh.new();bm.from_mesh(original.data)
            for sign in (-1,1):
                geo=list(bm.verts)+list(bm.edges)+list(bm.faces)
                bmesh.ops.bisect_plane(bm,geom=geo,dist=1e-8,plane_co=c+sign*.032*axis,
                                      plane_no=sign*axis,clear_outer=True)
            edges=[e for e in bm.edges if e.is_boundary]
            if not edges:raise ValueError('No open edges on cut '+name)
            bmesh.ops.holes_fill(bm,edges=edges)
            for v in bm.verts:
                p=v.co-c;v.co=xyz((p.dot(x),p.dot(up),p.dot(axis)))
            bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
            out=bpy.data.meshes.new('Cut '+name+' '+layer);bm.to_mesh(out);bm.free()
            ob=bpy.data.objects.new('Cut_'+name+'_'+layer,out);bpy.context.collection.objects.link(ob)
            out.materials.append(original.data.materials[0])

if __name__=='__main__':
    for source in ('exterior.py','rear_refine.py','rear_glazing.py'):
        path=HERE/source
        exec(compile(path.read_text(encoding='utf-8'),str(path),'exec'))
    structure()
    build_exterior()
    refine_rear()
    end_structures()
    refine_glazing()
    fit_exterior_envelope()
    cut_physical_sections()
    for suffix,point in [('Origin',(0,0,0)),('X',(1,0,0)),('Up',(0,1,0)),('Nose',(0,0,1))]:
        anchor('Axis_'+suffix,point)
    for side,name in ((-1,'L'),(1,'R')):
        for z,end in ((1.34,'F'),(-1.34,'R')):
            anchor('Ref_Wheel'+end+name,(side*.78,.31,z))
    for name,pos in HOOD_ANCHORS.items():anchor('Ref_'+name,body_cage(pos))
    # Coupons sit outside the display model in Blender, and are isolated for Unity inspection.
    for ob in list(bpy.context.scene.objects):
        if ob.name.startswith('Cut_'):
            ob.location.x+=3+['A','B','C','Sill'].index(ob.name.split('_')[1])*.4
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'Ashford64-Stage0.blend'),compress=True)
    bpy.ops.export_scene.fbx(filepath=str(OUT),axis_forward='-Z',axis_up='Y',
            add_leaf_bones=False,bake_anim=False,mesh_smooth_type='FACE',object_types={'MESH','EMPTY'})
