# Holes and threads

Fixation holes, hole groups, several holes in one feature, threaded holes and physical threads. Modeling references: `modeling-recipes.md` (basics, sync vs ordered, sketches, revolves, plate DXF), `holes-and-threads.md`, `body-booleans.md`; annular grooves are in the `solid-edge-mold` skill.

## Contents
- Holes: fixation holes, identical-hole groups, several holes in one feature
- Threaded holes and physical threads
- `HoleDataCollection.Add` + `AddSync`: the thread silently becomes "Tr 12 x 2"
- Pipe threads (NPT, NPSM, R, G): wrong size, and a tapered thread that does not show
- Drill point: `AddFromTo` ignores it; how to keep it on a hole that follows a sketch

## Holes: fixation holes, identical-hole groups, several holes in one feature

**Fixation holes (validated recipe).** Mark centers with **`Profile.Holes2d.Add(x,y)`** —
NOT `Circles2d` (a plain circle makes the hole feature create **zero holes, with no error**).
Then `HoleData = PartDocument.HoleDataCollection.Add(HoleType, DiameterMeters, …)` with
`HoleType = igRegularHole (33)`; and on a synchronous part
`Model.Holes.AddSync(1, Profile[] TYPED, ProfilePlaneSide, ExtentType, depthMeters, HoleData)`
with `ExtentType = igFinite (13)` for a **blind** hole (ordered part → `AddFinite(Profile,
side, depth, HoleData)`). Then, in synchronous only, delete the ProfileSet (in ordered it is the hole's own sketch: leave it). **One `Holes2d.Add` per profile** —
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
`--furosync sets --pino`, read back from both holes): `Add` param 7 `BottomAngle` (args[6]) = 118 (DEGREES) + param
14 `VBottomDimType` (args[13]) = 145 (`igVBottomDimToFlat`, depth measured to the shoulder), and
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
plate, 2026-11-09):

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
  process just closed, unsaved work lost; 2026-11-09 10:22). Never test this API on the
  user's model: use a throwaway part.
- `Hole.Faces(igQueryAll)` of a grouped feature can list only one hole's faces: verify a multi-hole
  feature by scanning the BODY (a cylinder of the relief Ø centred on each hole).
- **Deleting a hole can take its sketch plane with it** (SE 2023, 2026-12-10, ordered). The case: a
  `RefPlanes.AddParallelByDistance` plane made only for that hole's sketch. After `hole.Delete()` the plane
  proxy answers `RPC_E_DISCONNECTED`, so the "retry on the other side" sketch on the same plane fails.
  - Before reusing the plane, check that it still answers (read `Name`), and rebuild it if not.
  - Clean-up code should treat `RPC_E_DISCONNECTED` on `Delete` as "already gone", not as a plane left visible.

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
  are `[out]`: through `Type.InvokeMember` they need the by-ref `ParameterModifier` (without it: silent zeros); `dynamic` with `out` needs none (see the golden rules). The
  21-param `Add` has no chamfer params at all; there, `SetStartChamfer` is the only way.

**Units are MIXED inside `HoleData`** — lengths in meters as everywhere else, but
`BottomAngle`, `CountersinkAngle` and the chamfer angles are in **DEGREES** (the hand-made hole
read `BottomAngle = 118`, `CountersinkAngle = 90`). Only `ThreadTaperAngle` is radians
(`0.0436…` = 2.5°). Do not apply a blanket "SE angles are radians" rule to this object.

