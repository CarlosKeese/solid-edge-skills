# The native Animation environment (Motion / DDM) by API

Measured on SE 2026 (build 226.00.08.004 x64, pt-BR) on 2026-11-29 with the same articulated spider as
`joints-and-poses.md`. The mechanism here is built from the assembly's own relations, so get the joints
right first (`joints-and-poses.md`, axial with `FixedRotate = false`).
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
     `new DispatchWrapper(null)`. → `scripts/ddm-motion/Program.cs`.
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
