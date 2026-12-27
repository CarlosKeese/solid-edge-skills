# Surfaces and booleans — real call signatures

Construction collections (copy, offset, inter-part), surface features, what the live `Model` exposes for surface→solid and booleans, stale-PIA traps (SE 2023, from the dump). API references: `api-signatures.md` (confirmed facts, undo, groups, scale, multi-body, links), `surfaces-and-booleans.md`, `geometry-and-topology.md`.

## Contents
- Modeling the electrode
- Surface construction features intra-part
- What the live Model exposes: attach, unite, booleans
- Stale PIA vs live methods
- Patching an open boundary; typed arrays of mixed surfaces
- Plugging a hole with surfaces; a face replaced by a plane
- Ruled, swept, lofted and BlueSurf surfaces
- BlueSurf between curved faces, and stitching it into a real part
- A surface that says OK and has no body (synchronous)

## Modeling the electrode — real call signatures (SE 2023, from the dump)

The surface-copy / offset operations are **collection properties on
`PartDocument.Constructions`**, not direct methods — that's why introspection shows
them with `cParams=0`. You call `.Add(...)` on the returned collection; the result object is the **return value** (there is no `[out]` arg — typelib, both builds):

| Step | Call |
|---|---|
| Copy burn faces (associative) | `Constructions.CopySurfaces.Add(NumberOfFaces, FaceArray, [opt]InternalBoundary, [opt]ExternalBoundary) → CopySurface` |
| Spark-gap offset (electrode SHRINKS → inward side / negative sense) | `Constructions.OffsetSurfaces.Add(Side, offsetDistance, FaceSet, [opt]Boundary) → OffsetSurface` |
| In-context associative link | `InterpartConstructions.Add(AsmSource) → InterpartConstruction` / `Add2(PartTarget, AsmSource) → InterpartConstruction` |
| Bring a whole part, **keeping colors** | `CopyConstructions.Add(FileName, X/Y/ZScale, MirrorPlane, FamilyOfPartsMember, CoordinateSystem, IncludeDesignBody, …, CopyColors) → CopyConstruction` — set `CopyColors=true` so face Ra colors survive |
| Linked Part Copy as DESIGN body (ordered) | `Models.AddCopiedPart(FileName, …)` → `Models.Item(1).CopiedParts.Item(1)`; `LinkMaterial = true`. **No color option** (typelib nor IDispatch: `CopyColors`/`LinkColors`… → `DISP_E_UNKNOWNNAME`), although the UI dialog has "Copy colors". Geometry follows the source file; **colors never do** — not even `CopyConstruction` with `CopyColors` re-copies a changed color (measured 2026-10-27, `tools/PartCopyProbe --cores`). `Face.ID` of the copy = source `Face.ID`, stable across updates → paint by ID from a temporary `CopyConstructions.Add(…, CopyColors=true)`, then delete it (`ProcessDrawingBuilder.CopySourceColors`). `Models.AddByConstruction(cc)` turns a construction into the design body but **drops the colors** |

> ⚠️ **Fed ANOTHER part's faces, `CopySurfaces.Add` and `InterpartConstructions` exist in the typelib but do NOT work via COM** (the file-based `CopyConstructions.Add` / `AddCopiedPart` rows do) — see
> "Inter-Part Copy via COM is effectively blocked" in `api-signatures.md`. They're documented here for reference;
> in practice, model on the part itself (`modeling-recipes.md`) or have the human do the associative copy.
>
> Leads that were written down and **never executed** (all in the typelib), in case the file route ever falls
> short: `Face.GetReferenceKey` → `Occurrence.CreateTopologyReference(key)`; `AssemblyDocument.CreateReference2`
> (the `IDispatch` sibling of `CreateReference`, which did return references that `CopySurfaces`/`IPC` then
> refused); `Models.AddBodyByTag(tag)` across documents; and the `PartDocument` link family
> (`HasInterpartLinks`, `BreakAllInterpartLinks`, `FreezeAllInterpartLinks`,
> `GetContainerDocumentAndOccurrenceOfIPADoc`).

## Surface construction features intra-part

**Surface construction features DO work *intra-part* (SE 2023, confirmed Logs 57/58).** The
inter-part block is only about copying *another* part's faces. Within a **single part** (e.g.
after a human copies the burn faces into the electrode part), the `Constructions` surface
collections work — real signatures from the dump (last `[opt]` args omitted-OK):

| Op | Call |
|---|---|
| Copy this part's own faces → a surface | `Constructions.CopySurfaces.Add(NumberOfFaces, FaceArray SAFEARRAY(IDispatch), [opt]InternalBoundary, [opt]ExternalBoundary) → CopySurface` |
| Stitch surfaces into a (closed→solid) body | `Constructions.StitchSurfaces.Add(NumberOfSurfaces, SurfaceArray SAFEARRAY(IDispatch), [opt]Heal, [opt]Tolerance) → StitchSurface` (also `AddByMultiple`) |
| Offset a surface (spark gap) | `Constructions.OffsetSurfaces.Add(Side FeaturePropertyConstants, offsetDistance double, FaceSet IDispatch, [opt]Boundary) → OffsetSurface` |
| Thicken a surface into a solid | `Models.AddThickenFeature(…)` |

