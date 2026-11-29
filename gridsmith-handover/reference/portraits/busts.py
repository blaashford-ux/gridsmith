"""Base portrait busts (96x96). Layers are grids of one character per pixel; see PAL.
Both busts share one head, so hair drawn for one fits the other."""
import json, math, pathlib
from PIL import Image
HERE = pathlib.Path(__file__).resolve().parent
N = 96
PAL = {
 'o':('outline','#3a2430'),
 'd':('skin.0','#a8684f'), 'S':('skin.1','#d9996f'), 's':('skin.2','#f2c29a'), 'h':('skin.3','#ffdcb8'),
 'x':('cloth.0','#3f4766'), 'C':('cloth.1','#5f6d8c'), 'c':('cloth.2','#8b9bb4'), 'l':('cloth.3','#b4c2d6'),
 'q':('hair.0','#3b2216'), 'R':('hair.1','#6b3d22'), 'r':('hair.2','#96592c'), 't':('hair.3','#c4813f'),
 'e':('eye.line','#2b2038'), 'w':('eye.white','#f4eef0'), 'v':('eye.shade','#c9bfd0'),
 'p':('iris.pupil','#14101e'),
 'I':('iris.0','#2f5a73'), 'i':('iris.1','#58a0a8'), 'g':('eye.glint','#ffffff'),
 'm':('mouth.0','#8a3f45'), 'M':('mouth.1','#b96a5c'), 'T':('mouth.teeth','#f4eef0'),
 'b':('blush','#e58a80'), 'u':('tear','#a8d8f0'),
}
def grid(): return [['.']*N for _ in range(N)]
def put(g,x,y,c):
    if 0<=x<N and 0<=y<N and c!='.': g[y][x]=c

# ---- shared head: half widths per row, mirrored about the axis between x=47 and 48 ----
HEAD = dict(zip(range(14,66),
 [6,9,11,13,14,15,16,17,17,18,18,19,19,19,19,19,20,20,20,20,20,20,20,20,20,20,20,20,20,20,
  20,20,20,20,20,19,19,19,18,18,17,17,16,15,14,13,12,11,9,8,6,4]))
def span(hw): return range(48-hw, 48+hw)
def inhead(x,y): return y in HEAD and 48-HEAD[y] <= x < 48+HEAD[y]
EAR = {39:1,40:2,41:3,42:3,43:3,44:3,45:3,46:2,47:2,48:1}

def body_mask(kind):
    neck = 10 if kind=='male' else 7
    sh = ({72:12,73:15,74:19,75:23,76:27,77:30,78:33,79:35,80:36,81:37,82:38,83:39,84:39,85:40} if kind=='male'
          else {72:9,73:11,74:14,75:17,76:20,77:23,78:25,79:27,80:28,81:29,82:30,83:31,84:31,85:32})
    widest = 40 if kind=='male' else 32
    out={}
    for y in range(56,N):
        if y<72: out[y]=neck + (1 if (kind=='male' and y>=69) else 0)
        else: out[y]=sh.get(y,widest)
    return out,neck

def bust(kind):
    g=grid(); body,neck=body_mask(kind)
    # neck and shoulders (skin first, cloth over)
    for y,hw in body.items():
        for x in span(hw):
            c='s'
            if x>=48+hw-4: c='S'
            if x<48-hw+3 and y>=68: c='h'
            put(g,x,y,c)
    # shadow cast by the chin
    for x in span(neck):
        base=max(y for y in HEAD if inhead(x,y)) if inhead(x,65) is not None and any(inhead(x,y) for y in HEAD) else 60
        for y in range(base+1, base+6 if x>=45 else base+5): put(g,x,y,'S')
    # plain top
    for y in range(72,N):
        for x in span(body[y]):
            dx=abs(x+0.5-48)
            if kind=='male': neckline = 77 - (dx/11.0)**2*6
            else:            neckline = 82 - (dx/11.0)**1.6*10
            if dx<=11 and y<neckline: continue
            hw=body[y]
            c='c'
            if x>=48+hw-8: c='C'
            if x<48-hw+7 and y>78: c='l'
            if y-neckline<2.2 and dx<=13: c='C'       # collar band
            if y>86 and abs(dx-(hw-13))<1: c='C'      # arm crease
            if y>89 and x>=48+hw-4: c='x'
            put(g,x,y,c)
    # head
    for y,hw in HEAD.items():
        for x in span(hw):
            c='s'
            if x>=48+hw-4 and y>22: c='S'
            if y>=60 and x>=50: c='S'
            if ((x-38)/6.0)**2+((y-24)/3.2)**2<=1 and (x+y)%7: c='h'
            if ((x-37)/3.0)**2+((y-48)/2.0)**2<=1: c='h'
            put(g,x,y,c)
    # ears
    for y,w in EAR.items():
        for k in range(w):
            for x,c in ((48-HEAD[y]-1-k,'s'),(48+HEAD[y]+k,'S')): put(g,x,y,c)
    for y in range(42,46): put(g,48-HEAD[y]-1,y,'S'); put(g,48+HEAD[y],y,'d')
    # nose
    for y in range(47,51): put(g,49,y,'S')
    for x,y,c in ((50,50,'S'),(50,51,'d'),(49,51,'d'),(48,51,'S'),(47,49,'h'),(47,50,'h')): put(g,x,y,c)
    outline(g)
    # jaw line over the neck
    for x in range(28,68):
        ys=[y for y in HEAD if inhead(x,y)]
        if ys and max(ys)>=55: put(g,x,max(ys),'d' if abs(x-47.5)>6 else 'S')
    return g

