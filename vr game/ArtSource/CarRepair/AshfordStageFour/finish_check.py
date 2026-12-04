"""Check atlas assignments against the stored Stage 4 mesh and the registered Stage 3 lens UVs."""
import hashlib
import json
import sys
from pathlib import Path
import bpy
import numpy as np

HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from atlas_layout import tile,GAUGE,LABEL
PROJECT=HERE.parents[2]
OUT=PROJECT/'Assets/AshfordStageFour/Textures'

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def uv_array(ob):
    layer=ob.data.uv_layers.active
    assert layer and len(layer.data)==len(ob.data.loops),ob.name
    data=np.empty(len(layer.data)*2,dtype='f');layer.data.foreach_get('uv',data)
    return data.reshape(-1,2)
def image_array(p):
    im=bpy.data.images.load(str(p),check_existing=False)
    im.colorspace_settings.name='Non-Color';im.alpha_mode='CHANNEL_PACKED'
    w,h=im.size
    rows=np.empty(w*h*4,dtype='f');im.pixels.foreach_get(rows)
    bpy.data.images.remove(im)
    return np.rint(rows.reshape(h,w,4)*255).astype('uint8')
def sample(img,uv):
    xy=np.floor(uv*np.array([img.shape[1],img.shape[0]])).astype(int)
    return img[xy[:,1].clip(0,img.shape[0]-1),xy[:,0].clip(0,img.shape[1]-1)]
def stats(data):
    return [round(float(v),3) for v in np.percentile(data,[0,5,50,95,100])]
def range_check(uv,rect):
    x,y,X,Y=rect
    xp=uv[:,0]*2048;yp=(1-uv[:,1])*2048
    return bool(np.all((xp>=x-.01)&(xp<=X+.01)&(yp>=y-.01)&(yp<=Y+.01)))
def uv_area(ob,uv):
    ob.data.calc_loop_triangles()
    triangles=np.asarray([list(t.loops) for t in ob.data.loop_triangles],dtype='i')
    a,b,c=(uv[triangles[:,i]] for i in range(3))
    u=b-a;v=c-a
    return float(np.sum(np.abs(u[:,0]*v[:,1]-u[:,1]*v[:,0]))/2)

