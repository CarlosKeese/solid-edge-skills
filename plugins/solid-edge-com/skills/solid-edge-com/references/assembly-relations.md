# Assembly relations that actually govern

Two sources, kept separate on purpose:

- **Field evidence (2026-10-01):** a full mold-base assembly — 45 relations, 18
  occurrences, three planars per plate. All reported `Status = 1` and governed nothing.
- **Controlled re-test (2026-10-17):** SE 2026 build 226.00.08.004 x64, one planar
  relation between two blocks, every value read back.

Where they disagree the disagreement is stated, because the conditions differ and the
*condition* is the useful part.

---

## Signature, from the typelib

```
Relations3d.AddPlanar([in] IDispatch Plane1, [in] IDispatch Plane2,
                      [in] VARIANT_BOOL NormalsAligned,
                      [in] SAFEARRAY(double)* ConstrainingPoint1,
                      [in] SAFEARRAY(double)* ConstrainingPoint2) -> PlanarRelation3d*
                      dispid 5, vtbl offset 72
Relations3d.AddAxial([in] IDispatch Axis1, [in] IDispatch Axis2,
                     [in] VARIANT_BOOL NormalsAligned) -> AxialRelation3d*     dispid 6
Relations3d.AddGround([in] Occurrence* Occurrence) -> IDispatch                dispid 4
AssemblyDocument.CreateReference([in] Occurrence* Occurrence,
                                 [in] VARIANT Entity) -> IDispatch             dispid 38
```

**`AddPlanar` has 5 parameters and ZERO optional ones** — confirmed in the inventory. There
is no "call it without the points" form. In C# the two `[in] SAFEARRAY(double)*` arrive as
`ref System.Array`, so pass a variable, never a literal.

`CreateReference` returns a `Reference` from the **`SolidEdgeFramework`** typelib, not
`SolidEdgeAssembly`.

## Trap 1 — `AddByFilename` GROUNDS every occurrence ✅ confirmed twice

```
Occurrences.AddByFilename([in] BSTR OccurrenceFileName,
                          [in opt] VARIANT UseSimplifiedPart) -> Occurrence*   dispid 4
```

Measured directly:

| step | `Relations3d.Count` |
|---|---|
| empty assembly | **0** |
| after 1st insert | **1** |
| after 2nd insert | **2** |

Each is a **`GroundRelation3d`**, and the inserted occurrence reports
`Status = 2` (`seOccurrenceStatusFixed`). In the field case, 18 inserts produced 18
automatic grounds.

**Consequence:** a relation created between two occurrences that are *both* grounded comes
back `DetailedStatus = 4` (`BetweenFixed`) — it reports success and is **inert**. Free the
side that is supposed to move before relating.

```csharp
// walk BACKWARDS: Delete() reindexes the collection
static bool RemoveGround(dynamic doc, string occurrenceName)
{
    for (int i = (int)doc.Relations3d.Count; i >= 1; i--)
    {
        dynamic r = doc.Relations3d.Item(i);
        string owner;
        try { owner = (string)r.Occurrence.Name; } catch { continue; }
        if (owner != occurrenceName) continue;
        r.Delete();
        return true;
    }
    return false;
}
```

The `try/catch` is not decoration: there are relations whose `Occurrence`/`Occurrence1`
reads `E_FAIL`, and `Delete()` on the wrong item is destructive. Occurrence names look like
`file.par:1` and are **not** translated — they come from the filename.

Keep one part grounded as the datum; delete the rest.

## Trap 2 — the `NormalsAligned` flag ⚠️ status downgraded

The field note said the flag **reads backwards**: face-to-face CONTACT (outward normals
opposed) = `true`; FLUSH (coplanar, same direction) = `false`; and that with the
"intuitive" value the solver flipped a plate and a guide pillar 180°.

`api-signatures.md` still carries an older, contradictory line
(`NormalsAligned True=Align / False=Mate`). **Those two cannot both be right.**

The 2026-10-17 re-test **could not settle it**: the two faces used were *perpendicular*
faces of a block, so the 90° result was geometrically correct and there was no
contact-vs-coplanar expectation to compare against. **Unverified.**

To settle it, test with **two parallel faces** and a known expected outcome, and read
`GetTransform` before and after. Until then: treat the field observation as the working
hypothesis (it came from a real assembly where a plate visibly flipped), and **verify the
flag empirically in your own case** rather than trusting either line.

