"""Consolidate details by removable part and preserve shared assembly references."""
import numpy as np
def clean_surface(me):
    bm=bmesh.new();bm.from_mesh(me)
    bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=.0000003)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    for face in list(bm.faces):
        if face.calc_area()<6e-11:bm.faces.remove(face)
    for edge in list(bm.edges):
        if not edge.link_faces:bm.edges.remove(edge)
    for vert in list(bm.verts):
        if not vert.link_faces:bm.verts.remove(vert)
    bm.normal_update();bm.to_mesh(me);bm.free();me.update()

def paint_map(car,mat):
    rng=np.random.default_rng(list(specs).index(car)+457)
    dim=512
    u,v=np.meshgrid(np.arange(dim)/dim,np.arange(dim)/dim)
    # Low frequency variation, scattered chips and sill grime, in one common body projection.
    noise=rng.normal(0,1,(dim,dim))
    cloud=(np.sin(18*u+5*np.sin(11*v))+.6*np.sin(27*v+2*np.sin(8*u)))/1.6
    grime=np.clip((.38-v)/.26,0,1)**2
    wear=np.clip(.984+.014*cloud+.004*noise-.15*grime,0,1)
    rgba=np.ones((dim,dim,4),dtype='f')
    base=np.array(mat.diffuse_color[:3]);rgba[:,:,:3]=base[None,None,:]*wear[:,:,None]
    chips=(rng.random((dim,dim))<(.00012+.005*grime)) & (cloud<.20)
    rgba[chips,:3]=(.095,.069,.047)
    img=bpy.data.images.new(car+' enamel',width=dim,height=dim,alpha=False)
    img.pixels.foreach_set(rgba.ravel());img.filepath_raw=str(OUTPUT/(car+'-enamel.png'));img.file_format='PNG';img.save();img.pack()
    tex=mat.node_tree.nodes.new('ShaderNodeTexImage');tex.image=img
    bs=mat.node_tree.nodes.get('Principled BSDF');mat.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
def assemble(car,paint):
    bpy.context.view_layer.update();layerobjs={};palette={}
    for path,objects in sorted(groups.items()):
        bpy.ops.object.select_all(action='DESELECT')
        for ob in objects:ob.select_set(True)
        bpy.context.view_layer.objects.active=objects[0]
        bpy.ops.object.convert(target='MESH')
        bpy.ops.object.join()
        ob=bpy.context.object
        saved=ob.matrix_world.copy();ob.data.transform(saved);ob.matrix_world=Matrix.Identity(4)
        clean_surface(ob.data)
        layerobjs[path]=ob
        uv=ob.data.uv_layers.get('Body projection') or ob.data.uv_layers.new(name='Body projection')
        ob.data.uv_layers.active=uv
        for poly in ob.data.polygons:
            for i in poly.loop_indices:
                p=ob.data.vertices[ob.data.loops[i].vertex_index].co
                if abs(poly.normal.y)>.69: xy=(.5+p.x/2.2,p.z/2.3)
                elif abs(poly.normal.z)>.69:xy=(.5-p.y/5.2,.5+p.x/2.25)
                else:xy=(.5-p.y/5.2,p.z/2.3)
                uv.data[i].uv=xy
        for m in ob.data.materials:
            if not m:continue
            bs=m.node_tree.nodes.get('Principled BSDF') if m.use_nodes else None
            palette[m.name]=dict(name=m.name,rgb=list(m.diffuse_color[:3]),alpha=m.diffuse_color[3],metal=bs.inputs['Metallic'].default_value if bs else .1,smooth=1-bs.inputs['Roughness'].default_value if bs else .5,paint=m==paint)
    paint_map(car,paint)
    # Alternate parts use the same installation frame, with exactly one fitted at a time.
    if car=='CourierVan':
        base='Running gear/Wheel RR/Tyre'
        old=layerobjs[base];flat=old.copy();flat.data=old.data.copy()
        bpy.context.scene.collection.objects.link(flat)
        for v in flat.data.vertices:
            z=v.co.z
            if z<.135:
                t=(.135-z)/.135
                v.co.z=.135*max(0,z/.135)**1.68
                v.co.x+=(v.co.x-.88)*.34*t*t
        flat.data.update();layerobjs['Running gear/Wheel RR/Loaded tyre']=flat
    if car=='MarlinHatch':
        for leaf in ('Housing','Knob'):
            base='Cabin/Dashboard/Fan switch/'+leaf
            old=layerobjs[base];spare=old.copy();spare.data=old.data.copy()
            bpy.context.scene.collection.objects.link(spare)
            if leaf=='Knob':spare.data.materials[0]=bpy.data.materials['Graphite polymer']
            layerobjs[base.replace('Fan switch','Replacement switch')]=spare
    world_bounds=bounds_cache(layerobjs.values())
    paths=sorted({p for k in layerobjs for p in ['/'.join(k.split('/')[:i]) for i in range(1,len(k.split('/'))+1)]},key=lambda p:(p.count('/'),p))
    # FBX node names must be globally unique. Prefix each with its assembly's readable name.
    collideroot=bpy.context.scene.collection
    nodes={}; origins={};inventory=[]
    for path in paths:
        ob=layerobjs.get(path)
        if path in pivots:pos=xyz(pivots[path])
        else:
            # Bound boxes are cached; mesh vertices are now in vehicle coordinates.
            matches=[o for k,o in layerobjs.items() if k==path or k.startswith(path+'/')]
            coords=[]
            for o in matches:
                lo,hi=world_bounds[o.as_pointer()]
                coords.extend([lo,hi])
            pos=Vector([(min(p[i] for p in coords)+max(p[i] for p in coords))*.5 for i in range(3)])
        if ob is None:
            ob=bpy.data.objects.new('Assembly',None);collideroot.objects.link(ob)
        else:ob.data.transform(Matrix.Translation(-pos))
        parent=path.rpartition('/')[0]
        ob.name=path.replace('/',' - ')
        if parent:ob.parent=nodes[parent]
        ob.location=pos-origins.get(parent,Vector())
        ob.empty_display_size=.06
        nodes[path]=ob;origins[path]=pos
        inventory.append(dict(path=path,node=ob.name,mesh=ob.type=='MESH'))
        if 'Replacement' in path or 'Loaded tyre' in path:
            ob.hide_set(True);ob.hide_render=True
    for c in list(bpy.data.collections):
        if not c.objects and not c.children:bpy.data.collections.remove(c)
    bpy.context.view_layer.update()
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_distance=6.4
            area.spaces.active.region_3d.view_location=(0,0,.78)
            area.spaces.active.shading.color_type='MATERIAL'
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/(car+'.blend')),compress=True)
    bpy.ops.export_scene.fbx(filepath=str(OUTPUT/(car+'.fbx')),axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,object_types={'EMPTY','MESH'},path_mode='STRIP',apply_unit_scale=True)
    (OUTPUT/(car+'.json')).write_text(json.dumps(dict(nodes=inventory,finishes=list(palette.values())),indent=1))
    print('Fleet model',car,len(layerobjs),len(nodes))
def bounds_cache(objects):
    result={}
    for ob in objects:
        a=np.empty(len(ob.data.vertices)*3,dtype='f');ob.data.vertices.foreach_get('co',a)
        pts=a.reshape(-1,3);result[ob.as_pointer()]=(pts.min(axis=0),pts.max(axis=0))
    return result
