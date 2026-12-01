# Agent skills for Claude and GPT

The **connector** gives an assistant the Gridsmith tools. The **skills** teach it how to use them well: the order to work in, what good pixel art, tiles, maps, characters and sounds look like, which check to run, and the mistakes to avoid. With the skills, an assistant looks at its work before moving on, uses theme colours instead of inventing them, runs the checks, and asks you to judge what it cannot see or hear.

You need both: the connector to act, the skills to act well.

## Get them
- In the app: **Claude > Save agent skills (.zip)...**
- Or download `Gridsmith-skills.zip` from the releases page, next to the connector. It is a separate download and is also inside the portable zip, in the `skills` folder.

Open `README.md` inside the zip for the short version of what follows.

## The eight skills
| Skill | For |
| --- | --- |
| `gridsmith` | Always first: the working loop, theme colours, undo, errors, quality rules, and which skill to load next |
| `gridsmith-sprites` | Sprites, icons, items and UI pieces: [photo conversion](convert), drawing, recolours |
| `gridsmith-tiles-and-sets` | [Recipes](recipes), tiles, terrain edges, trees, buildings, complete [sets](tilesets) |
| `gridsmith-maps-backgrounds` | [Maps](maps), markers and exits, [battle backgrounds](backgrounds) |
| `gridsmith-characters` | [Bodies and pieces](bodies-and-pieces), [characters](characters), random crowds |
| `gridsmith-animation-portraits` | [Animation](animation), motion tweaks, [portraits](portraits) |
| `gridsmith-sounds` | [Sound effects, loops and ambience](sounds) |
| `gridsmith-publish` | [Export, publish and packs](export) |

## Claude Code
Copy the folders in `claude/` from the zip (each holds a `SKILL.md`) into `~/.claude/skills/` for every project, or into `.claude/skills/` inside one project. Leave out the `upload` folder. Skills load by themselves when a request matches their description.

## Claude.ai and Claude Desktop
Open Customize (or Settings) > Skills, choose upload, and add each zip from `claude/upload/`. Add `gridsmith.zip` first. Also install the connector ([Connect Claude](connect-claude)).

## ChatGPT and other assistants
The guides are plain Markdown, so they work anywhere that accepts instructions and reference files.
- **A Custom GPT:** paste `gpt/instructions.md` into Instructions (it fits the character limit) and upload everything in `gpt/knowledge/` as Knowledge files.
- **Codex and other agents that read AGENTS.md:** put `gpt/AGENTS.md` (every guide in one file) in the project, or give it as the system prompt.
- **The tools:** an assistant needs the Gridsmith MCP server to act. The program `gridsmith-mcp.exe` (in the app's `mcp-server` folder) speaks MCP over stdio, so it works with any client that runs local MCP servers. A Custom GPT in the ChatGPT web app can only call remote web tools, so it can advise and write recipes and sounds as text but cannot drive a local Gridsmith by itself.

## Check that they work
Ask: "Before you start, tell me how you will work with Gridsmith." A good answer mentions calling `get_state` first, looking at previews after each edit, using theme colours, running the checks, and asking you to listen to sounds and watch animation.

## Keeping them current
The skills match the version of Gridsmith they came with. Download the new zip when you update the app. When a tool description and a skill disagree, the tool description (the server sends a worked example for every tool) is right.

## See also
[Working with Claude](using-claude), [Connect Claude](connect-claude), [Tool reference](tool-reference).
