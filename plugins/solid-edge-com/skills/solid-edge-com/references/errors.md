# COM errors → cause → fix (Solid Edge)

Check this table before debugging any HRESULT coming out of Solid Edge. Every row
was observed in the field, not deduced from documentation.

| Symptom | Cause | Fix |
|---|---|---|
| `RuntimeBinder: '...' não contém definição para 'ToList'` | LINQ on a `dynamic` COM result | Assign to a typed variable first, then LINQ; cast `(object)` to force static binding |
| `CS8183: cannot infer type of implicit discard` on `Method(dynObj, …, out _)` | With **dynamic** args the call is late-bound, so the compiler can't type the `out _` discard | Use an explicitly-typed throwaway: `SomeType ignore; Method(dynObj, …, out ignore);` — dynamic dispatch supports `out`, just not the implicit `_` discard |
| `RuntimeBinder: 'System.__ComObject' does not contain a definition for 'X'` — HRESULT **`0x80131500`** | **First check whether the member actually exists**, because this is also what a wrong NAME produces. Measured 2026-10-17: three such failures in one session, all three a wrong name (`HoleData.Diameter` → `HoleDiameter`; `FaceStyle.Name` → `StyleName`; `IgnoreSavedDefaultValues` is a *parameter*, not a property). It is the late-binding equivalent of `DISP_E_MEMBERNOTFOUND` | `python scripts/apiq.py members <Type>` or dump the LIVE object's `ITypeInfo`. Do **not** conclude "SE can't do this" |
| …the same error on a member that **provably exists** | An older note here said `dynamic` cannot bind at all from OUTSIDE the SE process (probe exe/PowerShell), so even `doc.Name` fails. **That did NOT reproduce on .NET 10 / SE 2026:** an external console exe ran ~250 `dynamic` calls — `doc.Name`, `Models`, `Body`, `Faces[q]`, `Style`, `Properties`, `GetTransform` — with no binder problem. So treat it as situational (older runtime, or objects marshalled across an extra boundary), not as a rule | Prefer `dynamic`. Only fall back to `Type.InvokeMember` for a specific object that really refuses — and if you do, remember it needs `ParameterModifier` for every `[out]`/`[in,out]`, or those come back silently zeroed (`com-rules.md`) |
| `E_NOINTERFACE` from a boolean/attach with a construction surface as tool | `Model.BooleanFeatures.Add` is body-vs-body; `Model.Attach` wants the surface's `Body` | `Attach(1, new Body[] { surf.Faces[1].Item(1).Body }, true, 2)` — see `surfaces-and-booleans.md`, "What the live Model exposes" |
| `DISP_E_TYPEMISMATCH` on a `[out]`/`[in,out] SAFEARRAY(IDispatch)` (e.g. `Edge.GetFaces`, `ExtrudedCutout.GetProfiles`) | `object[]`/`null` placeholder = `SAFEARRAY(VARIANT)` | Placeholder typed to the element (`new SolidEdgeGeometry.Face[0]`, `new SolidEdgePart.Profile[0]`), by-ref via `ParameterModifier`. **Bit again 2026-09-21** because the code copied an older in-repo call that still used `object[0]` — grep this table before reusing a neighbour's marshal |
| Call throws `RPC_E_CALL_REJECTED` | SE busy | Register the OLE message filter |
| **Solid Edge closes by itself** (no exception, no log line after the call) inside `UserDefinedPatterns.AddByProfiles` | Native crash: profiles for the pattern each in their own `ProfileSet`, the SEED's profile left out of the array, and each `Hole2d` tied by `IncludeEdge` + `AddConcentric` (AutoEDM, 2026-11-09 10:22 — unsaved work lost) | Use the proved recipe: ONE `ProfileSet`, one profile per hole, seed = `Holes.AddFinite(prof_1)`, `AddByProfiles(N, all N profiles, seed)` — `holes-and-threads.md`, "Several holes in ONE Hole feature". Prove any untried pattern/feature API on a THROWAWAY part first (`app.Documents.Add`, close without saving) |
| `CO_E_OBJNOTCONNECTED` (0x800401FD) / `RPC_E_DISCONNECTED` on a reference plane right after you `Delete()` a feature built on it | Deleting the feature (e.g. a hole cut on the wrong side) kills every proxy to the plane it was sketched on — measured 2026-11-09 in an add-in and in an out-of-process probe | Do not reuse the plane after a delete: re-create it (and re-find a face it was parallel to — face proxies die too). In a throwaway probe, don't delete at all: leave the failed feature and make a new plane per attempt |
| Every feature fails on a part created with `Documents.Add` + `ModelingMode = 2` before anything was modeled (even a 1-hole control; `Body` reads `E_FAIL`) | The part was made ordered before its first feature (same root as the `Body` `E_FAIL` note in `api-signatures.md`) | Create the base solid in SYNCHRONOUS (`ModelingMode = 1`), THEN set `ModelingMode = 2` and `app.DoIdle()` — the AutoEDM probes' recipe |
| A finite cut that is RIGHT is rejected by your removed-volume check, then deleting it gives `RPC_E_DISCONNECTED` | The new hole is COAXIAL with one already cut (a head counterbore over a through hole): only the ring comes out, so expected `n·π·D²/4·h` is too big. Deleting the "failed" cut then disconnects the document proxy (as in the `solid-edge-mold` skill, `annular-grooves.md`) | Subtract the coaxial overlap (`n·π·min(D,d)²/4·overlap band`) from the expectation — and from any union-volume check of the part (measured 2026-10-23, AutoEDM porta-molde) |
| Revision Manager: `Method 'System.__ComObject.Count' not found` on every file | `IDocAuto.LinkedDocuments` called as a METHOD (or with link type 1) | It is a parameterized PROPERTY: `InvokeMember("LinkedDocuments", GetProperty, …, @(0))` — see `api-signatures.md` |
| `RuntimeBinder: A melhor correspondência de método sobrecarregado 'List<Tuple<object,bool>>.Add(...)' tem alguns argumentos inválidos` | `Tuple.Create(doc, flag)` with `doc` **dynamic** builds the tuple at run time with the runtime type (`Tuple<__ComObject,bool>`), which is not a `Tuple<object,bool>`. In AutoEDM it made a just-opened document miss the cleanup list and stay open in a window (2026-10-23) | Cast first: `Tuple.Create((object)doc, flag)`; the general rule — type a `dynamic` result before it meets generics or LINQ |
| `RPC_E_CONNECTION_TERMINATED` (0x80010006) from `Variables.Add`, then from every later call on that `Variables` | The formula was a typed cross-file link (`C:\…\Master.par!Var`, quoted or not) or a text literal (`"\"A\""`). SE survives; that collection object is dead (measured 2026-10-23) | Do not type link formulas. Write each document's variables yourself; keep text in file properties. `references/variables.md` |
| A COM call never returns; SE shows "Não é possível salvar o arquivo. Talvez você não tenha acesso de gravação…" | `Save()` on an `Occurrence.OccurrenceDocument` — it is `ReadOnly`, and the error is a MODAL box that blocks the call (forever on a locked session) | Set `Application.DisplayAlerts = false` around automation. Save the edited part through `AssemblyDocument.Save()` or through `Documents.Open(path)` (returns the same object, editable) |
| `AssemblyDocument.Close(false)` never returns; SE shows "Salvar Configuração" | The assembly's display changed (parts shown or hidden, view), and SE asks whether to save it as the default display configuration. `SaveChanges = false` does not answer that (SE 2026 226.00.11.04, 2026-12-26, copy of a mold assembly) | `Application.DisplayAlerts = false` before the `Close`, then put the old value back: the box did not show up again |
| A pipe thread (NPT, NPSM, R) comes out as another size, status OK | `AddEx` without `ThreadDescription` stores the first row of the sub-type | Pass `ThreadDescription` = the trimmed `Size` → `holes-and-threads.md` (SE 2026, 2026-12-30) |
| An NPT or R hole shows no thread, status OK | `ThreadTaperAngle` stayed 0 after `AddEx`: the hole is a cylinder | Write the half angle, `atan(1/32)` rad, before `Holes.Add…` (SE 2026, 2026-12-30) |
| A hole made with `AddFromTo` has a flat bottom though `BottomAngle` = 118 | `AddFromTo` ignores the drill point | `AddFiniteEx`, or a second finite hole at the tip → `holes-and-threads.md` (SE 2026, 2026-12-29) |
| `RefPlanes.AddNormalToCurve` → `E_FAIL` on a 3D-sketch line after an `Undo`, though the edge still reads | The document was not recomputed (cause inferred from the cure) | `PartDocument.Recompute()`, re-read the edge, ask again; `Model.Recompute()` is not enough (SE 2026, 2026-12-30) |
| A hole or cut is born `igFeatureFailed` in a part with two bodies | The picked body is not the active one | `Model.ActivateBody()` first → `api-signatures.md` (SE 2026, 2026-12-29) |
| `Application.ActiveDocument` → `E_FAIL` on the call right after a `Close`, with another document still open | Probably the next document is not active yet when `Close` returns: later calls read it (cause inferred; SE 2026 226.00.11.04, 2026-12-26) | `Activate()` the document you want, or retry; do not read it as "nothing open" |
| `CLIPBRD_E_CANT_OPEN` (0x800401D0) from `Variables.CopyToClipboard` | Out-of-process caller while the Windows session was locked — the caller could not open the clipboard either (2026-10-23) | Untested in-process; do not depend on the clipboard "paste link" route |
| `InvalidCastException` from `Profiles.Add(face)` in an ordered part | The face came from `Body.Faces[igQueryPlane]`; this context wants a plane | `RefPlanes.AddParallelByDistance(RefPlanes.Item(1), d, side, …)` and link its distance to a variable |
| `out`/`ref` params come back as **plausible zeros** (e.g. `Face.GetRange`, `Occurrence.GetTransform`) | **`Type.InvokeMember` without a `ParameterModifier`.** Measured 2026-10-17 on both an `[in,out] SAFEARRAY` and `[out] double*`: the call *succeeds* and writes nothing back. `dynamic` + `ref`/`out` does NOT have this problem | Switch to `dynamic` with `ref`/`out` (no modifier needed), or keep `InvokeMember` and mark every by-ref position in a `ParameterModifier`. For `[in,out]`, the array must also arrive **allocated** — `ref null` gives `E_INVALIDARG` |
| Method call fails with wrong arg count | Guessed arity | Read `cParams` from the dump; SE methods often have many optional trailing params |
| Retrying a feature `Add` with different args leaves a trail of red/failed features in PathFinder | SE does not roll back a failed feature: the `Add` returns an object whose `.Status` is `igFeatureFailed`, and it STAYS in the tree | Between attempts, `Delete()` any returned feature whose `.Status` is failed. A retry loop that only checks the return value for null quietly accumulates junk the user then has to clean up by hand |
| `System.Text.Json` throws a `TypeInitializationException` inside the add-in (works fine in a console build of the same code) | net472 hosted in-process by Solid Edge: the assembly-binding context is SE’s, and the `System.Runtime.CompilerServices.Unsafe` / `System.Text.Encodings.Web` redirects the package needs are not in SE’s config | Do not put add-in configuration or data tables in JSON. Use a plain `;`-separated text file — which is also what the user can paste from a supplier spreadsheet, and the same shape SE itself uses for `HOLES.TXT` |
| A collection `Add` **succeeds** but the object comes back with values you never passed (wrong enum member, phantom counterbore, wrong Ø) | Two silent traps, often together: (a) a `FeaturePropertyConstants` value that is legal for a *different* property was passed for this one — SE does not error, it substitutes; (b) SE merged the user’s **saved dialog defaults** into your object | **Read every property back** right after the `Add` and assert the ones that matter (for a tapped hole: `TreatmentType == igTappedHole`); pass **`IgnoreSavedDefaultValues = true`** (last param of `HoleDataCollection.Add`, param 25 of `AddEx`); and where geometry results, **measure it** (`Body.Faces[igQueryCylinder]` + `Face.GetRange`) rather than trusting `Status = igFeatureOK`. A HoleData can also change LATER: a thread made with the 21-param `Add` reads `M8` and turns into `Tr 12 x 2` (Ø10) inside `Holes.AddSync` → `holes-and-threads.md`, last section |
| A `[in] BSTR` argument is rejected, or silently resolves to the wrong catalogue row | The magic strings come from **data files in the SE install**, not from the typelib | Read them off disk: `Preferences\HOLES.TXT`, `Preferences\Holes\<Standard>.xlsx`, `Preferences\Materials\`, `SE-LimitsAndFitsTable*.txt`. Their locations are also `Application.GetGlobalParameter` values, so a customized path is discoverable. See the DATA-tables section of `discovery.md` |
| `cParams=0` on what looks like a method (e.g. `CopySurfaces`) | It is a collection PROPERTY on `PartDocument.Constructions`, not a method (`surfaces-and-booleans.md`) | Call `.Add(...)` on the returned collection; read its signature with `python scripts/apiq.py sig CopySurfaces.Add` |
| `E_INVALIDARG` **`0x80070057`** with "Could not convert argument N for call to X" | `object[]` passed where the typelib wants `SAFEARRAY(IDispatch)*`. **The C# binder fails before the call leaves your process** — so the HRESULT is `E_INVALIDARG`, *not* `DISP_E_TYPEMISMATCH`, and grepping a log for the latter finds nothing | Typed element array (`Array.CreateInstance(interopType, n)`). And remember: the call never reached SE, so this says **nothing** about whether SE can do the operation |
| `DISP_E_BADINDEX` **`0x8002000B`** from `Properties.Item("Title")` | **The property name is LOCALIZED.** On a pt-BR install it is `"Título"` | Enumerate `Item(i).Name` and match an alias list, or use the index. See `localization.md` |
| **`0x80040B50`** from `FaceStyles.Item("Blue")` (SE's own "not found") | Same cause — the style is `"Azul"`. The error names neither the language nor the collection | Match aliases, or pick the style by **colour** (`WireframeColorRed/Green/Blue`). See `localization.md` |
| Connect **hangs** with no error and no message-filter retry | `GetActiveObject` has been measured hanging ~28 s. A hang is **not** a rejection, so the OLE message filter is never consulted (0 retries recorded) | Give connect its own thread and timeout. The filter does not cover this. See `connecting.md` |
| Automation "works" but nothing happens in the user's Solid Edge | `Activator.CreateInstance(ProgID)` was used and **started a second, invisible instance** (`Visible == False`). Everything ran correctly — in a session nobody can see | Attach only via `GetActiveObject`; snapshot `Process.GetProcessesByName("Edge")` before/after and abort if a PID appeared. See `connecting.md` |
| An event handler is never called, with no error | A COM callback to an **STA** is a window message; a console `[STAThread]` with no message loop never dispatches it | Pump messages (`PeekMessage`/`TranslateMessage`/`DispatchMessage`). Free inside an add-in; your job in an external exe. See `properties-and-events.md` |
| `Application.GetGlobalParameter` reads or writes the **wrong** parameter, no error | `ApplicationGlobalConstants` exists in four typelibs with **two different numberings** (497 members in `framewrk`/`constant`, 24 in `DesMgr`/`RevMgr`; `seApplicationGlobalOfflineMode` = 25 vs 5) | Use the `framewrk.tlb`/`constant.tlb` numbering for `Application`. With early binding against the shipped interops the compiler catches it. See `com-rules.md` |
| An enum comparison never matches, or matches wrongly | There is **no single integer type**: `igCylinder` is **negative** as int32 (a `uint` conversion throws or never matches); `Convert.ToInt64` fits every value | Look the value up (`python scripts/apiq.py value <n>`) and pick the type to match |
| `View.SaveAsImage("x.png", w, h)` returns without error and **no file appears** | On SE 2023 (223.00.13.05) the `.png` extension is silently ignored; `.jpg` and `.bmp` write fine (measured 2026-11-10, 1280×800: jpg 73 KB, bmp 3 MB). SE 2026 writes `.png` | Save as `.jpg`, then check the file exists and is non-empty. `Window.View` is the object; a draft window has no `View` (`SheetWindow.SaveAsImage` instead) |
| A document reports `Dirty = true` though nothing was modelled | View changes count: `View.Fit()` alone sets it (SE 2023, assembly, 2026-11-10). Opening, capturing and selecting do not. `CheckInterference` and reading `SubOccurrence.Reference` set it too (SE 2026, 2026-12-27) | Do not treat `Dirty` as "has unsaved work"; if you must not dirty the user's file, do not call `Fit`/zoom on it |
| `MinimumDistance` says two parts have clearance, but one is inside the other | It measures to the **surface**; 0 also covers both contact and overlap | Confirm with `CheckInterference`. See `clearance-and-interference.md` |
| `MinimumDistance` → `E_FAIL` between two occurrences | One is a whole subassembly, an inactive part, or a part with several bodies | Use `SubOccurrence.Reference` for the inner parts; report the rest as not measured |
| Distances to a part inside a subassembly are impossible, no error | `SubOccurrence.ThisAsOccurrence` answers in the subassembly's own position | Pass `SubOccurrence.Reference` |
| `CheckInterference` confirms interference, but `NumInterferences` is `null` | The argument arrived as `null` | Pass `0`: it must arrive holding an integer |
| `Close(false)` on an assembly never returns | Modal question "Save Configuration", after a part was edited in context | Have the user answer it. See `view-capture.md` |
| `TYPE_E_CANTLOADLIBRARY` **`0x80029C4A`** from `LoadTypeLibEx` | A typelib with an unresolvable dependency. Observed on `FEAAnalysisAdaptor.tlb` (the near-identically-named `FEAnalysisAdaptor.tlb` loads fine) | Skip it and record the failure; 32 of 33 loose `.tlb` load |
| `MK_E_UNAVAILABLE` **`0x800401E3`** from `GetActiveObject` | Nothing in the ROT — **SE is not open**. Not an error | Treat as "not running"; do not fall back to `CreateInstance` (see above) |
| A `Faces` (or similar) member returns nothing / `.Count` throws | It's **indexed by a topology query-type enum**, not a bare collection — true for `Body.Faces` AND `Feature.Faces` | Access `X.Faces[1]` (`igQueryAll`), then `.Count`/`.Item(k)`; if unsure, try `[1]` then the bare property |
| Enum constant is wrong across versions | Enum values are version-specific | Read the value from the dump (e.g. face query type / `igQueryAll`), don't hardcode from another version |
| `DISP_E_TYPEMISMATCH` (through `Type.InvokeMember`; with `dynamic` it is the `E_INVALIDARG` row above) passing an **array of COM objects** (`Face[]`, `Profile[]`) | `object[]` marshals as `SAFEARRAY(VARIANT)`; the method wants `SAFEARRAY(IDispatch)` | Build a **typed interop array** (`SolidEdgeGeometry.Face[]`, `SolidEdgePart.Profile[]`) — reference `Interop.SolidEdge` just for the array; keep the rest late-bound |
| `E_FAIL (0x80004005)` on an inter-part / in-context modeling call | You are NOT actually in in-place edit (see the in-place fact in `api-signatures.md`) — but for an inter-part COPY (`CopySurfaces.Add` fed another part's faces) being in place does not help either (measured 2026-11-30) | Confirm `AssemblyDocument.ModelingInAssembly`; if false, enter it or use a workaround that needs no in-place edit. For inter-part copy, don't retry: use the file route (`CopyConstructions.Add`, `surfaces-and-booleans.md`) or the positioned-part workaround (`modeling-recipes.md`) |
| `DISP_E_TYPEMISMATCH (0x80020005)` passing a bare C# `null` for an **IDispatch-typed (not VARIANT) parameter** through `Type.InvokeMember`'s `object[]` args (e.g. `FaceOffsets.AddEx`'s `ToReferenceEntity`/`ToKeyPoint`) | A raw `null` element in that `object[]` marshals to `VT_EMPTY`, not `VT_DISPATCH` with a null pointer — the callee's typed `IDispatch*` param rejects `VT_EMPTY` as the wrong VARTYPE. This is invisible from the signature dump (it just says `ToReferenceEntity: IDispatch`, no hint about `null` handling) | Wrap it: `new System.Runtime.InteropServices.DispatchWrapper(null)` instead of `null` — forces `VT_DISPATCH` with a null pointer, which the param actually expects for "no reference chosen" |
| `E_NOINTERFACE (0x80004002)` reading a **Model/Document sub-collection via dynamic property access** (`blockModel.SomeNewishCollection`) even though a live SPY/`ProbeSub` dump proves the collection genuinely exists on the object | `dynamic` member access on a COM object whose CLSID/IID is ALSO known to the referenced static PIA (`Interop.SolidEdge`) can resolve through that PIA's (older/narrower) interface definition instead of falling back to pure late-bound IDispatch — if the PIA's version of the interface predates that property, the QueryInterface-style resolution fails even though the live object's real IDispatch has it | Fetch the property via `Type.InvokeMember(name, BindingFlags.GetProperty, null, owner, null)` on the raw `object`, not `owner.PropertyName` — this is the SAME code path `ComDiagnostics`/`ProbeSub` use for its dumps, which is exactly why the SPY sees members that a dynamic access on the same object can't reach |
| `DISP_E_PARAMNOTOPTIONAL (0x8002000F)` calling a method found only via live SPY (not in the static PIA) with `Type.Missing` for a trailing arg that "looked optional" | The signature dump is authoritative about `[opt]` — a parameter with NO `[opt]` marker in the dump (e.g. `Model.Attach`'s `fpcSide: FeaturePropertyConstants`, unlike `Model.BooleanFeatures.Add`'s `[opt]PlaneSide`) is REQUIRED even if semantically it feels like it should default to something | Re-check the dumped signature text specifically for `[opt]` on that exact param before assuming `Type.Missing` is safe; if absent, supply a real value (try the small known enum set for that param family, e.g. `igRight=2`/`igLeft=1` for a "which side" `FeaturePropertyConstants`) |
| A feature `Add` **returns without throwing** but the geometry is wrong/absent | SE does **not** raise a COM error for a failed feature — it sets `.Status` | After every `Add`, check `feature.Status == igFeatureOK (1216476310 / 0x4881F496)`; `igFeatureFailed = 1216476311`. Compare as **int64** (`Convert.ToInt64`). try/catch alone misses these |
| `OffsetSurfaces.Add` or `LoftedSurfaces.Add` returns `igFeatureOK` in a SYNCHRONOUS part, `feature.Faces` shows the face, and nothing can use it: `Constructions.Item(i).Body` → `E_FAIL` | The surface has no readable body in that environment (SE 2026, 2026-12-26). In ordered both work | Check `Constructions.Item(Count).Body` after a surface `Add`; `Delete` the feature if it fails (`surfaces-and-booleans.md`) |
| `BlueSurfs.Add` with 3 or more sections → `igFeatureFailed`, while each pair of the same sections works | A middle section is a sketch curve; only the first and the last may be (SE 2026, 2026-12-26) | Turn the middle sketch into an edge with `DerivedCurves.Add` (`surfaces-and-booleans.md`) |
| A tangent or curvature-continuous BlueSurf is `igFeatureOK` and is not tangent | The section edge is shared by two faces, so that end is left free | Use the edge of a `CopySurfaces` copy of the one face it must follow (`surfaces-and-booleans.md`) |
| `StitchSurfaces.Add` is `igFeatureOK` and the body is open, or `Body.Volume` gives an absurd number | OK does not mean closed, and the volume of an open body is garbage (SE 2026, 2026-12-27) | Read `Body.IsSolid` first; compare the number of faces too, `Heal` adds some (`surfaces-and-booleans.md`) |
| `Face.GetParamAtPoint` returns a point off the face, or `E_FAIL` with several points | A guess array filled with zeros (SE 2026, 2026-12-27) | Pass an empty guess array and confirm with `GetPointAtParam` (`surfaces-and-booleans.md`) |
| `E_INVALID_MODELING_MODE` / `CO_E_NOT_SUPPORTED (0x80004021)` | Called a method for the wrong modeling mode (ordered method on a sync part, etc.) | Branch on `PartDocument.ModelingMode` (sync=1/ordered=2); use the matching `AddSync*` vs `AddFinite*` |
| `0x80010114` ("object does not exist") on the call **right after a feature `Add`** (`AddSync`/`AddFinite`/extrude) — even when that Add **succeeded** | After a feature Add the model **regenerates** and the part proxy / child collections (`Models`, `HoleDataCollection`, `Holes`) briefly disconnect; the next COM call on a cached ref fails and can cascade past your per-item catch. (An `E_FAIL` mid-op poisons the proxy the same way — it's not only failures.) | Create dependent objects (e.g. all `HoleData`) **before** the first Add; **re-fetch collection refs fresh** after each Add (don't cache `model.Holes` across Adds); **retry once on `0x80010114`** after a short sleep. **The stale call is often a *benign* op that STARTS the next feature** — e.g. `ProfileSets.Add()` for the next hole — so wrap **that first call inside the try + retry too**, not just the feature `Add`, and make each item independent (one stale failure shouldn't abort its siblings). (Log 58: the M6 hole succeeded, then the Ø4's `ProfileSets.Add()` sat *outside* the retry, threw `0x80010114`, and killed both dowels.) Isolate risky/experimental features (threads) in a throwaway part and make secondary steps non-throwing so a failure can't take down the deliverable |
| `RPC_E_DISCONNECTED (0x80010108)` — "object was disconnected from its clients" — on the call **after** `Holes.AddSync` (even when the hole succeeded) | Worse than the stale `0x80010114`: `Holes.AddSync`'s regen **permanently disconnects the part document proxy** — retry can't reconnect a dead object, and `Application.DelayCompute=true` around the holes does **not** prevent it. (Protrusions via `AddFiniteExtrudedProtrusion` do NOT disconnect — only `Holes.AddSync`.) Since every RCW to the same document dies together, this also kills a `partDoc` you cached elsewhere (e.g. a dialog field) | **The `Application` object never disconnects — re-acquire the document fresh from `app.ActiveDocument` for EACH hole** (and each subsequent operation), rebuilding its plane/HoleData/profile from that fresh doc. Route the add-in's `Application` (not a cached doc) into any long-lived UI, and re-fetch `ActiveDocument` per action. Cleanup after a disconnect can't use dead handles either — snapshot collection **counts** (`Models.Count`, `Constructions.CopySurfaces.Count`) before building, then delete everything **beyond the baseline** via a freshly re-acquired doc. (Alternative if AddSync stays hostile: cut the hole as a `Subtracts` of a cylinder protrusion, which doesn't disconnect.) |
| `RPC_E_DISCONNECTED (0x80010108)` raised **inside the `dynamic` binder** (`WeakReference.Create` / `BindingRestrictions.InstanceRestriction`), with no COM call of yours on the stack | One of the **arguments** of the dynamic call is a dead COM proxy — the binder builds a restriction over every dynamic argument, not just the receiver, so the throw names none of them. Seen after a `RefPlanes.AddParallelByDistance` plane was probed with a throwaway `ProfileSets.Add()` sketch that was then deleted: SE removed the brand-new plane along with its only consumer, and the next `Profiles.Add(plane)` died. Same cascade applies to a sketch consumed by a feature — deleting it afterwards deletes the feature | **Never delete the only thing referencing a freshly created plane/sketch.** Make the sketch that *verifies* the plane be the same one that *draws* on it, and skip the cleanup `Delete()` on any profile a feature has already consumed. To narrow a binder-level disconnect, type the locals (`AxisSketch s = …` instead of `var`) so the calls bind statically and the failing member is named |
| `'System.ValueTuple<…>' does not contain a definition for 'created'` at **runtime** (compiles fine) | A method that returns a **named** `ValueTuple` was called with a `dynamic` argument → the whole call is late-bound, so its result is `dynamic` and the tuple **element names don't exist at runtime** (only `Item1/Item2/Item3` do) | Don't return a named tuple from a method you call with a `dynamic` arg. Return a **concrete class**, or take a typed result object / `out` params and populate it — member access then binds to real runtime members even under dynamic dispatch |

**Isolate proxy-poisoning / experimental ops from the working deliverable.** A single feature that
fails mid-op (a tapped `HoleData`, an `AddThickenFeature` that doesn't apply) can **poison the
document proxy** so that *every subsequent* `Holes.AddSync` returns `E_FAIL` — i.e. an experiment
can silently break a step that already worked (fixation holes). Put risky/unproven surface ops
behind a **separate command** (its own ribbon button) that runs only that op, so the proven flow
(block + band + holes) never shares a document mutation with the experiment. Iterate the hard part
in isolation.

## `Documents.Open` returns NULL after a `File.Copy` of an already-open document

**Symptom.** Copy a `.par` with `File.Copy`, `Documents.Open` it, and the next member access
dies with the RuntimeBinder's *"cannot perform runtime binding on a null reference"* — a null
receiver, not a COM error. The same expression works on the original document one line earlier,
so the API is not the problem. The tell is **timing**: the failure lands ~250 ms after the copy,
far too fast for SE to have opened a part at all.

**Cause.** A byte copy carries the original's **internal document ID**. If the original is open
(e.g. loaded as a component of the active assembly), SE sees an ID it already holds and hands
back **null without throwing**.

**Fix.** Let SE write the copy: `PartDocument.SaveCopyAs(path)` gives the new file its own
identity. Do **not** use `SaveAs` — that renames the document *inside the user's assembly*.
`SaveCopyAs` leaves the source exactly where it is.

**Two defenses worth keeping anyway**, since `Documents.Open` is declared returning `IDispatch`
and may legitimately return null:

- Call `Application.DoIdle()` after opening. SE finishes assembling a document on its idle
  cycle; called from inside an add-in command, which holds the UI thread, that cycle never comes
  and the tree can read back empty.
- If the return is null, scan `Application.Documents` for the path — the document is often open
  even when the call returned nothing.

**And never chain the probe.** `doc.Models.Item(1).FaceOffsets` on one line always reports the
same "null reference" no matter which link is null. Split it, and name the link in the log —
that single change is the difference between one test round and three.

**Build warning `NU1701` on `Interop.SolidEdge` in net8 projects.** The package declares only
.NET Framework targets, but it is COM interface metadata and works unchanged on
`net8.0-windows` (tests, MCP server). Silence it on the reference itself —
`<PackageReference Include="Interop.SolidEdge" Version="219.0.0" NoWarn="NU1701" />` — which also
covers projects that get it transitively; do not blanket-suppress NU1701 project-wide.

**A protrusion that adds no new material fails** (`igFeatureFailed`, empty description) — re-adding
a region already inside the body is a failure, not a no-op. Do not read "failed" as "wrong side".

**A fill whose arc ends TANGENT to existing faces is refused** (SE 226, 2026-10-12): the segment
between an R20 arc and its chord, with the arc tangent to the top face and to a 45° ramp at its
ends — 10 of 16 identical walls refused, `Status` = igFeatureFailed, no description. A rectangle
at the same spot went in; nudging the arc 0.002 mm outward, trimming only the arc (vertex still at
the tangent point) and pushing the sketch 0.05 mm back all still failed. What works: **move the
vertex off the tangent point** — chamfer each arc–line corner by 0.05 mm (the triangle lost is
negligible and always on the safe side). Do it as a retry after a failure, not always.

**A cut whose extent ends exactly on a coplanar wall face can be refused**; the same cut extended
0.01 mm past both faces goes in. Again: a retry variant, because overshooting into material notches it.

**`Profile.End` = −103 for a closed profile that looks fine**: a zero-length line (a computed
vertex coinciding with an arc end). Drop vertices within 0.1 µm of the previous one before drawing.

**First band protrusion accepted, no body created**: `AddFiniteExtrudedProtrusion` returns the
MODEL, and when the profile is accepted (`End` = 0) but no solid results, `Models.Count` stays 0 —
check it before `Models.Item(1)`, or the next line throws an unrelated "index" error.

## NEVER `SaveCopyAs` + `Documents.Open` a part that is being edited in-context ⚠️ destructive (SE 2023, 2026-10-19)

A probe called `SaveCopyAs(copy.par)` on an electrode part that was in in-place edit inside its
assembly, opened the copy with `Documents.Open`, then closed it with `Close(false)`. The copy had
no geometry (`Models.Count = 0`, the stitch feature with `Faces` → `E_FAIL`). Right after that,
the ORIGINAL in-memory part had lost its body too. Its features were still listed, but
`Models.Count` was 0, and the unsaved work (block, patches, stitch) was gone from memory. No
write call was made on the original.

Rule: never copy, open or close documents while the user has a part in in-place edit.
Experiment only on throwaway documents you created yourself. When you need to test a fix on the
user's real geometry, ask first, and do it on the document itself, with their consent.

## `Documents.Open` of a part DESIGNED IN CONTEXT blocks on a modal question (SE 2023, 2026-11-13)

Opening `Part1.par` alone (an external script, `Documents.Open`) raised a modal box titled "Solid Edge
2023": *"O componente solicitado em Part1 foi projetado no contexto da montagem em MACHINE. Deseja abrir
esta montagem?"* [Sim] [Não]. The COM call does not return until someone answers — a batch looks hung and the
main-window capture shows nothing (the box is a separate top-level window of `Edge.exe`). Find it with
`EnumWindows` on the SE process and read its child `Static`; answering **Não** (`BM_CLICK` on the "&Não"
button) opens only the part and nothing was modified. A watcher that clicks "Não" only on boxes containing
"projetado no contexto" kept the batch going. Not yet tried: `Application.DisplayAlerts = false` around the
`Open` (the AutoEDM bridge's `se_abrir_documento` turns alerts off; untested on this dialog). Remember
[the in-context rule above](#never-savecopyas--documentsopen-a-part-that-is-being-edited-in-context--destructive-se-2023-2026-10-19):
this was a part designed in context, not one in in-place edit.

## Ctrl+Z does nothing after a command; `UndoTransactionCount()` reads 0 (SE 2023, 2026-10-29)

**Cause:** the command deleted a sketch without calling `Profile.End` first (`ProfileSet.Delete()` of a probe
sketch, typically used to find where a new reference plane landed) — in ordered mode that empties the
document's undo stack, at once or at the next `RefPlanes.Add…`. Opening a second profile or profile set while
the first has not had its `End` does the same, in both modes (SE 2026, 2026-12-26). Wrapping the work in
`ISECommandEx.BeginUndoTransaction`/`ISECommandEx2.EndUndoTransaction` empties it too. No error is raised.
**Fix:** `End` each profile before opening the next and before deleting its sketch (SE 2026);
locate planes with `RefPlane.GetRootPoint`/`GetNormal` and open a sketch only on the plane
that passed; discard unused API planes with `Visible = false`; do not use undo transactions. Guard
with a before/after `UndoTransactionCount()` in a probe. → `api-signatures.md`, "Undo, preview…".

## In-context part: `Body.Faces` → `E_FAIL`, and "fixing" the false failure breaks the feature (SE 2023, 2026-10-23)

On a part in in-place edit inside its assembly (ordered mode), `Model.Body.Faces(igQueryAll)` threw
`E_FAIL` already BEFORE any write, on every call. The edges and faces the user picked could still be
read, and `ExtrudedCutouts.AddFiniteMulti` worked: `Status = igFeatureOK`, and the axial extent
measured on the feature's own faces matched. Code that judged success by "face count went up" saw
`-1 > -1` = false and treated a good cut as failed. Its failure cleanup then deleted the ordered
profile, which is the PARENT of the cut. The feature was left in the tree with "profile no longer
exists", and from then on the part answered `E_FAIL` almost everywhere (`Edge.GetFaces`,
`RefPlanes.AddNormalToCurve`, `GetRange`, `Geometry`), plus `RPC_E_DISCONNECTED` on temporary
planes. Those later errors are a cascade, not the cause. Read the log back to the first `-1` face
count.

Rules:
- Treat an unreadable `Body.Faces` as "unknown", not as "zero". Fall back to the feature's `Status`
  (and, where available, a measurement on the feature's faces).
- Never delete the sketch/profile of a feature that exists in the tree, even if your own check
  rejected it. Leave the feature for the user to delete (the ordered sketch goes with it).
- The cause of the `E_FAIL` is still unknown (multi-body? a body state specific to in-context
  editing?). Investigate only with the user's consent.