# Sounds

Schema: schemas/sound.schema.json. A sound is a declarative list of steps on audio buses, with a seed and parameters. It is rendered by ordinary code, the same way every time, and saved as `sounds/<id>.sound.json`. Nothing in a sound is code and no samples or audio models are used.

## Claude cannot listen
Claude reads measures, problems and pictures; the user listens. After rendering, Claude calls `play_sound` (plays in the open app) and asks the user to judge by ear. Do not claim a sound "sounds right" from numbers alone.

Typical flow for "make a looping birdsong": `list_sound_recipes`, then `save_sound` with `from: "birdsong"` and the parameters wanted (or `render_sound` first to try them), look at the problems and spectrogram, adjust with `set_sound_parameters`, `play_sound`, then `publish`.

## Rules
- Times are seconds, frequencies Hz, levels dB (`db`) or linear (`gain`).
- A step either adds audio to a bus (a source, at `at` for `dur` seconds, into `into`, default `main`) or processes a bus (`on`, default `main`).
- `{"rand":[min,max]}` may replace any number. It is drawn from the step's own random stream: sound seed, step index, variant number.
- `"$name"` takes a value from `params`.
- `scatter` and `call` play another sound (starter library or project) as a sub-sound. Up to four levels deep; a sound cannot call itself.
- Output kinds: `sfx` (one sound), `sfx_variants` (`count` takes, each with its own random stream), `loop` and `ambience` (fixed `duration`, loop `wrap` by default).
- In a wrapping loop, events and effects continue round the end, so the join is continuous. `crossfade` fades the tail into the head instead.
- Stored hand adjustments (`overrides`: `gainDb`, `trimStartMs`, `trimEndMs`) are applied after rendering, so regenerating never loses them.
- `engine` is the DSP version. A sound written for another engine version is refused rather than rendered differently.

## Project sound style
`project.json` `sound`: `profile` (free 44.1 kHz, snes 32 kHz, megadrive 22.05 kHz with 12-bit steps), `brightness` (-1 to 1), `grit` (0 to 1, bit-crush), `room` (0 to 1, scales every reverb; 0.5 leaves recipes as written).

## Operations
| Group | Ops (main arguments) |
| --- | --- |
| Sources | osc(wave,freq,pw,detune), noise(color), fm(freq,ratio,index), additive(partials or harmonics,rolloff), pluck(freq,decay,damping), modal(material or modes,freq,decay,detune), impact(material,freq,hardness,decay,click,body,spread), creak(freq,tone,q,roughness,grit) |
| Every source | at, dur, gain/db, env {attack,decay,sustain,release,curve} or breakpoints, filter {type,freq,q,gainDb}, vibrato {rate,depth}, into |
| Structure | scatter(sound,count,from,to,pitch,levels,params,density,jitter), call(sound,at,params,pitch), mix(from,into,gain) |
| Filters | lowpass, highpass, bandpass, notch, peak, lowshelf, highshelf (freq, q, gainDb); freq may sweep |
| Effects | delay(time,feedback,mix,tone), reverb(room,damp,mix,predelay), distort(drive,mix), bitcrush(bits,rateDiv), tremolo(rate,depth), compress, limit |
| Finishing | gain, swell(level curve), fade(in,out), normalize(peak), dc_remove, reverse |

Materials for `modal`: stone, wood, metal, glass, bone, ceramic, dirt, flesh, cloth. A frequency may be a number, a sweep `{"from":220,"to":80,"curve":"exp"}`, `{"rand":[a,b]}` or breakpoints `[[seconds,hz],...]`.

`list_sound_ops` returns every op with its arguments and an example step.

## Making a sound that sounds like the thing
The first starter library was built from pure sine partials and pitch sweeps, and by ear it read as pipes being hit, glasses being tapped, drums, and synthesizer sweeps instead of rock, wood, footsteps and hinges. Pure tones that ring for 50 ms or more are what a pipe, a bell or a glass sound like. Everyday objects do not do that. Build sounds from how the real event works:

- **Knocks, hits, steps, chops, rock** are a noise burst (the contact) that excites resonances which die in 2 to 25 ms. Use `impact` (material, `freq` the lowest resonance, `hardness`, `click`), not `osc` sweeps and not `modal`. Put a second quiet `impact` of `dirt` at 120 to 250 Hz underneath for weight. Use `body` sparingly: it is a thump, and a loud body makes a drum.
- **Pitch by size.** Rock 900 to 2000 Hz (a small chip 1500 to 4000), wood 300 to 700, dirt and flesh 150 to 400. Metal 400 to 1500 rings for a quarter second and is the only common material that should. A hit that sounds like a drum is too low and too long; one that sounds like a pipe has one steady pitch.
- **Debris is part of the sound.** A rock hit, a rock break and an axe chop each need 5 to 40 small chips scattered over the first 0.2 to 0.9 s (`scatter` of `rock_chip`, `rock_clunk` or `wood_chip`, `density: "falling"`, different pitch each).
- **Friction (doors, chests, hinges, ropes)** is `creak`: stick-slip pulses at an uneven rate, rung through a resonance. It is not a rising sweep of a saw wave, which sounds electronic. Keep `roughness` 0.5 to 0.8 and vary `freq` over time; add a quiet higher `creak` for the squeal, a latch click first and a wood thunk at the end.
- **Water drops** are a short sine that rises quickly in pitch (a bubble, 30 to 40 ms) with a tiny noise splash, not a ring. A long pure ring after it is what makes a glass.
- **Two or three layers beat one.** Real events are a click, a body and a tail. Give the layers slightly different times and levels, and let `{"rand":...}` vary the resonances so repeats differ.
- **Vary takes.** Use `sfx_variants` with 3 or 4 takes and `pitchJitter` 1 to 1.5 for anything the player triggers often.

`check_sound` reports `tonalityPct` (how much of the energy is one steady pitch). Knocks, steps and scrapes read 5 to 40. Over 60 for an `sfx` of 0.12 s or longer is reported as `too_tonal`, which almost always means a pipe, bell or glass. Set `"tonal": true` on sounds that really are a pitched note (a chime, a bird, a bubble) to silence it. The number cannot say a sound is good, only that this common mistake is absent: still play it and ask the user.

When the user says what it sounds like ("like a pipe", "like a drum", "like glass"), treat it as a diagnosis of the recipe: pipe means one steady pitch, drum means a low thump with a long tail, glass means a pure ring, sweep means a pitch glide where there should be noise or uneven pulses. Change one thing, replay and ask again.

## Example: mining rock
```json
{
 "format": "sound/1", "id": "mine_rock", "seed": 11, "category": "sfx",
 "params": {"material": {"type": "enum", "default": "stone", "values": ["stone", "wood", "metal"]}},
 "output": {"kind": "sfx_variants", "count": 4, "duration": 1.0},
 "steps": [
  {"op": "noise", "dur": 0.005, "env": {"attack": 0, "decay": 0.004}, "filter": {"type": "bandpass", "freq": 2600, "q": 0.9}, "gain": 0.3},
  {"op": "impact", "material": "$material", "freq": {"rand": [950, 1500]}, "hardness": 0.7, "click": 0.35, "gain": 0.9},
  {"op": "impact", "material": "dirt", "freq": {"rand": [170, 260]}, "hardness": 0.35, "click": 0.1, "gain": 0.6},
  {"op": "scatter", "sound": "rock_chip", "count": 9, "from": 0.03, "to": 0.3, "density": "falling", "levels": [-20, -9], "pitch": [-4, 5]},
  {"op": "highpass", "freq": 70},
  {"op": "normalize", "peak": -4}
 ]
}
```
The crack, the struck resonances, a dull thud under them and falling chips: four layers, all noise-driven, none a held pitch.

## Checks
`check_sound` reports: silent, clipping, dc_offset, too_short, too_loud, too_quiet (per category), loop_seam, loop_short, abrupt_end, too_long, and too_tonal (an `sfx` of 0.12 s or more that is mostly one steady pitch: see above; `tonal: true` turns it off). `tonalityPct` is among the measures.

## Publishing
Each sound is written to `audio/` in the pack as a WAV (mono, 16-bit) and an OGG Vorbis file, one pair per variant (`<id>_1`, `<id>_2`...). `pack.json` lists them under `sound` with `loop`, `variants`, `category`, `volume`, `pitchJitter`, `durationMs` and `sampleRate`. `audio.ts` in the pack plays them: `playSound(scene, loaded, id)` and `loopSound(scene, loaded, id)`. Gridsmith stores and renders sounds; the game decides when to play them.