def main():
    blend=Path(bpy.data.filepath);source_hash=sha(blend)
    meshes={o.name:o for o in bpy.context.scene.objects if o.type=='MESH'}
    lens={name:o for name,o in meshes.items() if any(m.name=='S4_LampGlass' for m in o.data.materials)}
    service={name:o for name,o in meshes.items() if any(t in name for t in ('ServiceLegend','SpecificationLabel','HydraulicLegend','Battery_Legend','RatingLabel'))}
    with bpy.data.libraries.load(str(HERE.parent/'AshfordStageThree/Ashford64-Stage3.blend'),link=True) as (src,dest):
        dest.objects=[n for n in src.objects if n in lens or n in service]
    originals={o.name:o for o in dest.objects}
    optical=[]
    for name,o in sorted(lens.items()):
        orig=originals[name]; orig_mat=orig.data.materials[0].name
        index=next(i for i,k in enumerate(['Clear','Amber','Red','Reverse']) if k in orig_mat)
        uv=uv_array(o);target=uv_array(orig)
        decoded=(uv-np.array((.5*(index%2)+.03125,.5*(index//2)+.03125)))/.4375
        error=float(np.max(np.abs(decoded-target)))
        area=uv_area(o,uv)
        assert error<.000001 and area>.001 and np.all(np.ptp(decoded,axis=0)>.99),(name,error,area)
        optical.append(dict(part=name,source=orig_mat,max_uv_component_error=round(error,9),atlas_uv_triangle_area=round(area,6)))
    assert len(optical)==22,len(optical)
    original=PROJECT/'Assets/AshfordStageTwo/Textures/AshfordLampFlutes.png'
    saved=OUT/'Optics_Normal.png'
    assert sha(original)==sha(saved)
    normals=image_array(saved)
    assert min(np.std(normals[:,:,:2],axis=(0,1)))>5
    # Inspect actual UVs for all hard parts, including barrel journals and both arm assemblies.
    mask=image_array(OUT/'Engine_Mask.png')
    wipers=[]
    for name,o in meshes.items():
        if not name.startswith('Wiper'):continue
        uv=uv_array(o)
        k=next((k for k in ('BlackWiper','Sleeve') if range_check(uv,tile('Engine',k))),None)
        assert k and all(m.name=='S4_Engine' for m in o.data.materials),name
        pix=sample(mask,uv)
        wipers.append(dict(part=name,uv_zone=k,metallic_byte_range=[int(pix[:,0].min()),int(pix[:,0].max())],
                            smoothness_byte_range=[int(pix[:,3].min()),int(pix[:,3].max())]))
    assert all(r['smoothness_byte_range'][1]<=105 for r in wipers)
    boot=[o for n,o in meshes.items() if n=='Body_LuggageTub' or n.startswith('Body_TubFloorRib')]
    assert len(boot)==6
    assert all(range_check(uv_array(o),tile('Coachwork','TrunkFelt')) for o in boot)
    assert all(o.data.materials[0].name=='S4_Coachwork' for o in boot)
    paint=image_array(OUT/'Coachwork_Mask.png')
    paint_base=image_array(OUT/'Coachwork_Base.png')
    ps={}
    for name in ('Hood_OuterPressing','Body_FrontFenderL','DoorFL_OuterSkin','BIW_Roof_skin','Deck_OuterPressing'):
        ob=meshes[name];ob.data.calc_loop_triangles();uv=uv_array(ob)
        # Include interior face points for a dense sample of panel fields in addition to edges.
        tri=np.asarray([list(t.loops) for t in ob.data.loop_triangles],dtype='i')
        samples=[]
        for j in range(13):
            for k in range(13-j):
                a,b=j/12,k/12
                samples.append(uv[tri[:,0]]*(1-a-b)+uv[tri[:,1]]*a+uv[tri[:,2]]*b)
        values=np.concatenate(samples);px=sample(paint,values);bc=sample(paint_base,values)
        # Jamb strip UVs occupy the palette at lower-right and are excluded here.
        selected=~((values[:,0]>1040/2048)&(values[:,1]<(1-1700/2048)))
        px=px[selected];bc=bc[selected]
        assert px[:,2].max()>115 and np.ptp(px[:,2])>=14 and np.ptp(px[:,1])>=12,(name,px.min(0),px.max(0))
        ps[name]=dict(samples=len(px),base_srgb_median=np.median(bc[:,:3],axis=0).tolist(),
           channel_percentiles_min_p05_median_p95_max={key:stats(px[:,i]) for i,key in enumerate(('metallic','occlusion','coat','smoothness'))})
    report=dict(source=blend.name,source_sha256=source_hash,texture_sha256={p.name:sha(p) for p in sorted(OUT.glob('*.png'))},
       atlas_materials=sorted({m.name for o in meshes.values() for m in o.data.materials}),paint=ps,
       lamp_glass=dict(lens_meshes=len(lens),source_normal_sha256=sha(saved),size=[normals.shape[1],normals.shape[0]],
          normal_scale=.70,xy_standard_deviation_bytes=np.std(normals[:,:,:2],axis=(0,1)).round(4).tolist(),
          max_original_uv_component_error=max(r['max_uv_component_error'] for r in optical),parts=optical),
       luggage_floor=dict(tile='Coachwork / TrunkFelt',parts=sorted(o.name for o in boot)),
       matte_wipers=wipers)
    for group,p in [('instrument_art',HERE/'CabinInstruments.png'),('service_art',PROJECT/'Assets/AshfordStageThree/Textures/ServiceDecals.png')]:
        family,rect=('Cabin',GAUGE) if group=='instrument_art' else ('Engine',LABEL)
        img=image_array(OUT/(family+'_Base.png')); ref=image_array(p)
        x,y,X,Y=rect
        crop=img[2048-Y:2048-y,x:X,:3]
        error=int(np.abs(crop.astype(int)-ref[:,:,:3].astype(int)).max())
        assert error==0,(group,error)
        report[group]=dict(source_texture=p.name,width=X-x,height=Y-y,max_rgb_byte_error=error)
    embedded={}
    for mat_name in report['atlas_materials']:
        material=bpy.data.materials[mat_name]
        for node in material.node_tree.nodes:
            if node.type!='TEX_IMAGE' or not node.image:continue
            path=Path(bpy.path.abspath(node.image.filepath))
            if node.image.packed_file:
                stored=hashlib.sha256(node.image.packed_file.data).hexdigest()
                assert stored==report['texture_sha256'][path.name],('Embedded map differs',mat_name,path.name)
                embedded[path.name]=stored
    if blend.name=='Ashford64-Stage4.blend':assert set(embedded)==set(report['texture_sha256']),(embedded.keys(),report['texture_sha256'].keys())
    report['embedded_maps_match_disk']=sorted(embedded)
    assert sha(blend)==source_hash
    target=Path(sys.argv[sys.argv.index('--')+1]) if '--' in sys.argv else PROJECT/'Screenshots/Workshop/AshfordStageFour/Finish-checks.json'
    target.parent.mkdir(parents=True,exist_ok=True);target.write_text(json.dumps(report,indent=1),encoding='utf-8')
    print('Finish audit passed',len(optical),'lenses',len(wipers),'wiper components',source_hash,target)
if __name__=='__main__':main()
