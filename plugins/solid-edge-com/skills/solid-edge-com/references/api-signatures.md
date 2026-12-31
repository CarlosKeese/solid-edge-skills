# Confirmed API facts and signatures (SE 2023, v223.00.13.05)

Verify every numeric value against the dump for your own version before trusting it.

API references: `api-signatures.md` (confirmed facts, undo, groups, scale, multi-body, links), `surfaces-and-booleans.md`, `geometry-and-topology.md`.

## Contents
- Confirmed facts: connecting, face color, face traversal, bbox, occurrence transforms, in-place editing, SAFEARRAY marshaling
- Ordered-tree GROUPS, feature faces, and the revision property
- Rounds / Chamfers / in-context part
- Standardising the saved view (the file thumbnail)
- Reading assembly links WITHOUT Solid Edge
- Physical properties and occurrence moves
- Scale body
- Multi-body in an ordered part
- Undo, "preview", and what silently EMPTIES the user's undo stack
- Foreign import, facets from Python, and assembly picks

## Confirmed facts (SE 2023, v223.00.13.05) — verify against the dump for other versions

- **Connect**: `SolidEdge.Application` ProgID; assembly `Document.Type == 3` (`.asm`).
- **Face color** lives in THREE different places — SE's "paint" command defaults to the
  **feature**, not the face, so you must handle all three:
  1. **Per-face** paint: `face.Style.Diffuse{Red,Green,Blue}` (0..1, ×255) or
     `Style.GetDiffuse(out r,g,b)`. **`face.Style` is `null`** if the paint is not a
     per-face override.
  2. **Feature** paint (the common default!): NOT visible on the face — `face.Style` is
     null and `Face.GetRGBAVals` returns the **body** color, not the feature paint. Read it
     from the feature: `PartDocument.Models.Item(m).Features.Item(i).GetStyle()` gives a
     Style with the same `Diffuse{Red,Green,Blue}`. The feature's faces are
     `feature.Faces[queryType]` — **indexed like `Body.Faces[1]`**, not a bare collection.
     Build a `Face.ID → color` map from all features (`Face.ID` matches across Body/Feature),
     then look each body face up by `Face.ID`. Validated end-to-end on SE 2023.
  3. **Body/effective** color: `Face.GetRGBAVals(out R,out G,out B,out A)` — four
     `[out] double` (0..1). With `dynamic` + `out` they arrive fine; through
     `Type.InvokeMember` you MUST mark them by-ref with a `ParameterModifier` or they come
     back `0,0,0,0` (same out-param trap as `GetRange` — mechanism measured and corrected in
     `com-rules.md`). This is the base color, NOT feature paint.
  Priority to resolve a face's color: per-face Style → feature `GetStyle` → `GetRGBAVals`.
  (`Occurrence.GetFaceStyle2(vbHonourPrefs: bool)` takes a bool, not a face — not usable here.)
- **Face traversal**: `PartDocument.Models → Model.Body → Body.Faces[queryType] → Face`;
  **query type 1 = igQueryAll** on SE 2023.
- **Face bounding box**: `Face.GetRange(MinRangePoint, MaxRangePoint)` (also
  `GetExactRange`) — dispid 227 / 132. Both corners are **`[in,out]`** SAFEARRAY of 3
  doubles (meters) — **not `[out]` pure**, so the array must arrive ALLOCATED (`ref null`
  gives `E_INVALIDARG`). With `dynamic` + `ref` they arrive correctly and no
  `ParameterModifier` is needed; through `Type.InvokeMember` without one they come back
  all zeros, silently. See `com-rules.md`.
  The two are **not** interchangeable: on B-spline geometry `GetRange` comes back padded
  and `GetExactRange` tight — see "`GetRange` is a PADDED box on B-spline edges" in `geometry-and-topology.md`
  before comparing a range against any fine tolerance.
- **Box feature** needs a RefPlane and 13 args:
  `AddBoxByTwoPoints(x1,y1,z1, x2,y2,z2, dAngle, dDepth, pPlane, ExtentSide,
  vbKeyPointExtent, pKeyPointObj, pKeyPointFlags)`. Pass `RefPlanes.Item(1)` as pPlane.
  `ExtentSide`: `igLeft=1, igRight=2, igSymmetric=3`. If the dynamic binder throws a
  VARIANT conversion error, call via `InvokeMember` (IDispatch coerces) with
  `Type.Missing` for optional object params.
