# Gridsmith: instructions for Claude Code

A free Windows desktop studio for 16-bit sprites, portraits, tilesets, maps and battle backgrounds, driven by mouse and by Claude over MCP. Output feeds a Phaser 4 + TypeScript browser game.

## Read order
1. docs/design-spec.md: what to build (the authority on behaviour)
2. docs/phases.md: order and acceptance tests
3. The documents a phase lists: algorithms.md, file-formats.md, recipes.md, mcp-tools.md, export-pack.md

If documents disagree: design-spec.md, then schemas/, then the other docs. Say so and ask rather than picking silently.

## Stack
- C#, .NET 10 (LTS). Avalonia 12.x, SkiaSharp. xUnit.
- MCP: official C# SDK (`ModelContextProtocol` 2.x), stdio transport.
- Game-side loader: TypeScript, Phaser 4.2.x.
- Check current package versions before pinning them, and record them in Directory.Packages.props.

## Layout
```
src/Gridsmith.Core        engine: documents, commands, conversion, recipes, rig, export. No UI references.
src/Gridsmith.App         Avalonia UI
src/Gridsmith.Mcp         stdio MCP server
src/Gridsmith.Ipc         named-pipe contract between App and Mcp
tests/Gridsmith.Core.Tests
tests/golden/             reference PNGs and inputs
loader/                   TypeScript pack loader and a Phaser test page
```

## Rules that do not bend
1. **One command bus.** Every change to a project is a command in Core with validation, undo and an event. UI and MCP call the same commands. No UI code edits pixels directly.
2. **Core has no UI or MCP dependency** and runs headless.
3. **Deterministic.** Same inputs and seed give identical pixels on any machine. Use one in-repo seeded PRNG (PCG32), never System.Random. No wall-clock or dictionary-order dependence. Round the same way everywhere.
4. **No image-generation models, no code execution from data.** Recipes are declarative JSON.
5. **Never alter source images.** Conversion, recipes and rigs are stored beside them.
6. **Hand edits survive regeneration** (override layers).
7. **Files are versioned** by their `format` field, written atomically, diff-friendly (stable key order).
8. **MCP is confined** to the open project and folders the user approved. Overwriting an export needs `overwrite: true`.
9. **The app only touches files listed in its own pack manifest** in the game folder.
10. **Mouse first.** No pen-pressure features.

## Free release
- Dependencies, fonts and bundled art must allow free redistribution. Keep THIRD-PARTY-NOTICES.md current.
- Do not copy GPL or AGPL code. Write the RotSprite-style rotation from the published method.
- Bundle the themes in themes/ and keep their credits. The fixed-palette values were copied from third-party listings (themes/README.md): before release, check them and each palette's terms against the authors' own publications.
- The exported loader carries a licence that needs no attribution (such as MIT-0).
- The app's own licence is 0BSD (LICENSE): as permissive as an OSI-approved licence gets, no attribution needed. Whether the source is public is not decided; ask before publishing it.

## Working method
- One phase at a time. Plan, get approval, build, run its acceptance tests, report what passed and what did not.
- Tests first for conversion, recipes, autotiling, mirroring, export and file round trips. Compare images pixel by pixel.
- For anything judged by eye (art, motion, UI), render it and show the user. Passing tests do not mean it looks right.
- Do not add features outside the spec. Suggest them instead.

## Reference prototypes
Python in reference/ shows methods and expected quality (needs Pillow). Port the ideas to C#; do not ship the Python. Pixel-identical output with the prototypes is not required, matching quality is.
