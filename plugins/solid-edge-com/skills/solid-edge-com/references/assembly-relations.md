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

**Removing a ground can MOVE parts.** A relation that was inert between two grounded parts
(`DetailedStatus = 4`) starts to govern as soon as one side is free, and pulls it into place: 60 mm in the
measured case (SE 2026 226.00.11.04, 2026-12-26). Read the poses before and after ungrounding.

## Trap 2 — `AddPlanar`'s `NormalsAligned` argument is INVERTED ✅ settled

**The argument of `AddPlanar` means the opposite of the property with the same name.** Measured 2026-12-31 on SE 2026
(226.00.11.04), out of process, two blocks with parallel faces, one grounded, `n1`/`n2` = outward normals:

| You want | `AddPlanar` argument | `PlanarRelation3d.NormalsAligned` reads back | Normals after solving |
|---|---|---|---|
| CONTACT (faces against each other) | **`true`** | `false` | opposed |
| FLUSH (level, pointing the same way) | **`false`** | `true` | same direction |

The property is the one that tells the truth. **Writing it is not inverted**: on an existing relation, putting
`NormalsAligned = true` gave flush and `false` gave contact, both solved. So never copy a value read from the property
into an `AddPlanar` call: negate it.

Seven `AddPlanar` calls, all `DetailedStatus = 1`, all agreeing with the table:

| Start | Argument | Free part |
|---|---|---|
| normals opposed | `true` | moved straight in, no rotation |
| normals opposed | `false` | **flipped 180°** |
| normals in the same direction | `false` | moved straight in, no rotation |
| normals in the same direction | `true` | **flipped 180°** |
| normals opposed, grounded face passed first | `true` | moved straight in, no rotation |
| faces perpendicular | `true` | contact |
| faces perpendicular | `false` | flush |

So the start pose and the argument order do not matter, and the wrong value is still reported as solved. When the flip
happened from a parallel start the part also slid and turned in the plane (about 25 mm and 22.5° here), because one
planar relation leaves those directions free: deleting the relation does not bring the pose back, `PutTransform` does.

*(History: a 45-relation mold base, 2026-10-01, said the flag "reads backwards"; `geometry-and-topology.md` said
`True = Align`; a 2026-10-17 re-test used perpendicular faces and settled nothing. Both were right about different
things: the first about the argument, the second about the property.)*

### `AddAxial`: the argument with the same name did nothing

Same session, two copies of one pin (Ø10 × 30), one grounded. `true` and `false` gave the **same pose** from three starts:
axes in the same direction (stayed), opposed (stayed opposed) and perpendicular (both went to the same side).
`AxialRelation3d.Orientation` read 0 (`igRelation3dOrientationNotspecified`) every time: the part keeps the sense it
already has.

**To choose the sense, write `Orientation`** after creating the relation: `1` (`igRelation3dOrientationAlign`) made the
two axis vectors equal, `2` (`...Antialign`) made them opposite, both solved. Or pose the part the right way round first.
Compare the vectors with `GetGeometry1`/`GetGeometry2`: the axis vector of a cylinder is not "outward" (it read −Z on a
pin extruded towards +Z). `AxialRelation3d` has no `NormalsAligned` property.
Same result with a pin in a hole (Ø10 in Ø10), from both senses: the argument did nothing and `Orientation` chose.
There the pin also spun about its own axis (90° or 180°) with its sense kept, so do not read a rotation as a flip: compare
the axis. Inverting also slides the part along the axis, which the relation leaves free (60 mm for a 30 mm pin here).
Not measured: an axial relation created together with others.

## The position-preserving oracle

*(AutoEDM, 2026-10-18 — design confirmed by construction and unit tests; the live run in SE is
still pending, so what is claimed here is the method, not a measurement.)*

*(Written when Trap 2 was open. For `AddPlanar` you can now pick the argument from the two outward normals: opposed →
`true`, same direction → `false`. The check below is still worth running.)*

When the assembly is **already in the correct position** — an import from another CAD, or any
model you are adding relations to after the fact — the geometry gives you an oracle:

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

For `AddAxial` the second attempt with the other flag changes nothing (see Trap 2): vary `Orientation` instead.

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

**A conflict shows on the OLD relation too.** Adding a relation that contradicts a solved one leaves the new
one at 5 (Unsatisfied) and drops the **old** one from 1 to 0 (Unknown), while the part becomes OverDefined
(SE 2026 226.00.11.04, 2026-12-26). So a status 0 on a relation you did not touch
points to the one you just added. Not measured: whether deleting the new one restores the old.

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

