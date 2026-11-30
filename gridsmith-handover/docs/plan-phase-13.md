# Plan: Phase 13, UI kit (menu graphics and fonts)

Source: proposal-ui-kit.md (all nine decisions agreed). This is the build plan: ordered steps, files, tests, and what to show the user. Nothing is built yet. Per CLAUDE.md: one phase at a time, tests first for formats, export and round trips, anything judged by eye is rendered and shown.

## Decisions as agreed
| # | Decision |
|---|---|
| 1 | v1 scope: panels, buttons (5 states), bars, controls, cursors, icons, dialogue box, text styles, colour tokens, bitmap fonts. Later: menu transitions, dropdowns, rich tooltips, localisation tooling, RTL and complex scripts |
| 2 | TTF/OTF rasterise-to-bitmap is **import only**. No third-party font bundled; the source font never goes in the pack |
| 3 | Three starter fonts drawn in this repo, 0BSD, no notice needed |
| 4 | Starter charset: ASCII plus Latin-1 letters. Anything beyond is user-supplied |
| 5 | Fonts are white on transparent and tinted by the game; `fixed` colour mode for title faces |
| 6 | UI is drawn at base resolution and scaled by screen.ts |
| 7 | Icons live in the kit; the manifest can link an item id to an icon name |
| 8 | Land phase 11 first; merge phase 12 changes before editing shared files |
| 9 | Names: "UI kit" and "Font" (not "theme") |

## Before starting (gate)
1. Phase 11 uncommitted work is committed (WorldChecks, WorldGraph, WorldLinkTests, map schema and tool changes). Do not start with a dirty tree.
2. Phase 12 (audio) status known. Shared files that both phases edit: `schemas/pack.schema.json`, `Export/Pack.cs`, README generation, `docs/phases.md`, `docs/mcp-tools.md`, `docs/export-pack.md`, `Projects/Project.cs`, `Api/ToolHost.cs`, `AssetBrowser.cs`, `THIRD-PARTY-NOTICES.md`. Rebase on phase 12 before step 1 touches them, or do steps 1 to 4 (new files only) first.
3. Phaser: 4.2.1 is installed in loader/node_modules. Re-run the API checks below against it before relying on them:
   - `scene.add.nineslice(x, y, texture, frame, w, h, left, right, top, bottom)` exists. Confirm tint, `setSize`, and extrude behaviour with atlas frames.
   - `load.bitmapFont(key, png, xml)` and `add.bitmapText`. Confirm `setTint` behaviour for white glyphs under WebGL and Canvas, `setScale` crispness with `pixelArt: true`, and that Latin-1 code points load.
   - `getTextBounds` on BitmapText, to compare with `ui.measure`.

## Step 0: Spec and schemas (docs only)
Deliver, then stop for approval before code:
- Fold the proposal into design-spec.md (Game data row, new "UI and fonts" section), file-formats.md (`ui/1`, `font/1`), mcp-tools.md (UI group, phase 13), export-pack.md (UI atlas, fonts, `ui.ts`, README section), phases.md (entry already added).
- `schemas/ui.schema.json`, `schemas/font.schema.json`; additive `pack.schema.json` change (`type`: `font`, `ui`).
- `examples/` gets `ui-kit.example.ui.json` and a tiny `font.example.font.json`, both validated by a schema test.
- Fix the **role table** here, once, as data: id, group, required states, requires nine-slice, text area, default min size, intended use note. Everything else (checks, tools, loader ids) is generated from it so they cannot disagree.
- Replace proposal-ui-kit.md with a short pointer, or move it to docs/archive.

**Done:** the user approves the role list and the two file formats.

