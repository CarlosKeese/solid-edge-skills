---
name: solid-edge-com
description: >
  Automate Siemens Solid Edge (2023/2026) through COM from C#/.NET, with the API checked against the
  machine's own type libraries and a live session instead of signatures guessed from memory. The core of
  the solid-edge-skills family: load it for ANY Solid Edge automation, alone or before a domain skill
  (solid-edge-draft, solid-edge-addin, solid-edge-mold, solid-edge-mesh, solid-edge-motion). Covers parts and
  features (sketches, extrudes, holes and threads, surfaces, booleans), assemblies and relations that really
  govern, in-context edits, variables, file properties, events; and COM failures: RPC_E_CALL_REJECTED, RPC_E_DISCONNECTED,
  DISP_E_TYPEMISMATCH, E_INVALIDARG, E_NOINTERFACE, RuntimeBinder errors, out-parameter marshaling, hangs on
  connect, calls that hit the wrong instance. Trigger whenever Solid Edge, SolidEdgeFramework/Part/Geometry/
  Assembly/Draft or Edge.exe come up, even if the request looks like a plain C# question.
---

# Solid Edge COM automation

**The one rule this skill exists to enforce: never guess a signature from memory.**
A wrong guess costs a round-trip through a licensed Solid Edge, and the failure modes are
often *silent wrong results* rather than exceptions. Introspect first, then call.

## What is actually on the machine

The `SESDK.chm` is usually absent. The Siemens SDK reference is **public online, no login**
(checked 2026-11-28, SE 2023 SDK), but the portal page is a JavaScript shell: the topics live in
frames under `docs.sw.siemens.com/documentation/external/PL20211001099989437/en-US/api/`, one
page per member, named `<Library>~<Object>~<Member>.html` (e.g.
`SolidEdgePart~HoleData~BottomAngle.html`, `SolidEdgeConstants~FeatureStatusConstants.html`;
the table of contents is `webtoc.html`, ~45 000 entries). It gives VB signatures, parameter
descriptions and enum values — a third source after the typelib dump and the live object, and
the loser when they disagree. It does **not** document units per property, `[in]`/`[out]`
direction, or any of the marshaling traps below. Either way the API is far from
undiscoverable — the opposite:

- **Type libraries are installed.** 33 `.tlb` in the SE `Program` folder, plus **11 more
  embedded** in `.dll`/`.exe`/`.ocx`/`.dcx` (so a `*.tlb`-only sweep misses `PropAuto.dll`,
  `SEScreenCapture.dll`, `autosketch.dll`, `basic.dcx`, and `SECatiaV5Trans.exe`, which has
  no `.tlb` at all). Readable with `LoadTypeLibEx` + `REGKIND_NONE` — no license, no
  running SE, nothing registered.
- **Managed interop assemblies ship WITH the install.** 13 × `interop.SolidEdge*Lib.dll`
  in `Program`, versioned to the exact build (e.g. `226.0.0.106`). You do **not** need
  `tlbimp` (often absent) and you should **not** use the community NuGet `Interop.SolidEdge`,
  which lags the installed build by years.
- **Early binding therefore works**, including on **.NET 10** — see
  `references/inventory-and-binding.md`. Late binding with `dynamic` remains the default
  for portability, but "I can't reference the types" is no longer true.

Measured on two pt-BR installs: most live recipes on **SE 2023 (Application.Version 223.00.13.05)**,
the bundled typelib index and a part of the facts on **SE 2026 (build 226.00.08.004 x64)**. Sections
carry the version and date they were measured on; where a fact is version-specific it says so.

## Golden rules

Each line is a failure that has actually happened. Follow the pointer for the long form.

**Units and indexing**
- **Lengths are METERS.** 20 mm = `0.020`.
- **Angles have NO single rule** — `Occurrence.GetTransform` returns radians (π/2 measured
  exactly); `HoleData.ThreadTaperAngle` is radians; `BottomAngle`/`CountersinkAngle`/chamfer
  angles are degrees (`118`, not `2.06`) — **in the same object**. Check the *property*.
  The SDK's "Units of Measure" topic says every internal angle is a radian; the degree
  properties are a measured exception the docs do not mention (the `BottomAngle` page gives
  no unit). Do not "fix" them back to radians from the manual.
- **Collections are 1-based.** And `igQueryAll` is **1**, not 0.

