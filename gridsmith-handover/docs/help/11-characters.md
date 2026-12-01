# Characters

A character is **a body, plus the pieces it wears, plus colour swatches**. You do not draw eight directions by hand: you draw (or choose) a body and pieces such as hair, a tunic and a sword once, and Gridsmith turns them to every facing, animates them, and gives you a matching portrait.

- **Bodies:** two base bodies (male, female) are built in. Create your own from a copy, or import an 80x32 art PNG plus a part map. See [Bodies and pieces](bodies-and-pieces).
- **Pieces:** hair, clothing and held tools are attachment pieces drawn once and fitted to the bodies. Starter pieces: short hair, tunic, trousers, sword, axe, pickaxe, watering can.
- **Eight facings:** drawn facings are south, south-east, east, north-east and north. With **Has weapon** off, the left side is the mirrored, re-shaded right side. With it on, all eight are built, so a weapon stays in the same hand. Turn it on for anything one-sided: a sword, an eyepatch.
- **Frame:** a 16x32 body inside a 48x48 frame, anchored at the bottom centre between the feet.
- **Animation:** see [Animation](animation). **Portraits:** see [Portraits](portraits).
- **Random characters:** set rules, and the same seed gives the same character in Gridsmith and in your game.

Kinds of character: **player** (130 animation frames), **woman** and **townsfolk** (64), **mob** (49).

## The Character window
Open a character from the browser, or make one with New > Character (you choose its id, body and kind).
- **Kind** and **Body**: pick from lists with previews. Changing the body rebuilds the character on it.
- **Pieces worn:** tick the pieces (hair, torso, legs, feet, head, face, back, hands). A character can wear several. Choosing a piece shows its preview.
- **Has weapon:** off or on, as above.
- **Swatches:** swap a colour family for this character only, for example hair to `bark` (brown), cloth to `red`. To change what a family looks like for everyone, edit the theme instead ([Themes](themes)).
- **Eight facings preview** shows the character turning. Hand edits on the `overrides` layer survive a rebuild.
- **Checks** report missing facings, skin showing through clothing, stray pixels and pieces leaving the frame. Fix every item before animating.
- **Random characters:** set a seed and see a crowd. **Rules** define what random characters of a kind are made of: which bodies, which hair and clothes (with weights, including "none"), and which swatches. Look at the crowd for bad combinations and adjust the weights, not individual characters.
- **Export layers...** writes the layered sheets and data for the game to a folder. See [Exporting and publishing](export).

## Making a character from a picture
A photo gives one view only, so it cannot make eight facings alone. Two routes:
1. Convert a picture to a sprite ([Converting pictures](convert)), give it a rig ([Rigs](rigs)), and transfer its colours onto a base body.
2. Better: build from a body and pieces, and use the picture only as colour reference.

## With Claude
- "Create a hero: male body, short hair, tunic, trousers and a sword, with auburn hair."
- "Make 16 random townsfolk with brown, black and auburn hair and show me."
- "Check the hero and fix what you find."
- "Give the hero a pickaxe in his hand."

Claude builds the character, looks at all eight facings, runs the checks and fixes the problems. Tools: `list_bodies`, `list_pieces`, `create_piece`, `create_character`, `check_character`, `build_directions`, `set_has_weapon`, `set_generation_rules`, `preview_random_characters`, `rename_character_asset`, `delete_character_asset`, `spin_sprite`. See the [tool reference](tool-reference).

## See also
[Bodies and pieces](bodies-and-pieces), [Rigs](rigs), [Animation](animation), [Portraits](portraits), [Exporting and publishing](export).
