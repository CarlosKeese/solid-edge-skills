---
name: solid-edge-addin
description: >
  Build a Solid Edge (2023/2026) ribbon add-in in C#/.NET: COM registration per user (HKCU, no admin), the two
  add-in interfaces people confuse, ribbon XML and command ids, RT_BITMAP icons, the deploy folder that SE really
  loads from, greying out a button in the wrong document or environment, modeless dialogs that let the user pick
  in SE, picking an edge with your own Command, lazy loading, .NET 10 comhost, and diagnosing an add-in that does
  not load. Use whenever the task is a button, a ribbon tab, a command, an add-in or a plugin inside Solid
  Edge — also in Portuguese ("botão", "faixa de opções", "aba", "add-in", "comando", "registrar o add-in").
---

# Solid Edge ribbon add-ins: buttons inside SE

This skill covers **putting code inside Solid Edge as buttons**. It sits on top of `solid-edge-com`, which holds
the rules every call here depends on (metres, marshaling, events and the message pump, environment discipline,
never guessing a signature). **Load `solid-edge-com` first** if it is not already in context.

Everything is in `references/addin-ribbon.md`.

## Rules that cost a "my change did nothing"

- **SE loads from the DEPLOY folder, not `bin\Debug`.** A rebuild changes nothing until you deploy, and the
  deploy needs SE closed (the DLLs are locked). Give the loop one script that refuses to run while `Edge.exe` is up.
- **Stamp the loaded build in the log with its full PATH and file time.** The file name alone hides a stale build.
- **Register per user in `HKCU\Software\Classes`**: no admin needed. The `AddIns` key exists only in HKCU.
- **Add-ins load lazily**: nothing of yours exists until the first document opens.
- **Two interfaces, and everyone confuses them**: read "The raw COM contract" before writing `OnConnection`.
- **Never assign `AddInInstance.Description`**: SE 2026 then repeats your buttons in the "Add-Ins" tab. The name in the
  Add-In manager comes from the `409`/`416` values on the CLSID key.
- **Ribbon icons are Win32 `RT_BITMAP` resources** embedded in the DLL.
- **Grey out a button in the wrong document or environment** instead of failing after the click; never switch
  the environment for the user.
- **Keep a modeless dialog in a static field**, or it is collected while the user is picking.
- **`SelectSet` never yields an Edge in the Part environment**: picking an edge needs your own Command; never
  tear the command down inside its own `MouseClick`.
- **.NET 10 add-ins go through the comhost**: all four files must ship together.

## Where to look in `references/addin-ribbon.md`

| Task | Section |
|---|---|
| First add-in, NuGet, icons, in-process `Application`, HKCU registration | Add-in (ribbon button inside Solid Edge) |
| "My new code is not running" | The deploy-folder trap; Diagnostic that pays for itself |
| Buttons repeated in the "Add-Ins" tab; add-in shown as "Untitled"; listing the tabs by code | Your buttons ALSO appear in the "Add-Ins" tab; Registry keys |
| Enable/disable a button by document and environment | Greying out a button |
| A dialog open while the user picks faces in SE | Dialogs that need the user to pick |
| Picking edges, locate modes, the click point | Picking an EDGE |
| Interfaces, `[in,out]` traps, registry keys, lazy load, .NET 10 comhost | The raw COM contract |

## Reporting findings back

Record what a run confirmed or refuted in `references/addin-ribbon.md`, with the date, SE build and how it was
checked. The source is `plugins/solid-edge-addin/skills/solid-edge-addin/` in the `solid-edge-skills`
repository: never edit the installed copy. Add a line to `CHANGELOG.md` and bump `version` in
`plugins/solid-edge-addin/.claude-plugin/plugin.json`.