**Variables**
- **Read a variable's `Value`, never parse its `Formula`** — the Formula of a constant comes back
  EMPTY; and `Variables.Add` without `UnitsType` makes a DISTANCE (`"1.6"` → `0.0016`). Scalars want
  `igUnitScalar = 58`. A typed cross-file formula (`file.par!Var`) or a text formula kills the whole
  `Variables` object (`RPC_E_CONNECTION_TERMINATED`).
  → `references/variables.md`

**Process and threading**
- **x64 only**; a 32-bit build will not connect. **STA thread required** (`[STAThread]`).
- **Install an OLE message filter**, retrying on **both** `SERVERCALL_RETRYLATER` *and*
  `SERVERCALL_REJECTED`, with a bounded timeout.
- **The message filter does NOT protect you from hangs.** `GetActiveObject` has been
  measured hanging ~28 s with **zero** filter retries, because a hang is not a rejection.
  Give connect its own timeout on its own thread.
- **To attach, only `GetActiveObject` works.** `Activator.CreateInstance(ProgID)` **starts a
  SECOND, INVISIBLE instance** (`Visible == False`, no window) and everything then "works"
  in a session the user cannot see. Never use it as a connect fallback; snapshot
  `Process.GetProcessesByName("Edge")` before and after and abort if a PID appeared.
  → `references/connecting.md`

**Marshaling**
- **Out-params: it depends on WHICH late binding.** `dynamic` with `ref`/`out` works and
  needs **no** `ParameterModifier`. `Type.InvokeMember` **without** a `ParameterModifier`
  returns **plausible all-zero values** — silently. Prefer `dynamic`.
- **`[in,out]` needs the array to arrive ALLOCATED.** `Face.GetRange`, `Vertex.GetPointData`:
  `ref null` → `E_INVALIDARG`. (`Occurrence.GetTransform` is `[out]` pure — not the same case.)
- **SAFEARRAY params need a TYPED element array**, never `object[]`. With `dynamic` the
  failure is `E_INVALIDARG` "Could not convert argument N" — the call **never reaches SE**,
  so it says nothing about whether SE can do the operation. You can build the typed array
  without a compile-time reference (`Array.CreateInstance` + resolve the interop from the
  install folder).
  → `references/com-rules.md`

**Silent wrong results**
- **A feature `Add` that doesn't throw may still have failed.** Check
  `feature.Status == igFeatureOK (1216476310)` after every `Add` (compare via `Convert.ToInt64`). SE does
  **not** roll a failed feature back — `Delete()` it before retrying.
- **Then MEASURE the geometry.** Status OK is not proof (a 1:1 scale is OK and changes nothing): read the face back
  (`Body.Faces[igQueryCylinder]` + `Geometry.Radius` / `GetRange`).
- **Some exports act on the ACTIVE document, whatever object you call them on.**
  `Models.SaveAsFlatDXFEx` on an open-but-not-active part writes a DXF with zero entities, no
  error. `Activate()` first and read the output file back. → `references/modeling-recipes.md`
- **A successful `Add` can hand back something you didn't ask for** — flat enum namespaces
  accept any legal-somewhere value, and SE merges the user's saved dialog defaults unless
  you pass `IgnoreSavedDefaultValues`. Note it is a **parameter**, not a property.
- **`.Type` on a Face/Edge is TOPOLOGY, never shape.** `Face.Type` is always `igFace`;
  the shape is `Face.Geometry.Type`, and `Face.Geometry` also carries the exact `Radius`.
- **An enum that INDEXES is rarely the enum a property RETURNS**
  (`FeatureTopologyQueryTypeConstants` vs `GNTTypePropertyConstants`).
- **There is no single integer type for comparing enums.** `igCylinder` is **negative** as int32,
  so `Convert.ToUInt32` throws on it; `Convert.ToInt64` fits every SE enum value (none exceeds
  `int.MaxValue`; `igFeatureOK` = 1216476310 does not either). Check the value first.
- **The same enum NAME can hold DIFFERENT values in different typelibs.**
  `ApplicationGlobalConstants` has 497 members in `constant.tlb`/`framewrk.tlb` and 24 in
  `DesMgr.tlb`/`RevMgr.tlb`, shifted — `seApplicationGlobalOfflineMode` is 25 in one and 5
  in the other. Wrong numbering reads or writes the **wrong global parameter, with no error**.
  → `references/com-rules.md`

