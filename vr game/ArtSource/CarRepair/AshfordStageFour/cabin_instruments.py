"""Rebuild the period instrument, tuner, HVAC and telltale artwork."""
from math import cos, radians, sin
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

HERE=Path(__file__).resolve().parent
SIZE=1024
S=2
im=Image.new('RGB',(SIZE*S,SIZE*S),(30,31,30)); draw=ImageDraw.Draw(im)
IVORY=(218,214,192); MUTED=(164,165,150); ORANGE=(196,91,54); DARK=(30,32,31)
def font(size,bold=False):
    root=Path('C:/Windows/Fonts')
    path=root/('ARIALNB.TTF' if bold else 'ARIALN.TTF')
    return ImageFont.truetype(str(path),round(size*S))
def txt(x,y,t,size,fill=IVORY,bold=False,anchor='mm'):
    draw.text((x*S,y*S),t,font=font(size,bold),fill=fill,anchor=anchor,stroke_width=0)
def line(points,color,width=1):
    draw.line([(round(x*S),round(y*S)) for x,y in points],fill=color,width=max(1,round(width*S)))
def rect(x0,y0,x1,y1,fill,outline=None,w=1):
    draw.rectangle(tuple(round(q*S) for q in (x0,y0,x1,y1)),fill=fill,outline=outline,width=round(w*S))
def circ(x,y,r,fill,outline=None,w=1):
    draw.ellipse(tuple(round(q*S) for q in (x-r,y-r,x+r,y+r)),fill=fill,outline=outline,width=round(w*S))
def polar(x,y,r,a):
    a=radians(a)
    return x+r*sin(a),y-r*cos(a)
def meter(x,y,r,maxval,step,title,sub,red):
    circ(x,y,r,(36,38,36),(47,49,46),2)
    for i in range(maxval*2+1):
        a=-133+266*i/(maxval*2)
        major=i%(step*2)==0; medium=i%step==0
        length=r*(.097 if major else .065 if medium else .032)
        c=ORANGE if red is not None and i>=2*red else IVORY
        if maxval==180 and i%4:continue
        line([polar(x,y,r*.932-length,a),polar(x,y,r*.932,a)],c,3 if major else 1.4)
    for i in range(0,maxval+1,step):
        a=-133+266*i/maxval
        p=polar(x,y,r*.730,a)
        txt(*p,str(i),r*.152,IVORY,True)
    txt(x,y+r*.19,title,r*.104,IVORY,True)
    txt(x,y+r*.32,sub,r*.059,MUTED)
    if title=='km/h':
        rect(x-40,y+83,x+40,y+100,(16,18,17),(89,92,83))
        for k,n in enumerate('084271'):
            xx=x-32.5+k*13
            if k:line([(xx-6,y+84),(xx-6,y+99)],(100,94,80),.6)
            txt(xx,y+92,n,13.2,IVORY,True)
    else:
        txt(x,y+r*.56,'4 CYL',r*.065,MUTED)
meter(192,192,184,180,20,'km/h','ASHFORD     •     ELECTRIC',None)
meter(576,192,184,8,1,'×1000 rpm','ELECTRONIC TACHOMETER',6)
for i,(cy,label,left,right) in enumerate([(87,'FUEL','E','F'),(230,'TEMP','C','H')]):
    cx=895;r=79
    for j in range(21):
        a=-57+114*j/20
        line([polar(cx,cy+30,r-(11 if j%5==0 else 6),a),polar(cx,cy+30,r,a)],
             ORANGE if (i==1 and j>=17) or (i==0 and j<=2) else IVORY,2.3 if j%5==0 else 1.2)
    txt(cx-58,cy+4,left,21,IVORY,True);txt(cx+58,cy+4,right,21,IVORY,True)
    txt(cx,cy+7,label,16,MUTED,True)
# The radio is a mechanically tuned AM/FM dial with non-illuminated glass.
rect(4,386,507,491,(28,31,30),(57,63,60),2)
txt(27,411,'FM',17,(220,204,164),True);txt(27,464,'AM',16,(186,184,151),True)
for k,(row,labels) in enumerate(((411,[88,92,96,100,104,108]),(463,[54,65,80,100,130,160]))):
    line([(53,row+13),(486,row+13)],(120,127,107))
    for j in range(51):
        xx=58+j*8.48
        line([(xx,row+12),(xx,row+8 if j%5 else row+5)],IVORY,1)
    for j,n in enumerate(labels): txt(58+j*84.8,row-2,str(n),17,IVORY,True)
line([(332,392),(332,481)],(216,105,54),3)
# Sliding heater levers have printed graduations and punched positions.
rect(0,514,512,686,(39,41,39))
for y,title,scale in ((536,'TEMP','COLD                         HOT'),(586,'AIR','FLOOR                   DEF'),(636,'FAN','OFF       1      2      3')):
    txt(16,y,title,20,IVORY,True,'lm');txt(304,y,scale,17,IVORY,True)
    line([(96,y+14),(480,y+14)],MUTED,1)
    for j in range(9):
        x=98+47.4*j;line([(x,y+14),(x,y+19)],MUTED,1)
# Period ignition-warning legends on a dark, unlit lens bank.
for i,(t,c) in enumerate([('BRAKE',(164,70,50)),('OIL',(154,68,49)),('CHG',(135,71,51)),('BEAM',(85,120,135))]):
    x=4+i*126;rect(x,704,x+118,753,tuple(round(n*.40) for n in c),tuple(round(n*.55) for n in c))
    txt(x+59,729,t,20,tuple(min(255,round(n*1.45)) for n in c),True)
# Small engraved radio and selector legends use dedicated UV windows.
txt(60,795,'VOLUME',17,MUTED,True);txt(200,795,'ASHFORD',23,IVORY,True)
txt(348,795,'STEREO FM / AM',18,IVORY,True);txt(479,795,'TUNE',17,MUTED,True)
txt(160,842,'P     R     N     D     2     1',23,IVORY,True)
im.resize((SIZE,SIZE),Image.Resampling.LANCZOS).save(HERE/'CabinInstruments.png',optimize=True)
