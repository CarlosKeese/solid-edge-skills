# Draft documents: sheets, views, dimensions, drawings of real parts

> Moved out of the `solid-edge-com` skill on 2026-12-08. A file named here without a path that is not in this skill's `references/` (`com-rules.md`, `errors.md`, `modeling-recipes.md`, `surfaces-and-booleans.md`, `SKILL.md`…) is in the `solid-edge-com` skill.

Split out of `solid-edge-com/references/draft-properties-events.md` on 2026-12-08. File properties and events
stayed in the `solid-edge-com` skill (`references/properties-and-events.md`); sheet-metal and weldment
*modeling* stayed there too. Each section carries the SE build and date it was measured on.

## Contents

- Draft: a new document has SIX sheets, not one (`Sections`, iterating only the working sheets)
- Drawing views and dimensions from code (views, dimensions, placement, balloons, PDF, GD&T, centerlines)
- Plate drawings: default dimension placement (`TrackDistance`, PDF of a saved draft, title block)
- Sheet-metal and welded-assembly drawings (flat pattern, bend tables, weld symbols, assembly drawings, PDF)
- Plastic plates with partial-depth grooves: CNC DXF and part drawings
- Turned-part drawings: section view, leader text, datums on extension lines, balloon text position
- Hole table (`HoleTables2`): origin, holes, one row per size, callout column, column codes
- Stepped, half and broken-out sections
- Components inside an assembly view: unsection a pin, own hatch, hide a part
- Parts list in full: sort, renumber, own item numbers, exclude, hide a row
- Surface finish symbols; edge conditions (no API)
- Updating and revising a drawing: out-of-date flags, detached dimensions, change of model file
- Several sheets, backgrounds, PDF and printing
- Auxiliary and broken views; dimensions across a break
- Retrieving the model's dimensions and arranging them
- Free tables, blocks and bolt hole circles
- Known gaps

# Draft: a new document has SIX sheets, not one

```
Documents.Add("SolidEdge.DraftDocument")  ->  DraftDocument (SolidEdgeDraft)
doc.Sheets.Count                          ->  6
doc.Sheets.Item(1..6).Name                ->  Folha1, Folha-A4, Folha-A3,
                                               Folha-A2, Folha-A1, 2D Model
doc.Sheets.Item(1).DrawingViews.Count     ->  0
```

**`DraftDocument.Sheets` mixes working sheets, background sheets and the 2D-model sheet.**
Iterating it to "process every sheet of the drawing" will try to process four format
templates (A1–A4) and a 2D model sheet.

The separation lives in a different collection, **`DraftDocument.Sections` (dispid 4199)**:

```
doc.Sections.Count -> 3
```

| # | `Name` | `Type` | `Sheets.Count` |
|---|---|---|---|
| 1 | `Section1` | **0** `igWorkingSection` | **1** |
| 2 | `Backgrounds` | **1** `igBackgroundSection` | **4** |
| 3 | `2D Model` | **3** `ig2dModelSection` | **1** |

1 + 4 + 1 = 6, which closes against `Sheets.Count`.

`SheetSectionTypeConstants`: `-1 Unknown · 0 Working · 1 Background · 2 DrawingView ·
3 2dModel · 4 BlockView`.

### Iterate only the drawing sheets

```csharp
static IEnumerable<dynamic> WorkingSheets(dynamic draftDoc)
{
    for (int s = 1; s <= (int)draftDoc.Sections.Count; s++)
    {
        dynamic sec = draftDoc.Sections.Item(s);
        if (Convert.ToInt64(sec.Type) != 0) continue;      // igWorkingSection
        for (int i = 1; i <= (int)sec.Sheets.Count; i++)
            yield return sec.Sheets.Item(i);
    }
}
```

Other measured facts:

- `doc.Sheets.Add()` took the count 6 → **7**; the new sheet joins the working section.
- `DraftDocument.ActiveSheet` is dispid 4198.
- `Sheet` has `Index` (105), `Name` (106), `Background` (128, returns another `Sheet*`) and
  `BackgroundVisible` (129). The background sheet is *referenced by* the working sheet, not
  chosen by name.
- Sheet names are **translated** ("Folha1") — except "2D Model", which stayed English.
  See `localization.md`.

Drawing views from a model (`DrawingViews.AddPartView` and family) were measured later: see
"Drawing views and dimensions from code" below.

---

# Drawing views and dimensions from code (SE 2023 v223, 2026-10-19)

Measured building a fully dimensioned turned-part drawing (`AutoEDM.Drawing.TurnedDrawingBuilder`).
Every bullet cost a live round; the API raises **no error** for most of these mistakes —
the dimension is created, attached to something, and shows a wrong number.

**Views**
- `Documents.Add("SolidEdge.DraftDocument", templatePath)`, `ModelLinks.Add(partPath)`,
  `DrawingViews.AddPartView(link, igFrontView=4, scale, x, y, sePartDesignedView=0)`.
- Arbitrary orientation: `view.SetViewOrientation(viewVecX,Y,Z, localXX,Y,Z)` then `Update()`.
  Up in the view = viewVec × localX. Puts any part axis horizontal.
- `AddByFold(view, igFoldLeft=4, x, y)` for a projected view; iso = `AddPartView(..., 9, ...)`.
- `view.ModelToView(x,y,z, [out] vx, [out] vy)` and `DVLine2d.GetStartPoint/GetEndPoint`,
  `DVArc2d.GetCenterPoint/.Radius` share ONE space: **view-local, model metres, no scale**.
  Sheet = `view.GetOrigin` + `ScaleFactor` × local. Find 2D edges geometrically with these.
- **`DrawingView.Range` is the view's frame on the sheet, not the geometry** — never read a part size from it
  (SE 2026, 226.00.11.04, 2026-12-25). 20 × 20 × 5 mm part, front view from
  `AddPartView(link, 4, 2, 0.297, 0.21, 0)`, scale 2: `Range` gave 52.7 × 22.7 mm on the sheet = the 40 × 10 mm of
  geometry plus 6.35 mm on each side. Divided by the scale it reads 26.35 × 11.35 mm, a plausible wrong size. The
  view's four `DVLines2d` gave `Length` 20, 20, 5 and 5 mm (the API returns metres), already in model size: do not
  divide by the scale. Checked against the known part size. The 6.35 mm margin was measured on this one view only;
  do not subtract it as a constant. Recipe: part sizes from `DVLines2d` (`Length`) or from the model; `Range` only
  to place the view on the sheet.
- The typed hop `DVLine2d.Reference/GetReferenceKey` → 3D edge throws `DISP_E_TYPEMISMATCH`
  with interop 219 against SE 223 — don't build on it; match geometry instead.

**Attaching dimensions — pass `dvElement.Reference`, never the DV element**
- With the raw `DVLine2d` SE reads its local coordinates as SHEET coordinates: the dim lands
  in the sheet's bottom-left corner with a nonsense value. `((dynamic)dvLine).Reference` fixes
  it; pick points are SHEET metres.
- Reading an existing dim: `Dimension.GetRelatedCount/GetRelated(i, out obj, out x,y,z, out kp)`
  needs the TYPED `SolidEdgeFrameworkSupport.Dimension` (IDispatch out-object → TYPEMISMATCH);
  the related object is a `Reference` (`.Object` = DVLine2d) or a `CenterLine`.

