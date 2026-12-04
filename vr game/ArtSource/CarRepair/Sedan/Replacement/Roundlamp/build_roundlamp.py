import sys,math,bpy,bmesh,json
import numpy as np
from pathlib import Path
from mathutils import Matrix,Vector
src,maps,out,art=map(Path,sys.argv[-4:]);out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.gltf(filepath=str(src))
ob=next(o for o in bpy.context.scene.objects if o.type=='MESH')
ob.data.transform(ob.matrix_world);ob.parent=None;ob.matrix_world=Matrix.Identity(4)
mesh=ob.data;a=np.empty(len(mesh.vertices)*3,'f');mesh.vertices.foreach_get('co',a);a=a.reshape(-1,3)
srcx,srcy,h=a.T.copy();z=np.interp(srcx,[-.951,-.660,.476,.951],[2.32,1.419,-1.401,-2.42]);h=(h+.232)/.465*1.435+.045
a[:]=np.column_stack((-srcy*2.71,-z,h));mesh.vertices.foreach_set('co',a.flatten());mesh.update()
bpy.context.view_layer.objects.active=ob
mod=ob.modifiers.new('Workshop geometry','DECIMATE');mod.ratio=.101;bpy.ops.object.modifier_apply(modifier=mod.name)
mat=ob.data.materials[0];mat.name='Roundlamp bodywork'
nt=mat.node_tree;bs=next(n for n in nt.nodes if n.type=='BSDF_PRINCIPLED')
base=nt.nodes.new('ShaderNodeTexImage');base.image=bpy.data.images.load(str(maps/'Enamel.jpg'));nt.links.new(base.outputs['Color'],bs.inputs['Base Color'])
ng=nt.nodes.new('ShaderNodeTexImage');ng.image=bpy.data.images.load(str(maps/'Normal.png'));ng.image.colorspace_settings.name='Non-Color'
nm=nt.nodes.new('ShaderNodeNormalMap');nt.links.new(ng.outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs['Normal'],bs.inputs['Normal'])
orm=nt.nodes.new('ShaderNodeTexImage');orm.image=bpy.data.images.load(str(maps/'Orm.png'));orm.image.colorspace_settings.name='Non-Color'
sep=nt.nodes.new('ShaderNodeSeparateColor');nt.links.new(orm.outputs['Color'],sep.inputs[0]);nt.links.new(sep.outputs[1],bs.inputs['Roughness']);nt.links.new(sep.outputs[2],bs.inputs['Metallic'])
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
if ob.data.has_custom_normals:
 bpy.context.view_layer.objects.active=ob;bpy.ops.mesh.customdata_custom_splitnormals_clear()
ob.data.calc_loop_triangles()
sourcePos=[v.co.copy() for v in ob.data.vertices];sourceNormal=[v.normal.copy() for v in ob.data.vertices]
sourceTris=[tuple(t.vertices) for t in ob.data.loop_triangles]
guide=BVHTree.FromPolygons(sourcePos,sourceTris,all_triangles=True)
bm=bmesh.new();bm.from_mesh(ob.data)
def sliceAt(point,normal):
 bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),dist=.000006,plane_co=point,plane_no=normal)
# A continuous tapered cut follows the hood shut lines in the top view.
for depth in [.955,2.204,-1.67,-2.34,-1.25,.42]:sliceAt((0,-depth,0),(0,1,0))
# Roll the leading edge around the grille rather than lifting portions of the grille with the lid.
for sign in (-1,1):
 sliceAt((0,-2.175,0),(sign*.24,-1,0))
for sign in [-1,1]:
 slope=(.550-.685)/(2.204-.955)
 sliceAt((sign*(.685-slope*.955),0,0),(1,sign*slope,0))
