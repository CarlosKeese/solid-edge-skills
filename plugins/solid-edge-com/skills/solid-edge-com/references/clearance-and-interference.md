# Clearance and interference between assembly parts

Measured on SE 2026 (226.00.11.04), 2026-12-27, out of process, on throwaway assemblies and on a **copy** of a real mold
(171 active parts, 3 levels). Not tried on SE 2023.

## Contents
- Neither call is enough alone
- The two calls
- Parts inside subassemblies
- What marks the document as modified
- Names, volumes and the count
- Threads
- Screening a whole assembly

## Neither call is enough alone

`AssemblyDocument.MinimumDistance` measures a gap; `AssemblyDocument.CheckInterference` only says whether solids overlap.

| Real situation | `MinimumDistance` | `CheckInterference` status |
|---|---|---|
| gap 0.5 / 0.1 / 0.02 mm between planes | 0.5 / 0.1 / 0.02 | 1, none |
| Ø9.98 pin centred in a Ø10 hole | 0.01 | 1 |
| touching | 0 | 1 |
| overlap 0.00001 to 0.001 mm | 0 | **1, not reported** |
| overlap 0.002 mm or more | 0 | 2, confirmed |
| one part entirely **inside** the other | **5 mm** (distance to the surface) | 2 |

- Distance 0 does not tell contact from overlap. A **buried part looks like clearance**.
- So: measure the distance; run `CheckInterference` when it is 0 **or** when one range box fits inside the other.
- An overlap up to 0.001 mm comes out as contact. Say so in the report.
- Status values (`InterferenceStatusConstants`): 1 none, 2 confirmed, 3 probable, 4 both, 5 incomplete analysis. Only 1 and 2 were seen.

## The two calls

`occurrenceType` is the interop's `Occurrence` interface (`com-rules.md`, typed arrays). Metres in and out.

```csharp
static double Gap(dynamic asm, object a, object b, out double[] onA, out double[] onB)
{
    double d; Array p = new double[3], q = new double[3];          // [in,out]: allocated
    asm.MinimumDistance(a, b, out d, ref p, ref q);
    onA = (double[])p; onB = (double[])q; return d;
}

static Array Set(Type t, object o) { var s = Array.CreateInstance(t, 1); s.SetValue(o, 0); return s; }

static int Overlap(dynamic asm, Type occurrenceType, object a, object b)
{
    object setA = Set(occurrenceType, a), setB = Set(occurrenceType, b); int status;
    asm.CheckInterference(1, ref setA, out status, 1, 1, setB, false);   // 1 = set 1 vs set 2; false = no interference part
    return status;
}
```

- Declare the `out` status as `int`. With `object`, a set declared as `Array` failed ("could not convert argument"); declared as
  `object` it worked.
- Hidden parts answer the same in both calls.
- **Inactive part** (`Occurrence.Activate == False`): `MinimumDistance` → `E_FAIL`; `CheckInterference` works and does not activate it.
  A small test can hide this: the part stays loaded for a while.
- **`Occurrence.IncludeInInterference == False`:** `CheckInterference` → `E_FAIL`; the distance works.
- A plate with more than one body refused the distance in 47 pairs of the mold. Report such pairs as *not measured*, never as clear.

## Parts inside subassemblies

- `MinimumDistance` with a whole subassembly occurrence → `E_FAIL`. `CheckInterference` accepts it, in either set.
- For one inner part pass **`SubOccurrence.Reference`**. `SubOccurrence.ThisAsOccurrence` answers **in the subassembly's own position**,
  with no error: a part 0.3 mm away came back as 0, and in the mold 21 of 60 pairs had impossible distances.
- In a `CheckInterference` set the `Reference` goes in an array of `Reference` (framework interop). It cannot be stored in an `Occurrence[]`.
- `SubOccurrence.GetRangeBox` (hidden in the typelib, same two allocated arrays as `Occurrence.GetRangeBox`) is already in the
  position of the **top** assembly.

## What marks the document as modified

On a just-opened or just-saved assembly, reading `Dirty` after each call:

| Call | `Dirty` |
|---|---|
| `GetRangeBox`, `MinimumDistance`, `ThisAsOccurrence` | stays False |
| reading `SubOccurrence.Reference` and using it | **True** |
| `CheckInterference`, any form, interference or not | **True** |

- Nothing else changed (same parts and positions), but the user will be asked to save on closing. Tell them.
- `Dirty = false` was refused with `E_FAIL` (one case). There is no cheap way back, so do not promise "read-only leaves no trace".

## Names, volumes and the count

- The output lists (`InterferingPartsSet1`, `InterferingPartsOtherSet`, `ConfirmedInterference`) came back **null** in every form tried;
  preallocated with `new object[0]` the call is refused (`E_INVALIDARG`).
- `NumInterferences` must arrive **holding an integer** (`0`). Passed as `null` it comes back `null`, with no error.
- Only the report file carries names and volumes. It is text in the **UI language with its decimal separator** ("Volume de Interferência
  0,100 mm^3"): testing pair by pair gives the names without parsing it.

```csharp
// one part against all the others (2): count + report. 9 = part names (1) + interference volume (8)
var args = new object[] { 1, Set(occurrenceType, a), 0, 2, Type.Missing, Type.Missing, false, reportPath, 9, 0 };
var byRef = new ParameterModifier(args.Length); byRef[1] = byRef[2] = byRef[9] = true;
((object)asm).GetType().InvokeMember("CheckInterference", BindingFlags.InvokeMethod, null, (object)asm, args, new[] { byRef }, null, null);
int status = Convert.ToInt32(args[2]), count = Convert.ToInt32(args[9]);
```

- A report path in a folder that does not exist writes nothing and raises nothing. Check the file.

## Threads

- A screw modelled at nominal diameter overlaps the tapped hole modelled at drill diameter, so every screw of a mold is an interference.
- `CheckInterference2` has `IgnoreSameNominalDiaConstant` and `IgnoreNonThreadVsThreadConstant`. In the real screws tried, **neither ignored
  anything**. What decides it inside SE was not found.
- What worked was a guess labelled as such: one part has a tapped hole of diameter D and the other is slender, about D, with no tapped hole. It took
  70 of the 169 overlaps of the mold. NPT fittings and holes with no thread record stay as real overlaps.

## Screening a whole assembly

1. Read the range box of each part, going down into the subassemblies (about 3 ms each).
2. Keep only the pairs whose boxes are closer than the limit.
3. Distance for each; interference only for 0 or a box inside a box.

- 171 parts: 582 distances in 23 s and 389 interferences in 38 s, 64 s in all. The 169 overlaps match the total of one
  `CheckInterference` over the whole assembly.
- Simple blocks take 1 to 3 ms per call when the program calls COM directly; real mold parts took 40 to 100 ms.
- One call with 60 parts in the set takes 0.5 s: use it when the count is enough.
