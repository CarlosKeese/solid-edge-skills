# Geometry and topology

`Model.Holes` adders and global options, then reading geometry: the two geometry enums, Face/Edge geometry and IDs, face style, profile plane, cutouts, bounding boxes, curves, mates. API references: `api-signatures.md` (confirmed facts, undo, groups, scale, multi-body, links), `surfaces-and-booleans.md`, `geometry-and-topology.md`.

## Contents
- Hole adders, global options, a plane at a depth
- The two geometry enums; Face and Edge geometry and IDs
- Face style, profile plane, cutouts, revolve axis
- Bounding boxes
- Derived curves, corner radii, positioning by mates

## Hole adders, global options, a plane at a depth

**`Model.Holes` — the full adder set (SE 2023 dump).** Ordered: `AddFinite(Profile, side,
depth, Data)`, `AddFromTo`, `AddThroughNext`, `AddThroughAll`. Synchronous: `AddSync(nProfiles,
ProfilesArray, side, ExtentType, depth, Data)`. Multi-body: `AddMultiBody`/`AddSyncMultiBody`.
**Every one has an `…Ex` twin with one extra trailing input, `bPhysicalThread: bool`** —
`AddFiniteEx(Profile, side, depth, Data, bPhysicalThread)`, `AddSyncEx(nProfiles, Profiles,
side, ExtentType, depth, Data, bPhysicalThread)`, etc. That flag, not `HoleData.ThreadSetting`,
is what cuts a real helix; see the threaded-holes section of `holes-and-threads.md`. The
resulting `Hole` also exposes `CreatePhysicalThread` (get **and** put) and
`CreatePhysicalThreadAndReturnStatus(bool, [out] PhysicalThreadErrorCode)`. `Model.Threads` has
the same `Add`/`AddEx(…, bPhysicalThread, …)` pair.

**Application-global options.** `Application.GetGlobalParameter(Parameter
ApplicationGlobalConstants, [in,out] Value VARIANT)` / `SetGlobalParameter(Parameter, Value)`.
The Value is `[in,out]`, so mark it by-ref with a `ParameterModifier` or it reads back empty
(same trap as `GetRange`). Useful members: `seApplicationGlobalEnableThreadedDisplay=30`,
`seApplicationGlobalHoleSizeFile=61` (HOLES.TXT path), `seApplicationGlobalThreadDisplayMode=406`,
`seApplicationGlobalHolesDatabaseFolder=498`. `PartDocument`/`SheetMetalDocument` have their own
`Get/SetGlobalParameter` over `PartGlobalConstants`/`SheetMetalGlobalConstants`.

**Reference plane for a hole at a given depth.**
`RefPlanes.AddParallelByDistance(ParentPlane, Distance, NormalSide, [Pivot], [PivotOrigin],
[Local])`. `Distance` is **always positive** (meters); direction is the `NormalSide`
**`ReferenceElementConstants`: `igReverseNormalSide=1 / igNormalSide=2`** (the same numbers as
`igLeft`/`igRight`, which is why passing those works). `Local=False` makes a **global named** plane. If the plane comes out on
the wrong side, flip `igLeft`↔`igRight` — that one param is the whole fix.

## The two geometry enums; Face and Edge geometry and IDs

**TWO different geometry enums — do NOT mix them up** (an earlier version of this skill said
they share values; the dump says otherwise, and the mistake silently breaks face-type checks):

| Use | Enum | Values |
|---|---|---|
| **Indexing** `Body.Faces[…]` / `Feature.Faces[…]` / `Edges[…]` | `FeatureTopologyQueryTypeConstants` | small ints — `igQueryAll=1`, `igQueryPlane=6`, `igQueryCone=7`, `igQueryTorus=8`, `igQuerySphere=9`, `igQueryCylinder=10` |
| **Reading** any object's `.Type` | `GNTTypePropertyConstants` | big magic numbers — topology `igBody=167551091`, `igFace=167551075`, `igEdge=167551093`, `igVertex=167551101`; surfaces `igPlane=-1909484335`, `igCylinder=-114972029`, `igCone=-114972031`, `igSphere=-114972027`, `igTorus=-114972025`, `igBSplineSurface=1465959633`; curves `igCircle=167551105`, `igEllipse=167551107`, `igLine=167551109`, `igBSplineCurve=167551103` |

So `Body.Faces[10]` gets the cylinders, but a cylindrical face's *surface* type reads
`-114972029`, **not** `10`. Comparing against the query constants silently matches nothing.