## Step 1: Font model and metrics (Core, headless)
New: `Fonts/FontModels.cs`, `Fonts/FontFile.cs` (read/write `font/1`, stable keys), `Fonts/GlyphLayout.cs`, `Fonts/BmFont.cs`.
- Model: `FontFile` (id, cell or glyph boxes, lineHeight, baseline, ascent, descent, letterSpacing, spaceWidth, glyphs, kerning, charset, fallback, colorMode, scales) plus the glyph sheet as an ordinary `Document`.
- `GlyphLayout.Measure(font, text, scale, maxWidth?)`: advances, kerning, letterSpacing, wrapping at spaces (hard break on `\n`; a word longer than maxWidth is broken, not clipped), fallback glyph for missing characters, integer pixel positions only. This is the single source of truth: `measure_text`, `preview_text`, `check_ui` and the loader's `ui.measure` are all specified from it.
- `BmFont`: write Phaser-compatible BMFont XML (info, common, pages, chars, kernings) and read it back. Glyph sheet import: grid plus charset string, with optional auto-measured proportional advances from pixels.
- Project: `Fonts` dictionary, serialised under `fonts/<id>.font.json`, glyph sheet under the existing documents folder. Add to `FromFiles`, `Serialize`, `FilesEqual`.
- Commands (undo, validation, events): `CreateFont`, `SetGlyph`, `SetFontMetrics`, `ImportGlyphSheet`, `ImportBmFont`, `RenameFont` (rename follows references like the other rename commands), `DeleteFont` (blocked while a text style uses it, with the usual force option).
- `ImportTtf` is added in step 7, kept separate so the core path has no typeface dependency.

**Tests (first):** write/read round trip is byte identical; `Measure` hand-computed cases (kerning, wrap, long word, `\n`, missing glyph); BMFont XML read-back equals the model; XML validates against the fields Phaser reads (`chars`, `char id x y width height xoffset yoffset xadvance page`, `common lineHeight base`); undo of each command restores byte-identical state.

## Step 2: Starter fonts
New: `Fonts/Starter/*.font.json` plus PNG glyph sheets, embedded like starter_pieces.json.
- `body` (about 5×7, proportional), `title` (larger, heavier), `number` (tabular digits for HUD).
- Drawn from scratch in-repo, covering ASCII and Latin-1 letters, `fallback` glyph, 1×, 2×, 3× scales declared.
- `list_fonts` and `create_font from: starter` copy a starter into the project so edits never alter the bundled copy.

**Tests:** every starter font passes `check_font` for its stated charset; golden PNG of a fixed pangram per font; no glyph clipped by its cell.
**Show the user:** a preview sheet of each font with real strings: a name, a number row, a sentence, a line of accented text. Tune by eye before moving on.

## Step 3: Nine-slice renderer and UI model
New: `Ui/UiModels.cs`, `Ui/UiFile.cs`, `Ui/UiRoles.cs` (the role table as data), `Ui/NineSlice.cs`, `Ui/UiResolve.cs`.
- Model: `UiKitFile` (id, sheet document ids, roles map, text styles, colour tokens, fontId) and role entries per proposal.
- `NineSlice.Render(source, insets, w, h, tile?)`: integer-only stretch, tile mode for edges, 3-slice when top and bottom are zero. Same function used for preview, checks and golden tests, and specified to match Phaser's `NineSlice` placement of corners and edges.
- `UiResolve`: colour tokens to hex by theme ramp (`stone:3`), so a theme change re-resolves with no copies; `set_theme` remap report also lists UI colour changes.
- Project: `UiKits` dictionary, `ui/<id>.ui.json`; slices stay in the sheet documents (reuse `ninepatch` and `center`); role entries reference slice names, so a renamed slice is a `stale_reference`, not silent breakage. Rename commands follow the existing pattern.
- Commands: `CreateUiKit`, `SetWidget`, `SetTextStyle`, `SetUiColors`, `RenameUiKit`, `DeleteUiKit`.

**Tests (first):** file round trip; `NineSlice` golden pixels at three sizes and for 3-slice and tiled variants; a kit with a missing slice reports `stale_reference`; theme swap changes resolved colours only.

## Step 4: UI recipes and kit generation
New library recipes in `Recipes/Library`: `ui_panel`, `ui_button` (five states from one param set), `ui_bar` (frame plus fill), `ui_check`, `ui_slider`, `ui_cursor`, `ui_icon_frame`, plus a few starter icons (`ui_icon_*`: sword, potion, key, coin, heart, star, gear, arrow, check, cross, lock).
- Params: corner style (square, notched, rounded, bevel), border width, fill style (flat, dither, grain), accent ramp, depth. All colours via theme ramps, never literals.
- `CreateUiKit` runs the recipes against the project theme into one UI sheet document and fills the role table with insets, paddings and text areas **computed from the recipe params**, so recipe and numbers cannot drift.
- Existing "UI panels" in the starter library are reviewed; keep or fold into `ui_panel` so there is one source.

