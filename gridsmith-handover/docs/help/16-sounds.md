# Sounds

Gridsmith makes sound effects and ambient loops from **recipes**, the same way it makes pictures. Nothing is recorded and no audio model is used: the app renders each sound from a short description, **the same way every time**. A sound is saved as a small text file, and the audio is rendered when you play or publish it.

## Ask Claude
Try: "Create a looping birdsong for the forest", "Make a sound for mining rock", "Give me four takes of a footstep on wood", "Make the sounds sound like a Mega Drive game". Claude picks a starter sound, sets its parameters, checks it and shows you a picture of it (waveform and spectrogram).

**Claude cannot hear.** It reads measures and pictures; **you** judge by ear. Claude asks the app to play the sound, or you open it yourself, and you tell it what you hear ("it sounds like a pipe", "too clicky"). Such words are useful: they tell Claude which part of the recipe to change.

## The Sound window
Open a sound from the Sounds folder in the browser. The starter sounds are listed as built-in and are read-only.
- **▶ Play** plays it. **⟲ Play loop** repeats a loop. **■ Stop** stops. Browsers and games start audio only after the first click or key press.
- The **sliders** are the sound's own parameters: how many bird calls, how much debris, which material is struck. The picture and numbers update as you move them.
- **🎲 New roll** picks another seed: the same sound with different random details. **Take** chooses between the takes of a sound that has several.
- **Copy into project** keeps a changed starter sound as your own. **Save** stores changes to your own sounds. **Apply JSON** applies edits made directly to the recipe text.
- The **numbers** under the picture (level, brightness, how many hits, and for loops how smooth the join is) are for Claude too. **Orange lines** are problems: too quiet, clipping, a click where a loop joins.

## Style
The project sound style sets the **profile** (modern 44.1 kHz, SNES 32 kHz, Mega Drive 22 kHz with coarser steps), **brightness**, **grit** (bit-crushing) and **room** (how much reverb; the middle leaves recipes as written). Set it once at the start so all sounds belong together.

## Loops and ambience
A loop joins its end to its start. **Wrap** (the default) lets events and effects continue round the end, so the join is continuous. **Crossfade** fades the tail into the head. Ambience is layered: a steady bed (wind), sparse events (birds), rare events (a creak).

## Making a sound that sounds like the thing
Everyday objects do not ring like pipes, bells and glass. Sounds are built from how the real event works: a short noise burst (the contact) that sets off resonances which die in a few milliseconds, with small debris chips falling afterwards; friction (doors, hinges) as uneven stick-slip pulses; water drops as a short rising bubble. If you hear a pipe, drum, glass or synth sweep, tell Claude: that is a diagnosis of the recipe.

## In the game
Publishing writes each sound as WAV and OGG into the pack, one pair per take. In Phaser: `playSound(this, loaded, 'mine_rock')` plays a random take with a little pitch change, and `loopSound(this, loaded, 'forest_birds')` starts a loop. See [Exporting and publishing](export).

## With Claude
- "Create a looping birdsong for the forest."
- "Make a mining sound with four takes. Try metal as the struck material."
- "That sounds like a drum: make it higher and shorter."
- "Make the loop join smoother."
- "Set the project sound style to SNES with a little grit."

Tools: `list_sound_recipes`, `list_sound_ops`, `save_sound`, `render_sound`, `set_sound_parameters`, `set_sound_style`, `set_sound_loop`, `preview_sound`, `analyze_sound`, `check_sound`, `compare_sounds`, `play_sound`. The sound format is available to Claude as the resource `gridsmith://sound-format`. See the [tool reference](tool-reference).

## See also
[Exporting and publishing](export), [Working with Claude](using-claude).
