import random, math, json, pathlib
HERE=pathlib.Path(__file__).resolve().parent
from PIL import Image
L=[0,36,73,109,146,182,219,255]
def C(s): return (L[int(s[0])],L[int(s[1])],L[int(s[2])],255)
INK=C('101')
G=[C('131'),C('241'),C('351'),C('462')]
F=[C('011'),C('021'),C('131'),C('241'),C('451')]
P=[C('012'),C('022'),C('132'),C('243'),C('354')]
B=[C('210'),C('321'),C('431'),C('542')]
D=[C('321'),C('431'),C('542'),C('653'),C('764')]
W=[C('024'),C('135'),C('246'),C('467'),C('777')]
S=[C('223'),C('334'),C('445'),C('555'),C('666')]
RED,YEL,WHT,PUR,PINK=C('611'),C('761'),C('776'),C('525'),C('746')
T=16
def img(w,h,c=(0,0,0,0)): return Image.new('RGBA',(w,h),c)
def put(im,x,y,c):
    if 0<=x<im.width and 0<=y<im.height: im.putpixel((x,y),c)

# ---------- ground ----------
def grass(v):
    r=random.Random(100+v); im=img(T,T,G[2])
    def tuft(x,y,dark=True):
        for dx,dy in ((0,0),(1,1),(2,0)): im.putpixel(((x+dx)%T,(y+dy)%T),G[1])
        im.putpixel(((x+1)%T,y%T),G[3])
    spots=[(2,3),(10,11),(11,2),(4,10)]
    n=[1,2,3,2][v]
    for i in range(n):
        x,y=spots[(i+v)%4]; tuft(x+r.randint(-1,1),y+r.randint(-1,1))
    for _ in range(4): im.putpixel((r.randrange(T),r.randrange(T)),G[3])
    return im

def noise_edge(i,seed):  # periodic wobble, zero at tile edges so neighbours meet
    return [0,0,1,1,1,0,0,-1,-1,0,1,1,0,-1,0,0][(i+seed)%16] if 0<i<15 else 0
def corner_mask(bits):
    """dual-grid mask: bits = TL,TR,BL,BR"""
    tl,tr,bl,br=bits; m=[[False]*T for _ in range(T)]
    for y in range(T):
        for x in range(T):
            u=(x+0.5+noise_edge(y,3))/T; v=(y+0.5+noise_edge(x,9))/T
            u=min(1,max(0,u)); v=min(1,max(0,v))
            su=u*u*(3-2*u); sv=v*v*(3-2*v)
            val=(tl*(1-su)+tr*su)*(1-sv)+(bl*(1-su)+br*su)*sv
            m[y][x]=val>0.5 or (val==0.5 and x<8)
    return m
def ext(bits,x,y):
    # sample mask beyond the tile by clamping, so rims do not appear on tile borders
    m=MASKS[bits]; return m[min(T-1,max(0,y))][min(T-1,max(0,x))]
MASKS={}
for n in range(16):
    bits=((n>>3)&1,(n>>2)&1,(n>>1)&1,n&1); MASKS[bits]=corner_mask(bits)
def near_out(bits,x,y,d):
    return any(not ext(bits,x+dx,y+dy) for dx in range(-d,d+1) for dy in range(-d,d+1) if abs(dx)+abs(dy)<=d)

def path_tile(bits,var=0):
    r=random.Random(7+var); m=MASKS[bits]; im=img(T,T)
    speck={(r.randrange(1,15),r.randrange(1,15)):r.choice([D[1],D[3],D[1]]) for _ in range(9)}
    for y in range(T):
        for x in range(T):
            if not m[y][x]:
                if any(ext(bits,x+a,y+b) for a,b in ((1,0),(-1,0),(0,1),(0,-1))): im.putpixel((x,y),G[1])
                continue
            c=speck.get((x,y),D[2])
            if near_out(bits,x,y,1): c=D[1]
            elif not ext(bits,x,y-2): c=D[1]
            elif not ext(bits,x,y+2): c=D[3]
            im.putpixel((x,y),c)
    for (px,py) in [(4,5),(11,11)]:
        if m[py][px] and not near_out(bits,px,py,2):
            put(im,px,py,D[4]);put(im,px+1,py,D[3]);put(im,px,py+1,D[0]);put(im,px+1,py+1,D[0])
    return im

