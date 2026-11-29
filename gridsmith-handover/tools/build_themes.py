#!/usr/bin/env python3
"""Build themes/*.theme.json and the preview images. Material ramps are proposals, editable in the app."""
import json, pathlib
from PIL import Image, ImageDraw
R=pathlib.Path(__file__).resolve().parent.parent
OUT=R/'themes'
def h2r(h): return tuple(int(h[i:i+2],16) for i in (1,3,5))
def r2h(c): return '#%02x%02x%02x'%tuple(c)
def lin(v):
    v/=255; return v/12.92 if v<=0.04045 else ((v+0.055)/1.055)**2.4
def oklab(h):
    r,g,b=(lin(v) for v in h2r(h))
    l=(0.4122214708*r+0.5363325363*g+0.0514459929*b)**(1/3)
    m=(0.2119034982*r+0.6806995451*g+0.1073969566*b)**(1/3)
    s=(0.0883024619*r+0.2817188376*g+0.6299787005*b)**(1/3)
    return (0.2104542553*l+0.7936177850*m-0.0040720468*s,1.9779984951*l-2.4285922050*m+0.4505937099*s,0.0259040371*l+0.7827717662*m-0.8086757660*s)

# target material ramps, dark to light
T={
 'outline':['#1d1020'],
 'grass':['#2f6b32','#478c3a','#68ad45','#93cc58'],
 'foliage':['#12332a','#1f5233','#2f7338','#4a9440','#82bd4c'],
 'pine':['#0e2a33','#16424a','#1f5c55','#2f7a62','#4f9a76'],
 'bark':['#3a2118','#5a3522','#7a4c2c','#9c6a3c'],
 'dirt':['#6b4630','#8f6040','#b07e50','#cc9c68','#e3bd8a'],
 'water':['#1b3f78','#2862a8','#3d8ccc','#78c0e4','#e8f6ff'],
 'stone':['#454a60','#656c80','#888e9e','#adb3be','#d2d6dc'],
 'wood':['#4a2a1a','#7a4a28','#a86e38','#cc9450','#e8bc74'],
 'metal':['#34384a','#596078','#8890a8','#bcc6d8','#f0f4ff'],
 'cloth':['#3f4766','#5f6d8c','#8b9bb4','#b4c2d6'],
 'skin':['#a8684f','#d9996f','#f2c29a','#ffdcb8'],
 'hair':['#3b2216','#6b3d22','#96592c','#c4813f'],
 'red':['#8c1f2b','#cc3340','#f06858'],
 'yellow':['#c08a1c','#f0c030','#fff078'],
 'white':['#c8c8d8','#f4f4f8'],
 'purple':['#54307c','#8c52b4','#bc8cdc'],
 'pink':['#b4487c','#e87cac','#ffb8d0'],
}
MD=[0,36,73,109,146,182,219,255]
SNES=[(v<<3)|(v>>2) for v in range(32)]
FIXED={
 'gameboy':('Game Boy (4 shades)','The common green approximation of the original screen.',
   '0f380f 306230 8bac0f 9bbc0f'),
 'nes':('NES','The NES has no official RGB values. This is the Lospec "Nintendo Entertainment System" list.',
   '000000 fcfcfc f8f8f8 bcbcbc 7c7c7c a4e4fc 3cbcfc 0078f8 0000fc b8b8f8 6888fc 0058f8 0000bc d8b8f8 9878f8 6844fc 4428bc f8b8f8 f878f8 d800cc 940084 f8a4c0 f85898 e40058 a80020 f0d0b0 f87858 f83800 a81000 fce0a8 fca044 e45c10 881400 f8d878 f8b800 ac7c00 503000 d8f878 b8f818 00b800 007800 b8f8b8 58d854 00a800 006800 b8f8d8 58f898 00a844 005800 00fcfc 00e8d8 008888 004058 f8d8f8 787878'),
 'pico8':('PICO-8','PICO-8 is by Lexaloffle Games.',
   '000000 1d2b53 7e2553 008751 ab5236 5f574f c2c3c7 fff1e8 ff004d ffa300 ffec27 00e756 29adff 83769c ff77a8 ffccaa'),
 'db32':('DawnBringer 32','Palette by DawnBringer.',
   '000000 222034 45283c 663931 8f563b df7126 d9a066 eec39a fbf236 99e550 6abe30 37946e 4b692f 524b24 323c39 3f3f74 306082 5b6ee1 639bff 5fcde4 cbdbfc ffffff 9badb7 847e87 696a6a 595652 76428a ac3232 d95763 d77bba 8f974a 8a6f30'),
 'endesga32':('Endesga 32','Palette by ENDESGA.',
   'be4a2f d77643 ead4aa e4a672 b86f50 733e39 3e2731 a22633 e43b44 f77622 feae34 fee761 63c74d 3e8948 265c42 193c3e 124e89 0099db 2ce8f5 ffffff c0cbdc 8b9bb4 5a6988 3a4466 262b44 181425 ff0044 68386c b55088 f6757a e8b796 c28569'),
 'resurrect64':('Resurrect 64','Palette by Kerrie Lake.',
   '2e222f 3e3546 625565 966c6c ab947a 694f62 7f708a 9babb2 c7dcd0 ffffff 6e2727 b33831 ea4f36 f57d4a ae2334 e83b3b fb6b1d f79617 f9c22b 7a3045 9e4539 cd683d e6904e fbb954 4c3e24 676633 a2a947 d5e04b fbff86 165a4c 239063 1ebc73 91db69 cddf6c 313638 374e4a 547e64 92a984 b2ba90 0b5e65 0b8a8f 0eaf9b 30e1b9 8ff8e2 323353 484a77 4d65b4 4d9be6 8fd3ff 45293f 6b3e75 905ea9 a884f3 eaaded 753c54 a24b6f cf657f ed8099 831c5d c32454 f04f78 f68181 fca790 fdcbb0'),
}

