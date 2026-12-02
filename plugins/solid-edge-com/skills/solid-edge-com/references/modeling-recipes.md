# Validated modeling recipes

## Contents
- Solid modeling that works: sketch + extrude
- Positioned-part workaround (replaces inter-part copy)
- Synchronous vs ordered
- Sketches (`ProfileSets`): who owns them, cleanup, one plane per set, 3D sketches
- Holes: fixation holes, identical-hole groups, several holes in one feature
- Annular grooves (O-ring housings, snap-ring grooves, reliefs)
- Threaded holes and physical threads
- Revolved correction features and sections of a surface
- Plate blank with a hole, and its laser DXF
- Subtracting a copied part body from a design body (the "electrode = block − cavity" boolean)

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
  solid doesn't depend on it, so `ProfileSet.Delete()` cleans it up.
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
arg1 is the NEW part's path, arg2 the template — but still does **not** grant in-place edit.)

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
ONE Hole feature" below).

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
  plane at the far tip. Overshoot/breakthrough beyond the tip: `RefPlanes.AddParallelByDistance(thatPlane,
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

## Holes: fixation holes, identical-hole groups, several holes in one feature

**Fixation holes (validated recipe).** Mark centers with **`Profile.Holes2d.Add(x,y)`** —
NOT `Circles2d` (a plain circle makes the hole feature create **zero holes, with no error**).
Then `HoleData = PartDocument.HoleDataCollection.Add(HoleType, DiameterMeters, …)` with
`HoleType = igRegularHole (33)`; and on a synchronous part
`Model.Holes.AddSync(1, Profile[] TYPED, ProfilePlaneSide, ExtentType, depthMeters, HoleData)`
with `ExtentType = igFinite (13)` for a **blind** hole (ordered part → `AddFinite(Profile,
side, depth, HoleData)`). Then delete the ProfileSet. **One `Holes2d.Add` per profile** —
two centers in one profile yields only **one** hole.

**Identical holes as ONE editable group — SYNCHRONOUS (PROVED 2026-11-09).** In synchronous the UI's
"several holes in one Hole command" is NOT a pattern and NOT a `FeatureGroup`: the recorder showed
`Model.Holes` +2 (one Hole feature per hole), `Model.HoleGeometries` +2, two `ProfileSet`s of ONE
profile each, `FeatureGroups` unchanged — and **both holes pointing to the SAME `HoleData`**
(`HoleData_2`). Sharing the HoleData IS the group: the PathFinder shows them grouped, editing one edits
all, and "Separar" (detach) gives one hole its own HoleData. API (AutoEDM `tools/UndoProbe --furosync
sets`, confirmed in the PathFinder by the user; CONFIRMED LIVE in the AutoEDM Criar Base button 2026-11-09 —
grouped dowel pins with drill point and chamfer, temp sketches deleted by name, nothing left behind):

```
hd    = HoleDataCollection.Add(…21 params…, IgnoreSavedDefaultValues = true)   // ONE for the group
for each hole: ps_i = ProfileSets.Add(); prof_i = ps_i.Profiles.Add(plane)
               prof_i.Holes2d.Add(x, y); prof_i.End(1)
Holes.AddSync(n, Profile[] TYPED {prof_1 … prof_n}, side, igFinite 13, depthMeters, hd)
// returns ONE Hole (the first); Model.Holes grows by n; then delete the ProfileSets (synchronous)
```

Drill point and entry chamfer go on that ONE HoleData and so apply to the whole group (measured with
`--furosync sets --pino`, read back from both holes): `Add` param 6 `BottomAngle` = 118 (DEGREES) + param
13 `VBottomDimType` = 145 (`igVBottomDimToFlat`, depth measured to the shoulder), and
`hd.SetStartChamfer(1, setbackMeters, angleDegrees)` before `AddSync` → both holes `BottomAngle 118`,
`GetStartChamfer` = on, 0.4 mm × 45°.
The same profiles in ONE `ProfileSet` also cut both. Separate `AddSync(1, …)` calls, each with its own
HoleData, give n LOOSE holes (what the AutoEDM Criar Base did before). As always after `AddSync`,
re-read `app.ActiveDocument` before the next call (the part proxy disconnects). In ORDERED use the
pattern recipe below instead.

**Which sketch for a synchronous hole — measured 2026-11-09 (`--furosync sets|rascunho`).**
`ProfileSets.Add()` makes an ORDERED sketch even in a synchronous part; left behind, it shows outside
"Sketches/Rascunhos" and the user cannot delete it. Still, it is the RIGHT route:

| | temp `ProfileSets.Add()` + `AddSync` + delete it | `Sketches.AddByPlane` (synchronous sketch) |
|---|---|---|
| holes, shared HoleData | 2/2, yes | 2/2, yes — only with ONE sketch per hole (`Sketch.Profiles.Add` → `E_FAIL`; 2 holes in one `Sketch.Profile` → `AddSync` `E_FAIL`) |
| undo (`UndoTransactionCount`) | 4 → 12 → **12** after the delete | 4 → **0** (stack emptied) |
| left in the part | only the n `ProfileSet`s SE makes for the holes (1 profile each) — same as a hand-made Hole | the same, PLUS n visible sketches |

`AddSync` itself adds n internal `ProfileSet`s (one profile each); a hand-made hole leaves exactly the
same. Delete YOUR temp sets **by name from a re-read `app.ActiveDocument`**: the `ProfileSet` proxies die
with the part proxy after `AddSync`, and `Delete()` through them is not reliable (the leftover sketch the
user saw). Record `ps.Name` before the hole, then find it in `doc.ProfileSets` and delete; check the count.

**Several holes in ONE Hole feature (ordered; how the UI does it — PROVED 2026-11-09).** The
Hole command with N circles is NOT a Hole with N `Holes2d`: the recorder (AutoEDM
`se_gravador_iniciar/gravar`) on a 3-hole Hole made by hand showed a feature of type
`igUserDefinedPatternFeatureObject (-1468087919)`, listed in `Model.UserDefinedPatterns` (NOT in
`Model.Holes`), with 3 `Model.HoleGeometries` and ONE `ProfileSet` holding **3 Profiles, one hole
each**. The API recipe that reproduces it (AutoEDM `tools/UndoProbe --multifuro padrao-manual` /
`padrao-preso` / `botao`, throwaway parts; CONFIRMED LIVE in the "Alívio de extratores" button on a real mold
plate, MD-15428, 2026-11-09):

```
ps      = doc.ProfileSets.Add()
for each centre:  prof_i = ps.Profiles.Add(plane)        // same set, same plane
                  prof_i.Holes2d.Add(x, y)               // ONE hole per profile
                  (optional: IncludeEdge(mouth edge) → ToggleConstruction → Relations2d.AddConcentric(hole2d, circle))
                  prof_i.End(1)                          // 0
seed    = Model.Holes.AddFinite(prof_1, side, depth, HoleData)
udp     = Model.UserDefinedPatterns.AddByProfiles(N, Profile[] TYPED {prof_1 … prof_N}, seed)
          // InvokeMember; the seed's OWN profile goes in the array too
