# Connect Claude

Claude drives Gridsmith over MCP: it can do everything you can, with the same undo.

## Claude Desktop (easiest)
1. In Gridsmith choose Claude > Save Claude connector (.mcpb)...
2. Open Claude Desktop > Settings > Extensions and drag the saved `Gridsmith.mcpb` file in (or double-click it). Install it.
3. Start a new chat and ask: "Create a new Gridsmith project called forest with the Mega Drive theme and draw a 16x32 villager."

## Claude Code
Add the server to your Claude Code settings (adjust the path to where Gridsmith is installed):

```json
{ "mcpServers": { "gridsmith": { "command": "C:\Program Files\Gridsmith\gridsmith-mcp.exe", "env": { "GRIDSMITH_APPROVED_FOLDERS": "C:\Users\you\Documents\Gridsmith Projects" } } } }
```

## What Claude may touch
Only the open project and folders you approve (Claude > Approve a folder for Claude...). Claude cannot run code or write anywhere else. You can pause its edits at any time with Claude > Pause Claude's edits, and see everything it did in Claude > Activity log.

## If it does not connect
- Fully quit and restart Claude Desktop after installing the extension.
- Make sure the Gridsmith window is open or the projects folder exists: the connector runs by itself when the window is closed.
- Ask Claude to call `get_state`. If it answers, the connection works.

## Make Claude (or a GPT) good at it
The connector gives the assistant the tools. The **agent skills** teach it how to use them well for each kind of asset: sprites, tiles and sets, maps, characters, animation and portraits, sounds, and publishing. Choose Claude > Save agent skills (.zip)... and open README.md inside the zip: it explains adding them to Claude Code, Claude.ai and Claude Desktop, a Custom GPT, or any assistant that reads AGENTS.md. They are also a separate download next to the connector on the release page.
