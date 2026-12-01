# The Gridsmith window

## Layout
- **Menu bar:** File, New, Edit, Image, View, Claude, Help. File has **Publish to the game...** ([Exporting and publishing](export)); View has **World map** ([Linking maps](world)).
- **Asset browser (left):** everything in the project, in folders by kind: Sprites, Tiles, Portraits, Canvases, Objects, Rigs, Bodies, Pieces, Characters, Animations, Character portraits, Tilesets, Maps, Backgrounds, Recipes, Sounds, and imported Sources. Ctrl+B shows or hides it.
- **Editor (right):** the editor for the selected asset, with its name and a **? Help for this editor** button along the top.
- **Status line (bottom):** what just happened, and errors in plain words.

## The asset browser
- **Click** an asset to open it. Opening another one saves the first. Closing the app saves too.
- **Filter by name** at the top narrows the list as you type.
- **Click an asset** to see details below the list: its type and file, what uses it (maps that use a tileset, characters that wear a piece), and whether it is published to the game.
- **Ctrl+click** and **Shift+click** select several assets. You can delete several at once, or add several to a tileset.
- **Rename** (F2, or the Rename button) renames an asset and updates everything that refers to it. This works for characters, pieces and your own bodies as well as pictures, tilesets, maps and the rest. The built-in bodies and rigs cannot be renamed. If the asset is already published to your game, Gridsmith warns you that game code using the old name will break.
- **Delete** (Delete key, or the button) removes an asset. It is refused, with the reason, while something still uses it. Undo with Ctrl+Z.
- **Add to Tileset** copies a tile or an object picture into a tileset. See [Tilesets](tilesets).

## The New menu
Every kind of asset has an entry: Sprite, Tile, Portrait, Canvas, Object, Rig, Body, Piece, Character, Animation, Character portrait, Tileset, Map, Background, Recipe, Sound, and Source image (import a picture). Choosing one makes a blank asset with a fresh name (sprite_1, sprite_2...) and opens its editor. Some offer starting points, such as a starter piece or a built-in sound.

## Choosing things
Whenever you choose something (a colour theme, a tileset, a piece, a body, a sampling method), a window opens with a search box, the list of choices and a **preview** of the highlighted one. Type to filter, press Enter or double-click to choose. Where you can choose several, the same window lets you tick as many as you like.

## Saving, undo and recovery
- **Ctrl+S** saves. Gridsmith also saves when you switch assets and when you close.
- **Ctrl+Z / Ctrl+Y** undo and redo. This covers everything, including what Claude did. One command is one step: a whole recipe run, a generated tileset, or a paint stroke is a single undo.
- **Autosave and recovery:** if the app closed unexpectedly, it offers to recover your unsaved work when you reopen the project. It never applies it silently.
- **Checkpoints:** Claude makes a named restore point before risky changes (a new theme, a generated set). See [Working with Claude](using-claude).

## The Image menu
- **Import image into the open asset** attaches a picture as a conversion layer.
- **Open convert workspace** opens the Convert window for the current picture. See [Converting pictures](convert).

## The Claude menu
Pause Claude's edits, the Activity log, Approve a folder for Claude, Save Claude connector (.mcpb), and Save agent skills (.zip). See [Connect Claude](connect-claude) and [Agent skills](skills).

## Help
F1 opens the help at the page for what you are editing. The help window is separate: leave it open beside your work. It has a search box, a Back button, and links between pages. See [Getting started](getting-started) for the full list of pages.

## Keyboard shortcuts
Every shortcut can be changed. See [Keyboard shortcuts](shortcuts).

## See also
[Files and projects](files), [Themes, profiles and palettes](themes), [Troubleshooting](troubleshooting).
