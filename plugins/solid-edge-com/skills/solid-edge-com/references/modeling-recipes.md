# Validated modeling recipes

Basics of building geometry by API. Modeling references: `modeling-recipes.md` (basics, sync vs ordered, sketches, revolves, plate DXF), `holes-and-threads.md`, `body-booleans.md`; annular grooves are in the `solid-edge-mold` skill.

## Contents
- Solid modeling that works: sketch + extrude
- Positioned-part workaround (replaces inter-part copy)
- Synchronous vs ordered
- Sketches (`ProfileSets`): who owns them, cleanup, one plane per set, 3D sketches
- Revolved correction features and sections of a surface
- Plate blank with a hole, and its laser DXF
- Inclined hole: an angular plane and a symmetric cut
- Revolve with an inclined axis

## Solid modeling that works: sketch + extrude

**Solid modeling that WORKS (validated recipe).** Model on the **part's own document**
(`app.Documents.Add("SolidEdge.PartDocument")` or `occurrence.OccurrenceDocument`) — this
is standalone and needs **no in-place edit**. Box/`AddBoxByTwoPoints`/`AddBoxByCenter` are
finicky (`DISP_E_TYPEMISMATCH`); use **sketch + extrude**:

```
ProfileSet  = partDoc.ProfileSets.Add()
profile     = ProfileSet.Profiles.Add(partDoc.RefPlanes.Item(1))   // Item(1) = XY plane
Lines2d.AddBy2Points(x1,y1,x2,y2) ×4   (rectangle, METERS, centered on origin)
profile.End(1)                          // 1 = closed profile (required before extrude)
Models.AddFiniteExtrudedProtrusion(1, Profile[] TYPED, side, distMeters)
ProfileSet.Delete()                     // code-made sketch is locked for the user; delete it
```

- `ProfileArray` **must be a typed `SolidEdgePart.Profile[]`** (→ `SAFEARRAY(IDispatch)`);
  `object[]` fails (same lesson as `Face[]`).
- `side` = extrude direction: `1 = igLeft (−normal)`, `2 = igRight (+normal)`, `3 = symmetric`.
- The sketch created in code can't be deleted by the user; in **Synchronous** mode the
  solid doesn't depend on it, so `ProfileSet.Delete()` cleans it up — but it can no-op silently: verify by `ProfileSets.Count` (below).
- **Cylinder (round blank / fixation shaft)**: same recipe, but the profile is one
  `Profile.Circles2d.AddByCenterRadius(x, y, radiusMeters)` instead of the 4 `Lines2d`.
  Extruded **on the block's top plane** (a `RefPlanes.AddParallelByDistance` at the top Z),
  side `2 (+normal)`, it's a **protrusion that unions with the block** — how a grip shaft is
  added on top of a holder. `AddBoxByCenter`/`AddCylinderByCenterAndRadius` primitives stay
  finicky; sketch+extrude of a rectangle or circle is the reliable path for both.
- **Base plane at a Z offset** (to lift the block, or to sketch on the top): make an offset
  plane `RefPlanes.AddParallelByDistance(Item(1), Zmeters, NormalSide=2, …)` and sketch on it;
  the profile's local (0,0) sits on that plane. Hide it (`plane.Visible=false`) rather than
  delete (deleting a construction plane can invalidate downstream ordered features).

## Positioned-part workaround (replaces inter-part copy)

**Positioned-part workaround (replaces inter-part copy).** To place geometry in an
assembly without in-place edit: build the part **standalone** (recipe above),
`partDoc.SaveAs(path)` → `partDoc.Close()`, then
`AssemblyDocument.Occurrences.AddByFilename(path)` → `Occurrence.PutOrigin(x,y,z)`. All
validated. When the part was already built in the assembly's coordinates (mesh → solid), place it
with `PutMatrix(identity, Replace: true)` and nothing moves — the cheapest correct placement there
is. (`Occurrences.AddByTemplate(newPartPath, template)` creates a part in-context —
arg1 is the NEW part's path, arg2 the template — but still does **not** grant in-place edit. The default part
template comes from `Application.GetDefaultTemplatePath(1 /*igPartDocument*/)`.)

## Synchronous vs ordered

**Synchronous vs ordered features (this bites).** The default part template (SE 2023) is
**Synchronous** — `PartDocument.ModelingMode`: `seModelingModeSynchronous=1`,
`seModelingModeOrdered=2`. Feature methods come in two flavors: ordered (`AddFinite`,
`AddFiniteExtrudedProtrusion`, …) and **`AddSync*`**. On a synchronous part an ordered
method *creates the geometry* but the feature **does not appear in the PathFinder** — use
`AddSync`/`AddSyncEx` so it's a real synchronous feature. Branch on `ModelingMode`.

