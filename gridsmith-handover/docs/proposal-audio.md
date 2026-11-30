# Proposal: procedural audio (phase 12)

Status: built (phase 12), apart from the items listed under Build status in phases.md. The decisions below were settled before building. sounds.md and design-spec.md are now the authority. Nothing here is built. If it is approved, fold it into design-spec.md, mcp-tools.md, file-formats.md, export-pack.md and phases.md, add schemas/sound.schema.json, and delete or archive this file.

## Goal
Add a **Sound** asset built the way graphics are: a declarative recipe, rendered deterministically by ordinary code, driven over MCP so Claude can be asked for "a looping birdsong" or "a sound for mining rock". No samples, no audio-generation models, no code in data.

## How it maps onto graphics
| Graphics | Audio |
| --- | --- |
| Recipe (`recipe/1`): ops on a canvas, seed, params | Sound recipe (`sound/1`): ops on an audio buffer, seed, params |
| Theme ramps (`stone`, `foliage`) | **Sound kit**: named materials (`stone`, `wood`, `metal`, `water`, `air`) that set resonances and noise colour |
| Style sheet (light, outline) | Sound style: brightness, grit/bit-crush, room size, sample rate |
| `run_recipe` with N seeds | `render_sound` with N seeds, e.g. 4 different pickaxe hits |
| `render_preview`, `check_animation` | Waveform and spectrogram PNGs plus measured checks |
| Hand edits survive regeneration | Trim, gain and loop points are overrides above the recipe |
| `pack.json` entry | `type: "sound"` with loop points, variants, category, volume |

Existing rules still hold: one command bus (undo, validation, events), Core has no UI or MCP dependency, PCG32 is the only random source, DSP is written in the repo from published methods (no GPL or AGPL code), files are versioned by `format`.

## The sound recipe
Same JSON shape as graphics recipes: `format`, `id`, `seed`, `params` (with min, max, default), `output`, `steps`. `"$name"` takes a param; `id`, `mask`-style routing and `into` name buses. Randomness comes from recipe seed + step index + variant number.

| Group | Ops (main arguments) |
| --- | --- |
| Sources | osc(wave,freq), noise(white/pink/brown), fm(carrier,mod,index), additive(partials), pluck (Karplus-Strong), modal(material,freq,decay) |
| Envelopes, modulation | adsr, curve(points), pitch_env, lfo(target,rate,depth), sample_hold |
| Filters | lowpass, highpass, bandpass, notch, peak, shelf (cutoff, q), filter_env, formant |
| Effects | delay, reverb (Schroeder-style), chorus, bitcrush, distort, ringmod, compress, limit |
| Structure | layer, sequence(events), scatter(count/density, time range, pitch/pan/gain ranges), call(recipe,params,at), mix(gain,pan) |
| Finishing | normalize, fade, dc_remove, trim, loop(mode,crossfadeMs) |

Output kinds: `sfx`, `sfx_variants`, `loop`, `ambience` (bed plus scattered events).

**Seamless loops:** events in a `loop` or `ambience` recipe render into a circular buffer, so tails wrap to the start. The seam is continuous by construction; crossfade is the fallback for recipes that cannot wrap.

### Example: looping birdsong (sketch)
- `ambience`, 12 s. Bed: pink noise, low-passed around 1.2 kHz, very quiet, slow LFO on level.
- `scatter` of a `chirp` sub-recipe, 6 to 14 events, random start times, pan and gain.
- `chirp`: sine or FM voice whose pitch follows a `curve` over 2 to 5 syllables (rising, falling or trilled), with per-event pitch range and syllable count drawn from seeded params.
- `reverb` (small, bright), then `loop` mode `wrap`.

### Example: mining rock (sketch)
`sfx_variants`, count 4, about 0.4 s:
1. Transient: noise burst, band-pass 2 to 5 kHz, 3 to 5 ms decay.
2. Body: triangle with pitch envelope 220 to 80 Hz over 90 ms.
3. Resonance: `modal` bank for material `stone` (inharmonic ratios, short decays).
4. Debris: `scatter` of 8 to 14 filtered-noise grains over about 250 ms, density falling.

Seeded jitter on pitch, grain timing and level makes the variants differ while staying in range.

## Hearing it: Claude cannot listen
Claude gets readable evidence, the way `check_animation` reports numbers:
- `preview_sound`: waveform and log-frequency spectrogram as PNG (own FFT), optional time and frequency labels, zoom range.
- `analyze_sound`: duration, peak, RMS and loudness, crest factor, spectral centroid over time, onset list, band energies, loop-seam discontinuity.
- `check_sound`: clipping, DC offset, loop click, truncated tail, silence, loudness outside the category's range, over-long file. Each problem has the sound id, check name and detail.
- `compare_sounds`: A/B with the same measures and their differences.

The user's ear is the final judge. The app has Play and Loop, and Claude must say "check this by ear" instead of claiming a sound is right. This is the audio form of the rule that anything judged by eye is rendered and shown, not assumed.

Quality relies on a tuned starter library and on Claude adjusting parameters, not on writing recipes from scratch. Synthesised audio suits the 16-bit look but will not match recorded foley; say so in the help.

