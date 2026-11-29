import os, pathlib
os.chdir(pathlib.Path(__file__).resolve().parent)
import json
from PIL import Image, ImageDraw
D=json.load(open('base_bodies.json')); PAL=D['palette']
W=H=48; OX,OY=16,16
DARK={'h':'s','s':'S','S':'d','l':'c','c':'C','C':'o'}
def layer(px,parts,sel):
    return {(x,y):px[y][x] for y in range(32) for x in range(16) if px[y][x]!='.' and parts[y][x] in sel}
def put(can,lay,dx=0,dy=0):
    for (x,y),c in lay.items():
        X,Y=x+OX+dx,y+OY+dy
        if 0<=X<W and 0<=Y<H: can[(X,Y)]=c
def lift(leg,n):   # raise a foot: drop n shin rows, foot moves up
    return {(x,(y-n if y>=26 else y)):c for (x,y),c in sorted(leg.items(),key=lambda k:k[0][1]) if not (26<=y<26+n)}
def shear(lay,amp,top,bottom):
    return {(x+int(round(amp*(y-top)/(bottom-top))),y):c for (x,y),c in lay.items()}
def frame(sex,face,i):
    b=D['bodies'][sex][face]; px,pt=b['pixels'],b['parts']
    can={}; step=i in (0,2); bob=1 if step else 0; s={0:1,1:0,2:-1,3:0}[i]
    upper=layer(px,pt,'HTP')
    if face=='E':
        leg=layer(px,pt,'LR'); arm=layer(px,pt,'A')
        far={k:(DARK.get(c,c)) for k,c in leg.items()}
        if step:
            put(can,shear(far,-3*s,23,31)); put(can,shear(leg,3*s,23,31))
        else:
            put(can,lift(far,2) if i==1 else far,-1,0); put(can,leg if i==1 else lift(leg,2))
        for (x,y) in arm: upper[(x,y)]='C' if x>=9 else 'c'   # fill hidden torso
        for y in (13,):
            pass
        put(can,upper,0,bob)
        put(can,shear(arm,-2*s,14,22),0,bob)
    else:
        L,R=layer(px,pt,'L'),layer(px,pt,'R')
        amp={'S':0,'N':0,'SE':1,'NE':1}[face]
        if i==0: R=lift(R,2); L=shear(L,amp,23,31); R=shear(R,-amp,23,31)
        if i==2: L=lift(L,2); R=shear(R,amp,23,31); L=shear(L,-amp,23,31)
        put(can,L); put(can,R); put(can,upper,0,bob)
        A,B=layer(px,pt,'A'),layer(px,pt,'B')
        swing=lambda arm,n:{(x,y+(n if y>=18 else 0)):c for (x,y),c in arm.items()}|({(x,18):c for (x,y),c in arm.items() if y==18} if n>0 else {})
        put(can,swing(A,s),0,bob); put(can,swing(B,-s),0,bob)
    return can
def image(can):
    im=Image.new('RGBA',(W,H))
    for k,c in can.items(): im.putpixel(k,tuple(int(PAL[c][j:j+2],16) for j in (1,3,5))+(255,))
    return im
ORDER=['S','SE','E','NE','N','NW','W','SW']
for sex in ('male','female'):
    fr={}
    for f in ORDER:
        src=D['mirrors'].get(f,f)
        fr[f]=[image(frame(sex,src,i)) for i in range(4)]
        if f in D['mirrors']: fr[f]=[im.transpose(Image.FLIP_LEFT_RIGHT) for im in fr[f]]
    sheet=Image.new('RGBA',(W*4,H*8))
    for r,f in enumerate(ORDER):
        for i in range(4): sheet.paste(fr[f][i],(i*W,r*H))
    sheet.save(f'walk_{sex}_sheet.png')
    globals()[sex]=fr
S=5; gif=[]
for i in range(4):
    g=Image.new('RGBA',(8*34*S,2*40*S),(104,132,108,255)); d=ImageDraw.Draw(g)
    for row,sex in enumerate(('male','female')):
        for n,f in enumerate(ORDER):
            c=globals()[sex][f][i].crop((7,12,41,48)).resize((34*S,36*S),Image.NEAREST)
            g.alpha_composite(c,(n*34*S,row*40*S+14)); d.text((n*34*S+70,row*40*S+4),f,fill='white')
    gif.append(g.convert('P',palette=Image.ADAPTIVE))
gif[0].save('walk_preview.gif',save_all=True,append_images=gif[1:],duration=120,loop=0,disposal=2)
con=Image.new('RGBA',(34*S*8,40*S*2*4),(104,132,108,255))
for i,g in enumerate(gif): con.paste(g.convert('RGBA'),(0,i*40*S*2))
con.resize((con.width//2,con.height//2),Image.NEAREST).save('contact.png')