**Names are not always in English**
- **Many `BSTR` keys are LOCALIZED.** On a pt-BR install
  `Properties.Item("Title")` → `DISP_E_BADINDEX` (it is `"Título"`) and
  `FaceStyles.Item("Blue")` → `0x80040B50` (it is `"Azul"`). ProgIDs and property-**set**
  names are not translated; property names, face-style names and draft sheet names are
  (and "2D Model" stayed English — not even the translation is consistent). SE's **data
  files** are localized too (the hole database sheet is "Rosqueado", not "Threaded").
  Enumerate and match a list of aliases, or key off a number instead of a name.
  → `references/localization.md`
- **`Properties.Item` with a bad key can crash SE itself** (index 0, or a set the document
  lacks): NULL dereference in `FWKAUTO.DLL`, seen out of process as `RPC_E_SERVERFAULT` plus
  an Edge.exe APPCRASH in the event log. Loop `1..Count` and match `Name`.
  → `references/properties-and-events.md`

**Environment discipline**
- **Never set `ModelingMode` on the user's document — declare the environment instead.**
  Switching creates orphan sketches the user cannot delete, and kills every face proxy read
  before the switch. Exceptions: a document your own code just created, and a switch the
  user asked for in that click. A new `PartDocument` is **synchronous** (`ModelingMode == 1`).
- **ORDERED is not ASSOCIATIVE.** Build the sketch plane from the geometry the user picked,
  and tie elements to projected model edges — otherwise the feature cuts air at the user's
  next sync edit, with no error at creation time.
- **Disable the command in the wrong environment, don't just fail in it.** A greyed-out
  button teaches the constraint; an error dialog after the click only reports it.
- **A closed profile's ORIENTATION decides what `igLeft`/`igRight` means.** Circles come out
  counter-clockwise so hole cuts "just work" and hide the rule; a triangle drawn the other
  way removed 17 700 mm³ instead of 1 060. Measure the loop's signed area in sketch
  coordinates and reverse if negative.
  → `references/modeling-recipes.md`; profile orientation: the `solid-edge-mesh` skill

**The user's undo history**
- **Deleting a sketch that never got its `Profile.End` wipes the user's Ctrl+Z.** `UndoTransactionCount()`
  drops to 0 at the next plane or sketch, silently. To discard one: `End(1)`, then `Delete()`. Locate a plane with
  `RefPlane.GetRootPoint`/`GetNormal`, never by probing it with a sketch. Undo transactions
  (`ISECommandEx.BeginUndoTransaction`) wipe it too — don't use them.
- **So does opening a sketch while another one is still open.** Call `Profile.End` on each profile
  before the next `ProfileSets.Add` or `Profiles.Add`; otherwise the count drops to 0, with no error.
- **Cancel/preview = `PartDocument.Undo(n)`, n measured** as the change in `UndoTransactionCount()`
  (1 per ordered feature, 3 per synchronous one). Re-read every face afterwards — the old proxies
  are dead. Assemblies have no `Undo`.
- **The history is the application's, not the document's (SE 2026).** Creating, opening or closing any document empties the
  Ctrl+Z of every open one: ask the user to save before a test on a throwaway part.
  → `references/api-signatures.md` (section `Undo, "preview", and what silently EMPTIES the user's undo stack`)

## The discovery loop, in order

1. **Build the inventory once, from the machine.** Read every type library — the loose
   `.tlb` **and** the embedded ones — via `ITypeLib`/`ITypeInfo` with `REGKIND_NONE`, and
   emit parameter **types and direction** (`[in]`/`[out]`/`[in,out]`/`[opt]`/`[retval]`/
   `[lcid]`), DISPIDs, vtable offsets, defaults and enum **values**. Direction is what
   predicts marshaling errors; a missing `[opt]` is what predicts `DISP_E_PARAMNOTOPTIONAL`.
   `scripts/ApiDump` does this. The result is tens of megabytes — **never load it whole**.
