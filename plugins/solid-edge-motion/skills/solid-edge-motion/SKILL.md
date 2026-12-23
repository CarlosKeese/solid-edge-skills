---
name: solid-edge-motion
description: >
  Animate and simulate motion in Solid Edge (2023/2026) assemblies through COM: articulated joints that really
  turn (axial relation with FixedRotate off), driving poses frame by frame with Occurrence.PutTransform,
  recording a WMV/AVI movie of the window, a live on-screen animation loop, and the native Animation
  environment (Motion / DDM, "Ferramentas › Ambientes › Animação") by API: mechanism, revolute joints driven by
  displacement expressions, Simulate, Player, gravity, 3D contact, friction, torsion springs. Use whenever the
  task is a mechanism, kinematics, a walking or moving assembly, a motor, an animation, a movie or video of a
  model, a motion study or a physics simulation in Solid Edge — also in Portuguese ("animação", "simulação de
  movimento", "mecanismo", "junta", "motor", "gravar vídeo", "filme da montagem").
---

# Solid Edge motion: joints, animation, movie, Motion simulation

This skill covers **making an assembly move**. It sits on top of `solid-edge-com`, which holds the rules every
call here depends on (connecting with `GetActiveObject` only, message filter, meters and radians, out-parameter
marshaling, never guessing a signature). **Load `solid-edge-com` first** if it is not already in context, and
use its `apiq.py` before any member you have not seen in the references below.

Everything here was measured on a live SE 2026 with an articulated spider (`Aranha.asm`, 16 moving parts) on
2026-11-29. Members outside these files are untested: introspect them first.

## Pick the route

| You want | Route | Read |
|---|---|---|
| A hinge or pin that turns | axial + planar contact, then `FixedRotate = false` | `references/joints-and-poses.md` |
| A video of a motion you can compute (kinematics, no physics) | pose each frame with `PutTransform`, record the View | `references/joints-and-poses.md` |
| The motion playing live on screen | `PutTransform` + `View.Update()` + `Application.DoIdle()` per frame | `references/joints-and-poses.md` |
| An animation saved IN the `.asm`, replayed by the user with the Player | Animation environment (Motion/DDM), joint expressions, `Simulate` | `references/motion-ddm.md` |
| Gravity, contact, friction, springs | Motion/DDM physics (partly working: read the limits) | `references/motion-ddm.md` |

The kinematic route (`PutTransform`) needs no license module, changes nothing in the file and is fully
scriptable. The Motion route needs one manual step in the UI (Mecanismo Novo) and can hang SE: prefer the
kinematic route unless the user wants the animation stored in the assembly or wants physics.

## Rules that cost a hang or a wrong result

- **An axial relation made by API is RIGID.** It is born with `FixedRotate = True` and the solver snaps the
  angle. Set it to `false`, then put the part back at its angle with `PutTransform`.
- **`PutTransform` takes metres and radians, `R = Rz(az)·Ry(ay)·Rx(ax)`**, and the solver corrects a pose that
  violates a relation. Compute consistent poses and set them body → parents → children.
- **Movie recorder:** pick a codec (`MovieCodec` is empty after `CreateMovieRecorder`, and the first frame then
  throws `E_UNEXPECTED`); always `EndMovieRecording` + `DestroyMovieRecorder` in a `finally`.
- **Live animation does not repaint** from a tight out-of-process loop: add `Application.DoIdle()` and ~15 ms
  per frame.
- **Motion expressions are in RADIANS.** The `d` suffix is accepted and ignored.
- **A Motion expression that is not zero at t = 0 can make `Simulate` spin forever** (SE at 100 % of a core,
  Esc ignored, only killing `Edge.exe` recovers). Multiply by `STEP(TIME,0,0,0.5,1)`, test one joint with a
  short run (`Simulate(1, 20)`), and keep a second process ready to call the hidden `IDDMMechanism.Abort()`.
- **`Joints.Item(k, out)` only works from C#** with `InvokeMember` + `ParameterModifier` and a
  `DispatchWrapper(null)` slot; PowerShell cannot call it. → `scripts/ddm-motion/Program.cs`.
- **Create the mechanism from the ribbon, not by API**, and save before every environment switch: re-entering
  Animação after API changes to mechanisms or ground relations crashed SE (pure virtual function call).
- **Do not save the user's file after a kinematic movie.** Put the poses back; the movie needs no change.

## Scripts

Paths are relative to `${CLAUDE_SKILL_DIR}`.

- `scripts/spider-walk-movie.ps1`: tripod walk of the spider, modes `test`, `reset`, `codecs`, `cam`,
  `setcam`, `record`, `live`. Windows PowerShell 5.1 (`powershell.exe`): pwsh 7 has no
  `Marshal.GetActiveObject`. It refuses to run unless `Aranha.asm` is the active document — copy it and change
  the pose function for another assembly.
- `scripts/ddm-motion/` (C#, net8.0-windows x64): reads the Motion joints from the ROT
  (`Ddmseapi.DDMSEAddin`), writes displacement expressions, runs `Simulate`, adds contact and reads the
  physics elements; its `abort` step calls `Mechanism.Abort()` from a second process when `Simulate` hangs.

## Reporting findings back

Same rules as `solid-edge-com`: record what a run confirmed or refuted in the matching reference file, with the
date, SE build and how it was checked; keep corrected mistakes marked as corrected. The source of this skill is
`plugins/solid-edge-motion/skills/solid-edge-motion/` in the `solid-edge-skills` repository: never edit the
installed copy. Add a line to `CHANGELOG.md` and bump `version` in `plugins/solid-edge-motion/.claude-plugin/plugin.json`.
