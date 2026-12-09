---
name: solid-edge-mesh
description: >
  Reverse engineering of meshes (STL, scans, facet bodies) into Solid Edge (2023/2026) solids through COM: reading
  the triangles, sectioning a mesh (CreateSectionSketches), welding a triangle soup, writing a surface recogniser
  (plane, cylinder, cone, torus, sphere, fillets), mesh → solid by prismatic bands plus boundary corrections,
  choosing the extrusion direction, band steps and hairline gaps, batch conversion into one assembly, and
  verifying the solid by geometric deviation. Use whenever the task turns a mesh or scan into a parametric
  part in Solid Edge, or reads facets from SE — also in Portuguese ("malha", "engenharia reversa",
  "converter STL", "reconhecer superfícies", "escaneamento").
---

# Solid Edge mesh → solid (reverse engineering)

This skill covers **turning a mesh into a solid**. It sits on top of `solid-edge-com`, which holds the rules every
call here depends on (connecting, metres, typed SAFEARRAYs, never guessing a signature). **Load `solid-edge-com`
first** if it is not already in context; modeling recipes (sketch, extrude, revolve, sync vs ordered) are there.

Everything is in `references/mesh-reverse.md`.

## The asymmetry that decides the design

SE **reads** a mesh well and **fits** almost nothing for you: the recogniser is your code. Read the facets, find
the surfaces yourself, then build the solid with ordinary features and check it against the mesh.

## Rules that cost a red test or a wrong solid

- **`Body.Faces` is inaccessible on a facet body.** Read the triangles with `Body.GetFacetData` (works on facet
  bodies and B-rep solids alike), in **metres**, and ask for `Normals` and `FaceIDs` too. `Points` is a
  triangle soup: 3 vertices per facet, no index buffer.
- **`CreateSectionSketches` fails with `DISP_E_TYPEMISMATCH` because of the caller**: pass typed SAFEARRAYs,
  never `object[]`.
- **Segment by crease BEFORE fitting**, never after; a curved surface fits inside a planarity tolerance in
  pieces.
- **Always report the RMS of each fit, in mm.** Without it a fit is a guess.
- **Weld tolerance scales with the part** (`bbox diagonal × 1e-6`, floored).
- **`RefPlane.Normal` is not readable**: get the plane frame another way.
- **Never section a mesh exactly at a vertex height.**
- **Draw closed extrusion profiles counter-clockwise in SKETCH coordinates.**
- **Forecast the solid against the mesh by points before building**, and **verify by deviation both ways**,
  not by volume.
- **Recognise a fillet as a hypothesis between two known faces**, not as a free fit; know when to stop.

## Where to look in `references/mesh-reverse.md`

| Task | Section |
|---|---|
| Reading facets, units, what fails on a facet body | Reading the triangles |
| Sectioning a mesh | `CreateSectionSketches` — the lever, and the trap |
| Recogniser design and fitting recipes (plane, cylinder) | Writing the recogniser; Welding a triangle soup |
| Cone, torus, sphere, mixed regions | Beyond plane and cylinder |
| Building the solid, profile orientation, verification | Mesh → solid; Second real body |
| Many bodies into one assembly | Batch conversion |
| Extrusion direction, forecasting, band steps, hairline gaps | Choosing the extrusion direction; Band steps |

## Reporting findings back

Record what a run confirmed or refuted in `references/mesh-reverse.md`, with the date, SE build and how it was
checked. The source is `plugins/solid-edge-mesh/skills/solid-edge-mesh/` in the `solid-edge-skills`
repository: never edit the installed copy. Add a line to `CHANGELOG.md` and bump `version` in
`plugins/solid-edge-mesh/.claude-plugin/plugin.json`.
