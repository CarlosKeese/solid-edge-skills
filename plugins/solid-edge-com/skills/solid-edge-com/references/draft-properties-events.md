# Draft sheets, file properties, and events

Measured against **SE 2026 build 226.00.08.004 x64**, pt-BR install, 2026-10-17.

---

## Contents

- Draft: a new document has SIX sheets, not one (`Sections`, iterating only the working sheets)
- File properties (property sets, bad-key crash, `Custom`)
- Drawing views and dimensions from code (views, dimensions, placement, balloons, PDF, GD&T, centerlines)
- Events (typed delegates, message pump, the 16 `ISEApplicationEvents`, event coclasses, command recorder)
- Sheet metal, weldment, frames — what little is confirmed
- Plate drawings: default dimension placement (`TrackDistance`, PDF of a saved draft, title block)
- Sheet-metal and welded-assembly drawings (flat pattern, bend tables, weld symbols, assembly drawings, PDF)
- Plastic plates with partial-depth grooves: CNC DXF and part drawings
- Turned-part drawings: section view, leader text, datums on extension lines, balloon text position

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

# File properties

```
Document.Properties -> PropertySets     Count = 7
  SummaryInformation · ExtendedSummaryInformation · DocumentSummaryInformation
  Custom · ProjectInformation · VersionHistory · MechanicalModeling
```

`SummaryInformation` has **17** members.

**Set names are invariant English; the property names inside them are TRANSLATED.**
`Properties.Item("SummaryInformation").Item("Title")` gives `DISP_E_BADINDEX` on a pt-BR
install because the property is called `"Título"`. Full table and the
language-independent patterns are in **`localization.md`** — read that before writing any
property code.

**A bad key can crash inside SE instead of returning an error (SE 2023 v223, 2026-11-23).**
`Properties.Item(0)` (the collection is 1-based), or `Item("<set>")` on a document that lacks
that set (a document just created from a template, an `OccurrenceDocument` proxy), dereferences
NULL in `FWKAUTO.DLL+0x7dc57` (`CDPropertySets::IPropertySetsAutoImp`). Out of process, COM
swallows the access violation: the caller gets `RPC_E_SERVERFAULT` (0x80010105) and SE stays
up, but Windows logs an Edge.exe APPCRASH and writes a dump to `%LOCALAPPDATA%\CrashDumps`.
In process there is no such net. Read `Count`, loop `1..Count` and match `Name`; never blind
`Item(name)` on a document you did not open yourself. If it happens anyway, save and restart SE.

For your own data use the `Custom` set, where you own the name:

```csharp
doc.Properties.Item("Custom").Add("ReconTag", "v1");   // -> PropertyEx
```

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
  with 3, ≈6 mm tall at the house style). `Add(x,y)` + `SetTerminator` jumps the box onto the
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
- Measured box widths at the house style: 3 cells ≈ 20 mm; `%PO|%DI0,01|A` (position, Ø zone)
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

# Events

## Two conditions, and the event never arrives without both

### 1. The typed delegate from the interop

`Application.ApplicationEvents` is **dispid 75**. A detail worth knowing: the live type of
that object reports itself as **`Application (SolidEdgeFramework)`** — the `Application`
coclass implements the event interfaces itself; there is no separate `ApplicationEvents`
object to find.

```
SolidEdge.Framework.Interop.ISEApplicationEvents_Event
  event    : AfterNewDocumentOpen
  delegate : ISEApplicationEvents_AfterNewDocumentOpenEventHandler
```

These are part of the **230 event delegates** that `interop.SolidEdgeFrameworkLib.dll`
carries (see `inventory-and-binding.md`). They are the practical path for events in C#,
instead of hand-writing a COM sink.

And you can subscribe **without a compile-time reference**, by reflection:

