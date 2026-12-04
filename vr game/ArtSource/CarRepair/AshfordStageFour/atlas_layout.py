"""Atlas rectangles in source-image pixels (origin upper left). Colours are sRGB."""
SIZE=2048
VIEWS={'left':(0,0,2048,464),'right':(0,464,2048,928),'top':(0,928,2048,1700),
       'front':(0,1700,520,2048),'rear':(520,1700,1040,2048)}
# Name, colour, metallic, smoothness, surface structure.
COACH=[
 ('Jamb','#523137',.11,.51,'enamel'),('BlackTrim','#2d2c2b',.04,.34,'polymer'),
 ('Seal','#252525',.01,.27,'rubber'),('Nickel','#c4c1b6',.86,.70,'brush'),
 ('Steel','#aaa9a1',.70,.58,'brush'),('WheelPaint','#c7c1ae',.45,.54,'enamel'),
 ('WheelSide','#363431',.01,.26,'tire'),('WheelTread','#292826',.01,.24,'tread'),
 ('Undercoat','#342e2e',.06,.24,'cast'),('TrunkFelt','#4b4543',.01,.19,'felt'),
 ('Mirror','#d1d2ce',.95,.94,'polish'),('Handle','#4c4944',.42,.48,'brush'),
 ('Bumper','#353431',.04,.35,'bumper'),('Grille','#282928',.10,.39,'polymer'),
 ('BlackWiper','#303130',.18,.31,'enamel'),('Bolt','#88877e',.75,.56,'brush'),
 ('Bezel','#9b9f9b',.84,.69,'brush'),('Reflector','#d8d9ce',.94,.89,'polish'),
 ('Amber','#a84f13',.38,.57,'polish'),('Ruby','#8d171d',.39,.60,'polish'),
 ('Bulb','#d8c997',.31,.74,'polish'),('Brass','#ac905a',.65,.60,'brush'),
 ('WheelDish','#b8b7ae',.73,.68,'brush'),('WindowBright','#c9c7be',.85,.78,'polish')]
CABIN=[
 ('Dash','#393838',.01,.34,'grain'),('Hard','#494643',.02,.40,'polymer'),
 ('Recess','#242423',.01,.26,'polymer'),('Metal','#bbb8ab',.79,.65,'brush'),
 ('Walnut','#77533c',.03,.55,'wood'),('Piping','#716b65',0,.40,'grain'),
 ('Stitch','#baac96',0,.22,'cloth'),('Needle','#cc643a',.02,.45,'enamel'),
 ('Safety','#a44638',.03,.39,'polymer'),('Bakelite','#35312d',.02,.66,'enamel'),
 ('Card','#6d6059',0,.45,'grain'),('Scuff','#514941',0,.35,'grain'),
 ('Velour','#90887f',0,.22,'velour'),('Bolster','#77726d',0,.29,'cloth'),
 ('Carpet','#504c49',0,.19,'felt'),('RoofLining','#9e998d',0,.20,'cloth')]
ENGINE=[
 ('Block','#4b5350',.56,.36,'cast'),('Alloy','#a2a39a',.72,.50,'cast'),
 ('Machined','#c0c1b9',.82,.68,'brush'),('Zinc','#afa998',.76,.61,'zinc'),
 ('Oxide','#785441',.48,.25,'oxide'),('Rubber','#353737',.01,.27,'rubber'),
 ('Phenolic','#3b3d3a',.04,.45,'grain'),('Graphite','#292c2b',.06,.31,'polymer'),
 ('Paper','#c9b284',0,.15,'paper'),('FilterSeal','#8b5742',.01,.37,'rubber'),
 ('Fins','#5a625b',.68,.46,'brush'),('Copper','#a96d42',.77,.52,'brush'),
 ('HoseInk','#afa58e',.03,.38,'paper'),('Ceramic','#d7d3bd',.03,.68,'polish'),
 ('Insulator','#373936',.04,.48,'polymer'),('Brass','#ac925b',.70,.57,'brush'),
 ('Red','#993e30',.04,.39,'rubber'),('Ochre','#b38740',.03,.45,'rubber'),
 ('Nylon','#d0c7a0',.01,.46,'polymer'),('Fluid','#438276',.10,.63,'polish'),
 ('Rotor','#817e72',.72,.42,'brush'),('Case','#4a4d46',.51,.44,'cast'),
 ('BlackWiper','#303130',.18,.31,'enamel'),('Satin','#bec0b5',.80,.62,'brush'),
 ('Jamb','#553439',.12,.50,'enamel'),('Undercoat','#393532',.11,.29,'cast'),
 ('Iron','#5a554c',.64,.37,'cast'),('Marker','#e4dec5',.01,.40,'enamel'),
 ('Sleeve','#343535',.01,.31,'rubber'),('Tar','#332f2c',.04,.26,'tar'),
 ('DarkSteel','#5e615b',.67,.49,'brush'),('Clip','#827f75',.74,.59,'zinc'),
 ('Shield','#bab4a3',.78,.52,'shield'),('Valve','#425759',.36,.62,'enamel')]
SPECS={family:{k:(color,metal,smooth,kind) for k,color,metal,smooth,kind in rows}
       for family,rows in [('Coachwork',COACH),('Cabin',CABIN),('Engine',ENGINE)]}
GAUGE=(0,0,1024,1024)
LABEL=(1024,1536,2048,2048)

def tile(family,key):
    keys=list(SPECS[family])
    i=keys.index(key)
    if family=='Coachwork':
        return grid((1040,1700,2048,2048),8,3,i)
    if family=='Cabin':
        return grid((1024,0,2048,2048),3,4,i) if i<12 else grid((0,1024,1024,2048),2,2,i-12)
    return grid((0,0,2048,1536),8,4,i) if i<32 else grid((0,1536,1024,2048),2,1,i-32)

def grid(rect,cols,rows,i):
    x,y,X,Y=rect
    col,row=i%cols,i//cols
    return (x+round((X-x)*col/cols),y+round((Y-y)*row/rows),
            x+round((X-x)*(col+1)/cols),y+round((Y-y)*(row+1)/rows))

def norm_view(view,x,y,z):
    if view in ('left','right'):return ((z+2.34)/4.51,(1.53-y)/1.32)
    if view=='top':return ((z+2.34)/4.51,(x+.95)/1.9)
    return ((x+.95)/1.9,(1.53-y)/1.32)

def into_rect(rect,u,v,pad=5,size=SIZE):
    x,y,X,Y=rect
    return ((x+pad+u*(X-x-2*pad))/size,1-(y+pad+v*(Y-y-2*pad))/size)