## Settling Trap 2 without settling it: the position-preserving oracle

*(AutoEDM, 2026-10-18 — design confirmed by construction and unit tests; the live run in SE is
still pending, so what is claimed here is the method, not a measurement.)*

When the assembly is **already in the correct position** — an import from another CAD, or any
model you are adding relations to after the fact — you do not need to know what
`NormalsAligned` means. The geometry gives you an oracle:

> A correct relation is one that **solves AND moves nothing.**

So instead of choosing the flag, **measure it**:

```
snapshot the pose (GetMatrix) of every occurrence that can move
for flag in [true, false]:
    countBefore = Relations3d.Count
    rel = AddPlanar(...) / AddAxial(...)   // may throw
    if rel == null: delete anything above countBefore (Trap 4); try next flag
    if DetailedStatus == Solved and occ.Status != OverDefined and nothing moved:
        keep it — and RECORD which flag worked
    else:
        rel.Delete(); delete anything above countBefore; try next flag
discard the relation and restore the ground if both flags move the part
```

Three details that matter:

- **Measure rotation, not just origin.** A 180° flip about the centre of a symmetric plate
  barely moves the origin — and that flip is exactly the damage a wrong flag does. Compare the
  rotation matrix element-wise too, and scale the worst component difference by a part-sized
  lever arm before comparing against a linear tolerance.
- **Only the un-grounded occurrences can move,** so only those need re-reading each attempt.
  Re-reading every occurrence costs one COM round-trip per part per attempt.
- **Re-acquire the faces by `Face.ID`** (`Body.GetFaceByFaceID`, dispid 514) immediately before
  each `CreateReference`. The assembly regenerates when a relation is created, so a face proxy
  captured during an earlier scan is stale by the second relation — this is Trap 5 arriving on
  schedule rather than by accident. Caching the proxy makes only the first relation work.

This does not tell you what the flag *means*, and it is not a substitute for the parallel-face
experiment the trap asks for. What it does is make the ambiguity **harmless** in the one case
where relations are being inferred rather than authored — and, as a side effect, every run
reports which flag won, which is the data that would settle the trap.

## Trap 3 — `ConstrainingPoint1/2` ⚠️ CORRECTED

**Field claim:** passing `(0,0,0)` for every relation left plates `OverDefined`
(`Occurrence.Status = 32776`) and relations `DetailedStatus = 5` (`Unsatisfied`) even
though the geometry was right.

**Measured 2026-10-17, one planar relation between two blocks:**

| | `ConstrainingPoint = (0,0,0)` | real vertex points |
|---|---|---|
| `PlanarRelation3d.DetailedStatus` | **1 (Solved)** | **1 (Solved)** |
| `occ2.Status` | **4 (UnderDefined)** | **4 (UnderDefined)** |

With `(0,0,0)` the relation **solved normally**. The claim as written — "(0,0,0) makes the
relation fail" — **does not hold in general**.

**This does not refute the field observation; it conditions it.** Over-definition is a
phenomenon of the *set*: it appears when several relations compete for the same degrees of
freedom, and that is where a meaningless constraining point lets the solver pick the wrong
solution. One planar between two blocks has slack to spare (hence `UnderDefined`), so the
point never has to break a tie.

**What to carry forward:** passing a real vertex point is still good practice — it costs
almost nothing and removes a variable — but **not** for the reason "otherwise the relation
fails". In a heavily constrained assembly (three planars per plate, many plates) a bogus
point is a plausible cause of `OverDefined`/`Unsatisfied`; in a loose one it is harmless.
Reproducing the failure requires a multi-relation case, which has **not** been done.

### Getting a real point ✅

```
Vertex.GetPointData([in,out] SAFEARRAY(double)* Point) -> void      dispid 124
```

```csharp
dynamic v = face.Vertices.Item(1);
object p = new double[3];       // [in,out]: must arrive ALLOCATED; ref null -> E_INVALIDARG
v.GetPointData(ref p);
double[] pt = (double[])p;      // e.g. { -0.03, -0.02, 0 }
```

Measured on a 60 × 40 block: `{-0.03,-0.02,0}` and `{0.03,-0.02,0}` — consistent with the
dimensions, and **in PART coordinates**.