# Preserve the seam of the opening ticket as the hood rotates. Trace only the top skin above the radiator.
bm.normal_update()
def part(f):
 cx,y,h=f.calc_center_median();x=-cx;z=-y;w=abs(x)
 if .95499<z and z+.24*w<2.17501 and w<.685+slope*(z-.955)+.00001 and h>.80 and f.normal.z>.12:
  hit=guide.ray_cast((cx,y,2),(0,0,-1))[0]
  if hit and abs(hit.z-h)<.014:return 'HoodPanel'
 if -2.34001<z<-1.66999 and w<.65 and h>.82:return 'TrunkPanel'
 if -1.25001<z<.42001 and h>1.335 and w<.70:return 'Roof panel'
 for letter,ax in [('F',1.419),('R',-1.401)]:
  if w>.555 and ((z-ax)/.325)**2+((h-.37)/.337)**2<1.04:return 'Wheel_'+letter+('R' if x>0 else 'L')
 if z>2.072 and ((w-.713)/.121)**2+((h-.732)/.127)**2<1 and f.normal.y<-.45:return 'Workshop '+('left' if x>0 else 'right')+' lamp reflector'
 if z>2.107 and .36<h<.575:return 'Formed exterior trim'
 if -.99<z<.86 and w>.71 and .31<h<1.02:return 'Door_'+('F' if z>-.15 else 'R')+('R' if x>0 else 'L')
 return 'BodyShell'
# Folded scan remnants just under the skin are disconnected from the stationary
# wings. Leaving them on the body wedges the bonnet at the first few degrees.
def trapped_flash(face):
 if part(face)!='BodyShell':return False
 for vert in face.verts:
  x,y,height=vert.co;depth=-y
  if depth<.968 or depth+.24*abs(x)>2.16 or abs(x)>.67+slope*(depth-.955):return False
  hit=guide.ray_cast((x,y,2),(0,0,-1))[0]
  if not hit or abs(height-hit.z)>.024:return False
 return True
flash=[face for face in bm.faces if trapped_flash(face)]
print('Removed stationary bonnet flash:',len(flash))
bmesh.ops.delete(bm,geom=flash,context='FACES')
keys={};placeholders=[]
for f in bm.faces:
 name=part(f)
 if name not in keys:
  keys[name]=len(keys);m=bpy.data.materials.new('partition '+name);placeholders.append(m)
 f.material_index=keys[name]
ob.data.materials.clear()
for m in placeholders:ob.data.materials.append(m)
bm.to_mesh(ob.data);bm.free();ob.data.update()
bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.separate(type='MATERIAL');bpy.ops.object.mode_set(mode='OBJECT')
pieces=[]
for o in [o for o in bpy.context.scene.objects if o.type=='MESH']:
 p=o.data.polygons[0];name=o.data.materials[p.material_index].name.removeprefix('partition ');o.name=name;o.data.materials.clear();o.data.materials.append(mat);pieces.append(o)
 for f in o.data.polygons:f.material_index=0
 if name=='HoodPanel':
  # Clearance for the rolled lip along the fixed outer wings and nose.
  for vertex in o.data.vertices:
   vertex.co.x*=.992
   vertex.co.y=-1.54+(vertex.co.y+1.54)*.991
  o.data.update()
  dark=bpy.data.materials.new('Hood inner steel');dark.use_nodes=True;b=dark.node_tree.nodes.get('Principled BSDF');b.inputs['Base Color'].default_value=(.065,.053,.047,1);b.inputs['Roughness'].default_value=.78
  o.data.materials.append(dark);solid=o.modifiers.new('Folded inner skin','SOLIDIFY');solid.thickness=.008;solid.material_offset=1;solid.material_offset_rim=1;bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=solid.name)
# Sample the pre-cut surface so a bonnet edge never inherits the normals of its folded underside.
for o in pieces:
 mesh=o.data;mesh.update();custom=[(0,0,1)]*len(mesh.loops);cache={}
 for f in mesh.polygons:
  f.use_smooth=True
  for i in f.loop_indices:
   vertex=mesh.loops[i].vertex_index
   if vertex not in cache:
    co=mesh.vertices[vertex].co;hit,normal,idx,dist=guide.find_nearest(co)
    tri=sourceTris[idx]
    n=barycentric_transform(hit,*[sourcePos[j] for j in tri],*[sourceNormal[j] for j in tri]).normalized()
    cache[vertex]=n if n.length_squared>.5 else normal
   n=cache[vertex]
   if f.material_index>0:n=-n if n.dot(f.normal)<-.55 else f.normal
   custom[i]=n
 mesh.normals_split_custom_set(custom)
