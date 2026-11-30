# Gridsmith skills

Guides that teach an AI assistant to drive Gridsmith properly and get good results for each kind of asset. They sit on top of the Gridsmith connector (the MCP server): the connector gives the assistant the tools, these skills tell it how to use them well.

| Skill | For |
| --- | --- |
| `gridsmith` | Start here. The working loop, colours and themes, undo, errors, quality rules, and which skill to load next |
| `gridsmith-sprites` | Sprites, icons, items and UI pieces: photo conversion, drawing, recolours, palettes |
| `gridsmith-tiles-and-sets` | Recipes, tiles, terrain edges, trees and rocks, buildings, complete themed sets |
| `gridsmith-maps-backgrounds` | Maps, markers, exits, battle backgrounds |
| `gridsmith-characters` | Bodies, pieces, characters, eight facings, random crowds |
| `gridsmith-animation-portraits` | Animation, motion tweaks, portraits and expressions |
| `gridsmith-sounds` | Sound effects, loops and ambience |
| `gridsmith-publish` | Export, publish to the game, packs |

## Claude

**Claude Code:** copy the folders in `claude/` (each holds a `SKILL.md`) into `~/.claude/skills/` (all projects) or `.claude/skills/` in a project. Leave out the `upload` folder.

**Claude.ai and Claude Desktop:** open Customize (or Settings) > Skills, choose upload, and add each zip from `claude/upload/`. Add `gridsmith.zip` first. The skills load by themselves when a request matches their description.

Install the connector (`Gridsmith.mcpb`) as well, otherwise there are no tools to drive.

## ChatGPT and other assistants (GPT)

The guides are plain Markdown, so they work anywhere that takes instructions and reference files.

- **Custom GPT:** paste `gpt/instructions.md` into Instructions (it is under the 8,000 character limit) and upload everything in `gpt/knowledge/` as Knowledge files.
- **Codex, agent frameworks and anything that reads AGENTS.md:** put `gpt/AGENTS.md` (every guide in one file) in the project, or give it as the system prompt.
- **Tools:** the assistant needs the Gridsmith MCP server to act. `gridsmith-mcp.exe` (inside the portable app's `mcp-server` folder) speaks MCP over stdio, so it works with clients that run local MCP servers. A Custom GPT in the ChatGPT web app can only call remote HTTPS tools, so it can advise and write recipes and sounds as text but cannot drive a local Gridsmith by itself.

## Keeping them current
They match Gridsmith VERSION. When tools change, the descriptions the server sends (each has a worked example) are the authority; these guides add method and taste on top.

Gridsmith skills are released under 0BSD, like the app.
