"""Compose Stage 1 plates from Unity captures and their projected assembly datums."""
from pathlib import Path
import json
from PIL import Image, ImageDraw, ImageFont

project=Path(__file__).resolve().parents[3]
workshop=project/'Screenshots/Workshop'
shell=workshop/'AshfordStageZero'
out=workshop/'AshfordStageOne'
views=out/'Views'
paper='#20292e'
text='#f0f3f0'
sub='#b9c6c9'
line='#4d5a60'
green='#9ae2c2'
amber='#ffc785'
rose='#ffaaaa'
status={'可':'已有可复用','改':'需重做造型','缺':'缺件'}
ink={'可':green,'改':amber,'缺':rose}
def font(size):
    return ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',size)
def title(w,h,name,note):
    page=Image.new('RGB',(w,h),paper)
    d=ImageDraw.Draw(page)
    d.text((34,19),name,font=font(41),fill=text)
    d.text((36,80),note,font=font(23),fill=sub)
    d.line((34,125,w-34,125),fill=line,width=2)
    return page,d
def picture(page,path,box):
    with Image.open(path) as image:
        width,height=box[2:]
        ratio=min(width/image.width,height/image.height)
        scaled=image.resize((round(image.width*ratio),round(image.height*ratio)),Image.Resampling.LANCZOS)
    x=round(box[0]+(width-scaled.width)/2)
    y=round(box[1]+(height-scaled.height)/2)
    page.paste(scaled,(x,y))
    return x,y,ratio
def save(page,name):page.save(out/(name+'.jpg'),quality=95,subsampling=0)

page,d=title(1640,1760,'Ashford64   /   六面总装基准','合盖装配   ·   Unity 正交投影   ·   轴距 2,680 mm   /   轮距 1,560 mm')
faces=[
 ('front','正面','可','四方灯、角灯、格栅与保险杠外廓','缺','灯碗和反光罩'),
 ('rear','背面','可','牌照凹区、扁宽尾灯轮廓、侧包角','改','尾灯内部光学层'),
 ('left','左侧','可','翼子板脊线、后门三角窗与 C 柱','缺','门锁传动机构'),
 ('right','右侧','可','门缝、侧防擦条及轮眉收口','改','门内饰板与扶手'),
 ('top','顶部','可','机盖侧缝、顶盖和尾箱盖轮廓','改','盖板内加强冲压件'),
 ('bottom','底部','可','轮罩、纵梁、横梁和护板外形','改','悬架、制动与动力传动件')]
