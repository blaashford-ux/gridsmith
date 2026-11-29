"""Writes the shipped motion templates to src/Gridsmith.Core/Characters/Motion/*.motion.json. Run from the repo root.

Distances are for a 32-pixel body (referenceHeight 32) and are scaled to the actual body. Battle templates are written for a figure
facing east (e); the animator flips them for west. Part names are the humanoid rig's: hips torso head arm_near_left arm_right leg_left leg_right.
Creature templates use the part names of their body type, and 'body' for the whole creature."""
import json, pathlib, shutil
root = pathlib.Path(__file__).resolve().parent.parent
out = root / 'src/Gridsmith.Core/Characters/Motion'
out.mkdir(parents=True, exist_ok=True)
for f in out.glob('*.json'): f.unlink()

def fr(ms, parts=None, root_=None, events=None, rotate=None, flash=None):
    f = {'ms': ms, 'root': root_ or [0, 0], 'parts': parts or {}}
    if rotate is not None: f['rotate'] = rotate
    if flash: f['flash'] = True
    if events: f['events'] = events
    return f

def motion(name, body, loop, frames, hold=False, ref=32, params=None, only=None):
    m = {'format': 'motion/1', 'id': f'{body}_{name}', 'animation': name, 'bodyType': body, 'loop': loop}
    if hold: m['holdLast'] = True
    m['referenceHeight'] = ref
    if params: m['params'] = params
    m['facings'] = frames if isinstance(frames, dict) else {'default': frames}
    (out / f'{body}_{name}.motion.json').write_text(json.dumps(m, indent=1) + '\n', encoding='utf-8', newline='\n')

UP = lambda n: {'dy': n}
top = lambda n: {p: {'dy': n} for p in ('head', 'torso', 'arm_near_left', 'arm_right')}

# ---------------- humanoid, field ----------------
motion('field_idle', 'humanoid', True, [fr(200), fr(200, top(1)), fr(200, top(1)), fr(200)], params={'amplitude': 1})
walk = json.loads((root / 'examples/field_walk.motion.json').read_text(encoding='utf-8'))
m = walk; m['id'] = 'humanoid_field_walk'; m['params'] = {'amplitude': 1, 'stride': 1, 'swing': 1, 'bob': 1}
(out / 'humanoid_field_walk.motion.json').write_text(json.dumps(m, indent=1) + '\n', encoding='utf-8', newline='\n')
motion('tool_use', 'humanoid', False, [
    fr(120, {'arm_near_left': {'dy': -2}}),
    fr(80, {'arm_near_left': {'dy': -3, 'dx': -1}}),
    fr(160, {'arm_near_left': {'dy': 1, 'dx': 1}, 'head': {'dy': 1}, 'torso': {'dy': 1}}, events=['impact']),
    fr(120, {'arm_near_left': {'dy': 1}, 'head': {'dy': 1}, 'torso': {'dy': 1}}),
    fr(80, {}),
], params={'amplitude': 1})

# ---------------- humanoid, battle (facing east) ----------------
motion('battle_idle', 'humanoid', True, [fr(180, {'arm_near_left': {'dy': -1}}), fr(180, {'arm_near_left': {'dy': 0}, 'head': {'dy': 1}, 'torso': {'dy': 1}}),
                                          fr(180, {'arm_near_left': {'dy': -1}}), fr(180, {'arm_near_left': {'dy': 0}, 'head': {'dy': 1}, 'torso': {'dy': 1}})], params={'amplitude': 1})
motion('battle_attack', 'humanoid', False, [
    fr(140, {'arm_near_left': {'dy': -3, 'dx': -1}, 'torso': {'dx': -1}, 'head': {'dx': -1}}, [-1, 0]),
    fr(100, {'arm_near_left': {'dy': -4, 'dx': -1}, 'torso': {'dx': -1}, 'head': {'dx': -1}}, [-1, 0]),
    fr(60, {'arm_near_left': {'dy': 1, 'dx': 4}, 'torso': {'dx': 1}, 'head': {'dx': 1}}, [2, 0], ['hit']),
    fr(160, {'arm_near_left': {'dy': 2, 'dx': 4}, 'torso': {'dx': 1}, 'head': {'dx': 1}}, [2, 0]),
    fr(100, {'arm_near_left': {'dy': 0, 'dx': 1}}, [1, 0]),
], params={'amplitude': 1})
motion('battle_skill', 'humanoid', False, [
    fr(140, {'arm_near_left': {'dy': -2}, 'arm_right': {'dy': -2}}),
    fr(120, {'arm_near_left': {'dy': -3}, 'arm_right': {'dy': -3}, 'head': {'dy': -1}}),
    fr(100, {'arm_near_left': {'dy': -5}, 'arm_right': {'dy': -5}, 'head': {'dy': -1}, 'torso': {'dy': -1}}),
    fr(80, {'arm_near_left': {'dy': -2, 'dx': 3}, 'arm_right': {'dy': -2, 'dx': 3}}, [1, 0], ['cast']),
    fr(100, {'arm_near_left': {'dy': -1, 'dx': 2}}, [1, 0]),
    fr(140, {}),
], params={'amplitude': 1})
motion('battle_defend', 'humanoid', False, [
    fr(80, {'arm_near_left': {'dy': -2, 'dx': 2}}),
    fr(80, {'arm_near_left': {'dy': -4, 'dx': 3}, 'torso': {'dx': -1}, 'head': {'dx': -1}}, [0, 1]),
    fr(80, {'arm_near_left': {'dy': -4, 'dx': 3}, 'torso': {'dx': -1}, 'head': {'dx': -1}}, [0, 1]),
], hold=True, params={'amplitude': 1})
motion('battle_hurt', 'humanoid', False, [
    fr(90, {}, [-2, 0], flash=True), fr(90, {'head': {'dx': -1}}, [-3, 0]), fr(90, {}, [-1, 0]),
], params={'amplitude': 1})
motion('battle_collapse', 'humanoid', False, [
    fr(120, {'head': {'dy': 1}, 'torso': {'dy': 1}}, [0, 1]),
    fr(120, {}, [2, -1], rotate=-25),
    fr(120, {}, [5, -3], rotate=-55),
    fr(120, {}, [8, -5], rotate=-85),
    fr(120, {}, [9, -6], rotate=-90),
], hold=True, params={'amplitude': 1})

