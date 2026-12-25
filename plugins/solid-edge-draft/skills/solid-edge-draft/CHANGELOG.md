# CHANGELOG — solid-edge-draft

## 2026.12.25 — `DrawingView.Range` is the view frame, not the geometry

- `drafts.md` (views): `Range` came back 6.35 mm larger than the geometry on each side (one view measured, SE 2026).
  Take part sizes from `DVLines2d` (`Length`) or the model; use `Range` only to place the view.

## 2026.12.23 — generic examples

- Examples rewritten without project-specific names. No change to the recipes.

## 2026.12.11 — split out of solid-edge-com

- New skill, split out of `solid-edge-com` so it can be installed and triggered on its own; it tells Claude to load
  `solid-edge-com` first.
- references/drafts.md: the draft part of `solid-edge-com/references/draft-properties-events.md` (sheets, views, dimensions, plate, sheet-metal, welded-assembly, grooved-plate and turned-part drawings), unchanged. File properties, events and sheet-metal/weldment documents stayed in `solid-edge-com` (`references/properties-and-events.md`).
- History before the split: `solid-edge-com/CHANGELOG.md`.