Two constructors, and `AddEx` is the one you want for a thread — in a synchronous part the 21-param
`Add` alone cuts the WRONG thread, see the last section (live dump; authored docs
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

**`SubType` is localized in the data file** (pt-BR, SE 2026: sheet `Rosqueado`, `Rosca Padrão`, `Rosca de Tubo
Reta`, `Rosca de Tubo Cônica`). `AddEx` took both `"Rosca Padrão"` and `"Standard Thread"` on that install and
cut the same M8 either way (2026-12-27).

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
     On SE 2026 it also fills `Standard`/`SubType`/`Size` (it picked `"ANSI Metric"`, not ISO) and
     **resets `BottomAngle` to 0**: write the drill point again after it (measured 2026-12-27).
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
     `ParameterModifier` when called through `InvokeMember` — without it you read back `0`, a false "no error" (`dynamic` + `out` needs none). A real run returned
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

## `HoleDataCollection.Add` + `AddSync`: the thread silently becomes "Tr 12 x 2"

Measured on SE 2026 (226.00.11.04, pt-BR), 2026-12-27, out of process, throwaway parts, Ø read from the body.

**Symptom.** `Add(33, 0.008, …, 118, 37, …, 0.006647, 13, 0.016, 145, …, 0.006466, "M8", true)` returns a HoleData that
reads `M8`. After `Holes.AddSync` the SAME HoleData reads `Tr 12 x 2` (nominal 12, minor 10, tap drill 12.1), the
hole is Ø10, `Status` is `igFeatureOK`, no error. `HoleDiameter` still says 8, so it does not give it away.

**Cause.** The 21-param `Add` has no `Standard`/`SubType`/`Size` parameters: they stay EMPTY, and `ThreadDescription`
is only a label. `AddSync` looks the thread up again from the database reference, finds none and lands on another row.
`Add` itself is innocent, and so are the size and the tables: M6, M8 and M20 all became the same `Tr 12 x 2`.

| HoleData (all start from the `Add` above, unless `AddEx`) | Hole | After it | Ø cut |
|---|---|---|---|
| nothing else | `AddSync` | Tr 12 x 2 | **10** |
| `IgnoreSavedDefaultValues = false` | `AddSync` | Tr 12 x 2 | **10** |
| + `ThreadNominalDiameter`, with or without `ThreadTapDrillDiameter` | `AddSync` | Tr 12 x 2 | **10** |
| + `Size` only | `AddSync` | Tr 12 x 2 | **10** |
| + `Standard` + `Size`, with or without `SubType`, put by hand | `AddSync` | `E_FAIL` | no hole |
| + `ThreadDataByDescription = "M8"` | `AddSync` | M8 | 6.647, **flat bottom** |
| + `ThreadDataByDescription`, then `BottomAngle = 118` | `AddSync` | M8 | 6.647, drill point |
| `AddEx(33, "ISO Metric", "Standard Thread", "M8", …, 37, …, true, 0)` | `AddSync` | M8 | **6.8**, drill point |
| nothing else | `AddFinite` (ordered) | M8 | 6.647, drill point |

**What to do.** Use `AddEx` with `Standard`/`SubType`/`Size`; `ThreadDiameterOption = 0` cuts the tap drill (6.8 for M8), while
the other routes default to 1, the internal minor (6.647). With `Add`, write `ThreadDataByDescription` and only then
`BottomAngle`, before `AddSync`. A hole already cut wrong is repaired in place by writing `ThreadDataByDescription` on its
HoleData (Ø10 → 6.647, drill point kept; measured 2026-12-26).

**Check AFTER the hole, not after the `Add`:** re-read `ThreadDescription` and measure the cylinder.

Not explained: why that row. It is the only metric row with internal minor exactly 10, which suggests a built-in 10 mm
default. A Ø10 HoleData created earlier in the same document was the first suspect and is **ruled out**: it happens on
the first HoleData of a new part. Also open: why the three fields put by hand fail where `ThreadDataByDescription`,
which fills the same three, works. Not measured on SE 2023. The ordered row was measured in a part
switched from synchronous to ordered, not in one that was always ordered.

## Pipe threads (NPT, NPSM, R, G): wrong size, and a tapered thread that does not show

Measured on SE 2026 (226.00.11.04, pt-BR), 2026-12-30, ordered parts; results read from the hole and seen on screen.

**Wrong size, status OK.** `AddEx` with the right `Standard`/`SubType`/`Size` and **no `ThreadDescription`** drills the right tap drill but
stores the thread of the FIRST row of that sub-type: asked for 1/4-18 NPT, it stored `1/16-27 NPT` (nominal 7.94 instead of 13.716).
It hits every NPT, NPSM and R except the first of each. `ThreadSetting` and `HoleDiameter` are not the cause (changed one at a time).

- **Pass `ThreadDescription` = the `Size` text, trimmed.** Checked on the pipe threads of every standard in the install: NPT, NPSM and R come
  out right, and G goes from the table's outside diameter (13.5) to the nominal (13.157). The raw text, with its spaces, raises an error.
- `HoleData.ThreadDataByDescription` after the `AddEx` fixes NPT, but resets `BottomAngle` to 0 and gets R wrong.
- In the workbook NPT and NPSM have no "Nominal Diameter"; the real one is in the pipe outside diameter column.

**A tapered thread that is not drawn.** `AddEx` with a tapered `SubType` leaves `ThreadTaperAngle = 0`: the hole is a cylinder, status OK, and SE
does not draw the thread. Straight ones (G) show.

- **Write `HoleData.ThreadTaperAngle` (HALF angle, radians) after the `AddEx` and before the `Holes.Add…`.** The face becomes a cone and the
  thread shows (NPT and R). `AddEx`'s `Taper` parameter does not do it: the angle stays 0.
- Value: the 1:16 taper of the standard is `atan(1/32)` = 1.79°. The Hole dialog wrote 1.47° (0.02565634 rad) on a hole edited by hand. The
  workbook does not carry the angle. Not tested: whether editing the hole in the dialog changes 1.79° back.
- With a tapered thread, "the hole has a conical face" no longer proves a drill point: check the half angle (`Geometry.HalfAngle` = 59°).

## Drill point: `AddFromTo` ignores it; how to keep it on a hole that follows a sketch

Measured on SE 2026 (226.00.11.04), 2026-12-29 and 30, ordered.

- **`Holes.AddFromTo` / `AddFromToEx` always cut a flat bottom.** `BottomAngle` and `VBottomDimType` (145 or 146) are ignored, status OK, and
  changing the `HoleData` afterwards does nothing. `AddFinite` / `AddFiniteEx` obey (Ø8 × 30: 1548.2 mm³ = cylinder 1508.0 + cone 40.3).
- **Point on a plane-to-plane hole:** a second, finite hole on the plane normal to the line at its far tip. Depth 0 → `E_FAIL`; 0.01 mm works.
  It follows `Line3D.Length` (straight line, inclined line, crossing).
- **One finite hole with its depth linked to the line** (`Sketch3D.Dimensions.AddLength(line)` + `Variables.Edit("Hole_1_FiniteDepth",
  "V361+4")`) works only when the mouth is at the line's tip. With the mouth prolonged to a face the depth also depends on the tip-to-face
  distance: shortening the line or widening the plate pulled the bottom out of the crossing, status OK. In the formula, `V361+4` is accepted;
  `V361 + 4 mm` gave `RPC_E_CONNECTION_TERMINATED`.
