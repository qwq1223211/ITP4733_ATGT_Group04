"""Lay out unchanged Unity renders for the proportion and tooling review."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import sys

out=Path(sys.argv[1])
font=ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',22)
def plate(name,rows,w,h):
    canvas=Image.new('RGB',(w*len(rows[0]),(h+40)*len(rows)),(39,47,51))
    draw=ImageDraw.Draw(canvas)
    for y,row in enumerate(rows):
        for x,(source,label) in enumerate(row):
            with Image.open(out/(source+'.png')) as pic:
                if pic.convert('L').getextrema()[1]-pic.convert('L').getextrema()[0]<16:
                    raise ValueError('Empty capture: '+source)
                pic.thumbnail((w,h),Image.Resampling.LANCZOS)
                canvas.paste(pic,(w*x+(w-pic.width)//2,(h+40)*y+(h-pic.height)//2))
            draw.text((w*x+12,(h+40)*y+h+4),label,fill='white',font=font)
    canvas.save(out/(name+'.jpg'),quality=95)

plate('Orthographic',[[('front','正面'),('rear','背面')],[('left','左侧'),('right','右侧')],[('top','顶部'),('bottom','底部')]],600,334)
plate('Structure',[[('complete','装好覆盖件'),('doors-off','四门拆下')],[('body-in-white','白车身与底部结构'),('body-in-white-side','白车身 · 侧视')]],650,361)
plate('Sections',[[('close-'+key,tag+' · 车上近景'),('section-'+key,tag+' · 实体切段')] for key,tag in [('A','A 柱'),('B','B 柱'),('C','C 柱'),('Sill','门槛')]],470,376)
plate('Surface',[[('hood-diffuse','中性灰漫反射'),('hood-strip-a','宽条形灯 · 位置一'),('hood-strip-b','宽条形灯 · 位置二')]],495,330)

plate('Four-states',[[('complete','合盖整车'),('panels-open','机盖与尾箱盖打开')],[('doors-off','四扇车门拆下'),('body-in-white','白车身骨架')]],650,361)
plate('Detail-refinement',[[('front-lamp-band','灯组与格栅'),('door-quarter-window','主升降窗与后固定窗')],[('tail-panel','后围板牌照凹槽'),('roof-rail-side','白车身顶边梁侧视')]],590,335)
