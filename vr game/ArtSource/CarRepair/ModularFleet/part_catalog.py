"""Create the local illustrated catalogue and audit each isolated Unity render."""
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageOps
import html,json,sys
source,out=map(Path,sys.argv[1:3]);out.mkdir(parents=True,exist_ok=True)
style="body{font:16px Segoe UI,sans-serif;background:#ecebe5;color:#233036;max-width:1450px;margin:auto;padding:24px}h2{margin-top:42px}section{display:grid;grid-template-columns:repeat(auto-fill,minmax(215px,1fr));gap:12px}figure{background:white;margin:0;padding:8px}img{width:100%;display:block}figcaption{padding-top:6px}nav a{margin-right:1.5em}"
page=['<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Workshop fleet parts</title><style>'+style+'</style><h1>Workshop fleet · isolated parts</h1><nav>']
cars=['Ashford64','MarlinHatch','CourierVan']
page+=['<a href="#'+c+'">'+c+'</a>' for c in cars];page.append('</nav>')
results={}
font=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',14)
for car in cars:
    items=[l.split('\t') for l in (source/(car+'-parts')/'index.tsv').read_text(encoding='utf-8-sig').splitlines()]
    page.append('<h2 id="'+car+'">'+car+' · '+str(len(items))+'</h2><section>')
    results[car]={}
    for start in range(0,len(items),16):
        slab=Image.new('RGB',(1080,860),(239,238,230));draw=ImageDraw.Draw(slab)
        draw.text((8,4),car+'    /    '+str(start+1)+' – '+str(min(start+16,len(items))),fill='#28353b',font=font)
        for k,(idx,name,verts) in enumerate(items[start:start+16]):
            rel=car+'-parts/'+idx+'.jpg'
            im=Image.open(source/rel).convert('RGB')
            # Count non-background pixels, tolerating JPEG ringing.
            ref=Image.new('RGB',im.size,im.getpixel((0,0)))
            mask=ImageChops.difference(im,ref).convert('L').point(lambda v: 255 if v>8 else 0)
            area=mask.histogram()[255]
            if area<25:raise RuntimeError(str((car,name,'empty capture',area)))
            bbox=mask.getbbox()
            results[car][name]=dict(image=rel,foregroundPixels=area,vertexCount=int(verts))
            dst=out/rel;dst.parent.mkdir(exist_ok=True);dst.write_bytes((source/rel).read_bytes())
            page.append('<figure><a href="'+rel+'"><img loading="lazy" src="'+rel+'" alt="'+html.escape(name)+'"></a><figcaption>'+html.escape(name.replace('/',' › '))+'</figcaption></figure>')
            x=(k%4)*270+4;y=(k//4)*207+26
            tile=ImageOps.contain(im,(258,175),Image.Resampling.LANCZOS)
            slab.paste(tile,(x+(258-tile.width)//2,y));draw.text((x,y+176),name.replace('Running gear/','').replace('Underbody/','').replace('Cabin/Dashboard/','Dash/'),fill='#22313a',font=font)
        slab.save(out/(car+'-parts-'+str(1+start//16)+'.jpg'),quality=89)
    page.append('</section>')
(out/'parts.html').write_text(''.join(page),encoding='utf-8')
(out/'isolated-views.json').write_text(json.dumps(results,indent=1))
