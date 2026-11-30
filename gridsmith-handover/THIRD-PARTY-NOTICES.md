# Third-party notices

Gridsmith bundles or depends on the following. Check each licence against the authors' own publication before a public release (see CLAUDE.md, Free release).

## Libraries in the app and connector

| Component | Used for | Licence |
| --- | --- | --- |
| Avalonia 12.2 (Avalonia.Desktop, Avalonia.Themes.Fluent) | the window and controls | MIT |
| SkiaSharp 3.119 | drawing, previews, PNG | MIT (Skia: BSD-3-Clause) |
| ModelContextProtocol (C# SDK) 2.4 | the Claude connector | MIT |
| Microsoft.Extensions.Hosting 10.0 | the connector's host | MIT |
| OggVorbisEncoder 1.2.2 (Steve Lillis; a managed port of the Xiph Vorbis encoder) | OGG files for sounds | MIT (Vorbis: BSD-3-Clause, Xiph.Org) |
| System.Windows.Extensions 10.0 | playing sounds in the app (System.Media.SoundPlayer) | MIT |
| .NET 10 runtime (bundled with the self-contained builds) | everything | MIT |

## Test and build tools (not shipped)

| Component | Licence |
| --- | --- |
| xunit.v3 | Apache-2.0 |
| esbuild, TypeScript, playwright-core | MIT, Apache-2.0, Apache-2.0 |
| Phaser 4.2 (used by the loader test page, not shipped in packs) | MIT |

## Exported loader files

`loader.ts`, `audio.ts`, `characters.ts`, `portraits.ts`, `world.ts`, `autotile.ts`, `screen.ts` and `ids.ts` are written by Gridsmith and licensed MIT-0 (no attribution needed). They import Phaser, which you install yourself (MIT).

## Colour palettes

Values and credits are listed in themes/README.md. The fixed-palette values were copied from the third-party listings named there and **must be checked against each author's own publication and terms before release**:

| Palette | Author |
| --- | --- |
| PICO-8 | Lexaloffle Games |
| DawnBringer 32 | DawnBringer |
| Endesga 32 | ENDESGA |
| Resurrect 64 | Kerrie Lake |
| Game Boy, NES | console colour sets; values from public listings |

The SNES and Mega Drive themes and all material ramps were made for Gridsmith.

## Art bundled with the app

The base bodies (male, female), base busts with six expressions, the starter pieces (short hair, tunic, trousers, sword, axe, pickaxe, watering can), the starter recipes and the forest blueprint were written for Gridsmith by Claude (Anthropic) and are redistributable with the app. What people make with Gridsmith is theirs to use, including commercially.

## Not decided

The app's own licence and whether its source is public have not been decided. Nothing in this file grants a licence to Gridsmith itself.
