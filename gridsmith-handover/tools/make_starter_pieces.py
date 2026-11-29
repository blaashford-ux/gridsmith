"""Writes src/Gridsmith.Core/Characters/starter_pieces.json: the first set of attachment pieces (hair and held tools)
drawn as character grids. Run from the repo root. Colours are theme colour ids so every theme can show them."""
import json, pathlib
root = pathlib.Path(__file__).resolve().parent.parent
def pad(rows, top, w=16, h=16):
    out = ['.' * w] * top + rows
    return out + ['.' * w] * (h - len(out))
def chk(rows):
    for r in rows: assert len(r) == 16, (r, len(r))
    return rows

HAIR_FRONT = pad(chk([
 '.....oooooo.....', '....o332222o....', '...o33222211o...', '...o22222211o...', '...o22....11o...', '...o2......1o...']), 2)
HAIR_E = pad(chk([
 '.....oooooo.....', '....o332222o....', '...o33222211o...', '...o22222211o...', '...o222.....1o..'[:16], '...o222......o..'[:16]]), 2)
HAIR_N = pad(chk([
 '.....oooooo.....', '....o332222o....', '...o33222211o...', '...o22222211o...', '...o22222211o...', '...o22222211o...',
 '...o22222111o...', '...o22221111o...', '...o22221111o...', '....o221111o....']), 2)
SWORD = pad(chk([
 '.......oo.......', '......o32o......', '......o32o......', '......o32o......', '......o32o......', '......o32o......', '......o32o......',
 '......o32o......', '......o31o......', '......o21o......', '....oGGGGGGo....', '......oWWo......', '......oWWo......', '......oWWo......', '......oggo......']), 0)
AXE = pad(chk([
 '.......ooo......', '......o333oo....', '......o3322oo...', '......o33221o...', '......o33221o...', '......o3321o....', '......o221oo....',
 '......oWWo......', '......oWWo......', '......oWWo......', '......oWWo......', '......oWWo......', '......oWWo......', '......oWWo......', '......oggo......']), 0)
PICK = pad(chk([
 '..oooooooooo....', '.o3333322221o...', 'o33oooooooo1o...', 'o3o...oWWo.oo...', 'oo....oWWo......', '......oWWo......', '......oWWo......', '......oWWo......',
 '......oWWo......', '......oWWo......', '......oWWo......', '......oWWo......', '......oWWo......', '......oggo......']), 0)
CAN = pad(chk([
 '................', '.......oooo.....', '......o2332o....', '..oo..o2332o....', '.o33oo23332o....', 'o3oo3o23332o....', 'oo..o322222o....',
 '....o322221o....', '....o222211o....', '....o222111o....', '.....oooooo.....', '................']), 0)

def piece(id_, slot, kind, one_sided, arts, anchor, roles, grip=None, order=None, size=(16, 16), name=None):
    p = {'id': id_, 'name': name or id_.replace('_', ' '), 'slot': slot, 'kind': kind, 'bodies': ['male', 'female'], 'oneSided': one_sided,
         'roles': roles}
    if grip: p['grip'] = grip
    return {'piece': p, 'size': list(size), 'anchor': anchor, 'order': order, 'art': arts}
ANG = {'s': 0, 'se': 25, 'e': 50, 'ne': 75, 'n': 0, 'nw': -75, 'w': -50, 'sw': -25}
data = {
 'format': 'starter-pieces/1',
 'palette': {'o': 'outline.0', '1': 'hair.1', '2': 'hair.2', '3': 'hair.3'},
 'pieces': [
  piece('short_hair', 'hair', 'rigid', False, {'s': HAIR_FRONT, 'se': HAIR_FRONT, 'e': HAIR_E, 'ne': HAIR_FRONT, 'n': HAIR_N}, [8, 2],
        {'hair': {'swatch': 'hair', 'levels': 3}}, name='Short hair'),
 ],
}
# held tools use their own colours: a second palette per piece
TOOLS = {
 'sword': (SWORD, {'o': 'outline.0', '3': 'metal.4', '2': 'metal.3', '1': 'metal.2', 'G': 'metal.2', 'W': 'wood.3', 'g': 'wood.0'}, {'blade': {'swatch': 'metal', 'levels': 3}, 'handle': {'swatch': 'main', 'levels': 2}}, [8, 12]),
 'axe': (AXE, {'o': 'outline.0', '3': 'metal.4', '2': 'metal.3', '1': 'metal.2', 'W': 'wood.3', 'g': 'wood.0'}, {'head': {'swatch': 'metal', 'levels': 3}, 'handle': {'swatch': 'main', 'levels': 2}}, [8, 11]),
 'pickaxe': (PICK, {'o': 'outline.0', '3': 'metal.4', '2': 'metal.3', '1': 'metal.2', 'W': 'wood.3', 'g': 'wood.0'}, {'head': {'swatch': 'metal', 'levels': 3}, 'handle': {'swatch': 'main', 'levels': 2}}, [8, 11]),
 'watering_can': (CAN, {'o': 'outline.0', '3': 'metal.4', '2': 'metal.3', '1': 'metal.2'}, {'can': {'swatch': 'metal', 'levels': 3}}, [7, 8]),
}
for id_, (art, pal, roles, grip) in TOOLS.items():
    pc = piece(id_, 'hand_near', 'rigid', True, {'s': art}, grip, roles, grip={'point': grip, 'angles': ANG})
    pc['palette'] = pal
    data['pieces'].append(pc)
(root / 'src/Gridsmith.Core/Characters/starter_pieces.json').write_text(json.dumps(data, indent=1) + '\n', encoding='utf-8', newline='\n')
print('wrote', len(data['pieces']), 'pieces')