**`Face.Type` is NOT the surface type — it is always `igFace` (and `Edge.Type` always `igEdge`).**
Confirmed in the field 2026-09-04: a check of `Face.Type == igPlane` rejected *every* face in
existence, and the error message read "type 167551075" — which is `igFace`, i.e. the object
answering "I am a face". `.Type` on a topology object reports the TOPOLOGY kind; the shape lives
one level down:

```csharp
face.Geometry.Type   // igPlane / igCylinder / igCone / igTorus / igBSplineSurface
edge.Geometry.Type   // igCircle / igLine / igEllipse / igBSplineCurve
```

**And once you're holding the geometry object, take the exact numbers from it** instead of
deriving them from a bounding box: `Cylinder.Radius`, `Circle.Radius`, `Torus.MinorRadius` and
`Torus.MajorRadius` are plain properties (no `[out]` marshaling), as are
`Cylinder.GetCylinderData`/`Circle.GetCircleData` if you want the base point and axis too. A bbox
measures the *chord* of a partial cylindrical face and lies about the diameter; the radius never
does. (Bbox is still the right tool for a full circular edge's axis and centre — see below.)

> **Prefer the property over the method whenever both offer the same number.**
> `GetCylinderData([out] BasePoint, [out] AxisVector, [out] Radius)` and
> `GetTorusData([out] …, [out] MajorRadius, [out] MinorRadius)` hand the radius back through an
> `[out]` **scalar**, and an `[out]` scalar comes back silently zero through `Type.InvokeMember` without a
> `ParameterModifier` (`dynamic` + `out` is fine — `com-rules.md`); it is also (same reason `GetFacetData`'s `FacetCount` has to be ignored in favour of the
> array length — see `SectionAreaCalculator`). A property has no out-marshaling to get wrong.
> Validated on SE 2023, 2026-09-11: a radius sweep over a real cavity read 4/4 curved faces through
> the properties with zero failures.

**`Face.GetParamRange` answers "is this face a full hole/pin, or just a corner?" in one read.**
Signature confirmed on the *live* object (not only the dump):
`GetParamRange([in,out] MinParam: SAFEARRAY(double)*, [in,out] MaxParam: SAFEARRAY(double)*)`,
`cParams=2` — the **same shape** as `Face.GetRange`, so the same by-ref `ParameterModifier` helper
drives it.

> ⚠ **Same shape, different units — do NOT run it through the metres→mm conversion.** The two
> arrays are *surface parameters*, not lengths: on a cylinder one component is an **angle in
> radians**. Feeding that to `Units.MToMm` yields a number 1000× too big without throwing, which is
> precisely the plausible-and-wrong class of bug `Units` exists to prevent. Reuse the raw by-ref
> executor (`FaceGeometry.TryTwoArrayOut`), not the mm one (`TryTwoPointOutMm`, which is right for
> `GetRange`/`GetExactRange`/`Edge.GetEndPoints` because those *are* metres).

Recipe: a cylindrical face whose parameter span is ≈`2π` wraps all the way round, so it is a
**hole or a pin**, not a milled corner. Which of the two components carries the angle is *not*
documented — test both and log which one opened to 2π; the other is the cylinder's axial extent in
metres, which would only reach 2π on a 6.28 m part. This is what lets a machinability check stop
reporting "Ø8 × 25 mm, too deep to mill → EDM" for what is an ordinary drilled hole.

**`Face.ID` is stable within a session, NOT across a rebuild.** It is still the right key to match
a body face against a feature face *in one pass* (above), but it is not a durable handle: on
2026-09-11 the same two R0.277 mm faces came back as IDs 253/218 before an edit and 636/550 after.
Anything that must survive an edit wants `Face.GetReferenceKey([out] ReferenceKey, [opt][out] KeySize)`.

**The live object exposes more than the generated reference lists** (AutoEDM's `docs/api/`, built from a reflection dump). Introspecting a real `Face` on SE 2023
printed **42** members, including `GetFacetDataEx`, `GetRenderLineData` and `FeatureIDsAndNames` —
none of which appear in `docs/api/SolidEdgeGeometry.md`. The generated reference is a floor, not a
ceiling: when something you need seems absent, dump the live member list before concluding it
doesn't exist.

**A circular `Edge`'s `GetRange` hands you the whole axis for free.** `Edge.GetRange` /
`GetExactRange` have the same `[in,out] SAFEARRAY(double)` shape as `Face.GetRange` (so the same
by-ref `ParameterModifier` helper works on both). For a **full circular edge** the bounding box
is degenerate along the circle's normal, so one read gives all three things you'd otherwise hunt
for through the curve API: the **axis** is the direction whose box extent is ~0, the **centre**
is the box mid-point, and the **diameter** is either of the other two extents (their being equal
is also your circularity check). No curve-geometry calls, no guessing. Also on `Edge`:
`IsClosed`, `GetFaces([out] n, [in,out] faces)`, `Geometry`.

**`Edge` has NO `Faces` property** — only `GetFaces`. Counting faces per edge (1 = open/laminar,
2 = stitched) is `InvokeMember("GetFaces", args = { 0, new SolidEdgeGeometry.Face[0] })` with both
args by-ref; the result is `args[0]`. An `object[]` placeholder (or `null`) gives
`DISP_E_TYPEMISMATCH` because the out array is `SAFEARRAY(IDispatch)`. `edge.Faces` failed on every
edge for months, so "0 open edges" meant "couldn't read", not "closed" (confirmed live 2026-09-21).

## Face style, profile plane, cutouts, revolve axis

**Face color (`FaceStyle`) — confirmed live 2026-09-21:** the name property is **`StyleName`**
(there is no `Name`: `DISP_E_UNKNOWNNAME`). `Document.FaceStyles.Item("name")` finds a style by
name; a missing name throws HRESULT `0x80040B50`. `FaceStyles.Add(name, "")` + `Diffuse{Red,Green,
Blue}` (0..1) + `Body.SetFacesStyle(n, Face[] by-ref, style)` paints, and `Face.Style.StyleName`
reads it back. Send **one call per body**: faces from different bodies in one call gave `E_FAIL`.
The paint **survives a later `FaceOffsets.AddEx`** (ordered): the offset face keeps the style.

**Ask the profile where its plane actually is — never deduce it from which RefPlane you used.**
`Profile.Convert2DCoordinate(x2d, y2d, [out] x3d, [out] y3d, [out] z3d)` and
`Profile.Convert3DCoordinate(x3d, y3d, z3d, [out] x2d, [out] y2d)` (all `[out]`, so by-ref
`ParameterModifier` as usual). Three calls to `Convert2DCoordinate` — `(0,0)`, `(1,0)`, `(0,1)` —
give the plane's **origin** and its two in-plane unit vectors in 3D; their cross product is the
**normal**. With that frame you can:
- decide whether a plane *contains* a given axis (normal ⟂ axis **and** the axis point's signed
  distance ≈ 0) — and pick or build the sketch plane by testing instead of guessing;
- **verify** an `AddParallelByDistance` landed on the right side, so a wrong `NormalSide` fixes
  itself instead of producing geometry in the wrong place;
- draw a profile from **real 3D part coordinates** (`Convert3DCoordinate` each point) and never
  reason about which local sketch axis is which. This is the single biggest source of
  sign/axis errors in sketch-driven modeling, and it just goes away.
(Units: these take/return METRES like everything else.)
One measured case, to show why: on a new synchronous part of SE 2026 (226.00.10.03), RefPlane index 2
(normal +X) gave a profile with **U = Y and V = Z**: a Ø6 circle at (U 8, V 15) mm extruded symmetric
came out with its axis at Y 8, Z 15, along X (AutoEDM bridge, 2026-11-14). Another plane, version or
template can differ: ask the profile.

**Cutouts.** `ExtrudedCutouts`: `AddFinite(Profile, ProfileSide, ProfilePlaneSide, Depth)`,
`AddThroughAll`, `AddFromTo`, `AddFiniteMulti(nProfiles, ProfileArray, …)` — and note there is
**no `AddSync*` variant at all** on `ExtrudedCutouts` (unlike `Holes`), so on a synchronous part
you are calling an ordered method; check the body actually changed.
`RevolvedCutouts` **does** have sync: `AddFiniteSync(Profile, RefAxis, ProfileSide,
[ProfilePlaneSide], [AngleofRevolution])` plus the ordered `AddFinite(...)` of the same shape.
`AngleofRevolution` is in **radians** (2π = full turn).

**The `RefAxis` for a revolve comes from the profile, not from a collection.** `RefAxes` has
`Item`/`Count` but **no `Add`**. The way to get one:
```
line    = profile.Lines2d.AddBy2Points(x1,y1,x2,y2)   // along the axis
profile.ToggleConstruction(line)                       // keep it out of the closed contour
refAxis = profile.SetAxisOfRevolution(line)            // -> RefAxis
profile.End(1)
```
(`ToggleConstruction(Element)` and `IsConstructionElement(Element)` are both on `Profile`.)

## Bounding boxes

**Face bounding box, robust order.** `Face.GetRange`/`GetExactRange` (`[in,out]` SAFEARRAY,
allocated, by-ref) first; if the binder won't populate them, fall back to iterating
`Face.Vertices` and reading `Vertex.GetPointData(ref point)` (`[in,out]`: pass an allocated `double[3]`; meters) to
build the AABB from boundary points. If the object **isn't actually a `Face`** (e.g. a
surface body or edge picked up from a user `SelectSet`), `GetRange`/`GetExactRange` throw
`DISP_E_UNKNOWNNAME (0x80020006)` and `.Vertices` is absent — so guard the read and skip
non-faces (or descend into `item.Faces[igQueryAll]` when the item is a body/surface).

**A per-face bbox loop can silently UNDERSHOOT — even on a genuine Face** (found
2026-07-17, AutoEDM). A curved/blend face threw `DISP_E_UNKNOWNNAME` on **both**
`GetRange` and `GetExactRange`, **and had no `Vertices` property at all** (all 3 fallbacks
failed on that one face). Code that skips failed faces when accumulating a bounding box
(`if (TryGetRangeMm(f, ...)) { merge } ` with a silent `continue` otherwise) then computes a
bbox that's **too small if the skipped face happened to be the extreme one** (e.g. the apex
of a domed/rounded cap) — no exception, no obviously-wrong number, just a plausible-looking
box that's short by however much that face stuck out. **Fix: don't trust the per-face loop
alone — also read the parent BODY's own `GetRange`/`GetExactRange`** (same by-ref SAFEARRAY
shape, works on `Body`/`CopySurface` items too, confirmed live) and **expand** (never shrink)
the per-face box with it. The body-level range doesn't depend on any single face succeeding,
so it catches what individual faces silently drop.

