# CHANGELOG — solid-edge-addin

## 2026.12.15 — the ordered ribbon has its own cache

- `addin-ribbon.md`: synchronous (`DMPart`) and ordered (`Part`) are separate environments with separate ribbon
  caches. A stale ordered tab (all buttons small, in one group) was fixed by bumping `GuiVersion`. Log the
  environment and `firstTime` in `OnConnectToEnvironment`/`OnCreateRibbon`.

## 2026.12.11 — split out of solid-edge-com

- New skill, split out of `solid-edge-com` so it can be installed and triggered on its own; it tells Claude to load
  `solid-edge-com` first.
- references/addin-ribbon.md: moved unchanged from `solid-edge-com/references/`.
- History before the split: `solid-edge-com/CHANGELOG.md`.
