"""Lay out actual Unity captures as comparison sheets. Does not retouch vehicle geometry."""
from pathlib import Path
import sys
from PIL import Image,ImageDraw,ImageFont,ImageOps
source,out=map(Path,sys.argv[1:3]);out.mkdir(parents=True,exist_ok=True)
cars=['Ashford64','MarlinHatch','CourierVan'];labels=['ASHFORD 64  /  SEDAN','MARLIN  /  HATCHBACK','COURIER  /  PANEL VAN']
def font(size,bold=False):
    p=Path('C:/Windows/Fonts')/('segoeuib.ttf' if bold else 'segoeui.ttf')
    return ImageFont.truetype(str(p),size) if p.exists() else ImageFont.load_default()
def sheet(file,title,rows,width=480):
    height=round(width*750/1080);pad=12;header=68;columns=len(rows[0])
    img=Image.new('RGB',(pad+(width+pad)*columns,header+(height+46)*len(rows)),(235,233,224))
    draw=ImageDraw.Draw(img);draw.text((pad+3,11),title,font=font(30,True),fill=(36,46,47))
    for r,row in enumerate(rows):
        for c,(im,caption) in enumerate(row):
            x=pad+(width+pad)*c;y=header+r*(height+46)
            with Image.open(source/(im+'.jpg')) as shot:
                tile=Image.new('RGB',(width,height),shot.getpixel((0,0)))
                scaled=ImageOps.contain(shot,(width,height),Image.Resampling.LANCZOS)
                tile.paste(scaled,((width-scaled.width)//2,(height-scaled.height)//2));img.paste(tile,(x,y))
            draw.text((x+1,y+height+3),caption,font=font(17),fill=(38,48,48))
    img.save(out/(file+'.jpg'),quality=92)
def gallery(file,title,style):
    sheet(file,title,[[(c+'-'+style,lab) for c,lab in zip(cars,labels)]])
gallery('assembled','Workshop fleet   /   Assembled','Assembled')
gallery('exploded','Workshop fleet   /   Exploded assemblies','Exploded')
gallery('interior','Workshop fleet   /   Outer panels removed','OuterRemoved')
sheet('layers','Service assemblies   /   Access and removal',[
    [(c+'-detail-'+v,lab) for v,lab in zip(('Assembled','ServiceExposed','ServiceRemoved'),captions)]
    for c,captions in zip(cars,[('Bonnet fitted','Bonnet open / filter exposed','Cartridge removed / empty tray'),('Speed selector fitted','Control module drawn out','Module removed / loom retained'),('Standard tyre fitted','Fasteners removed','Wheel removed / hub retained')])],400)
for c in cars:
    views=['front','rear','left','right','top','bottom']
    sheet(c+'-six',c+'   /   Orthographic inspection',[[(c+'-'+v,v.title()) for v in views[i:i+3]] for i in (0,3)],370)
if (source/(cars[-1]+'-workshop-Assembled.jpg')).exists():
    sheet('work-bay','Workshop fleet   /   Unity Play Mode',[[(c+'-workshop-'+state,caption) for c,caption in zip(cars,labels)] for state in ('Assembled','OpenPanels')],400)
wheelrows=[]
for c in cars:
    index={name:idx for idx,name,verts in [row.split('\t') for row in (source/(c+'-parts')/'index.tsv').read_text(encoding='utf-8-sig').splitlines()]}
    wheelrows.append([(c+'-parts/'+index['Running gear/Wheel '+key+'/Tyre'],c+' / '+label) for key,label in [('FL','front left'),('FR','front right'),('RL','rear left'),('RR','rear right')]])
sheet('standard-tyres','Standard road tyres   /   Four wheels per vehicle',wheelrows,285)
if (source/'Ashford64-inner-door.jpg').exists():
    gallery('inner-doors','Front door   /   Inner stamping with trim removed','inner-door')
vanparts={name:idx for idx,name,verts in [row.split('\t') for row in (source/'CourierVan-parts/index.tsv').read_text(encoding='utf-8-sig').splitlines()]}
wheelpaths=['Running gear/Wheel RR/Tyre','Running gear/Wheel RR/Rim','Running gear/Wheel RR/Fasteners','Underbody/Corner RR/Brake disc','Underbody/Corner RR/Hub flange','Underbody/Corner RR/Caliper']
wheelnames=['Road tyre','Rim barrel and spoke mounting face','Five wheel nuts','Brake disc','Hub flange and five studs','Caliper and pad carrier']
sheet('wheel-components','Courier   /   Right rear wheel and brake', [[('CourierVan-parts/'+vanparts[wheelpaths[i]],wheelnames[i]) for i in range(j,j+3)] for j in (0,3)],330)