```

Result: `udp.Status` OK, `NumberInputFeatures = N`, N holes in the body, **one** item in the tree (the
seed is absorbed: it becomes the pattern, exactly like the UI feature); name it via `udp.Name`.
With the concentric relation each hole **follows** its parent hole: moving the parent's `Hole2d`
(`hole.Profile.Holes2d.Item(1).SetCenterPoint`) + `Model.Recompute()` moved the pattern hole with it.
What does NOT work (all measured):

- N `Holes2d` in ONE profile: **any** `Profile.End(…)` (0, 1, 8193, 524288) collapses `Holes2d.Count`
  3 → 1 and only one hole is cut; with no `End` the hole is born `igFeatureFailed` with 0 faces.
- One set with N profiles + `Holes.AddFinite(prof_1)` alone: only prof_1 is cut (1 of 3).
- `AddByProfiles` with only the OTHER positions (seed's profile left out), one `ProfileSet` each:
  without relations the pattern is born OK but EMPTY (0 faces, body reads `E_FAIL`); **with
  IncludeEdge + AddConcentric in those profiles it CRASHED Solid Edge** (native, no exception — the
  process just closed, unsaved work lost; MD-15428, 2026-11-09 10:22). Never test this API on the
  user's model: use a throwaway part.
- `Hole.Faces(igQueryAll)` of a grouped feature can list only one hole's faces: verify a multi-hole
  feature by scanning the BODY (a cylinder of the relief Ø centred on each hole).

## Annular grooves (O-ring housings, snap-ring grooves, reliefs)

**Annular grooves (O-ring housings, snap-ring grooves, reliefs) — one recipe covers all three
placements.** A groove in a flat face, a groove around a shaft and a groove inside a bore look
like three different features, but every one of them is *a rectangle revolved 360° about the
same axis*. Only where the rectangle sits changes (radial offset and axial position), so build
one modeling path and three ways to place four points — not three feature paths to maintain.

```
axisDir  = unit vector of the groove axis (from the circular edge's degenerate GetRange span)
plane    = a sketch plane CONTAINING that axis     (find/verify it with the profile frame, below)
frame    = ProfilePlaneFrame.Discover(profile)     (Convert2DCoordinate ×3)
radial   = normalize(cross(frame.Normal, axisDir)) (which sign does not matter — it revolves)
P(a, r)  = axisPoint + axisDir*(a - axisPoint·axisDir) + radial*r
           → Convert3DCoordinate → Lines2d.AddBy2Points ×4
axisLine = Lines2d along the axis → ToggleConstruction → SetAxisOfRevolution → RefAxis
profile.End(igProfileClosed|Single|NoSelfIntersect|RefAxisRequired|NoRefAxisIntersect = 61)
RevolvedCutouts.AddFiniteMulti[Sync](1, SolidEdgePart.Profile[], refAxis, Type.Missing, Type.Missing)
ProfileSet.Delete()                                  // ALWAYS — see the ordered-sketch rule above
```

- **`Profile.End(criteria)` RETURNS a status** — log it. Discarding it is how an invalid profile
  turns into a mute `E_FAIL` three calls later. Ask for the revolve criteria (61), not just
  `igProfileClosed`: the axis requirement is part of what makes SE bind the RefAxis to the
  profile. Caveat from the field: `ProfileValidationStatus` only declares `0` (valid) and `−1`
  (invalid), but a real `End(61)` returned **−104** on a profile that then cut perfectly. Treat
  the value as a diagnostic to log, **not** as a gate to abort on.
- **What actually cuts the groove (confirmed on a real part, ordered, 2026-09-04):**
  `RevolvedCutouts.AddFiniteMulti(1, SolidEdgePart.Profile[], refAxis, Type.Missing, Type.Missing)`
  — the MULTI form, with the **angle OMITTED**. Two things had to be right at once:
  the typed `Profile[]` (an `object[]` marshals as SAFEARRAY(VARIANT); SE wants
  SAFEARRAY(IDispatch)), and letting SE default the angle. **Passing 2π explicitly returns
  `E_FAIL`**, and so does the single-profile `AddFinite[Sync](profile, refAxis, ProfileSide, …)`
  in every shape tried (both sides, both modes, several parts). A closed profile has no side to
  pick, which is probably why the form that demands one is the one that refuses.
- **NEVER fall back to the other modeling mode's method.** Calling `AddFinite*` (ordered) on a
  synchronous part does not fail cleanly — SE creates the sketch and the feature in the *other*
  environment, and the user ends up with a feature they cannot delete. Read
  `PartDocument.ModelingMode` (sync=1, ordered=2) and use only that mode's family; if it refuses,
  say so and let the user decide to switch the document. A "fallback" that dirties the user's
  part is not a fallback.
- **A failed attempt is expensive.** Deleting the failed feature SE left in the tree can
  disconnect the document proxy (`RPC_E_DISCONNECTED`), after which every remaining attempt in
  the loop fails the same way. Order the attempts so the known-good shape is FIRST, and abort the
  loop on the first disconnect instead of logging noise.
- **Fallback that reuses only proven calls**: build the groove as a BODY and subtract it —
  `Models.AddFiniteRevolvedProtrusion[Sync](1, Profile[], refAxis, ProfilePlaneSide, 2π)`
  (`ProfilePlaneSide` is NOT optional here) then
  `Model.BooleanFeatures.Add(1, SolidEdgePart.Model[], seBooleanSubtract=2, Type.Missing)` —
  the same boolean that unites the burn surface to the block. Delete the ring body if the
  boolean fails, or the part is left with a stray solid.

- **The groove must be ASSOCIATIVE to the edge, or the first sync edit destroys it** (Carlos,
  2026-09-21: "apesar do recurso ser ordenado, não existe vínculo do esboço com o modelo"). The
  recipe below — base plane / `AddParallelByDistance` at a measured distance, four lines at
  absolute coordinates — produces a groove that is correct *when created* and has **no reference
  to the part at all**. Move or resize the hole in synchronous and the ordered groove stays where
  it was. Being ordered only gave the sketch an owner; it gave it no parents.
  - **Plane from the edge (CONFIRMED LIVE 2026-09-21, first try, ordered part, face groove on a
    Ø20 cylinder top: plane origin landed ON the edge at (10,0,20), normal (0,1,0), axis inside it,
    cut `igFeatureOK`, faces 3→7).** A plane normal to a
    circle at a point of that circle *contains the circle's axis* — exactly the plane a revolve
    needs. `RefPlanes.AddNormalToCurve(Curve=edge, PlanePoint=igCurveStart(14),
    OrientationPlaneOrPivot=<base plane>, PivotOrigin=igPivotStart(3), [Local], [ParentCurve])`
    (signature from the typelib dump + `Interop.SolidEdge` reflection; the orientation plane only
    decides the sketch X direction — `RefPlanes.Item(1)` was accepted first; keep 2..3 as fallback).
    Whether the groove then FOLLOWS an edit is a separate check (below) — creation succeeding
    proves the plane is built from the edge, not that SE re-solves it on every edit. **Checked
    live the same day: MOVING the cylinder → the groove followed ✓; changing its Ø → the groove
    went eccentric ✗** (the sketch rides rigidly on the edge point, which leaves the axis). Verify with the profile frame that the
    axis lies in it, as always. Sketch coordinates are local to the plane, so the groove now
    moves **rigidly** with that point of the edge. Fall back to the loose plane only with a loud
    "NOT associative" warning.
  - **Still open: diameter changes.** Rigid-with-a-point is not enough when the hole's Ø changes —
    the drawn axis line stays at the old radius from the plane point. The fix is to
    `Profile.IncludeEdge(edge)` (projects the circle as its diameter segment) and constrain to it
    with `Relations2d` (`AddPointOn`, `AddKeypoint`, `AddPerpendicular`, `AddColinear` — all
    `(Object, Int32 keypointIndex, …)`, reflection 2026-09-21). Keypoint indices ARE in the interop
    (`SolidEdgeConstants.KeypointIndexConstants`, reflection): `igLineStart=0`, `igLineEnd=1`,
    `igLineMiddle=2`, `igCircleCenter=0`, `igArcStart=1`, `igArcEnd=2`. Confirmed LIVE that the
    rigid anchor alone FAILS on a Ø change (2026-09-21: groove went eccentric).
    Implemented next (NOT YET CONFIRMED LIVE): the included circle shows edge-on as a Ø-long
    segment whose MIDDLE is on the axis → construction line L drawn on it + `AddColinear(L, proj)`
    (axial), `AddPointOn(proj, igLineMiddle, axisLine)` (radial), and
    `Relations2d.AddSet(n, ref Line2d[] {4 rect lines, axis, L})` so the whole profile moves as a
    rigid body with the axis — concentric, same radii (a new Ø wants a new ring anyway).
  - **`Profile.IncludeEdge` TRAP (live, 2026-09-21):** the call succeeds and really puts the edge
    in the sketch, but its `[opt][out] Geometry2d` comes back **empty** (by-ref `ParameterModifier`
    and all). Code that trusted the out-param bailed out before `ToggleConstruction`, the included
    edge stayed as profile geometry, the revolve came back `Status` failed, and deleting that
    feature disconnected the document (`RPC_E_DISCONNECTED`) — every later call died with it.
    Rules: find what an include/project added by **diffing the profile's 2D collections**
    (`Lines2d`, `Arcs2d`, `Circles2d`, … by COM identity), never by the out-param; and **before
    the feature call, count the non-construction elements** (`IsConstructionElement`) — if it is
    not exactly the contour you drew, delete everything the anchoring added and cut without it.
    Anything you add to a sketch that is about to become a feature is a way to lose the feature.
  - **Rigid-set shortcut FAILED live (2026-09-21).** `AddColinear(L, proj)` + `AddPointOn(proj,
    igLineMiddle, axis)` + `Relations2d.AddSet(n, Line2d[])` were all accepted (no error, 3/3) and the
    cut was fine — but after a Ø change the sketch stayed on the OLD centre, and when the user
    constrained it by hand the rectangle fell apart ("Elementos desconectados" ×4, "vários perfis
    abertos"). Two lessons: (1) **lines drawn end-to-end by coordinates are NOT connected** — without
    `AddKeypoint(line_i, igLineEnd, line_j, igLineStart)` at every corner, the first solver move opens
    the profile; (2) `AddSet` does not act as a rigid body you can drag by one member. Next attempt
    (not yet confirmed): a FULLY DEFINED sketch — 4 corner keypoints, sides `AddParallel`/
    `AddPerpendicular` to the axis line, axis `AddPerpendicular` to the included edge + its middle on
    the axis, and driving dimensions (`Dimensions.Constraint = true`, then
    `AddDistanceBetweenObjects(obj1, x1,y1,0,false, obj2, x2,y2,0,false)`, 2D sketch metres) for inner/
    outer radius from the axis and axial position from the edge. Log `ProfileSet.IsUnderDefined`.
  - **That failed too (live, 2026-09-21), and it taught the real lesson.** 10/10 relations took and
    `End` returned 0 for the first time, but both `AddDistanceBetweenObjects` dimensions were BORN
    at 7.15 mm (expected 5.017 / 8.717) — the pick points made SE measure something else — and since
    they were driving, the solver bent the groove to the wrong Ø. Worse: the user then constrained
    the sketch BY HAND and it still left the axis on a Ø change. **So the revolve approach itself is
    the problem:** its sketch must lie in a plane containing the axis, and the only such plane you can
    tie to the edge (`AddNormalToCurve`) has its origin ON the edge, which moves (and can re-orient)
    when Ø changes. No constraint inside the sketch fixes a plane that moves wrongly.
  - **Pivot (implemented, NOT YET CONFIRMED LIVE): annulus + extruded cutout.** Sketch on a plane
    PERPENDICULAR to the axis tied to a planar face the edge touches (`Edge.GetFaces` → the planar
    face whose normal ∥ axis; sketch on the face itself, or `RefPlanes.AddParallelByDistance(face,
    d, side)`). There `IncludeEdge` yields a circle; two `Circles2d` + `Relations2d.AddConcentric`
    to it + `Dimensions.AddCircularDiameter` (measures the circle itself — no pick points) +
    `ExtrudedCutouts.AddFiniteMulti(1, Profile[], side, depth)`. Same rectangular section for face,
    shaft and bore grooves; concentricity is the one thing the concentric relation guarantees.
    **Prefer the modeling a human would draw over clever constraint tricks.**
    First live run: it never ran — `Edge.GetFaces(ref 0, ref object[0])` (the SharpCornerProbe
    pattern) threw `DISP_E_TYPEMISMATCH` on a circular edge, and the code silently fell back to the
    revolve, so the user saw the old failure and blamed the new approach. **When a new path has a
    fallback, log loudly that the fallback ran — and don't depend on an unproven marshal for the
    entry condition:** the planar face is now the one the user clicked (face groove) or found by
    bounding box among `Body.Faces[igQueryAll]` (normal ∥ axis, on the edge plane, covering the
    circle); `GetFaces` is last resort.
    Second live run: sketch PERFECT (circle included, 2/2 concentric, both Ø dims born right,
    `IsUnderDefined = False`) — yet `ExtrudedCutouts.AddFiniteMulti` came back `igFeatureFailed`,
    with side 1, and again with symmetric (3), so it was not the direction. `Profile.End(1|8)`
    had returned **−113**. **An annulus is a NESTED profile: pass `igProfileAllowNested = 8192`**
    (`ProfileValidationType`: Closed 1, Single 4, NoSelfIntersect 8, RefAxisRequired 16,
    NoRefAxisIntersect 32, AllowNested 8192, AllowPointsAsProfiles 524288). Without it the profile is
    rejected and the feature consuming it is born failed. (Fix = `End(1|8|8192)`, NOT YET CONFIRMED
    LIVE.) Also: a failed ordered feature left in the tree after your cleanup deletes its sketch
    reports "o perfil não existe mais" — delete the FEATURE (it takes the sketch) instead.
  - **CONFIRMED LIVE (2026-09-21, 3rd run): the annulus + extruded cutout works.** `End(8201) = 0`,
    sketch fully defined, face groove and shaft groove both `igFeatureOK`, and the user reported the
    grooves now follow the part. `ExtrudedCutouts.AddFiniteMulti(1, Profile[], 3 /*symmetric*/, d)`:
    **the symmetric distance is the TOTAL** (measured: 4.2 mm symmetric on a face → 2.1 mm in
    material; 3.7 mm on a mid-groove plane → 3.7 mm wide). Symmetric removes the side question
    entirely: sketch at mid-groove for shaft/bore, on the face with 2× depth for a face groove.
    `RefPlanes.AddParallelByDistance(planarFace, 0, 2)` works as a "coincident plane"; passing the
    Face straight to `Profiles.Add` gave an InvalidCast.
  - **Hiding the sketch of an extruded feature (CONFIRMED LIVE 2026-09-21):** `Profile.Visible =
    false` on the proxy you drew with was accepted and the circles STAYED on screen (for the revolve
    it had been enough). What worked: **`ExtrudedCutout.ShowDimensions = false`** on the feature. The
    other two routes gave nothing: `feature.Profile` came back null and `feature.GetProfiles(ref 0,
    ref object[0])` threw `DISP_E_TYPEMISMATCH` (same family as `Edge.GetFaces` — the `[in,out]
    SAFEARRAY(IDispatch)` wants a typed array, not `object[]`). A temp plane rejected mid-command
    could not even be deleted right away (RPC_E_DISCONNECTED after its probe sketch was dropped) —
    set `Visible = false` on it as the fallback, or it stays on screen.
  - **How to test associativity:** create the groove, then in the synchronous part move the hole
    face (and separately change its Ø) and check the groove followed. Creating it and measuring
    faces proves nothing about this.
- **Shaft or bore? Ask the FACE, not the body's bounding box** (live, 2026-09-21). "Cylinder
  radius vs. how far the body reaches from the axis" called a Ø22 shaft a BORE because a larger
  flange below it made the body reach r = 13; the groove was cut the wrong way and the ring floated.
  Use the face's own orientation: at the middle of `Face.GetParamRange` (raw, no m→mm), read
  `Face.GetPointAtParam` and `Face.GetNormal` — `(1, ref double[]{u,v}, ref double[0])`, same by-ref
  shape as the WEDM-validated `Edge.GetPointAtParam` — and take cos(normal, radial): > 0 = the normal
  points away from the axis = shaft; < 0 = bore (solid B-rep normals point out of material).
  CONFIRMED LIVE 2026-09-21 on the same stepped part (cos = 1.000 → shaft, Ø21 and Ø20.5); keep
  the bbox rule only as a logged fallback.
- **Finding the sketch plane** is the part people get wrong. Don't assume `RefPlanes.Item(2)` is
  XZ. Walk items 1–3, discover each one's frame, keep the one whose **normal is perpendicular to
  the axis** (that plane is parallel to the axis), then offset it by the axis point's signed
  distance with `AddParallelByDistance` and **re-discover the frame to confirm the axis now lies
  in it**. Verifying instead of assuming makes the `NormalSide` guess self-correcting.
- **Overshoot the open side** by ~0.05 mm (start the rectangle just outside the sealing surface).
  A cut that lands exactly tangent to the face can fail to open the groove.
- **`ProfileSide` is not deducible from the outside** — try `igRight=2` then `igLeft=1`, checking
  `.Status` each time and deleting the failed feature before the next attempt (see `errors.md`).
- **Prove it worked by counting faces**, not by a non-null return: snapshot
  `model.Body.Faces[igQueryAll].Count` before and after. A revolved cut that silently did nothing
  returns a feature object just like one that worked.

## Threaded holes and physical threads

**Threaded/tapped holes (SE 2023) — `HoleType` is NOT where the thread lives.** Decoded by
SPY-ing a tapped M6 a human made in the Hole dialog (2026-09-03), after two rounds of the API
producing holes that were never threaded at all. The whole recipe, straight off that hole:

```
HoleType               = 33     igRegularHole      ← NOT igTappedHole
TreatmentType          = 37     igTappedHole       ← THIS is the thread switch
Standard               = "ISO Metric"              (= the .xlsx file name)
SubType                = "Standard Thread"
Size                   = "M6"
Fit                    = "Close (H12)"
ThreadDiameterOption   = 0      seTapDrillDiameter
ThreadTapDrillDiameter = 0.005  (5 mm — what actually gets drilled)
HoleDiameter           = 0.006  (6 mm — the NOMINAL is stored here)
ThreadMinorDiameter    = 0.004917    ThreadExternalDiameter = 0.004773
ThreadDescription      = "M6"        ThreadSetting = 164  igRegularThread
ThreadDepthMethod      = 13     igFinite      ThreadDepth = 0.014
CreatePhysicalThread   = False   ← even the hand-made hole has no cut helix
```

**`igTappedHole (37)` is a `FeaturePropertyConstants` value meant for `TreatmentType`, not for
`HoleType`.** `FeaturePropertyConstants` is one flat enum shared by dozens of properties, so a
value existing in it says nothing about which property accepts it — and **SE does not raise an
error when you pass a wrong one.** Passing `HoleDataCollection.Add(37, …)` gave back
`HoleType=36 (igCounterdrillHole)`, `TreatmentType=44 (igNone)` and the user's *saved hole-dialog
defaults*; the resulting "M6" was a Ø6.0 hole with a Ø6.9 counterdrill — untappable, and
cosmetically indistinguishable from a plain hole. **Read the properties back after the `Add`**
(`TreatmentType == 37` is the signal) and **measure the resulting cylinder**
(`Body.Faces[igQueryCylinder=10]` + `Face.GetRange`) — the wrong hole was Ø6.0 where Ø5.0 was
asked for, and only the measurement made that visible.

**Always pass `IgnoreSavedDefaultValues = true`** (last param of `Add`, param 25 of `AddEx`).
Otherwise SE merges whatever the user last set in the Hole dialog into your HoleData — that is
where the phantom counterbore/countersink/`BottomAngle=118` values came from.

**Shaping the hole: drill point, thread length ≠ hole length, entry chamfer.** A hole that is
correctly *threaded* can still be wrong as a machining feature — flat bottom, thread running the
full depth, sharp entry. Three separate settings, none of which come for free (and
`IgnoreSavedDefaultValues=true` resets them to flat/none, so pass them explicitly):

- **Drill point at the bottom**: `BottomAngle` (the **total** included angle — 118° is a standard
  twist drill) plus `VBottomDimType` = `igVBottomDimToFlat (145)` or `igVBottomDimToV (146)`.
  `ToFlat` means the depth you ask for is measured **to the shoulder** and the cone sits below it
  — which is how a toolmaker dimensions a blind hole; `ToV` measures to the tip.
- **Thread shorter than the hole**: `ThreadDepthMethod = igFinite (13)` + `ThreadDepth`. This is
  a *different number in a different place* from the hole's own depth, which is the feature's
  extent — the `FiniteDepth` argument of `AddSyncEx`/`AddFiniteEx`. Setting only one of them
  gives a thread that runs to the bottom of the hole.
- **Entry chamfer**: `AddEx` params 29–31 `StartChamferOn/Setback/Angle` (also 32–34 Neck,
  35–37 End), or on the HoleData itself `SetStartChamfer(ChamferOn, Setback, Angle)` /
  `GetStartChamfer([out] on, [out] setback, [out] angle)`. All three of `GetStartChamfer`'s args
  are `[out]`, so they need the by-ref `ParameterModifier` — same trap as `Face.GetRange`. The
  21-param `Add` has no chamfer params at all; there, `SetStartChamfer` is the only way.

**Units are MIXED inside `HoleData`** — lengths in meters as everywhere else, but
`BottomAngle`, `CountersinkAngle` and the chamfer angles are in **DEGREES** (the hand-made hole
read `BottomAngle = 118`, `CountersinkAngle = 90`). Only `ThreadTaperAngle` is radians
(`0.0436…` = 2.5°). Do not apply a blanket "SE angles are radians" rule to this object.

Two constructors, and `AddEx` is the one you want for a thread (live dump; authored docs
claiming 7 params are wrong):
- `Add(HoleType, HoleDiameter, [CounterboreDiameter], [CounterboreDepth], [CountersinkDiameter],
  [CountersinkAngle], [BottomAngle], **[TreatmentType]**, [TaperMethod], [Taper],
  [ThreadMinorDiameter], [ThreadDepthMethod], [ThreadDepth], [VBottomDimType], [TaperDimType],
  [CounterboreProfileLocationType], [TaperLValue], [TaperRValue], [ThreadExternalDiameter],
  [ThreadDescription], [IgnoreSavedDefaultValues])` — **21 params**.
- `AddEx(HoleType, [Standard], [SubType], [Size], [Fit], [HoleDiameter], …same middle…,
  [ThreadDescription], [IgnoreSavedDefaultValues], [ThreadDiameterOption],
  [ThreadTapDrillDiameter], [HeadClearance], [Start/Neck/EndChamferOn/Setback/Angle])` —
  **37 params**, the standard-driven one. With ~27 trailing `Type.Missing` args, call it through
  `InvokeMember` (IDispatch coerces) rather than the dynamic binder.

*Two thread tables ship with SE, and they are NOT interchangeable:*

| Table | Path | Columns | Reached by |
|---|---|---|---|
| **legacy** | `Preferences\HOLES.TXT` (plain text, `;`-separated) | nominal Ø; internal minor Ø; external minor Ø; **thread type**; thread family — **no pitch** | `HoleData.ThreadDataByDescription = "<thread type>"` |
| **current** | `Preferences\Holes\<Standard>.xlsx` (`ANSI Inch`, `ANSI Metric`, `DIN/GB/GOST/ISO/JIS/UNI Metric`) | sheet **Threaded**: Thread Type (1 standard / 2 straight pipe / 3 tapered pipe); **Sub Type**; ThreadFamily; **Size**; Nominal Ø; Tap Drill Ø; Internal Minor; External Minor; **Pitch**. sheet **Simple**: **Sub Type**; Size; **Fit**; Hole Diameter | `HoleData.Standard`/`SubType`/`Size`/`Fit`, or `AddEx` |

**Read these files instead of guessing the strings** — they sit in the SE install on any machine
that has SE, no license or SE run needed, and the paths are also readable at runtime via
`Application.GetGlobalParameter` (`seApplicationGlobalHoleSizeFile=61` → HOLES.TXT;
`seApplicationGlobalHolesDatabaseFolder=498` → the .xlsx folder), so a customized location is
discoverable too. (The .xlsx is a zip — read `xl/worksheets/sheetN.xml` against
`xl/sharedStrings.xml`, mapped by `xl/workbook.xml`; no Excel needed.)

Valid ISO-Metric strings, read off that workbook: threaded `SubType` ∈ {`Standard Thread`,
`Straight Pipe Thread`, `Tapered Pipe Thread`}; plain-hole `SubType` ∈ {`Dowel`, `Drill Size`,
`General Screw Clearance`}; `Fit` ∈ {`Exact`, `Nominal`, `Close (H12)`, `Normal (H13)`,
`Loose (H14)`, `Clearance`, `Press`, `Transitional`}. M6 row: Ø6, tap drill 5, internal minor
4.917, external minor 4.773, pitch 1. In HOLES.TXT the coarse M6's thread type is literally
`"M6"` — `"M6x1"`/`"M6 x 1"` do **not** exist there (the fine ones are `"M6 x 0.75"` and
`"M6 x 0.5"`). **`SubType` is never the size**: `SubType="M6"` (an earlier guess in this skill)
is not a thing. And `Standard`/`SubType`/`Size` alone do **not** make a hole threaded — with
`TreatmentType=igNone` SE resolves M6 against the *Simple* sheet instead and gives you the
Ø6.4 screw-clearance hole.

Remaining gotchas:
  1. **`HoleData.ThreadDataByDescription` is a WRITE-ONLY PROPERTY, not a method.** The dump
     shows a `put` with no `get`; reflection shows `set_…(String)`, `CanRead=False`. Calling it
     method-style — `hd.ThreadDataByDescription("M6")` — throws "erro ao chamar" for *every*
     format (mis-diagnosed for weeks). **Assign it:** `hd.ThreadDataByDescription = "M6"`. It
     fills the legacy thread numbers (and reads back `ThreadNominalDiameter > 0`, which looks
     like success) but it does **not** set `TreatmentType`, so the hole still comes out plain.
     Prefer the `AddEx` recipe above; use this only to top up a legacy-only install.
  2. **`ThreadSetting = igRegularThread (164)`** is the API's "Rosca" checkbox — annotation
     only (`igNone=44` = no thread). Necessary, not sufficient.
  3. **`ThreadSetting` never cuts the helix.** The cut is a separate flag,
     `Hole.CreatePhysicalThread` (**get AND put** — an earlier note here called it read-only,
     wrong), plus `CreatePhysicalThreadAndReturnStatus(bool, [out] PhysicalThreadErrorCode)`.
     Better than toggling it afterwards: **every `Holes` adder has an `…Ex` twin whose last
     input is `bPhysicalThread`** — `AddSyncEx(nProfiles, Profiles, side, ExtentType, depth,
     Data, bPhysicalThread)`, `AddFiniteEx(Profile, side, depth, Data, bPhysicalThread)`, also
     `AddFromToEx`/`AddThroughNextEx`/`AddThroughAllEx`, and `Threads.AddEx(...)`. Ask for the
     helix at creation.
  4. **Decode the error code — a failed physical thread is otherwise silent.**
     `PhysicalThreadErrorCode`: `0 NoError, 1 UnknownError, 2 ProfileCreationError,
     3 HelixCreationError, 4 BooleanOperationError, 5 InvalidThreadTypeError,
     6 InvalidPitchValueError, 7 DisabledByAdminError`. The `[out]` needs a by-ref
     `ParameterModifier` — without it you read back `0`, a false "no error". A real run returned
     **5 (InvalidThreadType)** — which turned out to mean exactly that: the HoleData was a
     counterdrill, not a thread.
  5. **A correct threaded hole can still LOOK unthreaded.** Thread display is an
     application-global: `seApplicationGlobalEnableThreadedDisplay=30` (and
     `seApplicationGlobalThreadDisplayMode=406`), via
     `Application.GetGlobalParameter/SetGlobalParameter(param, [in,out] Value)` — `[in,out]`, so
     by-ref `ParameterModifier` again. It read **False** on the real machine. Check it before
     blaming the recipe, and treat turning it on as the user's call — it changes their whole SE.
  6. **`ThreadDiameterOption` decides what gets drilled**: `seTapDrillDiameter=0`,
     `seInternalMinorDiameter=1`, `seNominalDiameter=2`, `seInsidePipeDiameter=3`. The same
     nominal M6 gives Ø5 / Ø4.917 / Ø6. `HoleDiameter` still stores the nominal.

Enums: `igRegularHole=33, igCounterboreHole=34, igCountersinkHole=35, igCounterdrillHole=36,
igTappedHole=37` (the last one as a **TreatmentType**; `TreatmentType` also takes
`igNone=44`, `igTaperedHole=38`); `igRegularThread=164, igStraightPipeThread=165,
igTaperedPipeThread=166`; `igFinite=13` for `ThreadDepthMethod`. The separate
`Model.Threads.Add(HoleData, nCyl, CylinderArray, CylinderEndArray, …)` feature (applied to
`Body.Faces[igQueryCylinder=10]`) **fails every way** on SE 2023 (E_FAIL / out-of-range) —
don't use it. Keep a **plain-Ø5 fallback in a fresh doc** if the tapped AddSync fails, so you
never lose the central hole.

**Physical (cut) thread: not needed, and never validated on SE 2023.** The hand-made reference
hole has `CreatePhysicalThread = False`, and the shop works from the cosmetic thread
(`TreatmentType` + `ThreadSetting`) plus the callout — a cut helix only bloats the body. Ship
the cosmetic recipe; reach for `bPhysicalThread` / `CreatePhysicalThreadAndReturnStatus` only
if someone actually needs the helix in the solid, and expect to debug it (a real attempt
returned `5 InvalidThreadType`, though that run’s HoleData was not tapped either).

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

**Batch laser DXF of an assembly's plates (SaltSpray, 39 plates, SE 223, 2026-11-12/13):**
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
- Thickness for the file name/title: the envelope's smallest side fails on a plate with an emboss (105.par:
  6.2 for a 1.2 sheet). Use `Body.Volume / largest planar face area`, and keep the envelope value when the
  two differ by < 0.5 mm (a 6 mm disc with chamfered edges gives 5.8 by volume).
- **The extension does not tell the document type:** `CHAPA MESA.par` read `Type = 4` (sheet metal).
- **A sheet bent and modelled as a plain part (`.par`, no sheet-metal features) cannot be flattened** — no
  flat pattern exists. Spot it by mean thickness `2 × Volume / total face area` (≈ 1.13 mm) far below the
  smallest envelope side (20 mm): profiles 701.03 / 801.02, the box 701.01. Report it; don't export.
- Post-processing the DXF to drop chamfer circles (the larger of two concentric circles): never touch
  `OUTER_LOOP` — a disc with a centred hole lost its Ø200 outline to that rule.

**Revolve with an INCLINED axis needs the profile corners tied (CONFIRMED LIVE 2026-10-29, SE 223,
ordered part, BOM_Manager Check Mold submarine tunnel).** A cone whose axis is parallel to a sketch
axis revolves fine with four `Lines2d.AddBy2Points` sharing endpoint values (`End` = −103 and the body
is still built). The SAME cone rotated 40° in the sketch: `Models.AddFiniteRevolvedProtrusion` returns,
throws nothing, and creates NO body (`Models.Count` unchanged) — with `End(1)` and `End(61)` alike.
Tying every joint with `profile.Relations2d.AddKeypoint(line[i], 1, line[i+1], 0)` → `End` = 0 and the
exact volume (73.30 mm³). Extrusions tolerate the untied profile; revolves of inclined sections do not.
Tie the corners always — it costs nothing — and keep checking `Models.Count` + volume after the call.

## Subtracting a copied part body from a design body (the "electrode = block − cavity" boolean)

**CONFIRMED LIVE 2026-11-10, SE 2023 (223.00.13.05), synchronous part.** The tool of a boolean can be a
*construction* solid, but only when handed over as its **`Body`** in a typed array:

```csharp
// design body = a prism over the region; cavity brought in as a construction body
object cc = Invoke(part.Constructions.CopyConstructions, "Add", cavityFile, 1.0, 1.0, 1.0,
                   Type.Missing, Type.Missing, coordinateSystemOrMissing,
                   true, false, false, false, Type.Missing, Type.Missing, true);
object toolBody = part.Constructions.Item(1).Body;                 // ConstructionModel.Body
var tools = new SolidEdgeGeometry.Body[] { (SolidEdgeGeometry.Body)toolBody };
object f = Invoke(model.BooleanFeatures, "Add", tools.Length, tools, 2 /* seBooleanSubtract */, Type.Missing);
// f.Status == igFeatureOK; volume 4000 -> 2222.6 mm3 = the exact negative of the cavity inside the prism
```

What does NOT work for the same goal (same session):

| Call | Result |
|---|---|
| `BooleanFeatures.Add` with `CopyConstruction[]`, `object[]` or `DispatchWrapper[]` of the feature | `E_NOINTERFACE` |
| `BooleanFeatures.Add` with `ConstructionModel[]` / `DispatchWrapper[]` of the ConstructionModel | `E_FAIL` |
| `Model.Subtracts.Add(1, {Model}, 1, {CopyConstruction}, {dir}, opt, 0)` | `E_INVALIDARG` / `E_FAIL` |
| `Models.AddByConstruction(CopyConstruction)` | `E_NOINTERFACE` |
| `Models.AddCopiedPart(file)` | no error, but the copy is UNITED into the active design body (Models.Count stays 1) — useless as a tool |
| `Models.AddBody(igPartType, name)` in a synchronous part | no error, no second body |

`CopyConstruction` has no `.Body`; the body lives on `Constructions.Item(n)` (a `ConstructionModel`,
`BodyType = igConstructionPartType`). Not yet measured: the same with a coordinate system on the copy,
and deleting the `CopyConstruction` after the boolean.

To select faces of a part *through the assembly* without a click:
`AssemblyDocument.CreateReference(occurrence, face)` returns a `Reference` that `SelectSet.Add` accepts
(a raw part `Face` is not selectable in the assembly's SelectSet).

### The electrode built from that boolean (CONFIRMED LIVE 2026-11-12, AutoEDM `ElectrodeTipBuilder`)

With a coordinate system on the copy (`CoordinateSystems.AddByMatrix(M)` passed as the 7th argument of
`CopyConstructions.Add`) the boolean works the same, and **deleting the `CopyConstruction` and the
coordinate system afterwards keeps the result** (synchronous: the cut is baked into the body).

Above the parting plane there is no steel, so `prism − cavity` leaves the full footprint there — a
flange sitting on the parting face. **Superseded 2026-11-12:** the first version made the 1 mm neck as a
second prism minus the cavity copy shifted 1 mm up; that copies the first millimetre of the steel
(edge breaks, shallow steps, drafts) upwards and left notches. What works (CONFIRMED LIVE 2026-11-12,
SE 2023, synchronous, AutoEDM `ElectrodeTipBuilder.RaiseNeck`):

1. **Tip**: prism from the deepest burn Z up to the parting plane **exactly**, minus the cavity copy at its
   true pose. It ends in a planar face at the parting Z whose outline is the pocket mouth.
2. **Straight neck**: a sketch on a plane at that Z (`RefPlanes.AddParallelByDistance`) with **every edge of
   that top face** brought in by `Profile.IncludeEdge(edge, [out] null)` (39 edges: lines, arcs, elliptical
   arcs — all accepted), then `Models.AddFiniteExtrudedProtrusion(1, Profile[], 2, 0.001)`.
   `Profile.End(1)` returns **−103** (the included edges are not tied by relations) and the extrusion
   STILL comes out right: `Status` OK on the last `ExtrudedProtrusions` item, one body, volume = face area ×
   1 mm to −0.001 % (2538.442 vs 2538.464 mm³), every side face vertical. Judge by volume/body count, not by
   `End`. (`AddFiniteExtrudedProtrusion` returns an object without `Status`; read it from the collection.)

**The parting Z must be exact.** `Body.GetRange` is loose: on the cavity plate it gave the top 0.024 mm
above the steel (`GetExactRange` was still +0.0001 mm off). A prism that tall left a 0.024 mm slab covering
the whole footprint on top of the tip (one 4-edge top face instead of the 39-edge mouth). Take the Z from the
geometry of the top planar face — `Face.Geometry` (`Plane`, Type −1909484335) → `GetRootPoint([in,out]
double[3])` / `GetNormalVector` — mapped through the occurrence pose.

Then band + block + holes go on top of the neck. Measured: one body, 14 302.3 mm³ (11 features, all OK).

### Concave or convex? (it decides whether a small radius limits the cutter)

`GNTTypePropertyConstants`: **igPlane = −1909484335, igCylinder = −114972029**, igTorus = −114972025,
igCone = −114972031, igSphere = −114972027 (look them up; guessing swapped plane and cylinder once).

A cylindrical or toroidal face is **concave** (internal corner, hole) when the outward normal at the
middle of the face points TOWARDS the axis / the tube centre:

```csharp
// p, n: Face.GetPointAtParam / Face.GetNormal at the middle of Face.GetParamRange  ([in,out] arrays)
// a, c: Geometry.GetAxisVector and Geometry.GetBasePoint (cylinder) or GetCenterPoint (torus)
radial = (p - c) - ((p - c)·a) a;                       // cylinder
outward = cylinder ? radial : p - (c + MajorRadius * unit(radial));
concave = n · outward < 0;
```

A machinability check that ignores this flags every external rounded corner: the negative of a cavity
(an electrode) came out with 84 "unmillable radii", 26 after the filter.

### Splitting an electrode: what the steel predicts, what the booleans refuse (SE 2023, 2026-11-13)

- **The electrode's internal radii can be read from the PART, before building anything.** The CONVEX
  cylinders/tori of the steel (`IsConcave == false`) below the smallest cutter radius, inside the footprint and
  below the parting plane, matched the electrode's concave radii one for one on the 15428.100: 26 predicted,
  26 measured, same radius and same box.
- **Torus: the wall is where the face turns vertical, at `Rm ± r` — not always outside.** `Torus.MajorRadius`
  is the tube-centre radius. The fillet on the rim of a recess corner (concave in plan) is the INNER quarter:
  the face spans `[Rm − r, Rm]` and the wall is at `Rm − r` (measured: Rm 1.297, r 0.302, wall 0.995 from the
  axis, same plane as the straight fillets' walls). Pick the extreme the face box actually reaches.
- **`prism − steel` keeps the steel's rounding.** A vertical cut on the wall that a small fillet blends into
  leaves the whole fillet (the electrode's concave cove) in one piece, tangent to the cut face. No vertical cut
  removes it; the piece is still not millable. Removing the cove needs a face deletion, and:
- **`Model.DeleteFaces.Add`, `.AddNoHeal` and `DeleteBlends.Add` return E_FAIL** in synchronous, with a single
  `Face` and with `Body.CreateCollection(1 /*seFaceCollection*/, 1, object[]{face})`, on a design body (a
  concave R0.302 of the electrode) and on the CONSTRUCTION copy of the steel (`ConstructionModel.DeleteBlends`/
  `DeleteFaces` on a convex R0.302). Passing `object[]` from PowerShell does not even marshal. Unsolved.
- **`BooleanFeatures.Add` (subtract the steel copy) answers E_NOINTERFACE on degenerate contact**, not only on a
  wrong argument type: (a) the prism side EXACTLY on the wall plane that an R0.1 fillet is tangent to — moving the
  side 0.0005 mm towards the wall makes it pass, 0.002 mm towards the fillet makes it fail; (b) the prism bottom
  coplanar with the deepest floor when that floor crosses the prism side (bottom 0.05 mm lower passes). The same
  call with the whole-electrode footprint is fine.
- **Holes in synchronous:** `Hole.Faces(n)` → E_FAIL; `Hole.Depth` is WRITABLE and reshapes the hole (volume
  changed by π r² × Δ exactly). A tapped M6 reports `HoleData.HoleDiameter` = 6 (nominal), the bore is Ø5.
  To tell whether a blind hole broke out, read the body: the drill-tip cone (`Faces(7 /*igQueryCone*/)`, axis
  through the hole, `Cone.HalfAngle` in RADIANS ≈ 59°) must have the area π r² / sin α, and each wall cylinder
  2π r (zmax − zmin). Measured: M6 forced to 16 mm → cone 5.06 of 22.907 mm², shortened in 0.5 mm steps to 14.5.
- **Removing the cove (filler) works with an extruded CUTOUT in synchronous** (2026-11-13, 15428.100, 8 and 15
  pieces). Rectangle on a `RefPlanes.AddParallelByDistance` plane at the box mid-height (corners via
  `Profile.Convert3DCoordinate`), `Model.ExtrudedCutouts.AddFiniteMulti(1, Profile[], 3 /*igSymmetric*/, height)`
  → `Status = igFeatureOK` and the body loses exactly the cove: (1 − π/4)·r²·L (R0.302 × 23.66 mm: 0.455 measured,
  0.463 theory). The box is the fillet face's EXACT range (`GetExactRange`; `GetRange` is loose), FLUSH on the
  faces that stay, and 1 mm past the piece on the divisa side. Flush contact (box face coplanar with the floor that
  stays, edge on the tangent line) did NOT fail. Traps measured on the way:
  - the same cutout on the END of an inner torus (rim fillet going round a recess corner) throws
    **RPC_E_SERVERFAULT (0x80010105) although the feature IS applied** (body −0.0067 mm³, still 1 body): judge by the
    body volume, not by the exception;
  - a 1 mm strip that trims a 0.001 mm overlap lamina along the divisa (face 0.001 inside the piece, cutting an
    R0.1 fillet at a shallow angle) → **E_FAIL** while the cove is there; the same strip AFTER the cove cutout passes;
  - the prism side 0.001 mm SHORT of the tangent wall (inside the cove) → `BooleanFeatures.Add` E_NOINTERFACE in 2 of
    8 pieces. Keep the +0.001 overlap and trim the lamina with the strip instead.
- **GAP (`Model.FaceOffsets.AddEx`) on a freshly built electrode, switched sync → ordered by code** (2026-11-13,
  15428.100, same 13-arg call as "Aplicar GAP": type 1, blends 194, along 20, −distance, `DispatchWrapper(null)`):
  - in SYNCHRONOUS the call throws **E_POINTER** (empty typed LiveRules arrays) / **DISP_E_TYPEMISMATCH** (null) and
    creates nothing — there is no synchronous face offset through this collection; `ModelingMode = 2` takes 0.1–0.2 s;
  - faces re-found after the switch by type + `GetExactRange` (tolerance 0.2 µm) all match (179/179);
  - on the whole electrode and on 4 of 8 pieces the feature is born **igFeatureFailed** with every variant
    (type 1/2 × blends 194/193), even with ONE planar floor face and 0.001 mm; `GetStatusEx` gives no description;
  - on 2 pieces it works exactly: removed volume = Σ face area × GAP (15.63 vs 15.36; 1.022 vs 1.026 mm³), floor rises
    0.104 mm, concave radii grow by the GAP (R0.2 → 0.3); the divisa planes stay put;
  - on 2 other pieces it returns **igFeatureOK while slicing the WHOLE body by a plane** (block and shank cut:
    −1,409.8 mm³ for a 186 mm³ tip). Never trust Status alone: compare the removed volume with area × GAP.
- **Where the electrode GAP breaks (T3b, 2026-11-13, whole 15428.100 electrode):** copies saved with
  `PartDocument.SaveCopyAs` after each stage, switched to ordered, `FaceOffsets.AddEx` −0.10 mm on (a) the deepest
  floor face and (b) every face below the closing plane: **igFeatureFailed at EVERY stage** — tip only (straight after
  the `prism − steel` boolean), + neck, + band/block (holes deleted in the copy), + holes. So it is not the neck nor
  the block: the tip body itself refuses it (yet 2 small split pieces of the same part accepted it in T3).
  Alternatives, one probe each: `Model.FaceMoves.Add` (14 args, `igFaceMoveAlongFaceNormal`, own face as the normal,
  0.10 mm, both senses) on the same floor → igFeatureFailed; on a COPY of the steel part (sync → ordered),
  `FaceOffsets.AddEx` +0.10 mm on ONE pink face → OK (+5.873 mm³, area × 0.10 = 3.658), on all 105 pink faces →
  igFeatureFailed. Trap: after `feature.Delete()` in ordered, Face objects read before are dead (Area reads 0 and the
  next AddEx creates nothing) — re-enumerate.
- **Face-by-face GAP map (T3c, 2026-11-13, whole 15428.100 electrode, ordered copy, −0.10 mm, blends 194):**
  182 faces below the closing plane; ONE face at a time → 32 OK (29 planes, 3 cylinders) and 150 igFeatureFailed
  (37/66 planes, 68/71 cylinders, ALL 29 tori, 9 cones, 5 spheres, 2 B-splines); 139 of the 150 failures are a small
  blend (cylinder/torus R ≤ 0.5) or touch one through an edge. Smallest CONVEX radius of the electrode in the set:
  R0.1 (4 faces; R0.1 convex cylinders fail alone). The WHOLE set fails at 0.001, 0.01, 0.05 and 0.10 mm and with
  blends 193 at 0.001 — so it is not only the R ≤ GAP collapse. Chaining faces by "neighbour is a blend R ≤ 0.5"
  gives one group of 154 faces (fails) + 28 single faces; several singles return OK but remove 2–25× area × GAP.
  Neighbours were found by shared `Edge.ID` (`Face.Edges`), radii by `Cylinder.Radius` / `Torus.MinorRadius`.
- **Removing the radii the GAP would erase (T3c items 5–6, 2026-11-13, whole electrode copy in ORDERED):** 14 convex
  electrode radii with r ≤ GAP + 0.005 (4× R0.1 cylinders, 6× R0.101 cylinders, 4× R0.101 tori).
  `Model.DeleteBlends.Add(face)` (one IDispatch, dump signature) **works in ordered**: 12 of 14 removed in 2 passes
  (R0.1: +0.002 mm³ each = sharp edge restored; a torus deletes its whole tangent chain, so the chained cylinders are
  gone on the next read). The T2 E_FAIL was in SYNCHRONOUS. Two R0.101 cylinders (short, between a torus and a wall)
  refuse both `DeleteBlends.Add` and `DeleteFaces.Add` (igFeatureFailed) in every pass. After the removals the whole
  set (165 faces) still fails at 0.10 mm, and so does the set WITHOUT the 24 faces within 1 mm of the 2 leftovers
  (141 faces): the erased radii are not the only blocker.
- **Sharp concave corners and region split (T5, 2026-11-16, 15428.100):**
  - `SharpCornerProbe` read NO edge as "between two planes": `Edge.GetFaces(ref 0, ref object[0])` = SAFEARRAY(VARIANT)
    placeholder → DISP_E_TYPEMISMATCH swallowed. With `new SolidEdgeGeometry.Face[0]` it reads them (28 candidates),
    but its sign calibration (outer-box edges) still DIVERGES (11 +, 3 −) on an electrode tip, because
    `Plane.GetNormalVector` is the surface normal, not the face's. Concavity that worked: outward normals from
    `Face.GetNormal` at mid-parameter, and "the other face lies on the OUTER side of this face's plane" (a face that
    straddles the plane, e.g. a long wall at a T-junction, does not decide).
  - Neck from the closing section with HOLES (regions cut out): `Profile.IncludeEdge` of all loops + one
    `AddFiniteExtrudedProtrusion` FILLS the holes (+461 mm³); `Profile.End(1|8192)` (allow nested) did not change
    that. When the section is SEVERAL separate faces, one profile with all loops extruded only 51 of 1,568 mm³ —
    extrude face by face (re-read the faces after each extrusion) and cut the holes again in the neck layer.
  - Out-of-process (script), right after a part is closed, calls come back RPC_E_CALL_REJECTED and the next
    occurrence pose reads fail: register an OLE message filter in the script.