def outline(g,col='o'):
    src=[r[:] for r in g]
    for y in range(N):
        for x in range(N):
            if src[y][x]=='.':
                for a,b in ((1,0),(-1,0),(0,1),(0,-1)):
                    if 0<=x+a<N and 0<=y+b<N and src[y+b][x+a]!='.': g[y][x]=col; break

# ---- features. Eye art is drawn for the left of the picture; the right eye is mirrored
#      and its glint re-placed so light stays top left. ----
EYES = {
 'female': {
  'open':  ["..eeeeeeee..",".eeeeeeeeee.","eevIIIIIIve.",".wwIggppIww.",".wwIggppIww.",".wwIippiIww.","..wIiiiiIw..","...viiiiv...","....SSSS...."],
  'wide':  ["...eeeeee...",".eeeeeeeeee.",".ewvvvvvvwe.",".wwwIIIIwww.",".wwIgppiIww.",".wwIppppIww.",".wwwIiiIwww.","..wwwwwwww..","...SSSSSS..."],
  'half':  ["............","............",".dddddddddd.","eeeeeeeeeeee",".wwIggppIww.",".wwIippiIww.","..wIiiiiIw..","...viiiiv...","....SSSS...."],
  'narrow':["............","............","eeee........",".eeeeeeeeee.",".wwIgppiIee.",".wwIippiIw..","..wIiiiiIw..","....SSSS....","............"],
  'aside': ["..eeeeeeee..",".eeeeeeeeee.","eevvvIIIIIe.",".wwwwIggppw.",".wwwwIggppw.",".wwwwIippiw.","..wwwIiiiI..","...vvviiv...","....SSSS...."],
  'closed':["............","............","............","....eeee....","..ee....ee..",".e........e.","............","............","............"],
 },
 'male': {
  'open':  [".dddddddddd.","eeeeeeeeeee.",".wvIIIIIIvw.",".wwIgppiIww.",".wwIgppiIww.","..wIiiiiIw..","...SSSSSS...","............","............"],
  'wide':  ["...dddddd...",".eeeeeeeeee.",".wwwIIIIwww.",".wwIgppiIww.",".wwIppppIww.",".wwwIiiIwww.","..SSSSSSSS..","............","............"],
  'half':  ["............","............",".dddddddddd.","eeeeeeeeeee.",".wvIgppiIvw.","..wIiiiiIw..","...SSSSSS...","............","............"],
  'narrow':["............","............","eeee........",".eeeeeeeeee.",".wvIgppiIee.","..wIiiiiIw..","...SSSSSS...","............","............"],
  'aside': ["............",".dddddddddd.","eeeeeeeeeee.",".wvvvIgppiw.",".wwwwIgppiw.","..wwwIiiiI..","...SSSSSS...","............","............"],
  'closed':["............","............","............","...eeeeee...",".ee......ee.","............","............","............","............"],
 },
}
def eyes(g,kind,shape):
    art=EYES[kind][shape]
    for side,x0 in (('L',31),('R',53)):
        rows=art if side=='L' else [r[::-1] for r in art]
        if side=='R' and shape=='aside': rows=art          # both look the same way
        if side=='R' and shape!='aside':                   # keep the glint on the upper left
            rows=[list(r) for r in rows]
            for r in rows:
                idx=[k for k,c in enumerate(r) if c in 'gp']
                if idx:
                    n=sum(1 for k in idx if r[k]=='g')
                    for j,k in enumerate(idx): r[k]='g' if j<n else 'p'
        for j,r in enumerate(rows):
            for i,c in enumerate(r): put(g,x0+i,38+j,c)

