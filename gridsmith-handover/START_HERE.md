# Gridsmith handover pack

For Blake. Gridsmith is a placeholder name.

## How to use it
1. Unzip into an empty folder and run `git init` there.
2. Open Claude Code in that folder.
3. Paste the prompt below. Build one phase per session where you can.

## First prompt
> Read CLAUDE.md, docs/design-spec.md and docs/phases.md. Then plan phase 1 only: list the projects, types and tests you will create, and any point where the documents disagree or leave a choice open. Wait for my go-ahead before writing code.

## Later phases
> Phase N-1 passed. Read docs/phases.md for phase N and the documents it lists, then plan it and wait for my go-ahead.

## You will need
Windows, the .NET 10 SDK, Git, Node.js (for the Phaser test harness from phase 4) and Claude Code.

## What is proven and what is not
| Part | State |
| --- | --- |
| Forest drawn by code (`reference/forest`) | You approved it as the quality bar |
| Base bodies (`reference/bodies`) | Accepted as a working draft. Side views are weak; you can rework them later and import replacements. Head, hand and back anchors are not yet marked |
| Walk by code | Prototype only. Side-view feet merge and arm swing is faint |
| Portrait busts (`reference/portraits`) | New draft by Claude, not yet reviewed by you. The two hair items are fit tests |
| Schemas and examples | Checked against each other by `tools/validate_examples.py`. No application code has read them yet |
| Rig, other animations, cliffs, bridges, canopy, props | Designed, not prototyped |
| Flowing pieces (long hair, skirts, cloaks) | Deferred |
| Colour themes (`themes/`) | All nine ready. Material ramps are Claude's proposal; see themes/forest_in_each_theme.png |