- **Some ordered features have NO sync variant and are a SILENT NO-OP on a sync part**
  (solved 2026-07-15). `Models.AddThickenFeature` (surface→solid thicken) has no
  `AddThickenFeatureSync`; called on a synchronous part it **returns a non-null Model but
  creates no body** (`Models.Count` unchanged, no exception, no `.Status` error — it just
  does nothing). This looks exactly like "ordered and synchronous are mixing" to the user.
  Extruded protrusions happen to auto-convert to sync features; thicken/boolean-heavy ones
  don't. **Fix: for such an op, switch `partDoc.ModelingMode = 2` (ordered) first**, run it,
  and leave it — a **synchronous body with ordered finishing features on top is the normal SE
  model** (the "Ordered" section under "Synchronous" in PathFinder). Detect success by a **new
  body OR the target body's face count increasing** (an ordered thicken may merge straight into
  the existing design body rather than spawn a separate one — then no `Unions.Add` is needed).
  Verify a feature really applied with **`ModelingMode` logged + before/after body face counts**,
  not just `Models.Count` and a non-null return.

## Sketches (`ProfileSets`): who owns them, cleanup, one plane per set, 3D sketches

**Sketches from `ProfileSets` are ORDERED — delete them from code.** `ProfileSets.Add()`
makes an **ordered** profile even inside a synchronous part; once a synchronous feature
consumes it, the leftover ordered sketch is **locked (the user can't delete it in the UI)**.
So always `ProfileSet.Delete()` right after building the feature — the synchronous feature
survives, and no orphan sketch remains. (Cleaner still: make the sketch synchronously via
`Sketches`; reserve ordered sketches for downstream ops like offset/chamfer/round.)

**Who owns the sketch decides whether you delete it** (2026-09-08, from a part the user
could not clean up):

- **Ordered feature, ordered sketch** — the sketch is the feature's own child. *Leave it.*
  Deleting it kills the feature you just built, and the user deleting the feature takes the
  sketch with it. This is the clean case: put sketch-driven cut/revolve features in an
  **ordered** document and there is nothing to clean up.
- **Synchronous feature, ordered sketch** — nobody owns it. You *must* delete it, and it is
  exactly the case where `Delete()` can refuse.
- **Prefer the first.** Rather than building a cleanup mechanism for the second, require the
  ordered environment for the command (and grey the button out elsewhere).

**`ProfileSet.Delete()` can no-op without throwing — verify by count.** A locked sketch does
not raise; the call returns and the sketch is still there. A bare `try { ps.Delete(); } catch {}`
therefore reports success on precisely the failure you care about, and a *silent* catch reports
nothing at all — the first sign is the user's dirty part, with no line in the log. Read
`doc.ProfileSets.Count` before and after and log loudly when it did not drop.

**Cleaning up after an ordered feature: hide the `Profile`, not the `ProfileSet`.** A sketch
consumed by an ordered feature stays in the tree — correctly, it belongs to the feature — but on
screen it is a knot of black curves sitting on the geometry, and **`ProfileSet` has no `Visible`
property at all** (checked in the typelib dump, SE 223), so the user cannot switch it off from
the UI either. What does have `Visible` is the **`Profile`** inside it, and that is what draws.
So after the feature succeeds: set `profile.Visible = false` first — it is the only step that
fixes what the user actually sees — and only then try `ProfileSet.Delete()`.

**`SetAxisOfRevolution` leaves a `RefAxis` behind, and it draws too.** It is a document object in
its own right, not just the construction line in your sketch, and it carries its own `Visible`.
Hiding the profile alone still leaves that stroke on screen. Hide both.

**Verify a cleanup deletion two ways, not one.** After deleting a sketch a feature consumed,
check (a) that the collection actually shrank — `Delete()` on a consumed ordered sketch tends to
refuse *without throwing* — and (b) that the **feature is still there**, by body face count.
Without (b), a delete that took the feature with it would be logged as `CREATED ✓` over a part
with no groove in it.

**A `ProfileSet` takes ONE plane — a second `Profiles.Add` on a DIFFERENT plane returns `E_FAIL`.**
Confirmed on a real part (2026-09-08) by breaking it: a routine that probed three base planes
was "optimised" to reuse a single probe set, one profile per plane. Plane 1 read fine, planes 2
and 3 threw `E_FAIL`, no plane matched, and the feature silently stopped being created — the
only symptom was two warning lines and zero geometry. **On the SAME plane, several profiles in one
set work** (measured 2026-11-09, `tools/UndoProbe --multifuro set`: `Profiles.Count = 3`, each
`End(1) = 0`) — and it is exactly how the UI builds a multi-hole Hole feature (see "Several holes in
ONE Hole feature" in `holes-and-threads.md`).

So **probe sketches are sketches, and you cannot pool them**. Counting them still matters — one
throwaway `ProfileSet` per base plane, times every item in a batch, is a lot of sketches — but
the answer is to **delete each one right after it answers, and verify**, not to share a set.

**Edges of a 3D sketch DIE after every feature you add (live, 2026-09-24).** Lines of a 3D sketch
are reachable only as topology — `Constructions.Sketch3DFeatures[i].Edges[igQueryAll=1]` →
`Edge.GetEndPoints` (the interop 219 has no 3D-sketch types at all). `RefPlanes.AddNormalToCurve` on
such an edge worked for the FIRST hole; every later call with edges read before it returned
`E_FAIL` — the model recompute invalidated them. Re-read the edge (match by endpoints) right before
each use, or avoid it: for axis-parallel channels a plane `AddParallelByDistance` of the base plane
perpendicular to the channel, at the entry, needs no edge at all (and also serves an entry that is
not on the line) — **but such a hole does NOT follow the sketch** (fixed distance, fixed centre,
fixed depth): the user edits the 3D sketch and the holes stay put.

**Holes that FOLLOW a 3D sketch (associative; measured 2026-10-30, AutoEDM `tools/UndoProbe --assoc`
and `--refrig`, ordered, changing `Line3D.Length` by API).** All 7 holes of a 3-line cooling layout
followed:

- Profile on `RefPlanes.AddNormalToCurve(edge, igCurveStart 14 | igCurveEnd 15, RefPlanes.Item(1),
  igPivotStart 3 | igPivotEnd 4, Missing, Missing)` at the line's tip, with the edge **re-read right
  before** (match by endpoints). The plane's origin IS the tip and the sketch origin lands on it: the
  hole centre is (0, 0), no relation needed. It moves with the tip. Axis-parallel lines work too.
- Depth from plane to plane: `Holes.AddFromTo(Profile, FromFaceOrRefPlane, ToFaceOrRefPlane, HoleData)`
  (threaded: `AddFromToEx(…, HoleData, bPhysicalThread)`), From = the mouth plane, To = the normal
  plane at the far tip. The bottom is always FLAT (drill point: see `holes-and-threads.md`). Overshoot/breakthrough beyond the tip: `RefPlanes.AddParallelByDistance(thatPlane,
  d, side)` — a parallel plane follows its parent. **`AddNormalToCurveAtDistance` does NOT go past the
  tip** (+d goes inward, −d lands on the tip).
- Mouth prolonged to the face (line ends inside the plate): **a face as From does nothing** (planar or
  cylindrical: no material removed, no error). Use a plane parallel to the face at **0 mm** (accepted)
  as From, profile still on the normal plane at the line tip: the mouth stays on the face when the
  line shrinks. A parallel to the normal plane at a fixed distance does not (the mouth leaves the face).
- `Profile.IncludeEdge(line edge)` on that plane → `E_FAIL` (not needed).
- `Line3D.Length = x` (reach it as `PartDocument.Sketches3D.Item(i).Lines3D.Item(j)`, late-bound — the
  interop 219 has no 3D-sketch types) moved the end in most runs but the START in one: read both tips
  back (`Sketch3DFeatures[i].Edges`) instead of assuming which one moved.
- Hide every plane made (`Visible = false`); they are parents of the hole.
- **After `PartDocument.Undo(n)`, `AddNormalToCurve` may refuse the line** (SE 2026, 2026-12-30): `E_FAIL` in the three orientations, although
  the edge still reads with the right tips. **`PartDocument.Recompute()`** and re-reading the edge cures it, with no undo step added;
  `Model.Recompute()` does not. Seen on a copy of a real part (hand-drawn 3D sketch, two bodies), not on a part built only by the API. A
  fallback to a fixed-distance plane hides it: the holes come out right and stop following the sketch. Tell the user when that happens.
- **A plane parallel to a face can be born with no position, status OK** (SE 2026, 2026-12-30): `AddParallelByDistance(face, d, side)` returned
  root (0, 0, 0) and normal Z in the middle of a sequence of holes. Asking again, the other side or a fresh face gave the same;
  `Model.Recompute()` puts it in place (+1 undo step). Always check `GetRootPoint`/`GetNormal`.
- Lines of a 3D sketch made by the API add no undo step of their own: a later `Undo(n)`, with n right, erased them too. A hand-drawn
  sketch lost none, and neither did an API one after the part was saved.

## Revolved correction features and sections of a surface

**Revolved correction features, partial or full (CONFIRMED LIVE 2026-10-10, SE 226).**
`axis = profile.SetAxisOfRevolution(line2d)` → `RevolvedCutouts/RevolvedProtrusions.AddFinite(
profile, axis, igRight(2), planeSide, angleRad)`. For a full turn `planeSide = 2`; for a PARTIAL
revolve put the sketch at the MIDDLE of the arc and use `planeSide = 3` (symmetric) with the total
angle — the rotation sense then cannot be wrong. After the feature: hide the `Profile` AND the
`RefAxis` the call returned (48 chamfers left 48 axis strokes on screen until we did).

**Section of a surface by a plane → revolved body (CONFIRMED LIVE 2026-10-22, SE 223, synchronous part
with NO solid yet, AutoEDM "Eletrodo de interpolação", tools/InterpolationProbe).**
- `Constructions.IntersectionCurves.Add(FaceSet1, FaceSet2)` accepts **one `Face` + one `RefPlane`** —
  that is the only shape that worked. The whole `CopySurface` or its `Body` → `E_INVALIDARG`; any array
  (`object[]`, typed `Face[]`, `object[]{RefPlane}`) → `DISP_E_TYPEMISMATCH`. Loop the faces, one call
  each; the curve's `Edges[1]` + `Edge.GetEndPoints` give the section. A plane through the axis of a
  bore cuts it on BOTH sides: group edges into connected chains and keep the one near your point.
- `Profile.IncludeEdge(edge)` of those edges works (diff the 2D collections — the out-param is empty).
- **Tie every joint with `Relations2d.AddKeypoint`**: with coincident but untied endpoints the
  profile does not close (`End(1|8192) = -103`); tied → `End = 0`. Keypoint indices: line / B-spline
  0/1, arc / elliptical arc 1/2 (`KeypointIndexConstants`, interop.SolidEdgeConstantLib_DISP).
- The revolve: `Models.AddFiniteRevolvedProtrusion(1, Profile[], refAxis, igRight=2, 2π)` — the name
  WITHOUT "Sync" — built the exact body (Ø24 × 10 to 0.001 mm) and the part stayed synchronous.
  `Models.AddFiniteRevolvedProtrusionSync` gave `E_FAIL` in every variant (axis = profile segment or a
  separate construction line, both sides). Same story as `Models.AddFiniteExtrudedProtrusion` in sync.
  The axis can be the profile's own segment on the axis. It returns a `Model` (no `Status`): check
  `Models.Count` and the body range. The revolve CONSUMES the ProfileSet — a later `Delete()` gives
  `RPC_E_DISCONNECTED`, so drop it from your cleanup list instead of reporting a stuck sketch.
- **Transient `Face.ID = 0`**: right after walking `Model.Features[i].Faces` of the source part
  (`GetStyle` + `Faces`), the first `ID` read of a non-planar face returned 0; the next read gave the
  real ID. Read IDs BEFORE such walks and never accept 0.

---

## Plate blank with a hole, and its laser DXF (SE 2023 v223, 2026-10-29)

- Rectangle (4 `Lines2d`, corners tied with `Relations2d.AddKeypoint(l[i], 1, l[i+1], 0)`) + an inner
  `Circles2d` in ONE profile: `End(1)` → **−113**; **`End(1 | 8192)` → 0** (confirmed for a plain
  rectangle + circle). One `AddFiniteExtrudedProtrusion` then makes the plate with the hole; check
  `Body.Volume` against L·W·T − ΣπD²/4·T (matched to 0.1 mm³). The returned object is the MODEL —
  the feature is `model.ExtrudedProtrusions.Item(Count)`.
- **DXF of the outline from a plain `.par` (no sheet metal needed):**
  `Models.SaveAsFlatDXFEx(path, topFace, edgeAlongX, vertexAtOrigin, false)`. Pick the face whose
  `GetRange` has min z = max z = thickness, the edge of that face lying on y = 0, and its vertex at
  (0,0) (`Vertex.GetPointData(ref double[3])`). Output: mm, 1:1, `LINE`s on layer `OUTER_LOOP`,
  holes as `CIRCLE` on `INTERIOR_LOOPS` — clean for laser CAM.
- **`SaveAsFlatDXFEx` only works on the ACTIVE document.** On a part that is open but not active
  it writes a valid DXF with **zero entities**, no exception. `partDoc.Activate()` first, and
  verify the file has entities.

**Batch laser DXF of an assembly's plates (39 plates, SE 223, 2026-11-12/13):**
- Face = the LARGEST planar face (a chamfered/countersunk side has less area, so the clean side wins and
  the DXF shows the real hole); edge = its longest straight edge (`Edge.Geometry.Type == igLine 167551109`);
  vertex = that edge's `StartVertex`. A `.psm` flattens by the same call (bend lines come out on layers
  `UP_CENTERLINES` / `DOWN_CENTERLINES`); formed features of a part (embosses) come out on `DOWN_FEATURES`.
- **A disc (outline and holes all circles) cannot go through `SaveAsFlatDXFEx`:** the face and the whole body
  have NO vertex, and a null vertex is refused — PowerShell `$null` / `DBNull` don't convert, the AutoEDM
  bridge's `{"nulo":true}` gives `DISP_E_TYPEMISMATCH`. Workaround that worked: write the DXF yourself —
  for each edge of the face `Circle.GetCircleData(ref center[3], ref axis[3], out radius)`, project the
  centres on the face plane (axis of the outer circle = normal), `CIRCLE` on `OUTER_LOOP` (largest) and
  `INTERIOR_LOOPS`, mm, origin at the outer centre.
- Thickness for the file name/title: the envelope's smallest side fails on a plate with an emboss (one part:
  6.2 for a 1.2 sheet). Use `Body.Volume / largest planar face area`, and keep the envelope value when the
  two differ by < 0.5 mm (a 6 mm disc with chamfered edges gives 5.8 by volume).
