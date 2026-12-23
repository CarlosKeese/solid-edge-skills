#!/usr/bin/env python3
"""make-index.py - build GREP-able indexes from ApiDump's api.json.

api.json runs ~45 MB: it fits neither a context window nor a skill bundle. These indexes are
plain text, one line per item, meant for `grep` (or `apiq.py`) - never for reading whole.

Three deliberate compactions, so the index fits a skill bundle:
  1. The dual `_I...Auto` interfaces are left OUT of members.txt. They are the same API as
     the public interface of the same name, only with HRESULT + [retval] + [lcid] spelled
     out - they would double the file and add nothing for an IDispatch caller.
  2. propget + propput of one property become ONE line (`prop r`, `w` or `rw`).
  3. Identical constants repeated in several typelibs collapse into one line, with the
     typelibs joined by "+". When the VALUE differs between typelibs the lines stay
     SEPARATE - that is exactly the conflict (ApplicationGlobalConstants, DocumentStatus)
     that has to stay visible.

Parameter counts are what a caller passes: [retval] and [lcid] parameters are not counted,
and OUT marks a real [out] / [in,out] parameter (a [retval] is the return value, not an out
parameter).

For the full detail (direction per parameter, defaults, vtable offset) query api.json with
`apiq.py`.

Usage:
  python make-index.py [--api api.json] [--out index] [--label TEXT]
      Build members.txt, enums.txt and types.txt. --label names the build in the headers
      (default: the Solid Edge build ApiDump recorded in api.json, if any).
  python make-index.py --compare INDEX OLDER_INDEX [--older-label TEXT]
      Write INDEX/version-diff.txt: what INDEX has that OLDER_INDEX (another build, same
      format) lacks, what only OLDER_INDEX has, and members whose shape changed. apiq.py reads
      it to flag members that do not exist in the older build.

Standard library only (Python 3.8+).
"""
import json
import sys
from pathlib import Path

TAB = "\t"
PLUMBING = {"QueryInterface", "AddRef", "Release", "GetTypeInfoCount", "GetTypeInfo", "GetIDsOfNames", "Invoke"}
HIDDEN_PARAM_FLAGS = {"retval", "lcid"}   # the caller never passes these


def text(value):
    """How a value appears in the index: integers and strings raw, anything else as JSON (true/null)."""
    if isinstance(value, str):
        return value
    if isinstance(value, float) and value.is_integer():
        return str(int(value))
    return json.dumps(value, ensure_ascii=False)


def first(*values):
    """The first value that is not None (JavaScript's `??`)."""
    for v in values:
        if v is not None:
            return v
    return None


def source_label(db):
    """'SE <product> build <build>, language <lcid>' from the block ApiDump records, if present."""
    se = db.get("solidEdge") or {}
    parts = [se.get("product"), f"build {se['build']}" if se.get("build") else None,
             f"language {se['language']}" if se.get("language") else None]
    label = ", ".join(p for p in parts if p)
    stamp = db.get("generatedAtUtc")
    return f"{label} (dumped {stamp[:10]})" if label and stamp else (label or (f"dumped {stamp[:10]}" if stamp else ""))