def water_tile(bits,frame,var=1):
    m=MASKS[bits]; im=img(T,T)
    for y in range(T):
        for x in range(T):
            if not m[y][x]:
                if ext(bits,x,y+1) or ext(bits,x,y+2): im.putpixel((x,y),D[2] if ext(bits,x,y+1) else G[1])
                elif any(ext(bits,x+a,y+b) for a,b in ((1,0),(-1,0),(0,-1))): im.putpixel((x,y),G[0])
                continue
            c=W[1]
            if not ext(bits,x,y-1) or not ext(bits,x,y-2): c=D[0]        # bank face
            elif not ext(bits,x,y-3) or not ext(bits,x,y-4): c=W[0]      # bank shadow
            elif near_out(bits,x,y,1): c=W[3] if (x+y+frame*2)%8<5 else W[2]
            elif near_out(bits,x,y,3): c=W[2] if (x+frame)%4<2 and (y%2==0) else W[1]
            im.putpixel((x,y),c)
    for (sx,sy,l) in {0:[],1:[(2,4,4),(9,12,5)],2:[(7,8,3)],3:[(11,3,4)]}[var]:
        ox=(sx+[0,1,2,1][frame])%T
        for i in range(l):
            x=(ox+i)%T
            if m[sy][x] and not near_out(bits,x,sy,4): im.putpixel((x,sy),W[2] if i in(0,l-1) else W[3])
    return im

# ---------- shaded shapes ----------
def outline(im,col=INK):
    w,h=im.size; src=im.copy()
    for y in range(h):
        for x in range(w):
            if src.getpixel((x,y))[3]==0:
                for a,b in ((1,0),(-1,0),(0,1),(0,-1)):
                    if 0<=x+a<w and 0<=y+b<h and src.getpixel((x+a,y+b))[3]==255:
                        im.putpixel((x,y),col); break
    return im

def clump(im,cx,cy,r,ramp,base,rng):
    for y in range(int(cy-r-1),int(cy+r+2)):
        for x in range(int(cx-r-1),int(cx+r+2)):
            dx,dy=(x-cx)/r,(y-cy)/(r*0.85)
            ang=math.atan2(dy,dx)
            edge=1+0.14*math.sin(ang*7+cx)          # leafy scalloped edge
            d=math.hypot(dx,dy)
            if d>edge: continue
            light=(-dx*0.55-dy*0.85)
            lvl=base
            if light>0.35: lvl=base+1
            if light>0.72 and d>0.35: lvl=base+2
            if light<-0.45: lvl=base-1
            put(im,x,y,ramp[max(0,min(len(ramp)-1,lvl))])
def leaves(im,ramp,rng,count):
    pts=[(x,y) for y in range(im.height) for x in range(im.width) if im.getpixel((x,y)) in ramp]
    for x,y in rng.sample(pts,min(count,len(pts))):
        i=ramp.index(im.getpixel((x,y))) if im.getpixel((x,y)) in ramp else None
        if i is None: continue
        up=ramp[min(len(ramp)-1,i+1)]
        for a,b in ((0,0),(1,0),(0,1)):
            if 0<=x+a<im.width and 0<=y+b<im.height and im.getpixel((x+a,y+b)) in ramp: im.putpixel((x+a,y+b),up)

