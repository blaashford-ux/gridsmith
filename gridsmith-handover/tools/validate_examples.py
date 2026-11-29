#!/usr/bin/env python3
"""Check every example and reference data file against its schema, plus cross-references."""
import json, pathlib, sys
from jsonschema import Draft202012Validator
R=pathlib.Path(__file__).resolve().parent.parent
load=lambda p: json.loads((R/p).read_text())
PAIRS={'project':'examples/project.json','theme':'examples/forest-test.theme.json','document':'examples/villager.doc.json',
 'draw-ops':'examples/draw-call.json','blueprint':'examples/forest.blueprint.json','rig':'examples/humanoid.rig.json',
 'motion':'examples/field_walk.motion.json','piece':'examples/pickaxe.piece.json','map':'examples/clearing.map.json',
 'background':'examples/forest_day.background.json','pack':'examples/pack.json','palettes':'examples/palettes.json',
 'base-body':'reference/bodies/base_bodies.json','base-bust':'reference/portraits/base_busts.json'}
RECIPES=['examples/mossy_stone.recipe.json','examples/grass.recipe.json','examples/rock_large.recipe.json']
bad=[]
def check(schema,path):
    s=load(f'schemas/{schema}.schema.json'); Draft202012Validator.check_schema(s)
    for e in Draft202012Validator(s).iter_errors(load(path)): bad.append(f'{path}: {list(e.path)}: {e.message[:160]}')
for k,v in PAIRS.items(): check(k,v)
for p in RECIPES: check('recipe',p)
used={f'schemas/{k}.schema.json' for k in PAIRS}|{'schemas/recipe.schema.json'}
for f in (R/'schemas').glob('*.json'):
    if f'schemas/{f.name}' not in used: bad.append(f'no example for {f.name}')
# cross-references
t=load('examples/forest-test.theme.json'); ids={c['id'] for c in t['colors']}
for name,ramp in t['ramps'].items(): bad+=[f'theme ramp {name}: unknown {c}' for c in ramp if c not in ids]
d=load('examples/villager.doc.json'); bad+=[f'document palette: unknown {c}' for c in d['palette'] if c not in ids]
for r in RECIPES:
    rc=load(r); mats={s['material'] for s in rc['steps'] if 'material' in s}
    bad+=[f'{r}: unknown material {m}' for m in mats if m not in t['ramps']]
m=load('examples/clearing.map.json')
bad+=['map row size'] if len(m['terrain']['rows'])!=m['size'][1] or any(len(x)!=m['size'][0] for x in m['terrain']['rows']) else []
bad+=['map legend'] if {c for r in m['terrain']['rows'] for c in r}-set(m['terrain']['legend']) else []
mo=load('examples/field_walk.motion.json'); parts={p['name'] for p in load('examples/humanoid.rig.json')['parts']}
bad+=[f'motion part {p}' for frames in mo['facings'].values() for f in frames for p in f['parts'] if p not in parts]
b=load('reference/bodies/base_bodies.json')
for sex,faces in b['bodies'].items():
    for f,v in faces.items():
        for key in ('pixels','parts'):
            if len(v[key])!=32 or any(len(r)!=16 for r in v[key]): bad.append(f'body {sex} {f} {key} size')
u=load('reference/portraits/base_busts.json')
for sex,v in u['busts'].items():
    for n,g in [('body',v['body'])]+list(v['expression'].items()):
        if len(g)!=96 or any(len(r)!=96 for r in g) or {c for r in g for c in r}-set(u['palette'])-{'.'}: bad.append(f'bust {sex} {n}')
    if list(v['expression'])!=u['expressions']: bad.append(f'bust {sex} expression order')
themes=sorted((R/'themes').glob('*.theme.json'))
for f in themes:
    check('theme',f'themes/{f.name}'); th=load(f'themes/{f.name}'); have={c['id'] for c in th['colors']}
    bad+=[f'{f.name} ramp {n}: unknown {c}' for n,r in th['ramps'].items() for c in r if c not in have]
    bad+=[f'{f.name}: no ramp {n}' for n in load('examples/forest-test.theme.json')['ramps'] if n!='feature' and n not in th['ramps']]
    bad+=[f'{f.name}: no ramp {n}' for n in ('wood','metal','hair') if n not in th['ramps']]
bad+=[] if len(themes)==9 else ['expected 9 themes']
print('\n'.join(bad) if bad else f'OK: {len(PAIRS)+len(RECIPES)} files, {len(themes)} themes and cross-references pass')
sys.exit(1 if bad else 0)