**`GetRange` is a PADDED box on B-spline edges — `GetExactRange` is the tight one** (found
2026-09-16, AutoEDM). They are not interchangeable, and the difference only shows up on
spline geometry. Measured on a BlueSurf lofted between two horizontal splines, same edge,
same call shape:

```
Edge.GetRange       ->  Z -0.0050 .. 0.0050   (Δ = 0.01000 mm)
Edge.GetExactRange  ->  Z  0.0000 .. 0.0000   (Δ = 0.00000 mm)
```

The rim edge is *exactly* planar; `GetRange` inflates it by ~±0.005 mm per side (the pad
tracked the body diagonal, ~0.04% of it, not a fixed epsilon). On **lines and arcs the two
agree**, so code that has only ever seen analytic geometry looks correct for years and then
fails the first time a profile is a spline.

**On a whole BODY the pad can be millimetres, not microns.** A 58.35 × 48.93 × 20.01 plate whose real Z
runs 0 → 20.01 came back from `Body.GetRange` as −4.795 → 24.808. The plate had two inclined holes
plugged with stitched surfaces, so its faces included B-spline plug disks (SE 2023, 2026-12-10).
`GetExactRange` gave 0 → 20.013.

The bad range broke two things:
- the "thinnest side of the body" came out as the wrong axis;
- a hole meant to run "from one face of the body to the other" started 4.8 mm in the air.

