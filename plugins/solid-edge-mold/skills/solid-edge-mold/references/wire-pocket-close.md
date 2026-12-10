# Closing through pockets and holes for wire EDM

Before a plate goes to wire EDM, the toolroom closes the through pockets and holes that the wire must not see
(insert pockets, ejector holes) and leaves one small vertical **start hole** for the wire. This page gives the
process rules a mold designer applied by hand, and the COM route that reproduced them. The route was proven in the
AutoEDM "Fechar alojamento" button (SE 2023, ORDERED, 2026-12-09/10), on copies of process parts and on the
designer's own part, and the designer approved the result.

COM signatures and their evidence are in `solid-edge-com`:
- the `Thickens` and `DeleteFaces` route: `references/surfaces-and-booleans.md` and `references/body-booleans.md`;
- the surface plug and `ReplaceFaces`: `references/surfaces-and-booleans.md`, section "Plugging a hole with surfaces;
  a face replaced by a plane".

## Process rules (from the designer)

- **The wire is vertical: it runs along the plate thickness, never along an inclined hole's axis.** Drilling
  vertical is easier than drilling inclined.
- **A closed pocket keeps its chamfer**, and **a tapered (conical) wall ends in a FLAT bottom** at each mouth.
  The bottom must not grow into the neighbouring countersink.
- **Inclined hole:**
  - the wire goes through the overlap of the two mouths seen along the plate thickness, at the overlap's centre;
  - when the mouths do not overlap, or the wanted wire Ø does not fit in the overlap, the wire is drilled
    **between the two mouths** (midway along the hole axis), straight through the whole plate, cutting steel.
    The designer wants this; it is not an error.
- The wire hole must come out **through**: a hole that stops at the bottom face leaves a skin the wire cannot pass.

## Route that worked

**Pocket or hole parallel to X, Y or Z:**
1. `Thickens.Add` 1 mm on the walls, so the band merges with the body.
2. `DeleteFaces` of the inner faces only: SE heals and closes the void, and the chamfer stays.
3. Conical caps: `ReplaceFaces.Add(cap, RefPlane)` with a plane parallel to the base at the mouth level.
   Deleting the caps instead extends the countersink.
4. Wire hole: from the mouth, deeper than the plate so it comes out through.

**Inclined hole:** `DeleteFaces` fails here, because the band's mouth is an ellipse.
1. Plug it with surfaces: `SurfaceByBoundaries` on each mouth, `CopySurfaces` of the wall, `StitchSurfaces` (check
   `IsSolid`), then `Unions.Add`.
2. Replace each curved plug disk with a plane at the inner level.
3. Drill the vertical wire hole.

**Which axis is "vertical":** the principal axis along which both mouth edges are flattest, that is, the axis of
the faces they lie on. Two other choices failed:
- the body's thinnest side failed, because `Body.GetRange` was loose by 4.8 mm;
- the principal axis nearest the hole axis is wrong for holes tilted more than 45°.

## Traps met on the way

- **Use `GetExactRange` for the body when the wire runs through the whole plate.** With the loose range, the hole
  started 4.8 mm in the air.
- **Prove the wire hole with a point that is inside steel.** Use the middle of the closed hole, not "1 mm from the
  start".
- **Deleting a wrong-side hole can delete its sketch plane** (`RPC_E_DISCONNECTED`). Rebuild the plane before
  retrying the other side.
- **Feature names must be unique** (`0x807B003F`). Number past the highest existing name, because the command runs
  more than once on a part.
