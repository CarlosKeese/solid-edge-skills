#!/usr/bin/env python3
"""apiq - query the Solid Edge API inventory.

Two sources, picked automatically:
  * api.json  (written by ApiDump, ~45 MB): full detail, with the direction of every parameter.
  * index/*.txt (shipped with the skill): answers with no build and no SE, in less detail -
    parameter count, DISPID, return type and the OUT mark, but not each parameter's name/type.
Without an api.json apiq uses the indexes and says so. api.json is looked up in this order:
--db, APIQ_DB, the inventory folder (SOLID_EDGE_COM_DATA, else ~/.solid-edge-com), the old
%LOCALAPPDATA%\\solid-edge-com, then inventory/ next to the skill. The inventory folder is outside
AppData on purpose: the Microsoft Store Python sees a virtualized AppData and misses a folder that
ApiDump (.NET) created there. `apiq --inventory-dir` prints it.
If index/version-diff.txt exists, members, types and constants that the older build it names
does not have are flagged (e.g. "[not in Solid Edge 2023]").
Measured project notes ('doc'): APIQ_PROJECT, or the first folder above the current one with docs/.

Commands:
  apiq type <regex>                 types whose name matches (interface, coclass, enum...)
  apiq members <Type>               every member of a type, with its signature
  apiq find <regex>                 members (of any type) whose name matches
  apiq sig <Type>.<Member>          detailed signature, with flags per parameter
  apiq doc <Type>.<Member>          sig + official description + the skill's measured notes + links
                                    (local page in docs/sdk and the Siemens page)
  apiq enum <regex>                 enums whose name matches, with their values
  apiq const <regex>                constants whose name matches (in any enum)
  apiq value <number>               which constants have this value (reverse lookup)
  apiq events                       coclasses and their event interfaces (api.json only)
  apiq outparams [<regex>]          members with an [out] / [in,out] parameter
  apiq stats                        totals per typelib

Flags: --lib <regex>  restrict to typelibs      --limit <n>  (default 60)
       --json         raw JSON output           --db <api.json>   --index <folder>
       --inventory-dir  only print the folder where api.json is expected

Standard library only (Python 3.8+).
"""
import json
import os
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
DEFAULT_INDEX = HERE / "index"


def default_db():
    """api.json outside the skill (the plugin cache is replaced on every update): the inventory
    folder, then the old %LOCALAPPDATA% default, then inventory/ next to the skill (old installs)."""
    candidates = [inventory_dir() / "api.json"]
    local = os.environ.get("LOCALAPPDATA")
    if local:   # the pre-2026.12.3 default; Microsoft Store Python may not see it (virtualized AppData)
        candidates.append(Path(local) / "solid-edge-com" / "api.json")
    candidates.append(HERE.parent / "inventory" / "api.json")
    return next((c for c in candidates if c.is_file()), candidates[0])


def inventory_dir():
    """Where ApiDump's api.json/typelibs.json live: SOLID_EDGE_COM_DATA, else ~/.solid-edge-com.
    Outside the skill (the plugin cache is replaced on update) and outside AppData: the Microsoft
    Store Python and pwsh see a virtualized AppData and miss folders other programs created there."""
    env = os.environ.get("SOLID_EDGE_COM_DATA")
    return Path(env).expanduser() if env else Path.home() / ".solid-edge-com"