**Consequence: pick the method by what the number is FOR.**
- *Deciding whether something is planar / horizontal / degenerate* — anything compared against
  a tight tolerance: use **`GetExactRange`**. A micron-level test against a padded box
  rejects geometry that is perfectly flat, with no error and a plausible-looking number.
- *Grouping by proximity, sizing stock, reserving clearance* — use `GetRange`; a box that
  only ever errs **larger** is the safe one there, and 10 µm of slack is free.

So keep **two** helpers rather than reordering one. In AutoEDM this is `TryGetRangeMm`
(loose-first, unchanged for the electrode/machinability paths) alongside
`TryGetExactRangeMm` (exact-first, used by the WEDM planarity test). Reordering the shared
one would have silently changed every already-validated feature.

The same warning applies to the circular-edge trick above: the axis is the direction whose
extent is ~0, and "~0" is only really ~0 with `GetExactRange`.

## Derived curves, corner radii, positioning by mates

**`Constructions.DerivedCurves.Add` kills the source surface AND its edges** (found 2026-09-16,
AutoEDM). `Add(nEdges, Edge[] typed, CurveType)` works — `igDCComposite=1`, and the resulting
`DerivedCurve` exposes `Name`/`Visible`/`Edges[igQueryAll]` so a later pass can read it back.
But it regenerates the construction tree, and **everything you were holding from the surface it
came from dies with it**: in one run only the *first* Add of the session succeeded, and every
later one returned `E_INVALIDARG (0x80070057)` — even a single-edge call. Re-reading the cached
surface object after that first Add returned edges that matched **nothing**, neither by
`Edge.ID` (SE renumbers them) nor by geometry, so a surface whose edges were read *after* the
first Add produced nonsense contours: one-edge "loops" that never close.

