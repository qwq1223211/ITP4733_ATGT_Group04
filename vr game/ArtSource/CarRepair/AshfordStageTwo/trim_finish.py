"""Thirty-two millimetre upholstery swatches and metre-scaled door-card UVs."""
from pathlib import Path
import math
import struct
import zlib
import bpy

def prepare(textures):
    textures.mkdir(parents=True,exist_ok=True)
    for cloth,filename in ((True,'Door-weave.png'),(False,'Door-grain.png')):
        size=128
        heights=[]
        for y in range(size):
            for x in range(size):
                u=x*math.tau/size
                v=y*math.tau/size
                if cloth:
                    warp=math.cos(12*u+.12*math.sin(4*v))
                    weft=math.cos(12*v+.10*math.sin(4*u))
                    height=.68*max(warp,weft)+.19*warp*weft*math.cos(6*u)*math.cos(6*v)
                else:
                    height=.38*math.sin(17*u+2*math.sin(7*v))*math.cos(13*v+1.1*math.cos(5*u))
                    height+=.20*math.sin(29*u+11*v)*math.cos(23*v-8*u)
                heights.append(height)
        def h(x,y):return heights[(y%size)*size+(x%size)]
        data=bytearray()
        for y in range(size):
            data.append(0)
            for x in range(size):
                dx=(h(x-1,y)-h(x+1,y))*.47
                dy=(h(x,y+1)-h(x,y-1))*.47
                length=math.sqrt(dx*dx+dy*dy+1)
                for v in (dx,dy,1):data.append(round(127.5*(1+v/length)))
        def chunk(k,p):return struct.pack('>I',len(p))+k+p+struct.pack('>I',zlib.crc32(k+p)&0xffffffff)
        png=b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',size,size,8,2,0,0,0))+chunk(b'IDAT',zlib.compress(data,9))+chunk(b'IEND',b'')
        (textures/filename).write_bytes(png)
        bitmap=bpy.data.images.load(str(textures/filename),check_existing=True)
        bitmap.colorspace_settings.name='Non-Color'
        bitmap.pack()
        hosts=['Door Woven teal cloth'] if cloth else ['Door Petrol vinyl','Door Grained kick vinyl']
        for host in hosts:
            material=bpy.data.materials[host]
            nodes=material.node_tree.nodes
            image=nodes.new('ShaderNodeTexImage')
            image.image=bitmap
            normal=nodes.new('ShaderNodeNormalMap')
            normal.inputs['Strength'].default_value=.47 if cloth else .27
            material.node_tree.links.new(image.outputs['Color'],normal.inputs['Color'])
            material.node_tree.links.new(normal.outputs['Normal'],nodes['Principled BSDF'].inputs['Normal'])
    for name,hexval,metal,smooth in (
            ('clay','6c3f40',.12,.47),('structure','5f4947',.16,.36),
            ('Door Woven teal cloth','77665b',0,.17),('Door Petrol vinyl','564945',0,.42),
            ('Door Deep teal welting','463a34',0,.35),('Door Grained kick vinyl','3b3330',0,.28)):
        rgb=[int(hexval[i:i+2],16)/255 for i in (0,2,4)]
        color=tuple(((v+.055)/1.055)**2.4 if v>.04045 else v/12.92 for v in rgb)+(1,)
        material=bpy.data.materials[name]
        material.diffuse_color=color
        material.use_nodes=True
        bs=material.node_tree.nodes['Principled BSDF']
        bs.inputs['Base Color'].default_value=color
        bs.inputs['Metallic'].default_value=material.metallic=metal
        bs.inputs['Roughness'].default_value=material.roughness=1-smooth
    names={'Door Petrol vinyl','Door Woven teal cloth','Door Grained kick vinyl'}
    for o in bpy.context.scene.objects:
        if o.type!='MESH' or not any(m and m.name in names for m in o.data.materials):continue
        layer=o.data.uv_layers.active or o.data.uv_layers.new(name='UVMap')
        for f in o.data.polygons:
            if o.data.materials[f.material_index].name not in names:continue
            n=f.normal
            for idx in f.loop_indices:
                p=o.matrix_world @ o.data.vertices[o.data.loops[idx].vertex_index].co
                if abs(n.z)>max(abs(n.x),abs(n.y)):u,v=p.y,p.x
                elif abs(n.y)>abs(n.x):u,v=p.x,p.z
                else:u,v=p.y,p.z
                layer.data[idx].uv=(u/.032,v/.032)
