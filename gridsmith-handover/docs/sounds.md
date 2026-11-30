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
| Sources | osc(wave,freq,pw,detune), noise(color), fm(freq,ratio,index), additive(partials or harmonics,rolloff), pluck(freq,decay,damping), modal(material or modes,freq,decay,detune) |
| Every source | at, dur, gain/db, env {attack,decay,sustain,release,curve} or breakpoints, filter {type,freq,q,gainDb}, vibrato {rate,depth}, into |
| Structure | scatter(sound,count,from,to,pitch,levels,params,density,jitter), call(sound,at,params,pitch), mix(from,into,gain) |
| Filters | lowpass, highpass, bandpass, notch, peak, lowshelf, highshelf (freq, q, gainDb); freq may sweep |
| Effects | delay(time,feedback,mix,tone), reverb(room,damp,mix,predelay), distort(drive,mix), bitcrush(bits,rateDiv), tremolo(rate,depth), compress, limit |
| Finishing | gain, swell(level curve), fade(in,out), normalize(peak), dc_remove, reverse |

Materials for `modal`: stone, wood, metal, glass, bone, ceramic, dirt, flesh, cloth. A frequency may be a number, a sweep `{"from":220,"to":80,"curve":"exp"}`, `{"rand":[a,b]}` or breakpoints `[[seconds,hz],...]`.

`list_sound_ops` returns every op with its arguments and an example step.

## Example: mining rock
```json
{
 "format": "sound/1", "id": "mine_rock", "seed": 11, "category": "sfx",
 "params": {"material": {"type": "enum", "default": "stone", "values": ["stone", "wood", "metal"]}},
 "output": {"kind": "sfx_variants", "count": 4, "duration": 1.2},
 "steps": [
  {"op": "noise", "dur": 0.006, "env": {"attack": 0, "decay": 0.004}, "filter": {"type": "bandpass", "freq": 3200, "q": 1.1}},
  {"op": "osc", "wave": "triangle", "freq": {"from": 220, "to": 80, "curve": "exp"}, "dur": 0.1, "env": {"decay": 0.09, "sustain": 0}, "gain": 0.7},
  {"op": "modal", "material": "$material", "freq": {"rand": [360, 460]}, "gain": 0.55},
  {"op": "scatter", "sound": "rock_chip", "count": 10, "from": 0.03, "to": 0.3, "density": "falling", "levels": [-18, -8], "pitch": [-4, 6]},
  {"op": "normalize", "peak": -4}
 ]
}
```

## Checks
`check_sound` reports: silent, clipping, dc_offset, too_short, too_loud, too_quiet (per category), loop_seam, loop_short, abrupt_end, too_long.

## Publishing
Each sound is written to `audio/` in the pack as a WAV (mono, 16-bit) and an OGG Vorbis file, one pair per variant (`<id>_1`, `<id>_2`...). `pack.json` lists them under `sound` with `loop`, `variants`, `category`, `volume`, `pitchJitter`, `durationMs` and `sampleRate`. `audio.ts` in the pack plays them: `playSound(scene, loaded, id)` and `loopSound(scene, loaded, id)`. Gridsmith stores and renders sounds; the game decides when to play them.