- **`PlanarRelation3d.Offset` sign** (metres; measured live 2026-12-20, SE 2026 226.00.11.04): it follows
  the **outward normal of face 1**, not the world axis. Negative pushes face 1 outward, positive pulls it
  back: `Offset = −(p1 − p2) · n1`, with `p1`/`p2` a point on each face and `n1` the outward normal of face 1.

  | Relation | n1 | `Offset` | Result |
  |---|---|---|---|
  | flush | +X | −0.005 | face 1 at X 35, face 2 at X 30 |
  | flush | +X | +0.005 | face 1 at X 25, face 2 at X 30 |
  | flush | −X | −0.005 | face 1 at X −35, face 2 at X −30 |
  | contact | −Z | +0.003 | 3 mm gap |

  Measured with occurrence 1 free, occurrence 2 grounded and neither rotated.
  *(Corrected: this entry used to say "coordinate of face 1 minus coordinate of face 2 along the face axis". That
  came from one case, face 1 at X −225 and face 2 at X −200 → −0.025, and only holds when n1 points to the
  negative side; on a +X face it moves the part to the wrong side.)*
- **`AddAxial(cylRef1, cylRef2, true)`** worked for pin-in-hole and bushing-in-bore, paired
  with one planar (flush of head top with plate face). *(field; the flag itself has no effect, see Trap 2)*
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

## Joints that turn, animation and motion simulation → skill `solid-edge-motion`

Moved on 2026-12-08 to its own skill (plugin `solid-edge-motion@solid-edge-skills`): articulated joints, poses
by `PutTransform`, movie recording, and the Animation environment (Motion/DDM) with physics. The one fact a
relations task needs to know: **an axial relation created by API is born with `FixedRotate = True`** (rigid,
and the solver snaps the angle); set it to `false` for a hinge that must turn.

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
`AutoEDM.Core/Assembly/PathFinderOrder.cs`, probe `tools/PathFinderProbe`.

## "Replace with copy" (rename a part without breaking relations) ✅ measured (SE 2023 v223, 2026-11-12)

To give a part a new file name and keep every relation: `File.Copy(old, new)` (byte copy, so face IDs are
identical) → in the assembly that OWNS the occurrence (`Documents.Open(sub.asm)` for a subassembly,
`Activate()`) find the occurrence by `OccurrenceFileName` → `occ.Replace(newPath, true)` (ReplaceAll =
every occurrence of that file in this assembly) → `Save()` that assembly. Measured: the subassembly's
`GetMatrix` was identical before/after (one large assembly), 13 plates in 4 assemblies kept position, and the
old file stays usable by other assemblies that still reference it.
- **`Close(false)` on the owning subassembly right after `Replace` DISCARDS the replace** (the in-memory
  parent went back to the old file). Save it, or don't close it.
- Reusing a freed name (`B.par` given to another part): first replace and save the old user away
  (`B` → `C`), make sure nothing else references the old file, move it to a backup folder, then copy
  the new source onto the name. Check by geometry afterwards (the new `B` measured 62 × 70 × 86, the
  tube it came from, not the old bracket).
- `Occurrence.Replace` keeps `OccurrenceID` (SE 2026 226.00.11.04, 2026-12-26): the ID says "same
  occurrence", not "same file". Compare `OccurrenceFileName` as well.
- `Occurrence.Visible` filters "what is shown on screen"; under a visible subassembly use
  `SubOccurrence.Visible` / `SubOccurrenceFileName` / `SubOccurrenceDocument` (there is no
  `OccurrenceFileName` on a `SubOccurrence`).

## A face of a part inside a subassembly: matrix, `Reference`, file name ✅ measured (SE 2026 226.00.11.04, 2026-12-29)

Read on a real assembly (163 parts, 159 in subassemblies, some of them rotated), against `GetRangeBox`.

- `SubOccurrence.GetMatrix` answers in the **top** assembly's axes: all 163 boxes matched. `GetMatrix`/`GetTransform` of
  `SubOccurrence.ThisAsOccurrence` answer in the **subassembly's** axes, no error (Z 22 instead of −136 mm).
- `top.CreateReference(sub.ThisAsOccurrence, face)` is accepted and lands in the wrong place. Chain one per level, from the inside out:
  `top.CreateReference(subOccurrenceInTop, subDoc.CreateReference(sub.ThisAsOccurrence, face))`; its `GetMatrix` gives the pose in the top assembly.
  `CreateReference(SubOccurrence, face)` → `DISP_E_TYPEMISMATCH`.
- `Reference.GetOccurrencesInPath` answers only through the typed interface with an allocated `new object[0]` (`InvokeMember` with `object[]` →
  `DISP_E_TYPEMISMATCH`). It returns the first-level occurrence and the `SubOccurrence`s of the path: the way to the part's file.
- `Reference.ImmediateParent` is the **subassembly** and `Object` the part, for a reference to a whole inner part. Taking the file from
  `ImmediateParent` returns the `.asm`, no error. For a chained face reference neither gives the file.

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