- **Occurrence placement**: `Occurrence.GetTransform(out x,y,z, out ax,ay,az)` (meters +
  radians) — the 6 args are `[out]`, so with `dynamic` pass them `out` (no modifier needed); through `Type.InvokeMember`
  **mark them by-ref with a `ParameterModifier`** or they all come back **0,0,0,0,0,0** (same out-param trap as `GetRange`; a silent all-zero
  transform read as "at the origin, no rotation" caused a ~23 mm mis-placement until fixed).
  Set with `Occurrence.PutOrigin(x,y,z)` (translation only) or **`Occurrence.PutTransform(x,y,z,
  ax,ay,az)`** (translation **+ rotation**; dump line 6707, mirror of GetTransform) — both meters,
  both work with no in-place edit. To align a new part to another, possibly **rotated**,
  occurrence (e.g. an electrode to a rotated cavity): read the source transform (by-ref!), place
  the new occurrence with `PutTransform` using the source's angles, and **rotate any source-local
  offset** (e.g. a feature's XY center) by the same angle before adding the source translation.
  For a pure Z-rotation Z is unchanged; warn/skip on X/Y tilt.
- **Occurrence FULL POSE — prefer this over the 3 angles when any X/Y tilt is possible**:
  `Occurrence.GetMatrix([in,out] Matrix: SAFEARRAY(double))` / `Occurrence.PutMatrix(Matrix:
  SAFEARRAY(double), Replace: bool)` — confirmed in the SE 2023 dump on both `Occurrence` and
  `Part` (same block as Get/PutTransform). 16 doubles, meters. The array is `[in,out]`: **pre-
  allocate `new double[16]` and mark it by-ref with a `ParameterModifier`**, and accept a NEW
  array coming back in the arg slot (some calls replace rather than fill — reading 16 zeros as
  a valid matrix is the trap here).
  **Why the matrix and not the angles**: `GetTransform` gives 3 Euler angles but the typelib
  never says in which ORDER they compose (Rz·Ry·Rx? intrinsic? extrinsic?). Guessing wrong only
  shows up when two axes rotate at once — precisely the tilted case you were trying to fix, and
  it fails *silently* (you get the transpose: a part lying the wrong way, no error). `GetMatrix`
  hands you the rotation already composed; `PutMatrix(..., Replace: true)` writes it back with no
  conversion to angles anywhere. `Replace: false` would COMPOSE with the current placement and
  apply the rotation twice.
  **The layout is NOT documented** (the signature only says `SAFEARRAY(double)`): translation
  may sit at indices 12,13,14 (row-vector, `p' = p·M`) or 3,7,11 (column-vector, `p' = M·p`),
  and picking wrong transposes the rotation. **Detect it at runtime**: read the origin with
  `GetTransform` (already a validated path) and pick whichever slot triple matches. Then transform
  local points by the matrix instead of adding coordinates axis-by-axis — adding a local Z depth
  to an assembly Z only works while the two Z axes are parallel, and when they are not it can
  still return a plausible-looking number (AutoEDM hit exactly this on a real mold, cavity at
  Y = −90°: 3 of 5 electrodes "looked right" by arithmetic coincidence).
- **In-place editing is NOT `Occurrence.Activate = true`.** That boolean only LOADS /
  activates the occurrence (large-assembly memory management); it does **not** enter
  part-edit-in-place. The authoritative signals are `AssemblyDocument.ModelingInAssembly`
  and the active part's `PartDocument.InPlaceActivated` (bool getters) — read them, never assume (the assembly's own `InPlaceActivated` was never seen True; see "Rounds / Chamfers / in-context part"). `EditAssembly()` edits
  the assembly, not a part. ~~There is no reliable COM verb to enter part in-place edit.~~
  **Corrected 2026-11-30 — there is one, it is a COMMAND, not a method:** select the occurrence
  (`SelectSet.Add(occurrence)`), then `Application.StartCommand(57872)` =
  `AssemblyEditActivateembeddedorlinkedobject` (the OLE name is why nobody searched for it as
  "edit"). The active document becomes the part, `InPlaceActivated == True`, and the window title
  reads "part.par … em assembly.asm". Leave with `StartCommand(40013)` = `PartFileCloseandReturn`
  ("Close and Return"; `SheetMetalFileCloseandReturn` and `AssemblyFileCloseandReturn` share 40013).
  Found by recording `ISEApplicationEvents.BeforeCommandRun` while the user clicked Edit (enter
  57872; exit 45000 select → 40552 not in the typelib → 40013), then replayed with no click, SE 2023
  (223.00.13.05), empty test part, through the AutoEDM bridge. Also works with a part that has geometry;
  the next call already sees `InPlaceActivated == True`. In this state `Documents` lists only the
  assembly — the part is reachable through `ActiveDocument`.
  **If the part is already open in its own window, 57872 only activates that window** and
  `InPlaceActivated` stays False (SE 2026 226.00.11.04, 2026-12-25, one case). It entered after closing the
  part, saving the assembly, selecting the occurrence again and `DoIdle`. Check the flag, not the absence of an error.
  **Being in context does NOT unlock inter-part copy** (measured 2026-11-30, out of process, target
  part really in context): `CopySurfaces.Add(6, Face[] typed)` with the faces of ANOTHER occurrence's
  `PartDocument.Models.Item(1).Body` → `E_FAIL`, nothing created; `Occurrence.Body` → `E_FAIL`. Use the file route
  (`CopyConstructions.Add`, in `surfaces-and-booleans.md`).
