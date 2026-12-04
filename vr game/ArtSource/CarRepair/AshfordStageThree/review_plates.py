"""Compose the review plates from original Unity camera frames."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
root=Path(__file__).resolve().parents[3]/'Screenshots/Workshop/AshfordStageThree'
views=root/'Views'
style=Path('C:/Windows/Fonts')
bold=lambda size:ImageFont.truetype(str(style/'arialbd.ttf'),size)
regular=lambda size:ImageFont.truetype(str(style/'arial.ttf'),size)
def plate(file,title,subtitle,panels,columns,width=1740):
    margin=30;gap=12
    w=(width-margin*2-(columns-1)*gap)//columns
    h=int(w*.66)
    row_height=h+51
    count=(len(panels)+columns-1)//columns
    im=Image.new('RGB',(width,99+row_height*count+12),'#192425')
    draw=ImageDraw.Draw(im)
    draw.text((margin,12),title,font=bold(32),fill='#f1ead9')
    draw.text((margin,56),subtitle,font=regular(19),fill='#aad1c4')
    for i,(name,caption) in enumerate(panels):
        src=Image.open(views/(name+'.png')).convert('RGB')
        src.thumbnail((w,h),Image.Resampling.LANCZOS)
        x=margin+(i%columns)*(w+gap);y=96+(i//columns)*row_height
        draw.rectangle((x,y,x+w-1,y+h-1),fill='#252d2e')
        im.paste(src,(x+(w-src.width)//2,y+(h-src.height)//2))
        draw.text((x+4,y+h+7),caption,font=regular(19 if columns<4 else 16),fill='#f1ead9')
    im.save(root/file,quality=91,optimize=True)
def main():
    plate('Six-views.jpg','ASHFORD 64    /    Six exterior views','Stage 3 assembly   |   Bonnet closed   |   Desktop Unity',[(x,x.title()) for x in ('front','rear','left','right','top','bottom')],3)
    plate('States.jpg','ASHFORD 64    /    Assembly states','Same vehicle instance and camera   |   Desktop Unity',[
        ('state-Closed','Closed'),('state-Supported','Bonnet on its stay at 62 degrees'),('state-Removed','Core service parts removed')],3)
    plate('Engine-bay.jpg','ASHFORD 64    /    Engine compartment','Supported bonnet   |   Desktop Unity',[
        ('bay-left','Left front wing'),('bay-right','Right front wing'),('bay-front','Front centre'),('service-layout','Service parts and their receiving positions')],2)
    plate('Service-details.jpg','ASHFORD 64    /    Service surfaces','300 mm camera-to-surface distance   |   Desktop Unity',[
        ('shield-nut','Shield fastener and stamped seat'),('airbox-clip','Over-centre airbox clip'),('lamp-latch-release','Headlamp plug release tongue'),
        ('valve-cover','Pressed rocker cover and filler cap'),('radiator-cap','Radiator pressure cap'),('battery-installed','Battery, posts and rating plate')],3)
    plate('Service-receivers.jpg','ASHFORD 64    /    Reverse faces and seats','300 mm camera-to-surface distance   |   Desktop Unity',[
        ('heat-shield-back','Shield underside'),('exhaust-runners','Manifold and shield studs'),('filter-back','Reverse of pleated element'),('airbox-tray','Lower plenum and filter seat'),
        ('lamp-plug-back','Coupling face'),('lamp-receiver','Fixed headlamp socket 15'),('battery-back','Battery case'),('battery-tray','Pressed battery tray'),
        ('valve-cover-back','Reverse of rocker cover'),('rocker-gear','Rocker shaft and cover land'),('radiator-fan-back','Fan and shroud'),('radiator-receiver','Radiator mounts'),
        ('airbox-lid-back','Reverse of airbox lid'),('radiator-back','Back of extracted radiator'),('radiator-cap-back','Pressure valve under cap'),('radiator-filler-neck','Open filler neck')],4,2000)
    plate('Static-details.jpg','ASHFORD 64    /    Installed details','Desktop Unity',[
        ('stay-base','Stay pivot on apron'),('stay-receiver','Bonnet receiver'),('brake-fluid','Brake servo and master cylinder'),
        ('accessory-drive','Front accessory drive'),('coolant-bottle','Coolant recovery tank'),('upper-hose','Upper radiator hose'),
        ('wiper-pivot','Wiper spindle 16'),('wipers-swept','Wipers at sweep limit'),('underbody-exhaust','Underbody exhaust silhouette'),
        ('brake-wheel-vent','Rotor through wheel vent'),('brake-caliper','Front rotor and caliper, wheel removed')],3)
if __name__=='__main__': main()



