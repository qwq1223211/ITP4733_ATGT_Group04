"""Lay out verified Unity images, without altering geometry, lighting or camera perspective."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageChops
import sys

out=Path(sys.argv[1])
views=out/'Views'
paper=(32,37,39)
white='#f2ede5'
muted='#bbc4c3'
line='#64716d'
accent='#e3b5a3'
def font(n):return ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',n)
def sheet(name,title,subtitle,rows,w=750,h=455,crop=False):
    cols=len(rows[0]);width=cols*(w+16)+42;height=135+len(rows)*(h+75)+20
    img=Image.new('RGB',(width,height),paper);d=ImageDraw.Draw(img)
    d.text((24,17),title,font=font(38),fill=white)
    d.text((26,78),subtitle,font=font(21),fill=muted)
    d.line((24,119,width-25,119),fill=line,width=1)
    for i,row in enumerate(rows):
        for j,(slug,caption) in enumerate(row):
            x=22+j*(w+16);y=134+i*(h+75)
            with Image.open(views/(slug+'.png')) as original:
                pic=original.convert('RGB')
                if crop:
                    background=Image.new('RGB',pic.size,pic.getpixel((0,0)))
                    box=ImageChops.difference(pic,background).convert('L').point(lambda v:255 if v>7 else 0).getbbox()
                    if box:
                        left,top,right,bottom=box
                        pic=pic.crop((max(0,left-25),max(0,top-22),min(pic.width,right+25),min(pic.height,bottom+22)))
                factor=min(w/pic.width,h/pic.height)
                pic=pic.resize((round(pic.width*factor),round(pic.height*factor)),Image.Resampling.LANCZOS)
                d.rectangle((x,y,x+w-1,y+h-1),fill=pic.getpixel((0,0)))
                img.paste(pic,(x+(w-pic.width)//2,y+(h-pic.height)//2))
            d.text((x+2,y+h+12),caption,font=font(24),fill=white)
    img.save(out/(name+'.jpg'),quality=94,subsampling=0)

sheet('States','Ashford64   /   总装三态','同一辆车、同一套装配网格   ·   左内侧前灯与左侧两扇门可移到车体旁检查',[
 [('state-Closed','合盖合门   /   已锁定外形'),('state-Open','开盖开门   /   机盖 62°、尾盖 65°')],
 [('state-Removed','拆下左侧车门与左内侧前灯'),('lamp-receiver','零件拆下后   /   15 号位固定插座')]],w=820,h=485)
sheet('Six-views','Ashford64   /   六面审查','Unity 正交投影   ·   闭合状态   ·   各视图裁去背景以便观察',[
 [('front','正面'),('rear','背面')],[('left','左侧'),('right','右侧')],[('top','顶部'),('bottom','底部')]],w=690,h=323,crop=True)
sheet('Optics','前后灯   /   30 cm 光学与装配检查','Unity 相机距离实物表面 300 mm   ·   上下排使用同车灯件，拆罩状态保留反光碗与灯壳',[
 [('headlamps','双方灯   /   透明压纹玻璃'),('amber-corner','外侧橙色角灯')],
 [('headlamp-reflector','取下左内灯玻璃   /   灯碗、灯泡及遮光帽'),('lamp-back','拆灯   /   零件背壳')],
 [('tail-light','尾灯   /   外琥珀、中双红、内白'),('tail-chambers','拆罩   /   分隔灯腔与反射层')]],w=700,h=435)
sheet('Hood','机盖   /   铰链与前锁座','Unity 近景距对焦实物 300 mm   ·   闭锁检查图隔离了盖板和锁机构，便于观察锁环入座',[
 [('hood-underside','开盖全景   /   内加强板与安装位置'),('hood-pressing','30 cm   /   翻边与压筋')],
 [('hood-hinge','滑槽、销轴与铰链支臂'),('hood-latch','14 号位   /   固定锁座与导入口')],
 [('striker-seated','10 号随盖锁环   /   合盖入座'),('safety-tab','安全拨片   /   向前拨出 25 mm')]],w=700,h=435)
sheet('Doors','四门   /   内饰与门锁','Unity 近景距目标表面 300 mm   ·   前后门按各自门洞和轮拱形状制作',[
 [('door-card','左前门   /   扶手与分层门卡'),('door-card-fr','右前门')],
 [('door-card-rl','左后门   /   避让后轮拱'),('door-rear-card','右后门')],
 [('door-controls','内扣手与机械摇窗柄'),('door-latch','门扇后缘   /   外露锁口')]],w=700,h=435)
sheet('Jambs','门缝与接收位   /   30 cm','同车实拍   ·   闭合外观与开门门框对照，零件级相交记录见 Door-checks.json',[
 [('closed-b-pillar','前门后缘与 B 柱'),('closed-sill','前门下缘与门槛')],
 [('closed-rear-arch','后门与轮眉交界'),('door-striker','开门   /   车身侧固定锁扣与密封条')]],w=700,h=435)
sheet('Boot','车尾   /   锁具与行李厢','Unity 开盖总览及 30 cm 近景   ·   尾盖机构、牌照凹区与基础槽体',[
 [('boot-underside','尾盖打开   /   内板与行李厢'),('boot-pressing','30 cm   /   加强内板与孔口')],
 [('boot-latch','尾箱固定锁座'),('boot-key','闭合状态   /   锁孔与牌照槽上缘')],
 [('luggage-tub','行李厢   /   槽底与压筋'),('rear','闭合后围   /   尾灯及牌照凹区')]],w=700,h=435)