# Hand-picked material ramps (dark to light) for the fixed palettes. Anything not listed is matched automatically.
PICK={
 'gameboy':dict(outline='0f380f',grass='306230 8bac0f 9bbc0f',foliage='0f380f 306230 8bac0f',pine='0f380f 306230 8bac0f',bark='0f380f 306230',dirt='306230 8bac0f',water='0f380f 306230 8bac0f 9bbc0f',stone='306230 8bac0f 9bbc0f',skin='306230 8bac0f 9bbc0f',cloth='306230 8bac0f'),
 'nes':dict(outline='000000',grass='007800 00a800 58d854 b8f8b8',foliage='005800 006800 007800 00a800 58d854',pine='004058 005800 006800 007800 00a844',bark='503000 881400 ac7c00 e45c10',dirt='503000 ac7c00 fca044 fce0a8',water='0000bc 0058f8 0078f8 3cbcfc fcfcfc',stone='7c7c7c bcbcbc f8f8f8'),
 'pico8':dict(outline='000000',grass='008751 00e756',foliage='1d2b53 008751 00e756',pine='1d2b53 008751',bark='7e2553 ab5236',dirt='5f574f ab5236 ffa300 ffccaa',water='1d2b53 29adff c2c3c7 fff1e8',stone='5f574f 83769c c2c3c7 fff1e8',skin='ab5236 ff77a8 ffccaa fff1e8',cloth='1d2b53 5f574f 83769c c2c3c7',hair='000000 7e2553 ab5236 ffa300'),
 'db32':dict(outline='222034',grass='4b692f 6abe30 99e550',foliage='323c39 4b692f 37946e 6abe30 99e550',pine='222034 323c39 4b692f 37946e',bark='45283c 663931 8f563b 8a6f30',dirt='663931 8f563b d9a066 eec39a',water='3f3f74 306082 5b6ee1 639bff cbdbfc',stone='595652 696a6a 847e87 9badb7 cbdbfc'),
 'endesga32':dict(outline='181425',grass='265c42 3e8948 63c74d',foliage='193c3e 265c42 3e8948 63c74d',pine='181425 193c3e 265c42 3e8948',bark='3e2731 733e39 b86f50',dirt='733e39 b86f50 c28569 e4a672 ead4aa',water='124e89 0099db 2ce8f5 ffffff',stone='3a4466 5a6988 8b9bb4 c0cbdc',wood='3e2731 733e39 b86f50 e4a672 ead4aa'),
 'resurrect64':dict(outline='2e222f',grass='165a4c 239063 1ebc73 91db69',foliage='165a4c 239063 547e64 91db69 cddf6c',pine='313638 374e4a 165a4c 547e64',bark='45293f 6e2727 9e4539 cd683d',dirt='4c3e24 694f62 966c6c ab947a c7dcd0',water='484a77 4d65b4 4d9be6 8fd3ff ffffff',stone='3e3546 625565 7f708a 9babb2 c7dcd0'),
}