```csharp
object src   = app.ApplicationEvents;
Type   iface = ResolveInteropType("SolidEdge.Framework.Interop.ISEApplicationEvents_Event");
EventInfo ev = iface.GetEvent("AfterNewDocumentOpen");
Delegate  h  = Delegate.CreateDelegate(ev.EventHandlerType!, typeof(MyClass), nameof(MyClass.OnNewDoc));

ev.AddEventHandler(src, h);
try { /* … */ }
finally { ev.RemoveEventHandler(src, h); }   // ALWAYS remove
```

The handler signature must match the delegate — here `void OnNewDoc(object theDocument)`.
Always remove: a handler left attached to an application-level COM object keeps a live
reference.

### 2. A MESSAGE PUMP, or nothing is delivered

A COM callback destined for an **STA** is delivered as a window message. In a console
`[STAThread]` with no message loop it sits in the queue and **never runs** — no error, no
warning, looking exactly like "the event doesn't fire".

Measured: `Documents.Add` + 3 s of pumping → **1 event delivered**, with the document
arriving in the handler (live type `PartDocument`).

```csharp
[DllImport("user32.dll")] static extern bool PeekMessageW(out Msg m, IntPtr h, uint a, uint b, uint r);
[DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg m);
[DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref Msg m);

static void Pump(TimeSpan d)
{
    var until = DateTime.UtcNow + d;
    while (DateTime.UtcNow < until)
    {
        while (PeekMessageW(out var m, IntPtr.Zero, 0, 0, 1 /*PM_REMOVE*/))
        { TranslateMessage(ref m); DispatchMessageW(ref m); }
        Thread.Sleep(10);
    }
}
```

In an **in-process add-in this is free** — SE already pumps its own loop. In an external
`.exe` it is your job. In WinForms/WPF the UI loop handles it.

## The 16 `ISEApplicationEvents` events

| dispid | event | parameters |
|---|---|---|
| 1610678272 | `AfterActiveDocumentChange` | `theDocument` |
| 1610678273 | `AfterCommandRun` ✅ tested | `int theCommandID` |
| 1610678274 | `AfterDocumentOpen` | `theDocument` |
| 1610678275 | `AfterDocumentPrint` | `theDocument, int hDC, double* ModelToDC, int* Rect` |
| 1610678276 | `AfterDocumentSave` | `theDocument` |
| 1610678277 | `AfterEnvironmentActivate` | `theEnvironment` |
| **1610678278** | **`AfterNewDocumentOpen`** ✅ tested | `theDocument` |
| 1610678279 | `AfterNewWindow` | `theWindow` |
| 1610678280 | `AfterWindowActivate` | `theWindow` |
| 1610678281 | `BeforeCommandRun` ✅ tested | `int theCommandID` |
| 1610678282 | `BeforeDocumentClose` | `theDocument` |
| 1610678283 | `BeforeDocumentPrint` | `theDocument, int hDC, double* ModelToDC, int* Rect` |
| 1610678284 | `BeforeEnvironmentDeactivate` | `theEnvironment` |
| 1610678285 | `BeforeWindowDeactivate` | `theWindow` |
| 1610678286 | `BeforeQuit` | — |
| 1610678287 | `BeforeDocumentSave` | `theDocument` |

⚠️ `AfterDocumentPrint`/`BeforeDocumentPrint` take `double* ModelToDC` and `int* Rect` —
**raw pointers, not SAFEARRAY**. They are the only members of this interface with pointer
parameters and will need their own marshaling care. Not tested.

## The 45 event coclasses

44 in `SolidEdgeFramework` plus 1 in `SEPreviewLib`. Full list:
`python scripts/apiq.py events` (needs `api.json`; the shipped index does not keep event interfaces). The likely-useful ones:

