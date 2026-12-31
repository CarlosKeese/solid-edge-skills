# CHANGELOG — solid-edge-com

## 2026.12.35 — `NormalsAligned` settled

Measured on SE 2026 (226.00.11.04), 2026-12-31, out of process, on throwaway parts and an unsaved assembly.

- `assembly-relations.md`, Trap 2, no longer DISPUTED: the `AddPlanar` argument is inverted (`true` = contact, `false` = flush) and the
  `PlanarRelation3d.NormalsAligned` property is not, for reading or writing. Nine measurements, from parallel, opposed and perpendicular starts.
- Same section: the `AddAxial` argument with the same name did nothing; `AxialRelation3d.Orientation` (1 align, 2 antialign) chooses the sense.
  Pin on pin and pin in hole.
- `geometry-and-topology.md`: the disputed line now carries the answer.

## 2026.12.34 — pipe threads, drill point, tree groups, two bodies, and whose undo it is

Measured on SE 2026 (226.00.11.04), 2026-12-29 and 30, on throwaway parts, on copies of a real part and by reading a real assembly.

- `holes-and-threads.md`: pipe threads stored with another size (`ThreadDescription`), tapered threads that are not drawn (`ThreadTaperAngle`), and
  the drill point that `AddFromTo` ignores.
- `modeling-recipes.md`: the plane normal to a 3D-sketch line refused after an `Undo` (`PartDocument.Recompute`), and the plane born with no position.
- `api-signatures.md`: creating tree groups, the active body in a part with two bodies, and the undo stack shared by all open documents.
- `assembly-relations.md`: matrix, `Reference` and file name of a part inside a subassembly.
- `errors.md`: five new rows. `SKILL.md`: the undo stack rule.

## 2026.12.33 — pointer to solid-edge-mcp

- `SKILL.md`: who only operates Solid Edge with the MCP tools is sent to the new `solid-edge-mcp` skill. No change to the recipes.

## 2026.12.32 — clearance, interference and view capture

Measured on SE 2026 (226.00.11.04), 2026-12-27, out of process, on throwaway documents and on a copy of a real mold.

- New `clearance-and-interference.md`: why `MinimumDistance` and `CheckInterference` only work together, inner parts through
  `SubOccurrence.Reference`, the count that needs an integer, the report file, threads, and which calls mark the document as modified.
- New `view-capture.md`: a framed image without `Fit`, camera scale in pixels per metre, window size in points, draft sheets, and the modal
  question after an in-context edit.
- `errors.md`: five new rows; SE 2026 writes `.png`; two more calls that set `Dirty`.
- `com-rules.md`: what the by-ref slot must hold for `[out] IDispatch*` (a null `DispatchWrapper`) and `[out] SAFEARRAY(BSTR)*` (`string[0]`).

## 2026.12.31 — BlueSurf tangent to curved faces, and stitching, on a real mold part

Measured on SE 2026 (226.00.11.04), 2026-12-27, out of process, ordered, on a copy of a real part.

- `surfaces-and-booleans.md`: new section with the recipe for a tangent patch in a curved region (one-face copies, two sections and
  two guides), the angles at the seams and the distance to the original face for each tangent type.
- Stitching: `igFeatureOK` with an open body, garbage volume of an open body, `Heal` that adds faces, tolerance that moves geometry.
- `Face.GetParamAtPoint` needs an empty guess array: with zeros it returned a parameter outside the face.
- `errors.md`: the two silent cases.

## 2026.12.30 — a thread made with `HoleDataCollection.Add` is cut wrong in synchronous

Measured on SE 2026 (226.00.11.04), 2026-12-27, out of process, on throwaway parts.

- `holes-and-threads.md`, `errors.md`: why "M8" became "Tr 12 x 2" with a Ø10 hole and no error (`Add` leaves
  `Standard`/`SubType`/`Size` empty and `AddSync` looks the thread up again), nine cases measured, and the two routes that work.
- `holes-and-threads.md`: `ThreadDataByDescription` also resets `BottomAngle` to 0; `SubType` is localized in the data
  file, and `AddEx` takes the English name too.
- `com-rules.md`: corrected the example that passed `igRegularThread` as `TreatmentType`; it is `igTappedHole`.

## 2026.12.29 — ruled, swept, lofted and BlueSurf surfaces

Measured on SE 2026 (226.00.11.04), 2026-12-26, out of process, on throwaway parts.

- `surfaces-and-booleans.md`: calls that work for the four surfaces, in ordered and synchronous, with what each argument
  really wants (a `Face` and not a `RefPlane`, radians, `object[]` origins, `CurveBody.Curves`) and what failed.
- `surfaces-and-booleans.md`, `errors.md`: why a BlueSurf fails with 3 sections (a sketch curve in the middle; derive it into an
  edge) and why its tangency is silently dropped (an edge shared by two faces; copy the one face first).
- `surfaces-and-booleans.md`, `errors.md`: in a synchronous part, `OffsetSurfaces.Add` and `LoftedSurfaces.Add` return
  `igFeatureOK` and a face, but the surface has no readable body and nothing can use it.

## 2026.12.28 — the SDK generator needs nothing but Windows

- `scripts/build-sdk.ps1`: no Python and no .NET SDK any more. ApiDump is now C# 5 on the .NET Framework, compiled by
  the `csc.exe` that ships with Windows, and writes the SDK pages itself (`SdkPages.cs`); `build_sdk.py` and
  `ApiDump.csproj` are gone. Same result, checked on SE 2026 (226.00.11.04): `api.json` with the same types, members
  and values, and the 3 831 pages identical; only the SDK's front page changed (it now names the Solid Edge build).
- `-SkipDump` is accepted and ignored: the whole run takes seconds.

## 2026.12.27 — deleting a sketch is safe after `Profile.End`

- `api-signatures.md`, `errors.md`, `SKILL.md`: corrected the 2026-10-29 rule. The undo stack is emptied by deleting
  a sketch whose profile never got its `End`, not by deleting one no feature consumed. `End(1)` then `Delete()` keeps
  the stack, in ordered and synchronous (SE 2026 226.00.11.04, 2026-12-26).

## 2026.12.26 — an open sketch empties the undo stack; assembly findings

Measured on SE 2026 (226.00.11.04), out of process, on throwaway parts, assemblies and copies.

- `api-signatures.md`, `errors.md`, `SKILL.md`: opening a profile while another has not had its `End` empties the
  undo stack, in ordered and synchronous; `Undo(n)` then does nothing and reports no error.
- `api-signatures.md`: 57872 only activates the window when the part is already open on its own; a 1:1 scale is
  `igFeatureOK` and changes nothing.
- `errors.md`: `Close(false)` of an assembly hangs on "Salvar Configuração"; `ActiveDocument` fails right after a `Close`.
- `assembly-relations.md`: ungrounding can move parts; a conflict drops the old relation to status 0; `Replace`
  keeps `OccurrenceID`.

## 2026.12.25 — the local SDK generator lives here, one SDK per machine

- `scripts/build-sdk.ps1` and `scripts/build_sdk.py` (new, moved from AutoEDM): inventory plus a browsable SDK in
  `~/.solid-edge-com/sdk/`, shared by every project instead of one copy in each `docs/sdk/`. `--project` adds a
  project's measured notes. The generator refuses to empty a folder that is not an earlier SDK.
  Fixed on the way: the old script missed `PropAuto.dll` (`SolidEdgeFileProperties`, registered with an 8.3 path) and
  `SEScreenCapture.dll` (not registered), and its registry scan could take minutes.
- `apiq.py doc` points to that folder; `docs/sdk/` of a project is no longer read.
- `discovery.md`, `geometry-and-topology.md`: references to AutoEDM's removed `docs/api/` and its generators dropped.

## 2026.12.23 — generic examples

- Examples rewritten without project-specific names. No change to the recipes.