| Dimension | Call | Born wrong → fix |
|---|---|---|
| Coordinate origin | `AddCoordinateOriginEx(ref, px,py,0, false, tx,ty,0)` | 3rd point = origin TEXT; place it PERPENDICULAR to the run (above the view for a horizontal run) or the whole chain measures vertically. `MeasurementAxis*` setters throw on coordinate dims |
| Coordinate | `AddCoordinateEx(originDim, ref, px,py,0, false, tx,ty,0)` | follows the origin |
| Symmetric Ø | `AddSymmetricalDiameter(centerLine, cx,cy,0,false, ref, px,py,0, kp)` | measures along the axis; flip `MeasurementAxisDirection` |
| Centre line | `sheet.CenterLines.Add(x1,y1,0, x2,y2,0)` | `CenterLines.AddBetweenTwoLines(ref, ref)` → E_FAIL / 0x80040223 |
| Radius | `AddRadius(arcRef)` | raw DVArc2d → 0x80040223 |
| Chamfer | `AddChamfer(neighbourRef, …, false, chamferRef, mid…, true, 0)` | reversed order measures the neighbour; `TrackDistance` is born **−123456** (text off-sheet) — set ~0.006 |
| Angle between lines | `AddAngleBetweenObjects(ref1,…, ref2,…)` | born supplementary (180.5° for 0.5°); flip `MeasureLineDirection` |

- **Verify every dim**: `Value` is metres (radians for angles). Compare with the model,
  apply the known flip, delete (`Delete()`) what still does not match.
- `Dimension.Value` units: linear m, angle rad. `PrimaryUpper/LowerTolerance` are STRINGS
  in display units ("-0,01"). `DisplayType`: 2 = tolerance, **14 = fit + tolerance**
  ("Ø27 g6 (-0,01/-0,02)"); 9 stores the numbers but the PAN style does not show them.
- Style: `dim.Style.Name = "PAN (mm)"` switches to a named template style
  (`dim.Style = styleObj` fails to convert). ISO (mm) rounds angles to whole degrees.
- Text: `SetTextOffsets(d, 0)` slides a Ø label along its dimension line, `d` sheet metres
  from the axis.

**Placement (copying a hand-made layout, 2026-10-19).** Read the human's dims with
`GetKeyPoint(i, out x,y,z, out type, out handle)` — that is the layout spec.
- Symmetric Ø: `DisplayHalf = true` gives the full line with both arrows (7 key points:
  k1 = attach on the feature, k4/k5 = dim-line ends, k6 = text). `TrackDistance` is the
  SIGNED distance from **k1** (SE snaps the pick to the generatrix END, not where you
  clicked): positive = line to the left, negative = to the right. Verify the side by k4.
- Radius with leader: `Leader = true`, `TerminatorPosition = false`, `BreakPosition = 3`;
  then move the knee with `SetKeyPoint(3, x, y, 0)` — SE recomputes `TrackDistance`/
  `BreakDistance`. `TrackDistance` is NOT the leader slope (the human had 0.61 on leaders of
  different slopes). Concave arcs (groove) report k0 where the leader touches; use it.
- Chamfer with leader: `TerminatorPosition = true`, `BreakPosition = 3`, `BreakDistance`
  = knee leg; `TrackDistance` = vertical leg, sign depends on the picked line — verify by k4.
  The text side flips with `BreakPosition`: on a leader going UP, 3 puts the text right of
  the knee and 1 puts it left (measured 2026-10-20; the leader going down already falls left with 3).
- Hole Ø pulled out of the part (SE 2023, 2026-12-07): use `AddRadialDiameter` (DimensionType 4), not
  `AddCircularDiameter` (5, the line across the circle, whose key points do not move the text). Then
  `TerminatorPosition = false`, `BreakPosition = 3`, `SetKeyPoint(3, x, y, 0)` → text at (x, y), leader from the
  circle; SE recomputes `TrackDistance` (= leader ANGLE, rad) and `BreakDistance` (= leader length). The
  horizontal-text-with-shoulder look a human gets by dragging is `Leader = True` (5 key points instead of 4) —
  **`Leader` is read-only on a diameter**: the setter throws "Erro ao chamar Leader" in every order tried
  (after BreakPosition, TerminatorPosition, TrackAngle, BreakDistance, SetKeyPoint); `OffsetLeader` and `Jogged`
  too. By API the text stays parallel to the leader (ISO-valid).
- Tight linear dim (text does not fit between the extension lines): `TerminatorPosition = true`,
  `BreakPosition = 3` (text left; 1 = right), `BreakDistance = 0.0045` — copied from a human's fix.
- Bend table position: `DraftBendTable.AnchorPoint = 1` (TableAnchorPoint igUpperRight) then `SetOrigin(x, y)` =
  the table's top-RIGHT corner (default 0 = upper left); there is no GetOrigin.
- A radius label's text always runs to the RIGHT of the knee, whatever `BreakPosition` or
  `TerminatorPosition` says — to get it out of the way, move the knee (lower), not the side.
- Angle: `SetKeyPoint(6, x, y)` moves the text and the arc follows.
- Circular Ø in an end view: `TrackAngle = π` makes it horizontal; check k6 is above.
- Balloon with leader: `Balloons.Add(textX, textY, 0)` → `Leader/Callout=1/BalloonType=0`
  → `BalloonText` (property text, `\r` between lines) → **`SetTerminator(ref, x,y,0,false)`
  last**. `AddByTerminator` or terminator-first loses the leader (only 1 key point).
  The `Add` point is then IGNORED (the text lands next to the terminator, over the view); `Balloon.Move` does
  nothing — move the text with `SetVertex(1, x, y, 0)` afterwards (see *Turned-part drawings*).
- Custom iso: `SetViewOrientation` works on iso views too; the "lying" turned-part iso is
  view = (v + up − axis), localX = −(v + axis) in the side-view frame.
- Background `TextBox.Text = ...` resets `VerticalAlignment`/`Justification` (template had
  1/4) and the text jumps a row — save and restore them (font/size via `Edit.SetSelect(0,n,5)`).
- `SaveCopyAs("x.pdf")` exports the ACTIVE window; for an unsaved draft `SaveAs("x.pdf")`
  exports it and the document stays unsaved.
- Title block shows "Erro: Sem referência" until `draft.UpdatePropertyTextCacheAndDisplay()`.

**GD&T (feature control frames, datum symbols), 2026-10-19.**
- Text syntax is in SE's own `Template\Reports\DraftFCF.txt`: cells separated by `|`, symbol
  codes `%CY` cylindricity, `%FL` flatness, `%PP` perpendicularity, `%PR` parallelism,
  `%AN` angularity, `%PO` position, `%CO` concentricity, `%SY` symmetry, `%DI` Ø; measured
  live: `%CR` circular runout. E.g. `fcf.PrimaryFrame = "%PP|0,01|A"`. (`%VB` or `%PE`
  render as literal text — no error.)
- Placement that works: `FeatureControlFrames.AddByTerminator(target, x, y, 0, false)` →
  `PrimaryFrame` → **`AddVertex(boxX, boxY, 0)`**: the box moves to the vertex and the leader
  bends to the target. The box is CENTERED on the vertex (≈18 mm wide with 2 cells, ≈20 mm
  with 3, ≈6 mm tall at the measured style). `Add(x,y)` + `SetTerminator` jumps the box onto the
  terminator; `SetKeyPoint(0, …)` on it moves only Y.