⚠️ To serve as a `ConstrainingPoint` in an assembly where the occurrence is moved or
rotated, this point must be **transformed by the occurrence**. In the test the occurrences
sat at the origin, so that step was **not exercised** — the measurement establishes where
the data comes from, not that the transform is unnecessary.

A face **vertex** is a safe point. A bounding-box centre is **not** — it can fall inside a
hole.

## Trap 4 — a failed relation call can still leave a relation behind

**Field observation (not re-tested):** `AddPlanar` with a `RefPlane`/`AsmRefPlane` returns
`E_INVALIDARG` **and still creates a hidden `PlanarRelation3d`** whose `Occurrence1` reads
`E_FAIL`. Two such orphans silently over-constrained a plate.

**So: after any failed relation call, list `Relations3d` and delete what you did not mean
to create.** This costs one loop and prevents a class of bug that is invisible otherwise.

## Trap 5 — face proxies go stale ✅ practice validated

After the assembly regenerates (relations added, close/reopen),
`CreateReference(occ, oldFace)` → `E_FAIL` and `face.Vertices` → `E_FAIL`.

**Re-read the faces immediately before each relation:**

```csharp
dynamic f = occ.OccurrenceDocument.Models.Item(1).Body.Faces[igQueryPlane].Item(1);
var r = doc.CreateReference(occ, f);     // use it NOW
```

In the re-test, re-reading before every attempt worked every time. The stale-proxy failure
itself was **not provoked deliberately**, so the failure mode stays field-sourced — but
the practice that avoids it is confirmed.

## Verify every relation THREE ways

Status on the relation alone proves nothing.

```csharp
var ds = Convert.ToInt64(rel.DetailedStatus);
var st = Convert.ToInt64(occ.Status);
occ.GetTransform(out double x, out double y, out double z,
                 out double ax, out double ay, out double az);
```

`Relation3dDetailedStatusConstants` (confirmed in the inventory):

| value | name | meaning |
|---|---|---|
| 0 | Unknown | |
| 1 | Solved | |
| 2 | Suppressed | |
| 3 | BetweenSetMembers | |
| **4** | **BetweenFixed** | **inert — both sides grounded** |
| 5 | Unsatisfied | geometry or points wrong |
| 6 | MissingGeometry | reference died |

`OccurrenceStatusConstants` (confirmed):

| value | name |
|---|---|
| 1 | WellDefined |
| 2 | Fixed |
| 4 | UnderDefined |
| **32776** | **OverDefined** |
| 32784 | NotConsistent |
| 32800 | NotChanged |
| 32832 | NonAlgebraic |
| 32896 | Unknown |

And **`GetTransform` is the only way to see that the relation actually moved the part.**
Measured after a successful planar:

```
origin (m)   -0.05, 0.01, 0
angles       0, -0, 1.5707963267948966      <- exactly π/2
```

So **the angles are RADIANS**, confirmed numerically, and the solver moved *and* rotated
the occurrence — which is the proof that the relation governs rather than merely reporting
`Solved`. A part that "moved" or "rotated 180°" is the only visible symptom of a wrong flag.

## Other confirmed facts

- **`PlanarRelation3d.Offset` sign** (field, metres): coordinate of face 1 minus coordinate
  of face 2 along the face axis (face 1 at X −225, face 2 at X −200 → `Offset = −0.025`).
  The first guess (+0.025) moved the plate 50 mm the wrong way.
- **`AddAxial(cylRef1, cylRef2, true)`** worked for pin-in-hole and bushing-in-bore, paired
  with one planar (flush of head top with plate face). *(field; not re-tested)*
- `CreateReference`'s entity must come from that occurrence's document **in this session**.
- **`PutOrigin` works on a grounded occurrence.** `PutOrigin(0.050, 0.030, 0.010)`
  (dispid 14) succeeded on a grounded part and `GetTransform` returned exactly those
  values. Ground stops the *solver* from moving it, not you. (`Move(dx,dy,dz)` is dispid 12.)
- **`UpdateAll()` and close/reopen do NOT repair bad relations** — status only changes when
  the relation is recreated correctly. *(field; in the re-test `UpdateAll()` ran clean but
  there was no bad relation to repair, so not re-verified.)*
- Plates built centred on the origin with three planars each (one contact + two flushes)
  reached `Status = 1` on every occurrence once points and flags were right. Rotational
  redundancy of three planars is accepted by the solver; the over-definition was entirely
  the bad points. *(field)*