`ApplicationEvents` ✅ · `DocumentEvents` · `FileUIEvents` · `BeforeFileSaveAsEvents` ·
`Command` · `Mouse` · `AddInEvents` · `CommandBarButtonEvents` · `ViewEvents` ·
`ModelRecomputeEvents` · `AssemblyRecomputeEvents` · `AssemblyChangeEvents` ·
`AssemblyConfigurationChangeEvents` · `SketchRecomputeEvents` · `DrawingViewEvents` ·
`PartsListEvents` · `ShortcutMenuEvents` · `NewFileUIEvents` · `AddInEdgeBarEvents` ·
`AddInSaveAsTranslatorEvents` · `FeatureSelectedFromPFEvents` · `AnimationEvents` ·
`DisplayEvents` · `GLDisplayEvents` · `RenderEvents` · `BendTableEvents` ·
`DraftBendTableEvents` · `ConnectorTableEvents` · `BlockTableEvents` ·
`FamilyOfPartsEvents` · `DividePartEvents` · `PhysicalPropertiesChangeEvents`

Each coclass exposes two event interfaces (`DISE…` and `ISE…`); `tlbimp` generates the
`_Event` + `_SinkHelper` + `_EventProvider` trio for each, plus one delegate per event.

⚠️ **Only `ApplicationEvents.AfterNewDocumentOpen`, `BeforeCommandRun` and `AfterCommandRun` were
tested.** The other 13 events on that interface and the other 44 coclasses are typelib reading.

**Command recorder (2026-11-30, SE 2023, out of process):** `BeforeCommandRun`/`AfterCommandRun`
deliver the `int` command ID of every ribbon/menu action — the way to turn "the user clicked X" into a
`StartCommand(id)` you can replay. Same recipe as above (typed delegates by reflection + a
`PeekMessage` pump), here as C# inside `Add-Type` in **powershell.exe 5.1** (STA by default; pwsh 7
would need `-STA` care). Look the IDs up with `apiq value <id>`; some (e.g. 40552) are not in any
typelib enum. The idle select tool (45000 in every environment) fires between commands — ignore it.
First result: Edit-in-place is `57872` → `references/api-signatures.md` ("In-place editing").

---

# Sheet metal, weldment, frames — what little is confirmed

**SheetMetal** ✅ only the document shell was touched here; flat patterns and flat views were measured later (see "Sheet-metal and welded-assembly drawings" below):

```
Documents.Add("SolidEdge.SheetMetalDocument")  ->  SheetMetalDocument
```

declared in the **`SolidEdgePart`** typelib (not a sheet-metal-specific library — looking
for it under "SolidEdgeSheetMetal" finds nothing). A new document has
`ModelingMode == 1` (synchronous), `Models.Count == 0`, `RefPlanes.Count == 3`.

📘 Entry points read from the typelib, **not tested** (except `FlatPatternModels`, used on 2026-11-12, see below): `Models` (24681),
`FlatPatternModels` (24707), `FlatPatternEdgebarFeatures` (24719), `BendTable` (24734),
`SimplifiedModels` (24703), `PropertyTableDefinitions` (24690), `AttachedPropertyTables`
(24689), `AdjustableDefinition` (24721) / `IsAdjustablePart` (24722).

**No sheet-metal feature was created** — no flange, tab, bend, dimple, louver, jog, hem,
contour or unbend. Treat that area as undiscovered.

**Weldment** 📘 shows up mostly as constant sets: `WeldmentCommandConstants` (**134**
values), `WeldmentGlobalConstants` (7), `WeldmentSectionTypeConstants` (4),
`WeldmentLinkStatusConstants` (3), `WeldmentDrawingViewTypeConstants` (3),
`AssemblyWeldmentOccurrencesOptionsConstants` (3), plus `DimWeldBead*` (4 + 4).
`SolidEdge.WeldmentDocument` has its own ProgID and `_IWeldmentDocumentAuto` lives in
`SolidEdgePart`.

**Frames** 📘 `StructuralFrames` / `StructuralFrame` (54 members) live in
**`SolidEdgeAssembly`**, with `StructuralFrameEndConditionConstants` (12),
`StructuralFrameExtendTrimPositionConstants` (2), `FrameShapeConstants` (2).

