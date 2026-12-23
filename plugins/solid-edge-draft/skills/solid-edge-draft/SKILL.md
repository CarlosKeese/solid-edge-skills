---
name: solid-edge-draft
description: >
  Generate Solid Edge (2023/2026) drawings through COM: draft documents and their sheets, drawing views in any
  orientation, section views (A-A), dimensions attached to model edges, dimension placement, tolerances, GD&T
  frames and datums, balloons, centerlines, title blocks, parts lists, weld symbols, flat patterns and bend
  tables, plate, sheet-metal, welded-assembly and turned-part drawings, PDF export of the working sheet, and
  CNC DXF of plates. Use whenever the task produces or edits a .dft, a drawing, a technical drawing, a detail
  sheet or a PDF/DXF of a part in Solid Edge — also in Portuguese ("desenho", "folha", "cota", "vista",
  "corte A-A", "balão", "carimbo", "planificação", "desenho de chaparia").
---

# Solid Edge drafts: views, dimensions, drawings of real parts

This skill covers **draft documents**. It sits on top of `solid-edge-com`, which holds the rules every call here
depends on (connecting, metres and radians, out-parameter marshaling, localized names, never guessing a
signature). **Load `solid-edge-com` first** if it is not already in context. File properties and events are in
that skill too (`references/properties-and-events.md`).

Everything is in `references/drafts.md`; each section carries the SE build and date it was measured on.

## Rules that cost a wrong drawing

- **A new draft has SIX sheets, not one.** `Sheets` mixes working sheets, background sheets and the 2D-model
  sheet: iterate the working section only (`Sections`), never `Sheets.Item(1)`.
- **Attach a dimension to `dvElement.Reference`, never to the drawing-view element itself**, then verify every
  dimension: `Value` is metres (radians for angles) and must match the model. Some dims are born flipped.
- **`TrackDistance` is measured from key point k1 in ABSOLUTE sheet +X/+Y**, not "outward".
- **Deleting a feature in the model deletes its dims** in the draft, silently.
- **`SaveCopyAs(pdf)` prints the background sheets too.** Set global parameter 172 (PDF sheet options) to
  0 = active sheet around the export, and **read the user's value first** to restore it.
- **`SaveAsFlatDXFEx` is unusable for 2.5D plates with blind features**: build the CNC DXF yourself.
- **Balloons ignore the `Add` point and `Move`**: `SetVertex(1, …)` moves the text.
- **Sheet names are localized**, and "2D Model" stayed English. Pick sheets by section, not by name.

## Where to look in `references/drafts.md`

| Task | Section |
|---|---|
| Sheets, background sheets, iterating the right ones | Draft: a new document has SIX sheets |
| Views, dimensions from code, placement copied from a hand-made layout, tolerances, GD&T, balloons, PDF | Drawing views and dimensions from code |
| Default dimension placement on a plate, title block | Plate drawings |
| Flat pattern, bend table, dimensions between view lines, weld symbols, parts list, assembly drawing, material | Sheet-metal and welded-assembly drawings |
| Plates with partial-depth grooves: CNC DXF and part drawing | Plastic plates with partial-depth grooves |
| Turned parts: section view, leader text, nearly parallel angles, datums on extension lines | Turned-part drawings |

## Reporting findings back

Record what a run confirmed or refuted in `references/drafts.md`, with the date, SE build and how it was
checked. The source is `plugins/solid-edge-draft/skills/solid-edge-draft/` in the `solid-edge-skills`
repository: never edit the installed copy. Add a line to `CHANGELOG.md` and bump `version` in
`plugins/solid-edge-draft/.claude-plugin/plugin.json`.