- **Driving a native command, untested helpers (in the typelib, never executed by us):**
  `Environment.CommandCategories` → categories → command infos (caption + id) enumerates every command by name, so an
  id need not be guessed; `Application.CommandEnabled(id, …, [out] …)` (4 params) tests an id without running it;
  `Application.AbortCommand(bool)` is the way out on every error path, because `StartCommand` returns at once and
  a command that wants its own pick waits for the human. Read each signature with `apiq.py` before the first call.
- **Inter-Part Copy via COM is effectively blocked** (confirmed over ~11 runs). Even with the part truly in place (see above),
  `Constructions.CopySurfaces.Add` behaves as **intra-part**
  (copies the part's own faces) and returns `E_FAIL` when fed another part's faces;
  `InterpartConstructions.Add/Add2` and `CreateReference`-based copies fail too
  (`E_FAIL`/`E_NOINTERFACE`/`DISP_E_TYPEMISMATCH`). **Don't sink runs into it.** Use a
  workaround that needs no in-place edit (`modeling-recipes.md`, "Positioned-part workaround") or let the human do the copy.

## Ordered-tree GROUPS, feature faces, and the revision property (measured 2026-09-18)

**A "Grupo" in the ordered PathFinder is a first-class COM object, and it is itself a
collection.** It shows up as an item of `PartDocument.DesignEdgebarFeatures`:

| member | value (live, SE 223.00.13.05) |
|---|---|
| `Name` / `DisplayName` / `EdgebarName` | what the user typed — `"Rev.2"` |
| `SystemName` | `"Group_1"` — **this** is how you know an item IS a group, without depending on the name |
| `Count` + `Item(i)` | the features inside it |
| `Faces(FeatureTopologyQueryTypeConstants)`, `ExactRange` | the group's own faces/box |
| `Ungroup()` | **destructive** — never call it from a read-only tool |

**Creating one** (SE 2026, 2026-12-30): `Model.FeatureGroups.AddFeatureGroupsByRange(first, last)` → `FeatureGroup`, `Name` writable. +1 undo step,
+1 more for the name. `AddFeatureGroupsBySet(n, object[])` is refused (argument not converted; a typed array was not tried). The holes stay in
`Model.Holes`, in the same order, and keep following their sketch; `Undo` removes the group, and so does deleting everything inside it. The order
of the items inside changes between reads: look them up by name. In a part with two or more bodies, `FeatureGroups` and `Holes` of every `Model`
return the SAME items: grouping once per `Model` makes a group inside a group.

Creating a group also creates a variable named `<GroupName>_Suppress` (SystemName
`Group_1_Suppress`) in the variable table.

Do **not** infer group membership from position in `DesignEdgebarFeatures`: the children do
follow the group in the flat list, but a feature created *after* the group is indistinguishable
from one inside it. Ask the group.

**Painting "what changed" on a rendered mesh:** a feature's faces come from
`feature.Faces[1]` (`igQueryAll`, indexed like `Body.Faces[1]`), and **`Face.ID` matches
between the feature's face and the body's face** — build an `ID → feature` map, then tag each
body face while you mesh it. Measured on a real mold plate: 4 of 432 faces for one feature.
Feature types that replace/delete faces may return none — log it instead of failing.

**⚠ The standard revision property is a SAVE COUNTER, not a revision.** Matching a document
property by *part* of its name ("contains rev") picks up **"Número da Revisão"** (Windows
`PIDSI_REVNUMBER`, group Arquivo/Geral), which Solid Edge increments on save — real values in
one assembly were 153, 24, 9, 12. That turned 43 untouched parts into "new parts" and made the
report's revision 153. The field a user actually fills is **"Revisão"** (`"Revision"` in an
en-US install), in the **Resumo** group, next to Título/Categoria. Match the **whole** property
name, case- and accent-insensitively, and keep the accepted names in config — the label is
localized and the COM name may differ from what the properties dialog shows.

**Ribbon layout is cached per add-in: bump `AddInEx.GuiVersion` when the XML changes.** A new
`<button>` added without bumping it appears in the *wrong group* (SE reuses the cached layout
and appends the unknown id) — it is not an XML error, and re-registering alone does not fix it.

