"""Bake registered exterior patina and interior/service PBR textures from painted panel projections."""
import json
import sys
import io
import os
import tempfile
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
sys.dont_write_bytecode=True
from atlas_layout import SIZE,VIEWS,SPECS,GAUGE,LABEL,tile

HERE=Path(__file__).resolve().parent
PROJECT=HERE.parents[2]
OUT=PROJECT/'Assets/AshfordStageFour/Textures'
RNG=np.random.default_rng(641964)

def noise(h,w,cell):
    if cell<2: return RNG.normal(0,1,(h,w)).astype('f')
    raw=np.clip(RNG.normal(128,47,(max(3,h//cell+2),max(3,w//cell+2))),0,255).astype('uint8')
    return (np.asarray(Image.fromarray(raw).resize((w,h),Image.Resampling.BICUBIC),dtype='f')-128)/47

def normalmap(height,strength):
    dy,dx=np.gradient(height)
    nz=1/np.sqrt(1+(dx*strength)**2+(dy*strength)**2)
    return np.stack((127.5-dx*nz*127.5*strength,127.5+dy*nz*127.5*strength,nz*127.5+127.5),axis=-1)

def rgbcolor(code):return np.array([int(code[i:i+2],16) for i in (1,3,5)],dtype='f')
def rgba(r,g,b,a):return np.stack(np.broadcast_arrays(r,g,b,a),axis=-1)
def pixels(v):return Image.fromarray(np.uint8(np.clip(v,0,255)))

def patch(family,key,w,h,spec):
    color,metal,smooth,kind=spec
    y,x=np.mgrid[0:h,0:w].astype('f')
    fine=noise(h,w,1); mid=noise(h,w,8); broad=noise(h,w,57)
    variation=mid*.7+broad*1.2
    ridge=mid*.03+fine*.045
    dirt=np.clip((1.18-broad)*.15,0,.36)
    if kind in ('brush','shield','zinc'):
        streak=noise(h,max(3,w//32),1)
        streak=np.asarray(Image.fromarray(streak).resize((w,h),Image.Resampling.BILINEAR))
        variation=streak*1.8+fine*.55+broad*2
        ridge=streak*.055+fine*.033
        if kind=='shield':
            heat=np.clip(.5+.3*broad+.35*(1-y/h),0,1)
            variation+=np.sin(x*.028+y*.014+mid*.08)*heat*2
    elif kind in ('cast','oxide','tar'):
        pits=np.maximum(0,-fine-1.15)
        variation=broad*2.2+mid*1.1+fine*1.0-pits*2.1
        ridge=mid*.17+fine*.13-pits*.18
    elif kind in ('grain','polymer','rubber','bumper'):
        fold=np.abs(np.cos(x*.078+y*.13+mid*1.8))
        variation=mid*.8+broad+(fold-.55)*(2.0 if kind=='grain' else .6)+fine*.55
        ridge=mid*.12+fine*.055+(fold-.5)*.09
        if kind=='bumper':variation+=4*np.clip((y/h-.5)*2,0,1)*(mid*.3+broad)
    elif kind in ('cloth','velour','felt','paper'):
        warp=np.cos(x*1.17+np.sin(y*.079)*.18)
        weft=np.cos(y*1.43+x*.046)
        thread=warp*.58+weft*.48+warp*weft*.34
        variation=thread*(2.7 if kind in ('velour','cloth') else .7)+fine*1.2+mid
        ridge=thread*.26+fine*(.19 if kind=='felt' else .09)
        if kind=='velour':
            woven=np.cos((x+y*.08)*.24)*1.3+np.cos(x*.082)*1.2
            variation+=woven+np.maximum(0,np.cos(y*.071+x*.03)-.89)*6
        if kind=='paper':variation+=np.sin(x*.097+y*.13)*1.3
    elif kind=='wood':
        grain=np.sin(y*.14+np.sin(x*.018)*.78+mid*.14)
        variation=5.2*grain+2.4*np.sin(y*.41+np.sin(x*.032)*.66)+broad*3
        ridge=grain*.05+fine*.02
    elif kind in ('tire','tread'):
        if kind=='tire':
            rad=np.sqrt(((x/w-.5)*2)**2+((y/h-.5)*2)**2)
            groove=np.exp(-((rad-.79)/.017)**2)+np.exp(-((rad-.92)/.013)**2)
            variation=fine*.65+mid+groove*4
            ridge=groove*.7+fine*.04
        else:
            ribs=np.maximum(0,np.cos(y*.14-np.abs(x/w-.5)*7)-.83)
            variation=mid*1.2+fine*.7-ribs*9
            ridge=mid*.07+fine*.1-ribs*.9
    elif kind=='enamel':
        variation=mid*.7+broad*1.6+fine*.38
        ridge=mid*.04+fine*.025
    elif kind=='polish':
        variation=broad*.7+fine*.20
        ridge=mid*.012+fine*.009
    rgb=rgbcolor(color)+variation[...,None]
    if kind in ('oxide','zinc','shield'):
        blend=np.clip((broad-.10)*.12,0,.25)
        rgb+=blend[...,None]*np.array([11,3,-13])
    gloss=smooth*255+mid*2.1+broad*3-fine*.56-dirt*7
    coat=np.full((h,w),165 if family=='Coachwork' and key=='Jamb' else 0)
    return pixels(rgb),pixels(rgba(metal*255,255-dirt*(20 if kind in ('cast','oxide') else 9),coat,gloss)),pixels(normalmap(ridge,1.))

def paint(view,projection):
    x0,y0,x1,y1=VIEWS[view];w=x1-x0;h=y1-y0
    y,x=np.mgrid[0:h,0:w].astype('f')
    u=(x-5)/(w-10);v=(y-5)/(h-10)
    z=-2.34+u*4.51
    height=1.53-v*1.32
    fine=noise(h,w,1);mid=noise(h,w,13); cloud=noise(h,w,88)
    footprint=np.zeros((h,w),dtype='f')
    hood=footprint.copy();seam=hood.copy(); edge=hood.copy()
    for name,triangles in projection.get(view,{}).items():
        im=Image.new('L',(w,h));draw=ImageDraw.Draw(im)
        for coords in triangles:draw.polygon(tuple(coords), fill=255)
        m=np.asarray(im,dtype='f')/255
        if 'FrontFender' in name or 'FrontArch' in name:footprint=np.maximum(footprint,m)
        if name=='Hood_OuterPressing':hood=np.maximum(hood,m)
        blur=np.asarray(im.filter(ImageFilter.GaussianBlur(2.2)),dtype='f')/255
        # Metal darkens immediately at a part edge and lightens on a few small chipped spots.
        edge=np.maximum(edge,np.minimum(1,abs(m-blur)*2.2))
        seam=np.maximum(seam,1-np.minimum(1,abs(blur-.5)*2))
    # The reference front wings are warmer repaired panels, while the original
    # deep wine paint is cooler underneath and on the broad door faces.
    wing=np.minimum(footprint,1)
    broad=cloud*.54+mid*.33+fine*.36
    rgb=rgbcolor('#583035')+broad[...,None]
    rgb+=wing[...,None]*np.array([73,46,38])
    dust=np.clip(.22+.075*cloud+.045*mid,0,1)
    if view=='top':
        dust*=.49+.40*hood
        rgb+=dust[...,None]*np.array([10,10,10])
    else:
        dust*=.19
        rgb+=dust[...,None]*np.array([12,10,8])
    lower=np.clip((.58-height)/.29,0,1) if view in ('left','right','front','rear') else np.zeros_like(u)
    dirty=np.clip(lower*(.46+.12*cloud+.14*mid),0,.7)
    rgb=rgb*(1-dirty[...,None]*.32)+dirty[...,None]*np.array([18,15,11])
    seam_occ=seam*(.69+.1*np.clip(mid,-1,1))
    rgb*=1-.19*seam_occ[...,None]
    # Broken pinpricks follow true panel boundaries; isolated sand flecks cluster low.
    chips=np.clip((fine+.63*mid+.45*cloud-1.56)*.92,0,1)*edge
    grit=np.clip((fine+.53*mid-2.24)*.7,0,1)*lower
    exposed=np.minimum(.76,chips*.72+grit*.41)
    rgb=rgb*(1-exposed[...,None])+np.array([143,131,115])*exposed[...,None]
    rough=137+wing*3+cloud*1.2+mid*.75-dust*12-dirty*23-seam*9-exposed*18
    coat=np.clip(132-dust*28-dirty*56-exposed*94+cloud*.9,32,147)
    mask=rgba(24+exposed*78,254-seam_occ*52-dirty*7,coat,rough)
    heightfield=mid*.012+fine*.009-exposed*.18-dirty*.015
    return pixels(rgb),pixels(mask),pixels(normalmap(heightfield,1.1))

def publish(name,data):
    path=OUT/name
    if path.exists() and path.read_bytes()==data:return
    with tempfile.NamedTemporaryFile(dir=OUT,prefix='.baking-',suffix='.tmp',delete=False) as temp:
        temp.write(data)
    os.replace(temp.name,path)

def save_png(name,im):
    buf=io.BytesIO()
    im.save(buf,format='PNG',compress_level=4)
    publish(name,buf.getvalue())

def main():
    records=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'))
    OUT.mkdir(parents=True,exist_ok=True)
    for family,specs in SPECS.items():
        base=Image.new('RGB',(SIZE,SIZE),(52,49,46))
        mask=Image.new('RGBA',(SIZE,SIZE),(0,255,0,110))
        normal=Image.new('RGB',(SIZE,SIZE),(128,128,255))
        for key,spec in specs.items():
            rect=tile(family,key)
            aa,bb,cc=patch(family,key,rect[2]-rect[0],rect[3]-rect[1],spec)
            base.paste(aa,rect[:2]);mask.paste(bb,rect[:2]);normal.paste(cc,rect[:2])
        if family=='Coachwork':
            for view,rect in VIEWS.items():
                aa,bb,cc=paint(view,records)
                base.paste(aa,rect[:2]);mask.paste(bb,rect[:2]);normal.paste(cc,rect[:2])
        if family=='Cabin':
            im=Image.open(HERE/'CabinInstruments.png').convert('RGB')
            assert im.size==(1024,1024)
            base.paste(im,GAUGE[:2]);mask.paste((2,255,0,94),GAUGE)
        if family=='Engine':
            im=Image.open(PROJECT/'Assets/AshfordStageThree/Textures/ServiceDecals.png').convert('RGB')
            assert im.size==(1024,512)
            base.paste(im,LABEL[:2]);mask.paste((3,255,0,91),LABEL)
        for suffix,im in [('Base',base),('Mask',mask),('Normal',normal.resize((1024,1024),Image.Resampling.LANCZOS))]:
            save_png(f'{family}_{suffix}.png',im)
    optical=Image.new('RGBA',(128,128))
    for i,col in enumerate([(205,216,214,49),(228,133,34,147),(180,41,36,159),(206,210,200,86)]):
        x,y=(i%2)*64,(1-i//2)*64
        optical.paste(col,(x,y,x+64,y+64))
    save_png('Optics_Base.png',optical)
    publish('Optics_Normal.png',(PROJECT/'Assets/AshfordStageTwo/Textures/AshfordLampFlutes.png').read_bytes())

if __name__=='__main__':main()
