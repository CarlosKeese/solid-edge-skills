# CHANGELOG — solid-edge-motion

## 2026.12.10 — split out of solid-edge-com

- New skill, the first one split out of `solid-edge-com` so it can be installed and triggered on its own.
- `references/joints-and-poses.md`: articulated joints (`FixedRotate`), poses by `PutTransform`, movie recorder,
  live animation. Moved unchanged from `solid-edge-com/references/assembly-relations.md` (measured 2026-11-29).
- `references/motion-ddm.md`: the Animation environment (Motion/DDM) by API, expressions, Player, physics
  (gravity, contact, friction, torsion springs), crashes. Moved unchanged from the same file.
- `scripts/spider-walk-movie.ps1` and `scripts/ddm-motion/`: moved from `solid-edge-com/scripts/examples/`.
  History of these files before the split: `solid-edge-com/CHANGELOG.md` (2026-11-29 and later).
