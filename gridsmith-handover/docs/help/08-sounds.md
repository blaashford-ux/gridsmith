# Sounds

Gridsmith makes sound effects and ambient loops from recipes, the same way it makes pictures. Nothing is recorded: the app renders each sound from a short description, the same way every time.

## Ask Claude
Try: "Create a looping birdsong for the forest", "Make a sound for mining rock", "Give me four takes of a footstep on wood". Claude picks a starter sound, sets its parameters, checks it and shows you a picture of it (waveform and spectrogram). Claude cannot hear, so **you** judge by ear: Claude asks the app to play it, or you open it yourself.

## The Sound window
Open a sound from the Sounds folder in the browser (the starter sounds are under built-in and are read-only).
- **Play** plays it. **Play loop** repeats a loop. **Stop** stops.
- The sliders are the sound's own parameters (how many bird calls, how much debris, which material is struck). The picture and numbers update as you move them.
- **New roll** picks another seed: the same sound with different random details. **Take** chooses between the takes of a sound that has several.
- **Copy into project** keeps a changed starter sound as your own; **Save** stores changes to your own sounds.
- The numbers under the picture are for Claude too: level, brightness, how many hits, and for loops how smooth the join is. Orange lines are problems (too quiet, clipping, a click where a loop joins).

## Style
The project sound style sets the profile (modern 44.1 kHz, SNES 32 kHz, Mega Drive 22 kHz with coarser steps), brightness, grit and room. Ask Claude, for example: "Make the sounds sound like a Mega Drive game".

## In the game
Publish writes each sound as WAV and OGG into the pack. In Phaser: `playSound(this, loaded, 'mine_rock')` plays a random take with a little pitch change; `loopSound(this, loaded, 'forest_birds')` starts a loop. Browsers only play sound after the first click or key press.