Explore with `python scripts/apiq.py members StructuralFrame` and
`python scripts/apiq.py enum WeldmentCommandConstants`.

---

# Plate drawings: default dimension placement (SE 2023 v223, 2026-10-29)

Measured building purchase drawings of laser-cut plate blanks (top view + `AddByFold(igFoldDown=2)`
thickness view + iso) from the PanFlight Draft template. All values checked against the model.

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
  (none dangling to delete).
- PDF of a saved draft: `draft.Activate(); draft.SaveCopyAs(pdf)` after `SaveAs(dft)` — works.

**PanFlight Draft title block** (`PanFlight Draft.dft`, A3 background by default, 420×297):
TITULO = part `Título`; Nº Des. = part `ProjectInformation.Document Number`; REV = part
`Revision`; NOME (file) = part file name; DESENHO = the **draft's** `SummaryInformation` item 3
(Autor) — defaults to the Windows login, which wraps in the cell, so set it. **PESO keeps showing
"Erro: Sem referência"** even after `UpdatePropertyTextCacheAndDisplay` and after computing and
saving the part's mass — it shows in the empty template too; not solved. "SCALE: 1:2" is fixed
background text (no recipe to change it was recorded).

# Sheet-metal and welded-assembly drawings (SE 2023 v223, 2026-11-12)

Measured building bend drawings (502.02, 501.02, 502.01) and welded-assembly drawings (201.00, 301.00…)
for the SaltSpray machine, PanFlight template. Every value was checked against the model.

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

**Placing one weld symbol per joint (heuristics that held on 7 SaltSpray assemblies):** symbol on the front or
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
`ApplyMaterial(doc, name)` raises "value out of range" when the name is not in the ACTIVE library (the PanFlight
library has INOX 304/310/420, no 316). Writing `Properties("MechanicalModeling").Item("Material").Value` as text works
(`Properties.Save()` + `doc.Save()`), but the density stays the old material's.

# Plastic plates with partial-depth grooves: CNC DXF and part drawings (SE 2023 v223, 2026-11-24)

Measured revising the SaltSpray PVC/PC plates (29 parts, 10 with snap-fit grooves/rebates). Every DXF outline
was checked against the 3D range and every dimension against the model.

**`SaveAsFlatDXFEx` is unusable for 2.5D plates with blind features.**
- From the grooved side, a groove that runs edge to edge splits the planar face into strips: the "largest face"
  is ONE strip and the DXF is that strip (301.03: 204 x 133 instead of 204 x 300). From the full side the export
  is complete but its layers mean nothing for a router: the through window and a groove wall both came in
  `UP_FEATURES`, plus `DOWN_CENTERLINES` lines, and the extents were 0.325 mm larger than the part (301.01).
- What works: write the R12 DXF from the model. `CORTE` = every loop of the full extreme planar face (outline +
  through cuts). `CANAL_PROF_<d>MM` = the loops of each intermediate parallel planar face (groove floor) whose
  edges are covered by a side face that RISES from the floor toward the opening; through-hole loops inside the
  floor go DOWN and are left out (they are already in `CORTE`). Using only the floor's OUTER loop is wrong for
  ring grooves: 201.01 would have been pocketed over 618 x 504 instead of a 4 mm ring.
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
- `AssemblyDocument.Save()` on an assembly loaded only in context (701.asm under 700.asm) → `E_FAIL`;
  `Documents.Open(path).Save()` on the same file works.
- PanFlight Part custom property "Espessura do Material" is linked: writing it → `E_ACCESSDENIED`.
- A draft script without `DisplayAlerts = false` hung > 10 min after `SaveAs` + PDF, on the draft `Close`.

# Turned-part drawings: section view, leader text, datums on extension lines (SE 2023 v223, 2026-12-08)

Measured on AutoEDM's turned/turning-centre drawing (14862.100), against a layout the user fixed by hand.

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
