# CHANGELOG — solid-edge-draft

## 2026.12.26 — hole tables, sections, assembly views, parts list, surface finish, revision

- `drafts.md`, six new sections measured on SE 2026 (226.00.11.04): hole table (`HoleTables2`); stepped, half and
  broken-out sections; components inside an assembly view; parts list in full; surface finish symbols; updating and
  revising a drawing. Plus a list of known gaps.
- New rules in `SKILL.md`: out-of-date flags that lie, `Update()` before `SetOrigin` on a new section, invisible
  surface finish symbol, section and hatch on the solid body.
- Refined: dimensions of a deleted feature are gone on SE 2023, but stay detached with the old value on SE 2026.
- Measured failures: typing over a parts-list cell, L-shaped line as a half section, free surface finish symbol with
  a null terminator, edge condition (no creation API).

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