## Rounds / Chamfers / in-context part (confirmed live 2026-10-21, AutoEDM O'ring, SE 223, ORDERED)
- **`Model.Rounds.Add(NumberOfEdgeSets, EdgeSetArray, RadiusArray)` works with ONE SET PER EDGE**:
  `Add(edges.Count, object[] edges, double[] radii /*same length, meters*/)` — accepted on the 1st try
  with an untyped `object[]` of Edge proxies via `InvokeMember` (EdgeSetArray is VARIANT, not SAFEARRAY(IDispatch)).
  Status OK, 2 bottom edges of an annular groove rounded R0.25. A typed `Edge[]` with a `double[]` also works
  (`Add(1, Edge[]{edge}, double[]{0.0005})`, one circular hole edge, ordered, AutoEDM bridge, 2026-12-09).
- **`Chamfers.AddEqualSetback` right after that Round → `E_FAIL` with every array form** (count N / 1,
  object[] / typed `Edge[]`). Cause under test: the edge proxies were read BEFORE the Round, which
  regenerates the body. Re-read edges from the feature's faces after every feature you add.
- **Part edited in place (in context of an assembly): `Application.ActiveDocument` IS THE PART**
  (`Type == 1`, `PartDocument.InPlaceActivated == True`). But scanning `Application.Documents` for an
  assembly with `InPlaceActivated == True` found NONE — don't rely on the assembly's flag; use
  `PartDocument.GetInContextAssemblyNameForInterpartLinks` (out BSTR) to name it (result not yet seen live).

## Standardising the saved view (the file thumbnail) — confirmed live 2026-10-22, SE 2023 (223.00.13.05) pt-BR