## 2026.12.16 — sign of `PlanarRelation3d.Offset` corrected

- `assembly-relations.md`: the offset follows the outward normal of face 1 (negative = outward), not the world axis.
  Measured on +X and −X flush and on a contact, SE 2026. The old rule was wrong for faces pointing to the positive side.

## 2026.12.15 — inclined hole closed by a surface plug; a face replaced by a plane

- `surfaces-and-booleans.md` (new section):
  - Plug of an inclined hole with two elliptic mouths: `SurfaceByBoundaries` per mouth, `CopySurfaces` of the
    wall, `StitchSurfaces` → `IsSolid` → `Unions.Add`. What failed is listed with it.
  - `ReplaceFaces.Add(face, RefPlane)` flattens a conical cap or a warped patch disk. `DeleteFaces` of a conical
    cap extends the neighbouring countersink instead.
- `body-booleans.md`: the inclined-hole `DeleteFaces` failure points to the plug.
- `api-signatures.md`: a duplicate feature `Name` fails `0x807B003F`.
- `modeling-recipes.md`: inclined hole from `RefPlanes.AddAngularByAngle`, with a reference plane as the pivot and
  the angle in radians, then a symmetric `ExtrudedCutouts.AddFinite`.
- `geometry-and-topology.md`: `Body.GetRange` loose by 4.8 mm on a plate with B-spline plug disks; use
  `GetExactRange` for the body.
- `holes-and-threads.md`: deleting a hole can delete its sketch plane (`RPC_E_DISCONNECTED` on reuse).

## 2026.12.14 — closing pockets: what really failed

- `surfaces-and-booleans.md`: the `Thickens` refusal on the Ø4.05 ejector guide was **not** in-context (failed
  standalone and on a copy too); fallback that works: extruded plug (`ExtrudedProtrusions.AddFinite`) for a
  straight cylinder with circular, perpendicular edges.
- `body-booleans.md`: `DeleteFaces` after `Thickens` fails on an inclined hole (elliptic mouth); straight and tapered
  holes on X/Y/Z work.
- `api-signatures.md`: a part `SelectSet` can return a coincident `ConstructionModel` face; map by box and shape,
  not by ID.

## 2026.12.13 — thicken solid faces and delete faces in ordered

- `surfaces-and-booleans.md`: `Model.Thickens.Add(Side, offset, n, Face[])` on the solid's own faces (ordered):
  side 2 grows into a hole, band merges; plain and stepped holes measured; in-context part failed (suspected).
- `body-booleans.md`: `Model.DeleteFaces.Add(Body.CreateCollection(1)…)` works and heals in ORDERED (the E_FAIL
  was synchronous). `FaceOffset.Distance` get/put (typelib only).
- Audit of the AutoEDM project memory against the skill (`MEMORIA_SOLID_EDGE_COM.md`, `INTER-PART.md`): brought
  over what was missing. `geometry-and-topology.md`: measured U = Y, V = Z on the +X plane, as a reason to ask the
  profile. `api-signatures.md`: `.ImmediateParent` and the other members of the assembly pick wrapper; typed
  `Edge[]` + `double[]` in `Rounds.Add`; untested `StartCommand` helpers (`CommandCategories`, `CommandEnabled`,
  `AbortCommand`). `surfaces-and-booleans.md`: inter-part leads never executed. `modeling-recipes.md`:
  `GetDefaultTemplatePath(1)`.

## 2026.12.12 — local clone found by rule, not by a fixed drive

- SKILL.md "Where this skill is edited": the fixed local path became a lookup that works on
  any computer (`SOLID_EDGE_SKILLS_REPO`, then a `solid-edge-skills` folder next to the current project, else clone
  it there), with `git pull` before editing. Also corrected: the installed marketplace reads GitHub, so a local
  edit reaches Claude only after push + `marketplace update` + `plugin update`. Applies to every plugin of the family.

## 2026.12.11 — drafts, add-ins, mold features and meshes moved to their own skills

- `solid-edge-com` is now the core of a family of plugins. Moved out, unchanged, each with its own SKILL.md:
  `solid-edge-draft` (draft part of `draft-properties-events.md`, now `references/drafts.md`), `solid-edge-addin`
  (`addin-ribbon.md`), `solid-edge-mold` (`edm-electrode.md`, `annular-grooves.md`), `solid-edge-mesh` (`mesh-reverse.md`).
- `references/properties-and-events.md`: file properties, events and the sheet-metal / weldment / frame documents
  that were in `draft-properties-events.md` stay in the core.
- Modeling (`modeling-recipes`, holes, booleans, surfaces) stays in the core: it is cross-referenced 30+ times by
  the core files and used by every domain skill.
- SKILL.md: description names the domain skills; "Where to look next" has a domain-skill table and says to
  suggest installing a missing one. Cross-references in `errors.md`, `inventory-and-binding.md`, the modeling
  files and `forbidden.json` updated.

## 2026.12.10 — animation and motion moved to the solid-edge-motion skill

- Joints that turn (`FixedRotate`), poses by `PutTransform`, movie recording and the Animation (Motion/DDM)
  environment left `references/assembly-relations.md` for the new plugin `solid-edge-motion`, with
  `scripts/examples/spider-walk-movie.ps1` and `scripts/examples/ddm-motion/`. `assembly-relations.md` keeps a
  pointer and the `FixedRotate = True` fact; the "Where to look next" table sends motion tasks to the new skill.

## 2026.12.9 — turned-part drawings: section view, leader text, datums, balloon text

- `references/draft-properties-events.md` new § *Turned-part drawings*: section view from an end view
  (`CuttingPlanes.Add` → profile line → `ViewSide` → `CreateView`), caption position, `TextOrientation = 1` after
  `SetKeyPoint(3)`, `MeasurementAxisEx = 3`, the angle-combination search for nearly parallel lines, datum leaders
  attached at the extension-line point, `CenterMarks.AddByCenter`, click pairs for parallel-line distances.
  Balloons: the `Add` point is ignored and `Move` does nothing; `SetVertex(1, …)` moves the text. Measured on
  AutoEDM's turned drawing (2026-12-08).

## 2026.12.8 — hole Ø pulled out, tight dims, bend table anchor

- `references/draft-properties-events.md` § Placement: Ø out of the part = `AddRadialDiameter` + `SetKeyPoint(3)`;
  `Leader` (horizontal text with shoulder) is read-only on a diameter; tight-dim text outside; bend table
  `AnchorPoint = 1` for a top-right origin. Measured on AutoEDM's sheet-metal drawing (BASE, 2026-12-07).

## 2026.12.7 — forbidden.json rules carry their own tests

- Every rule in `forbidden.json` now has one-line `examples.bad` (must match) and `examples.good` (must not): 35 in
  all, the good ones taken from the false positives met while calibrating on AutoEDM (a record's own `f.Type`, an
  interface declaration, `Item(0)` inside a string, a legitimate read of `Formula`). `trilha check
  --testar-catalogo <file>` runs them; a rule without a `bad` example fails. `schema` stays 1 and is now the format
  contract: a checker that meets another number refuses the catalog instead of misreading it.
- `SKILL.md` § Reporting findings back: a new rule comes with its examples and the test.

## 2026.12.6 — forbidden.json: the harmful calls, machine-readable

- NEW `forbidden.json` (skill root): 11 rules a checker can match line by line in C# (comments and string contents removed;
  `strings: true` keeps the strings for the ProgID/registry rules), each with
  regex, severity, why, evidence (reference § section) and SE version; `gate` limits them to files or projects that
  mention SolidEdge; `se-allow: <id>` in a comment exempts a line. First consumer: `trilha check` (Trilha), also run
  by its post-edit hook on the edited lines. Rules: hidden instance via ProgID, Formula read, ModelingMode set, undo
  transactions, unsigned enum conversion, Face.Type vs shape, Item(0/-1), OccurrenceDocument.Save(), AddIns in HKLM,
  Holes.AddSync with a cached document, Ungroup().
