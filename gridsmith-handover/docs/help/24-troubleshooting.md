# Troubleshooting

## Files and projects
- **A file is read-only or locked:** only one Gridsmith (or the connector) can write a project at a time. Close the other window, or let Claude use the open one.
- **The app closed unexpectedly:** reopen the project; Gridsmith offers to recover the autosaved work. It never applies it silently.
- **A newer file is refused:** the project was saved by a newer Gridsmith. Update the app. The file is not damaged.

## Claude
- **Claude cannot find or open the project:** ask it to call `get_state`. See [Connect Claude](connect-claude).
- **Claude says a path is not approved:** approve the folder in Claude > Approve a folder for Claude...
- **Claude's edits are refused (`paused_by_user`):** you paused them. Claude > Pause Claude's edits again to resume.
- **Claude drew something poor:** say what is wrong in plain words, or undo (Ctrl+Z) and ask again. For better first results, add the [agent skills](skills).
- **A tool call fails:** the message names the field and the allowed values. Claude normally corrects it; if it keeps failing, ask it to read the error back to you.

## Art
- **Colours look wrong after changing the theme:** use Edit > Undo, or restore the checkpoint Gridsmith made before the change. See [Themes](themes).
- **A converted picture looks muddy:** the source is too busy for the size. See [Converting pictures](convert): remove the background, fit the grid, raise contrast, or redraw by hand.
- **Pieces look wrong on a new body:** refit them (Claude: `fit_piece`) and check the character (`check_character`). See [Bodies and pieces](bodies-and-pieces).
- **Skin shows through clothing, or a piece leaves the frame:** the character check names it. Fix the piece's art or anchor.
- **A rename or delete is refused:** something still uses the asset; the message says what. See [The Gridsmith window](window).
- **Tiles show seams on a map:** run the tileset check; make ground tiles low contrast and tileable. See [Tilesets](tilesets).
- **A hardware export says too many colours:** quantize the picture to 15 colours first, and run the profile check. See [Themes](themes).

## Maps and links
- **A map check reports a broken exit:** the exit's destination map or marker does not exist. See [Linking maps](world).
- **The Walk test does not stop at a tree:** the object may be set to walk-through. Click it and check **Does it block walking?** See [Maps](maps).

## Sound
- **No sound plays:** Play works in the open app. If nothing plays, check your system volume and output device. In your game, browsers play audio only after a click or key press.
- **A sound sounds like a pipe, a drum or a synth:** tell Claude what you hear. See [Sounds](sounds).

## Game
- **Published files did not change:** ask Claude for `pack_status`. Only changed files are rewritten, and only files listed in the pack are touched. See [Exporting and publishing](export).
- **Characters flip or look lit wrongly in the game:** use the pack's loader; facings are baked, so the game must not flip or relight sprites.

## Still stuck
Search the help (type in the box at the top of this window). If it is a bug, the app writes a crash log: the status line shows its path when something goes wrong.