- `target` can be a **Dimension** (frame on a Ø dimension = controls the axis). The terminator
  SNAPS to the dim line's TOP end (outer end, 3 mm past k4) whatever point you pass — passing
  k5 still lands on top (measured 2026-10-20). Lay frames on Ø dimensions out ABOVE the stack.
- Datum: `DatumFrames.AddByTerminator(dimOrEdgeRef, x, y, 0, false)` then `.Datum = "A"`;
  on a Ø dimension's k5 (bottom end) = axis datum, on a face edge = plane datum.
  `AddVertex` on a datum frame does NOT move it to the vertex (it slides along its line).
- **Break line (dog-leg) on a frame** (measured 2026-10-20): `fcf.BreakLine = true`,
  `BreakLineDistance` = shelf length, `BreakLineDirection` false = box RIGHT of the leader end,
  true = box LEFT. Key points: k0 terminator, **k1 = leader end** (shelf start), k4 = shelf end
  at the box, k2 = vertex. Where `AddVertex(x, …)` puts k1 depends on the side and on the box's
  real width (box right: k1 ≈ x − w/2; box left: x is the box center). `SetVertex(1, …)` and
  `Move` are inconsistent across frames — for a VERTICAL leader create, read k1, and if it
  missed, `Delete` and recreate with x corrected by the error (AddVertex is a translation).
- Measured box widths at the measured style: 3 cells ≈ 20 mm; `%PO|%DI0,01|A` (position, Ø zone)
  ≈ 27 mm. Position = `%PO`, Ø in a cell = `%DI` prefix of the value.
- A datum frame on a dimension cannot be moved off the dimension line: `Leader = true` +
  `AddVertex` slides it horizontally, `AddByTerminator` beyond the line end leaves it floating.
  Leave room next to the dimension line instead.
- Associative centerline: `CenterLines.AddByStartEnd(edgeRef1, x1, y1, 0, false, edgeRef2, x2,
  y2, 0, false)` on the two end edges of the part (DVLine `.Reference`) — follows the view, and
  the style extends it ~3.5 mm past each end. `CenterLines.Add(x1,y1,0,x2,y2,0)` is loose
  geometry. Deleting a centerline deletes the symmetric Ø dimensions hanging on it.
