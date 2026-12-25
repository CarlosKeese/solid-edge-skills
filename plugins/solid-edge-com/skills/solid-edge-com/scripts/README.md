# scripts/ — discover the API instead of guessing

Four things live here: a **static inventory builder**, a **browsable SDK generator** on top of it, a
**live introspection tool**, and **pre-built greppable indexes** of one real installation.

Start with the indexes — they answer most questions with no build and no running SE.

---

## 1. `index/` — grep this first

Generated from a full read of **SE 2026 build 226.00.08.004 x64** (pt-BR install). Plain
text, one line per item, meant for `grep` and **never** to be read whole.

| file | lines | what |
|---|---|---|
| `index/members.txt` | ~21 400 | `Type.Member <tab> kind <tab> Nparams <tab> dDISPID <tab> return <tab> typelib [<tab>OUT]` |
| `index/enums.txt` | ~7 800 | `VALUE <tab> NAME <tab> ENUM <tab> TYPELIBS` |
| `index/types.txt` | ~3 700 | `kind <tab> NAME <tab> typelib <tab> Nmembers <tab> Nvars <tab> guid` |
| `index/version-diff.txt` | ~660 | `STATUS <tab> KIND <tab> NAME [<tab> DETAIL]` — what SE 2023 lacks (see below) |

Each file starts with a `# source:` line naming the build it describes. `Nparams` counts the
parameters a caller passes (`[retval]` and `[lcid]` are not counted) and `OUT` marks a real
`[out]`/`[in,out]` parameter — before 2026-12-02 the vtable interfaces (`ISE…`) counted their
`[out,retval]` as a parameter and as `OUT`.

```bash
# does this member exist, and what is its shape?
grep -P '^HoleData\.' index/members.txt | grep -i diameter
#   HoleData.HoleDiameter   prop rw   0p   d23   double   SolidEdgePart

# which members have out-params (the marshaling hazard)?
grep -P 'OUT$' index/members.txt | grep -P '^Face\.'

# reverse lookup: what is this magic number in my log?
grep -P '^ +1216476310\t' index/enums.txt
#   1216476310  igFeatureOK  FeatureStatusConstants  SolidEdgeConstants+SolidEdgePart

# which typelib owns a type?
grep -P '\tFaceStyle\t' index/types.txt
```

Two deliberate compactions, so this fits in a skill bundle:

- the dual `_I…Auto` interfaces are **excluded** (same API as the public interface of the
  same name, only with `HRESULT` + `[retval]` + `[lcid]` spelled out);
- `propget` + `propput` collapse into one line (`prop r` / `w` / `rw`).

Enum constants that are identical across typelibs collapse into one line with the libs
joined by `+`. **When the same NAME appears on separate lines with different values, that is
a real conflict** — `ApplicationGlobalConstants` and `DocumentStatus` do this, and the
typelib decides which value you want. See `references/com-rules.md`.

**These indexes describe ONE build.** If the machine has a different SE version, regenerate
(below) rather than trusting them.

**SE 2023 is covered by a diff.** `index/version-diff.txt` compares this index with a dump of
SE 2023 build 223.00.13.005 (pt-BR): 455 members, 44 types and 97 constants of 2026 do not exist in
2023 (`added`), 52 members exist only in 2023 (`removed`: `IPFCOM`, `ITCAppBroker`), and the 2023
type `Thinwall` is spelled `ThinWall` in 2026 — one name to IDispatch, two names to an early-bound
interop. No constant changed value. `apiq.py` reads the file and tags results
`[not in Solid Edge 2023]`; a lookup that finds nothing tells you when the name exists only in 2023.
Names compare case-insensitively, as COM does, and constants by name, because the unnamed
`__MIDL_itf_…` enums are renumbered by every build.

## 2. `ApiDump` — rebuild the inventory for the machine in front of you

C#, `net10.0-windows`, x64. Reads every type library via `ITypeLib`/`ITypeInfo` with
**`REGKIND_NONE`** — nothing is registered, nothing is executed, **no SE license and no
running SE needed**.

```bash
cd ApiDump && dotnet build -c Release

# all the loose .tlb in the install:
./bin/Release/net10.0-windows/ApiDump.exe \
    --dir "C:/Program Files/Siemens/Solid Edge 2026/Program" \
    --out api.json --typelibs typelibs.json

# plus the EMBEDDED ones — a *.tlb sweep alone misses these:
#   --file ".../PropAuto.dll" --file ".../SEScreenCapture.dll"
#   --file ".../autosketch.dll" --file ".../basic.dcx" --file ".../CADDBSr.exe"
#   --file ".../SEInstallData.dll" --file ".../DiskVol.dll"
#   --file ".../SE3Dtrans.exe" --file ".../SEAcisTrans.exe"
#   --file ".../SECatiaV5Trans.exe"   <- has NO .tlb at all
#   --file ".../SEPreview.ocx" --file ".../SeThumbnail.dll"
```

`api.json` is the full record: per-parameter direction (`[in]`/`[out]`/`[in,out]`/`[opt]`/
`[retval]`/`[lcid]`), DISPIDs, vtable offsets, default values, enum values, event
interfaces. It runs ~45 MB — **query it, never load it.**