def main(argv):
    if not argv or argv[0] in ("-h", "--help"):
        print(__doc__, file=sys.stderr)
        return 2
    if argv[:1] == ["--inventory-dir"]:
        print(inventory_dir())
        return 0

    opts ={"limit": 60, "json": False, "lib": None, "db": os.environ.get("APIQ_DB"), "index": None}
    positional = []
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in ("--limit", "--lib", "--db", "--index"):
            if i + 1 >= len(argv):
                print(f"apiq: missing value after {a}", file=sys.stderr)
                return 2
            i += 1
            value = argv[i]
            if a == "--limit":
                try:
                    opts["limit"] = int(value)
                except ValueError:
                    print(f"apiq: --limit wants an integer, got '{value}'", file=sys.stderr)
                    return 2
            elif a == "--lib":
                opts["lib"] = re.compile(value, re.I)
            else:
                opts[a[2:]] = value
        elif a == "--json":
            opts["json"] = True
        else:
            positional.append(a)
        i += 1

    if not positional:
        print(__doc__, file=sys.stderr)
        return 2
    command, arg = positional[0], " ".join(positional[1:])
    if command == "value":
        try:
            parse_int(arg)
        except ValueError:
            print(f"apiq: 'value' wants an integer (decimal or 0x...), got '{arg}'", file=sys.stderr)
            return 2

    index_dir = Path(opts["index"]) if opts["index"] else DEFAULT_INDEX
    versions = VersionDiff(index_dir)
    explicit_db = opts["db"] is not None
    db_path = Path(opts["db"]) if explicit_db else default_db()
    if opts["index"] is None and db_path.is_file():
        backend = JsonBackend(db_path, opts, versions)
    elif explicit_db and opts["index"] is None:
        print(f"apiq: api.json not found: {db_path}", file=sys.stderr)
        return 2
    else:
        if not (index_dir / "members.txt").is_file():
            print(f"apiq: no api.json ({db_path}) and no indexes in {index_dir}.", file=sys.stderr)
            return 2
        backend = IndexBackend(index_dir, opts, versions)
        source = f" - {backend.label}" if backend.label else ""
        print(f"# source: indexes in {index_dir}{source} (no api.json: no per-parameter name/type)", file=sys.stderr)

    handler = getattr(backend, "cmd_" + command, None)
    if handler is None:
        print(f"apiq: unknown command: {command}", file=sys.stderr)
        return 2
    if command in ("type", "members", "find", "sig", "doc", "enum", "const", "value") and not arg:
        print(f"apiq: '{command}' needs an argument.", file=sys.stderr)
        return 2
    return handler(arg) or 0


def parse_int(text):
    """A decimal integer or one with a prefix (0x...); '010' is 10, not an error."""
    text = text.strip()
    try:
        return int(text, 0)
    except ValueError:
        return int(text, 10)


def split_member(arg):
    """'Type.Member' -> ('Type', 'Member'), split at the FIRST dot: type names have none, while a
    member regex may ('Get.*'). A bare '*' means every member. Without a dot: ('', arg)."""
    type_part, dot, member_part = arg.partition(".")
    if not dot:
        return "", arg
    return type_part, (".*" if member_part == "*" else member_part)


def same_value(candidate, target):
    """COM constants show up as signed int32; also accept the unsigned equivalent
    (1216476310 is never negative, but igCylinder is - and a log may carry either form)."""
    try:
        c = int(candidate)
    except (TypeError, ValueError):
        return False
    return c == target or (c < 0 and c + 4294967296 == target) or (target < 0 and target + 4294967296 == c)


class VersionDiff:
    """index/version-diff.txt (make-index.py --compare): what this index's build has that an
    older build lacks (added), what only the older build has (removed), and shapes that changed.
    COM names are case-insensitive, so the keys are lower-case."""

    def __init__(self, folder):
        self.older, self.short = "", ""
        self.added = {"member": set(), "type": set(), "const": set()}
        self.removed = {"member": {}, "type": {}, "const": {}}
        self.changed = {}
        path = folder / "version-diff.txt"
        if not path.is_file():
            return
        with open(path, encoding="utf-8") as f:
            for line in f:
                if line.startswith("# older:"):
                    self.older = line[len("# older:"):].strip()
                    self.short = self.older.split(",")[0].strip()
                if line.startswith("#") or not line.strip():
                    continue
                p = line.rstrip("\n").split("\t")
                if len(p) < 3:
                    continue
                status, kind, name = p[0], p[1], p[2]
                if status == "added":
                    self.added.setdefault(kind, set()).add(name.lower())
                elif status == "removed":
                    self.removed.setdefault(kind, {})[name.lower()] = name
                elif status == "changed":
                    self.changed[(kind, name.lower())] = p[3] if len(p) > 3 else ""

    def member(self, type_name, member):
        """'' or a short note: absent in the older build / shape changed since it."""
        if not self.short:
            return ""
        if type_name.lower() in self.added["type"]:
            return f"not in {self.short}"
        return self._note("member", f"{type_name}.{member}".lower())

    def _note(self, kind, key):
        if not self.short:
            return ""
        if key in self.added[kind]:
            return f"not in {self.short}"
        if (kind, key) in self.changed:
            return f"differs in {self.short}: {self.changed[(kind, key)]}"
        return ""

    def type(self, name):
        return self._note("type", name.lower())

    def const(self, enum, name):
        """Constants are compared by NAME (unnamed __MIDL enums are renumbered by every build)."""
        return self._note("const", str(name).lower())

    @staticmethod
    def tag(note):
        return f"  [{note}]" if note else ""

    def removed_matching(self, kind, rx):
        """Names of the older build only, for a lookup that found nothing here."""
        return sorted(v for k, v in self.removed.get(kind, {}).items() if rx.search(v))

    def explain_missing(self, kind, rx):
        names = self.removed_matching(kind, rx)
        if names:
            shown = ", ".join(names[:8]) + (f" (+{len(names) - 8})" if len(names) > 8 else "")
            print(f"  exists only in {self.older}: {shown}  (see scripts/index/version-diff.txt)")


