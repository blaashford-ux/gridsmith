# Files and projects

A project is a folder of plain files. There is no database and nothing hidden, so you can keep it in git, back it up, and read it.

## Where things live
```text
MyProject/
  project.json            the project: name, theme, profile, sizes, game folder
  theme.json              the colour theme
  sources/                imported pictures, never changed
  sprites/ tiles/ portraits/ canvases/ objects/   pictures, one folder per kind
  tilesets/               tilesets and their tile art
  recipes/  blueprints/   recipes and set checklists
  sounds/                 sound recipes (the audio is rendered, never stored)
  rigs/ bodies/ pieces/ characters/ motion/       characters and their parts
  maps/  backgrounds/     maps and battle scenes
  characters.json         random character rules and swatches
  publish.json            what has been published, and tile slot numbers
  .gridsmith/             lock file, autosave, history, thumbnails (leave out of git)
```
The folders match the asset browser. Every file is text (JSON) or an indexed PNG, written all at once so a crash cannot leave half a file, and with stable key order so git diffs stay small.

## Your projects folder
All projects live under one folder (File > Set projects folder). The app and Claude both only work inside the open project and folders you approve. Nothing is sent anywhere.

## Same input, same pixels
Gridsmith is deterministic: the same recipe, seed and settings give identical pixels on any machine, and a random character from a seed looks the same in the app and in your game. That is why recipes and sounds are stored as short descriptions plus a seed.

## Hand edits survive
When Gridsmith regenerates something (a set, an animation, a character's facings), your hand fixes are kept: pixel fixes in a conversion, touch-ups on an `overrides` layer, adjusted poses, sound trims.

## Backups and sharing
- Copy the folder, or put it in git (ignore `.gridsmith/`).
- **Export pack** (through Claude) zips the published game files and, if you ask, the editable sources, so you can move a whole set to another machine. **Import pack** shows what is new, changed or in conflict, and you choose per asset. See [Exporting and publishing](export).
- Files carry a `format` version. A newer file than the app understands is refused with a clear message instead of being damaged; older files are migrated when you save.

## Licence
Gridsmith is free (0BSD) and what you make is yours to use, including commercially. Third-party credits are in Help > About Gridsmith and notices.

## See also
[The Gridsmith window](window), [Troubleshooting](troubleshooting).