def build(api, out, label):
    with open(api, encoding="utf-8-sig") as f:
        db = json.load(f)
    out.mkdir(parents=True, exist_ok=True)
    label = label or source_label(db) or "unknown build"

    enum_map = {}      # (value, name, enum) -> record; dicts keep insertion order
    members = []
    types = []

    for lib in db.get("typelibs", []):
        lib_name = str(first(lib.get("name"), lib.get("fileName"), "?"))

        def member_line(type_name, member_name, kind, m):
            ret = first(m.get("effectiveReturns"), m.get("returns"), "?")
            params = m.get("params") or []
            visible = [p for p in params if not HIDDEN_PARAM_FLAGS & set(p.get("flags") or [])]
            # OUT flags what predicts marshaling errors: a real [out] or [in,out] parameter
            has_out = any("out" in (p.get("flags") or []) for p in visible)
            return TAB.join([f"{type_name}.{member_name}", kind, f"{len(visible)}p", f"d{text(m.get('dispId'))}",
                             text(ret), lib_name]) + (TAB + "OUT" if has_out else "")

        for t in lib.get("types") or []:
            types.append(TAB.join([t["kind"], t["name"], lib_name, f"{len(t.get('members') or [])}m",
                                   f"{len(t.get('vars') or [])}v", t.get("guid") or ""]).rstrip())

            if t["kind"] == "enum":
                for v in t.get("vars") or []:
                    key = (text(v.get("value")), v.get("name"), t["name"])
                    prev = enum_map.get(key)
                    if prev:
                        if lib_name not in prev["libs"]:
                            prev["libs"].append(lib_name)
                    else:
                        enum_map[key] = {"value": key[0], "name": v.get("name"), "enum": t["name"], "libs": [lib_name]}
                continue

            if t["name"].startswith("_I") and t["name"].endswith("Auto"):
                continue   # dual: see the top of this file

            props = {}     # name -> {r, w, ref}
            for m in t.get("members") or []:
                if m["name"] in PLUMBING:
                    continue
                if m.get("kind") in ("propget", "propput", "propputref"):
                    e = props.setdefault(m["name"], {"r": False, "w": False, "ref": m})
                    if m["kind"] == "propget":
                        e["r"], e["ref"] = True, m
                    else:
                        e["w"] = True
                    continue
                members.append(member_line(t["name"], m["name"], "method", m))

            for name, e in props.items():
                members.append(member_line(t["name"], name, "prop " + ("r" if e["r"] else "") + ("w" if e["w"] else ""),
                                           e["ref"]))

    enum_lines = [TAB.join([e["value"].rjust(12), text(e["name"]), e["enum"], "+".join(e["libs"])])
                  for e in enum_map.values()]

    source = f"# source: {label}"
    files = {
        "enums.txt": [
            source,
            "# Solid Edge enum constants.  VALUE <tab> NAME <tab> ENUM <tab> TYPELIBS",
            "# Several typelibs joined by '+' = same constant, same value.",
            "# The same NAME on separate lines with different values = a REAL CONFLICT; the typelib decides.",
            "#   grep -P '\\tigFeatureOK\\t' enums.txt       -> by name",
            "#   grep -P '^ +1216476310\\t' enums.txt        -> REVERSE lookup by value",
            *enum_lines,
        ],
        "members.txt": [
            source,
            "# Members.  TYPE.MEMBER <tab> kind <tab> Nparams <tab> dDISPID <tab> return <tab> typelib [<tab>OUT]",
            "# kind = method | prop r | prop w | prop rw",
            "# Nparams = parameters the caller passes ([retval] and [lcid] are not counted)",
            "# OUT  = has an [out]/[in,out] parameter -> marshaling hazard (see references/com-rules.md)",
            "# The dual _I...Auto interfaces are NOT included (they duplicate the public ones).",
            "#   grep -P '^Face\\.' members.txt        |   grep -P 'OUT$' members.txt",
            *members,
        ],
        "types.txt": [
            source,
            "# Types.  kind <tab> NAME <tab> typelib <tab> Nmembers <tab> Nvars [<tab> guid]",
            *types,
        ],
    }

    for name, lines in files.items():
        path = out / name
        data = ("\n".join(lines) + "\n").encode("utf-8")
        path.write_bytes(data)    # bytes: always LF line endings, also on Windows
        items = sum(1 for line in lines if not line.startswith("#"))
        print(f"{str(path):<42} {items:>6} lines  {round(len(data) / 1024):>6} KB")
    return 0


def read_index(folder):
    """(label, members {Type.Member: (kind, Nparams, return, OUT)}, types {name}, consts {NAME: {(ENUM, value)}})."""
    label, members, types, consts = "", {}, set(), {}

    def rows(name):
        nonlocal label
        with open(folder / name, encoding="utf-8") as f:
            for line in f:
                if line.startswith("# source:") and not label:
                    label = line[len("# source:"):].strip()
                if line.startswith("#") or not line.strip():
                    continue
                yield line.rstrip("\n").split(TAB)

    for p in rows("members.txt"):
        if len(p) >= 6:
            members[p[0]] = (p[1], p[2], p[4], len(p) > 6 and p[6] == "OUT")
    for p in rows("types.txt"):
        if len(p) >= 2 and not p[1].startswith(ANONYMOUS):
            types.add(p[1])
    for p in rows("enums.txt"):
        if len(p) >= 3:
            consts.setdefault(p[1], set()).add((p[2], p[0].strip()))
    return label, members, types, consts


ANONYMOUS = "__MIDL"   # unnamed enums get a MIDL name that is renumbered from build to build


def const_shape(pairs):
    """'ENUM=value, ...' with the MIDL enum names folded, so a renumbered unnamed enum is no change."""
    return ", ".join(sorted({f"{'(unnamed enum)' if e.startswith(ANONYMOUS) else e}={v}" for e, v in pairs}))