## MCP tools
| Tool | Arguments | Returns |
| --- | --- | --- |
| list_sound_ops | group? | ops with argument records and examples |
| list_sound_recipes | query? | library and project recipes with their params |
| save_sound | recipe, overwrite? | trial-rendered; errors name step and field |
| render_sound | id or recipe, seed?, params?, count?, into? | sound ids, analysis, waveform and spectrogram images |
| set_sound_parameters | id, params, seed? | re-render summary |
| set_sound_style | brightness?, grit?, room?, sampleRate? | applies to the project; preview |
| set_sound_loop | id, mode (none/wrap/crossfade), start?, end?, crossfadeMs? | seam measure |
| preview_sound | id, view (wave/spectrogram/both), range? | PNG |
| analyze_sound | id | measures above |
| check_sound | ids? | problems |
| compare_sounds | a, b | side-by-side, measures |

Publishing reuses `publish` and `export_pack`. Resource: `gridsmith://sound-format`. Conventions from mcp-tools.md apply: snake_case, `changed` and `warnings`, one undo step, tool descriptions with an example.

Typical flow for "create a looping birdsong": `list_sound_recipes`, `render_sound` with the `birdsong` recipe and params, `preview_sound` and `check_sound`, adjust params, `save_sound`.

## Starter library
Birdsong, wind, rain, stream, fire crackle, cave drip, forest bed. Footsteps by surface. Pickaxe on rock, ore and wood, chop, break. Door, chest, potion, coin, sword swing, hit, magic cast. UI click, confirm, error.

## Files and format
- `sounds/<id>.sound.json` (schema: sound). Only recipe, seed, params and overrides are stored; the render is deterministic and cached under `.gridsmith/`.
- `sound/1` carries an engine version so an upgrade cannot silently change an existing sound; changing DSP means a new engine version.
- Project gains `Sounds`; the asset browser gains a Sound kind and a New entry.
- Sound kit lives in the project beside the theme (`sounds/kit.json`), with built-in defaults.

## Export and game side
- `assets/audio/<id>.wav` (PCM16, mono by default) or `.ogg` if an encoder is adopted; variants as `<id>_1`, `<id>_2`.
- `pack.json` asset: `type: "sound"`, files, `loop`, `loopStart`, `loopEnd`, `variants[]`, `category` (sfx, ambience, ui), `volume`, `pitchJitter`.
- Loader: `playSound(scene, id)` picks a variant and applies pitch jitter; `loopSound(scene, id)` starts a loop. Each call is checked against the Phaser 4.2 sound documentation, not Phaser 3 habits. Optional audio sprite output.
- pack/1 additions are additive. Update schemas/pack.schema.json and README generation in the same commit.
- Existing rules apply: only files in the pack manifest are touched, overwriting needs `overwrite: true`.

## App
Sound window: waveform and spectrogram, Play, Stop, Loop, sliders built from recipe params, seed dice, variants list, recipe JSON editor. Playback starts with `System.Media.SoundPlayer` (no dependency; play, stop, loop). NAudio (MIT) is the upgrade if scrubbing is wanted. Same commands as MCP.

## Build order
1. **Spec:** update the documents and schema, get approval.
2. **Core:** model, engine, DSP, WAV writer, commands, project folder. *Test:* same seed gives byte-identical PCM16, a different seed differs; golden hashes for the sample recipes; file round trip.
3. **Analysis, images, tools, library:** *Test:* end-to-end MCP tests; birdsong loop seam under a set threshold; mining-rock variants differ but stay in range; each check fires on a deliberately bad sound.
4. **Export, loader, Phaser page:** *Test:* a sample pack plays, varies and loops in the browser.
5. **App window and playback.**
6. **Tuning by ear with the user.** This step decides whether the library sounds good.

**Done when:** from a clean project, Claude can be asked for a looping birdsong and a mining-rock sound, returns analysed results, the user approves them by ear, and both play correctly in the Phaser test page.

**Watch:** Gridsmith stores, renders and checks sounds; it does not decide when the game plays them.

## Decisions (settled)
1. **Scope:** SFX, ambience loops and short pattern stingers in v1. Tracker-style music is left for later.
2. **Format:** 44.1 kHz mono PCM16 by default. Optional retro profiles (SNES 32 kHz, Mega Drive) add rate reduction and bit-crush. Stereo only for ambience.
3. **OGG:** ship WAV and add an OGG encoder dependency, so export offers both. Candidate: OggVorbisEncoder (managed, MIT). Before pinning in Directory.Packages.props, check its licence, current version and maintenance, and record it in THIRD-PARTY-NOTICES.md. If it fails that check, v1 ships WAV only and OGG waits.
4. **Playback:** `System.Media.SoundPlayer` (play, stop, loop). No audio dependency in the app. NAudio stays a later option.
5. **Determinism:** one in-repo `Sin` (table plus linear interpolation, or a fixed polynomial) used by every oscillator, filter coefficient and LFO, with no `Math.Sin`, `Math.Exp` or `Math.Pow` in the sample path. Phase accumulators and filter state use `double` with a fixed operation order, and output is rounded once to PCM16. Only one CPU is targeted today, but this costs little and keeps golden hashes stable.
6. **Sequencing:** phase 11 (world links) lands first. Phase 12 starts only after it is committed and its tests pass.

## Risks
- Claude judging sound through spectrograms is weaker than judging images. Mitigation: tuned library, measured checks, user listening loop.
- Procedural sound can be thin or harsh. Mitigation: layered recipes (transient, body, resonance, debris), reverb and filtering in the library, tuning phase.
- Loop seams and clipping are easy to get wrong. Mitigation: wrap-by-construction loops and `check_sound` in the acceptance tests.