**⚠️ Reflection-of-interop LIES about what the live Model exposes — the live SPY/DIAG is the
truth (hard-won, 2026-07-15).** An earlier version of this skill claimed "`ExtendSurfaces,
IntersectSurfaces, TrimSurfaces` live on the Model" — because reflecting `Interop.SolidEdge`
finds those interop **types**. **But the live `partDoc.Models.Item(1)` IDispatch does NOT expose
them** — `model.ExtendSurfaces` throws `'System.__ComObject' does not contain a definition for
'ExtendSurfaces'`, and a live DIAG dump of the Model's real 163 members has **no** ExtendSurfaces /
IntersectSurfaces / TrimSurfaces. The interop assembly ships the *type* (some other object or a
newer SE build uses it), but **that type being reflectable ≠ this Model instance implementing it.**
Rule: **reflect the interop for signatures/enum values, but confirm the member EXISTS by dumping
the live object** (`ComDiagnostics.LogMembers`/`DumpObject`) before you build on it.

**…and check the typelib dump for WHICH object owns it before declaring it missing (2026-09-21).**
`ExtendSurfaces` does exist live — on **`ConstructionModel`**, i.e. `partDoc.Constructions.Item(i)`
(`python scripts/apiq.py members ConstructionModel`). `partDoc.Constructions.ExtendSurfaces`
and `Model.ExtendSurfaces` both give `DISP_E_UNKNOWNNAME`; the old probe only looked at those two
and concluded "doesn't exist". The collection is shared (every `Item(i)` lists the same features).
But **`ExtendSurfaces.AddEx` in a SYNCHRONOUS part failed for every input** — types 1/2/3, 0.5/1/2 mm,
8 rim edges or 1, edges from the `Body` or from the `StitchSurface` feature: `E_FAIL` (the first
call of each process gives `E_NOINTERFACE` instead). `Add1(..., TargetSurface=face)` →
`E_INVALIDARG`. Sync `Extend Surface` features made in the UI read back `Distance`/`Target` as
`E_NOINTERFACE` (sync features have no parameters). Automating the extend is still open; the
AutoEDM button only warns when the rim stops below the block.

## What the live Model exposes: attach, unite, booleans

**What the live SE-2023 Model (163 members) ACTUALLY exposes** for surface→solid / boolean
(DIAG-confirmed, with the `.Add` signatures the probe read live):

| Op | Real call |
|---|---|
| Thicken a surface's faces into a solid | `partDoc.Models.AddThickenFeature(Side FeaturePropertyConstants, offset double, nFaces int, Faces SAFEARRAY(IDispatch)) → Model` |
| **Thicken faces of the SOLID itself ("Adicionar espessura"), ORDERED** | `Model.Thickens.Add(Side, offset_m double, nFaces int, Face[] TYPED) → Thicken`. On the wall of a hole, `Side = 2` (igRight) grows into the void and the band merges with the body: a Ø4.05 through hole became Ø2.05 with 1 mm, `Status = igFeatureOK`, face count unchanged. Also fine with a cone below and a tangent R0.5 round above (stepped ejector hole). On another part (Ø4.05 ejector guide, body born from stitched surfaces + subtractions) it returned `igFeatureFailed` on both sides, with 1 and 0.5 mm, standalone and on a copy — **not** an in-context effect, as first suspected; the Ø4.5 relief just below accepted it. Cause not found. Fallback that closed it: a circle of the hole Ø on a plane at the bottom end, `ExtrudedProtrusions.AddFinite(profile, igRight, side, depth_m)` up to the top end, checked by the hole's cylinder disappearing from the body (try the other side if not). Only for a straight cylinder with both edges circles perpendicular to the axis. Live, SE 2023, 2026-12-09 |
| Boolean unite bodies (**Ordered-only in practice — see caveat**) | `Model.Unions.Add(nTargets, TargetArray SAFEARRAY(IDispatch), nTools, ToolsArray SAFEARRAY(IDispatch), SETargetDesignBodyOption, SETargetConstructionBodyOption)` (`igCreateSingleDesignBodyOnNonManifoldOption=2` in `SETargetDesignBodyOption`, `igCreateSingleConstructionGeneralBodyOnNonManifoldOption=1` in `SETargetConstructionBodyOption`; both enums also have a `0` = `igCreateMultipleDesignBodiesOnNonManifoldOption` / `igCreateMultipleConstructionBodiesOnNonManifoldOption` — safer default, doesn't fail the op on a non-manifold result). **`Unions` IS in the stale PIA** (unlike `FaceOffsets.AddEx`, below) — `(SolidEdgePart.Unions)model.Unions` compiles, and tlbimp generated its SAFEARRAY params as `ref Array` (not a plain array) — pass `ref targets, ref tools`. **Array element type is NOT one-size-fits-all — cast each side to what it actually IS, not to a generic `Body`:** a solid Model's target casts fine to `SolidEdgeGeometry.Body[]` (`model.Body`), but a **`CopySurface` tool does NOT implement `SolidEdgeGeometry.Body`** — casting it throws `E_NOINTERFACE` on IID `{09FCA073-DFBF-11D0-A275-080036C5ED02}` (confirmed live, 2026-07-17). A `CopySurface` is already a valid `IDispatch`; type its array element as `SolidEdgePart.CopySurface[]` instead (`new SolidEdgePart.CopySurface[] { (SolidEdgePart.CopySurface)surf }`) — `Unions.Add`'s `SAFEARRAY(IDispatch)` doesn't care that target/tool are different concrete interop types, it just needs each element to genuinely implement *some* real COM interface, not `object`. **CAVEAT (2026-07-20, 2 more real tests, correctly-typed target AND tool):** for a raw/un-stitched surface merging into a solid, `Unions.Add` reliably threw `E_FAIL` when the document was actually in SYNCHRONOUS mode — for that specific surface→solid "attach" use case, use `Model.Attach` or `Model.BooleanFeatures.Add` (next rows), NOT `Unions.Add`. `Unions.Add` may still be the right call for solid+solid merges (e.g. two design bodies) — not re-tested for that case. |
| **Attach a surface directly onto a solid ("anexar"), SYNCHRONOUS, no tree feature created** | `Model.Attach(NumOfObjects: int, psaObjects: SAFEARRAY(IDispatch)*, bAdd: bool, fpcSide: FeaturePropertyConstants) -> void`. Confirmed live 2026-07-20 (AutoEDM). Returns `void` — no new feature registers anywhere; the only trace is the SOURCE `CopySurface`/`StitchSurface` migrating into `Model.Features` (previously only in `Constructions.CopySurfaces`). `fpcSide` is **required** (no `[opt]` in the dump) — try `igRight=2` then `igLeft=1`. **Pass the surface's BODY, not the feature (2026-09-21, 2 parts):** `new SolidEdgeGeometry.Body[] { body }` where `body = surf.Faces[1].Item(1).Body` (Copy/Stitch/SurfaceByBoundary features expose no `.Body`) — with `StitchSurface[]` it was `E_FAIL` on both sides, with the `Body[]` of the SAME surface it attached first try (fpcSide=2; 20→37 and 14→27 faces). The feature array (`CopySurface[]`) worked once in older logs and is kept as fallback. Pass the array by-ref (`ParameterModifier`). A rim lying EXACTLY on the block face (same Z) is enough — no need to penetrate. **Attach the surface the user prepared, not a copy of its faces:** a `CopySurface` of a `StitchSurface`'s faces lies on top of the original and `Attach` gives `E_FAIL`. **Must run in Sync mode** — same silent-no-op-outside-native-mode risk as `AddThickenFeature` if the doc is already Ordered from a previous step. |
| Boolean unite, SYNCHRONOUS-capable alternative to `Unions` | `Model.BooleanFeatures.Add(NumberOfTools: int, Tools: VARIANT, Function: BooleanFeatureConstants, [opt]PlaneSide: VARIANT) -> BooleanFeature`. **With a construction SURFACE as tool it gave `E_NOINTERFACE` in EVERY AutoEDM run (2026-09-10 → 09-21)** — it is a body-vs-body boolean; for surface→solid use `Attach` with `Body[]`. No explicit Target param (implicit = the Model's own body). `Function=3` = `seBooleanUnite` (`1`=Intersect, `2`=Subtract, `4`=PlaneFront, `5`=PlaneBack — `python scripts/apiq.py enum BooleanFeatureConstants`). Less field-tested than `Attach` (found in the same 2026-07-20 probe run, not yet the primary path in AutoEDM). **Fetch the collection via `Type.InvokeMember("BooleanFeatures", BindingFlags.GetProperty, ...)`, not dynamic property access** — `model.BooleanFeatures` threw `E_NOINTERFACE` even though the collection genuinely exists live (PIA-version mismatch, see error table). |
| Boolean subtract (also a hole workaround) | `Model.Subtracts.Add(nTargets, TargetArray, nTools, ToolsArray, DirectionArray SAFEARRAY(SESubtractDirection), targetOpt, constrOpt)` |
| Boolean intersect | `Model.Intersects.Add(nTargets, TargetArray, nTools, ToolsArray, targetOpt, constrOpt)` |
| Redefine/replace solid faces with a surface | `Model.RedefineFaces.Add(nFaces, [in,out] FacesArray, nEdges, [in,out] NonLaminarEdgesArray, [in,out] TangencyTypeArray, FaceMerge SurfaceByBoundaryPatchTopology, ReplaceFacesOnSolidBody bool) → RedefineFace` |
| Also present on the Model | `ReplaceFaces, Thickens, TrimExtendCollection, FaceOffsets, BlankSurfaces, Threads, Holes, Rounds, Chamfers, Attach, Detach, BooleanFeatures` (no ExtendSurfaces/IntersectSurfaces) |

## Stale PIA vs live methods

**The stale PIA can have the COCLASS but be missing individual LIVE methods — check
per-method, not just per-type** (found 2026-07-17: `SolidEdgePart.FaceOffsets` exists in
this project's referenced `Interop.SolidEdge.dll` — a real, castable type — but that type
only has the old 8-param `Add`; **`AddEx` (13-param, multi-face) is simply absent**, because
the referenced interop was generated from an older SE SDK than what's installed. Casting to
`(SolidEdgePart.FaceOffsets)x` compiles fine and `.Add(...)` works — it's only when you reach
for `.AddEx` that you'd get a compile error "does not contain a definition." The fix is the
same one used everywhere else in this skill for members the PIA doesn't know about: call it
via `obj.GetType().InvokeMember("AddEx", BindingFlags.InvokeMethod, null, obj, args)` on the
raw `object`/`__ComObject`, passing the typed SAFEARRAY as a **plain array element** in
`args` (no `ref`, no `ParameterModifier` — those are only needed for true `[out]`/`[in,out]`
params; a pure `[in]` SAFEARRAY(IDispatch) marshals fine as a normal arg through
`IDispatch::Invoke`, same as `AddFiniteExtrudedProtrusion`'s profile array elsewhere in this
skill).

**Quick way to check whether a method exists in the referenced interop DLL before writing
code that assumes it does** (avoids a build-time surprise or a wrongly-guessed `InvokeMember`
call for something that was reachable directly all along):
```powershell
$asm = [System.Reflection.Assembly]::LoadFrom("path\to\Interop.SolidEdge.dll")
$t = $asm.GetType("SolidEdgePart.FaceOffsets")
$t.GetMethods() | Select-Object Name   # AddEx present? Add only?
$t.GetMethod("Add").GetParameters() | % { "$($_.ParameterType) $($_.Name)" }  # ref Array or plain Array?
```
This also answers the "does this SAFEARRAY param need `ref`" question directly (tlbimp
sometimes emits `ref Array` for params the IDL just calls `SAFEARRAY(...)*` with no
`[out]`/`[in,out]` tag) — cheaper than guessing and hitting a runtime marshaling error.

Stitch/offset/copy are on **`Constructions`** (also live-confirmed): `CopySurfaces.Add(nFaces,
FaceArray, [opt]InternalBoundary, [opt]ExternalBoundary) → CopySurface`; `StitchSurfaces.Add(
nSurfaces, SurfaceArray, [opt]Heal, [opt]Tolerance) → StitchSurface`; `OffsetSurfaces.Add(Side
FeaturePropertyConstants, offset double, FaceSet **IDispatch (single object, not array)**,
[opt]Boundary) → OffsetSurface`.

## Patching an open boundary; typed arrays of mixed surfaces

**Patch an open boundary loop ("Limite" / Surface Patch)** — `Constructions.SurfaceByBoundaries.Add(
NumberOfEdges int, [in,out] EdgesArray SAFEARRAY(IDispatch), [opt]NumberOfExcludeEdges,
[opt]ExcludeEdgesArray, [opt]Tangent) → SurfaceByBoundary` (dump of SE 2023,
`_ISurfaceByBoundariesAuto`; `AddEx`/`Add3` add guide wires, FaceMerge, fill preference). One call
per **closed** loop of edges — so the caller has to chain the laminar edges into loops first
(`Edge.GetEndPoints([out] StartPoint, [out] EndPoint)`, two by-ref SAFEARRAY(double) in meters,
same out-param trap as `GetRange`).

> ⚠ **The static PIA disagrees with the typelib on this one — and the PIA is the wrong one.**
> `Interop.SolidEdge` 219 imports it as `Add(int, out Array&, object, object, object)` — an
> **`out`** array, which would NOT carry your edges into the call — while the live SE 2023 dump
> marks the param `[in,out]`. Call it **late-bound via `InvokeMember` with a `ParameterModifier`
> marking that arg by-ref** (works for `[in,out]` and `[out]` alike) instead of through the PIA.
> A reminder that the interop package (219) is older than the SE build (223): where they differ,
> the dump wins.

**Surfaces of different kinds can't share one typed array.** `CopySurface`, `StitchSurface` and
`SurfaceByBoundary` are unrelated interop interfaces (no common base), so a stitch of "the copied
surface + its boundary patches" has **no** valid `SAFEARRAY(IDispatch)` element type. Workaround
that keeps the array homogeneous: harvest every piece's **faces** (`x.Faces[igQueryAll]`) and
build ONE `CopySurfaces.Add(typed Face[])` out of them, then stitch that single surface (to join it to a solid use `Model.Attach`, not `Unions.Add` — see the caveat above).

- **SAFEARRAY marshaling needs a TYPED-element array, not `object[]`.** `List<object>.ToArray()`
  (→ `object[]`) marshals as `SAFEARRAY(VARIANT)` and the call fails with
  **"não foi possível converter argumento N da chamada em Add"** (a binder error, not
  DISP_E_TYPEMISMATCH). Build a typed array whose element type is the interop COM interface:
  `SolidEdgeGeometry.Face[]` / `Edge[]` / `Body[]` (or `SolidEdgePart.Profile[]`). That marshals
  as `SAFEARRAY(IDispatch)`. Cast element-by-element, but **tolerantly**: casting a live
  `__ComObject` to the coclass can throw `E_NOINTERFACE (0x80004002)` when the object **isn't
  actually that type** (e.g. a `SelectSet` item that's a body/edge, not a Face) — skip those and
  log the count, don't let one bad element abort the array.
- **The `ref`-array-reuse trap.** Reusing the SAME `System.Array` variable across two calls with
  `ref` corrupts the second call (seen as **"converter argumento 0"** — the error even points at
  the wrong arg). **Rebuild a fresh typed array for each call**, and pass `[in]` array params
  **by value** (no `ref`) — only genuine `[in,out]`/`[out]` params need `ref`. (`AddThickenFeature`'s
  `Faces` is `[in]`; `RedefineFaces` marks its arrays `[in,out]`.)
- **A surface→solid pipeline with what actually exists:** create/verify a `CopySurface`
  (`CopySurfaces.Add(typed Face[])`) → **`AddThickenFeature`** the burn faces toward the block
  (overshoot INTO the block so they overlap) → **`Unions.Add(blockBody, thickenedBody)`**. The
  earlier "ExtendSurfaces.Add1 → IntersectSurfaces.AddByAutoTrim → Unions" pipeline **does not
  run** (first two calls don't exist on the live Model). `RedefineFaces`/`ReplaceFaces` (Replace
  Face) is the alternative — but the surface must cover the solid's whole face cross-section.
- **`AddThickenFeature` side is unknown up front** — the surface normal decides which way it
  thickens; try both `Side` values and keep the one whose new body reaches toward the block
  (measure the new body's max Z), deleting the wrong-way body. A thicken that fails mid-op can
  **poison the proxy** (next `Holes.AddSync` → `E_FAIL`) — so isolate it (see the isolation rule right after the error table in `errors.md`).
- Full `Constructions` set (SE 2023, 43 members) worth knowing: `BlueSurfs, BSplineSurfaces,
  CopyConstructions, CopySurfaces, ExtrudedSurfaces, InterpartConstructions, LoftedSurfaces,
  MidSurfaces, OffsetSurfaces, PartingSurfaces, RevolvedSurfaces, RuledSurfaces, StitchSurfaces,
  SurfaceByBoundaries, SweptSurfaces, UnitedBodies, WrapSketchs`. Measured recipes for `RuledSurfaces`,
  `SweptSurfaces`, `LoftedSurfaces` and `BlueSurfs` are in their own section below.
- A user **`SelectSet`** of individual faces gives you the faces (enough for a footprint bbox and
  for `CopySurfaces.Add`) — you no longer need the human to do "Surface→Copy" by hand; auto-create
  the CopySurface from the selected faces with the typed `Face[]` array.

## Plugging a hole with surfaces; a face replaced by a plane

**Plug a through hole whose ends `DeleteFaces` cannot close (inclined hole, elliptic mouths), ORDERED**
(SE 2023, 2026-12-10, copies of two process parts; Ø10 hole ~18° off the plate normal, both mouths elliptic):

1. `Constructions.SurfaceByBoundaries.Add(1, Edge[]{mouth edge}, Missing, Missing, Missing)` on each mouth: an
   elliptic edge closes too.
2. `Constructions.CopySurfaces.Add(1, Face[]{hole wall}, Missing, Missing)`.
3. `Constructions.StitchSurfaces.Add(3, Body[]{copy, patch 1, patch 2}, true, Missing)`: check `IsSolid` on the
   stitched body.
4. `Model.Unions.Add(1, Body[]{model body}, 1, Body[]{stitched body}, 0, 0)`: `igFeatureOK`, and the hole is gone.

Notes on the route:
- Pass the typed arrays by value; no `ParameterModifier` was needed.
- So in ordered, a **closed** stitch does unite with `Unions.Add`. That is the exception to "use `Attach`, not
  `Unions`" above, which is about open surfaces.
- After the union, the six `ConstructionModel` bodies answer `Body` with E_FAIL: they were consumed.

What failed on the same parts:
- `Unions.Add` with the two boundary patches directly as tools (options 0,0 and 2,1).
- Stitching a 3-face copy on its own: `igFeatureWarned`, not solid.

**A boundary patch on a non-planar edge is a warped B-spline disk.** One mouth edge varied 0.1 mm in Z, and its
patch came out B-spline, not `igPlane`. Flatten it with the next recipe.

**Replace a face with a plane: `Model.ReplaceFaces.Add(FacesToReplace, ReplaceSurface) → ReplaceFace`**
(2 parameters, dump). With the face and a `RefPlane` parallel to the base plane at the wanted level, it returned
`igFeatureOK`, and the neighbouring faces extend to meet the plane. Proven on:
- the conical end caps of a thickened band (two caps, copy of a process part);
- the warped plug disk above (an adjacent chamfer extended).

Choose the replace over a delete: **`DeleteFaces` of a conical cap also returns OK, but SE heals by extending the
neighbouring countersink cone** into the hole. The pocket only shrinks instead of getting a flat bottom.

## Ruled, swept, lofted and BlueSurf surfaces

Measured on SE 2026 (226.00.11.04), 2026-12-26, out of process, on throwaway parts: a 40 × 50 × 20 mm block or
sketches alone. "Works" means `igFeatureOK` **and** the box of the new face was the expected one, and so was
its area where a plain formula gives it (flat, cylinder, cone). Lengths in metres.

| Surface | Call that works | Ordered | Synchronous |
|---|---|---|---|
| Ruled | `RuledSurfaces.Add(1, Edge[]{edge}, planeOrAxis, length, angle, type, direction, side)` | yes | yes (types 1, 2, 4 tried) |
| Swept | `SweptSurfaces.AddEx(1, path[], pathType, 1, section[], sectionType, origins, 0, igNone, igNone, caps)` | yes | yes |
| Lofted | `LoftedSurfaces.Add(n, sections[], int[] types, object[] origins, igNone, igNone, igNone, 0.0, igNone, 0.0, 0, Missing, caps)` | yes | **no body**, see the next section |
| BlueSurf | `BlueSurfs.Add(n, curves[], origins[], igNatural, 0.0, igNatural, 0.0, nGuides, guides[], igNatural, 0.0, igNatural, 0.0, caps, false)` | yes | yes |

`igNone` = 44, `igNatural` = 113, `igProfileBasedCrossSection` = 48, `igEdgeBasedCrossSection` = 49. An open sketch
used as a path or section is closed with `Profile.End(0)`; a circle with `End(1)`.

**Ruled**
- `planeOrAxis`: a null IDispatch for tangent (1) and natural (3); a planar **`Face`** for normal-to-plane (2) and tapered
  (4); an **`Edge`** for along-an-axis (5). A `RefPlane` gives `E_NOINTERFACE`.
- **The angle is in radians**: 0.1745 on 5 mm moved the far edge 0.868 mm (5·sin 10°). Passing 10 is accepted and means 10 rad.
- **One edge per call.** 2 or 4 edges of the same face gave `igFeatureFailed` (types 1 to 4 tried).
- `direction` flips the way it grows for types 2 and 4; `side` flips the taper of type 4 and changed nothing in type 2.
  Neither changed type 1. The two types do not agree on which way `direction = 1` goes: measure the box.
- Natural (3) with `direction = 2` gave `RPC_E_SERVERFAULT` (an exception inside SE), once, not repeated. Use 1.

**Swept**
- Use `AddEx`. Its `Origins` is a VARIANT: `int[]{0}` for a circle, `object[]{ double[]{x, y} }` (sketch coordinates of the
  start point) for an open section. The path can be a model edge (type 49).
- Do not pass a `Profile` as origin to `Add`: it worked once with a straight path; with an arc path it gave
  `RPC_E_SERVERFAULT`, and every later sweep in that document gave `E_FAIL`.
- `Origins` as `Missing` failed (`CO_E_OBJNOTCONNECTED`, `E_FAIL`), but each time after another failure or a `Delete`: not isolated.
- `caps = true` on a circle gave 3 faces and a closed body (`IsSolid`).

**Lofted**
- `Origins` must be a VARIANT array, `object[]`: `0` for a circle, `double[2]` for an open profile, the start `Vertex` for an
  edge. An `int[]{0, 0}`, a `Profile[]`, a flat `double[]`, a typed array of vertices or `Missing` gave `E_INVALIDARG`.
- 3 sections work in one call.
- **Deleting the feature (ordered) can take the reference plane made for its section with it**: in one run
  `RefPlanes.Count` dropped by one, in another the plane's proxy was disconnected (`CO_E_OBJNOTCONNECTED`). The sketches
  stay.

**BlueSurf**
- A section is **not** a `Profile`: pass `Profile.CurveBody.Curves`, and as origin `Profile.CurveBody.CurveVertices.Item(1)`.
  A circle has no vertex (`Item(1)` is null): pass null. From model edges: the `Edge` and its start or end `Vertex`.
- These arrays mix types and hold nulls, so no typed array fits: `DispatchWrapper[]` works. With no guides, pass 0 and two nulls.
- **Origins must be matching ends.** Two parallel edges with vertices on opposite ends gave `igFeatureFailed`.
- Two guides, one through each end of the sections, work.
- **A middle section cannot be a sketch curve.** With 3 or more sections the first and the last may come from sketches, but a
  sketch curve in between gives `igFeatureFailed` (line, arc, circle; also as `Edge` item, `CurveBody` or from
  `Sketches.Add`; the vertex is not the problem). The cause is the curve's source: the same line as a sheet edge works. Two ways to turn the sketch into an edge:
  - `DerivedCurves.Add(1, DispatchWrapper[]{ Profile.CurveBody.Curves.Item(1) }, 1)`, then `Edges[1].Item(1)` of the result and
    its `StartVertex`. An `Edge[]` typed array gave `E_INVALIDARG` here. 3 and 4 sections passed through every section (0.000 mm).
  - `ExtrudedSurfaces.AddFinite(1, Profile[], 2, 0.001, false)` and the edge that lies on the sketch plane. Deleting that
    helper surface makes the BlueSurf fail. Whether a derived curve can be deleted was not tested.
- **In synchronous, make the derived curves first and draw the end sketches after.** Creating one consumed the sketches already
  drawn (`ProfileSets.Count` 3 → 1) and their curves, read before, gave `E_INVALIDARG`. The same order works in ordered.
- More sections on a good surface (sheet edges, ordered): `SetCrossSections(3, ...)` alone turns it to failed; `SetOrigins(3, ...)` right after brings it back.
  `GetCrossSections` returns one `Edge` per section (in synchronous it gave `E_FAIL`). `InsertSketch(plane)` returned with no error and changed nothing.
- **Tangency works only where the edge belongs to a single face.** Measured by the normal of the new face at the seam:
  between two sheets, and from a one-face `CopySurfaces` copy, it equals the neighbour's normal.
  - An edge shared by two faces (a block edge, or a sheet of two faces) leaves **that end free, with `igFeatureOK` and no warning**; with
    both ends like that (two edges of the same block) the result is the same flat face as `igNatural`. The property still reads back what was set.
  - **Fix: copy only the face it must be tangent to** (`CopySurfaces.Add(1, Face[])`) and use the edge of the copy. Copying the top or
    the side face chooses which one it follows. Works in ordered and synchronous. Curved neighbours: next section.
- Tangent types: `igTangent` (50) and `igCurvatureContinuous` (171) leave away from the neighbour; `igTangentInterior` (143) and
  `igCurvatureContinuousInterior` (245) leave back over it. The magnitude scales the pull; 0 gave the same face as 1.
  To check a seam: `Face.GetParamAtPoint`, then `GetNormal`, and `GetPointAtParam` to confirm the point: once the parameters came back 11 mm off (pass an empty guess array, next section).
- `igNormal` (20) needs a section that defines a plane: right with arcs, `igFeatureFailed` with straight lines. `igReverseNormal` (192)
  and `igParallelToPlane` (144) failed with arcs too.
- Deleting the surface and its helper curves left reference planes made earlier disconnected (`CO_E_OBJNOTCONNECTED`):
  create the planes again.

**Read `Edge`, `Vertex` and `Face` proxies again before each `Add`.** An edge survived several ruled `Add`/`Delete` rounds,
but after a BlueSurf was added and deleted `Edge.StartVertex` gave `E_FAIL`. The same goes for the `Face` handed
to `OffsetSurfaces.Add` after a `CopySurfaces.Add` (`E_FAIL` with the old one, fine with a new one).

The official SDK pages of `SweptSurfaces.Add` and `BlueSurfs.Add` carry a full example, and `Models.AddLoftedProtrusion` one
for the mixed `Origins` array. They were the source of the argument shapes; the results above were measured.

## BlueSurf between curved faces, and stitching it into a real part

Measured on SE 2026 (226.00.11.04), 2026-12-27, out of process, **ordered**, on a copy of a real mold part (364 faces, 27 of them
splines). Test: take a curved face with 4 edges, rebuild it with `BlueSurfs.Add` from its neighbours, and compare with the
original face. Angles are between the normals of the new face and of the neighbour, at 5 points along each seam.

**The recipe for a tangent patch over a hole in a curved region**
1. One `CopySurfaces.Add(1, Face[]{neighbour})` **per neighbour**, and take the matching edge of each copy.
2. Two opposite edges are the sections, with matching end vertices; the other two are the **guides**, also from one-face copies.
3. `BlueSurfs.Add(2, {e1, e2}, {v1, v2}, 50, 1.0, 50, 1.0, 2, {g1, g2}, 50, 1.0, 50, 1.0, false, false)`.
4. Measure the seams and the area (below): the status does not tell.

| Face rebuilt (range over 4 faces: 3 splines, 1 torus) | Angle at the seams | Distance to the original |
|---|---|---|
| `igNatural` (113) | 43° to 75° | 0.29 to 1.36 mm |
| `igTangent` (50), magnitude 1 | up to 1° | 0.11 to 0.57 mm |
| `igCurvatureContinuous` (171), magnitude 1 | up to 0.05° | 0.06 to 0.53 mm |
| `igTangent` + 2 guides free (113) (2 faces) | sections 0.2°, guides up to 6.4° | 0.04 and 0.05 mm |
| `igTangent` + 2 guides tangent (50) (2 faces) | 0.2° on all four | 0.09 and 0.15 mm |

- **The tangency works with curved neighbours** (cylinder, torus, spline), the same way as with flat ones.
- **An edge taken from the solid ignores the tangency here too**, `igFeatureOK`, no warning: 74° and 75°, the same as `igNatural`.
- The magnitude has effect here: from 0.5 to 3 the patch got fuller, the area went from 5.68 to 7.13 mm² (original 7.43) and the
  worst angle fell from 1.98° to 0.21°. On another face 0.5 gave 3.9° and 3 gave 0.11°. Below 1 is worse.
- **Curvature can return `igFeatureOK` with a wild face**: on a long narrow cylinder (52 mm long, sections of 1.4 mm) the area came out
  1651 mm² for 82, with perfect angles at the seams. Compare the area or the box with what you expect.
- Curvature on sections and guides at once: fine on one face (up to 1.1°), `igFeatureFailed` on another. `igTangentInterior` failed on 3 of 6.

**Measuring a seam: give `Face.GetParamAtPoint` an EMPTY guess array** (`double[0]`). With zeros as the guess it returned a parameter
outside the face's `GetParamRange` (0.078 for a range of 0.50 to 0.75) with flag 0, and with 5 points it gave `E_FAIL`. Empty, every
point came back within 0.001 mm. It probably explains the 11 mm error noted above.

**Stitching** (all the other 363 faces copied in one `CopySurfaces.Add`, plus the patch; `Body[]` of the two)

| Stitch of 363 faces + | `Heal` | `Tolerance` | Closed (`IsSolid`) | Volume against the part (3 864 858 mm³) |
|---|---|---|---|---|
| the original face (control) | true | default | yes, 364 faces | +0.38 mm³ |
| patch with tangent guides | true | default | yes, 364 | +0.14 |
| patch with tangent guides | false | default | yes, 364 | −0.24 |
| patch without guides (gaps at two sides) | false | default, 1e-5, 1e-4 m | **no** | — |
| same | false | 1e-3 m | yes, 364 | −11.5 |
| same | true | default | yes, **366** | −1.1 |
| same | true | 1e-4 m | **no** | — |

- **`igFeatureOK` does not mean closed.** Every "no" above was OK. Read `Constructions.Item(Count).Body.IsSolid`.
- **`Body.Volume` of an open body is garbage**, not an error: 316 000 000 mm³ here. Check `IsSolid` before the volume.
- Defaults when omitted: `Heal` false, `Tolerance` 1e-6 m.
- **`Heal = true` closes gaps by ADDING faces** (two slivers of 0.10 and 0.93 mm²): compare the number of faces with the expected one.
- A bigger tolerance also closes, by moving the geometry (1 mm changed the volume by 11.5 mm³, the good patch by 0.14). And with
  `Heal` true, 1e-4 did not close what the default did. Fix the patch with guides before touching the tolerance.
- One surface alone gives `igFeatureWarned` (1216476312).
- A stitch with a face that is already in the other body returned OK, not closed.

Not measured: this in synchronous, a patch with 3 or 5 sides, and putting the closed stitch back as the part's body.

## A surface that says OK and has no body (synchronous)

In a **synchronous** part, `OffsetSurfaces.Add` and `LoftedSurfaces.Add` return `igFeatureOK`, and the feature's
`Faces[igQueryAll]` even shows the right face (box and area correct). But the surface is unusable (SE 2026, 2026-12-26):
- `Constructions.Item(i).Body` and `.BodyName` give `E_FAIL`, also after a `Recompute`;
- it does not appear in the feature tree (offset);
- `CopySurfaces.Add` of that face fails (`0x807B000D` for the offset, `E_FAIL` for the loft).

So the check after a surface `Add` is `Constructions.Item(Constructions.Count).Body`, not `Status` or `Faces`. `Delete` on the
returned feature removes it. In **ordered** both work, and `OffsetSurface.offsetDistance` can be changed afterwards.

Other differences seen between the two environments:
- `CopySurfaces.Add` works in both; in synchronous it also adds a feature to `Model.Features`.
- `CopySurface.Suppress` gives `CO_E_NOT_SUPPORTED` in synchronous. In ordered it works, and the suppressed body does not answer.
- Copying all the faces of a block gives a closed body (`IsSolid`).
