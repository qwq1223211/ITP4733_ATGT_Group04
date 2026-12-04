"""Generate the lettering shared by the battery, hydraulic reservoir and overflow tank."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

def main():
    target=Path(__file__).resolve().parents[3]/'Assets/AshfordStageThree/Textures/ServiceDecals.png'
    target.parent.mkdir(parents=True, exist_ok=True)
    image=Image.new('RGB',(1024,512),'#eaddb5')
    draw=ImageDraw.Draw(image)
    font_dir=Path('C:/Windows/Fonts')
    def letters(x,y,caption,pt,fg,face='arialbd.ttf'):
        draw.text((x,y),caption,font=ImageFont.truetype(str(font_dir/face),pt),fill=fg,stroke_width=0)
    draw.rectangle((0,0,1023,255),fill='#ddd9c6')
    draw.rectangle((9,9,1013,245),outline='#242c2b',width=5)
    draw.rectangle((17,17,755,116),fill='#263a39')
    letters(30,15,'ASHFORD',78,'#f2e9d2')
    letters(459,42,'ELECTRICAL',32,'#d2d7b9')
    draw.rectangle((763,17,1005,116),fill='#aa5736')
    letters(795,19,'12 V',68,'#fff1ce')
    letters(26,118,'54 Ah',58,'#293a36')
    letters(255,136,'420 A  •  SAE',32,'#293a36')
    letters(620,124,'TYPE  /  063',44,'#293a36')
    draw.line((22,203,1000,203),fill='#273a37',width=3)
    letters(27,205,'LEAD–ACID     |     NEGATIVE EARTH     |     KEEP VENTS CLEAR',24,'#273a37')
    draw.rectangle((0,256,511,511),fill='#e6d8ac')
    draw.rectangle((8,264,503,504),outline='#553f2e',width=6)
    letters(22,264,'BRAKE  FLUID',55,'#403c32'); letters(24,341,'USE  DOT  3',48,'#403c32')
    draw.line((23,418,486,418),fill='#694a30',width=4)
    letters(24,428,'CLEAN CAP BEFORE OPENING',26,'#403c32')
    draw.rectangle((512,256,1023,511),fill='#d4d8c4')
    draw.rectangle((520,264,1015,503),outline='#354940',width=6)
    letters(537,267,'COOLANT',56,'#23473b'); letters(538,348,'RECOVERY TANK',38,'#354940')
    letters(538,425,'CHECK LEVEL WHEN COLD',28,'#354940')
    image.save(target)
if __name__=='__main__':
    main()