Use: re-save the thumbnail of library `.par`/`.asm` files (author's Catalogos project, `SolidEdge/PadronizadorVistas.cs`).
Sequence that worked on parts and assemblies (≈1.3–2 s per file, Open/Save/Close included):

```csharp
dynamic doc = app.Documents.Open(path);           // 1 argument is enough (the other 5 are [opt])
dynamic view = app.ActiveWindow.View;
doc.CoordinateSystems.Visible = false;            // THIS is the "triad" that shows in the thumbnail
for (i = 1..doc.RefPlanes.Count) doc.RefPlanes.Item(i).Visible = false;       // part; assembly: AsmRefPlanes
doc.PMI.Show = false; doc.PMI.ShowDimensions = false; doc.PMI.ShowAnnotations = false; // part; on an assembly PMI → 0x80004003
view.RenderModeType = 11;                         // seRenderModeSmoothBoundary (the value read before was 10, seRenderModeSmoothVHL)
view.ApplyNamedView("Iso");  view.Fit();  view.Update();
doc.Save();  doc.Close(false);                    // Save rewrites the thumbnail (checked with IShellItemImageFactory)
```

- **`ApplyNamedView` takes the ENGLISH names even on a Portuguese SE**: `"Iso"`, `"iso"`, `"Dimetric"`,
  `"Trimetric"` work; `"Isométrica"`, `"Isometric"`, `"Dimétrica"`, `"Trimétrica"` → `E_INVALIDARG 0x80070057`.
  (An exception to the general rule of localized BSTR keys in `localization.md`.)
- Assembly: `doc.RefPlanes` does not exist (`0x80131500` RuntimeBinder); use `AsmRefPlanes`.

## Reading assembly links WITHOUT Solid Edge — Revision Manager (measured 2026-10-23, SE 2023)

To find which sub-assemblies/parts hundreds of assemblies reference (here: which mold base each of many
molds uses), do not open them in SE. `RevisionManager.Application` (registered with SE; runs as its own
`DesMgr.exe`) reads the link table of a file:

```powershell
$rm  = New-Object -ComObject RevisionManager.Application
$doc = $rm.Open($path)                                   # IRMgrApp.Open -> IDocAuto
$ls  = [System.__ComObject].InvokeMember("LinkedDocuments",
         [System.Reflection.BindingFlags]::GetProperty, $null, $doc, @(0))   # seLinkTypeAll = 0
# $ls.Count / $ls.Item(i).FullName  (also via InvokeMember)
```

- **`LinkedDocuments` is a PARAMETERIZED PROPERTY**, not a method. Calling it with `InvokeMethod` (and/or
  type `1` = seLinkTypeNormal) returns an object where `Count` is "not found" — every file then looks like a
  failure. `GetProperty` with `@(0)` works for every path, including the network ones with `[brackets]`
  (the brackets were a red herring).
- 522 assemblies of a 253-folder mold tree scanned in a few minutes; 3 failures were real missing files
  (`STG_E_FILENOTFOUND`). Paths come back as UNC (`\\server\share\...`) even when opened by drive letter.
- One `DesMgr.exe` per `New-Object`; kill the ones you started when done.

---

## Physical properties and occurrence moves (SE 2023 v223, 2026-10-29)

- `Model.ComputePhysicalPropertiesWithSpecifiedDensity(density kg/m³, accuracy, ref Volume,
  ref Area, ref Mass, ref CoG, ref CoV, ref GlobalMoments, ref PrincipalMoments, ref PrincipalAxes,
  ref RadiiOfGyration, ref RelativeAccuracy, ref Status)` with `dynamic`: scalars must be typed
  `double`/`int` (`object` → "Could not convert argument 10"), and the arrays must arrive
  **allocated and typed** — `double[3]` ×2, `double[6]`, `double[3]`, `double[9]`, `double[3]`
  (`object` → "Could not convert argument 7"). Mass in kg; `part.Save()` keeps it.
- `Occurrence.Move(dx, dy, dz)` from PowerShell 5.1 late binding → **E_FAIL**; `PutTransform` with
  the angles from `GetTransform` (radians) does both rotation and translation. Since rotation is
  about the occurrence origin, rotate first, re-read `GetRangeBox`, then translate the origin by the
  bbox-centre delta.

## Scale body — `Model.ScaleBodyFeatures.Add` (confirmed live 2026-10-28, SE 2023 v223.00.13.05)

Live `ITypeInfo` of the collection (TKIND_DISPATCH; the object does **not** answer QI for the dual
`_IScaleBodyFeaturesAuto`, so early binding through the interop throws `TargetException`/`InvalidCast`):

```
Add(VT_I4 NumberOfBodies, [in] SAFEARRAY(VT_DISPATCH)* BodyArray,
    VT_R8 dXValue, VT_R8 dYValue, VT_R8 dZValue, [in,optional] VT_DISPATCH RefKeyPoint)
```

- **The optional `RefKeyPoint` is `VT_DISPATCH`, not VARIANT.** Omitting it sends "param not found"
  (`VT_ERROR`), which SE cannot coerce: `InvokeMember` → `DISP_E_TYPEMISMATCH (0x80020005)`; `dynamic`
  → `E_INVALIDARG "Could not convert argument 0"` — the binder counts arguments **from the end**, so
  "argument 0" was the omitted last one. Pass `new DispatchWrapper(null)` explicitly.
- `BodyArray`: typed `SolidEdge.Geometry.Interop.Body[]` (interop loaded from the running `Edge.exe`
  folder), passed **by reference** (`ParameterModifier[1] = true`).
- Factors are plain multipliers (1.006 = +0.6%), about the part origin when the key point is null.
- Measured on an ordered part whose body is a part copy: 1.01/1.02/1.03 → exact range ratios
  1.01000/1.02000/1.03000, `Status` = `igFeatureOK`, `get_NonUniformScale` reads them back,
  `Name` is writable and shows in the PathFinder (`EdgebarName`). `Delete()` removes it cleanly.
- Factors 1/1/1 are accepted: the feature is created with `Status` = `igFeatureOK` and the body does not
  change (SE 2026 226.00.11.04, 2026-12-26). Compare the volume before and after.

```csharp
object[] args = [1, bodies /* Body[] */, fx, fy, fz, new DispatchWrapper(null)];
var byRef = new ParameterModifier(6); byRef[1] = true;
object feature = coll.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, coll, args,
    [byRef], CultureInfo.InvariantCulture, null);
```

## Multi-body in an ordered part — separate design bodies (confirmed live 2026-10-28, SE 2023)

Goal: add solids to a part that already has a body WITHOUT uniting them (gate/runner bodies).

- **`Models.AddBody(igPartType=1, name)` then a BASE extrusion `Models.AddFiniteExtrudedProtrusion`**
  → a new `Model` (Models.Count +1), the existing body untouched (volume identical). `AddBody` alone
  shows nothing; **without it the base extrusion creates NOTHING** (no body, no union, no error).
  Re-using an `AddBody` name while that body still exists fails `0x807B003F`; after its extrusion is
  deleted the name is free again.
- **A feature's `Name` must be unique in the tree.** Putting a name that another feature already has fails
  `0x807B003F`, the same code as the `AddBody` clash. When a command can run more than once on a part, read the
  existing names first and number past the highest (SE 2023, 2026-12-10).
- **`Model.Name` is shared by all bodies of the part** (every body reads "Design Model"; renaming
  the new one renamed the part's own body). Never identify or rename bodies through it.
- **`Model.ExtrudedProtrusions` is the WHOLE PART's list, not the body's** — every Model returns
  the same items. `Item(1)` of the new body is the oldest extrusion of the part. To get the new
  feature, diff the feature names before/after the `Add`; identify your bodies by the
  **feature's `Name`** (unique, writable). Deleting the extrusion deletes its body.
- Collect delete targets first: deleting an extrusion shrinks `Models` mid-loop (`DISP_E_BADINDEX`).
- **`RefPlanes.AddParallelByDistance(...)` (3 args) makes a LOCAL plane**: `Name` reads null and
  cannot be used to find it; it is deleted together with the `ProfileSet` that uses it. A plane made
  on the wrong side and then `Delete()`d may silently stay — pick `NormalSide` right the first time
  (`Sign(baseNormal[axis]) == Sign(offset)` → igRight) and keep the `GetRootPoint` check as a guard.
- `RefPlane.GetNormal` / `GetRootPoint`: one `[in,out]` `double[3]` (allocated, by-ref modifier).
- Draw the profile with `Profile.Convert3DCoordinate` from part coordinates; choose the extrusion
  side from the profile frame (`Convert2DCoordinate` (0,0),(1,0),(0,1) → normal) — measured exact
  (gate 67.4 mm³, runner 377.0 mm³, bounding boxes where designed).

### Two bodies: the ACTIVE one takes the feature, not the `Model` you call (SE 2026 226.00.11.04, 2026-12-29)

- **`Holes` and `ExtrudedCutouts` cut the active body**, whatever `Model` they are called on. On the inactive body the feature is born
  `igFeatureFailed` (1216476311), no exception; `Thickens` is refused too. `Model.IsBodyActive` tells which one is active and
  `Model.ActivateBody()` switches (1 undo step; faces read before and the selection survive). Give the previous one back at the end.
- `ScaleBodyFeatures.Add` and `FaceOffsets.AddEx` act on the body or face passed, active or not. `FaceOffsets.AddEx` also moves the **coplanar
  face of the other body**.
- **`Models.Item(1)` may have no body**: `Body` → `E_FAIL`, though `IsModelActive` is `True` (`IsBodyActive` is `False`). Take the first model whose
  `Body` answers, or the owner of the picked face: `Face.Body` is the same object as its model's `Body` (same `IUnknown`).
- `Holes`, `ExtrudedCutouts`, `ExtrudedProtrusions`, `Thickens`, `UserDefinedPatterns` list the whole part; `Model.Features` and `FaceOffsets` only their body.

## Undo, "preview", and what silently EMPTIES the user's undo stack (measured live 2026-10-29, SE 2023 v223.00.13.05)

Measured by AutoEDM `tools/UndoProbe` on throwaway parts. The API has **no** equivalent of the
native commands' dynamic feature preview (`Mouse.DynamicsMode` only rubber-bands a line, circle or
rectangle). A "preview" therefore means building the feature for real and taking it back. Watch the
stack with `PartDocument.UndoTransactionCount()` (method, 0 args).

| Operation (part document) | Undo stack |
|---|---|
| Feature `Add` in ORDERED (extruded protrusion) | +1 per feature |
| Feature `Add` in SYNCHRONOUS | +3 per feature |
| Rename a feature / paint a face style | +1 to +2 / +1 |
| `ProfileSets.Add`, `Profiles.Add`, `RefPlanes.AddParallelByDistance` | 0 (not undo steps), if no other profile is open |
| **`ProfileSets.Add` or `Profiles.Add` while another profile has not had its `End`** (SE 2026) | **→ 0**, at once |
| **Creating, opening or closing any other document** (SE 2026) | **→ 0**, in every open document |
| `PartDocument.Recompute()` / `Model.Recompute()` (SE 2026) | 0 / +1 |
| `ProfileSet.Delete()` of a sketch a feature CONSUMED | no harm |
| **`ProfileSet.Delete()` of a sketch whose profile never got its `End`** (a probe sketch) | **→ 0**, at once or at the next `RefPlanes.Add…` / `ProfileSets.Add` |
| `Profile.End(1)`, then `ProfileSet.Delete()`, sketch not consumed (SE 2026) | no harm |
| **`ISECommandEx.BeginUndoTransaction` … `ISECommandEx2.EndUndoTransaction`** | **→ 0**, and stays 0 |

**The stack belongs to the application, not to the document** (SE 2026, 2026-12-30): creating, opening or closing ANY document drops
`UndoTransactionCount()` to 0 in every open one, and the count read in one document goes up with work done in another. A test on a throwaway
part wipes the Ctrl+Z of the part the user has open: ask them to save first.

**The probe-sketch trap.** Minimal repro in ORDERED: `ps = ProfileSets.Add(); ps.Profiles.Add(RefPlanes.Item(1)); ps.Delete();`
then `RefPlanes.AddParallelByDistance(face, …)` → stack 6 → 6 → **0**. Each call alone is harmless.
After that, neither `PartDocument.Undo` nor the UI's Ctrl+Z (`StartCommand(57643)` = `PartEditUndo`)
can go back past it — the user loses the whole history. The AutoEDM O'ring did exactly this on every
groove: it opened a sketch on a trial parallel plane to learn where the plane landed, deleted it when
the plane was on the wrong side, then created the other side. **Locate planes from geometry instead:**
`RefPlane.GetRootPoint` / `GetNormal` (one `[in,out]` `double[3]`, meters, allocated + by-ref
modifier). On a new part, `RefPlanes.Item(1..3)` read normals (0,0,1), (1,0,0), (0,−1,0) at the
origin; a plane parallel to the top face (Z 30) at 5 mm reads Z 35 on side 2 and Z 25 on side 1. The
sign of `GetNormal` may differ from the sketch frame's U×V — compare distances in absolute value or
test both sides. Only open the sketch on the plane that passed. (AutoEDM: `ProfilePlaneFrame.OfRefPlane`.)

**Corrected 2026-12-26: what matters is the missing `End`, not that no feature consumed the sketch.** The repro
above never calls `Profile.End`. SE 2026 (226.00.11.04), throwaway parts, stack before → after `Delete` → after
the next call:

| Sketch deleted | next call | ordered | synchronous |
|---|---|---|---|
| without `End` | `AddParallelByDistance` | 6 → 6 → **0** | 3 → 3 → **0** |
| without `End` | `ProfileSets.Add` + `Profiles.Add` | 6 → 6 → **0** | 3 → 3 → **0** |
| after `End(1)` | `AddParallelByDistance` | 6 → 6 → 6 | 3 → 3 → 3 |
| after `End(1)` | `ProfileSets.Add` + `Profiles.Add` | 6 → 6 → 6 | 3 → 3 → 3 |

**Safe way to discard a sketch: `Profile.End(1)`, then `ProfileSet.Delete()`.** It holds when `End` refuses the
contour (−103), and `Undo(1)` after the next cut removed only that cut. Not measured on SE 2023: there, keep
locating planes from geometry. (AutoEDM: `SketchScope.AbandonOpenSketch`.)

**The open-sketch trap (SE 2026 226.00.11.04, 2026-12-26, out of process, throwaway parts).** Opening a
profile while another is still open empties the stack in ORDERED and in SYNCHRONOUS:

| Sequence | Stack, ordered / synchronous |
|---|---|
| set → profile → circle → `End(1)`, then a new set → profile → circle → `End(1)` | 6 → 6 / 3 → 3 |
| one set, three profiles, each with its `End(1)` before the next `Profiles.Add` | 6 → 6 / 3 → 3 |
| set → profile (empty or with a circle), **no `End`**, then `ProfileSets.Add` | 6 → **0** / 3 → **0** |
| one set, profile, **no `End`**, then a second `Profiles.Add` | 6 → **0** / not measured |

8 of 8 on the third row, with the first profile empty or drawn. No call fails. The features stay, but
`PartDocument.Undo(1)` afterwards returns with no error and undoes nothing (same call on an intact stack:
7 → 6 steps, the cut gone). Rule: `End` each profile before opening the next one. An ended sketch that no
feature consumed yet does no harm while it exists. Not measured on SE 2023.

**Transactions — do not use.** `ISECommandEx2` (with `EndUndoTransaction`) is missing from
Interop.SolidEdge 219; declared by hand it works: IID `{7c4aeeeb-93b0-48f4-b81d-07713327a293}`,
`InterfaceIsIUnknown`, 9 placeholder slots for `ISECommand` (memid 0x6000xxxx order: Mouse, Window,
Done get/put, OnEditOwnerChange get/put, OnEnvironmentChange get/put, Start), then
`BeginUndoTransaction(BSTR)`, `BeginTransparentUndoTransaction(BSTR)`, `EndUndoTransaction()`.
The `Command` comes from `Application.CreateCommand(seNoDeactivate = 2)` + `Start()`. Both begin
variants, with or without `Done = true` after the end, left the stack at 0 and the features
un-undoable.

**What does work, for a Cancel/Preview button:**

- `PartDocument.Undo(object NumTransactions)` with `n = UndoTransactionCount() after − before`:
  back to the identical feature list and volume. 2 protrusions: 40–90 ms. O'ring groove (cut +
  round + chamfer, ordered) = 7 steps, `Undo(7)` ≈ 50 ms, three cycles in a row.
  `AssemblyDocument` has **no** `Undo` method (only `UndoSteps`).