ApiDump also records the install it read (`solidEdge`: product, build and language, from the
setup key `HKLM\SOFTWARE\Siemens\Solid Edge\Version NNN\CurrentVersion` — `Edge.exe`'s file version
stays at the base release after maintenance packs). Note that on SE 2023 `SE3Dtrans`, `SEAcisTrans`,
`SEPreview` and `SeThumbnail` also ship a loose `.tlb`, so `--dir` already reads them (ApiDump skips a
typelib it has already read — same LIBID and version — so passing the `.exe`/`.ocx` too is harmless), and
`FEAAnalysisAdaptor.tlb` fails with `TYPE_E_CANTLOADLIBRARY` (it is kept in the output with its error).

Then regenerate the indexes (the build named by ApiDump goes into the `# source:` lines; `--label`
overrides it), and, to keep the version flags, the diff against an older build's index:

```bash
python make-index.py --api api.json --out index
python make-index.py --compare index path/to/older/index --older-label "Solid Edge 2023, build ..."
```

### `build-sdk.ps1` — inventory and browsable SDK in one step

```powershell
powershell -ExecutionPolicy Bypass -File build-sdk.ps1            # -SkipDump reuses the current api.json
```

It finds the install and the embedded typelibs, runs ApiDump into `~/.solid-edge-com/` (`SOLID_EDGE_COM_DATA`
moves it) and then `build_sdk.py`, which writes `~/.solid-edge-com/sdk/README.md` and one page per object: official
description, direction of each parameter, measured notes of the skills, link to the Siemens page. `-Project <folder>`
adds a project's own notes. Page labels are in Portuguese. One copy per machine serves every project; do not commit
it, the descriptions are Siemens' text.

## 3. `apiq.py` — query the inventory

Works out of the box: with no `api.json` it answers from `index/` (member exists? how many
params, DISPID, return type, has out-params; enums and reverse value lookup). For the full
record — name, type and direction of **each** parameter, defaults, event interfaces — give it
the `api.json` from ApiDump with `--db` or `APIQ_DB`, or drop it at
`~/.solid-edge-com/api.json` (the default, movable with `SOLID_EDGE_COM_DATA`; outside the plugin cache, so
updates keep it, and outside AppData, which the Microsoft Store Python sees virtualized). The old
`%LOCALAPPDATA%\solid-edge-com\api.json` is still read as a fallback.
`../inventory/api.json` still works as a last fallback.
`--index <dir>` forces a specific index folder.

```bash
python apiq.py sig    "Face.GetRange"     # full signature + flags per parameter
python apiq.py sig    "HoleData.*"        # Type.* = every member; patterns are regexes ('.*Angle')
python apiq.py members HoleData           # every member of a type
python apiq.py find   "GetRange"          # members by name, across all types
python apiq.py type   "^Face$"            # types by name
python apiq.py enum   "FeatureStatus"     # an enum with its values
python apiq.py const  "igQuery"           # constants by name
python apiq.py value  1216476310          # REVERSE lookup by value
python apiq.py events                     # coclasses and their event interfaces (api.json only)
python apiq.py outparams "^Face$"         # members with [out]/[in,out]
python apiq.py stats                      # per-typelib totals
```

`sig` is the one to reach for before writing any call — with `api.json` it prints direction and
optionality per parameter, which is what predicts marshaling errors:

```
Face.GetRange([in,out] SAFEARRAY(double)* MinRangePoint,
              [in,out] SAFEARRAY(double)* MaxRangePoint) -> void   [dispid 227]
  params : 2 (0 optional)
     1. MinRangePoint   SAFEARRAY(double)*   [in,out]
     2. MaxRangePoint   SAFEARRAY(double)*   [in,out]
```

## 4. `LiveProbe` — ask the RUNNING Solid Edge

Static metadata finds types the live object may not implement. This is step 4 of the
discovery loop: connect, walk a path, and dump the members the **live object** declares
(`IDispatch` → `ITypeInfo`).

```bash
cd LiveProbe && dotnet build -c Release

LiveProbe.exe                                     # identify the app, count documents
LiveProbe.exe --dump "ActiveDocument" --filter Style
LiveProbe.exe --new part --dump "Models"           # creates its OWN doc, closes unsaved
```

It never opens, saves or modifies a user document. Without `--new` it only reads.

What it brings along, and why those pieces matter:

- **`ComInfra.cs`** — `GetActiveObject` by P/Invoke (`Marshal.GetActiveObject` is gone in
  modern .NET), **with a timeout on its own thread** because that call has been measured
  hanging; `ComLive.Identify`/`Members` for live type info; and a correct
  **`IOleMessageFilter`** that retries on *both* rejection reasons.
- **`Recorder.cs`** — records every call with the signature used, the live type returned,
  out-param values, elapsed time and a **named HRESULT**. A `catch` that swallows the error
  destroys exactly the data you are collecting.

**`LiveProbe` deliberately has no ProgID fallback.** `Activator.CreateInstance(ProgID)`
does **not** attach to the open session — it starts a second, invisible instance, and then
everything "works" where the user cannot see it. See `references/connecting.md`.

---

## Requirements

- **.NET 10 SDK** (or adjust `TargetFramework`), building **x64** — SE 2026 is 64-bit only
  and a 32-bit build will not connect.
- **Python 3.8+** for `apiq.py` and `make-index.py` (standard library only).
- `ApiDump`, `apiq` and `make-index` need **no Solid Edge license and no running SE**.
  `LiveProbe` needs SE open.
