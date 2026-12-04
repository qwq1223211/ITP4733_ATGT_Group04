import sys,struct,json,io
from pathlib import Path
from PIL import Image
src,dest=map(Path,sys.argv[1:])
dest.mkdir(parents=True,exist_ok=True)
for car in ['MarlinHatch','CourierVan']:
 data=(src/car/(car+'-Workshop.glb')).read_bytes()
 n=struct.unpack_from('<I',data,12)[0];doc=json.loads(data[20:20+n]);blob=memoryview(data)[28+n:]
 mat=next(x for x in doc['materials'] if x['name'].startswith('Workshop enamel'));pbr=mat['pbrMetallicRoughness']
 def read(key):
  j=doc['textures'][key['index']]['source'];v=doc['bufferViews'][doc['images'][j]['bufferView']];o=v.get('byteOffset',0)
  return Image.open(io.BytesIO(blob[o:o+v['byteLength']])).convert('RGB')
 read(pbr['baseColorTexture']).resize((2048,2048),Image.Resampling.LANCZOS).save(dest/(car+'-Paint.jpg'),quality=93)
 if 'normalTexture' in mat:read(mat['normalTexture']).resize((1024,1024),Image.Resampling.LANCZOS).save(dest/(car+'-Normal.png'))
 if 'metallicRoughnessTexture' in pbr:
  im=read(pbr['metallicRoughnessTexture']).resize((1024,1024),Image.Resampling.LANCZOS);r,g,b=im.split()
  Image.merge('RGBA',(b,b,b,g.point(lambda x:255-x))).save(dest/(car+'-Finish.png'))
 print(car,mat.keys(),pbr.keys())

