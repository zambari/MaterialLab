# AGENTS.md - MaterialLab

- Never manually create, edit, restore, or delete Unity `.meta` files. Unity manages them automatically.

## What MaterialLab is

Editor-only toolset for textures and materials: automates repetitive tasks that would otherwise need Photoshop. Most features read pixels from assets, change them, and re-save to disk. Recently restarted (the previous version became unmanageable), so there is not much here yet but the author has a clear direction - when instructions are not absolutely clear, ask.

## Boundary

- MaterialLab is separate from the Moviez/Replicate codebase. It never links to anything outside `Assets/Plugins/MaterialLab` and never becomes a dependency of anything.
- Code useful across the boundary is **copied**, not referenced. Overlap with the host project is expected - an explicit exception to DRY.
- Search only inside `Assets/Plugins/MaterialLab`. Matches outside it are irrelevant. Don't touch files outside it unless asked.

## Destructiveness

Operations can work in place (overwrite the original asset) or write a fresh copy next to it. Default to a new copy. Where in-place has real use, expose a toggle that defaults to creating a new asset.
