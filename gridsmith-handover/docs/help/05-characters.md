# Characters, animation and portraits

- **Bodies:** two base bodies (male, female) are built in. Create your own from a copy or import an 80x32 art PNG plus a part map.
- **Pieces:** hair, clothing and held tools are attachment pieces drawn once and fitted to both bodies. Starter pieces: short hair, tunic, trousers, sword, axe, pickaxe, watering can.
- **Eight facings:** drawn facings are S, SE, E, NE and N. With *Has weapon* off the left side is the mirrored, re-shaded right side; with it on, all eight are built and the weapon keeps its hand.
- **Animation:** field idle, walk and tool use in eight facings; battle idle, attack, skill, defend, hurt and collapse in a side view. Press Animate (or ask Claude), then check the strips and fix single poses.
- **Portraits:** 96x96 busts with six expressions. The same item id gives the same hair in the portrait and the sprite.
- **Random characters:** set rules (bodies, items, swatches) and the same seed gives the same character in Gridsmith and in your game.

## The windows

Click a character-family asset in the browser, or make one from the **New** menu, and its window opens. Everything is saved when you switch to something else or close the app, and every change is one step you can undo with Ctrl+Z. Claude can make the same changes with the same effect.

- **Body:** the five drawn facings with the part map. Your own bodies can be painted pixel by pixel, part by part, and have their anchors (head, hand, back) moved. Built-in bodies are read-only: *Copy to a new body* first. *Replace from PNGs* shows which characters and pieces would be rebuilt.
- **Rig:** which body part each pixel of a sprite belongs to. Paint parts, place pivots, set the draw order and wrap rules, then *Make a character with 8 facings* or a flat spin.
- **Piece:** draw each facing over a ghost of the body, place the anchor and grip, set draw order, what it hides and its colour roles, give a facing a back layer (drawn behind the body) or a hide mask (painted pixels are cut out of the slots it hides), refit it to another body, and watch all eight facings update as you draw.
- **Character:** kind, body, the pieces worn, colour swatches, random characters from a seed, the rules that random characters follow, checks, and export of the layered sheets.
- **Animation studio:** pick an animation, press *Animate*, watch every facing play with an onion skin, adjust amplitude, bob, swing and stride, change a frame's length or move a part on one frame, and see the checks. *Touch up frames* opens the built frames; paint on the *overrides* layer and a rebuild keeps it.
- **Portrait studio:** the 96x96 portrait in layers with a switch for each of the six expressions, portrait art painted per piece over the bust, checks, and export.

## Choosing things

Every choice in Gridsmith (a body, a piece, a tileset, a colour theme, a sampling method...) opens a window with a **search box**, the list of choices and a **preview** of the highlighted one. Type to filter, press Enter or double-click to choose. Where several can be chosen (the bodies a piece is made for) the same window lets you tick as many as you like.
