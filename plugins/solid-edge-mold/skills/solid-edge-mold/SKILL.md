---
name: solid-edge-mold
description: >
  Plastic injection mold features in Solid Edge (2023/2026) through COM: EDM electrodes (copy the burn surface,
  patch the side gaps, stitch, extend the rim, attach to the electrode block, offset by the spark GAP, unite),
  inter-part copy in context, and annular grooves (O-ring housings, snap-ring grooves, reliefs) associative to
  the edge in ordered and synchronous parts, and closing through pockets and inclined holes before wire EDM
  (flat bottoms, vertical wire start hole). Use whenever the task is an electrode, an EDM burn, a cavity or
  core detail, an O-ring or seal groove, a wire-EDM preparation, or any mold-making automation in Solid Edge — also
  in Portuguese ("eletrodo", "eletroerosão", "GAP de faísca", "superfície de queima", "alojamento de o'ring",
  "canal de anel", "fechar alojamento", "passagem do fio", "cavidade", "macho").
---

# Solid Edge mold features: EDM electrodes and annular grooves

This skill covers **mold-making features**. It sits on top of `solid-edge-com`, which holds the rules every call
here depends on (connecting, metres, typed SAFEARRAYs, sync vs ordered, feature status, never guessing a
signature). **Load `solid-edge-com` first** if it is not already in context; surface and boolean signatures are
in its `references/surfaces-and-booleans.md` and `references/body-booleans.md`.

Use mold terminology as the toolroom does: cavity, core, gate, runner, ejector, draft angle, spark GAP.

## Rules that cost a failed feature

- **Never fall back to the other modeling mode's method.** `AddFinite*` (ordered) in a synchronous part, or the
  reverse, leaves an orphan or a failed feature. Declare the environment; do not switch it.
- **A failed feature stays in the tree, and deleting it can disconnect the document proxy**
  (`RPC_E_DISCONNECTED`). Put the known-good shape first and abort the loop on the first disconnect.
- **`Profile.End(criteria)` returns a status**: log it; ignoring it is how an invalid profile goes unnoticed.
- **The groove must be associative to the edge**, or the first synchronous edit destroys it.
- **Shaft or bore? Ask the face**, not the body's bounding box.
- **`ProfileSide` is not deducible from outside**: try `igRight`, then `igLeft`, and prove each by counting faces.
- **Inter-part copy works only in context**; the electrode route that needs no in-place edit is in
  `references/edm-electrode.md` (✅ 2026-10-19).
- **The GAP offset is `Model.FaceOffsets`** (not `FaceMoves`, corrected 2026-07-17), done in ordered mode after
  the surface is attached to the block.

## Where to look

| Task | Read |
|---|---|
| Electrode: burn-surface copy, patch, stitch, extend, attach, GAP offset, what really unites | `references/edm-electrode.md` |
| O-ring housings, snap-ring grooves, reliefs; sketch plane, overshoot, proving the cut | `references/annular-grooves.md` |
| Closing through pockets and inclined holes for wire EDM, flat bottoms, the vertical wire start hole | `references/wire-pocket-close.md` |

## Reporting findings back

Record what a run confirmed or refuted in the matching reference, with the date, SE build and how it was
checked. The source is `plugins/solid-edge-mold/skills/solid-edge-mold/` in the `solid-edge-skills` repository:
never edit the installed copy. Add a line to `CHANGELOG.md` and bump `version` in
`plugins/solid-edge-mold/.claude-plugin/plugin.json`.