for i,(img,label,kept,first,next_state,second) in enumerate(faces):
    x=34+(i%2)*805; y=146+(i//2)*533
    picture(page,shell/(img+'.png'),(x,y,767,426))
    d.text((x,y+430),label,font=font(28),fill=text)
    d.text((x+90,y+435),status[kept]+'   '+first,font=font(21),fill=ink[kept])
    d.text((x+90,y+469),status[next_state]+'   '+second,font=font(21),fill=ink[next_state])
save(page,'Assembly-six')

parts={
 '01':('可','白车身骨架','车顶、柱、门槛与地板为装配中心。'),
 '02':('可','机盖外板','沿车高方向移出，保留左右铰链基准。'),
 '03':('可','前翼子板','左右分离，随件显示轮眉与上缘折面。'),
 '04':('可','四门外板与玻璃','三角窗、分隔条随各自后门移出。'),
 '05':('可','尾箱盖外板','外板、内侧基准筋和锁环一同移出。'),
 '06':('可','前灯带外廓','灯面与格栅向前分离；内部光学件待制。'),
 '07':('可','轮胎与钢轮','四个轮组沿各自轴线方向向外错开。'),
 '08':('可','前保险杠与裙板','向前移出，侧包角可与轮眉对应。'),
 '09':('改','机盖内加强件','现有两条筋，待补冲压翻边及连接耳。'),
 '10':('可','随盖锁环','位于内板前缘，与固定锁座配对。'),
 '11':('可','机盖铰链轴销','两侧轴销共轴，支起角为 62°。'),
 '12':('可','散热器上横梁','位于车头固定侧，散热器总成待装。'),
 '13':('可','发动机舱下护板','护板与内翼子板共同围出舱体。'),
 '14':('缺','固定锁座与保险拨片','圆点投影为固定锁座的拟用安装位。'),
 '15':('缺','前灯插座与线束','圆点投影为左内侧前灯插座安装位。'),
 '16':('缺','雨刷轴座','圆点为风挡根部轴位，开盖俯视时受遮挡。'),
 '17':('可','发动机舱下护板','沿车底向下分离，露出前横梁。'),
 '18':('可','副车架前横梁','纵横梁保留装配轮廓与前轴基准。'),
 '19':('可','地板中央通道','与座舱地板一体冲压，留在白车身上。'),
 '20':('可','行李厢槽体','槽底在后轴之后，尾箱盖向上分离。')}
frames={f['name']:f['pins'] for f in json.loads((views/'drawing-pins.json').read_text())['frames']}
def draw_view(page,d,name,box,pins,offsets):
    x,y,scale=picture(page,views/(name+'.png'),box)
    for pin in frames[name]:
        id=pin['id']
        if id not in pins:continue
        color=ink[parts[id][0]]
        a=x+pin['pixel']['x']*scale;b=y+pin['pixel']['y']*scale
        dx,dy=offsets[id]
        u=a+dx;v=b+dy
        d.line((a,b,u,v),fill='#1a2327',width=5)
        d.line((a,b,u,v),fill=color,width=2)
        d.ellipse((a-4,b-4,a+4,b+4),fill=color,outline=paper)
        d.rounded_rectangle((u-21,v-16,u+21,v+16),7,fill=paper,outline=color,width=2)
        d.text((u,v-1),id,anchor='mm',font=font(19),fill=color)
def labels(d,ids,x,y,pitch):
    for i,id in enumerate(ids):
        row=y+i*pitch
        state,name,desc=parts[id]
        d.text((x,row),id+'   '+name,font=font(29),fill=text)
        d.text((x,row+45),status[state],font=font(22),fill=ink[state])
        d.text((x,row+81),desc,font=font(19),fill=sub)
def section(d,y,title):
    d.text((36,y),title,font=font(26),fill=text)
def draw_exploded():
    page,d=title(1660,2435,'Ashford64   /   分总成爆炸图','277 个装车网格   ·   三个方向查看同一次分解   ·   位移用于图面分离，实际拆卸行程另验')
    for i,(name,title_text,ids) in enumerate([
        ('exploded-oblique','前左斜视   /   车头朝左',('01','02','03','04')),
        ('exploded-plan','顶部正交   /   车头朝左',('05','06','07','08')),
        ('exploded-underbody','底部斜视   /   护板、横梁与地板分层',('17','18','19','20'))]):
        y=146+i*760;section(d,y,title_text)
        draw_view(page,d,name,(32,y+52,1104,690),ids,{
            '01':(42,-42),'02':(-49,-38),'03':(42,-27),'04':(46,32),
            '05':(28,-42),'06':(46,48),'07':(-45,-28),'08':(40,-54),
            '17':(-43,37),'18':(44,-35),'19':(-47,-43),'20':(42,-36)})
        labels(d,ids,1162,y+86,151)
    save(page,'Exploded')
def draw_bonnet():
    page,d=title(1660,1665,'Ashford64   /   开盖装配与维修挂点','机盖绕实体轴线支起 62°   ·   绿色为可复用几何，橙色为待精修件，粉色为预留位')
    for i,(name,title_text,ids) in enumerate([
        ('bonnet-supported','前侧视图   /   移动件与固定件',('09','10','11','12')),
        ('service-datums','开盖俯视   /   安装位投影',('13','14','15','16'))]):
        y=145+i*746;section(d,y,title_text)
        draw_view(page,d,name,(32,y+46,1090,680),ids,{
            '09':(60,-31),'10':(-51,-36),'11':(64,26),'12':(-72,30),
            '13':(-60,-34),'14':(-50,36),'15':(57,30),'16':(-47,-27)})
        labels(d,ids,1162,y+76,146)
    save(page,'Bonnet-assembly')
draw_exploded()
draw_bonnet()