# Fit a pair of period red tail lenses to the generated tail panel.
def finish(name,col,metal,rough):
 m=bpy.data.materials.new(name);m.diffuse_color=(*col,1);m.use_nodes=True;b=m.node_tree.nodes.get('Principled BSDF');b.inputs['Base Color'].default_value=(*col,1);b.inputs['Roughness'].default_value=rough;b.inputs['Metallic'].default_value=metal;return m
gasket=finish('Lamp gasket',(.034,.031,.028),.14,.58);red=finish('Rear lamp ruby',(.37,.014,.009),.12,.25);clear=finish('Reverse lens',(.58,.54,.44),.23,.3)
body=next(o for o in pieces if o.name=='BodyShell');bvh=__import__('mathutils.bvhtree',fromlist=['BVHTree']).BVHTree.FromObject(body,bpy.context.evaluated_depsgraph_get())
lights=[]
for sign in [-1,1]:
 hit=bvh.ray_cast(Vector((sign*.636,3,.688)),Vector((0,-1,0)))[0]
 if hit is None:continue
 for label,dx,dy,w,h,d,material in [('Bezel',0,0,.292,.106,.034,gasket),('Tail',.023,.021,.228,.076,.021,red),('Reverse',-.108,.021,.031,.072,.022,clear)]:
  bpy.ops.mesh.primitive_cube_add(size=1,location=(sign*(.636+dx),hit.y+dy,.688));o=bpy.context.object;o.name=label;o.dimensions=(w,d,h);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);be=o.modifiers.new('Lens radius','BEVEL');be.width=.009;be.segments=3;bpy.ops.object.modifier_apply(modifier=be.name);o.data.materials.append(material);lights.append(o)
# Underside of a front-engine, rear-wheel-drive 1960s sedan, in the existing wheelbase.
metal=finish('Underfloor steel',(.078,.077,.068),.48,.62)
iron=finish('Axle iron',(.045,.040,.035),.43,.69)
pipe=finish('Exhaust steel',(.19,.15,.11),.61,.64)
def block(name,center,dimensions,material,bevel):
 bpy.ops.mesh.primitive_cube_add(size=1,location=center);o=bpy.context.object;o.name=name;o.dimensions=dimensions;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 mod=o.modifiers.new('Rolled rim','BEVEL');mod.width=bevel;mod.segments=3;bpy.ops.object.modifier_apply(modifier=mod.name);o.data.materials.append(material);lights.append(o)
def rod(name,a,b,r,material):
 a=Vector(a);b=Vector(b);axis=b-a;bpy.ops.mesh.primitive_cylinder_add(vertices=12,radius=r,depth=axis.length,location=(a+b)/2);o=bpy.context.object;o.rotation_euler=axis.to_track_quat('Z','Y').to_euler();o.name=name;o.data.materials.append(material);lights.append(o)
block('Pressed fuel tank',(.055,1.80,.233),(1.10,.63,.114),metal,.062)
for x in [-.29,.36]:block('Fuel tank strap',(x,1.80,.172),(.036,.55,.012),iron,.005)
rod('Rear axle',(-.69,1.401,.31),(.69,1.401,.31),.050,iron)
bpy.ops.mesh.primitive_uv_sphere_add(segments=24,ring_count=12,location=(0,1.401,.31));diff=bpy.context.object;diff.scale=(.159,.169,.127);diff.data.materials.append(iron);lights.append(diff)
rod('Propeller shaft',(0,1.37,.29),(0,-.84,.29),.041,metal)
route=[(-.22,-1.42,.27),(-.29,-.70,.224),(-.34,.43,.212),(-.49,1.09,.23),(-.58,1.41,.35),(-.61,1.68,.225),(-.63,2.32,.205)]
for a,b in zip(route,route[1:]):rod('Exhaust pipe',a,b,.026,pipe)
block('Seamed muffler',(-.34,.25,.213),(.195,.54,.099),metal,.046)
for x in [-.51,.51]:
 block('Chassis reinforcement',(x,-.09,.247),(.069,2.32,.063),iron,.018)
