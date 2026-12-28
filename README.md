# solid-edge-skills

Claude Code plugin marketplace with skills for automating **Solid Edge** (2023/2026) through COM.

| Plugin | Skill | What it does |
|---|---|---|
| `solid-edge-com` | `solid-edge-com` | **Core.** Discover the API from the machine's own type libraries instead of guessing signatures; measured recipes for parts, features, holes, surfaces and booleans, assemblies and relations, variables, file properties and events, and COM error diagnosis. |
| `solid-edge-mcp` | `solid-edge-mcp` | **Operate, not program.** For an agent that has the [SolidEdgeMcp](https://github.com/CarlosKeese/SolidEdgeMcp) tools: which tool for each task, order of work, releasing writing, reading the automatic check, what to do with each error. |
| `solid-edge-draft` | `solid-edge-draft` | Drawings: sheets, views, section views, dimensions on model edges, GD&T, balloons, title blocks, plate / sheet-metal / weldment / turned-part drawings, PDF and CNC DXF. |
| `solid-edge-addin` | `solid-edge-addin` | Buttons inside Solid Edge: ribbon add-in in C#/.NET, HKCU registration, deploy folder, greying out commands, pick dialogs, edge picking, .NET 10 comhost. |
| `solid-edge-mold` | `solid-edge-mold` | Mold features: EDM electrodes (burn surface, stitch, attach, spark GAP) and annular grooves (O-ring housings, snap rings, reliefs). |
| `solid-edge-mesh` | `solid-edge-mesh` | Reverse engineering: mesh/STL to solid, surface recognition, verification by deviation. |
| `solid-edge-motion` | `solid-edge-motion` | Make an assembly move: articulated joints that really turn, poses frame by frame, recording a movie of the window, and the native Animation (Motion/DDM) environment by API, with gravity, contact and springs. |

Every rule in the skills was measured against a live Solid Edge. Where a behaviour was not reproduced, the
skill says so and under which conditions it was tried.

## Install

In Claude Code:

```
/plugin marketplace add CarlosKeese/solid-edge-skills
/plugin install solid-edge-com@solid-edge-skills
/plugin install solid-edge-mcp@solid-edge-skills        # optional: operate SE with the SolidEdgeMcp tools
/plugin install solid-edge-draft@solid-edge-skills      # optional: drawings
/plugin install solid-edge-addin@solid-edge-skills      # optional: ribbon add-ins
/plugin install solid-edge-mold@solid-edge-skills       # optional: electrodes and grooves
/plugin install solid-edge-mesh@solid-edge-skills       # optional: mesh reverse engineering
/plugin install solid-edge-motion@solid-edge-skills     # optional: animation and motion simulation
```

`solid-edge-com` is the core: every domain plugin here assumes its rules (connecting, units, marshaling) and
tells Claude to load it first. `solid-edge-mcp` works alone. Install only the plugins you use.

Update in a terminal, one `plugin update` per plugin you installed, then restart Claude Code (or turn on auto-update in
`/plugin` → Marketplaces):

```powershell
claude plugin marketplace update solid-edge-skills
claude plugin update solid-edge-com@solid-edge-skills
```

A plugin installed for a project has its own copy: run the update again in that folder with `--scope project`.

The skill is then available as `solid-edge-com:solid-edge-com` and loads by itself on Solid Edge tasks.

It loads by itself only while Claude can see its description. With many skills installed, Claude Code
keeps every skill name in its listing but drops the descriptions of the least-used skills once the
listing passes its budget (1% of the context window) — a freshly installed plugin is the first to go.
If the skill stops triggering, call it as `/solid-edge-com:solid-edge-com`, raise
`skillListingBudgetFraction` (e.g. `0.02`) in your settings, or set less important skills to
`"name-only"` in `skillOverrides`.

To make a project suggest it to everyone who clones it, add to the project's `.claude/settings.json`:

```json
{
  "extraKnownMarketplaces": {
    "solid-edge-skills": { "source": { "source": "github", "repo": "CarlosKeese/solid-edge-skills" } }
  },
  "enabledPlugins": {
    "solid-edge-com@solid-edge-skills": true,
    "solid-edge-draft@solid-edge-skills": true,
    "solid-edge-motion@solid-edge-skills": true
  }
}
```

## The API inventory (`apiq.py`)

The skill ships a compact index of the Solid Edge 2026 type libraries, so `apiq.py` answers with no setup.
On Solid Edge 2023 it flags the members, types and constants that build lacks (`[not in Solid Edge 2023]`,
from `scripts/index/version-diff.txt`).
For the full detail (parameter names, types and directions), build the inventory of the install in front of you
with `scripts/build-sdk.ps1` (see `scripts/README.md`; it needs neither Python nor the .NET SDK); it also writes a browsable SDK, one page per object, to
`~/.solid-edge-com/sdk/`. `apiq.py` looks for `api.json` in this order: `--db`,
`APIQ_DB`, `~/.solid-edge-com/api.json` (move the folder with `SOLID_EDGE_COM_DATA`; `apiq.py --inventory-dir`
prints it), the old `%LOCALAPPDATA%\solid-edge-com\api.json`, then `inventory/api.json` next to the skill. The
folder is outside AppData on purpose: the Microsoft Store Python and pwsh see a virtualized AppData and do not find
a folder another program (ApiDump) created there.

`apiq.py doc Type.Member` also prints the notes a project measured itself: it reads
`docs/MEMORIA_SOLID_EDGE_COM.md` and `docs/INTER-PART.md` from the project in `APIQ_PROJECT`, or from
the first folder above the current directory that has them.

## Developing the skills

Edit the clone, then refresh the installed copy. From a clone on a local disk you can test before pushing:

```
claude plugin marketplace add C:\path\to\solid-edge-skills   # once; Claude Code refuses network drives
claude plugin marketplace update solid-edge-skills           # after each edit
```

A clone on a network drive goes through GitHub instead: push, then `/plugin marketplace update solid-edge-skills`.
`claude plugin validate .` checks the manifests.

Record each change in the skill's `CHANGELOG.md` and bump `version` in `plugins/<name>/.claude-plugin/plugin.json`:
users only get an update when that string changes.

`python tools/conferir.py --base origin/main` checks what a user would only notice after installing: manifests, versions
and changelogs that disagree, a changed skill without a new version, dead `references/` and `scripts/` links, `forbidden.json`
rules that miss their own examples, personal paths. CI runs it on every pull request, builds the C# programs, and tests
[SolidEdgeMcp](https://github.com/CarlosKeese/SolidEdgeMcp), which embeds these skills, with the new text.

## Using the skills on claude.ai

`python tools/pack_skills.py` writes one `dist/<skill>-<version>.skill` per skill (or name the ones you want:
`python tools/pack_skills.py solid-edge-com solid-edge-draft`). Upload them in claude.ai's skills settings. Upload `solid-edge-com` too: every domain skill tells Claude to load it first. On
claude.ai the skills are knowledge only — there is no Solid Edge there, so the scripts and the live-object
checks run on your own computer.

## License

MIT. Solid Edge is a trademark of Siemens; this project is not affiliated with Siemens.

## Trigger tests

Each plugin has `evals/`: one case that must load its skill and, for the domain skills, one request that
belongs to a neighbour and must NOT load it. Run one plugin at a time, by path, one run per case:

```
claude plugin eval plugins/solid-edge-draft --runs 1 --ablation none --no-publish
```

A full pass over the first six plugins costs about US$ 2 (2026-12-08: 11/11 passed). Run it after changing a
`description`, or after adding a skill whose subject borders an existing one.