def brows(g,kind,outer,mid,inner):
    """heights of the outer, middle and inner ends; the same on both sides"""
    thick=2 if kind=='male' else 1
    for i in range(12):
        t=i/11
        y=round((outer*(1-t)*(1-2*t))+(mid*4*t*(1-t))+(inner*t*(2*t-1)))
        for k in range(thick+(1 if (kind=='female' and 3<=i<=9) else 0)):
            c='q' if k==0 else 'R'
            if kind=='male' and i==0 and k: continue
            put(g,31+i,y+k,c); put(g,64-i,y+k,c)

MOUTHS = {
 'neutral':   ["m........m",".mmmmmmmm.","...MMMM..."],
 'happy':     ["mmmmmmmmmmmm",".mTTTTTTTTm.",".mmTTTTTTmm.","..mmMMMMmm..","....mmmm...."],
 'sad':       ["...mmmm...",".mm....mm.","m..MMMM..m"],
 'angry':     [".mmmmmmmm.","mTTTTTTTTm","mmTmTTmTmm",".mmmmmmmm."],
 'surprised': [".mmmm.","mmmmmm","mmmmmm","mmMMmm",".mmmm."],
 'embarrassed':[".mm....mm.","m..mm.m..m",".....m...."],
}
def mouth(g,kind,name):
    rows=MOUTHS[name]; w=len(rows[0]); x0=48-w//2; y0=55 if len(rows)<5 else 54
    for j,r in enumerate(rows):
        for i,c in enumerate(r):
            if kind=='male' and c=='M': c='d'
            put(g,x0+i,y0+j,c)
def blush(g,strong):
    for cx in (35,60):
        if strong:
            for k in range(4):
                for j in range(3): put(g,cx-5+k*3-j+1,49+j,'b')
        else:
            for i in range(-3,4): 
                if i%2==0: put(g,cx+i,49,'b')

EXPRESSIONS = {      # eyes, brows (outer, middle, inner), extras
 'neutral':    ('open',  (34,32,33), None),
 'happy':      ('closed',(33,31,32), 'blush'),
 'sad':        ('half',  (36,33,31), 'tear'),
 'angry':      ('narrow',(31,33,37), None),
 'surprised':  ('wide',  (31,28,30), None),
 'embarrassed':('aside', (35,33,32), 'flush'),
}
def expression(kind,name):
    g=grid(); shape,b,extra=EXPRESSIONS[name]
    eyes(g,kind,shape); brows(g,kind,*b); mouth(g,kind,name)
    if extra=='blush' and kind=='female': blush(g,False)
    if extra=='flush': blush(g,True)
    if extra=='tear':
        for x,y,c in ((33,47,'u'),(33,48,'u'),(32,49,'u'),(33,49,'g'),(34,49,'u'),(33,50,'u')): put(g,x,y,c)
    if kind=='female' and shape in ('open','half','wide','aside'):      # outer lashes
        top={'open':39,'half':41,'wide':39,'aside':39}[shape]
        for dx,dy in ((0,0),(-1,-1)): put(g,31+dx,top+dy,'e'); put(g,64-dx,top+dy,'e')
    return g

# ---- two sample hair items, to prove layering ----
def poly(g,pts,c):
    for y in range(N):
        xs=[]
        for k in range(len(pts)):
            (ax,ay),(bx,by)=pts[k],pts[(k+1)%len(pts)]
            if (ay>y+0.5)!=(by>y+0.5): xs.append(ax+(y+0.5-ay)*(bx-ax)/(by-ay))
        xs.sort()
        for a,b in zip(xs[::2],xs[1::2]):
            for x in range(math.ceil(a-0.5),math.floor(b-0.5)+1): put(g,x,y,c)
def stroke(g,pts,c,only='qRrt'):
    for (ax,ay),(bx,by) in zip(pts,pts[1:]):
        n=max(abs(bx-ax),abs(by-ay),1)
        for k in range(n+1):
            x=round(ax+(bx-ax)*k/n); y=round(ay+(by-ay)*k/n)
            if 0<=x<N and 0<=y<N and g[y][x] in only: g[y][x]=c

def hair_short():
    g=grid()
    poly(g,[(26,44),(23,30),(25,19),(32,11),(43,8),(55,8),(65,12),(71,20),(73,31),(70,44),(67,44),(67,32),(63,24),
            (59,31),(55,23),(49,32),(46,24),(38,33),(36,26),(30,33),(29,44)],'r')
    poly(g,[(60,13),(70,20),(73,31),(70,44),(67,44),(67,31),(64,22)],'R')
    for s in ([(31,18),(37,13),(45,12)],[(29,23),(33,18)],[(50,12),(56,13)]): stroke(g,s,'t'); stroke(g,[(x,y+1) for x,y in s],'t')
    for s in ([(46,24),(52,15),(60,14)],[(38,33),(41,22),(48,15)],[(55,23),(60,19),(66,22)],[(30,33),(30,24),(35,17)]): stroke(g,s,'R')
    for s in ([(59,31),(63,24)],[(49,32),(55,23)],[(38,33),(46,24)]): stroke(g,s,'q')
    outline(g); return g

