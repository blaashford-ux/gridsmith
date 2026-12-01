# Working with Claude

Everything in Gridsmith can be done by asking. Claude (or another assistant connected over MCP) uses the same commands as the menus and buttons, so its work is previewed, checked, and undoable like yours. This page is the general guide; each asset page has a **With Claude** section with specific ideas.

Before you start: [connect Claude](connect-claude) and, for better results, add the [agent skills](skills).

## How a session goes
1. Claude looks first: it asks the app what is open (`get_state`) and what the project's theme and assets are.
2. It makes a change, then **looks at the result** (a rendered picture, a map preview, a contact sheet, a frame strip) before the next change.
3. It runs the checks for what it made (character, animation, map, set, sound, hardware profile) and fixes what they report.
4. It saves and tells you what changed and what you should look at or listen to.
5. You judge, and ask for changes in plain words.

Because every command is one undo step, "undo that" works, and so does Ctrl+Z in the app.

## Asking well
- **Say what it is for:** "a 16x32 villager for the market square", not just "a villager".
- **Name the style:** the theme and hardware profile are in the project; mention the mood ("autumn", "cave", "dusk").
- **Ask for variants, not perfection:** "give me four" and choose. Variants come from seeds, so you can say "like number 3 but with more moss".
- **Ask for one dial at a time:** "heavier walk", "thicker moss", "warmer hair". Claude changes a setting and the result updates, instead of redrawing.
- **Describe what you hear or see:** "it sounds like a pipe", "the trees look the same". Claude treats it as a diagnosis.
- **Ask it to check:** "check the map and fix the problems" is a good habit before you publish.

## What Claude cannot do
- **It cannot hear.** It reads measurements and a picture of the sound, then asks you to listen. See [Sounds](sounds).
- **It cannot watch animation.** It reads frame strips, an onion skin and measured checks, then asks you to watch it in the Animation studio. See [Animation](animation).
- **It cannot judge art perfectly.** It looks at pictures, but your eye decides. Tell it what is wrong.
- **It makes pictures with the tools, not with an image-generation model.** Photos are converted by a grid; art is drawn, or built by recipes and by code from bodies and pieces.
- **It cannot go outside the open project and the folders you approved,** and it cannot run code on your computer.

## Control and safety
- **Pause Claude's edits** (Claude menu): every edit is refused until you resume. Use it when you want to work by hand.
- **Activity log** (Claude menu): everything Claude did.
- **Approve a folder** (Claude menu): needed before Claude can write exports, imports or the game folder outside the project.
- **Undo:** Ctrl+Z in the app. Claude's own `undo` only goes back as far as your last hand edit; beyond that it asks you.
- **Checkpoints:** Claude saves a named restore point before big changes (a theme change, a generated set), so you can go back to it.
- **Overwriting:** replacing an exported file needs an explicit yes. Gridsmith only touches files listed in its own pack manifest in your game folder.
- **Your edits are kept:** hand fixes (pixels in a conversion, an animation's overrides layer, sound trims) survive when something is regenerated.

## Example requests
| Area | Ask |
| --- | --- |
| Sprites | "Turn this photo into a 16x32 villager." / "Make a red version of the tunic." |
| Tiles | "Create a complete outdoor forest tileset." / "Autumn, no water, add a cabin." |
| Maps | "Make a 40x30 village with a road, a pond and a forest border, then check it." |
| Backgrounds | "A forest dusk battle background, party on the left." |
| Characters | "A hero with short hair, tunic and sword. Check it." / "Sixteen random townsfolk." |
| Animation | "Animate the walk and show me the strips." / "Make the attack snappier." |
| Portraits | "Show the hero in all six expressions." |
| Sounds | "A looping birdsong." / "Four takes of a footstep on wood." |
| Game | "Link my game folder, publish everything (dry run first)." |

## Using other assistants
Any assistant that can run a local MCP server can drive Gridsmith with the same connector program. The [skills](skills) include versions for GPT.

## When something is off
Ask Claude to call `get_state` and to describe what it sees. If a call fails, Claude reads the error (it names the field and the allowed values) and corrects it. See [Troubleshooting](troubleshooting). The full list of tools is in the [tool reference](tool-reference).

## See also
[Connect Claude](connect-claude), [Agent skills](skills), [Tool reference](tool-reference), [Getting started](getting-started).