- Deleting the new features by name: 25–110 ms (≈ 450 ms on a 64-feature part), but it adds steps —
  a later Ctrl+Z brings the "cancelled" preview back. Fallback only.
- Cost of one O'ring preview: cut 0.5–0.7 s on a light part, 1.1–1.4 s with 64 features.
- **Every face proxy read before a cut or an undo is dead afterwards** (`E_FAIL`). Re-read the
  target each cycle (10–15 ms light, ≈ 740 ms with 64 features). **`Face.ID` and `Edge.ID` survive
  cut + undo** (same IDs found twice in a row): store IDs, re-find by walking `Body.Faces[1]` (26–63 ms).
- **Part edited IN PLACE inside an assembly (live 2026-10-30):** after the O'ring cut the part's
  `UndoTransactionCount()` read 0 (before 0 or 1, after 0) — there is nothing to `Undo(n)`. Detect
  `steps <= 0` and fall back to deleting the new features (diff the `DesignEdgebarFeatures` names before
  and after, delete newest first; refuse if the list changed meanwhile). On the same part opened alone,
  a 9-hole cooling preview was 30 steps and `Undo(30)` took 153 ms.

**Ordered-mode reference planes made by the API:** they are not undo steps, `Delete()` on them throws
`E_INVALIDARG` ("O valor não recai no intervalo esperado"), and they disappear by themselves when the
next feature is computed (RefPlanes 9 → 5 after one protrusion). Discard an unused one with
`Visible = false`.