SIEMENS_SDK = "https://docs.sw.siemens.com/documentation/external/PL20211001099989437/en-US/api/"
SKILL_DIR = HERE.parent


def find_project_root():
    """The project whose measured notes 'doc' includes: APIQ_PROJECT, or the first folder above the
    current directory that has docs/MEMORIA_SOLID_EDGE_COM.md or docs/sdk/ (AutoEDM has both)."""
    env = os.environ.get("APIQ_PROJECT")
    if env:
        return Path(env).resolve()
    cwd = Path.cwd().resolve()
    for d in (cwd, *cwd.parents):
        if (d / "docs" / "MEMORIA_SOLID_EDGE_COM.md").is_file() or (d / "docs" / "sdk").is_dir():
            return d
    return SKILL_DIR


REPO_ROOT = find_project_root()
NOTE_FILES = [SKILL_DIR / "SKILL.md", *sorted((SKILL_DIR / "references").glob("*.md")),
              REPO_ROOT / "docs" / "MEMORIA_SOLID_EDGE_COM.md", REPO_ROOT / "docs" / "INTER-PART.md"]


def measured_notes(type_name, member):
    """Lines of the skill (and of the project's measured notes, if any) that cite Type.Member."""
    # qualified (Type.Member) on any line, or `Member` in backticks in a paragraph that cites the Type
    qualified = re.compile(rf"\b{re.escape(type_name)}\.{re.escape(member)}\b")
    bare = re.compile(rf"`{re.escape(member)}`")
    type_here = re.compile(rf"\b{re.escape(type_name)}\.|`{re.escape(type_name)}`")
    skip = re.compile(r"apiq(\.py)?\b")
    found = []
    for src in NOTE_FILES:
        if not src.is_file():
            continue
        try:
            shown = src.relative_to(REPO_ROOT).as_posix()
        except ValueError:
            shown = src.as_posix()
        section, block = "", []

        def flush():
            has_type = any(type_here.search(l) for _, l in block)
            for n, l in block:
                if not skip.search(l) and (qualified.search(l) or (has_type and bare.search(l))):
                    found.append((shown, n, section, re.sub(r"\s+", " ", l.strip())[:200]))
            block.clear()

        for n, line in enumerate(src.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
            if line.startswith("#") or not line.strip():
                flush()
                if line.startswith("#"):
                    section = line.lstrip("#").strip()
            else:
                block.append((n, line))
        flush()
    return found


class Backend:
    def __init__(self, opts, versions):
        self.opts = opts
        self.versions = versions

    def lookup(self, type_rx, member_rx):
        """[(lib, type, member)] - each backend knows how to find them."""
        raise NotImplementedError

    def cmd_sig(self, arg):
        raise NotImplementedError

    def cmd_doc(self, arg):
        """Signature + official description + measured notes + where to read more."""
        type_part, member_part = split_member(arg)
        if not type_part:
            print("apiq: 'doc' wants Type.Member (e.g. doc HoleData.BottomAngle)", file=sys.stderr)
            return 2
        self.cmd_sig(arg)
        if self.opts["json"]:
            return
        type_rx = re.compile(f"^(?:{type_part})$", re.I)
        member_rx = re.compile(f"^(?:{member_part})$", re.I)
        seen = set()
        for lib, t, m in self.lookup(type_rx, member_rx):
            if (t, m) in seen:
                continue
            seen.add((t, m))
            print(f"\n== {t}.{m}")
            notes = measured_notes(t, m)
            if notes:
                print("  measured notes (they win over the official description):")
                for f, n, sec, snip in notes[:15]:
                    print(f"    {f}:{n}  [{sec}]\n      {snip}")
                if len(notes) > 15:
                    print(f"    ... and {len(notes) - 15} more")
            else:
                print("  measured notes: none - behaviour not measured yet")
            page = REPO_ROOT / "docs" / "sdk" / lib / f"{t}.md"
            if page.is_file():
                print(f"  local SDK   : {page.relative_to(REPO_ROOT).as_posix()}#{m.lower()}")
            if not t.startswith("_"):
                print(f"  Siemens SDK : {SIEMENS_SDK}{lib}~{t}~{m}.html  (SE 2023 online: remarks, parameters, example)")
        if not seen:
            print("(nothing found)")

    def lib_ok(self, *names):
        rx = self.opts["lib"]
        return rx is None or any(n and rx.search(n) for n in names)

    def emit(self, rows, fmt):
        if self.opts["json"]:
            print(json.dumps(rows, indent=2, ensure_ascii=False))
            return
        limit = self.opts["limit"]
        for r in rows[:limit]:
            print(fmt(r) + VersionDiff.tag(r.get("versions")))
        if len(rows) > limit:
            print(f"... {len(rows) - limit} more (use --limit)")
        if not rows:
            print("(nothing found)")

    def emit_enums(self, rows):
        if self.opts["json"]:
            print(json.dumps(rows, indent=2, ensure_ascii=False))
            return
        limit = self.opts["limit"]
        for r in rows[:limit]:
            print(f"\nenum {r['name']}   ({r['lib']}, {len(r['values'])} values){VersionDiff.tag(r.get('versions'))}")
            for v in r["values"]:
                print(f"    {str(v['value']).rjust(12)}  {v['name']}{VersionDiff.tag(v.get('versions'))}")
        if len(rows) > limit:
            print(f"\n... {len(rows) - limit} more enums (use --limit)")
        if not rows:
            print("(nothing found)")

    def versioned(self, row, type_name, member):
        note = self.versions.member(type_name, member)
        if note:
            row["versions"] = note
        return row

    def versioned_const(self, row):
        note = self.versions.const(row["enum"], row["name"])
        if note:
            row["versions"] = note
        return row


class JsonBackend(Backend):
    """Full detail, from ApiDump's api.json."""

    def __init__(self, path, opts, versions):
        super().__init__(opts, versions)
        with open(path, encoding="utf-8-sig") as f:
            self.db = json.load(f)

    def lookup(self, type_rx, member_rx):
        return [(lib.get("name"), t["name"], m["name"]) for lib, t in self.types() if type_rx.search(t["name"])
                for m in (t.get("members") or []) + (t.get("vars") or []) if member_rx.search(m["name"])]

    def types(self):
        for lib in self.db.get("typelibs", []):
            if not self.lib_ok(lib.get("name"), lib.get("fileName")):
                continue
            for t in lib.get("types") or []:
                yield lib, t

    @staticmethod
    def signature(t, m):
        params = []
        for p in m.get("params") or []:
            flags = p.get("flags") or []
            direction = ",".join(f for f in ("in", "out") if f in flags) or "in"
            extra = []
            if "optional" in flags:
                extra.append("opt")
            if "retval" in flags:
                extra.append("retval")
            if "lcid" in flags:
                extra.append("lcid")
            if p.get("default") is not None:
                extra.append("=" + json.dumps(p["default"], ensure_ascii=False))
            tag = f"[{direction}{' ' + ' '.join(extra) if extra else ''}]"
            params.append(f"{tag} {p.get('type')} {p.get('name')}")
        ret = f"{m['effectiveReturns']} (retval)" if m.get("effectiveReturns") else m.get("returns")
        kind = "" if m.get("kind") == "method" else f"{m.get('kind')} "
        return f"{kind}{t['name']}.{m['name']}({', '.join(params)}) -> {ret}  [dispid {m.get('dispId')}]"

    def cmd_type(self, arg):
        rx = re.compile(arg, re.I)
        rows = []
        for lib, t in self.types():
            if not rx.search(t["name"]):
                continue
            row = {
                "lib": lib.get("name"), "file": lib.get("fileName"), "name": t["name"], "kind": t["kind"],
                "guid": t.get("guid"), "members": len(t.get("members") or []), "vars": len(t.get("vars") or []),
                "flags": t.get("flags"),
                "implements": [i["name"] + (f"[{','.join(i['flags'])}]" if i.get("flags") else "")
                               for i in t.get("implements") or []],
            }
            if self.versions.type(t["name"]):
                row["versions"] = self.versions.type(t["name"])
            rows.append(row)
        self.emit(rows, lambda r: f"{r['kind']:<14} {r['name']:<42} {r['members']:>5} members {r['vars']:>5} vars  "
                                  f"{r['lib']}{'  : ' + ', '.join(r['implements']) if r['implements'] else ''}")

    def cmd_members(self, arg):
        rx = re.compile(f"^(?:{arg})$", re.I)
        rows = []
        for lib, t in self.types():
            if not rx.search(t["name"]):
                continue
            for m in t.get("members") or []:
                rows.append(self.versioned({"lib": lib.get("name"), "type": t["name"], "member": m["name"],
                                            "kind": m.get("kind"), "sig": self.signature(t, m),
                                            "flags": m.get("flags"), "doc": m.get("doc")}, t["name"], m["name"]))
            for v in t.get("vars") or []:
                value = f" = {v['value']}" if v.get("value") is not None else ""
                rows.append({"lib": lib.get("name"), "type": t["name"], "member": v["name"],
                             "kind": f"var/{v.get('varKind')}",
                             "sig": f"{t['name']}.{v['name']} : {v.get('type')}{value}  [dispid {v.get('dispId')}]",
                             "flags": v.get("flags"), "doc": v.get("doc")})
        self.emit(rows, lambda r: r["sig"] + ("  {" + ",".join(r["flags"]) + "}" if r.get("flags") else ""))
        if not rows and not self.opts["json"]:
            self.versions.explain_missing("type", rx)

    def cmd_find(self, arg):
        rx = re.compile(arg, re.I)
        rows = []
        for lib, t in self.types():
            for m in t.get("members") or []:
                if rx.search(m["name"]):
                    rows.append(self.versioned({"lib": lib.get("name"), "type": t["name"], "kind": t["kind"],
                                                "member": m["name"], "sig": self.signature(t, m)}, t["name"], m["name"]))
        self.emit(rows, lambda r: f"{r['sig']}   ({r['lib']})")

    def cmd_sig(self, arg):
        type_part, member_part = split_member(arg)
        type_rx = re.compile(f"^(?:{type_part})$", re.I)
        member_rx = re.compile(f"^(?:{member_part})$", re.I)
        rows = []
        for lib, t in self.types():
            if not type_rx.search(t["name"]):
                continue
            for m in t.get("members") or []:
                if member_rx.search(m["name"]):
                    rows.append(self.versioned({"lib": lib.get("name"), "type": t["name"], **m,
                                                "signature": self.signature(t, m)}, t["name"], m["name"]))
        if self.opts["json"]:
            print(json.dumps(rows, indent=2, ensure_ascii=False))
            return
        for r in rows:
            params = r.get("params") or []
            print(f"\n{r['signature']}")
            print(f"  typelib     : {r['lib']}")
            print(f"  kind        : {r.get('kind')} ({r.get('funcKind')}, {r.get('callConv')}), "
                  f"vtbl offset {r.get('vtblOffset')}")
            if r.get("flags"):
                print(f"  flags       : {', '.join(r['flags'])}")
            if r.get("doc"):
                print(f"  doc         : {r['doc']}")
            effective = f"  (effective retval: {r['effectiveReturns']})" if r.get("effectiveReturns") else ""
            print(f"  returns     : {r.get('returns')}{effective}")
            print(f"  params      : {len(params)} ({r.get('optionalParams')} optional)")
            for n, p in enumerate(params, 1):
                default = f"  default={json.dumps(p['default'], ensure_ascii=False)}" if p.get("default") is not None else ""
                print(f"    {n:>2}. {str(p.get('name')):<24} {str(p.get('type')):<30} "
                      f"[{','.join(p.get('flags') or [])}]{default}")
            if r.get("versions"):
                print(f"  versions    : {r['versions']}")
        if not rows:
            print("(nothing found)")
            self.versions.explain_missing("member", re.compile(f"^(?:{type_part})\\.(?:{member_part})$", re.I))

    def cmd_enum(self, arg):
        rx = re.compile(arg, re.I)
        rows = []
        for lib, t in self.types():
            if t["kind"] == "enum" and rx.search(t["name"]):
                values = [self.versioned_const({"enum": t["name"], "name": v.get("name"), "value": v.get("value")})
                          for v in t.get("vars") or []]
                row = {"lib": lib.get("name"), "name": t["name"],
                       "values": [{k: v[k] for k in v if k != "enum"} for v in values]}
                if self.versions.type(t["name"]):
                    row["versions"] = self.versions.type(t["name"])
                rows.append(row)
        self.emit_enums(rows)

    def cmd_const(self, arg):
        rx = re.compile(arg, re.I)
        rows = []
        for lib, t in self.types():
            if t["kind"] != "enum":
                continue
            for v in t.get("vars") or []:
                if rx.search(v.get("name") or ""):
                    rows.append(self.versioned_const({"lib": lib.get("name"), "enum": t["name"], "name": v["name"],
                                                      "value": v.get("value")}))
        self.emit(rows, lambda r: f"{str(r['value']).rjust(12)}  {r['name']:<42} {r['enum']}   ({r['lib']})")

    def cmd_value(self, arg):
        target = parse_int(arg)
        rows = []
        for lib, t in self.types():
            if t["kind"] != "enum":
                continue
            for v in t.get("vars") or []:
                if same_value(v.get("value"), target):
                    rows.append(self.versioned_const({"lib": lib.get("name"), "enum": t["name"], "name": v["name"],
                                                      "value": v.get("value")}))
        self.emit(rows, lambda r: f"{r['name']:<44} {r['enum']:<40} ({r['lib']})")

    def cmd_events(self, arg):
        rows = []
        for lib, t in self.types():
            sources = [i for i in t.get("implements") or [] if "source" in (i.get("flags") or [])]
            if sources:
                rows.append({"lib": lib.get("name"), "coclass": t["name"], "kind": t["kind"],
                             "events": [s["name"] for s in sources]})
        self.emit(rows, lambda r: f"{r['coclass']:<40} -> {', '.join(r['events'])}   ({r['lib']})")

    def cmd_outparams(self, arg):
        rx = re.compile(arg, re.I) if arg else None
        rows = []
        for lib, t in self.types():
            if rx and not rx.search(t["name"]):
                continue
            for m in t.get("members") or []:
                # a [retval] is the return value, not an out-parameter
                outs = [p for p in m.get("params") or []
                        if "out" in (p.get("flags") or []) and "retval" not in (p.get("flags") or [])]
                if outs:
                    rows.append(self.versioned({"lib": lib.get("name"), "type": t["name"], "member": m["name"],
                                                "outs": [f"{p.get('name')}:{p.get('type')}[{','.join(p['flags'])}]"
                                                         for p in outs],
                                                "sig": self.signature(t, m)}, t["name"], m["name"]))
        self.emit(rows, lambda r: f"{r['type']}.{r['member']}  <-  {'  '.join(r['outs'])}")

    def cmd_stats(self, arg):
        rows = []
        for lib in self.db.get("typelibs", []):
            types = lib.get("types") or []
            rows.append({
                "file": lib.get("fileName"), "name": lib.get("name"), "libid": lib.get("libid"),
                "version": f"{lib.get('major')}.{lib.get('minor')}", "types": len(types),
                "interfaces": sum(1 for t in types if t["kind"] in ("interface", "dispinterface")),
                "coclasses": sum(1 for t in types if t["kind"] == "coclass"),
                "enums": sum(1 for t in types if t["kind"] == "enum"),
                "members": sum(len(t.get("members") or []) for t in types),
                "error": lib.get("error"),
            })
        if self.opts["json"]:
            print(json.dumps({"solidEdge": self.db.get("solidEdge"), "totals": self.db.get("totals"),
                              "typelibs": rows}, indent=2, ensure_ascii=False))
            return
        if self.db.get("solidEdge"):
            print(f"solid edge: {json.dumps(self.db['solidEdge'], ensure_ascii=False)}")
        print(f"totals: {json.dumps(self.db.get('totals'), ensure_ascii=False)}\n")
        print("file".ljust(28) + "typelib".ljust(28) + "types  itf  cocl  enum  members")
        for r in rows:
            print(str(r["file"]).ljust(28) + str(r["name"] or "-").ljust(28) + f"{r['types']:>5}{r['interfaces']:>5}"
                  f"{r['coclasses']:>6}{r['enums']:>6}{r['members']:>9}" + (f"   ERROR: {r['error']}" if r["error"] else ""))


class IndexBackend(Backend):
    """Quick answers from index/{types,members,enums}.txt (see make-index.py).

    The index leaves out the dual _I...Auto interfaces, merges propget/propput into one line and
    does not keep each parameter's name/type - for that you need api.json."""

    def __init__(self, folder, opts, versions):
        super().__init__(opts, versions)
        self.folder = folder
        self.label = ""
        with open(folder / "members.txt", encoding="utf-8") as f:
            for line in f:
                if not line.startswith("#"):
                    break
                if line.startswith("# source:"):
                    self.label = line[len("# source:"):].strip()

    def lookup(self, type_rx, member_rx):
        return [(m["lib"], m["type"], m["member"]) for m in self.members()
                if type_rx.search(m["type"]) and member_rx.search(m["member"])]

    def rows(self, name, columns):
        with open(self.folder / name, encoding="utf-8") as f:
            for line in f:
                if line.startswith("#") or not line.strip():
                    continue
                parts = line.rstrip("\n").split("\t")
                if len(parts) >= columns:
                    yield parts

    def members(self):
        for p in self.rows("members.txt", 6):
            type_name, _, member = p[0].partition(".")
            if self.lib_ok(p[5]):
                yield {"type": type_name, "member": member, "kind": p[1], "params": int(p[2].rstrip("p") or 0),
                       "dispId": p[3].lstrip("d"), "returns": p[4], "lib": p[5], "out": len(p) > 6 and p[6] == "OUT"}

    def enums(self):
        for p in self.rows("enums.txt", 4):
            if self.lib_ok(*p[3].split("+")):
                yield {"value": p[0].strip(), "name": p[1], "enum": p[2], "lib": p[3]}

    @staticmethod
    def line(m):
        out = "   OUT: has [out]/[in,out]" if m["out"] else ""
        kind = "" if m["kind"] == "method" else f"{m['kind']} "
        return f"{kind}{m['type']}.{m['member']}({m['params']} params) -> {m['returns']}  [dispid {m['dispId']}]{out}"

    def cmd_type(self, arg):
        rx = re.compile(arg, re.I)
        rows = []
        for p in self.rows("types.txt", 5):
            if rx.search(p[1]) and self.lib_ok(p[2]):
                row = {"kind": p[0], "name": p[1], "lib": p[2], "members": int(p[3].rstrip("m")),
                       "vars": int(p[4].rstrip("v")), "guid": p[5] if len(p) > 5 else None}
                if self.versions.type(p[1]):
                    row["versions"] = self.versions.type(p[1])
                rows.append(row)
        self.emit(rows, lambda r: f"{r['kind']:<14} {r['name']:<42} {r['members']:>5} members {r['vars']:>5} vars  {r['lib']}")
        if not rows and not self.opts["json"]:
            self.versions.explain_missing("type", rx)

    def cmd_members(self, arg):
        rx = re.compile(f"^(?:{arg})$", re.I)
        rows = [self.versioned(dict(m, sig=self.line(m)), m["type"], m["member"])
                for m in self.members() if rx.search(m["type"])]
        self.emit(rows, lambda r: f"{r['sig']}   ({r['lib']})")
        if not rows and not self.opts["json"]:
            self.versions.explain_missing("type", rx)

    def cmd_find(self, arg):
        rx = re.compile(arg, re.I)
        rows = [self.versioned(dict(m, sig=self.line(m)), m["type"], m["member"])
                for m in self.members() if rx.search(m["member"])]
        self.emit(rows, lambda r: f"{r['sig']}   ({r['lib']})")

    def cmd_sig(self, arg):
        type_part, member_part = split_member(arg)
        type_rx = re.compile(f"^(?:{type_part})$", re.I)
        member_rx = re.compile(f"^(?:{member_part})$", re.I)
        rows = [self.versioned(dict(m, sig=self.line(m)), m["type"], m["member"]) for m in self.members()
                if type_rx.search(m["type"]) and member_rx.search(m["member"])]
        if self.opts["json"]:
            print(json.dumps(rows, indent=2, ensure_ascii=False))
            return
        for r in rows:
            print(f"\n{r['sig']}")
            print(f"  typelib     : {r['lib']}")
            print(f"  kind        : {r['kind']}")
            print(f"  returns     : {r['returns']}")
            print(f"  params      : {r['params']}" +
                  ("  - at least one is [out] or [in,out] (see references/com-rules.md)" if r["out"] else ""))
            if r.get("versions"):
                print(f"  versions    : {r['versions']}")
        if rows:
            print("\n(index: no per-parameter name, type or direction - build api.json with ApiDump for the detail)")
        else:
            print("(nothing found - the index leaves out the dual _I...Auto interfaces)")
            self.versions.explain_missing("member", re.compile(f"^(?:{type_part})\\.(?:{member_part})$", re.I))

    def grouped_enums(self, keep):
        groups = {}
        for e in self.enums():
            if keep(e):
                value = {"name": e["name"], "value": int(e["value"])}
                note = self.versions.const(e["enum"], e["name"])
                if note:
                    value["versions"] = note
                groups.setdefault((e["enum"], e["lib"]), []).append(value)
        rows = []
        for (name, lib), values in groups.items():
            row = {"lib": lib, "name": name, "values": values}
            if self.versions.type(name):
                row["versions"] = self.versions.type(name)
            rows.append(row)
        return rows

    def cmd_enum(self, arg):
        rx = re.compile(arg, re.I)
        self.emit_enums(self.grouped_enums(lambda e: rx.search(e["enum"])))

    def cmd_const(self, arg):
        rx = re.compile(arg, re.I)
        rows = [self.versioned_const(e) for e in self.enums() if rx.search(e["name"])]
        self.emit(rows, lambda r: f"{r['value'].rjust(12)}  {r['name']:<42} {r['enum']}   ({r['lib']})")

    def cmd_value(self, arg):
        target = parse_int(arg)
        rows = [self.versioned_const(e) for e in self.enums() if same_value(e["value"], target)]
        self.emit(rows, lambda r: f"{r['name']:<44} {r['enum']:<40} ({r['lib']})")

    def cmd_events(self, arg):
        print("apiq: 'events' needs api.json (the index does not keep the event interfaces).", file=sys.stderr)
        return 2

    def cmd_outparams(self, arg):
        rx = re.compile(arg, re.I) if arg else None
        rows = [self.versioned(dict(m, sig=self.line(m)), m["type"], m["member"])
                for m in self.members() if m["out"] and (rx is None or rx.search(m["type"]))]
        self.emit(rows, lambda r: f"{r['sig']}   ({r['lib']})")

    def cmd_stats(self, arg):
        stats = {}

        def bump(lib, key):
            stats.setdefault(lib, {"types": 0, "enums": 0, "members": 0})[key] += 1

        for p in self.rows("types.txt", 5):
            if self.lib_ok(p[2]):
                bump(p[2], "types")
                if p[0] == "enum":
                    bump(p[2], "enums")
        for m in self.members():
            bump(m["lib"], "members")
        rows = [dict(name=lib, **counts) for lib, counts in stats.items()]
        if self.opts["json"]:
            print(json.dumps(rows, indent=2, ensure_ascii=False))
            return
        if self.label:
            print(f"source: {self.label}")
        if self.versions.older:
            print(f"compared with: {self.versions.older} (scripts/index/version-diff.txt)\n")
        print("typelib".ljust(32) + "types  enum  members (without the dual _I...Auto)")
        for r in rows:
            print(str(r["name"]).ljust(32) + f"{r['types']:>5}{r['enums']:>6}{r['members']:>9}")


if __name__ == "__main__":
    # The Windows console is not always UTF-8; without this an accent in a 'doc' breaks print.
    for stream in (sys.stdout, sys.stderr):
        reconfigure = getattr(stream, "reconfigure", None)
        if reconfigure:
            try:
                reconfigure(encoding="utf-8", errors="replace")
            except ValueError:
                pass
    try:
        sys.exit(main(sys.argv[1:]))
    except BrokenPipeError:
        sys.exit(0)
    except re.error as e:
        print(f"apiq: invalid regular expression: {e} (patterns are regular expressions: '.*Angle', not '*Angle')",
              file=sys.stderr)
        sys.exit(2)