This is the same family as the `RPC_E_DISCONNECTED`/`0x80010114` traps (`errors.md`), but it does not
announce itself — no disconnect error, just an invalid-argument on the *next* call and silently
wrong geometry reads. The pattern that fixes it generalizes to any feature-creating loop:

1. **Read everything first, with the model untouched**, and keep only identities, never COM
   proxies: for a feature, its index in its collection plus its body bounding box and face count;
   for an edge, its `ID` *and* a geometric key (endpoints + exact bbox, rounded).
2. **Then create**, and before *each* `Add` re-acquire the whole chain — document from
   `Application.ActiveDocument` (the Application never disconnects), the feature by scanning its
   collection for the matching fingerprint, the edges by matching identity — falling back from ID
   to geometry, because only the geometry survives a renumber.
3. Log how many edges matched by ID vs by geometry. That number is what tells you the model
   regenerated underneath you, and it is invisible otherwise.

Confirmed on the same part that used to fail: with the read/create split in place, **7 derived
curves in one run, every `Add` accepted, zero `E_INVALIDARG`** — where before it was one curve
and then nothing. Worth applying preemptively to any loop that creates one feature per iteration
off a shared parent.

**A corner radius comes back as `igEllipse`, not `igCircle`** (found 2026-09-16, AutoEDM).
`Edge.Geometry.Type` on the fillet edges of a profile read **167551107 = `igEllipse`**
(`GNTTypePropertyConstants`: `igVertex`=167551101, `igBSplineCurve`=167551103,
`igCircle`=167551105, `igEllipse`=167551107, `igLine`=167551109). An ellipse whose
`MinorMajorRatio` is 1 **is** a circular arc — so a `switch` that only handles `igCircle`
silently degrades every radius to a stroked polyline, while SE's own "Save As IGES" writes
the arcs perfectly. That contrast (our export vs. `SaveAs`) is the symptom to recognize.

The `Ellipse` interface is **not** `Circle`: no `Radius` property. It has `MinorMajorRatio`,
`GetCenterPoint`, `GetAxisVector`, `GetMajorAxis` and `GetEllipseData([out] CenterPoint,
[out] AxisVector, [out] MajorAxis, [out] MinorMajorRatio)`.

**And `MinorMajorRatio` is not a usable test either** — SE reported **0.9999** for the corner
radii of a profile, so `ratio == 1` (even at 1e-6) still stroked every one of them to a
polyline. Treat the declared ratio as commentary, not evidence.

What works is measuring the geometry: take the two endpoints **plus interior samples** along
the edge (`GetPointAtParam` at ¼, ½, ¾ of `GetParamExtents`) and require all of them at the
same distance from the centre, within the tolerance the output actually needs. Don't trust
the length of the `GetMajorAxis` vector either (unverified whether it is a unit vector or the
semi-axis). Endpoints alone are never proof — a real ellipse cut symmetrically has endpoints
equidistant from the centre — and three points are exactly a circle, so sample more than
three or the interior point cannot disagree. Failing the check, fall back to the polyline
instead of emitting a wrong arc, and **log the measured radius spread in mm**: that number
says whether the tolerance is too tight or the curve is genuinely an ellipse, which the
ratio never did.

**Positioning a part by mates (alternative to `PutOrigin`).** When an exact origin isn't
enough, constrain the occurrence: `Ref = AssemblyDocument.CreateReference(Occurrence, Face)`
for each side, then `Relations3d.AddPlanar(Ref1, Ref2, NormalsAligned, cp1[3], cp2[3])`
(**`NormalsAligned`: this line is DISPUTED — see `assembly-relations.md`.** Field evidence
from a 45-relation mold base says the flag reads BACKWARDS, i.e. face-to-face CONTACT =
`true` and FLUSH = `false`, and that the "intuitive" value flipped a plate 180°. A 2026-10-17
re-test could not settle it, because it used perpendicular faces. Verify empirically in your
case before trusting either reading.) And `AddAxial(cylRef1, cylRef2, NormalsAligned)`
for holes/pins. `PutOrigin` stays the simplest path when the placement is a pure translation.