- `SKILL.md` § Reporting findings back: a new "never call X" finding also gets a rule there.

## 2026.12.5 — line-by-line review of the references and the code

Every reference re-read (4 reviewers, each finding checked against the text and the typelib before applying;
~80 fixes). The ones that change what an agent does:

- CORRECTED `surfaces-and-booleans.md`: `CopySurfaces.Add`, `OffsetSurfaces.Add`, `InterpartConstructions.Add/Add2`,
  `CopyConstructions.Add` were written with a trailing `out` result argument. The typelib (2023 and 2026) has none:
  the result is the RETURN value, as the same file already said further down.
- CORRECTED `geometry-and-topology.md`: `Vertex.GetPointData` and `GetRange`/`GetExactRange` called `[out]`; they are
  `[in,out]` (pass an allocated array — the golden rule). `RefPlanes.AddParallelByDistance`'s side is
  `ReferenceElementConstants` (`igReverseNormalSide=1/igNormalSide=2`), not `FeaturePropertyConstants`.
- Superseded statements left as current truth, now marked or scoped: `annular-grooves.md` "ALWAYS"
  `ProfileSet.Delete()` (in ORDERED the sketch is the feature's own child — deleting it kills the feature);
  `holes-and-threads.md` "then delete the ProfileSet" (synchronous only); single-profile `RevolvedCutouts.AddFinite`
  "fails in every shape" (it worked on SE 226 on 2026-10-10); `edm-electrode.md` `Attach` with `CopySurface[]` (since
  2026-09-21: the surface's `Body[]`) and `BooleanFeatures.Add` as surface fallback (`E_NOINTERFACE` in every run);
  `draft-properties-events.md` "drawing views from a model: not tested" and "SheetMetal: only the shell" (both
  measured later in the same file); `errors.md` `E_FAIL` = "not in place" (an inter-part copy fails in place too);
  several "`[out]` needs a `ParameterModifier`" lines (only through `InvokeMember`; `dynamic` + `out` needs none).
- `HoleData` parameter numbers were mixed 0- and 1-based in one paragraph (`BottomAngle` is the 7th, `args[6]`).
- `localization.md` sample passed `-1` to `Item()` when no alias matched — the bad-index call that can crash SE.
- `discovery.md`: reflecting the community `Interop.SolidEdge` NuGet marked as older advice (use the shipped interops);
  `dynamic` "can't cross the process boundary" scoped to that Add-Type helper; `GetRange` is `[in,out]`.
- Wrong names fixed: `Sketchs.CreateSectionSketches`, `ISEAddInEvents.OnCommandUpdateUI`,
  `CenterLines.AddBetweenTwoLines`, `BlendRecreation=194`, `seLocateFilterConstants` 0–78, `ISECommandEx2.EndUndoTransaction`.
- Pointers left behind by the split, pt-BR decimal commas and thousand dots (`4.168 facets` = 4 168), Portuguese words
  (`sonda`, `sondado`, `arquivo`), a Contents list for `draft-properties-events.md`, a heading for "Revolve with an
  inclined axis".

Code:
- CORRECTED `examples/ddm-motion`: `chao` closed WITHOUT SAVING every open document that had no file on disk — the
  user's unsaved work included. It now leaves them alone and stops if `Aranha.asm` is not open.
- `examples/spider-walk-movie.ps1`: movie recorder released in `finally` (the rule the reference states); refuses to
  run under pwsh 7, which has no `Marshal.GetActiveObject`.
- `LiveProbe`: unused `CreateFromProgId` (an `Activator.CreateInstance` — the connect fallback the skill forbids)
  removed; a flag without its value or an unknown flag now stops with usage instead of crashing or being ignored;
  more named HRESULTs (`RPC_E_SERVERFAULT`, `RPC_E_CONNECTION_TERMINATED`, `RPC_E_INVALID_OBJECT`, `E_POINTER`,
  `CLIPBRD_E_CANT_OPEN`).
- `ApiDump`: a typelib already read (same LIBID and version, e.g. a loose `.tlb` and the same one embedded in an
  `.exe`) is skipped instead of duplicated.
- Plugin icon (`.claude-plugin/icon.png`, 1024 px: a drilled block with two dimensions).

## 2026.12.4 — the two big references split by topic

`modeling-recipes.md` (66 KB) and `api-signatures.md` (63 KB) cost ~17 k tokens each to load whole while a task
usually needs one section. Split by script, content moved byte for byte (only titles, scope lines, Contents lists and
a few `##` headings added), each file 15–27 KB:

- `modeling-recipes.md` — sketch + extrude, positioned part, sync vs ordered, sketches, revolved corrections, plate
  blank + laser DXF; `holes-and-threads.md`; `annular-grooves.md`; `body-booleans.md` (block − cavity).
- `api-signatures.md` — confirmed facts and the short dated sections (groups, rounds, thumbnail, links without SE,
  physical properties, scale body, multi-body, undo, foreign import); `surfaces-and-booleans.md` (construction
  collections, the live `Model`, stale PIA — was the first half of "Modeling the electrode");
  `geometry-and-topology.md` (hole adders, the two geometry enums, Face/Edge, bounding boxes, curves, mates — the
  second half).

"above"/"below" references that now cross files name the file; pointers in other references and the SKILL.md routing
table follow the moves. Also CORRECTED: SKILL.md sent the closed-profile orientation rule (the 17 700 mm³ triangle) to
`modeling-recipes.md`; the measurement is in `mesh-reverse.md`.

## 2026.12.3 — api.json in ~/.solid-edge-com (outside AppData)

Found on the author's SE 2026 machine (AutoEDM commit 42763c8): the Microsoft Store Python and pwsh see a
virtualized AppData and do not find a folder another program created there, so ApiDump (.NET) wrote
`%LOCALAPPDATA%\solid-edge-com\api.json` and `apiq.py` never saw it — it silently fell back to the bundled index.
`apiq.py` now looks in `SOLID_EDGE_COM_DATA`, else `~/.solid-edge-com/` (the same folder AutoEDM's
`tools/apiq.py --inventory-dir` decides), then the old `%LOCALAPPDATA%` path, then `inventory/`. New
`apiq.py --inventory-dir` prints the folder, so PowerShell and Python scripts agree on it. `APIQ_DB` and `--db`
still win. SKILL.md, README.md and scripts/README.md updated.

## 2026.12.2 — review: SE 2023 version diff, index fixes, wrong enum names

- `scripts/index/version-diff.txt` (new): the bundled SE 2026 index compared with a dump of SE 2023 build
  223.00.13.005 pt-BR made on the author's machine: 455 members, 44 types and 97 constants of 2026 are absent in
  2023, 52 members exist only in 2023, `Thinwall` (2023) is `ThinWall` (2026), no constant changed value. Names
  compare case-insensitively (as COM does) and constants by name, because unnamed `__MIDL_itf_…` enums are
  renumbered by every build. `apiq.py` tags results `[not in Solid Edge 2023]` and says when a name exists only
  in 2023. `make-index.py --compare INDEX OLDER_INDEX` regenerates the file.
- CORRECTED index data: for the vtable interfaces (`ISE…`, 870 rows) `make-index.py` counted the `[out,retval]`
  parameter in `Nparams` and marked it `OUT` (e.g. `ISECommandBars.Count prop r 1p … OUT`). `[retval]`/`[lcid]` are
  no longer counted and `OUT` means a real `[out]`/`[in,out]`. The 445 affected rows of the bundled index were
  fixed from the SE 2023 parameter flags (shared rows were identical between builds; the 3 rows only in 2026
  return HRESULT and were already right). `apiq outparams` with an api.json skips `[retval]` too, and ApiDump's
  `outParameters` total no longer counts them.
- Index files start with a `# source:` line naming their build; ApiDump records the install it read
  (`solidEdge`: product, build, language — from the setup registry key, since `Edge.exe` keeps the base
  release's file version after maintenance packs) and `make-index.py` puts it there.
- `apiq.py`, `make-index.py`: help and messages in English, like the rest of the skill. `sig`/`doc` split
  `Type.Member` at the FIRST dot, so a member regex with a dot works (`sig "Face.Get.*"`); `Type.*` lists every
  member.
- CORRECTED `references/api-signatures.md` topology-query table: it gave `igCone=7`, `igTorus=8`, `igSphere=9` for
  `FeatureTopologyQueryTypeConstants` — those are `igQueryCone`/`igQueryTorus`/`igQuerySphere`; `igCone` & co. are
  the `GNTTypePropertyConstants` (−114972031 …), the very mix-up the table warns about. Full names for the
  `SETargetDesignBodyOption`/`SETargetConstructionBodyOption` constants of `Unions.Add`.
- Dead ends for a public user (AutoEDM's `docs/api/…`) replaced by `apiq.py enum/members`; the Portuguese section
  on the saved view (thumbnail) translated; "sondagem" → "probe run".
- `references/assembly-relations.md`: removed a duplicated step 5 whose copy had a BEL character where
  `%TEMP%\aranha_parar.txt` should be.
- `references/modeling-recipes.md`, `references/api-signatures.md`: the Contents lists listed bold paragraphs, not
  headings, and missed the later sections; main topics are now `##` headings and both lists match them.
- `SKILL.md`: description cut from 1364 to 914 characters (the Agent Skills limit is 1024; Claude Code truncates
  the listing entry at 1536), key use case first; says which builds were measured (most live recipes SE 2023
  223.00.13.05, index SE 2026 226.00.08.004) and points at the SE 2023 diff; the undo pointer names its section
  instead of "end of file".
- `README.md`: why the skill can stop triggering (listing budget drops the least-used skills' descriptions) and
  what to do.

## 2026.12.1 — own repository, distributed as a Claude Code plugin

The skill left the AutoEDM repository for `solid-edge-skills` (plugin marketplace); the local mirror and its
`diff` check are gone. `apiq.py`: `api.json` defaults to `%LOCALAPPDATA%\solid-edge-com\api.json` (the plugin
cache is replaced on update); `doc` finds the project's measured notes from the working directory or
`APIQ_PROJECT` instead of assuming the skill sits three folders inside AutoEDM. `SKILL.md` calls the scripts
through `${CLAUDE_SKILL_DIR}`.

## 2026-12-01 — bridge: typed arrays, draft capture, scratch documents

`SKILL.md` bridge section: typed arrays now go through `se_com_chamar` (`{"tipo":"Face",...}`) instead of an
out-of-process PowerShell; `se_captura` covers draft sheets (`SheetWindow.SaveAsImage`); `se_rascunhos` /
`se_limpar_rascunhos` track and close the agent's unsaved scratch documents.

## 2026-11-30 — typelib audit (C1)

`references/api-signatures.md`: "`PartDocument.Body`" was shorthand — `PartDocument` has no `Body`; the faces came
from `PartDocument.Models.Item(1).Body`. Found by checking every member cited in the AutoEDM code and notes against
`scripts/index/members.txt`.

## 2026-11-30 — bridge section; drive-independent sync check

`SKILL.md`: new section "Driving SE through the AutoEDM bridge (MCP)" (status first, environment as a separate
step, what the bridge refuses, timeout = modal dialog, typed arrays out of process). The mirror-sync `diff` finds the
source through `git rev-parse --show-toplevel` instead of a fixed `E:`/`U:` drive.

## 2026-11-30 — in-place edit by API; command recorder

`references/api-signatures.md`: CORRECTED the claim "there is no reliable COM verb to enter part in-place
edit" — select the occurrence and `Application.StartCommand(57872)` (`AssemblyEditActivateembeddedorlinkedobject`)
enters it; `StartCommand(40013)` (`PartFileCloseandReturn`) leaves. Verified through the AutoEDM bridge on SE 2023
with no click (`InPlaceActivated` true/false, window title). `references/draft-properties-events.md`:
`BeforeCommandRun`/`AfterCommandRun` tested out of process — recording the command ID of a manual click is how a
UI-only gesture becomes a replayable `StartCommand`. Then measured: inter-part `CopySurfaces.Add` still gives
`E_FAIL` with the target part really in context, so the in-place state was not the missing piece.

## 2026-11-29 — articulated joints, assembly drawing, animation movie

`references/assembly-relations.md`: `AxialRelation3d.FixedRotate` is born True (rigid joint, snaps the angle) —
set False + `PutTransform` for a hinge; animating an assembly by `PutTransform` per frame and recording with the
View movie recorder (empty codec → E_UNEXPECTED; WMV codec list; SAFEARRAY out from PowerShell).
`references/draft-properties-events.md`: assembly views per orientation (AddByFold inverted), detail envelope,
`doc.PartsLists`, captions/centre marks, no DVCircles2d in assembly details; read param 172 before changing it.
`scripts/examples/spider-walk-movie.ps1`: the working walk + recording script. Native Animation (Motion/DDM)
environment by API from the ROT (`Ddmseapi.DDMSEAddin`): joint displacement expressions in RADIANS (the `d` suffix is
ignored), relative to the assembled pose, start smooth with `STEP` (a non-zero `MAX(...)` start hung `Simulate`);
`scripts/examples/ddm-motion/` (C#). Physics in Motion: gravity (mm units) verified, contact needs OCCURRENCES and one
set, friction gave no traction, `AddSpring` E_POINTER (torsion springs must be attached to a joint: ribbon
+ Motion browser pick; `Stiffness` writable by API afterwards), crashes on re-entering the environment after API changes.

## 2026-11-28 (2) — local SDK from the typelib; `apiq doc`

The one-line descriptions of the Siemens SDK site are the typelib helpstrings: 38 112 of 51 732
members (SE 2026) carry one, plus the enum-value descriptions. `scripts/apiq.py`: new `doc Tipo.Membro`
= signature + official description + the measured notes of this skill that cite the member (qualified,
or a backticked member in a paragraph that names the type) + link to the local SDK page and to the
Siemens page. In AutoEDM, `tools/build-sdk.ps1` dumps every typelib (embedded ones found via
`HKCR\TypeLib`) to `inventory/api.json` and `tools/build_sdk.py` writes `docs/sdk/` — one page per
object/enum, ~3 700 pages; both are machine-generated and git-ignored (Siemens text, public repo).
Not done on purpose: crawling the SDK site (`robots.txt` disallows it).

## 2026-11-28 — checked against the official SE 2023 SDK reference

25 claims compared with the online SDK (enum values, signatures of `GetTransform`, `GetRange`,
`GetPointData`, `Edge.GetFaces`, `HoleDataCollection.Add` — `IgnoreSavedDefaultValues` is the 21st
parameter, `Variables.Add`, `Undo`/`UndoTransactionCount`, `SaveAsFlatDXFEx`, `ReorderOccurrence`,
`ModelingMode`; units; connecting; message filter): 22 agree. `SKILL.md`: the docs no longer need a
WebKey login — where they live and what they do not cover; angles: the docs say all internal angles
are radians, the degree properties stay a measured exception. `references/connecting.md`: our filter
deliberately differs from the Siemens sample (that one retries only RETRYLATER, unbounded, and swaps
the HRESULT labels). `SKILL.md`: mirror-sync paths updated (source is now the local AutoEDM clone).

## 2026-11-24 — CNC DXF from the model for grooved plastic plates

`references/draft-properties-events.md`: `SaveAsFlatDXFEx` splits a grooved face into strips and mixes through
cuts with groove walls in its layers; write the DXF from face loops instead (CORTE / CANAL_PROF by "wall rises
toward the opening"); overlapping-edge rule for dimensions on grooved plates; in-context assembly `Save()` E_FAIL;
linked "Espessura do Material".

## 2026-11-23 — Properties.Item crash in FWKAUTO

`references/draft-properties-events.md` + `SKILL.md`: `Properties.Item(0)` or a missing set dereferences NULL in
`FWKAUTO.DLL+0x7dc57`; out of process it is `RPC_E_SERVERFAULT` and an APPCRASH in the event log, SE survives.
Found from three WER dumps (RTTI of the faulting vtable) matched to the probe scripts that caused them.

## 2026-11-20 — enum integer type corrected

`SKILL.md`, `references/com-rules.md`, `references/errors.md`: the claim that `igFeatureOK` (1216476310) "exceeds
`int.MaxValue`, needs `uint`" was false — it is below 2147483647, and none of the 7,803 enum values in `scripts/index/`
exceeds `int.MaxValue` (157 are negative). The safe default is now `Convert.ToInt64` for every enum comparison
(`uint` throws or never matches on negatives like `igCylinder`). `errors.md` also had the wrong hex for `igFeatureOK`:
it is `0x4881F496` (as `SurfaceBlockBuilder.cs` already noted), not `0x4877F5D6`. Found while writing the API book
(`docs/LIVRO_API_SOLID_EDGE.md`).

## 2026-11-16 — sharp concave corners, neck with holes, message filter (T5)

`references/modeling-recipes.md`: `Edge.GetFaces` needs a typed `Face[0]` placeholder; concavity by outward normals
and face sides; a neck profile with holes fills them, several faces need one extrusion each; RPC_E_CALL_REJECTED
out of process.

## 2026-11-16 — batch laser DXF edge cases, replace-with-copy, in-context open dialog

`references/modeling-recipes.md`: disc outlines (no vertex → write the DXF from `Circle.GetCircleData`),
thickness by volume/face, `.par` that is sheet metal (`Type 4`), bent plain parts can't flatten, never drop
`OUTER_LOOP` circles. `references/assembly-relations.md`: rename by File.Copy + `Occurrence.Replace(new, true)`
keeps relations; `Close(false)` after Replace discards it; `SubOccurrence` names. `references/errors.md`:
`Documents.Open` of a part designed in context blocks on a modal question. `references/draft-properties-events.md`:
weld-symbol placement heuristics.

## 2026-11-13 — DeleteBlends works in ordered; GAP still blocked (T3c 5–6)

`references/modeling-recipes.md`: removing the convex radii ≤ GAP with `DeleteBlends.Add` in ordered (12/14); the
offset of the burn set still fails without them.

## 2026-11-13 — GAP face-by-face map (T3c)

`references/modeling-recipes.md`: per-face FaceOffsets results by surface type, smallest convex radius, distance
threshold (fails even at 0.001 mm), tangent-group chaining.

## 2026-11-13 — GAP: stage probe and alternatives (T3b)

`references/modeling-recipes.md`: FaceOffsets fails already on the bare tip (every stage); FaceMoves fails too; on
the steel copy one face offsets, the whole burn set does not; faces die after deleting a feature in ordered.

## 2026-11-13 — GAP inside the electrode flow (FaceOffsets after a code switch to ordered)

`references/modeling-recipes.md`: `FaceOffsets.AddEx` refused in synchronous (E_POINTER / DISP_E_TYPEMISMATCH);
after the switch it fails on most electrodes (even 1 face, 0.001 mm), works on some (volume = area × GAP), and can
report OK while slicing the whole body — guard by volume.

## 2026-11-13 — cove removal by extruded cutout (synchronous)

`references/modeling-recipes.md`: `ExtrudedCutouts.AddFiniteMulti` symmetric removes the fillet cove in a synchronous
part (volume = theory); RPC_E_SERVERFAULT with the feature applied; strip E_FAIL until the cove is gone; prism short of
the tangent wall → E_NOINTERFACE.

## 2026-11-13 — electrode split: radii from the part, refused deletions, boolean degeneracies, hole depth

`references/modeling-recipes.md`: the part's convex radii predict the electrode's concave ones (26/26); torus wall at
`Rm − r` for the inner quarter; `prism − steel` keeps the cove on a cut; `DeleteFaces`/`DeleteBlends` E_FAIL (face and
`Body.CreateCollection`, design and construction body); `BooleanFeatures.Add` E_NOINTERFACE on tangent/coplanar contact;
`Hole.Depth` writable in synchronous, `Hole.Faces` E_FAIL, hole break-out read from the cone area.

## 2026-11-12 — bend drawings, welded-assembly drawings, weld symbols

`references/draft-properties-events.md`: flat pattern created by API (`FlatPatternModels.Add` + `FlatPatterns.Add`);
flat view, bend lines (`EdgeType = 6`), bend table with pt-BR headers; dimension axis decided by the click points and
the line↔end-point fallback; parts list with `%{Título|G}`; joints from occurrence ranges; the **weld symbol recipe**
(ISO (mm) style before `AddByTerminator`, `BottomType = 22`, vertex, `BreakLine`) learned from hand-made symbols;
PDF of the active sheet only (global 172); PowerShell pitfalls (integer `Math.Min` overload, BOM).

## 2026-11-12 — straight electrode neck, exact parting Z

`references/modeling-recipes.md`: the neck is now the tip's top face extruded (`Profile.IncludeEdge` of its edges +
`AddFiniteExtrudedProtrusion`; `End(1) = −103` and the extrusion is still exact); the shifted-cavity neck is superseded;
`Body.GetRange` sits 0.024 mm above the steel — take the parting Z from `Plane.GetRootPoint` of the top face.

## 2026-11-12 — electrode from booleans, concave/convex test

`references/modeling-recipes.md`: the two-boolean electrode (neck + tip) confirmed live, with the coordinate system on the copy and
the copy deleted afterwards; concave/convex test for cylinder and torus faces; the real `igPlane` / `igCylinder` values.

## 2026-11-10 — query tools in Python, index usable without api.json, OLD/ removed

- `scripts/apiq.mjs` and `make-index.mjs` replaced by `apiq.py` and `make-index.py` (standard library only). The dev machine
  has no Node, and `apiq` also needed a 45 MB `api.json` that the skill does not ship — so step 2 of the discovery loop could
  not run at all. `apiq.py` now falls back to `scripts/index/` when there is no `api.json`.
- `make-index.py` checked against a synthetic `api.json` only; not yet against a real ApiDump output.
- `RefPlane.GetNormal` / `GetRootPoint` (`[out] double[3]`) read live on **SE 2023 (223.00.13.05)**, new part: plane 1 = +Z,
  2 = +X, 3 = −Y. `GetNormalVector` belongs to `Plane` (face geometry); calling it on a RefPlane is `DISP_E_UNKNOWNNAME`.
- `View.SaveAsImage` with a `.png` name writes nothing and raises nothing on SE 2023; `.jpg`/`.bmp` work (`references/errors.md`).
- Live-confirmed on SE 2023 through generic late binding: `Occurrence.GetRangeBox` is `[in,out]` ×2 (allocated `double[3]`),
  `Documents.Add("SolidEdge.PartDocument")`, `SolidEdgeDocument.Activate()`, `Close(SaveChanges)`, `SelectSet.Add/RemoveAll`.
- `View.Fit()` sets `Document.Dirty = true` (measured on an assembly, SE 2023): opening, `SaveAsImage` and `SelectSet.Add` do not.
  A "dirty" flag is therefore not proof the model changed. Scalar `[out] double*` params (`Occurrence.GetTransform`) need a
  TYPED by-ref value under `InvokeMember`; an empty VARIANT by-ref is `DISP_E_TYPEMISMATCH`.
- `references/discovery.md`: the AutoEDM bridge tools (`se_com_ler`, `se_com_chamar`, `se_captura`, `se_selecionar`) as the
  first live-introspection route, plus two PowerShell marshaling traps. `references/addin-ribbon.md`: lazy add-in load
  re-measured on SE 2023 (`AddIns.Connect = True` does not mean loaded).
- `references/modeling-recipes.md`: boolean with a copied part body — `BooleanFeatures.Add` accepts a construction solid only as
  `SolidEdgeGeometry.Body[]` (ConstructionModel.Body); six other routes measured and listed. `CreateReference` to select a part
  face through the assembly.
- `OLD/` (pre-2026-10-18 layouts and `.bak` bundles) removed from the tree; it is in the git history.
- `solid-edge-com.skill` rebuilt from the whole folder (it held only `SKILL.md` and the changelog).

## 2026-11-09 (6) — both hole-group recipes confirmed live

Ordered pattern (Alívio de extratores, real mold plate) and synchronous shared-HoleData group with drill point and chamfer
(Criar Base) both validated by the user in the AutoEDM buttons; marked CONFIRMED LIVE in `modeling-recipes.md`.

## 2026-11-09 (5) — drill point and chamfer on a synchronous hole group

`references/modeling-recipes.md`: BottomAngle + VBottomDimType and SetStartChamfer on the shared HoleData apply to every
hole of the group (read back from both).

## 2026-11-09 (4) — which sketch for a synchronous hole

`references/modeling-recipes.md`: temp `ProfileSets.Add()` + `AddSync` + delete it BY NAME from a re-read document keeps
the undo stack and ends like a hand-made hole; `Sketches.AddByPlane` works only one sketch per hole, empties the undo
stack and leaves visible sketches. `AddSync` adds its own internal ProfileSets.

## 2026-11-09 (3) — synchronous hole group = shared HoleData

`references/modeling-recipes.md`: in synchronous, identical holes made in one Hole command are n Hole features
sharing ONE HoleData (recorder; no FeatureGroup, no pattern); `Holes.AddSync(n, Profile[], …, hd)` reproduces it
(grouped in the PathFinder, "Separar" works — confirmed by the user). Separate calls with their own HoleData = loose holes.

## 2026-11-09 (2) — ribbon cache symptom

`references/addin-ribbon.md`: a new button with no label/generic icon = `GuiVersion` not bumped; an `imageId`
missing from the `.res` shows the label only.

## 2026-11-09 — several holes in ONE Hole feature; what crashes Solid Edge

Measured live (AutoEDM "Alívio de extratores" + `tools/UndoProbe --multifuro`, throwaway parts).
`references/modeling-recipes.md`: new section "Several holes in ONE Hole feature" — the UI multi-hole
Hole is a `UserDefinedPattern`; recipe = one `ProfileSet` with one profile per hole, seed
`Holes.AddFinite(prof_1)`, `UserDefinedPatterns.AddByProfiles(N, all profiles, seed)`, holes tied to
their parents with `IncludeEdge` + `AddConcentric` (follows a moved parent); what does not work
(`End` collapses `Holes2d` 3 → 1; no `End` = failed hole; seed profile left out = empty pattern or a
CRASH). The "one Profile per ProfileSet" note narrowed to profiles on different planes.
`references/errors.md`: SE closing inside `AddByProfiles`; plane proxies dead after deleting a feature
on them; features failing on a part made ordered before its first solid. `references/discovery.md`:
record the UI action before concluding the API can't.

## 2026-10-30 — holes that follow a 3D sketch; undo in place

`references/modeling-recipes.md`: associative cooling holes (normal plane at the tip, `AddFromTo` plane
to plane, parallel planes for overshoot, a face-parallel plane at 0 mm for a mouth prolonged to the
face; `AtDistance` does not go past the tip; a face as From removes nothing). `references/api-signatures.md`
(undo section): `Face.ID`/`Edge.ID` survive cut + undo; a part edited in place reads 0 undo steps after
a feature — fall back to deleting the new features.

## 2026-10-29 (3) — undo stack, preview by undo, probe sketches

Measured live with AutoEDM `tools/UndoProbe`. `references/api-signatures.md` (new section at the end):
what each operation does to `UndoTransactionCount()`; deleting an unconsumed sketch, and undo
transactions (`ISECommandEx`/`ISECommandEx2`, IID and vtable for the hand declaration), EMPTY the undo
stack; `PartDocument.Undo(n)` with n measured is the working cancel/preview (timings); face proxies die
after a cut or undo; API reference planes in ordered are not undo steps, refuse `Delete()` and vanish at
the next feature; `Models.Item(1).Body` → `E_FAIL` on a part made ordered before its first feature.
`references/errors.md`: "Ctrl+Z does nothing after a command". `SKILL.md`: golden rules "The user's
undo history".

## 2026-10-29 (2) — the two copies unified

The global copy and the AutoEDM copy had drifted (each had sections the other lacked; no conflicts).
Merged as a union — the AutoEDM draft text on FCF placement supersedes the shorter global lines — and
written to both. `SKILL.md` now says every edit goes into both copies, with the `diff` that checks it.

## 2026-10-29 — laser plate blanks: flat DXF from a .par, plate drawings, physical properties

`references/modeling-recipes.md`: rectangle + circle needs `End(1 | 8192)` (confirmed);
`SaveAsFlatDXFEx` on a plain part gives a clean laser DXF but ONLY on the active document (else an
empty DXF, no error). `references/draft-properties-events.md`: default placement of `AddLength` /
`AddDistanceBetweenObjects` dims (inside the outline, opposite edge), `TrackDistance` from k1 in
absolute sheet axes, dims removed with the model feature, custom title-block mapping, PESO error
unsolved. `references/api-signatures.md`: `ComputePhysicalPropertiesWithSpecifiedDensity`
marshaling; `Occurrence.Move` E_FAIL → `PutTransform`.

## 2026-10-23 (4) — reading a template assembly

`references/variables.md`: the three read-only passes (links by Revision Manager, poses by `GetMatrix`,
planar faces + cylinders per part, mapped through each occurrence pose); what measuring templates instead
of finished molds corrected; ring profile `End(1 | 8192)` reconfirmed; absolute-position circles for
off-centre patterns; third circle at a centre line's middle.

## 2026-10-23 (3) — boss/side-groove/mid-hole recipes; library parts at template poses

`references/variables.md`: protrusion side picked by ADDED volume (wrong side adds 0); symmetric cut
`AddFiniteMulti(…, 3 = igSymmetric, …)`; side-plane sketch drawn through `Convert3DCoordinate`; circle at a
line's middle with `AddKeypoint(c, 0, line, 2)`; snapshot variables for features that don't follow
formulas; library parts placed with poses read from a template assembly; plate thickness from planar
faces, not from the body box. All measured live on small mold bases.

## 2026-10-23 (2) — Revision Manager link reading; coaxial counterbore check

`references/api-signatures.md`: read an assembly's links without SE through `RevisionManager.Application`
(`LinkedDocuments` is a parameterized PROPERTY — as a method every file "fails"); used to map which mold
base 253 molds reference. `references/errors.md`: a coaxial counterbore makes a right cut fail a naive
removed-volume check, and deleting it disconnects the document.

## 2026-10-23 — Variables drive geometry; nested assembly editing (SE 2023 v223)

New `references/variables.md`, measured with the throwaway probe `tools/MoldBaseProbe`: a whole plate
(outline, thickness, 4× and 2× hole patterns, pocket) driven by variables in ordered mode, checked by
exact volume after editing. Traps: empty `Formula` for constants, `Add` without units = distance,
cross-file and text formulas kill the collection, localized dimension names (use `SystemName`),
`Profiles.Add(face)` → InvalidCast, `AddFiniteExtrudedProtrusion` returns the Model, `RefPlane.Name`
write → E_FAIL, `OccurrenceDocument.Save()` → modal box that hangs. Nested editing and `Documents.Open`
of a loaded component returning the same, editable object. New golden rule under "Variables".
`references/errors.md`: five rows (incl. `Tuple.Create` with a `dynamic` argument). Which documents the user opened, and `Dirty` after `Documents.Open`.

## 2026-10-23 — in-context `Body.Faces` E_FAIL → false failure → broken feature

`references/errors.md`: on a part in in-place edit, `Body.Faces` can throw `E_FAIL` while features
still go in fine. A face-count success check rejects the good cut, and deleting its ordered profile
on "failure" breaks the feature and cascades `E_FAIL` across the part. Use `Status` as the
fallback and never delete a parent sketch of an existing feature.

## 2026-10-19 — stitch wants bodies; IDispatch arrays for mixed types

`references/edm-electrode.md`: `StitchSurfaces.Add` takes the surfaces' Body objects.
`SAFEARRAY(IDispatch)` can be built from an IID_IDispatch interface. A stitch consumes its inputs
(dead proxies break `dynamic` calls). Uniting works with `Attach(Body[])`. Added the
rim/hole/seam classification of open edges.

## 2026-10-19 — destructive trap: SaveCopyAs/Open around an in-context part

`references/errors.md`: running `SaveCopyAs` on a part in in-place edit, then opening and closing
the copy, unloaded the body of the original from memory and lost the unsaved work.

## 2026-10-19 — burn-surface copy without in-place (SE 2023 v223)

`references/edm-electrode.md`: the copy is solved via `CopyConstructions.Add` from the cavity
file. Face IDs are preserved, `AddByMatrix` places the copy, `CopySurfaces` runs intra-part
and the parent can be deleted. Colors survive in ordered only. Measured with a throwaway probe.

## 2026-10-19 — PathFinder order (SE 2023 v223)

New section in `references/assembly-relations.md`: `Occurrences.ReorderOccurrence`'s
`AfterTarget` flag does the opposite of its name (`true` = before), measured on a throwaway
assembly, with the sorting recipe and its timing.

## 2026-10-19 — drawing views and dimensions (SE 2023 v223)

New section in `references/draft-properties-events.md`, measured while building the AutoEDM
"Desenho 2D" button: arbitrary view orientation, the view-local space shared by
`ModelToView` and the DV elements, and the rule that dimensions attach to
`dvElement.Reference` (the raw DV element is read in sheet space). Per-type table of the
dimension calls that are born wrong and the property flip that fixes each, plus tolerance
display types, named-style switch and the title-block refresh. Second pass: placement by
key points copied from a hand-made drawing, and GD&T (FCF symbol codes from
`DraftFCF.txt`, AddByTerminator + AddVertex placement, datum symbols, hidden edges).

The SKILL.md description and routing table now name 2D drafting (views, dimensions,
tolerances, GD&T, balloons, title block, PDF export), so drawing work triggers the skill.

## 2026-10-17 — reconnaissance pass against SE 2026 build 226.00.08.004 x64

Everything below came out of a dedicated recon project: a full
static inventory of the installed type libraries, a cross-check against the interops the
install ships, and ~250 recorded COM calls against a live Solid Edge. Each change says
whether it is new, a correction, or a downgrade in confidence.

### First: the two copies had diverged

The skill existed in two places and **neither was a superset of the other**:

| | `AutoEDM\.claude\skills\solid-edge-com` | synced plugin cache |
|---|---|---|
| date | 2026-10-12 | 2026-10-01 |
| had `mesh-reverse.md` (21 KB) | **yes** | **no** — though its own index linked to it |
| `api-signatures` / `modeling-recipes` / `errors` / `addin-ribbon` | larger | smaller |
| "Assembly relations — 45 relations" section | **missing** | **present** |
| "Modeling traps confirmed 2026-09-30" section | **missing** | **present** |

So the plugin that actually loaded in sessions was 11 days stale **and** had a dead link,
while the newer local copy had silently **lost** the two assembly/modeling sections.

Also, the local folder's layout was broken: the files sat flat at the root while `SKILL.md`
pointed at `references/…`. Only the packaged `.skill` (which does have `references/`) was
internally consistent.

**This release merges both**, keeps the `references/` layout everywhere, and restores the
lost sections.

### Structure

`SKILL.md` was ~19 KB of mixed rules and long explanations. It is now a lean entry point —
when it applies, what is on the machine, one-line golden rules with pointers, the discovery
loop, the index — and the prose moved into references. New files:

- **`references/connecting.md`** — attaching, the message filter, hangs, and the
  wrong-instance trap.
- **`references/com-rules.md`** — the long form of the marshaling and enum rules, with the
  measurements behind them.
- **`references/localization.md`** — the API speaks the install's language.
- **`references/inventory-and-binding.md`** — the installed inventory, the shipped
  interops, early binding on .NET 10.
- **`references/assembly-relations.md`** — the restored 45-relation section, re-tested and
  re-graded.
- **`references/draft-properties-events.md`** — draft sections, file properties, events,
  and the little that is confirmed about sheet metal / weldment / frames.

And a new **`scripts/`**: `ApiDump` (reads every typelib with `REGKIND_NONE` — no license,
no running SE), `apiq.mjs` (queries the 45 MB inventory), `make-index.mjs`, `LiveProbe`
(asks the running SE what it really exposes), plus **~2.4 MB of pre-built greppable
indexes** — 21 400 members, 7 800 enum constants, 3 700 types.

### NEW — things the skill did not know

- **Names in the API are LOCALIZED.** On a pt-BR install
  `Properties.Item("Title")` → `DISP_E_BADINDEX` (it is `"Título"`) and
  `FaceStyles.Item("Blue")` → `0x80040B50` (it is `"Azul"`). Property-**set** names and
  ProgIDs are not translated; property names, face-style names and draft sheet names are —
  and "2D Model" stayed English, so not even the translation is consistent. The skill
  already knew SE's **data files** were localized; this extends it to the **API surface**.
  → `localization.md`
- **`Activator.CreateInstance(ProgID)` does not attach — it starts a second, invisible
  instance.** Measured: PIDs `[29076]` → `[29076, 19632]`, `Visible == False`, no window,
  and 61 test calls ran to completion in the phantom session while the user's did not move.
  Never use it as a connect fallback. → `connecting.md`
- **A busy Solid Edge blocks ROT binding, and the message filter cannot help.**
  `GetActiveObject` was measured hanging ~28 s and, in another session, past 90 s, with
  **zero** filter retries — a hang is not a rejection, so the filter is never consulted.
  In the 90 s case SE was alive, responsive, with no modal dialog, and burning ~79 % of a
  core. `Marshal.GetActiveObject` from .NET Framework hung identically, so it is not the
  P/Invoke. Give connect its own timeout on its own thread. → `connecting.md`
- **The install's own interops make early binding viable**, including on **.NET 10**:
  13 × `interop.SolidEdge*Lib.dll` at the exact build version, so no `tlbimp` (usually
  absent) and no community NuGet. Referencing them compiles but does **not** load — resolve
  them at runtime from the install folder. → `inventory-and-binding.md`
- **The registry key moved vendors.** `HKLM\SOFTWARE\Unigraphics Solutions\Solid Edge\…`
  **does not exist** on 2026; it is `HKLM\SOFTWARE\Siemens\Solid Edge\Version 226\…`.
  Discovery code that only checks the old path fails silently.
- **The same enum NAME can hold DIFFERENT values in different typelibs.**
  `ApplicationGlobalConstants` has 497 members in `constant`/`framewrk` and 24 in
  `DesMgr`/`RevMgr`, shifted — `seApplicationGlobalOfflineMode` is 25 in one and 5 in the
  other, and these feed `GetGlobalParameter`. 20 constants collide this way; `DocumentStatus`
  too. → `com-rules.md`
- **There is no single integer type for enum comparisons.** `igFeatureOK` exceeds
  `int.MaxValue` (needs `uint`); `igCylinder` is **negative** as int32.
- **A new DraftDocument has SIX sheets, not one** — `Sheets` mixes 1 working + 4 background
  + 1 2D-model. Only `Sections` (dispid 4199) separates them, so "iterate the sheets" will
  process four format templates. → `draft-properties-events.md`
- **Events need a message pump** in a console STA, or they are never delivered — no error,
  no warning. Free inside an add-in. → `draft-properties-events.md`
- **A hidden `[lcid]` parameter** on the `_I…Auto` dual interfaces, injected by the CLR and
  invisible from C#. With `[retval]` it explains most "arity does not match" confusion.
- **Add-ins load lazily** — on a freshly started SE with no document open, **no** managed
  add-in was loaded at all, not even Siemens' own. An empty add-in log proves nothing until
  a document is open. → `addin-ribbon.md`
- **`ISolidEdgeAddIn` vs `ISEAddIn`** — you implement the first, SE hands you the second;
  confusing them fails silently. Plus the exact registry keys read off two real add-ins,
  the **.NET 10 comhost** route (`mscoree.dll` cannot load .NET 10), and `Cookie` being
  simply `CLSID.Data1`, so a correct Cookie proves only that SE *read* your registration.
  → `addin-ribbon.md`

### CORRECTED — claims that measurement contradicted

- **`ParameterModifier` is not always needed.** The old text said `[out]` params "come back
  empty in late binding unless you mark them by-ref with a `ParameterModifier`". Measured on
  both `Occurrence.GetTransform` (`[out] double*`) and `Face.GetRange` (`[in,out]
  SAFEARRAY`), with the part deliberately moved so a correct zero could not be mistaken for
  a failed one:
  `dynamic` + `ref`/`out` **works and needs no modifier**; `Type.InvokeMember` **without**
  one returns plausible **all-zero values, silently**. The hazard is real but belongs to
  `InvokeMember`. **Prefer `dynamic`.** → `com-rules.md`
- **`object[]` in a SAFEARRAY fails with `E_INVALIDARG`, not `DISP_E_TYPEMISMATCH`.** With
  `dynamic` on .NET 10 the C# binder fails the conversion before the call leaves the
  process ("Could not convert argument N"), so grepping a log for `DISP_E_TYPEMISMATCH`
  finds nothing. The conclusion the old note drew is unchanged and still important: the call
  never reached SE, so it says nothing about what SE can do.
- **The `SurfaceByBoundaries.Add` direction divergence is the NuGet's, not the API's.** The
  old note said reflecting `Interop.SolidEdge` imports an argument as `out` where the dump
  says `[in,out]`. On the interops that **ship with the install** that does not reproduce —
  direction comes through faithfully (`ref`, In+Out). The divergence belongs to the
  community package the note names. 46 294 members were cross-checked static-vs-shipped:
  **zero** arity divergences. (The NuGet itself could not be re-verified; it is not
  installed here.)
- **`dynamic` is not broken from outside the SE process.** `errors.md` claimed `dynamic`
  cannot bind from a probe exe/PowerShell, "so even `doc.Name` fails", and recommended
  `Type.InvokeMember` instead. An external .NET 10 console ran **~250** `dynamic` calls —
  `doc.Name`, `Models`, `Body`, `Faces[q]`, `Style`, `Properties`, `GetTransform` — with no
  binder problem. Downgraded to situational. This one mattered: the old advice pushed you
  onto `InvokeMember`, which is precisely the path with the silent-zeros out-param trap.
- **`RuntimeBinderException` first means the member does not exist.** Three such failures in
  one session were all wrong names: `HoleData.Diameter` → `HoleDiameter`;
  `FaceStyle.Name` → `StyleName`; and `IgnoreSavedDefaultValues` is a **parameter** of
  `HoleDataCollection.Add` (the 21st), **not a property**. HRESULT `0x80131500` is the
  late-binding equivalent of `DISP_E_MEMBERNOTFOUND` — query the inventory, do not try
  variations, and do not conclude "SE can't do this".
- **The add-in display name does not come from the registry.** With
  `Summary\409 = "SE-API-Recon Probe"` readable through HKCR, SE still wrote `"Sem Título"`
  into its own `AddIns` entry. Comparing three installed add-ins, none of the three registry
  candidates explains all three names. The evidence points at **`ISEAddIn.Description`**
  (dispid 3), set by the add-in inside `OnConnection`. Set it there. *(Refuted 2026-12-21: the name is the
  `409`/`416` value on the CLSID key, and setting `Description` repeats the buttons; see `solid-edge-addin`.)*

### DOWNGRADED — field claims that a controlled re-test could not reproduce

Kept, with the conditions stated, because the condition is the useful part.

- **`ConstrainingPoint = (0,0,0)` did not break the relation.** The field note (45 relations
  on a mold base) said it leaves relations `Unsatisfied` and occurrences `OverDefined`. With
  **one** planar relation between two blocks, `(0,0,0)` gave `DetailedStatus = 1 (Solved)`
  and `Status = 4 (UnderDefined)` — same as real vertex points. Over-definition is a
  phenomenon of the *set*; a meaningless point only matters when several relations compete
  for the same degrees of freedom. Passing a real vertex is still good practice, but **not**
  for the reason "otherwise it fails". Reproducing the failure needs a multi-relation case,
  which was not done. → `assembly-relations.md`
- **`NormalsAligned` is now marked DISPUTED.** The field note says the flag reads backwards
  (`true` = contact); `api-signatures.md` still carried the opposite (`True = Align`). The
  re-test used *perpendicular* faces, so the 90° result was correct either way and settled
  nothing. Both readings are flagged in place, with a note on how to test it properly.
- **The message filter's retry path was never exercised.** It registered and revoked
  correctly across six runs, but all counters ended at zero — SE was idle. Keep it; do not
  treat "it worked" as evidence the retry logic is right.

### CONFIRMED with exact values

Auto-ground on `Occurrences.AddByFilename` (0→1→2 `GroundRelation3d`, occurrence
`Status = 2 Fixed`) · `igFeatureOK = 1216476310` compared as `uint` · `Face.Type = igFace
(167551075)` vs `Face.Geometry.Type = igCylinder (-114972029)`, both from
`GNTTypePropertyConstants` · `Face.Geometry.Radius` exact (Ø8 hole measured 8.000 mm) ·
lengths in metres · `GetTransform` angles in radians (π/2 exactly) · collections 1-based ·
`igQueryAll = 1` (not 0) · `Models.AddFiniteExtrudedProtrusion` needing a typed SAFEARRAY ·
a new `PartDocument` being synchronous · `Relations3d.AddPlanar` having 5 parameters and
**zero** optional ones · all of `Relation3dDetailedStatusConstants` and
`OccurrenceStatusConstants`.

### Known gaps, stated on purpose

No sheet-metal feature was created (only the document shell). Weldment, frames and meshes
are typelib-only — **`mesh-reverse.md` was deliberately left untouched**, because replacing
21 KB of field-tested reverse-engineering with a thinner static summary would trade verified
knowledge for weaker knowledge. Drawing views from a model, `AddAxial`, explicit `AddGround`
and `Holes.AddSync` were not tested. `GetGlobalParameter` was not executed (its enum
conflict is confirmed statically). A **.NET 10 comhost add-in was proven sound as a COM
object** — `CoCreateInstance` and `QueryInterface(ISolidEdgeAddIn)` both succeed, .NET 10
loads beside .NET Framework 4 — but SE never called `OnConnection`, and whether that is SE
requiring manual approval of a new add-in or a rejection of the comhost specifically was
**not determined**. Only one SE version and one UI language exist on the measured machine,
so 2023-vs-2026 comparisons and the English-install property indices are unverifiable here.
