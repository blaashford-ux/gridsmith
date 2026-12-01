# Connect Claude

Claude drives Gridsmith over MCP: it can do everything you can, with the same undo. This page is about installing the connection. To learn how to ask well, read [Working with Claude](using-claude), and to make Claude good at it, [Agent skills](skills).

## Claude Desktop (easiest)
1. In Gridsmith choose Claude > Save Claude connector (.mcpb)...
2. Open Claude Desktop > Settings > Extensions and drag the saved `Gridsmith.mcpb` file in (or double-click it). Install it.
3. Start a new chat and ask: "Create a new Gridsmith project called forest with the Mega Drive theme and draw a 16x32 villager."

The connector is also a download on the releases page, next to the app.

## Claude Code
Add the server to your Claude Code settings (adjust the path to where Gridsmith is installed):

```json
{ "mcpServers": { "gridsmith": { "command": "C:\Program Files\Gridsmith\gridsmith-mcp.exe", "env": { "GRIDSMITH_APPROVED_FOLDERS": "C:\Users\you\Documents\Gridsmith Projects" } } } }
```

In the portable zip the server is `mcp-server\gridsmith-mcp.exe` inside the app folder. Other assistants that run local MCP servers (over stdio) can use the same program.

## What Claude may touch
Only the open project and folders you approve (Claude > Approve a folder for Claude...). Claude cannot run code or write anywhere else. You can pause its edits at any time with Claude > Pause Claude's edits, and see everything it did in Claude > Activity log.

## While you both work
- If the Gridsmith window is open, Claude edits that project live and you see the changes appear. If it is closed, the connector opens the project itself.
- Only one of you can write a project at a time. The two never fight: the connector uses the open window when there is one.
- Your own changes always win: Claude's `undo` only goes back as far as your last hand edit.

## If it does not connect
- Fully quit and restart Claude Desktop after installing the extension.
- Make sure the Gridsmith window is open or the projects folder exists: the connector runs by itself when the window is closed.
- Ask Claude to call `get_state`. If it answers, the connection works.
- See [Troubleshooting](troubleshooting).

## Next
[Agent skills for Claude and GPT](skills), [Working with Claude](using-claude), [Tool reference](tool-reference).
