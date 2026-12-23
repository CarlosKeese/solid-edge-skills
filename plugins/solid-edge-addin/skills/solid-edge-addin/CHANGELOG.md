# CHANGELOG — solid-edge-addin

## 2026.12.23 — generic examples

- Examples rewritten without project-specific names. No change to the recipes.

## 2026.12.21 — Description duplicates the buttons (correction)

- `addin-ribbon.md`: the advice to set `ISEAddIn.Description` in `OnConnection` was wrong. In SE 2026 it repeats the
  buttons in the "Add-Ins" tab. The displayed name comes from the `409`/`416` values on the CLSID key (13 add-ins).
- New section with what did not help, and how to list the tabs by `CommandCategories`.
- `SKILL.md`: rule and table row for it.

## 2026.12.15 — the ordered ribbon has its own cache

- `addin-ribbon.md`: synchronous (`DMPart`) and ordered (`Part`) are separate environments with separate ribbon
  caches. A stale ordered tab (all buttons small, in one group) was fixed by bumping `GuiVersion`. Log the
  environment and `firstTime` in `OnConnectToEnvironment`/`OnCreateRibbon`.

## 2026.12.11 — split out of solid-edge-com

- New skill, split out of `solid-edge-com` so it can be installed and triggered on its own; it tells Claude to load
  `solid-edge-com` first.
- references/addin-ribbon.md: moved unchanged from `solid-edge-com/references/`.
- History before the split: `solid-edge-com/CHANGELOG.md`.