**New part made ORDERED before its first feature:** `Models.Item(1).Body` → `E_FAIL` after an API
protrusion (volume and faces unreadable). On a throwaway part, build the body in synchronous and then
switch to ordered.

## Foreign import, facets from Python, and assembly picks (measured live 2026-11-06, SE 2023 v223, pywin32)

- **`Documents.Open("x.x_t")` does not translate foreign files**: it fails with `0x800300FC` (STG_E_INVALIDNAME).
  Use **`Documents.OpenWithTemplate(file, template_par)`** with an installed part template, for example
  `...\Solid Edge 2023\Template\ISO Metric\iso metric part.par`. It opened a SOLIDWORKS 2025 x_t (Parasolid 36.1)
  in 3 s, multi-body (`Models.Count` = 7), and `doc.SaveAs("x.stp")` wrote STEP. Another x_t with the same
  version failed every time with `msxml3.dll "Nome de propriedade inválido"`, with both
  `RecognizeFeaturesIfPartTemplate` values. The fallback was to open the `.par`.
- **`doc.SaveAs("x.stp")` on a `.par` exports a copy**: `FullName` stays the `.par`. Then `Close(False)`.
  **`OccurrenceDocument.SaveAs` of a part that is open inside an assembly fails with `E_POINTER`.**
  Do not open that `.par` on its own to export it: closing it could discard unsaved edits made in context.