def trunk(im,cx,top,bot,wide):
    for y in range(top,bot+1):
        flare=max(0,y-(bot-4))
        x0=cx-wide//2-flare; x1=cx+wide//2+flare-1
        for x in range(x0,x1+1):
            t=(x-x0)/max(1,x1-x0)
            c=B[3] if t<0.2 else B[2] if t<0.55 else B[1] if t<0.85 else B[0]
            if (x*3+y//3)%5==0 and 0.2<t<0.9: c=B[0] if t>0.55 else B[1]
            if y==bot and flare and (x-x0)%4==2: continue
            put(im,x,y,c)

def oak(seed,w=48,h=60):
    rng=random.Random(seed); im=img(w,h)
    trunk(im,w//2,h-26,h-3,8)
    can=img(w,h); cx,cy=w/2,h*0.37
    centres=[]
    for ring,n,rad,r in ((0,9,14,8.5),(1,6,8,8),(2,1,0,9)):
        for i in range(n):
            a=i/max(1,n)*6.283+rng.random()*0.5
            centres.append((cx+math.cos(a)*rad+rng.uniform(-1.5,1.5), cy+math.sin(a)*rad*0.78+rng.uniform(-1.5,1.5), r+rng.uniform(-1,1),ring))
    centres.sort(key=lambda c:(c[3],c[1]))
    for x,y,r,ring in centres:
        base=2
        if y>cy+6: base=1
        if y<cy-4 and x<cx+6: base=2
        # dark underside rim separates clumps
        clump(can,x+0.8,y+1.2,r,F,0,rng)
        clump(can,x,y,r-0.6,F,base,rng)
    leaves(can,F,rng,55)
    outline(can,F[0])
    # shadow under canopy on trunk
    for x in range(w):
        low=[y for y in range(h) if can.getpixel((x,y))[3]]
        if low:
            for y in range(max(low)+1,min(h,max(low)+4)):
                if im.getpixel((x,y))[3]: im.putpixel((x,y),B[0])
    im.alpha_composite(can)
    return outline(im)

def pine(seed,w=36,h=60):
    rng=random.Random(seed); im=img(w,h); cx=w//2
    trunk(im,cx,h-14,h-3,6)
    tiers=5; top=2; bottom=h-9
    step=(bottom-top)/(tiers+0.6)
    for t in range(tiers-1,-1,-1):
        y0=int(top+t*step); y1=int(y0+step*1.75); half=5+t*(w/2-7)/(tiers-1)
        for y in range(y0,min(y1+1,h)):
            f=(y-y0)/max(1,y1-y0); span=max(1,half*f**0.85)
            for x in range(int(cx-span),int(cx+span)+1):
                jag=[0,1,3,1][(x+t*2)%4]
                if y>y1-jag: continue
                s=(x-cx)/max(1,half)
                lvl=2
                if s<-0.15 and f<0.8: lvl=3
                if s<-0.35 and 0.35<f<0.7: lvl=4
                if s>0.3: lvl=1
                if y>=y1-jag-2: lvl=max(0,lvl-2)
                if f<0.22 and t>0: lvl=0
                if (x*5+y*3)%11==0: lvl=max(0,lvl-1)
                put(im,x,y,P[lvl])
    return outline(im)

def rock(seed,w,h):
    rng=random.Random(seed); im=img(w+2,h+3)
    n=9; cx,cy=(w+2)/2,h/2+1
    pts=[]
    for i in range(n):
        a=i/n*6.283; k=rng.uniform(0.82,1.0)
        pts.append((cx+math.cos(a)*w/2*k, cy+min(math.sin(a)*h/2*k*1.15,h/2-0.5)))
    def inside(x,y):
        c=False
        for i in range(n):
            (ax,ay),(bx,by)=pts[i],pts[(i+1)%n]
            if (ay>y)!=(by>y) and x<(bx-ax)*(y-ay)/(by-ay)+ax: c=not c
        return c
    seeds=[(cx-w*0.2,cy-h*0.25,4),(cx+w*0.12,cy-h*0.18,3),(cx-w*0.28,cy+h*0.15,2),(cx+w*0.05,cy+h*0.18,1),(cx+w*0.34,cy+h*0.1,0)]
    for y in range(h+3):
        for x in range(w+2):
            if inside(x+0.5,y+0.5):
                d=sorted((((x-sx)**2+((y-sy)*1.3)**2,l) for sx,sy,l in seeds))
                lvl=d[0][1]
                if d[1][0]-d[0][0]<w*0.5 and d[1][1]<lvl: lvl=max(0,lvl-1)
                if y>cy+h*0.32: lvl=0
                put(im,x,y,S[lvl])
    for x in range(w+2):   # moss on top
        col=[y for y in range(h+3) if im.getpixel((x,y))[3]]
        if col and x<w*0.65 and w>10:
            t=min(col)
            for k in range(1+(x*7%3==0)+(x*5%4==0)): put(im,x,t+k,F[4] if k==0 else F[3])
    return outline(im)

def bush(seed,berries=False,w=22,h=18):
    rng=random.Random(seed); im=img(w,h)
    for x,y,r in ((6,11,5.5),(16,11,5.5),(11,8,6.5),(11,12,5.5)):
        clump(im,x+0.6,y+0.8,r,F,0,rng); clump(im,x,y,r-0.6,F,2,rng)
    leaves(im,F,rng,14)
    if berries:
        for x,y in ((6,9),(13,6),(15,11),(9,13)): put(im,x,y,RED);put(im,x+1,y,RED);put(im,x,y-1,PINK)
    return outline(im)

def tallgrass():
    im=img(16,14)
    for bx,hh,lean in ((2,8,-1),(5,11,-1),(8,12,0),(10,9,1),(13,10,1),(7,7,0)):
        for i in range(hh):
            x=bx+int(lean*(i/hh)**2*3); y=13-i
            put(im,x,y,G[0] if i<3 else G[1] if i<hh-3 else G[3])
            if i<hh//2: put(im,x+1,y,G[1])
    return outline(im,G[0])
def flower(col):
    im=img(9,10)
    for x,y in ((2,3),(6,2),(4,6)):
        put(im,x,y+1,G[0]);put(im,x,y+2,G[0])
        for a,b in ((1,0),(-1,0),(0,1),(0,-1)): put(im,x+a,y+b,col)
        put(im,x,y,YEL if col!=YEL else WHT)
    return im
def mushroom():
    im=img(12,11)
    for (cx,cy,r) in ((4,4,3),(9,7,2)):
        for y in range(cy-r,cy+1):
            for x in range(cx-r,cx+r+1):
                if (x-cx)**2+((y-cy)*1.2)**2<=r*r+1: put(im,x,y,RED)
        put(im,cx-1,cy-r+1,WHT);put(im,cx+1,cy-1,WHT)
        for y in range(cy+1,cy+3): put(im,cx,y,WHT);put(im,cx+1,y,D[4]) if r>2 else None
    return outline(im)
def log():
    im=img(36,16)
    for y in range(3,14):
        for x in range(4,32):
            c=B[3] if y<6 else B[2] if y<9 else B[1] if y<12 else B[0]
            if (x*3+y*7)%13==0: c=B[0]
            put(im,x,y,c)
    for y in range(3,14):
        for x in range(1,9):
            d=((x-4.5)/3.6)**2+((y-8)/5.6)**2
            if d<=1: put(im,x,y,B[1] if d>0.7 else D[4] if d>0.35 else D[2] if d>0.12 else D[4])
    for x in range(12,24):
        for k in range(1+(x%3==0)+(x%5==0)): put(im,x,3+k,F[4] if k==0 else F[3])
    return outline(im)
def stump():
    im=img(18,15); trunk(im,9,5,12,10)
    for y in range(1,9):
        for x in range(2,16):
            d=((x-8.5)/5.6)**2+((y-5)/3.2)**2
            if d<=1: put(im,x,y,B[1] if d>0.72 else D[4] if d>0.4 else D[2] if d>0.15 else D[4])
    return outline(im)

# ---------- scene ----------
W_,H_=480,270
COLS,ROWS=31,18   # corner grid
def blob(cx,cy,rx,ry): return lambda x,y: ((x-cx)/rx)**2+((y-cy)/ry)**2<=1
pond=blob(23.2,10.6,4.6,3.1); pond2=blob(25.8,12.2,2.6,2.2)
water=[[1 if pond(x,y) or pond2(x,y) else 0 for x in range(COLS)] for y in range(ROWS)]
def pathy(x): return 9.3+1.7*math.sin(x*0.28+0.6)
path=[[0]*COLS for _ in range(ROWS)]
for x in range(COLS):
    c=pathy(x)
    for y in range(ROWS):
        if x<=17 and abs(y-c)<=1.1: path[y][x]=1
        if 13<=x<=15 and y<=c: path[y][x]=1
        if x>=16 and x<=19 and abs(y-(pathy(17)-(x-17)*0.6))<=1.0: path[y][x]=1

rng=random.Random(4)
gvar=[[rng.choices([0,1,2,3],[5,3,1,2])[0] for _ in range(31)] for _ in range(18)]
GT=[grass(v) for v in range(4)]
objs=[]
def place(s,x,y,shadow=True): objs.append((y,x,s,shadow))
oaks=[oak(s) for s in (11,23,37)]; pines=[pine(s) for s in (3,8)]; sap=pine(5,24,36)
# forest border
r=random.Random(9)
for i,x in enumerate(range(4,490,27)):
    if 190<x<250: continue
    place(r.choice(oaks+pines),x+r.randint(-4,4),30+r.randint(-4,4),False)
for x in range(16,490,31):
    if 185<x<255: continue
    place(r.choice(pines+oaks),x+r.randint(-5,5),54+r.randint(-5,5))
for x,y,s in ((10,92,oaks[0]),(36,116,pines[0]),(8,142,oaks[2]),(470,96,pines[1]),(450,122,oaks[1]),(472,150,pines[0]),
              (8,232,oaks[1]),(40,258,pines[1]),(10,288,oaks[0]),(66,292,oaks[2]),(470,236,oaks[0]),(446,276,pines[0]),(478,292,oaks[2]),(408,292,pines[1]),
              (112,100,oaks[1]),(296,98,oaks[0]),(168,248,oaks[2]),(262,266,pines[0]),(330,98,sap),(134,252,sap),(76,110,sap)):
    place(s,x,y)
for x,y,s in ((150,112,rock(1,26,20)),(172,116,rock(2,13,10)),(432,212,rock(3,32,24)),(300,238,rock(4,18,14)),(318,242,rock(5,9,7)),(98,214,rock(6,22,16)),(398,138,rock(7,12,9))):
    place(s,x,y)
for x,y,s in ((80,128,bush(1)),(100,132,bush(2,True)),(270,102,bush(3)),(420,100,bush(4,True)),(226,246,bush(5)),(66,214,bush(6,True)),(378,252,bush(7)),(54,98,bush(8))):
    place(s,x,y)
place(log(),130,222); place(stump(),270,222); place(mushroom(),120,230,False); place(mushroom(),66,136,False); place(mushroom(),286,226,False)
tg=tallgrass()
for cx,cy,n in ((296,168,5),(446,186,6),(190,226,4),(60,168,5),(352,112,3)):
    for i in range(n): place(tg,cx+r.randint(-18,18),cy+r.randint(-8,10),False)
for cx,cy,col in ((124,120,WHT),(138,128,WHT),(250,106,YEL),(262,112,YEL),(86,190,PUR),(96,196,PUR),(214,208,RED),(344,246,YEL),(358,238,WHT),(180,128,PUR),(40,188,YEL)):
    place(flower(col),cx,cy,False)
# character for scale
bd=json.load(open(HERE.parent/'bodies'/'base_bodies.json'))
def snap(h): 
    v=[int(h[i:i+2],16) for i in (1,3,5)]; return tuple(min(L,key=lambda l:abs(l-c)) for c in v)+(255,)
man=img(16,32)
for y,row in enumerate(bd['bodies']['male']['S']['pixels']):
    for x,ch in enumerate(row):
        if ch in bd['palette']: man.putpixel((x,y),snap(bd['palette'][ch]))
place(man,216,168)
objs.sort(key=lambda o:o[0])

def render(frame):
    scene=img(W_+16,H_+18,G[2])
    for ty in range(18):
        for tx in range(31): scene.alpha_composite(GT[gvar[ty][tx]],(tx*T,ty*T))
    for layer,fn in ((path,lambda b,x,y:path_tile(b,(x*5+y*3)%4)),(water,lambda b,x,y:water_tile(b,frame,[0,0,1,0,2,0,0,3,0][(x*7+y*4+x*y)%9]))):
        at=lambda x,y: layer[min(ROWS-1,max(0,y))][min(COLS-1,max(0,x))]
        for ty in range(-1,ROWS-1):
            for tx in range(-1,COLS-1):
                bits=(at(tx,ty),at(tx+1,ty),at(tx,ty+1),at(tx+1,ty+1))
                if any(bits):
                    t=img(*scene.size); t.paste(fn(bits,tx,ty),(tx*T+8,ty*T+8)); scene.alpha_composite(t)
    # lily pads and reeds
    for x,y in ((356,168),(368,180),(398,158),(404,186)):
        for dy in range(-3,4):
            for dx in range(-5,6):
                if (dx/5.2)**2+(dy/3.2)**2<=1 and not (dx>1 and -1<=dy<=0): put(scene,x+dx,y+dy,F[4] if dy<0 else F[3])
        for dx in range(-3,4): put(scene,x+dx,y+4,W[0])
    put(scene,368,177,PINK);put(scene,367,178,WHT);put(scene,369,178,WHT);put(scene,368,178,YEL)
    # ground shadows, one flat shade of whatever is underneath
    darker={G[2]:G[1],G[3]:G[1],G[1]:G[0],D[2]:D[1],D[3]:D[1],D[1]:D[0],D[4]:D[1],G[0]:F[2]}
    mask=set()
    for y,x,s,sh in objs:
        if not sh: continue
        rx=s.width*0.42 if s.width>16 else 8; ry=max(3,rx*0.34)
        for j in range(int(y-ry-3),int(y+ry)):
            for i in range(int(x-rx),int(x+rx+4)):
                if ((i-x-2)/rx)**2+((j-y+3)/ry)**2<=1: mask.add((i,j))
    for i,j in mask:
        if 0<=i<scene.width and 0<=j<scene.height:
            c=scene.getpixel((i,j))
            if c in darker: scene.putpixel((i,j),darker[c])
    for y,x,s,sh in objs:
        layer=img(*scene.size); layer.paste(s,(x-s.width//2,y-s.height),s); scene.alpha_composite(layer)
    return scene.crop((0,0,W_,H_))

frames=[render(f) for f in range(4)]
out=str(HERE)+'/'
frames[0].save(out+'forest_1x.png')
big=[f.resize((W_*4,H_*4),Image.NEAREST) for f in frames]
big[0].save(out+'forest_4x.png')
anim=[f.resize((W_*2,H_*2),Image.NEAREST).convert('RGB') for f in frames]
anim[0].save(out+'forest_water.gif',save_all=True,append_images=anim[1:],duration=220,loop=0)
# piece sheet
sheet=img(256,200,C('333'))
for v in range(4): sheet.alpha_composite(GT[v],(4+v*18,4))
for n in range(16):
    bits=((n>>3)&1,(n>>2)&1,(n>>1)&1,n&1)
    for row,t in ((24,path_tile(bits)),(60,water_tile(bits,0))):
        g=GT[0].copy(); g.alpha_composite(t); sheet.alpha_composite(g,(4+(n%8)*18,row+(n//8)*18))
x=4
for s in oaks+pines+[sap]:
    sheet.alpha_composite(s,(x,98)); x+=s.width+1
x=4
for s in [rock(1,26,20),rock(3,32,24),rock(2,13,10),bush(1),bush(2,True),tg,flower(WHT),flower(PUR),mushroom()]:
    sheet.alpha_composite(s,(x,188-s.height)); x+=s.width+3
sheet.alpha_composite(log(),(160,8)); sheet.alpha_composite(stump(),(200,8))
sheet.resize((1024,800),Image.NEAREST).save(out+'forest_pieces.png')
cols={c for f in frames for _,c in f.getcolors(100000)}
print('colours',len(cols),'all 9-bit',all(v in L for c in cols for v in c[:3]))