**Tests:** same seed and params give identical pixels; a generated kit passes `check_ui` with zero errors under two themes and the megadrive and snes profiles; every required state present.
**Show the user:** `preview_ui_sheet` for three different style param sets under two themes. Judge by eye.

## Step 5: Checks
New: `Ui/UiChecks.cs`, `Fonts/FontChecks.cs`, same result record and severity as MapChecks.
Implement the table in the proposal: `missing_role`, `missing_state`, `bad_inset`, `below_min_size`, `text_overflow`, `glyph_missing`, `glyph_bounds`, `contrast_low` (WCAG-style ratio from resolved tokens, threshold in settings, default 3:1 for large pixel text), `scale_not_integer`, `profile_violation`, `off_theme_colour`, `stale_reference`.
- `bad_inset` analysis: stretch regions (edges and centre) must be uniform along their stretch axis, otherwise report row or column and the first differing pixel.
- `text_overflow` takes a sample string per style (defaults: the longest label in the kit, a 24-character name, a number) and measures through `GlyphLayout`.

**Tests:** one deliberately broken fixture per check, each firing with the right id, role and detail; the clean kit and starter fonts produce none.

## Step 6: MCP tools and previews
New: `Api/UiTools.cs`, `Api/FontTools.cs`, `Ui/UiPreview.cs`; register in `ToolHost`; add `gridsmith://ui-format`, `gridsmith://ui-roles`, `gridsmith://font-format` resources.
- Tools exactly as in the proposal table: `list_ui_roles`, `create_ui_kit`, `get_ui_kit`, `set_widget`, `set_text_style`, `set_ui_colors`, `list_fonts`, `create_font`, `set_glyph`, `set_font_metrics`, `restyle_font`, `preview_widget`, `preview_text`, `preview_ui_sheet`, `preview_ui_screen`, `measure_text`, `check_ui`, `check_font`.
- Previews return PNG content per mcp-tools.md (longest side ≤ 1024, 1× when small, optional guides: insets, text area, baseline, advance boxes).
- `preview_ui_screen` layout: a small JSON tree (`panel`, `button`, `bar`, `text`, `icon`, `row`, `column`, `grid`, with sizes and anchors) rendered with the same `NineSlice` and `GlyphLayout`; schema in the resource; never stored in the project or exported (rule: previews only).
- `restyle_font` ops: `outline`, `shadow`, `bold`, `italic` (shear), `smooth_corners`; pixel operations only, output is a new font id.
- Every tool: description with an example, snake_case, `changed` and `warnings`, one undo step, error codes from mcp-tools.md.

**Tests:** end-to-end tests in the McpEndToEnd style including an error path per tool; create a kit and a font purely through tools and check the previews are non-empty and the checks clean; the typical chat flow from the proposal as a single test.

## Step 7: TTF/OTF import (optional import path, decision 2)
New: `Fonts/TypefaceImport.cs`; tool param `from: {kind: "ttf", path, size, charset}`.
- SkiaSharp `SKTypeface`, hinting and anti-aliasing off, glyph rendered at the integer pixel size, thresholded, then trimmed to the baseline model. Result is an ordinary editable font.
- Path must be inside folders the user approved (MCP confinement rule). Records the source font's file name and a `licence` note field in `font.json`, left for the user to fill; export mode never includes the source font file.
- Quality is variable at small sizes; the preview and `check_font` tell Claude so, and the help says the licence of the source font is the user's responsibility.

**Tests:** a small OFL-licensed or self-made test font under tests/golden imports to a golden glyph sheet; deterministic across runs; confinement test for the path. (If no free-to-ship test font is available, generate a test typeface in the test fixture from outlines at runtime instead of committing one.)

## Step 8: Export, loader, Phaser page
Export (`Export/UiExport.cs`, extend `Pack.cs`):
- UI atlas `assets/ui/<kit>.png` plus Aseprite-array JSON, frames named `<role>/<state>` and `icon.<name>`; 1 px extrude on panels and buttons.
- `assets/fonts/<id>.png`, `.xml`, `.json`.
- `assets/ui/ui.json` derived on export (schema validated before write), colours resolved to hex.
- Pack manifest assets of type `ui` and `font`, with hashes; README section generated; only listed files touched; `overwrite: true` rule unchanged. Republishing one kit changes only its files and manifest entry (same test as phase 4).
- Hardware profile validation runs over UI sheets.