def spaced(tid,name,space,snap,credit):
    colors={};ramps={}
    for mat,cols in T.items():
        ids=[]
        for i,h in enumerate(cols):
            v=r2h(snap(c) for c in h2r(h))
            k=next((k for k,x in colors.items() if x==v),None)
            if not k: k=f'{mat}.{i}'; colors[k]=v
            if k not in ids: ids.append(k)
        ramps[mat]=ids
    return theme(tid,name,space,credit,colors,ramps)
def fixed(tid,name,credit,hexes):
    colors={f'{tid}.{i:02d}':'#'+h for i,h in enumerate(hexes.split())}
    lab={k:oklab(v) for k,v in colors.items()}
    ramps={}
    for mat,cols in T.items():
        ids=[]
        if mat in PICK.get(tid,{}):
            byhex={v:k for k,v in colors.items()}
            ramps[mat]=[byhex['#'+h] for h in PICK[tid][mat].split()]
            continue
        for h in cols:
            t=oklab(h)
            if tid=='gameboy': k=min(lab,key=lambda k:abs(lab[k][0]-t[0]))
            else: k=min(lab,key=lambda k:(lab[k][0]-t[0])**2+2*((lab[k][1]-t[1])**2+(lab[k][2]-t[2])**2))
            if k not in ids: ids.append(k)
        ramps[mat]=sorted(ids,key=lambda k:lab[k][0])
    return theme(tid,name,'fixed',credit,colors,ramps)
def theme(tid,name,space,credit,colors,ramps):
    d={"format":"theme/1","id":tid,"name":name,"colorSpace":space,"credit":credit,
       "colors":[{"id":k,"hex":v} for k,v in colors.items()],"ramps":ramps,"outline":ramps['outline'][0]}
    (OUT/f'{tid}.theme.json').write_text(json.dumps(d,indent=1)); return d

def main():
    near=lambda levels: (lambda c: min(levels,key=lambda l:abs(l-c)))
    themes=[spaced('snes','SNES','rgb15',near(SNES),'Starting set within the SNES 15-bit range; the console has no fixed palette.'),
            spaced('megadrive','Mega Drive','rgb9',near(MD),'Starting set within the Mega Drive 9-bit range; the console has no fixed palette.')]
    themes+=[fixed(k,*v) for k,v in FIXED.items()]
    themes.append(spaced('custom_starter','Custom (starter to edit)','rgb24',lambda c:c,'Starting point for your own theme.'))
    # swatches
    W=900; rows=[]
    for t in themes:
        hx={c['id']:c['hex'] for c in t['colors']}
        n=len(hx); per=48; lines=(n+per-1)//per
        im=Image.new('RGB',(W,24+lines*18+6),(34,34,42)); d=ImageDraw.Draw(im)
        d.text((8,6),f"{t['name']}  ({n} colours)",fill='white')
        for i,h in enumerate(hx.values()): d.rectangle([8+(i%per)*18,22+(i//per)*18,8+(i%per)*18+16,22+(i//per)*18+16],fill=h)
        rows.append(im)
    s=Image.new('RGB',(W,sum(r.height for r in rows)),(34,34,42)); y=0
    for r in rows: s.paste(r,(0,y)); y+=r.height
    s.save(OUT/'swatches.png')
    # the approved forest scene recoloured by material and level
    test=json.loads((R/'examples/forest-test.theme.json').read_text())
    thx={c['id']:c['hex'] for c in test['colors']}
    where={}
    for mat,ids in test['ramps'].items():
        for i,k in enumerate(ids): where.setdefault(thx[k],(mat,i,len(ids)))
    scene=Image.open(R/'reference/forest/forest_1x.png').convert('RGB')
    tiles=[]
    for t in themes:
        hx={c['id']:c['hex'] for c in t['colors']}
        table={}
        for src,(mat,i,n) in where.items():
            mat={'feature':'outline'}.get(mat,mat)
            ramp=t['ramps'][mat]
            j=len(ramp)//2 if n==1 else round(i/(n-1)*(len(ramp)-1))
            table[h2r(src)]=h2r(hx[ramp[j]])
        im=scene.copy(); im.putdata([table.get(p,p) for p in (scene.get_flattened_data() if hasattr(scene,'get_flattened_data') else scene.getdata())])
        c=Image.new('RGB',(480,288),(34,34,42)); c.paste(im,(0,18)); ImageDraw.Draw(c).text((6,4),t['name'],fill='white'); tiles.append(c)
    g=Image.new('RGB',(480*3,288*3),(34,34,42))
    for k,c in enumerate(tiles): g.paste(c,((k%3)*480,(k//3)*288))
    g.save(OUT/'forest_in_each_theme.png')
    print(len(themes),'themes')
if __name__=='__main__': main()