for sign in [-1,1]:
 hit=bvh.ray_cast(Vector((sign*.636,3,.688)),Vector((0,-1,0)))[0]
 if hit:
  for k in range(5):block('Lens flute',(sign*(.59+.029*k),hit.y+.033,.689),(.006,.004,.055),red,.0015)
if lights:
 bpy.ops.object.select_all(action='DESELECT');[o.select_set(True) for o in lights];bpy.context.view_layer.objects.active=lights[0];bpy.ops.object.join();o=lights[0];o.name='Workshop Body mouldings';o.data.transform(o.matrix_world);o.matrix_world=Matrix.Identity(4);pieces.append(o)
# Fold the exposed fender edges inward around the engine opening.
v=[];faces=[]
for sign in [-1,1]:
 start=len(v)
 for k in range(28):
  z=.955+(2.036-.955)*k/27;width=.685+slope*(z-.955)
  x=sign*(width+.008);hit=guide.ray_cast((x,-z,2),(0,0,-1))[0]
  height=hit.z if hit else .88
  v.extend([(x,-z,height-.010),(sign*(width-.019),-z,height-.036),(sign*(width-.019),-z,height-.115)])
  if k:
   a=start+3*(k-1)
   for j in range(2):
    face=[a+j,a+j+1,a+j+4,a+j+3];faces.append(face if sign>0 else face[::-1])
mesh=bpy.data.meshes.new('Bonnet edge returns');mesh.from_pydata(v,[],faces);mesh.materials.append(gasket);mesh.update()
apron=bpy.data.objects.new('Workshop Lamp covers',mesh);bpy.context.collection.objects.link(apron);pieces.append(apron)
sys.path.insert(0,str(Path(__file__).resolve().parent))
from engine_bay_panels import make_bay_panels
make_bay_panels(guide,pieces,(bpy.data.materials['Hood inner steel'],metal,gasket,iron))
from bonnet_hinges import make_hinges, animate_preview
links=make_hinges(guide,pieces,iron,pipe)
# Bisecting a triangulated scan can leave tiny zero-area slivers right on a cut.
# Remove those faces before writing either the GLB or the native meshes.
for o in pieces:
 bm=bmesh.new()
 bm.from_mesh(o.data)
 slivers=[face for face in bm.faces if face.calc_area()<1e-12]
 if slivers:
  bmesh.ops.delete(bm,geom=slivers,context='FACES')
  bm.to_mesh(o.data)
  o.data.update()
 bm.free()
for o in pieces:
 print('ROUND PART',o.name,len(o.data.polygons))
bpy.ops.object.select_all(action='DESELECT')
bpy.data.objects['Bonnet reinforcement'].parent=bpy.data.objects['HoodPanel']
animate_preview(bpy.data.objects['HoodPanel'],links)
for o in pieces:o.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(art/'Roundlamp-Service.glb'),export_format='GLB',use_selection=True,export_texcoords=True,export_normals=True,export_animation_mode='NLA_TRACKS')
# Unity mesh exchange stores metre-space geometry. The existing workshop converter handles winding and tangent discontinuities.
script=(art.parents[2]/'ShiftVehicles/bake_workshop_gameplay_meshes.py')
shared=script.read_text(encoding='utf-8-sig');ctx={'np':np,'struct':__import__('struct'),'out':out,'records':[],'describe':lambda m,c:m.name}
exec(shared[shared.index('def write_mesh('):shared.index('def proxy(')],ctx)
for o in pieces:ctx['write_mesh'](o.name,[o],'Roundlamp')
(out/'parts.json').write_text(json.dumps(ctx['records']))


(out/'hinges.json').write_text(json.dumps({'pairs':[{'lower':lo.name,'upper':hi.name,
    'base':dict(zip('xyz',base)), 'elbow':dict(zip('xyz',k+offset)),
    'top':dict(zip('xyz',top+offset))} for lo,hi,base,k,top,offset in links]}))