def hair_long():
    back=grid(); front=grid()
    poly(back,[(24,30),(30,14),(48,9),(66,14),(72,30),(76,56),(78,78),(72,90),(64,84),(56,76),(40,76),(32,84),(24,90),(18,78),(20,56)],'R')
    for s in ([(25,40),(23,62),(26,82)],[(71,40),(73,62),(70,82)],[(30,60),(30,78)],[(66,60),(66,78)]): stroke(back,s,'q'); stroke(back,[(x+1,y) for x,y in s],'q')
    for s in ([(21,60),(20,76)],[(75,60),(76,74)]): stroke(back,s,'r')
    outline(back)
    poly(front,[(25,34),(26,22),(33,12),(44,8),(55,9),(65,14),(70,23),(71,36),(72,54),(69,66),(66,56),(67,38),(64,27),
                (58,33),(52,26),(45,34),(40,27),(33,37),(30,45),(30,58),(27,66),(24,52)],'r')
    poly(front,[(64,16),(70,24),(72,54),(69,66),(66,56),(67,36),(63,24)],'R')
    for s in ([(33,19),(39,14),(47,12)],[(28,28),(31,22)],[(52,12),(59,15)]): stroke(front,s,'t'); stroke(front,[(x,y+1) for x,y in s],'t')
    for s in ([(48,10),(40,18),(33,37)],[(48,10),(46,22),(45,34)],[(49,11),(56,20),(58,33)],[(27,36),(27,60)],[(69,38),(70,58)]): stroke(front,s,'R')
    for s in ([(33,37),(40,27)],[(45,34),(52,26)],[(58,33),(64,27)]): stroke(front,s,'q')
    outline(front); return back,front

def rgb(h): return tuple(int(h[i:i+2],16) for i in (1,3,5))+(255,)
def image(g):
    im=Image.new('RGBA',(N,N))
    for y in range(N):
        for x in range(N):
            if g[y][x]!='.': im.putpixel((x,y),rgb(PAL[g[y][x]][1]))
    return im
def rows(g): return [''.join(r) for r in g]

def main():
    back_long,front_long=hair_long()
    hair={'short':{'front':hair_short()},'long':{'back':back_long,'front':front_long}}
    data={"format":"base-bust/1","size":[96,96],"anchor":[48,95],
          "layerOrder":["hair.back","body","expression","hair.front"],
          "palette":{k:{"role":r,"default":c} for k,(r,c) in PAL.items()},
          "expressions":list(EXPRESSIONS),
          "busts":{k:{"body":rows(bust(k)),"expression":{n:rows(expression(k,n)) for n in EXPRESSIONS}} for k in ('male','female')},
          "sampleHair":{n:{p:rows(g) for p,g in v.items()} for n,v in hair.items()}}
    (HERE/'base_busts.json').write_text(json.dumps(data,indent=1))
    def comp(kind,expr,h=None):
        im=Image.new('RGBA',(N,N))
        if h and 'back' in hair[h]: im.alpha_composite(image(hair[h]['back']))
        im.alpha_composite(image(bust(kind))); im.alpha_composite(image(expression(kind,expr)))
        if h: im.alpha_composite(image(hair[h]['front']))
        return im
    bg=(70,78,96,255)
    def sheet(cells,cols,name,scale):
        r=math.ceil(len(cells)/cols)
        s=Image.new('RGBA',(cols*(N+4)+4,r*(N+4)+4),(44,48,62,255))
        for k,c in enumerate(cells):
            t=Image.new('RGBA',(N,N),bg); t.alpha_composite(c); s.paste(t,(4+(k%cols)*(N+4),4+(k//cols)*(N+4)))
        s.resize((s.width*scale,s.height*scale),Image.NEAREST).save(HERE/name)
    sheet([comp(k,e) for k in ('female','male') for e in EXPRESSIONS],6,'busts_expressions.png',3)
    sheet([comp('female','neutral'),comp('female','neutral','long'),comp('female','happy','short'),
           comp('male','neutral'),comp('male','neutral','short'),comp('male','angry','long')],3,'busts_hair.png',4)
    # game-ready layer sheets
    for k in ('male','female'):
        image(bust(k)).save(HERE/f'bust_{k}_body.png')
        s=Image.new('RGBA',(N*6,N))
        for i,e in enumerate(EXPRESSIONS): s.paste(image(expression(k,e)),(i*N,0))
        s.save(HERE/f'bust_{k}_expressions.png')
    print('ok')
if __name__=='__main__': main()
