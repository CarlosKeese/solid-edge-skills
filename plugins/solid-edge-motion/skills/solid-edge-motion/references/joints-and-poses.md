# Articulated joints, poses frame by frame, and recording a movie

Measured on SE 2026 (build 226.00.08.004 x64, pt-BR) on 2026-11-29 with an articulated spider:
`Aranha.asm`, a body plus 8 legs (femur + tibia), 16 moving parts, 32 relations. Placing parts and the
relations themselves (ground, planar, axial, why a "solved" relation can govern nothing) are in the
`solid-edge-com` skill, `references/assembly-relations.md`: read it first if the joints are not built yet.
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

Working example: `scripts/spider-walk-movie.ps1` (Windows PowerShell 5.1, `Aranha.asm` active; tripod gait: hip yaw ±12° in stance,
knee lifts 25° in swing, body advances 22 mm per half cycle). PowerShell trap that cost a round
here: `$lift` and `$Lift` are the SAME variable — the knee never lifted.