- Datum on the feature's own frame (ISO): `DatumFrames.AddByTerminator(fcf, x, boxBottomY, 0,
  false)` hangs the symbol right under the box at x (≈5 mm wide, 6 mm tall). Passing the
  frame's `Range` bottom instead lands on the leader end — use the box edge (vertex y − 3 mm).
- Hidden edges for bores: `drawingView.Defaults_ShowHiddenEdges = true` before `Update()`;
  the hidden DV lines are matched and dimensioned like visible ones.

---

# Plate drawings: default dimension placement (SE 2023 v223, 2026-10-29)

Measured building purchase drawings of laser-cut plate blanks (top view + `AddByFold(igFoldDown=2)`
thickness view + iso) from a custom Draft template. All values checked against the model.

- Top view of a part extruded along +Z: `AddPartView(link, igFrontView=4, …)` then
  `SetViewOrientation(0,0,1, 1,0,0)` → X right, Y up; `Update()` then `SetOrigin`.
- `Dimensions.AddLength(dvLine.Reference)` gives the edge length, correct value, no pick point —
  but the dim is born **INSIDE the outline** (`TrackDistance = 0.006`).
- `AddCircularDiameter(dvCircle.Reference)` → correct Ø.
- Hole position: `AddDistanceBetweenObjects(edgeRef, ex,ey,0, false, circleRef, cx,cy,0, true)`
  (sheet metres, `true` = circle keypoint = centre). The value comes back measured from the
  **OPPOSITE** parallel edge: asked from the left edge, got `L − x`; from the bottom edge, got
  `W − y`. Geometrically valid — verify against both `x` and `L − x`.
- **`TrackDistance` is measured from key point k1, in ABSOLUTE sheet +X/+Y** (not "outward"):
  dim line = k1 + track along the perpendicular. To put dims outside: length dim
  `bottom − 0.008 − k1.y`, width dim `left − 0.008 − k1.x`, horizontal hole dim `top + 0.008 − k1.y`,
  vertical hole dim `right + 0.008 − k1.x`. Re-read k4 to confirm. On a small plate (96×39) the
  default inside placement made the hole dims collide with the length dim.
- **Deleting a feature in the model removes its dims**: after the user removed the holes from the
  parts, `DrawingView.Update()` left only the L/W/T dims — the Ø and position dims were already gone
  (none dangling to delete). On SE 2026 one stayed, detached: see "Updating and revising a drawing".
- PDF of a saved draft: `draft.Activate(); draft.SaveCopyAs(pdf)` after `SaveAs(dft)` — works.

**Title block fields** come from linked properties, so set the properties, not the text: file properties of the part
(title, document number, revision) and, for the drawn-by field, the **draft's** `SummaryInformation` item 3 (Autor) —
it defaults to the Windows login. A linked mass field can keep showing "Erro: Sem referência" even after
`UpdatePropertyTextCacheAndDisplay` and after computing and saving the part's mass; not solved. A scale typed as
background text does not follow the view.

# Sheet-metal and welded-assembly drawings (SE 2023 v223, 2026-11-12)

Measured building bend drawings and welded-assembly drawings
for a sheet-metal machine, custom template. Every value was checked against the model.

**Flat pattern and bend drawing**
- A `.psm` without a flat pattern: `FlatPatternModels.Add(Models.Item(1))` → `fpm.FlatPatterns.Add(edge, face,
  vertex, 0)` (largest planar face, its longest straight edge, that edge's `StartVertex`) → `fpm.Update()`.
  `fpm.Body.GetRange` matched the DXF extents exactly (30 × 192.43). Save the part.
- `DrawingViews.AddSheetMetalView(link, 1, scale, x, y, 2 = seSheetMetalFlatView)`; lay it horizontal with
  `SetRotationAngle(π/2)` + `Update()` + `SetOrigin`.
- In the flat view, bend centre lines are `DVLine2d` with **`EdgeType = 6`** and `BendAngle` (±π/2, sign =
  up/down) / `BendRadius` filled; outline lines are `EdgeType = 1`.
- `DraftDocument.DraftBendTables.Add(flatView, "", 1, 1)` → table with bend tags on the view. Columns:
  `Columns.Item(i).Header` (English) → set `HeaderRowValue` (pt-BR) or `Show = false`; then `Update()`,
  `SetOrigin(x, y)` (top-left).
- Folded main view = the standard orientation (4/1/2) whose view has the most `DVArcs2d` (bends seen edge-on).
- `RetrieveDimensions()` brought nothing from a synchronous psm (0 dims).

**Dimensions between view lines — what actually decides the value**
- `AddDistanceBetweenObjects` picks the measuring AXIS from the click points: give two vertical lines the SAME y,
  two horizontal lines the SAME x (middle of their overlap). With the line midpoints some pairs measured a
  constant wrong value (25 mm for two of four bend lines). Fallback that works: line ↔ END POINT of the other
  (`keyPoint = true`). Never point ↔ point (it gives an inclined dim). Accept only |value − expected| ≤ 0.02 mm.
- Horizontal lines that do NOT overlap in x (flange tops vs. U bottom) cannot be dimensioned vertically —
  `MeasurementAxis` toggling changed nothing; dimension the height in the side view instead.
- After placing with `TrackDistance` (from k1, absolute sheet axes) check k4/k5 are on the target AND aligned
  (k4.y = k5.y for a horizontal dim), else the dim was drawn on the wrong axis — delete and try the next pair.
- Read a view's `DVLines2d` again after the other views/annotations are added (`view.Update()` + `DoIdle`):
  right after `AddAssemblyView` long outline lines were missing.

**Welded assembly: parts list, joints, weld symbols**
- `PartsLists.Add(isoView, "", 1, 1)` = auto-balloons on the iso + list. Columns use property text
  `%{Autor|G}`, `%{Quantidade|G}`…; `PropertyText = "%{Título|G}"` shows the part title; `Width`,
  `HeaderRowValue`, `Update()`, `SetOrigin`.
- Joints from occurrence ranges (`Occurrence.Range`, assembly coordinates): two boxes touching (overlap ≈ 0 in
  one axis, ≥ 5 mm in another) = one joint along the largest overlap. `view.ModelToView(x,y,z)` + `ViewToSheet`
  projects it correctly in assembly views.
- **Weld symbol recipe (copied from symbols the user placed by hand):**
  `sheet.WeldSymbols.Style = <DimensionStyle "ISO (mm)">` BEFORE creating →
  `w = sheet.WeldSymbols.AddByTerminator(dvLine.Reference, xSheet, ySheet, 0, false)` →
  `w.BottomType = 22` (igDimWeldBottomFillet, arrow side) · `w.BottomNote1 = "2"` (size) ·
  optional `w.Tail = 1; w.TailNote = "2x"` → `w.AddVertex(kneeX, kneeY, 0)` →
  `w.BreakLine = true; w.BreakLineDistance = 0.0045` (`BreakLineDirection = true` puts the body left).
  Without the ISO style (template default / PAN-H) the body is drawn stuck at the sheet ORIGIN and nothing moves
  it (`SetFreeSpacePoint`, `SetKeyPoint`, `SetVertex`, `Move` all ineffective). `WeldSymbols.Add(x,y,z)` →
  E_FAIL; `AddByTerminator(null, …)` → TYPEMISMATCH. k4 = (0,0) and `GetFreeSpacePoint` = (0,0) are normal
  (the hand-made ones have them too).

**Placing one weld symbol per joint (heuristics that held on 7 welded assemblies):** symbol on the front or
side view where the joint projects as a SEGMENT; joints that coincide in projection with the SAME length
(front/back edges) share one symbol with `Tail = 1; TailNote = "2x"`; a joint whose segment falls ON another,
different joint's segment in that view goes to the other view (801: strip and channel both along X looked
like one bead in the front view). Contact band 5–30 mm wide (the two legs of a channel) = 2 beads ("2x");
wider (the foot of a box) = `WeldAllAround = true`. Re-read `DVLines2d` after `view.Update()` + `DoIdle()` —
right after `AddAssemblyView` long outline lines were missing and the nearest-edge test failed.

**Assembly drawing (articulated spider, SE 2026, 2026-11-29)**
- Views: `DrawingViews.AddAssemblyView(link, orient, scale, x, y, 0)` per view with orient
  igFrontView = 4, igTopView = 1, igRightView = 2, iso = 9. `AddByFold` from an assembly view came out
  mirrored/inverted — create each orthographic view directly instead.
- Details: `DrawingViews.AddByDetailEnvelope(parentView, cx, cy, r, scale, x, y)` (sheet metres).
- Parts list lives on the DOCUMENT: `doc.PartsLists.Add(view, "", 1, 1)`; `sheet.PartsLists` →
  DISP_E_UNKNOWNNAME.
- Captions: `view.CaptionDefinitionTextPrimary = "..."; view.DisplayCaption = true`. Centre marks:
  `view.RetrieveCenterLinesCenterMarks(true)`. Notes: `sheet.TextBoxes.Add(x, y, 0).Text = "..."`.
- Detail views of an assembly exposed **0 `DVCircles2d`** — no attached dimensions possible there; the
  measurements went into notes. Dimension the parts' own drafts if real dims are needed.

**PDF of the working sheet only**: `SaveCopyAs(pdf)` prints the background sheets too (5 pages). Set
`Application.SetGlobalParameter(172 = seApplicationGlobalDraftSaveAsPDFSheetOptions, 0 = ActiveSheet)`
around the export and restore the user's value (`GetGlobalParameter(172, ref old)`). **Read the old value
FIRST** — on 2026-11-29 it was set to 0 without reading it, and the user's setting was lost.

**PowerShell pitfalls met here**: `[math]::Max(0, [math]::Min(1, t))` picks the INTEGER overload and rounds
`t` to 0/1 — write `0.0`/`1.0`; variables are case-insensitive (`$h` overwrote the sheet height `$H`); `SP`
is an alias of `Set-ItemProperty`; Windows PowerShell 5.1 reads a script without BOM as ANSI (paths with
"ç/õ" break) — save scripts as UTF-8 **with** BOM.

**Material by API (2026-11-13):** `Application.GetMaterialTable().GetMaterialList(...)` → *not implemented* on SE 223;
`ApplyMaterial(doc, name)` raises "value out of range" when the name is not in the ACTIVE library (e.g. a custom
library without INOX 316). Writing `Properties("MechanicalModeling").Item("Material").Value` as text works
(`Properties.Save()` + `doc.Save()`), but the density stays the old material's.

# Plastic plates with partial-depth grooves: CNC DXF and part drawings (SE 2023 v223, 2026-11-24)

Measured revising PVC/PC plates (29 parts, 10 with snap-fit grooves/rebates). Every DXF outline
was checked against the 3D range and every dimension against the model.

**`SaveAsFlatDXFEx` is unusable for 2.5D plates with blind features.**
- From the grooved side, a groove that runs edge to edge splits the planar face into strips: the "largest face"
  is ONE strip and the DXF is that strip (one plate: 204 x 133 instead of 204 x 300). From the full side the export
  is complete but its layers mean nothing for a router: the through window and a groove wall both came in
  `UP_FEATURES`, plus `DOWN_CENTERLINES` lines, and the extents were 0.325 mm larger than the part (another plate).
- What works: write the R12 DXF from the model. `CORTE` = every loop of the full extreme planar face (outline +
  through cuts). `CANAL_PROF_<d>MM` = the loops of each intermediate parallel planar face (groove floor) whose
  edges are covered by a side face that RISES from the floor toward the opening; through-hole loops inside the
  floor go DOWN and are left out (they are already in `CORTE`). Using only the floor's OUTER loop is wrong for
  ring grooves: one plate would have been pocketed over 618 x 504 instead of a 4 mm ring.
- Opening side = sign of the floor's normal along the thickness axis: `Face.GetParamRange` + `Face.GetNormal(1,
  ref uv, ref n)` from C# `dynamic` works. In Windows PowerShell the `Plane` object from `Face.Geometry` exposes no
  `GetNormal` ("não contém um método") — call it on the Face.
- Edges sampled with `GetParamExtents` + `GetPointAtParam`; three samples on a circle → emit ARC/CIRCLE (CCW in a
  right-handed view frame x = length, y = n × x), otherwise LINEs.

**Part drawing of a grooved plate**
- View from the groove side: `SetViewOrientation(n, lengthAxis)`; groove edges are then visible lines.
- A groove through the edge splits the outline edges: the opposite edges of an overall dimension must OVERLAP,
  otherwise `AddDistanceBetweenObjects` returns another distance (141/274 for a 204 width). Thickness in the
  fold view: the two horizontals T·scale apart with the largest x overlap (tabs and notches break them).
- Groove positions: baseline dims from the left/bottom edge to each distinct straight floor-edge coordinate,
  verified to 0.02 mm; depth goes in a note (one value per part here).

**Other facts from the same run**
- `AssemblyDocument.Save()` on an assembly loaded only in context (`Sub.asm` under `Top.asm`) → `E_FAIL`;
  `Documents.Open(path).Save()` on the same file works.
- A custom property linked in the Part template (e.g. "Espessura do Material"): writing it → `E_ACCESSDENIED`.
- A draft script without `DisplayAlerts = false` hung > 10 min after `SaveAs` + PDF, on the draft `Close`.

# Turned-part drawings: section view, leader text, datums on extension lines (SE 2023 v223, 2026-12-08)

Measured on AutoEDM's turned/turning-centre drawing, against a layout the user fixed by hand.

**Section view (A-A) from an end view**
- `endView.CuttingPlanes.Add()` → `.Profile.Lines2d.AddBy2Points(x1, y1, x2, y2)` in SHEET coordinates (the line
  through the view centre) → `.ViewSide = 2` → `.CreateView(0)` → `.Update()`; then place the new view with
  `SetOrigin`/`Move`. `DrawingView.Annotation` of the section returns its `CuttingPlane`.
- `DrawingView.SetCaptionPosition(x, y)` / `GetCaptionPosition` move the "SECTION A-A" caption.
- `ModelToView` works on the section view like on any other: map model points to it the same way.

**Leader text and measurement axis**
- `Dimension.Style.TextOrientation = 1` (horizontal) gives level text with a shoulder even on a slanted radial
  leader; `3` = parallel. `Dimension.Style` belongs to that dimension, the others are untouched.
- Order matters: set it AFTER `SetKeyPoint(3, knee)`. Before it, a leader pulled to the LEFT puts the text on the
  inside (over the part).
- `AddDistanceBetweenObjects` between two hole centres measures ALIGNED (18,028 for 15 × 10);
  `MeasurementAxisEx = 3` (explicit) measures horizontal/vertical, `MeasurementAxisDirection` picks which.
- Distance between two parallel lines picked by points is position-sensitive: the same view 5 mm to the side
  measured 44,8 instead of 6. Try several click pairs (midpoint + foot, ends, 1/4 and 3/4 along the line) and keep
  the first whose value matches the model.

**Angle between nearly parallel lines** (internal 2,5° cone, vertex ~180 mm away)
- Of the 8 combinations (line order × `MeasureLineDirection` × `AngleClockwise`) only one gives the right value
  WITH the arc next to the view; the others put the arc past the vertex, off the sheet. Search them: keep the
  one whose value matches and whose key points 4/5 are near the view, then solve `TrackDistance` linearly from two
  samples of key point 4's y. `SetKeyPoint(6, x, y)` then moves the text.

**Datum symbols and frames attached to a dimension**
- `DatumFrame`/feature-control-frame terminators attach to a dimension (`igDimension` 488188096). The leader is
  always PERPENDICULAR to the attached element: for a vertical leader on a vertical Ø dimension, attach at the
  extension-line point (key point 0/2), not on the dimension line.

**Other**
- `CenterMarks.AddByCenter(arcRef, x, y, 0, true)` puts a centre mark on a hole arc.
- `Edge.GetEndPoints([in,out] double[3], [in,out] double[3])`: pass allocated arrays; metres.
- Balloon text: `SetVertex(1, x, y, 0)` moves it (after `SetTerminator`); a 5-line property block spans about
  +3 mm to −16 mm around that vertex.

# Hole table (`HoleTables2`) (SE 2026, 226.00.11.04, 2026-12-26)

This section and the five after it were measured the same way: throwaway models (a 200 × 120 × 30 mm plate with
2× Ø10 through, 2× counterbored Ø9/Ø15×9 and 1× M8 blind; an assembly of two such plates and two pins), every
value read back and the sheet checked on a screenshot. Install in pt-BR, template tables of the install.

```
t = doc.HoleTables2.Add("", 0)                  // "" = default config, "ISO" also accepted; 0 = by view
t.AddNewXYoriginEx(dvLine.Reference, 1)         // key point of a DVLine2d: 0 = start, 1 = end -> plate corner
t.AttachDrawingView(view)
t.Update()                                      // 5 rows, 4 columns: Hole | X | Y | Size
t.SetOrigin(x, y)                               // it is born on top of the view
```

- The table also draws the hole labels, the centre marks and the origin symbol on the view. X/Y matched the model
  for all five holes. A sheet with two tables and no dimension of ours had 4 objects in `sheet.Dimensions`, and the
  two read had `Value` 0: probably the X/Y origins. Skip zero-value ones when auditing dimensions.
- **Only some holes**: `HoleTables2.Add("ISO", 1)` (by user selection) → origin → `t.AddHole(dvCircle.Reference, 1)`
  per hole → `Update()`.
- **One row per size**: `t.ListEachHoleSize = true` + `Update()`: 5 rows became 3 (A, B, C) and the labels on the
  view changed with them. X/Y then shows only one of the holes of the group.
- Read: `Rows.Count`, `Columns.Count`, `Cell(row, col).value` (1-based, header not counted).
  `GetHoles(1, out HTHole[])` hands back `Reference` objects (`.Object` = `DVCircle2d`), not `HTHole`.
- **`Size` of a threaded hole is the drilled diameter (6.65 mm), not "M8".** Add a callout column:

```
t.Columns.Add(4, true); c = t.Columns.Item(5)
c.PropertyText = "%F1"; c.HeaderRowValue = "Furo"; c.Width = 0.07; t.Update()
  -> "M8 x 16 mm (FURO 20 mm)" | "Ø 9 mm PASSANTE / REB. Ø 15 mm x 9 mm" | "Ø 10 mm PASSANTE"
