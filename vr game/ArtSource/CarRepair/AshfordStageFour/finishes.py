"""Map evaluated, named Ashford parts to PBR atlases before assembly/FBX batching."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zlib

import bpy
from mathutils import Vector
from atlas_layout import SIZE,VIEWS,GAUGE,LABEL,SPECS,tile,norm_view,into_rect

HERE=Path(__file__).resolve().parent
OUT=HERE.parents[2]/'Assets/AshfordStageFour/Textures'
CABIN_KEYS={'DashVinyl':'Dash','HardTrim':'Hard','Recess':'Recess','BrushedMetal':'Metal','Walnut':'Walnut',
    'SeatVelour':'Velour','SeatBolster':'Bolster','Piping':'Piping','Carpet':'Carpet','Stitch':'Stitch','Needle':'Needle','SafetyRed':'Safety'}
ENGINE_KEYS={'BlockIron':'Block','CastAluminium':'Alloy','MachinedAlloy':'Machined','ValveEnamel':'Valve',
    'ShieldAluminized':'Shield','ZincFastener':'Zinc','FerrousOxide':'Oxide','MouldedPhenolic':'Phenolic',
    'Graphite':'Graphite','Rubber':'Rubber','FilterPaper':'Paper','FilterSeal':'FilterSeal','CoreFins':'Fins',
    'WindingCopper':'Copper','HoseMark':'HoseInk','Ceramic':'Ceramic','Door Case black':'Case',
    'Door Graphite EPDM':'Rubber','Door Zinc hardware':'Zinc','Door Satin nickel':'Satin',
    'LampBlackHousing':'Insulator','LampSealRubber':'Sleeve','LampContactBrass':'Brass','LampBrightBezel':'Satin',
    'Bay Oxide Red':'Red','Bay Safety Ochre':'Ochre','Bay Rotor Iron':'Rotor','Bay Ivory Nylon':'Nylon',
    'Bay Glycol':'Fluid','structure':'Iron','inside':'Undercoat','trim':'Graphite'}
CABIN_DOOR={'Door Petrol vinyl':'Card','Door Deep teal welting':'Piping','Door Grained kick vinyl':'Scuff',
    'Door Graphite EPDM':'Recess','Door Case black':'Hard','Door Dark bakelite':'Bakelite',
    'Door Woven teal cloth':'Velour','Door Satin nickel':'Metal','Door Zinc hardware':'Metal'}
SOURCE_GLASS={'LampClearFlutedGlass':'Clear','LampAmberFlutedGlass':'Amber','LampRedFlutedGlass':'Red','LampReverseFlutedGlass':'Reverse'}
COACH_SOURCE={'inside':'Undercoat','trim':'BlackTrim','rim':'Steel','structure':'Steel','Door Case black':'Handle',
    'Door Graphite EPDM':'Seal','Door Zinc hardware':'Bolt','Door Satin nickel':'Nickel','Door Dark bakelite':'BlackTrim',
    'LampSealRubber':'Seal','LampBlackHousing':'Grille','LampBrightBezel':'Bezel','LampReflectorAlloy':'Reflector',
    'LampBulbCapsule':'Bulb','LampContactBrass':'Brass','LampAmberBacking':'Amber','LampRedBacking':'Ruby','rubber':'WheelSide'}
PANELS=('Hood_OuterPressing','Deck_OuterPressing','BIW_Roof_skin','Body_FrontFender','Body_RearQuarter','Body_OuterRocker')
PAINTED=('Body_','BIW_','Door','Hood_','Deck_','BonnetFixed_ScuttleBridge','BootFixed_BacklightBridge')

def material_key(name,group,original):
    if 'MirrorGlass' in name:return 'Coachwork','Mirror'
    if original in SOURCE_GLASS:return 'LampGlass',SOURCE_GLASS[original]
    if original=='glass':
        if 'Mirror' in name:return 'Coachwork','Mirror'
        return 'Glazing','pane'
    if original=='Bay Coolant Polymer':return 'Reservoir','bottle'
    if original=='S4_GaugeArtworkSource':return 'Cabin','instrument'
    if original.startswith('Cabin_'):return 'Cabin',CABIN_KEYS[original[6:]]
    if original=='Bay Service Decals':return 'Engine','label'
    if group in ('LuggageTub','BodyWheelhouses'):
        return 'Coachwork','TrunkFelt' if group=='LuggageTub' else 'Undercoat'
    if name.startswith('Wiper'):
        return 'Engine','Sleeve' if any(t in name for t in ('Squeegee','Pedestal','SpringCover')) else 'BlackWiper'
    if group in ('BayFixed','EngineFixed','ChassisRails','EngineUndertray','LampPlug','LampPlugLatch','HoodPropRod') or original.startswith(('Powertrain_','Bay ')) or group.startswith(('Battery','Airbox','Radiator','Harness')):
        key=original.replace('Powertrain_','')
        return 'Engine',ENGINE_KEYS.get(key, 'Jamb' if key=='clay' else 'Case')
    if name.startswith('Wheel'):
        key='WheelSide' if 'Tire' in name else 'Bolt' if 'Lug' in name or 'Spindle' in name else 'WheelDish' if 'Hub' in name else 'WheelPaint'
        return 'Coachwork',key
    if name.startswith('BIW_') and original=='structure':
        if any(k in name for k in ('_Inner','_glazing_rebate','_header','_Roof_bow','_Floor_tunnel','Cowl_toe_board','_Parcel_shelf','_Rear_seat_bulkhead')):
            return 'Coachwork','BlackTrim'
        return 'Coachwork','Jamb'
    if original=='clay':
        inner=any(s in name for s in ('DrawnInner','HemLand','StrikerDoubler','HingeEar','HemmedInner','Hinge__','BoltedLeaf','__Leaf','__Knuckle','_Inner','_apron','_toe_board','_Floor','_bulkhead','_Parcel','_bow','_opening_flange','_Upper_rail','_Luggage_gutter','BIW_Radiator_tie'))
        return 'Coachwork','Jamb' if inner or not name.startswith(PAINTED) else 'paint'
    if name.startswith('Door') and original in CABIN_DOOR and any(s in name for s in ('_Card__','_Armrest__','_InsideRelease','_WindowCrank')):
        return 'Cabin',CABIN_DOOR[original]
    if name.startswith('Body_') and 'Bumper' in name:return 'Coachwork','Nickel' if 'BrightStrip' in name else 'Bumper'
    if 'Grille' in name:return 'Coachwork','Grille'
    if any(s in name for s in ('WindscreenSeal','BacklightSeal','GlassRun','BeltSeal','Seal__','RubStrip')):return 'Coachwork','Seal'
    if 'Window' in name and ('Bright' in name or 'Trim' in name):return 'Coachwork','WindowBright'
    if 'MirrorHousing' in name or 'MirrorStem' in name:return 'Coachwork','BlackTrim'
    if original not in COACH_SOURCE:raise ValueError(('Unknown finish',name,group,original))
    return 'Coachwork',COACH_SOURCE[original]

def coords(v):return (v.x,v.z,-v.y)

def projection_records(objects):
    result={key:{} for key in VIEWS}
    for o in objects:
        name=o.name
        side=name.startswith(('Body_FrontFender','Body_RearQuarter','Body_OuterRocker')) or name.startswith('Door') and name.endswith('OuterSkin')
        top=name in ('Hood_OuterPressing','Deck_OuterPressing','BIW_Roof_skin')
        if not (side or top) or 'RubStrip' in name:continue
        pts=[coords(o.matrix_world@v.co) for v in o.data.vertices]
        views=(('right' if sum(q[0] for q in pts)>0 else 'left',) if side else ('top',))
        if name.startswith('Body_FrontFender'): views+=('top','front')
        for view in views:
            x,y,X,Y=VIEWS[view]
            chart=[(round(5+u*(X-x-10)),round(5+v*(Y-y-10))) for p in pts for u,v in [norm_view(view,*p)]]
            result[view][name]=[[n for i in f.vertices for n in chart[i]] for f in o.data.polygons]
    return result

def recipes():
    out=[dict(name='S4_'+family,family=family,base=family+'_Base.png',mask=family+'_Mask.png',normal=family+'_Normal.png',
              color=[1,1,1,1],alpha=1,fresnelAlpha=1,roughness=.52,normalScale=1,coatSmoothness=.65)
         for family in ('Coachwork','Cabin','Engine')]
    for name,base,color,alpha,edge,rough in [
            ('Glazing','',[.82,.86,.87,1],.105,.46,.075),
            ('LampGlass','Optics_Base.png',[1,1,1,1],1,.81,.13),
            ('Reservoir','',[.85,.84,.67,1],.39,.66,.34)]:
        out.append(dict(name='S4_'+name,family=name,base=base,mask='',normal='Optics_Normal.png' if name=='LampGlass' else '',color=color,
             alpha=alpha,fresnelAlpha=edge,roughness=rough,normalScale=.70 if name=='LampGlass' else 0,coatSmoothness=.82))
    return out

def linear(v):return v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4

def make_material(recipe):
    m=bpy.data.materials.get(recipe['name']) or bpy.data.materials.new(recipe['name'])
    m.use_nodes=True
    nodes=m.node_tree.nodes; links=m.node_tree.links
    nodes.clear()
    output=nodes.new('ShaderNodeOutputMaterial')
    bs=nodes.new('ShaderNodeBsdfPrincipled')
    links.new(bs.outputs[0],output.inputs['Surface'])
    family=recipe['family']
    col=tuple(linear(c) for c in recipe['color'][:3])+(1.,)
    m.diffuse_color=col;bs.inputs['Base Color'].default_value=col
    bs.inputs['Roughness'].default_value=recipe['roughness']
    def tex(filename,data=False):
        target=str(OUT/filename);im=bpy.data.images.load(target,check_existing=True)
        if data:
            im.colorspace_settings.name='Non-Color'
            im.alpha_mode='CHANNEL_PACKED'
        t=nodes.new('ShaderNodeTexImage');t.image=im;t.label=filename
        return t
    if recipe['base']:
        base=tex(recipe['base'])
        if family=='LampGlass':base.image.alpha_mode='CHANNEL_PACKED'
        links.new(base.outputs['Color'],bs.inputs['Base Color'])
    if recipe['mask']:
        mk=tex(recipe['mask'],True);ch=nodes.new('ShaderNodeSeparateColor')
        links.new(mk.outputs['Color'],ch.inputs[0]);links.new(ch.outputs[0],bs.inputs['Metallic'])
        rough=nodes.new('ShaderNodeMath');rough.operation='SUBTRACT';rough.inputs[0].default_value=1
        links.new(mk.outputs['Alpha'],rough.inputs[1]);links.new(rough.outputs[0],bs.inputs['Roughness'])
        if family=='Coachwork':
            links.new(ch.outputs[2],bs.inputs['Coat Weight']);bs.inputs['Coat Roughness'].default_value=1-recipe['coatSmoothness']
        normal=nodes.new('ShaderNodeNormalMap');normal.inputs['Strength'].default_value=recipe['normalScale']
        links.new(tex(recipe['normal'],True).outputs['Color'],normal.inputs['Color'])
        links.new(normal.outputs['Normal'],bs.inputs['Normal'])
    else:
        # Match the low facing opacity and higher grazing-angle reflection used by Unity.
        mix=nodes.new('ShaderNodeMixRGB')
        mix.inputs[1].default_value=(recipe['alpha'],)*3+(1.,)
        mix.inputs[2].default_value=(recipe['fresnelAlpha'],)*3+(1.,)
        if family=='LampGlass':
            links.new(base.outputs['Alpha'],mix.inputs[1])
            # Tint quadrants use the same UV orientation as the original lens;
            # invert the atlas transform for exact sampling of the fluting.
            tc=nodes.new('ShaderNodeTexCoord')
            def vector_math(op,value,extra=None):
                node=nodes.new('ShaderNodeVectorMath');node.operation=op
                links.new(value,node.inputs[0])
                if extra is not None:node.inputs[1].default_value=extra
                return node.outputs[0]
            q=vector_math('MULTIPLY',tc.outputs['UV'],(2,2,1))
            q=vector_math('FRACTION',q)
            q=vector_math('SUBTRACT',q,(.0625,.0625,0))
            q=vector_math('MULTIPLY',q,(1/.875,1/.875,1))
            image=tex(recipe['normal'],True)
            image.extension='EXTEND'
            links.new(q,image.inputs['Vector'])
            bump=nodes.new('ShaderNodeNormalMap');bump.inputs['Strength'].default_value=.70
            links.new(image.outputs['Color'],bump.inputs['Color'])
            links.new(bump.outputs['Normal'],bs.inputs['Normal'])
        fres=nodes.new('ShaderNodeFresnel');fres.inputs['IOR'].default_value=1.49
        links.new(fres.outputs[0],mix.inputs[0]);links.new(mix.outputs[0],bs.inputs['Alpha'])
        bs.inputs['IOR'].default_value=1.49
        m.surface_render_method='DITHERED'
    return m

def part_uv(o,group,mats):
    mesh=o.data
    prev=[m.name for m in mesh.materials]
    keys=[material_key(o.name,group,n) for n in prev]
    if not keys:raise ValueError(('Mesh has no original finish',o.name))
    old_uv=mesh.uv_layers.active
    preserved=[d.uv.copy() for d in old_uv.data] if old_uv and any(k in ('label','instrument') or family=='LampGlass' for family,k in keys) else None
    layer=old_uv or mesh.uv_layers.new(name='UVMap')
    layer.name='UVMap';mesh.uv_layers.active=layer
    points=[coords(o.matrix_world@v.co) for v in mesh.vertices]
    low=[min(p[i] for p in points) for i in range(3)];high=[max(p[i] for p in points) for i in range(3)]
    span=[max(.00001,b-a) for a,b in zip(low,high)]
    nt=o.matrix_world.to_3x3().inverted().transposed()
    s=zlib.crc32(o.name.encode('utf-8'))
    slots=[]
    indices=[]
    for face in mesh.polygons:
        family,key=keys[face.material_index]
        if family not in slots:slots.append(family)
        indices.append(slots.index(family))
        n=coords(nt@face.normal)
        dominant=max(range(3),key=lambda i:abs(n[i]))
        if key=='WheelSide' and abs(n[0])<.45:key='WheelTread'
        if key=='paint' and (n[1]<-.49 and o.name in ('Deck_OuterPressing','Hood_OuterPressing','BIW_Roof_skin')):key='Jamb'
        if key=='paint':
            view=(('right' if n[0]>0 else 'left'),'top',('front' if n[2]>0 else 'rear'))[dominant]
            rect=VIEWS[view]
        elif key in ('instrument','label'):rect=GAUGE if key=='instrument' else LABEL
        elif family in SPECS: rect=tile(family,key)
        else:rect=None
        for li,vi in zip(face.loop_indices,face.vertices):
            q=points[vi]
            if key in ('instrument','label'):
                if preserved is None:raise ValueError(('Missing artwork UV',o.name))
                u,v=preserved[li]
                uv=into_rect(rect,u,1-v,0)
            elif key=='paint':
                u,v=norm_view(view,*q);uv=into_rect(rect,max(0,min(1,u)),max(0,min(1,v)))
            elif family=='LampGlass':
                if preserved is None:raise ValueError(('Missing fluted-lens UV',o.name))
                u,v=preserved[li]
                idx=('Clear','Amber','Red','Reverse').index(key)
                uv=(.5*(idx%2)+.03125+.4375*u,.5*(idx//2)+.03125+.4375*v)
            elif family not in SPECS:uv=(.5,.5)
            else:
                a,b=((2,1),(2,0),(0,1))[dominant]
                if key=='WheelSide':a,b=2,1
                # Retain physical texel density on small hardware and break up
                # wear repetition across fasteners and separately removable panels.
                minspan=.12 if family!='Cabin' else .42
                u=(q[a]-low[a])/max(minspan,span[a]);v=(q[b]-low[b])/max(minspan,span[b])
                scale=.72+((s>>8)%17)*.01
                if key=='WheelSide':scale=1.
                ox=(1-scale)*((s%37)/36);oy=(1-scale)*(((s>>16)%41)/40)
                uv=into_rect(rect,ox+u*scale,oy+(1-v)*scale,6)
            layer.data[li].uv=uv
    mesh.materials.clear()
    for family in slots:mesh.materials.append(mats[family])
    for face,idx in zip(mesh.polygons,indices):face.material_index=idx

def prepare(objects,group_by_name):
    pieces=list(objects)
    with tempfile.TemporaryDirectory(prefix='AshfordPaint-') as temp:
        projection=Path(temp)/'PanelProjections.json'
        projection.write_text(json.dumps(projection_records(pieces),separators=(',',':')),encoding='utf-8')
        uv=shutil.which('uv')
        if uv:
            cmd=[uv,'run','--no-project','--with','numpy==2.5.5','--with','pillow==13.0.0','python']
        else:cmd=[shutil.which('python') or 'python']
        subprocess.run(cmd+[str(HERE/'bake_atlases.py'),str(projection)],check=True)
    rules=recipes()
    (HERE/'materials.json').write_text(json.dumps(rules,indent=2),encoding='utf-8')
    mats={r['family']:make_material(r) for r in rules}
    for o in pieces:part_uv(o,group_by_name[o.name],mats)
    bpy.context.view_layer.update()
    return rules