2. **Query the inventory before proposing any call.** `scripts/apiq.py` answers by type,
   member, exact signature, enum, reverse value lookup, events and out-params:
   ```
   python "${CLAUDE_SKILL_DIR}/scripts/apiq.py" sig "Face.GetRange"
   python "${CLAUDE_SKILL_DIR}/scripts/apiq.py" value 1216476310
   python "${CLAUDE_SKILL_DIR}/scripts/apiq.py" members HoleData | grep -i diameter
   python "${CLAUDE_SKILL_DIR}/scripts/apiq.py" doc HoleData.BottomAngle   # + official description, measured notes, links
   ```
   Every `scripts/…` and `references/…` path in this skill, including inside the reference files,
   is relative to `${CLAUDE_SKILL_DIR}`. `doc` also prints the notes the current project measured
   (`docs/MEMORIA_SOLID_EDGE_COM.md`), found from the working directory or `APIQ_PROJECT`.
   The full `api.json` is looked up in `~/.solid-edge-com/` (or `SOLID_EDGE_COM_DATA`, or `APIQ_DB`; not in
   AppData, which the Microsoft Store Python sees virtualized).
   The official one-line descriptions on the Siemens SDK site are the typelib **helpstrings**:
   ~74 % of members carry one, so `apiq sig`/`doc` with an `api.json` shows the same text offline.
   `scripts/build-sdk.ps1` dumps every typelib (embedded ones included) and writes a browsable local
   SDK to `~/.solid-edge-com/sdk/` (one page per object, measured notes linked) — one per machine,
   shared by every project, never committed. It needs neither Python nor the .NET SDK; with no Python on the
   machine, read those pages (`sdk/<Library>/<Type>.md`) in place of `apiq`.
   It runs with no setup: without an `api.json` it answers from the bundled `scripts/index/`
   (existence, param count, DISPID, return type, out-param flag); per-parameter names and
   direction need the `api.json` from ApiDump. The bundled index is **one build** (SE 2026) —
   on another version treat it as a lead and confirm on the live object (step 4). For **SE 2023**
   the index ships `scripts/index/version-diff.txt` (455 members, 44 types and 97 constants of 2026
   that 2023 lacks; `Thinwall` became `ThinWall`), and `apiq` flags those as `[not in Solid Edge 2023]`.
   The answer is usually already there. A member you "remember" that the inventory doesn't
   list does not exist.