- **The extension does not tell the document type:** one `.par` read `Type = 4` (sheet metal).
- **A sheet bent and modelled as a plain part (`.par`, no sheet-metal features) cannot be flattened** — no
  flat pattern exists. Spot it by mean thickness `2 × Volume / total face area` (≈ 1.13 mm) far below the
  smallest envelope side (20 mm) (two profiles and a box here). Report it; don't export.
- Post-processing the DXF to drop chamfer circles (the larger of two concentric circles): never touch
  `OUTER_LOOP` — a disc with a centred hole lost its Ø200 outline to that rule.

## Inclined hole: an angular plane and a symmetric cut

Measured on SE 2023, 2026-12-10, ORDERED, on a scratch plate 80 × 40 × 10 centred on the origin.

1. **Angular plane:** `RefPlanes.AddAngularByAngle(RefPlanes.Item(1), 1.0471975512, 2 /*igNormalSide*/,
   RefPlanes.Item(2), 3 /*igPivotStart*/)`.
   - The pivot can be a second reference **plane**: the plane turns about its intersection line with the parent.
   - The angle is in **radians**.
   - Result: `GetNormal` = (0.866, 0, 0.5), so 60° from Z; `GetRootPoint` = origin.
2. **Sketch:** `ProfileSets.Add` → `Profiles.Add(plane)` → `Circles2d.AddByCenterRadius(0, 0, 0.003)` → `End(1)`.
3. **Cut:** `ExtrudedCutouts.AddFinite(profile, 1 /*ProfileSide*/, 3 /*igSymmetric*/, 0.1)`.
   - `Status` = `igFeatureOK`.
   - It left one cylinder face with elliptic mouths on both plate faces.

## Revolve with an inclined axis

**Revolve with an INCLINED axis needs the profile corners tied (CONFIRMED LIVE 2026-10-29, SE 223,
ordered part, BOM_Manager Check Mold submarine tunnel).** A cone whose axis is parallel to a sketch
axis revolves fine with four `Lines2d.AddBy2Points` sharing endpoint values (`End` = −103 and the body
is still built). The SAME cone rotated 40° in the sketch: `Models.AddFiniteRevolvedProtrusion` returns,
throws nothing, and creates NO body (`Models.Count` unchanged) — with `End(1)` and `End(61)` alike.
Tying every joint with `profile.Relations2d.AddKeypoint(line[i], 1, line[i+1], 0)` → `End` = 0 and the
exact volume (73.30 mm³). Extrusions tolerate the untied profile; revolves of inclined sections do not.
Tie the corners always — it costs nothing — and keep checking `Models.Count` + volume after the call.