```

  `%F1` is callout text 1; read or change it per hole type with `Get/SetHoleTableCalloutText(1, holeType, text)`.
  `Cell().value` returns the literal `%DI` where the sheet draws Ø.

| Property text in a column | Result |
|---|---|
| `%HN` `%XP` `%YP` `%HS` | label, X, Y, size |
| `%BS` `%BD` `%HD` `%TD` | counterbore Ø, counterbore depth, hole depth, thread depth (blank when through) |
| `%HT` `%HQ` | hole type (localized text), quantity (real with `ListEachHoleSize`) |
| `%TS` `%ZH` `%ZT` | EMPTY in a column; they resolve only inside a callout text |
| `%HC` `%C1` `%QT` `%HP` `%QN` `%QC` `%QP` `%QA` | not codes: printed literally |

- Not measured: `%F2`–`%F4`, table by feature (2), `RemoveHole`, several origins, `ConvertToTable`.

# Stepped, half and broken-out sections (SE 2026, 226.00.11.04, 2026-12-26)

Straight section: see "Turned-part drawings". What is new here:

- **Stepped section** = the same recipe with several connected lines. Sheet coordinates, end to end:
  `cp = view.CuttingPlanes.Add()` → `cp.Profile.Lines2d.AddBy2Points(…)` × 3 (0.09,0.25 → 0.175,0.25 →
  0.175,0.21 → 0.31,0.21) → `s = cp.CreateView(0)` → `s.Update()`. One view cut both the counterbore and the M8
  at different Y (`DrawingViewType` 4). The jog shows as a line in the section.
- **`Update()` the new section BEFORE `SetOrigin`.** `SetOrigin` on a section that was never updated moved the
  PARENT view as well (parent y 0.25 → 0.13). Updated first, the parent stayed where it was.
- `cp.Profile.Validate()` returned −1 on every one of these profiles and the views were right: do not gate on it.
- `s.SectionOnly = true` + `Update()` leaves only the cut faces (37 → 26 lines).
- **Two perpendicular lines (an L) are not a half section**: the view came out with the cut half only (15 lines).
  `SectionFullModel = true` + `Update()`/`ForceUpdate()` read back true and changed nothing. The L drawn in the
  other direction was not tried.
- **Broken-out section**: `b = view.BrokenOutSectionProfiles.Add(targetView)` — pass the target view, the call without it
  was refused with `DISP_E_TYPEMISMATCH` → `b.Profile.Circles2d.AddByCenterRadius(x, y, r)` (sheet coordinates) →
  `b.Depth = 0.06` → `view.Update()`. `Depth` counts from the FRONT of the part as seen in the view: 60 mm on a
  120 mm deep plate cuts at its middle. Check: `view.IsBrokenOutSectionTarget` and `IsCut` are true.
- **Half section** (half outside, half cut) = a broken-out section whose profile is a closed four-line rectangle
  over half of the view, with `Depth` down to the centre plane.
- `Sheets.AddSheet(name, 0)` makes a sheet with no background (`BackgroundVisible` false, reading `Background` →
  E_FAIL) and does not activate it: call `Activate()`.

# Components inside an assembly view (SE 2026, 226.00.11.04, 2026-12-26)

Mold sections: pins, screws and ejectors are drawn whole, plates are cut, each plate with its own hatch.

`view.ModelMembers.Item(1)` is the assembly → `.ModelMembers.Item(i)` the occurrence (`ComponentName`
"pino_teste.par:1", `ComponentType` 1) → its `.ModelMembers` are the solid body (`ComponentType` 7), the coordinate
system (11) and the reference planes (8).

| Want | Do, then `view.Update()` |
|---|---|
| Part not sectioned | **solid body** `.DisplaySection = false` (`true` cuts it again) |
| Own hatch | **solid body** `.HatchSpacing = 0.008` (m) and `.HatchAngle = 1.0472` (rad); only that part changes |
| Hide the part in this view | **occurrence** `.DisplayType = 1`; the other views keep it |

- **Read and write section and hatch on the solid body, not on the occurrence.** On the occurrence they come back undefined
  (`DisplayType` 3, `HatchAngle`/`HatchSpacing` → E_INVALIDARG), and it still reads 3 after a successful hide.
- **`occurrence.DisplayType = 0` also turns ON the part's reference planes and coordinate system** in the view.
  Undo by setting those children to 1. This is why the first row uses `DisplaySection`.
- Written but effect not verified: `DisplayAsReference`. Not measured: `CutHardware`.

# Parts list in full (SE 2026, 226.00.11.04, 2026-12-26)

`pl = doc.PartsLists.Add(view, "ISO", 1, 1)` (list + balloons) is born at the bottom, outside the frame: `SetOrigin`.

- Row → model: `pl.Rows.Item(i).ModelNode` has `FileName`, `ComponentName`, `ItemNumber`, `IsBallooned`,
  `IncludeInPartsList`.
- `ModelNode.IncludeInPartsList = false` works per OCCURRENCE: with two equal pins the quantity went 2 → 1, the row
  stayed. **`pl.IsUpToDate` stayed true after that change**: call `Update()` anyway.
- **Sort**: the default list already sorts by column 1 (`SortPrecedence` 1). Giving column 2 precedence 1 too had
  no effect; set column 1 to `SortPrecedence = 0` first, then column 2 to 1 (`SortAscending`), then `Update()`.
- `RenumberAccordingToSortOrder = true` renumbers the items in that order and the balloons follow.
- **Own item number** (101, 102…): `ModelNode.ItemNumber = 101` + `Update()`, with
  `RenumberAccordingToSortOrder = false`. Cell and balloon showed 101.
- `ListType` 0 top level, 1 atomic, 2 exploded. With 2 and `ShowTopAssembly = true` the assembly came as a first row
  without item or quantity. 1 was not measured.
- `Rows.Item(i).HideRow = true` + `Update()` removes the row from the sheet; `Rows.Count` still counts it.
- **Typing over a cell FAILED.** `Cell(r,c).value = "P20"` is ignored without an error. With
  `AllowCellOverrides = true` first, `IsOverridden` turned true but the text was still the old one, in `value` and on
  the sheet, after `Update()`, in a blank column (`%{Material|G}`) and in a filled one (`%{Autor|G}`). Tried on an
  exploded list only. Put the text in a file property and show it with a property column.
- Not measured: `AddEx`, `MarkUnballoonedItems`.

# Surface finish symbols; edge conditions (SE 2026, 226.00.11.04, 2026-12-26)

```
s = sheet.SurfaceFinishSymbols.AddByTerminator(dvLine.Reference, x, y, 0, false)   // sheet metres, on the edge
s.SurfaceFinishSymbol = 2        // machined
s.RoughnessValue = "Ra 1,6"
```

- **The symbol is born INVISIBLE**: `Add` succeeds, `Count` grows, nothing is drawn, and reading
  `SurfaceFinishSymbol` → E_INVALIDARG until it is set. Always set the type.
- Types: 1 basic, 2 machined, 3 no removal, 4/5/6 the same with the horizontal bar, 18/19/20 the same in ISO form,
  7–10 triangles. Lay (`SurfaceLaySymbol`): 1 none, 2 perpendicular, 3 and 4 parallel, 5 crossed, 6 circular, 7 radial.
- **Which text field**: with type 2 `RoughnessValue` was drawn above the symbol. With type 19 `Requirements`
  ("Ra 0,8") was drawn under the bar, `ProductionMethod` ("RETIFICADO") over it, `MachiningAllowance` at the left.
- On a vertical edge the symbol turned by itself and stayed outside the part; `RotationAngle = π/2` changed nothing.
- **With a leader**: `s.Leader = true` → `s.AddVertex(x, y, 0)`; the symbol goes to the vertex.
- `AllAround = true` draws the circle; `TextScale = 2` enlarges the symbol and its text. `Range(out x1, y1, x2, y2)` gives the
  drawn box, useful against overlaps.
- **Create with `AddByTerminator`.** Those symbols, with and without a leader, followed the view on `SetOrigin`. The one
  made with `AnnotInitData.SetTerminatorElementEx` + `AddSurfaceFinishSymbol` stayed behind, detached to the eye,
  while `IsTerminatorAttachedToEntity` still read true (one symbol tried; `ForceUpdate` did not help).
- **Free symbol** (general finish near the title block): a null terminator fails, E_INVALIDARG in
  `AddByTerminator`, null with no error in `AddSurfaceFinishSymbol`. What worked: draw a `sheet.Lines2d` line, attach the
  symbol to it, delete the line — the symbol stayed in the collection (its look after the delete was not checked).
- **Edge condition (ISO 13715) has no creation API.** The installed type libraries have the command
  (`DetailTextEdgeCondition` = 32873) and the global parameters 282 and 408, but no object, collection or `Add`, and
  `Sheet` exposes no such collection. Not tried: the command itself, which waits for the user's click.

# Updating and revising a drawing (SE 2026, 226.00.11.04, 2026-12-26)

**The out-of-date flags lie while the draft stays active.** With the draft active and the part changed by code
(Ø10 → Ø12, volume checked), before and after saving the part:

| Flag | Right after the change | After activating the part and then the draft |
|---|---|---|
| `DrawingView.IsUpToDate` | true (wrong) | **false** (right) |
| `ModelLink.ModelOutOfDate` | false (wrong) | false (wrong) |
| `HoleTable2.IsUpToDate` | true (wrong) | true (wrong) |

- Activating the draft again while it is already active, or switching sheets, does not refresh the flag.
- **So do not ask, update**: `doc.UpdateAll(false)` rebuilt the views while the flag still said true, and refreshed the
  hole table too (the row of a deleted hole was gone).
- `view.Update()` updates that view only: other views and the hole tables keep the old values. `ModelLink.UpdateViews()`
  updated the remaining views of that model. A table alone: `t.Update()`.
- `ModelLink.GeometricVersion` changes when a view is updated, not when the model changes.
- **`UpdateAll` can rename the holes** (`RenumberOnUpdate` true, the default): M8 went from A to C after it was
  removed and came back. `RenumberOnUpdate = false` exists; its effect was not measured.

**What changed in the dimensions**
- `doc.DimensionTrackerStatisticsEx(out changedAnnot, changedDim, detachedAnnot, detachedDim, annotReattached,
  dimReattached)`: Ø10 → Ø12 counted 1 changed; deleting the M8 counted 1 detached.
- A dimension on a deleted feature stayed on the sheet with the OLD value (6.647), and `StatusOfDimension` 5 (one end
  detached; 1 = detached, 4 = driven, the normal one). Audit by status: the value alone looks fine. On SE 2023 the
  dimensions were already gone (see "Plate drawings"); do not count on either.
- **`doc.ClearAllDimensionTrackerEntries()` DELETED the detached dimension** (`Dimensions.Count` 6 → 5, the object
  died), not only the list of changes. One case measured. Read the statistics and the statuses first, and never
  call it on a user's drawing without asking.

**Changing the model file** (rev B, or a copied project): `link.ChangeSource(fullPath)` → `FileName` is the new one and
`IsUpToDate` turns false at once → `doc.UpdateAll(false)`. Views, sections and hole table took the new file, and
the Ø dimension stayed attached with the right value (4 = driven). The new file was a disk copy of the same part;
an unrelated part was not tried.

**Which dimension changed, one by one** (2026-12-27): `doc.DimensionTrackerNumEntries(out n)`, then for `1..n`
`doc.DimensionTrackerEntry(i, out balloonId, out obj, out reason, out previous, out current, out sheetName)`.
- `obj` is the live `Dimension`; `previous`/`current` in metres; `reason` 1 = value changed, 3 and 4 = detached, 5 = deleted
  (`DimensionTrackerReasonCode`; only 1 was seen).
- Index 0 raises nothing and returns garbage: stay in `1..n`.
- The `obj` slot must go in as `new DispatchWrapper(null)`: solid-edge-com skill, `com-rules.md`.

**Which files are out of date**: `link.GetFilesToUpdate(out n, ref files)`, with `files` going in as `new string[0]`.
- Link to an **assembly** whose part had changed: 1, the path of the assembly. It also answered with only the draft open, and after reopening it.
- Link to a **part** that had changed: 0, even with the views out of date. Update without asking, as above.
- `assembly.InterDocumentUpdate.GetFilesToUpdate(ref files)` listed the changed **part**; on a just-opened assembly, nothing.

- Not measured: `UpdateRetrievedDimensionsAndAnnotations`.

# Several sheets, backgrounds, PDF and printing (SE 2026, 226.00.11.04, 2026-12-27)

**Sheets**
- `doc.Sheets.AddSheet(name, 0, missing, missing)`: section type 0 = working, 1 = background. `InsertBefore` takes the
  sheet's name. A repeated name fails, E_FAIL. `Sheets.Item(name)` works; rename with `sheet.Name = ` or `Sheets.Rename`.
- `Sheets.Item(i)` keeps the creation order; the order of the tabs is `sheet.Number`, counted inside each section.
- **A sheet added by code has NO background**: reading `sheet.Background` fails, E_FAIL. Set it with the Sheet
  *object*: `sheet.Background = doc.Sheets.Item("Folha-A3")` (a name string → DISP_E_TYPEMISMATCH).
- **The background does not set the size.** The new sheet stayed A2 with an A4 background. Set
  `sheet.SheetSetup.SheetSizeOption` too (29/31/33/35 = A4/A3/A2/A1 wide; `PaperSizeConstants`).
  Own size: option −2, then `SheetWidth`/`SheetHeight` in metres. `SheetSetup` members are hidden in the typelib, but work.
- Default view scale of the sheet: `SheetSetup.SetDefaultDrawingViewScale(1, 2)`.
- **`ReplaceBackground(file, backgroundName)` is called on the BACKGROUND sheet**, with the file closed: an empty
  background received the 27 lines of the other file's title block and its sheet kept its own name. On a working sheet: E_FAIL; a
  wrong background name: E_FAIL too. `ReplaceBackgroundEx(file, name, true)` also ran.
- **Deleting a background in use gives no error**: the sheets that used it are left with none.
- Deleting the last view of a model removed its `ModelLink`: `ModelLinks.Item(1)` fails afterwards, add the link again.

**PDF of several sheets**: global parameter 172 (`seApplicationGlobalDraftSaveAsPDFSheetOptions`) 0 = active sheet,
1 = all, 2 = selected (range in 173). With 1, `doc.SaveAs("x.pdf")` wrote 2 pages, the two working sheets, each in its own
size (174 was true), and no background sheet. Read the user's value first and restore it.

**Printing.** Prefer the PDF above. Before any print call read back `Printer` and `PrintToFile`: the default may be a real printer.
- `doc.PrintOutEx("Microsoft Print to PDF", 1, missing, missing, missing, true, "C:\\x.pdf")` wrote one PDF with all the working
  sheets, no dialog. Pages came out A4 portrait: pass orientation and paper size (not measured).
- `app.GetDraftPrintUtility()` → `Printer`, `PrintToFile`, `PrintToFilePath`, `PaperSize` (8 = A3, 9 = A4), `Orientation`
  (1 = landscape), `BestFit` → `AddSheet(sheet)` or `AddDocument(doc)` → `PrintOut()`. Printed to file through "Microsoft Print to PDF":
  - One file PER SHEET, `<document>_<sheet>.pri` (the content is a PDF), `_0`, `_1`… when it exists. **`PrintToFileName` was
    ignored**, with one sheet or two.
  - `PrintToFilePath` was obeyed although reading it back still returned the old folder.
  - **The options stay for the whole session**, in every later `GetDraftPrintUtility()`: these are the user's. Save and restore them.
    `PrintToFileName` cannot go back to empty (E_INVALIDARG). `SavePreferences` was not called.
  - `PrintOut` with an empty list gives no error. With `SheetsPerPage = 1` (several per page) no file appeared, also with no
    error; cause not found.

# Auxiliary and broken views (SE 2026, 226.00.11.04, 2026-12-27)

**Auxiliary view**: `DrawingViews.AddByAuxiliaryFold(view, x1, y1, x2, y2, x3, y3)`, all in SHEET metres: two points of the
fold line (the ends of the slanted edge) and the position. Sheet = view origin + scale × local.
- `DrawingViewType` 3. **The side of the third point decides from where the part is seen**: outside the 28.28 mm chamfer the
  view shows it in true size; inside, seen from the opposite side, it is hidden. The order of points 1 and 2 changed nothing. A third
  point ON the fold line is accepted too, and the view came out seen from the wrong side.
- The view does not land on the point: it lands on its projection on the line through the PARENT's origin, square to the fold.
- **`SetOrigin` on the auxiliary view drags the parent view**: aligned, (200, 300) went to (165, 265) mm. Move it only along
  the fold direction, and read both `GetOrigin` afterwards.

**Broken view**: `view.BreakLinePairs.Add(dir, a, b, recursive)`; dir 0 = vertical lines (a, b are X), 1 = horizontal lines
(a, b are Y).
- **a and b are SHEET metres, not view-local.** Outside the view the call returns null and creates nothing, with no error:
  check `BreakLinePairs.Count`. The pair follows the view when it moves.
- The view shrinks to both sides and the origin stays. `Gap` is born 12.7 mm.
- **`Gap` takes effect only after `view.ForceUpdate()`**; `Update()` and `UpdateAll(false)` kept the old drawing. `Type` was set
  before a `ForceUpdate` too. **`ForceUpdate` kills the references** read from the view: using them gives E_NOINTERFACE, read
  `DVLines2d…Reference` again.
- `Type` (looked at in the PDF): 0 straight · 1 S-curve (cylindrical) · 2 zigzag · 3 long line with small zigzags · 4 curved wave.
- `recursive = true` did not reach a folded view that already existed. **A view folded AFTER the break inherits it.** Break first,
  fold later.
- Two overlapping pairs are accepted with no error and ruin the view.
- `xy1`/`xy2` are read-only: delete the pair and add another. `AddWithBreakAxis` returned null in the three calls tried.

**Dimensions across a break**
- The value stays the real one (300 mm).
- **Use `AddDistanceBetweenObjects` on the two END edges, before the break**: it then follows the broken view.
- `AddLength` on the broken edge draws the full length, past the part. Do not use it there.
- Created after the break, `AddDistanceBetweenObjects` had the right value and lines (after `ForceUpdate`), but its text was
  ~345 mm off to the side.
- `DVLine2d` coordinates and `ModelToView` go on answering as if there were no break.

# Retrieving and arranging dimensions (SE 2026, 226.00.11.04, 2026-12-27)

**Bring the model's dimensions**: `view.RetrieveDimensions()` with no arguments. It brought the sketch dimensions of the part that
are square to the view (3 linear and one Ø), attached (`StatusOfDimension` 4) and outside the outline.
- Again: does not duplicate. `RetrieveDimensions(false)` removes the retrieved ones and spares the ones made by hand.
- By type: `RetrieveDimensions(true, missing, true, false, false, false, false)` = linear only.
- After a change in the part (60 → 70), `doc.UpdateAll(false)` updated them; `UpdateRetrievedDimensionsAndAnnotations`
  before it changed nothing, after it added nothing.
- Changing the part by its sketch dimension: a dimension born with `Constraint = false` only measures, and **setting its `Value` is
  ignored with no error**. `Constraint = true` first.

**Arrange**: overlapping dimensions, including one drawn over the part, came out stacked and even:

```csharp
doc.SelectSet.RemoveAll();
view.AddConnectedDimensionsToSelectSet();        // every dimension attached to the view
sheet.ArrangeDimensionsInSelectSet(1.0, true);   // pitch multiplier, associative
doc.SelectSet.RemoveAll();
```

- First row 10.5 mm from the outline, next ones every 10.5 mm × multiplier (measured with 1 and 2, style ISO (mm)). The
  first row does not change with the multiplier. Radial and Ø dimensions stay where they are.
- **A repeated dimension is not removed**: the two 300 were stacked. An empty selection gives no error. The effect of `associative`
  was not compared.

# Free tables, blocks and bolt hole circles (SE 2026, 226.00.11.04, 2026-12-27)

**Free table**: `doc.Tables.Add()` goes to the active sheet, born with 0 columns, 0 rows and 0 titles.
- `t.Columns.Add(index, after)`, `t.Rows.Add(index, after)`; the first one accepts index 0 with after = true.
- `t.Titles.Add()` → `.value`; `t.Columns.Item(j).HeaderRowValue`, `.Width` (m); `t.Cell(i, j).value` — only by number: by column
  name, E_NOTIMPL.
- `t.SetOrigin(x, y)` = upper-left corner (`AnchorPoint` 0). Finish with `t.Update()`.
- Long table: `MaximumRowsFirstPage = 5` and `MaximumRowsAdditionalPages = 5` broke 11 rows into 3 blocks side by side on the same
  sheet, title and header repeated (`CreateNewSheetsForTable` false).

**Blocks**
- Definition: put the drawing in `doc.SelectSet`, then `doc.Blocks.Add(name, xOrigin, yOrigin, true, deleteGraphics)`. It does
  **not** leave an occurrence in place, not even with `deleteGraphics = true` (the lines are gone from the sheet).
- **With nothing selected it creates an EMPTY block, no error.** Repeated name: E_INVALIDARG.
- Insert: `sheet.BlockOccurrences.Add(name, x, y, missing, scale, angleRad)`; scale 2 and π/4 measured. Unknown name: E_FAIL.
- `occurrence.Unblock()` turns it back into lines. `doc.Blocks.AddBlockByFile("x.dft")` made a block with the file's name.
- **`block.Delete()` deletes its occurrences too, no warning.** Check `block.OccurrenceCount` first.

**Bolt hole circle** (`sheet.BoltHoleCircles`): pass `DVCircle2d.Reference` and key point 0 (the centre).
- `AddBoltHoleCircleBy3Points(r1, 0, r2, 0, r3, 0)`: three holes. `ByCenterAndRadius(centre, 0, hole, 0)`: centre and one hole.
  Both gave the right circle. `By2Points`: the two points are the ENDS OF A DIAMETER; two holes that are not opposite give a
  wrong circle.
- `AddMember(ref, 0)` adds the other holes; it accepted the ones that were already in and `Count` stayed at 6.
- Ø: `sheet.Dimensions.AddRadialDiameter(circle)` → 36 mm, the model value. `circle.Circle2d(out x, out y, out r)` is in sheet
  size (9 mm for a 36 mm circle at 1:2).

# Known gaps

Not measured yet: several sheets per printed page, orientation and paper size in `PrintOutEx` · `AddWithBreakAxis` and
`AddBreakAxisForBreakLines` · the text of a dimension created on an already broken view · `associative` in the arrangement ·
table styles, groups and merged cells · block labels and block tables · sheet groups.
