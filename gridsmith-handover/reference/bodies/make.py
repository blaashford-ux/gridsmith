import os, pathlib
os.chdir(pathlib.Path(__file__).resolve().parent)
import json
from PIL import Image, ImageDraw
W,H=16,32
PAL={'.':None,'o':'#3a2430','s':'#f2c29a','S':'#d9996f','h':'#ffdcb8','d':'#a8684f',
     'c':'#8b9bb4','C':'#5f6d8c','l':'#b4c2d6','e':'#2b2038','m':'#b96a5c'}
PARTS={'H':'head','T':'torso','P':'hips','A':'arm_near_left','B':'arm_right','L':'leg_left','R':'leg_right'}
# Fixed part-map colours for body import (see docs/file-formats.md).
PARTMAP={'H':(255,0,0),'T':(0,255,0),'P':(0,0,255),'A':(255,255,0),'B':(255,0,255),'L':(0,255,255),'R':(255,128,0)}
def rows(spec):
    out={}
    for r,a,b in spec:
        for y in (range(r[0],r[1]+1) if isinstance(r,tuple) else [r]): out[y]=(a,b)
    return out

def head(face):
    top=["................","................",".....oooooo.....","....ohhsssSo....","...ohhssssSSo..."]
    mid={'S': ["hssssssS","hssssssS","hesssseS","hesssseS","hssssssS","hssmmssS"],
         'SE':["hssssssS","hssssssS","hssessex","hdsessex","hdssssSS","hsssmmSS"],
         'E': ["hssssssS","hsssssss","hsssssex","hssdssex","hssdssSs","hsssssmS"],
         'NE':["hsssssSS","hsssssSS","hsssssSS","hssssdSS","hssssdSS","hssssSSS"],
         'N': ["hssssssS","hssssssS","hssssssS","hssssssS","hsssssSS","hSssssSS"]}[face]
    rows=top+["...o"+m.replace('x','S')+"o..." for m in mid]
    if face=='E': rows[9]="...ohssdsssSso.."
    return rows+["....ohsssSSo....",".....ooddoo....."]

BODY={
 'male':{
  'S':["....oosddsoo....","..ooddllccdddo..",*["..ohdllccCCdSo.."]*4,"..ohdlcccCCdSo..","..ohdCCCCCCdSo..",
       "..osdlccccCdSo..","..oddlccccCddo..","...oolcccCCoo...","....olcooCCo....","....oCCooCCo....",
       *["....ohsoosSo...."]*4,"...ohssoosSSo...","...oooo..oooo..."],
  'SE':[".....osddsoo....","...oddllcccddo..",*["...ohdlccccCdo.."]*4,"...ohdlcccCCdo..","...ohdCCCCCCo...",
       "...osdlccccCo...","...oddlcccCCo...","....oolccCCo....","....olcoocCo....","....oCCooCCo....",
       *["....ohsooSSo...."]*4,"....ohssooSSSo..","....oooo.ooooo.."],
  'E':["......osdo......",".....ocddCo.....",*[".....ochsdCo...."]*4,".....oChsdCo....",".....oCssdCo....",
       ".....olssdCo....",".....olddcCo....",".....olccCCo....",".....olccCCo....",".....oCCCCCo....",
       *["......ohsSo....."]*4,"......ohssSSo...","......ooooooo..."],
 },
 'female':{
  'S':[".....osddso.....","....oddssddo....","...ohdlccCdSo...","...ohllccCCSo...","...ohdlccCdSo...",
       "...osollcCoSo...","...osolccCoSo...","...osolccCoSo...","...osollcCoSo...",
       "...osdlccCdSo...","...oddlccCCdo...","....olcccCCo....","....olcooCCo....","....oCsoosCo....",
       *["....ohsoosSo...."]*3,"....ohsoosSo....","....ooo..ooo...."],
  'SE':[".....osddso.....","....oddssddo....","...ohdlccccdo...","...ohdllcccCo...","...ohdlccCCdo...",
       "...osollcCoSo...","...osolccCoSo...","...osolccCoo....","...osolccCCo....",
       "...osdlccccCo...","...oddlcccCCo...","....olcccCCo....","....olcoocCo....","....oCsoosCo....",
       *["....ohsooSSo...."]*3,"....ohssooSSo...","....oooo.oooo..."],
  'E':["......osdo......","......osdo......",".....ocddCo.....",".....ochsdCCo...",".....ochsdCo....",
       "......ohsdo.....","......ohsdo.....","......ohsdo.....",".....olhsdo.....",
       "....ollssdCo....","....olcddcCo....","....oCccCCo.....",".....olccCo.....",".....ohsSSo.....",
       *["......ohsSo....."]*3,"......ohsSSo....","......oooooo...."],
 }}

def body_rows(sex,face):
    return BODY[sex][{'N':'S','NE':'SE'}.get(face,face)]

def partmap(face,pix):
    out=[]
    for y,r in enumerate(pix):
        line=''
        for x,c in enumerate(r):
            if c=='.': p='.'
            elif y<=12: p='H'
            elif y>=23: p='L' if (x<8 or face=='E') else 'R'
            elif face=='E': p='A' if (14<=y<=22 and 7<=x<=9) else ('P' if y>=21 else 'T')
            elif 14<=y<=22 and x<=4: p='A'
            elif 14<=y<=22 and x>=11: p='B'
            else: p='P' if y>=21 else 'T'
            line+=p
        out.append(line)
    return out

def render(sex,face):
    px=head(face)+body_rows(sex,face)
    assert len(px)==32,(sex,face,len(px))
    for i,r in enumerate(px): assert len(r)==16,(sex,face,i,r,len(r))
    return px,partmap(face,px)

FACES=['S','SE','E','NE','N']
data={'format':'base-body/1','size':[W,H],'anchor':[8,31],'palette':{k:v for k,v in PAL.items() if v},
      'parts':PARTS,'mirrors':{'W':'E','SW':'SE','NW':'NE'},'pose':'stand','status':'first draft','bodies':{}}
def img(g):
    im=Image.new('RGBA',(W,H))
    for y,r in enumerate(g):
        for x,c in enumerate(r):
            if PAL[c]: im.putpixel((x,y),tuple(int(PAL[c][i:i+2],16) for i in (1,3,5))+(255,))
    return im
S=10
sheet=Image.new('RGBA',(5*(W*S+30)+30,2*(H*S+40)+20),(104,132,108,255)); d=ImageDraw.Draw(sheet)
for row,sex in enumerate(['male','female']):
    data['bodies'][sex]={}
    strip=Image.new('RGBA',(W*5,H))
    for i,f in enumerate(FACES):
        px,own=render(sex,f); data['bodies'][sex][f]={'pixels':px,'parts':own}
        ox,oy=30+i*(W*S+30),30+row*(H*S+40)
        im=img(px); strip.paste(im,(i*W,0))
        sheet.alpha_composite(im.resize((W*S,H*S),Image.NEAREST),(ox,oy))
        sheet.alpha_composite(im,(ox+W*S+4,oy+H*S-32))
        d.text((ox,oy-16),f'{sex} {f}',fill='white')
    strip.save(f'base_{sex}_stand.png')
    marks=Image.new('RGBA',(W*5,H))
    for i,f in enumerate(FACES):
        for y,line in enumerate(data['bodies'][sex][f]['parts']):
            for x,c in enumerate(line):
                if c in PARTMAP: marks.putpixel((i*W+x,y),PARTMAP[c]+(255,))
    marks.save(f'base_{sex}_parts.png')
sheet.save('base_bodies_preview.png')
json.dump(data,open('base_bodies.json','w'),indent=1)