def compare(new_dir, old_dir, older_label):
    new_label, nm, nt, nc = read_index(new_dir)
    old_label, om, ot, oc = read_index(old_dir)
    older_label = older_label or old_label or str(old_dir)

    def shape(s):
        kind, n, ret, out = s
        return f"{kind} {n} -> {ret}{' OUT' if out else ''}"

    def fold(names):
        """COM names are case-insensitive: key by lower case, keep the spelling."""
        return {n.lower(): n for n in names}

    lines = [
        f"# source: {new_label or new_dir}",
        f"# older: {older_label}",
        "# What this index has that the OLDER build lacks, and the reverse.  STATUS <tab> KIND <tab> NAME [<tab> DETAIL]",
        "# STATUS: added = exists here, NOT in the older build | removed = exists only in the older build |",
        "#         changed = exists in both, different shape or spelling (DETAIL: older -> this)",
        "# KIND: member (Type.Member) | type | const (constant NAME; DETAIL gives ENUM=value). Names compare",
        "#       case-insensitively, as COM does; a spelling change still matters to early binding (.NET interop",
        "#       type names are case-sensitive). Unnamed (__MIDL...) enums are renumbered by every build: ignored.",
        "# Written by make-index.py --compare; read by apiq.py, which flags 'added' items as absent in the older build.",
    ]
    where = {"type": lambda name, side: "", "member": lambda name, side: "",
             "const": lambda name, side: const_shape((nc if side == "new" else oc)[name])}
    for kind, new, old, detail in (("type", fold(nt), fold(ot), None),
                                   ("member", fold(nm), fold(om), lambda o, n: (shape(om[o]), shape(nm[n]))),
                                   ("const", fold(nc), fold(oc), lambda o, n: (const_shape(oc[o]), const_shape(nc[n])))):
        lines += [TAB.join(filter(None, ["added", kind, new[k], where[kind](new[k], "new")]))
                  for k in sorted(set(new) - set(old))]
        lines += [TAB.join(filter(None, ["removed", kind, old[k], where[kind](old[k], "old")]))
                  for k in sorted(set(old) - set(new))]
        for k in sorted(set(new) & set(old)):
            o, n = old[k], new[k]
            # spelling matters only for type names (early binding); members and constants go through IDispatch
            notes = [f"spelling {o} -> {n}"] if o != n and kind == "type" else []
            if detail:
                before, after = detail(o, n)
                if before != after:
                    notes.append(f"{before}  ->  {after}")
            if notes:
                lines.append(TAB.join(["changed", kind, n, "; ".join(notes)]))
    path = new_dir / "version-diff.txt"
    path.write_bytes(("\n".join(lines) + "\n").encode("utf-8"))
    counts = {}
    for line in lines:
        if not line.startswith("#"):
            status, kind = line.split(TAB)[:2]
            counts[f"{status} {kind}"] = counts.get(f"{status} {kind}", 0) + 1
    print(f"{path}: " + ", ".join(f"{k} {v}" for k, v in sorted(counts.items())))
    return 0


def main(argv):
    here = Path(__file__).resolve().parent
    api, out, label = Path("api.json"), here / "index", None
    compare_dirs, older_label = None, None
    i = 0
    try:
        while i < len(argv):
            a = argv[i]
            if a in ("-h", "--help"):
                print(__doc__)
                return 0
            if a == "--compare":
                compare_dirs = (Path(argv[i + 1]), Path(argv[i + 2]))
                i += 3
            elif a in ("--api", "--out", "--label", "--older-label"):
                value = argv[i + 1]
                if a == "--api":
                    api = Path(value)
                elif a == "--out":
                    out = Path(value)
                elif a == "--label":
                    label = value
                else:
                    older_label = value
                i += 2
            else:
                print(f"make-index: unknown argument '{a}'\n\n{__doc__}", file=sys.stderr)
                return 2
    except IndexError:
        print(f"make-index: missing value after '{argv[i]}'", file=sys.stderr)
        return 2

    if compare_dirs:
        for d in compare_dirs:
            if not (d / "members.txt").is_file():
                print(f"make-index: no members.txt in {d}", file=sys.stderr)
                return 2
        return compare(*compare_dirs, older_label)
    if not api.is_file():
        print(f"make-index: api.json not found: {api} (build it with ApiDump, see scripts/README.md)", file=sys.stderr)
        return 2
    return build(api, out, label)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