# ---------------- creatures ----------------
# Whole-creature motion uses the part 'body' (every pixel of a creature is moved with it unless it belongs to another part).
BODY = lambda **k: {'body': k}
def creature_battle(body):
    motion('battle_idle', body, True, [fr(180), fr(180, BODY(dy=1)), fr(180), fr(180, BODY(dy=1))], params={'amplitude': 1})
    motion('battle_attack', body, False, [
        fr(140, {}, [-3, 0]), fr(100, {}, [-4, 0]), fr(60, {}, [5, 0], ['hit']), fr(160, {}, [5, 0]), fr(100, {}, [2, 0])], params={'amplitude': 1})
    motion('battle_hurt', body, False, [fr(90, {}, [-2, 0], flash=True), fr(90, {}, [-3, 0]), fr(90, {}, [-1, 0])], params={'amplitude': 1})
    motion('battle_collapse', body, False, [
        fr(120, BODY(squash=0.85), [0, 0]), fr(120, BODY(squash=0.8), [1, 0], rotate=-25), fr(120, BODY(squash=0.8), [3, -2], rotate=-55),
        fr(120, BODY(squash=0.8), [6, -4], rotate=-85), fr(120, BODY(squash=0.8), [7, -5], rotate=-90)], hold=True, params={'amplitude': 1})
for b in ('quadruped', 'bird', 'blob', 'object'): creature_battle(b)

motion('mob_move', 'quadruped', True, [
    fr(140, {'leg_front': {'shear': 2}, 'leg_back': {'shear': -2}, 'tail': {'dx': -1}}, events=['footstep']),
    fr(140, {'body': {'dy': -1}}),
    fr(140, {'leg_front': {'shear': -2}, 'leg_back': {'shear': 2}, 'tail': {'dx': 1}}, events=['footstep']),
    fr(140, {'body': {'dy': -1}}),
], params={'amplitude': 1})
motion('mob_move', 'bird', True, [fr(140, {'wing': {'swing': -1}}, [0, 0]), fr(140, {'wing': {'swing': 1}}, [0, -2]), fr(140, {'wing': {'swing': -1}}, [0, 0], ['footstep']), fr(140, {'wing': {'swing': 1}}, [0, -1])], params={'amplitude': 1})
motion('mob_move', 'blob', True, [fr(140, BODY(squash=0.8)), fr(140, BODY(squash=1.1), [0, -3]), fr(140, BODY(squash=1.0), [0, -2]), fr(140, BODY(squash=0.9), [0, 0], ['footstep'])], params={'amplitude': 1})
motion('mob_move', 'object', True, [fr(140), fr(140, {}, [0, -1]), fr(140, {}, [0, -2]), fr(140, {}, [0, -1])], params={'amplitude': 1})

# schema: the extra fields these templates use
sp = root / 'schemas/motion.schema.json'
s = json.loads(sp.read_text(encoding='utf-8'))
item = s['properties']['facings']['additionalProperties']['items']
item['properties']['rotate'] = {'type': 'number', 'description': 'degrees, the whole figure about its feet (collapse)'}
item['properties']['flash'] = {'type': 'boolean', 'description': 'draw the frame in the lightest shade of every material (hurt)'}
part = item['properties']['parts']['additionalProperties']['properties']
part['squash'] = {'type': 'number', 'description': 'vertical scale of the part about its bottom edge'}
s['properties']['bodyType'] = {'type': 'string'}
s['properties']['animation']['enum'] = ['field_idle', 'field_walk', 'tool_use', 'mob_move', 'battle_idle', 'battle_attack', 'battle_skill', 'battle_defend', 'battle_hurt', 'battle_collapse']
sp.write_text(json.dumps(s, indent=1) + '\n', encoding='utf-8', newline='\n')
print(sorted(p.name for p in out.glob('*.json')))