## Articulated joints — `AxialRelation3d.FixedRotate` ✅ measured (SE 2026, 2026-11-29)

An axial relation created by API is born with **`FixedRotate = True`**: it locks the rotation
about the axis, so the joint is rigid, and the solver also **snaps the part's angle** (8 spider
legs placed at 25°/60°/95°/130° all came back at 0° or 180°). For a hinge/pin that must turn:

1. axial (pin ↔ eye) + planar contact (the eye's end face on the shoulder) — 1 DOF left;
2. `rel.FixedRotate = false` on the axial (property of `AxialRelation3d`, read/write);
3. `occ.PutTransform(ox, oy, oz, ax, ay, az)` (metres, radians) to put the part back at the
   wanted angle — the solver keeps it there because the rotation is now free.

`se_relations` then shows the part **subdefinida** (under-defined), which is the expected state
of a joint, not an error. Chains work: femur (axis Z on a body pin) + tibia (axis Y on the
femur's knee eye), 16 parts, 32 relations, every leg part free about its own joint.

## Animating an assembly and recording a movie ✅ measured (SE 2026, 2026-11-29, articulated spider)

**What the API offers.** The UI tools (Motor / Simulate Motor, the ERA *Animation Editor* timeline,
Studio *Flight Path*) have **no object model** in the typelibs — only command IDs
(`StudioCommandConstants`: 33097 Timeline and Playback, 40273 Flight Path Wizard, 40262 Save as Movie)
and the `DDMSEAPILib` Motion add-in (`IDDMMechanism.Simulate(time, frames)`, not tried). What IS
scriptable and works: **drive the poses yourself and record the window**:

1. **Pose per frame** = `Occurrence.PutTransform(ox, oy, oz, ax, ay, az)` (metres, radians), with
   angles composed as `R = Rz(az)·Ry(ay)·Rx(ax)` (measured: a tibia at `(0, 60°, θ)` points its +X
   60° below the horizontal in the direction θ). A grounded body moves fine with `PutTransform`, and
   every related part follows it in the same call.
2. **The solver keeps the relations.** A `PutTransform` that violates them is corrected (a femur
   given an origin 4.4 mm off its pin went back onto the pin), so compute consistent poses. Free
   DOFs (axial with `FixedRotate = false`) keep the angle you give. Order: body → parents → children.
3. **Movie recorder on the window's View** (`app.ActiveWindow.View`):
   `CreateMovieRecorder(1 = WMV)` → `MovieCodec = "Windows Media Video 9"` → `MovieFrameRate = 24`,
   `MovieQuality = 90` → `SetMovieResolution(2 = HD)` → `SetCamera(...)` →
   `BeginMovieRecording(path)` → per frame: pose, `View.Update()`, `AddFrameToMovie(true, out n)` →
   `EndMovieRecording()` → `DestroyMovieRecorder()`.
   - Right after `CreateMovieRecorder` the `MovieCodec` is **EMPTY**; with AVI and no codec the first
     `AddFrameToMovie` throws **E_UNEXPECTED** and leaves a 0-byte file. Pick a codec from
     `GetAvailableMovieCodecs` (AVI: "Codec IYUV Intel", "Microsoft Video 1", "Uncompressed"; WMV:
     "Windows Media Video 9 / 9 Advanced Profile / 9 Screen / V7 / V8" — localized? these came back
     in English on pt-BR).
   - `GetAvailableMovieCodecs` is `[out] SAFEARRAY(BSTR)`: from PowerShell `[ref]` → NullReference and
     untyped `InvokeMember` → TYPEMISMATCH; it works with `InvokeMember` + `ParameterModifier` and the
     argument pre-filled as an EMPTY `string[]`.
   - Always `EndMovieRecording` + `DestroyMovieRecorder` in a `finally`; a recorder left created
     blocks the next `CreateMovieRecorder`.
   - `SetMovieResolution(2)` gave **1280×780**, 24 fps; 144 frames took 38 s (≈ 0.27 s/frame with
     17 `PutTransform` each). The file is WMV3; check it by the shell properties
     (`System.Media.Duration`, `System.Video.FrameWidth`) when no ffmpeg is around.
   - Camera: `GetCamera`/`SetCamera` (eye, target, up, perspective, scale). `Fit()` first, read it,
     then lower the ortho `ScaleOrAngle` (8641 → 5600) so the whole walk path stays in frame.
4. Put the poses back (and do not save) — the movie needs no change to the file.
5. **Live, without recording** (`-Mode live`, loops until `%TEMP%\aranha_parar.txt` exists): a tight
   out-of-process loop of `PutTransform` + `View.Update()` changes the poses (read back by
   `GetTransform`) but the window does NOT repaint, and `se_captura` keeps showing the old frame.
   Adding `Application.DoIdle()` + a 15 ms sleep per frame made the screen animate (checked by two
   desktop screenshots 0.7 s apart).
5. **Live, without recording** (`-Mode live`, loops until `%TEMP%ranha_parar.txt` exists): a tight
   out-of-process loop of `PutTransform` + `View.Update()` changes the poses (read back by
   `GetTransform`) but the window does NOT repaint, and `se_captura` keeps showing the old frame.
   Adding `Application.DoIdle()` + a 15 ms sleep per frame made the screen animate (checked by two
   desktop screenshots 0.7 s apart).

Working example: `scripts/examples/spider-walk-movie.ps1` (tripod gait: hip yaw ±12° in stance,
knee lifts 25° in swing, body advances 22 mm per half cycle). PowerShell trap that cost a round
here: `$lift` and `$Lift` are the SAME variable — the knee never lifted.

## The native Animation environment (Motion / DDM) ✅ measured (SE 2026, 2026-11-29, spider)

`Ferramentas › Ambientes › Animação` (pt-BR) is the **Motion** simulator (DDM, Siemens solver), not the
ERA timeline. Saved in the `.asm`, replayed by the user with **Reproduzir › Player**. Recipe that produced
a looping tripod walk:

1. **UI, once:** enter Animação → **Mecanismo Novo** (name, solver "Siemens") → confirm the part list.
   It converts the assembly relations into joints (axial + contact → 16 `Revolver*` revolute joints) and
   puts grounded occurrences in *Fixar Peças*. A "Motion Mensagens" window lists the conversion; close it.
2. **API:** the add-in is NOT in `Application.AddIns` (only 3 there); get it from the ROT:
   `GetActiveObject("Ddmseapi.DDMSEAddin")` → `.ActiveAssembly` (`IDDMAssembly`) → `.Mechanism`
   (`IDDMMechanism`) → `.Joints`.
   - `Joints.Item(k, [in] IDispatch* out)`: the "[in]" pointer is really an OUT. From PowerShell both
     `[ref]$null` (NullReference) and untyped `InvokeMember` (TYPEMISMATCH) fail; from C# it works with
     `InvokeMember` + `ParameterModifier` (last arg byref) and the slot pre-filled with
     `new DispatchWrapper(null)`. → `scripts/examples/ddm-motion/Program.cs`.
   - Per joint: `partI.name` / `partJ.name` (`Aranha_Femur.par:3`), `OrientationI.I/J/K` = joint axis
     (hips came out −Z; knees ±the femur's local Y, sign differs left/right — compute the lift sign).
   - Drive a joint: `j.Motions.RotateZ` (`IDDMMotion`) → `MotionType = 3` (displacement; 2 = free) →
     `.Function.SetExpression("...")`. Then `m.Simulate(timeSec, frames)` (blocking).
3. **Expression rules (measured):**
   - **Radians, always.** The ADAMS-style `d` suffix (`12d`, `360d*TIME`) is accepted without error but
     NOT honoured — the legs swept > 90° in 0.23 s. Write `0.2094*SIN(6.28319*TIME+3.14159)`.
   - The displacement is **relative to the assembled pose** (frame 0 = the model as built).
   - Start at zero and stay smooth: multiply by `STEP(TIME,0,0,0.5,1)` (supported). An expression with
     `MAX(0,COS(...))` that is already non-zero at t = 0 made `Simulate` spin **forever** (SE at 100 % of a
     core for 25 min, no dialog, Esc ignored — only killing Edge.exe recovered). Test one joint with a
     short run first (`Simulate(1, 20)` ≈ 3–6 s); 16 joints, 4 s, 120 frames took 24–30 s.
   - Knee lift used `k*(1+COS(x))*(1+COS(x))` (smooth, ~0 in stance) in place of `MAX`.
4. **Check** the result with numbers, not only pictures: after moving the Player slider, the
   occurrences' `GetTransform` returns the simulated pose (femur 1 at 16.08° from 25°, frame 41).
5. **Player quirks:** `Simulation.CurrentFrame = n` from the API did not move the frame; typing in the
   Frame box appends text (→ "value must be 1–121" box) — drag the slider. Mode list: Para Fim / Loop /
   Retroceder. While it animates, COM calls (even `Save`) block; the ■ stop only reacts to a held
   click (~0.6 s). Stop, then `doc.Save()` — the `.asm` went 380 → 946 KB with mechanism + results.

**Physics in the same environment (gravity, contact, springs) — 2026-11-29, partly working:**
- **Gravity** is on by default: `m.Gravity` → `Enabled = 1`, `Acceleration = 9810`, vector (0,0,−9810) — units
  are **mm** and N (`ForceUnits = 2`). Verified: with no contact the free body fell 1231 mm in 0.5 s (½gt² = 1226).
- **A part is in a mechanism only if it has assembly relations** (or is unground and new). A grounded floor with
  only its ground relation never showed in the "Adicionar Peças" list, and `CreateMechanism(name, MapOn)` /
  `Mechanism.Update(1, 1)` did not add it. What worked: delete the floor's ground relation in the ASSEMBLY
  environment, save, re-enter Animação → the "AdicionarNovas Peças" box offers it → then `part.MotionType = 3`
  (grounded) by API. List parts with `GetElementsOfType(1)` (`GetPartBySource` returned an empty object).
- **Free body:** `part.MotionType = 2` (1 excluded, 2 moving, 3 grounded). An assembly ground relation on the body
  does not stop it once it is "moving" in the mechanism.
- **3D contact:** `OutDisp(m, "AddContact3D", name)` → `c.AddPartSource(set, X)` where **X is the assembly
  OCCURRENCE**, not the DDM part (DDM parts are silently ignored, set count stays 0). Set 2 never accepted
  anything (`TwoPartSets` stays 0): put the feet AND the floor in set 1 — SE then generates one contact pair
  (type 13) per combination (9 parts → 36 pairs). `GetElementsOfType(17)` returned 0 although the contact
  existed: walk `m.Elements` and filter by `.type`. `ContactProperties`: `source = 0` makes the custom values
  stick (k 1e5, e 1.5, c 10, penetration 0.1, μs/μd, transition velocities).
- **Friction did NOT produce traction.** Tripod gait driven by joint displacements on a free 0.25 kg body:
  the body was carried by the contact (settled 0.1 mm) but the stance feet slid ~25 mm per half step and
  the body stayed within ±0.8 mm — the same numbers with μ = 0.9 and μ = 5. Cause not found
  (suspects: friction model of the "Siemens" solver with displacement-driven joints, or units of the
  transition velocities). Next thing to try: velocity/force motors instead of displacement, or a
  ground-relative part motion.
- **`AddSpring(name, type, I, J, out)` → E_POINTER** for type 0, 1, 2, 3, 8 and with DDM parts or occurrences.
  Reason shown by the dialog: the Siemens solver requires every **torsion spring to be ATTACHED TO A
  revolute/axial JOINT**, and the API has no joint argument. Recipe that worked (8 knees):
  1. delete the results first (`m.DeleteSimulation(0)`) — with results loaded the Molas buttons are grey;
  2. **Molas › Mola de Torção** → dialog "Inserir Mola" (Tipo de Força = Torção, "Anexar à Junta");
  3. the joint can NOT be typed and clicking the joint glyph in the graphics did nothing: drag the dialog
     aside, open the Motion browser, expand **Restrições › Acoplamentos**, press the dialog's pick button
     and click the joint name (`Revolver15`) in the tree;
  4. Rigidez (N·mm/deg in the dialog), Ângulo (free angle, 0 = as assembled), Torque (preload) → OK.
  The spring is then an element of type 8 (`Spring`, `Spring2`…) with `Rotational = 1`, partI/partJ = the
  joint's parts, and **`Stiffness` IS writable by API** (all 8 changed in one call).
  - Stiffness reality check: K = 5 let the 0.25 kg body sink 21 mm and tilt 17° (knees opened 60° → 20°),
    ~25× more than K = 5 N·mm/deg predicts (≈ 1.5°) — so treat the number as per-radian or test it;
    K = 300 → body −1.1 mm, knees flex ~2°. The knee joint must be **free** (`RotateZ.MotionType = 2`):
    a displacement motion on the same joint overrides the spring.
  - With passive knees no foot lifts, so the gait becomes "stepping in place on springs" (hip motors only).
- `IDDMSimulation.GetCMPosition(...)`/`IDDMPart.GetPosition` out values came back 0/garbage from C#; read the
  pose by moving the Player slider and calling `Occurrence.GetTransform` instead.
- `IDDMMechanism.Abort()` exists (hidden) — keep a second process ready to call it before a risky `Simulate`.
- **Crashes (Pure virtual function call, cmd 65090 "Animação")**: re-entering Animação in the SAME session
  after (a) `CreateMechanism`/`DeleteMechanism` by API, or (b) deleting a ground relation by API. Reopening
  the file in a fresh SE and entering once worked. Save before every environment switch; create mechanisms
  from the ribbon (**Mecanismo Novo**), not by API.
- The Motion data lives in sidecar files next to the assembly: `.minf`, `.minp`, `.mres` (results, ~1.8 MB).

**Do not launch SE with computer-use `open_application`** when it is already running: it started a
SECOND visible `Edge.exe` (empty) — after the first one was killed, `GetActiveObject` attached to it.

## PathFinder order — `ReorderOccurrence`'s flag is INVERTED ✅ measured (SE 2023 v223)

`Occurrences.ReorderOccurrence(OccurrenceToReorder, TargetOccurrence, AfterTarget)` moves a
top-level occurrence in the PathFinder. Only the tree order changes; position, relations and
files stay as they are. `Occurrences.Item(i)` reads back in PathFinder order, so you can verify.

**The 3rd argument does the opposite of its name.** Measured with A|B|C:
`Reorder(C, A, true)` → **C|A|B** (before), `Reorder(C, A, false)` → **A|C|B** (after).
Name constants after the measurement (`Before = true`, `After = false`) and always read the
order back. With the flag taken at face value the result comes out nearly reversed, and no
exception is thrown.

Sorting recipe: compute the target order, keep a simulated list, and for each position that is
out of place call `Reorder(want, previousPlaced, After)` (position 0: `Reorder(want,
currentFirst, Before)`). 151 shuffled occurrences took 1.8 s. AutoEDM:
`AutoEDM.Core/Assembly/PathFinderOrder.cs`, sonda `tools/PathFinderProbe`.

## "Replace with copy" (rename a part without breaking relations) ✅ measured (SE 2023 v223, 2026-11-12)

To give a part a new file name and keep every relation: `File.Copy(old, new)` (byte copy, so face IDs are
identical) → in the assembly that OWNS the occurrence (`Documents.Open(sub.asm)` for a subassembly,
`Activate()`) find the occurrence by `OccurrenceFileName` → `occ.Replace(newPath, true)` (ReplaceAll =
every occurrence of that file in this assembly) → `Save()` that assembly. Measured: the subassembly's
`GetMatrix` was identical before/after (tower 600.asm), 13 plates in 4 assemblies kept position, and the
old file stays usable by other assemblies that still reference it.
- **`Close(false)` on the owning subassembly right after `Replace` DISCARDS the replace** (the in-memory
  parent went back to the old file). Save it, or don't close it.
- Reusing a freed name (501.02 given to another part): first replace and save the old user away
  (501.02 → 502.02), make sure nothing else references the old file, move it to a backup folder, then copy
  the new source onto the name. Check by geometry afterwards (the new 501.02 measured 62 × 70 × 86, the
  tube it came from, not the old bracket).
- `Occurrence.Visible` filters "what is shown on screen"; under a visible subassembly use
  `SubOccurrence.Visible` / `SubOccurrenceFileName` / `SubOccurrenceDocument` (there is no
  `OccurrenceFileName` on a `SubOccurrence`).

## Navigation path

```
AssemblyDocument
  ├─ Occurrences.AddByFilename(path) -> Occurrence        (auto-grounds!)
  │    ├─ Name / Status / GetTransform(out ×6) / PutOrigin / Move
  │    └─ OccurrenceDocument.Models.Item(1).Body.Faces[q]   <- read FRESH
  ├─ Relations3d
  │    ├─ Item(i).Occurrence.Name / .DetailedStatus / .Delete()
  │    └─ AddGround / AddPlanar / AddAxial
  ├─ CreateReference(occ, entity) -> Reference (SolidEdgeFramework)
  └─ UpdateAll()
```

`StructuralFrames` / `StructuralFrame` (54 members) also live in `SolidEdgeAssembly` —
not tested.