Loader (`loader/src/ui.ts`, MIT-0, and `ids.ts` additions):
- `loadUi(loaded)`, `ui.panel`, `ui.button`, `ui.bar`, `ui.text`, `ui.icon`, `ui.cursor`, `ui.measure`, with the contract in the proposal. Buttons emit `hover`, `press`, `release`; they never act on them.
- `queueUi` hooked into `loadPack` the way `queueWorld` is.
- Role ids as typed constants generated from the role table.

Test page (`loader/test/page`): title menu, inventory panel with icon grid, dialogue box with nameplate and portrait slot, HP/MP bars, a button in each state, a panel at four sizes. No hard-coded coordinates for art, only `loadUi` data. Run through run-phaser.mjs.

**Tests:** browser page renders with zero console errors; screenshot compare of panel at four sizes for seams; state switching; `ui.measure` equals the rendered `BitmapText` width for a set of strings; screen.ts scale at 1920×1080 and 2560×1440 keeps text crisp; second theme export recolours with nothing else edited.

## Step 9: App windows
New in Gridsmith.App: `UiKitView.cs`, `FontView.cs`, `UiScreenPreview.cs`; asset browser gets UI and Font kinds and New entries (kit from style, font from starter/sheet/BMFont/TTF); Help pages for both (`docs/help`).
- UI kit window: role list with state badges and check warnings; widget at large scale with draggable inset guides and text-area rectangle; state tabs; live resize slider; text style editor; theme-token pickers.
- Font window: glyph grid by character, cell editor on the existing canvas with baseline and advance guides, advance and offset fields, charset coverage bar, kerning table, live sample text at 1×, 2×, 3×.
- Screen preview: renders the same layout JSON; four starter layouts (title, inventory, dialogue, HUD).
- All edits through the commands from steps 1 and 3; modal pickers rather than drop-downs, per the earlier convention; F2 rename.
- Installer and portable zip: starter fonts are embedded resources, so no packaging change expected; confirm with tools/package.ps1.

**Tests:** headless view-model tests where the app has them; otherwise a manual checklist run and shown to the user.

## Step 10: Tuning with the user
Review starter fonts and the default kit styles in the app and in the Phaser page at real scales. Adjust glyph shapes, spacing and recipe defaults. This step decides whether the library is good enough; it is not skipped if tests pass.

## Documents and notices
- THIRD-PARTY-NOTICES.md: note the starter fonts are original work under 0BSD; if the TTF path ships, note SkiaSharp is already listed and that imported fonts are the user's responsibility. Add the loader `ui.ts` to the MIT-0 file list.
- `docs/help`: "Menus and fonts" page, and the connector help text for the new tools.
- Bump version and rebuild the Claude connector (Gridsmith.mcpb) after tools land.

## Acceptance (Done when)
From a clean project:
1. Claude is asked for a complete menu kit in a given mood and a body font. It returns previews and a clean `check_ui`, and the user approves them by eye.
2. The Phaser page builds a title menu, an inventory, a dialogue box and HUD bars from `loadUi` alone, with no hard-coded art coordinates.
3. A second theme recolours the kit through `set_theme` with nothing else edited.
4. Every check fires on a broken fixture; every tool has an error-path test.
5. Republishing the kit changes only its files and manifest entry; the pack README lets Claude Code build a menu without opening an image.
6. `ui.measure` equals the rendered text width in the browser.

## Watch
- No game logic: widgets emit events and hold no game state; `ui.json` carries no screen layout; `preview_ui_screen` layouts never leave the app.
- Phaser 4 is not Phaser 3: check each call against 4.2.1 source in the page test, not memory.
- Text metrics have one implementation (`GlyphLayout`). If a second one appears, a test must pin them equal.
- Scope: menus only. Dropdowns, tooltips with rich text, transitions and localisation tooling are suggestions, not additions.

## Order and size
Steps 0 to 5 are Core only and testable headless; step 6 makes it usable from Claude; step 8 proves it in the game; step 9 is the visible app. Suggested checkpoints to show the user: after step 2 (fonts), after step 4 (kit previews), after step 8 (browser page), after step 10.