- **`Body.GetFacetData` from pywin32**: the dynamic wrapper fails, with `E_INVALIDARG` without by-ref outs and a
  `TypeError` with `VARIANT` objects. What works is the raw dispatch:
  `ole = body._oleobj_; did = ole.GetIDsOfNames("GetFacetData"); ole.Invoke(did, 0, pythoncom.DISPATCH_METHOD, True,
  tol, VARIANT(VT_BYREF|VT_I4,0), VARIANT(VT_BYREF|VT_ARRAY|VT_R8,[]) ×3, VARIANT(VT_BYREF|VT_ARRAY|VT_I4,[]) ×2)`.
  It returned about 20k facets in 0.2 s, with points in metres in part coordinates. Move them to assembly
  coordinates with `Occurrence.GetTransform()` (m, rad).
- **A face picked in a part can belong to a `ConstructionModel`, not to the body**: when a construction surface
  coincides with a body face, `SelectSet.Item(i)` may return the construction face (SE 2023, 2026-12-09: a cone of
  a bushing hole came back with ID 330 from a ConstructionModel; the body's cone was ID 68874). Its `ID` can even
  collide with another body face. Map it back by range and shape (same `GetExactRange` box, same round/flat kind)
  among `Body.Faces`, not by ID.
- **Faces picked in an assembly come back as `Reference`** (`SelectSet.Item(i)`). Use `.Parent` for the
  occurrence and `.Object` for the face in part coordinates (`GetRange` works). From .NET (AutoEDM add-in, SE 2023,
  2026-07-21) the same wrapper also has `.ImmediateParent` (the owning `Occurrence`, more reliable than matching by
  document name), `.GetMatrix`, `.GetOccurrencesInPath`, `.Style` and `.Type`; geometry calls on the wrapper itself
  fail with `DISP_E_UNKNOWNNAME`, so unwrap first. A face picked in the part's own window comes back raw. `Reference.GetMatrix([0.0]*16)`
  failed from pywin32, so use `Parent.GetTransform()`. The AutoEDM `se_medir_selecao` does not measure `Reference`.
