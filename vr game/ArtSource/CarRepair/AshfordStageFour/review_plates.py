"""Pair the original image crops with the calibrated Unity cameras and lay out review prints."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import json

PROJECT=Path(__file__).resolve().parents[3]
HERE=PROJECT/'Screenshots/Workshop/AshfordStageFour'
VIEWS=HERE/'Views'
FONTS=Path('C:/Windows/Fonts')
BG='#202628'
TEXT='#efe6da'
MUTED='#c2bbab'
def font(size,bold=False):
    return ImageFont.truetype(str(FONTS/('arialbd.ttf' if bold else 'arial.ttf')),size)
def heading(im,title,note):
    d=ImageDraw.Draw(im)
    d.text((28,15),title,font=font(32,True),fill=TEXT)
    d.text((29,60),note,font=font(18),fill=MUTED)
def calibrated():
    ref=Image.open(PROJECT/'ArtSource/CarRepair/Sedan/Replacement/ServiceSedan-Burgundy-Reference.png').convert('RGB')
    frames=[('ref-front-three-quarter',(0,0),'Front three-quarter',(0,159,627,513)),
            ('ref-side',(627,0),'Side elevation',(0,137,627,478)),
            ('ref-rear-three-quarter',(0,627),'Rear three-quarter',(0,124,627,476)),
            ('ref-front',(627,627),'Front elevation',(0,73,627,522))]
    boxes=[]
    for filename,(x,y),title,crop in frames:
        a=ref.crop((x,y,x+627,y+627))
        b=Image.open(VIEWS/(filename+'.png')).convert('RGB')
        assert b.width==b.height
        if b.width!=627:b=b.resize((627,627),Image.Resampling.LANCZOS)
        boxes.append((title,a.crop(crop),b.crop(crop)))
        if filename=='ref-side':
            # These patches are interior to each broad panel at the calibrated side view.
            # Report displayed sRGB separately from shader albedo; studio light affects both.
            from PIL import ImageStat
            readings={}
            for part,rect in [('front wing',(98,295,148,306)),('front door',(222,319,262,332)),
                              ('rear door',(355,321,398,333)),('rear quarter',(510,316,551,330))]:
                readings[part]=dict(rect=rect,reference=ImageStat.Stat(a.crop(rect)).median,
                                    unity=ImageStat.Stat(b.crop(rect)).median)
            (HERE/'Reference-colour.json').write_text(json.dumps(dict(space='displayed sRGB 8-bit; identical pixel rectangles after calibrated framing; illumination and photographic exposure differ',paint=readings),indent=2),encoding='utf8')
    height=148+sum(a.height+41 for title,a,b in boxes)+12
    im=Image.new('RGB',(1322,height),BG)
    heading(im,'ASHFORD 64    /    Burgundy finish','Four calibrated views   |   Identical crops in each pair')
    d=ImageDraw.Draw(im)
    for x,s in [(28,'PHOTOGRAPHIC REFERENCE'),(669,'UNITY   /   STAGE 4')]:
        d.text((x,107),s,font=font(20,True),fill=TEXT)
    y=145
    for title,a,b in boxes:
        im.paste(a,(28,y));im.paste(b,(669,y))
        d.text((29,y+a.height+5),title,font=font(18),fill=MUTED)
        y+=a.height+41
    im.save(HERE/'Reference-comparison.jpg',quality=94,optimize=True)

def plate(filename,title,note,shots,columns=2):
    width=1800;gap=14;margin=28
    w=(width-2*margin-(columns-1)*gap)//columns
    h=round(w*2/3)
    rows=(len(shots)+columns-1)//columns
    im=Image.new('RGB',(width,105+rows*(h+47)),BG)
    heading(im,title,note)
    d=ImageDraw.Draw(im)
    for i,(name,caption) in enumerate(shots):
        shot=Image.open(VIEWS/(name+'.png')).convert('RGB')
        shot.thumbnail((w,h),Image.Resampling.LANCZOS)
        x=margin+(i%columns)*(w+gap)
        y=101+(i//columns)*(h+47)
        im.paste(shot,(x+(w-shot.width)//2,y+(h-shot.height)//2))
        d.text((x+2,y+h+7),caption,font=font(19),fill=TEXT)
    im.save(HERE/filename,quality=92,optimize=True)


def main():
    calibrated()
    plate('Assembly-states.jpg','ASHFORD 64    /    Final assembly','One Unity instance   |   Three inspection states',[
        ('state-Closed','Exterior closed'),('state-Open','Four doors open and bonnet supported'),('state-Removed','Service parts removed')],3)
    plate('Cabin.jpg','ASHFORD 64    /    Passenger compartment','Through the glazing and with the doors open   |   Desktop Unity',[
        ('windscreen-dashboard','Instrument panel through windscreen'),('side-glass-seat','Seat through front door glass'),
        ('open-cabin','Open front door'),('rear-cabin','Open rear door'),
        ('driver-eye','Driver controls and centre stack'),('gauge-faces','Recessed dials and needles'),
        ('steering-wheel','Steering wheel and column'),('seat-upholstery','Seat fabric and bolster'),
        ('instrument-cluster','Cluster and warning lamps'),('radio-controls','Radio, heater and vent controls'),
        ('door-card-trim','Door card and hardware'),('rear-cushion','Rear bench upholstery')])
    plate('Paint-and-trim.jpg','ASHFORD 64    /    Paint and exterior trim','Registered burgundy paint, glazing, optical inserts and finishing details',[
        ('paint-front-wing','Front wing finish'),('paint-hood','Bonnet finish'),
        ('headlamp-bowl','Reflector through front lens'),('wiper-spindle','Wiper arm and spindle'),
        ('trunk-tub','Luggage well and pressed ribs'),('underbody-exhaust','Raised rear silencer')])
    plate('Service-bay.jpg','ASHFORD 64    /    Service compartment','Hardware atlas, base materials and retained service detail',[
        ('engine-bay','Supported bonnet'),('service-layout','Core service parts off the car'),
        ('valve-cover','Valve cover finish'),('battery-label','Battery rating plate'),
        ('radiator-cap','Radiator pressure cap'),('shield-back','Shield reverse face')])
if __name__=='__main__':
    main()

