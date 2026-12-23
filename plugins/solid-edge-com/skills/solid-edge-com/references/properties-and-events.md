# File properties, events, and sheet-metal / weldment / frame documents

Measured against **SE 2026 build 226.00.08.004 x64**, pt-BR install, 2026-10-17. Split out of
`draft-properties-events.md` on 2026-12-08: the draft part (sheets, views, dimensions, drawings) is now the
`solid-edge-draft` skill.

## Contents

- File properties (property sets, bad-key crash, `Custom`)
- Events (typed delegates, message pump, the 16 `ISEApplicationEvents`, event coclasses, command recorder)
- Sheet metal, weldment, frames — what little is confirmed (documents and entry points; drawings of them are in
  the `solid-edge-draft` skill)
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

**SheetMetal** ✅ only the document shell was touched here; flat patterns and flat views were measured later (see "Sheet-metal and welded-assembly drawings" in the `solid-edge-draft` skill):

```
Documents.Add("SolidEdge.SheetMetalDocument")  ->  SheetMetalDocument
```

declared in the **`SolidEdgePart`** typelib (not a sheet-metal-specific library — looking
for it under "SolidEdgeSheetMetal" finds nothing). A new document has
`ModelingMode == 1` (synchronous), `Models.Count == 0`, `RefPlanes.Count == 3`.

📘 Entry points read from the typelib, **not tested** (except `FlatPatternModels`, used on 2026-11-12, see the `solid-edge-draft` skill): `Models` (24681),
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