3. **Read the install's DATA tables for any string argument.** The typelib gives the *shape*
   of a call and never the magic strings an `[in] BSTR` accepts — hole standards, thread
   descriptions, materials, fits. They live under `Preferences\` in the install, readable
   without a license and without running SE, and they are **in the install language**.
   Reading the table also reveals what SE *cannot* do.
4. **Confirm the member exists on the LIVE object before building on it.** Static metadata
   finds types the running object may not implement. Ask the object: `IDispatch` →
   `GetTypeInfo(0)` → `ITypeInfo` gives the real interface name and member list.
   On the shipped interops static and live agree closely (46 294 members cross-checked,
   zero arity divergence); on the **community NuGet** they do not — that package is the
   one that imports a `SurfaceByBoundaries.Add` argument as `out` where the typelib says
   `[in,out]`. Where sources differ, the live object wins.
   In the AutoEDM repo, with the MCP bridge up, this step is ONE tool call and needs no human:
   `se_com_ler` walks a path on the live object and returns values, the real COM type and method
   signatures; `se_captura` shows the screen. → `references/discovery.md`
5. **When the API is unclear, have the human do it by hand and watch.** Dump the selected
   feature (SPY) or diff collection snapshots around the manual action (recorder). One
   round instead of ten.
6. **Watch for the void-returning trap in step 5.** Not every visible action creates a tree
   feature; some apply geometry with no record, so the recorder reports "nothing changed"
   on a real success. The tell is an *existing* item migrating between collections rather
   than a new name appearing.

## Where to look next

Read only the file you need; each is self-contained.

| Task at hand | Read |
|---|---|
| Connecting, message filter, hangs, hitting the wrong instance, `Visible`, `DisplayAlerts` | `references/connecting.md` |
| The long form of the marshaling and enum rules above, with measured evidence | `references/com-rules.md` |
| A name lookup failed, or anything involving `BSTR` keys, UI labels or SE data files | `references/localization.md` |
| Building and querying the API inventory; early binding; the shipped interops; .NET 10 | `references/inventory-and-binding.md` |
| A specific HRESULT, binder error, or "it succeeded but nothing happened" | `references/errors.md` |
| Variables and dimensions: driving a sketch/extrusion/cut from the variable table, linking new dimensions, a plate fully parametric in ordered mode, editing and saving parts through an assembly or subassembly; reading a template assembly (links, poses, faces) and placing its library parts | `references/variables.md` |
| Setting up discovery, the typelib dumper, the SPY, the action recorder | `references/discovery.md` |
| Confirmed facts: connecting, face color, face traversal, occurrence transform, in-place editing, SAFEARRAY marshaling; ordered-tree groups, rounds/chamfers, saved-view thumbnail, assembly links without SE, physical properties, scale body, multi-body, **undo and preview**, foreign import, ribbon GuiVersion cache | `references/api-signatures.md` |
| Surface collections (copy, offset, inter-part), ruled / swept / lofted / BlueSurf recipes, surface features, attach/unite/boolean signatures on the live `Model`, stale-PIA traps | `references/surfaces-and-booleans.md` |
| Reading geometry: `Model.Holes` adders, the two geometry enums, `Face`/`Edge` geometry and IDs, face style, profile plane frame, cutouts, revolve axis, bounding boxes, derived curves, positioning by mates | `references/geometry-and-topology.md` |
| Building geometry: sketch+extrude, cylinders, sync vs ordered, sketches and their cleanup, revolved cuts, plate blank + laser DXF | `references/modeling-recipes.md` |
| Holes, hole groups, threaded holes / physical threads, pipe threads (NPT, R, G), drill point · subtracting a copied body (block − cavity) | `references/holes-and-threads.md` · `references/body-booleans.md` |
| Placing parts, ground/contact/flush/axial relations, and why relations say "solved" and govern nothing; reordering occurrences in the PathFinder (`ReorderOccurrence` flag is inverted); replace with copy; a face of a part inside a subassembly | `references/assembly-relations.md` |
| Clearance, contact and interference between parts of an assembly (`MinimumDistance` + `CheckInterference`), inner parts of subassemblies | `references/clearance-and-interference.md` |
| Screenshot of a part, assembly or sheet without moving the user's view or dirtying the document | `references/view-capture.md` |
| File properties (bad-key crash, `Custom`), events and the message pump, sheet-metal / weldment / frame documents | `references/properties-and-events.md` |

**Domain skills** (separate plugins in the same marketplace; each one loads this skill first):

| Task at hand | Skill (plugin `<name>@solid-edge-skills`) |
|---|---|
| Joints that turn, animating poses, recording a movie of the assembly, the Animation (Motion/DDM) environment, gravity/contact/springs | `solid-edge-motion` |
| Draft sheets (a new draft has **6** sheets), drawing views, section views (A-A), dimensions from code, tolerances, GD&T, balloons, title block, PDF, plate / sheet-metal / weldment / turned-part drawings, CNC DXF of plates | `solid-edge-draft` |
| Putting a button inside SE: add-in registration, the two interfaces people confuse, ribbon XML, icons, deploy folder, .NET 10 comhost, modeless dialogs, picking a face or edge | `solid-edge-addin` |
| EDM electrodes (burn-surface copy, stitch, attach, GAP offset) and annular grooves (O-ring, snap ring, reliefs) | `solid-edge-mold` |
| Meshes and reverse engineering: reading facets, sectioning, surface recognition, mesh → solid, verifying by deviation | `solid-edge-mesh` |

If the domain skill is not installed, say so and suggest `/plugin install <name>@solid-edge-skills`: its
measured recipes are not in this skill any more.

## Working loop when a human runs SE for you

When the dev machine has no license, a human runs the built app inside SE and sends back a
log. That round-trip is the scarce resource; spend it well. (When SE *is* on the machine,
steps 1, 5 and 6 still apply — they are about not corrupting the user's work.)

1. **Non-destructive first.** A new probe only reads, introspects and writes a log. No
   geometry, no save, until the API is confirmed.
2. **One question per run.** Each log answers one unknown.
3. **Numbered logs** (`App NNN.log`) so runs are comparable.
4. **Close the GUI before rebuilding** — a running WinExe locks the output exe, and a
   loaded add-in locks its DLL (hence the separate deploy folder).
5. **Stamp the loaded build in the log — with the full PATH** plus
   `File.GetLastWriteTime`. The file name alone is not enough: a stale build and a fresh
   one look identical until you can see which folder it came from. This kills the "is this
   even my new code?" ambiguity permanently.
6. **Isolate risky operations from the working deliverable.** A feature that fails mid-op
   can poison the document proxy so every *subsequent* call fails.
7. **When a tool "finds nothing", make it dump the structure** — occurrences, bodies, face
   counts — and read the target from *every* plausible source. A silent `continue` on a
   failed read hides the real cause.
8. **Work only in documents you created, in a scratch folder.** Snapshot
   `Documents.Count` first; if the user has something open, say so and stop rather than
   risk it. Save and restore `Application.DisplayAlerts` around the run.

## Driving SE through the AutoEDM bridge (MCP)

Only operating Solid Edge with the SolidEdgeMcp tools (`se_call`, `se_part_geometry`...), without writing code? Load `solid-edge-mcp`
instead (plugin `solid-edge-mcp@solid-edge-skills`): this section is about developing with the AutoEDM bridge.

- **`se_status` first:** active document, type, modeling environment, write mode. Writing tools
  need the user's "Liberar escrita"; no agent can flip it.
- **Environment is a separate step.** `se_trocar_ambiente` rebuilds the body and drops the
  selection: switch first, select after, never mid-operation.
- **Eyes and hands:** `se_captura` (screen), `se_selecionar` (build the selection), `se_com_ler` /
  `se_com_chamar` (any COM path; results come back as `$N`; lengths in meters). `se_captura` also
  shoots a draft sheet. A member that refuses `object[]` (`CopySurfaces.Add`, boolean tools) takes a
  typed array: `{"tipo":"Face","refs":["c1","c2"]}` or `{"tipo":"Face","todos":"<collection path>"}`
  (Face, Edge, Vertex, Body, Occurrence; each element is QueryInterface-checked first).
- **Scratch documents:** documents created by `se_modelar` / `se_com_chamar` and never saved are
  tracked; `se_rascunhos` lists them and `se_limpar_rascunhos` closes only those, without saving.
  End every experiment with it.
- **Refused before reaching SE:** Open/Close/SaveAs/SaveCopyAs while any document is in in-place
  edit; `PropertySets.Item` with an index or name that is not there (FWKAUTO crash); SaveAs to a
  folder that does not exist (modal dialog).
- **A call that times out (300 s) is almost always a modal dialog in SE.** Ask the user to look,
  then read `se_log` before repeating the call.
- **In-place edit without a click:** select the occurrence, `StartCommand(57872)`; leave with
  `StartCommand(40013)` → `references/api-signatures.md`. Only in documents you created, or with
  the user's consent.

## Reporting findings back

When a run confirms or refutes something, record it in the matching reference file with
the date and how it was confirmed. When the finding is a call that code must not make and a
regex can spot it, also add a rule to `forbidden.json` (pattern, why, evidence, SE version, and
one-line `bad`/`good` examples; `trilha check --testar-catalogo <file>` proves the rule catches the
bad and spares the good): checkers such as `trilha check` read it from the installed plugin. Three habits keep these files trustworthy:

- **State which source confirmed a fact**, because they disagree. Static metadata and
  reflection are cross-checks; the live object wins.
- **Say when something was NOT reproduced, and under what conditions you tried.** A claim
  that held in a 45-relation mold base and not in a 1-relation test case is not wrong — it
  is *conditional*, and the condition is the useful part.
- **Keep corrected mistakes, marked as corrected.** Several entries here describe a
  mechanism that was chased for days and turned out wrong. The wrong path earns a
  paragraph precisely because the next reader would otherwise reason their way into it
  again.

**Where this skill is edited.** The installed copy (`${CLAUDE_SKILL_DIR}`) is a plugin cache that
is replaced on every update: **never edit it.** The source is the `solid-edge-skills` repository
(github.com/CarlosKeese/solid-edge-skills), at `plugins/<plugin>/skills/<plugin>/` for this skill and for
each domain skill. **Find the local clone** — the author works on more than one computer, and the drive
letter differs between them — in this order:
1. the folder in the environment variable `SOLID_EDGE_SKILLS_REPO`, if it is set;
2. a `solid-edge-skills` folder **next to the current project** (the project's parent folder, e.g.
   `<drive>:\Code\solid-edge-skills` when the project is `<drive>:\Code\AutoEDM`);
3. none found: `git clone https://github.com/CarlosKeese/solid-edge-skills.git` into that sibling folder.

Before editing, `git pull` in the clone: the other computer may have pushed. A fact measured in another
project goes there: edit the reference file, add a line to the skill's `CHANGELOG.md`, bump `version` in
`plugins/<plugin>/.claude-plugin/plugin.json` (users only get an update when that string changes). The
installed marketplace reads GitHub, so the change reaches this machine only after a push (only when the
user asks) followed by `claude plugin marketplace update solid-edge-skills` and
`claude plugin update <plugin>@solid-edge-skills`. Facts that only matter to one project stay in that
project (AutoEDM: `docs/MEMORIA_SOLID_EDGE_COM.md`).
