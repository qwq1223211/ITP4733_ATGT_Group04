import cv2,numpy as np,sys,struct,json
from pathlib import Path
src,dst=map(Path,sys.argv[1:]);dst.mkdir(parents=True,exist_ok=True)
data=src.read_bytes();n=struct.unpack_from('<I',data,12)[0];doc=json.loads(data[20:20+n]);blob=memoryview(data)[28+n:]
m=doc['materials'][0];p=m['pbrMetallicRoughness']
def read(key):
 idx=doc['textures'][key['index']]['source'];v=doc['bufferViews'][doc['images'][idx]['bufferView']];o=v.get('byteOffset',0)
 return cv2.imdecode(np.frombuffer(blob[o:o+v['byteLength']],np.uint8),cv2.IMREAD_COLOR)
im=cv2.resize(read(p['baseColorTexture']),(2048,2048),interpolation=cv2.INTER_AREA)
hsv=cv2.cvtColor(im,cv2.COLOR_BGR2HSV).astype('f');h,s,v=cv2.split(hsv)
# Ramp only original ochre pigment; neutral chrome, glass, dirt and tyre values survive.
mask=np.clip((h-5)/7,0,1)*np.clip((40-h)/8,0,1)*np.clip((s-20)/50,0,1)*np.clip((v-24)/48,0,1)
hsv[:,:,0]=h*(1-mask)+np.clip(3+(h-18)*.18,0,8)*mask
hsv[:,:,1]=s*(1-mask)+np.clip(s*1.13+8,0,235)*mask;hsv[:,:,2]=v*(1-.12*mask)
paint=cv2.cvtColor(hsv.astype('uint8'),cv2.COLOR_HSV2BGR);cv2.imwrite(str(dst/'Enamel.jpg'),paint,[cv2.IMWRITE_JPEG_QUALITY,94])
normal=cv2.resize(read(m['normalTexture']),(1024,1024),interpolation=cv2.INTER_AREA);cv2.imwrite(str(dst/'Normal.png'),normal)
orm=cv2.resize(read(p['metallicRoughnessTexture']),(1024,1024),interpolation=cv2.INTER_AREA);cv2.imwrite(str(dst/'Finish.png'),np.dstack([orm[:,:,0],orm[:,:,0],orm[:,:,0],255-orm[:,:,1]]));cv2.imwrite(str(dst/'Orm.png'),orm)
print('Paint mask full coverage',np.round(mask.mean(),4))

