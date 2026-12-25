"""build_sdk - write a browsable local SDK (Markdown) from the api.json of ApiDump.

One page per object, enum and typelib of YOUR install, in ~/.solid-edge-com/sdk (next to api.json; the
folder follows SOLID_EDGE_COM_DATA). Descriptions of types, members and constants are the helpstrings
Siemens embeds in the typelib - the same text as the "Description" field of the online SDK. What the
typelib does NOT carry (parameter descriptions, Remarks, examples) stays behind the link to the official
page of each member.

Each member also gets the MEASURED NOTES: the lines of these skills that cite `Type.Member`, plus those of
a project (--project, or APIQ_PROJECT): docs/MEMORIA_SOLID_EDGE_COM.md and docs/INTER-PART.md.

The pages are machine-generated and hold Siemens' text: never commit them. Page labels are in Portuguese.

    python build_sdk.py [--db <api.json>] [--out <folder>] [--project <folder>]

build-sdk.ps1 runs ApiDump and then this. Standard library only (Python 3.8+).
"""
import argparse
import json
import os
import re
import shutil
import sys
from collections import defaultdict
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))   # with -I the script folder is not on the path
from apiq import SIEMENS_SDK as SIEMENS, inventory_dir  # noqa: E402

SKILL = HERE.parent
SKILL_URL = "https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/solid-edge-com/skills/solid-edge-com/"
PLUGINS_URL = "https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/"
TITLE = "# SDK local do Solid Edge (gerado)"
# In a clone the skill sits in plugins/<plugin>/skills/<plugin>, with its siblings (draft, mold, mesh, add-in,
# motion) alongside; they have measured notes too. The installed copy of the plugin does not have them.
FAMILY = SKILL.parents[2] if SKILL.parent.name == "skills" and SKILL.parents[2].name == "plugins" else None


def note_sources(project):
    """Files with measured notes: this skill, its siblings (clone only) and the project."""
    sources = [SKILL / "SKILL.md", *sorted((SKILL / "references").glob("*.md"))]
    if FAMILY:
        sources += sorted(p for p in FAMILY.glob("*/skills/*/references/*.md") if SKILL not in p.parents)
    if project:
        sources += [project / "docs" / "MEMORIA_SOLID_EDGE_COM.md", project / "docs" / "INTER-PART.md"]
    return sources


def note_ref(src, project):
    """(text, link) of a note's source: project files by file URI, skill files on GitHub."""
    if project and project in src.parents:
        return src.relative_to(project).as_posix(), src.as_uri()
    if SKILL in src.parents:
        rel = src.relative_to(SKILL).as_posix()
        return "solid-edge-com/" + rel, SKILL_URL + rel
    rel = src.relative_to(FAMILY).as_posix()          # <plugin>/skills/<plugin>/references/x.md
    parts = rel.split("/")
    return parts[0] + "/" + "/".join(parts[3:]), PLUGINS_URL + rel


def clear_output(out):
    """Empty the output folder (not the folder itself: a terminal may be in it). Refuses a folder that
    holds anything but an earlier SDK, so a wrong --out cannot wipe someone's files."""
    out.mkdir(parents=True, exist_ok=True)
    children = list(out.iterdir())
    if not children:
        return
    readme = out / "README.md"
    if not readme.is_file() or not readme.read_text(encoding="utf-8", errors="replace").startswith(TITLE):
        sys.exit(f"build_sdk: {out} is not empty and is not an earlier SDK - choose another --out.")
    # README last: if a page is locked midway, the next run still recognizes the folder
    for child in sorted(children, key=lambda c: c == readme):
        if child.is_dir():
            shutil.rmtree(child)
        else:
            child.unlink()


KIND_PT = {"interface": "interface", "dispinterface": "objeto (dispinterface)", "coclass": "coclass",
           "enum": "enum", "record": "estrutura", "module": "modulo", "alias": "typedef", "union": "union"}


def md(text):
    return (text or "").replace("|", "\\|").replace("\r", " ").replace("\n", " ").strip()


def safe(name):
    return re.sub(r'[<>:"/\\|?*]', "_", name)


def signature(t, m):
    params = []
    for p in m.get("params") or []:
        flags = p.get("flags") or []
        direction = ",".join(f for f in ("in", "out") if f in flags) or "in"
        extra = [x for x, f in (("opt", "optional"), ("retval", "retval"), ("lcid", "lcid")) if f in flags]
        if p.get("default") is not None:
            extra.append("=" + json.dumps(p["default"], ensure_ascii=False))
        tag = f"[{direction}{' ' + ' '.join(extra) if extra else ''}]"
        params.append(f"{tag} {p.get('type')} {p.get('name')}")
    ret = m.get("effectiveReturns") or m.get("returns")
    return f"{t['name']}.{m['name']}({', '.join(params)}) -> {ret}"


QUALIFIED = re.compile(r"\b([A-Z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)\b")
BARE = re.compile(r"`([A-Za-z_][A-Za-z0-9_]*)`")
SKIP_LINE = re.compile(r"apiq(\.py)?\b")   # command examples are not measured notes


def paragraph_mentions(lines, members_of):
    """For each line of a paragraph: the (Type, Member) pairs it cites - qualified (`Type.Member`), or just
    `Member` in backticks when the paragraph cites the Type (e.g. 'HoleData.ThreadTaperAngle ...;
    `BottomAngle` is degrees')."""
    types_here = set()
    for line in lines:
        types_here |= {tn for tn, _ in QUALIFIED.findall(line) if tn in members_of}
        types_here |= {tok for tok in BARE.findall(line) if tok in members_of}
    for line in lines:
        hits = {(tn, mn) for tn, mn in QUALIFIED.findall(line) if tn in members_of}
        for tok in BARE.findall(line):
            hits |= {(tn, tok) for tn in types_here if tok in members_of[tn]}
        yield line, hits


def iter_notes(src, members_of):
    """[(line, section, snippet, {(Type, Member)})] of a notes file."""
    section, block, out = "", [], []

    def flush():
        for (n, sec, line), (_, hits) in zip(block, paragraph_mentions([b[2] for b in block], members_of)):
            if hits and not SKIP_LINE.search(line):
                out.append((n, sec, re.sub(r"\s+", " ", line.strip())[:220], hits))
        block.clear()

    for n, line in enumerate(src.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
        if line.startswith("#"):
            flush()
            section = line.lstrip("#").strip()
        elif not line.strip():
            flush()
        else:
            block.append((n, section, line))
    flush()
    return out


def collect_notes(members_of, project):
    """(Type, Member) -> [((text, link), line, section, snippet)]"""
    notes = defaultdict(list)
    for src in note_sources(project):
        if not src.exists():
            continue
        for n, sec, snippet, hits in iter_notes(src, members_of):
            for key in hits:
                notes[key].append((note_ref(src, project), n, sec, snippet))
    return notes


def merge_members(members):
    """Merge propget/propput/propputref of the same name into one entry, in typelib order."""
    order, by = [], {}
    for m in members:
        key = m["name"]
        if key not in by:
            by[key] = {"name": key, "variants": []}
            order.append(key)
        by[key]["variants"].append(m)
    out = []
    for key in order:
        e = by[key]
        kinds = {v.get("kind") for v in e["variants"]}
        if kinds <= {"method"}:
            e["label"] = "metodo"
        else:
            rw = []
            if "propget" in kinds:
                rw.append("leitura")
            if kinds & {"propput", "propputref"}:
                rw.append("escrita")
            e["label"] = "propriedade (" + "/".join(rw) + ")"
        e["doc"] = next((v.get("doc") for v in e["variants"] if v.get("doc")), None)
        out.append(e)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--db", default=str(inventory_dir() / "api.json"))
    ap.add_argument("--out", default=str(inventory_dir() / "sdk"))
    ap.add_argument("--project", default=os.environ.get("APIQ_PROJECT"))
    args = ap.parse_args()
    db_path, out = Path(args.db), Path(args.out)
    project = Path(args.project).resolve() if args.project else None
    if project and not project.is_dir():
        sys.exit(f"build_sdk: project folder not found: {project}")
    if not db_path.exists():
        sys.exit(f"build_sdk: {db_path} not found - run build-sdk.ps1 first (it runs ApiDump).")
    db = json.loads(db_path.read_text(encoding="utf-8-sig"))

    # the same typelib may come from the .tlb and from a .dll that embeds it: merge by name, no repeated types
    merged = {}
    for l in db.get("typelibs", []):
        if not l.get("types"):
            continue
        if l["name"] not in merged:
            merged[l["name"]] = dict(l, types=list(l["types"]))
            continue
        m = merged[l["name"]]
        have = {t["name"] for t in m["types"]}
        m["types"] += [t for t in l["types"] if t["name"] not in have]
        m["fileName"] += " + " + l["fileName"]
    libs = list(merged.values())
    members_of = defaultdict(set)
    for l in libs:
        for t in l["types"]:
            members_of[t["name"]] |= {m["name"] for m in (t.get("members") or []) + (t.get("vars") or [])}
    notes = collect_notes(members_of, project)

    # who implements / inherits from whom (to go from _IFooAuto to Foo and back)
    implemented_by = defaultdict(set)
    for l in libs:
        for t in l["types"]:
            for i in t.get("implements") or []:
                implemented_by[i["name"]].add(t["name"])
    where = {}
    for l in libs:
        for t in l["types"]:
            where.setdefault(t["name"], l["name"])

    clear_output(out)

    def link_type(name, from_lib):
        lib = where.get(name)
        if not lib:
            return f"`{name}`"
        rel = f"{safe(name)}.md" if lib == from_lib else f"../{safe(lib)}/{safe(name)}.md"
        return f"[`{name}`]({rel})"

    stats = {"types": 0, "members": 0, "member_doc": 0, "values": 0, "value_doc": 0, "noted": 0}
    lib_rows = []
    for l in sorted(libs, key=lambda x: x["name"]):
        lname = l["name"]
        ldir = out / safe(lname)
        ldir.mkdir()
        by_kind = defaultdict(list)
        for t in sorted(l["types"], key=lambda x: x["name"].lower()):
            stats["types"] += 1
            by_kind[t["kind"]].append(t)
            lines = [f"# {t['name']}", "",
                     f"**{KIND_PT.get(t['kind'], t['kind'])}** da typelib `{lname}` (`{l['fileName']}`)"
                     + (f" · GUID `{t['guid']}`" if t.get("guid") else ""), ""]
            if t.get("doc"):
                lines += [f"> {md(t['doc'])}", ""]
            impl = [i["name"] for i in t.get("implements") or [] if i["name"] not in ("IDispatch", "IUnknown")]
            if impl:
                lines.append("Implementa / herda: " + ", ".join(link_type(i, lname) for i in impl))
            if implemented_by.get(t["name"]):
                lines.append("Implementado por: " + ", ".join(link_type(i, lname) for i in sorted(implemented_by[t["name"]])))
            if t["kind"] in ("dispinterface", "coclass", "enum", "interface") and not t["name"].startswith("_"):
                lines.append(f"SDK oficial (2023, online): [{lname}~{t['name']}]({SIEMENS}{lname}~{t['name']}.html)")
            lines.append("")

            vars_ = t.get("vars") or []
            if vars_:
                lines += ["## Valores", "", "| constante | valor | hex | descricao |", "|---|---:|---|---|"]
                for v in vars_:
                    stats["values"] += 1
                    stats["value_doc"] += bool(v.get("doc"))
                    val = v.get("value")
                    hx = f"0x{val & 0xFFFFFFFF:08X}" if isinstance(val, int) else ""
                    lines.append(f"| `{v['name']}` | {val if val is not None else ''} | {hx} | {md(v.get('doc'))} |")
                lines.append("")

            members = merge_members(t.get("members") or [])
            if members:
                lines += ["## Membros", "", "| membro | tipo | descricao |", "|---|---|---|"]
                for e in members:
                    flag = " 📝" if notes.get((t["name"], e["name"])) else ""
                    lines.append(f"| [`{e['name']}`](#{e['name'].lower()}){flag} | {e['label']} | {md(e['doc'])} |")
                lines += ["", "📝 = tem nota medida no projeto.", ""]
                for e in members:
                    stats["members"] += 1
                    stats["member_doc"] += bool(e["doc"])
                    lines += [f"### {e['name']}", "", f"*{e['label']}*", ""]
                    if e["doc"]:
                        lines += [f"> {md(e['doc'])}", ""]
                    for v in e["variants"]:
                        kind = v.get("kind")
                        lines.append(f"- `{kind}` `{signature(t, v)}` · dispid {v.get('dispId')}"
                                     + (f" · {', '.join(v['flags'])}" if v.get("flags") else ""))
                    lines.append("")
                    ns = notes.get((t["name"], e["name"]))
                    if ns:
                        stats["noted"] += 1
                        lines += ["**Notas medidas (o que o SDK nao conta):**", ""]
                        for (f, link), n, sec, snip in ns[:12]:
                            lines.append(f"- [{f}:{n}]({link}) — *{md(sec)}* — {md(snip)}")
                        if len(ns) > 12:
                            lines.append(f"- … e mais {len(ns) - 12} citacoes")
                        lines.append("")
                    if not t["name"].startswith("_"):
                        lines += [f"SDK oficial: [{lname}~{t['name']}~{e['name']}]"
                                  f"({SIEMENS}{lname}~{t['name']}~{e['name']}.html)", ""]
            (ldir / f"{safe(t['name'])}.md").write_text("\n".join(lines), encoding="utf-8")

        idx = [f"# {lname}", "", f"`{l['fileName']}`" + (f" — {md(l.get('doc'))}" if l.get("doc") else ""), ""]
        for kind in ("dispinterface", "coclass", "interface", "enum", "record", "module", "alias", "union"):
            ts = by_kind.get(kind)
            if not ts:
                continue
            idx += [f"## {KIND_PT.get(kind, kind)} ({len(ts)})", "", "| nome | descricao |", "|---|---|"]
            idx += [f"| [`{t['name']}`]({safe(t['name'])}.md) | {md(t.get('doc'))} |" for t in ts]
            idx.append("")
        (ldir / "README.md").write_text("\n".join(idx), encoding="utf-8")
        lib_rows.append((lname, l["fileName"], len(l["types"]), l.get("doc")))

    host = db.get("host") or {}
    readme = [
        TITLE,
        "",
        "Gerado por `build_sdk.py`, da skill `solid-edge-com`, a partir das type libraries **desta** instalacao"
        + (f" ({md(json.dumps(host, ensure_ascii=False))})" if host else "") + f", em {db.get('generatedAtUtc', '?')}.",
        "**Nao versionar** (o texto das descricoes e da Siemens).",
        "Para refazer: `scripts\\build-sdk.ps1` da skill (no AutoEDM, `tools\\build-sdk.ps1`, que inclui as notas do projeto).",
        "",
        "Como ler:",
        "- **Descricao** de tipos, membros e constantes: helpstring oficial embutido no typelib.",
        "- **Assinatura** com direcao de cada parametro (`[in]`, `[out]`, `[in,out]`, `opt`, `retval`) e DISPID —"
        " o que o SDK online nao mostra e o que decide os erros de marshaling.",
        "- **Notas medidas** (📝): onde a skill `solid-edge-com` registrou o comportamento real. Prevalecem sobre a descricao.",
        "- **SDK oficial**: link da pagina do membro (SDK 2023 online) para Remarks, parametros e exemplos;"
        " membros novos do 2026 podem nao ter pagina.",
        "- Unidades: o SDK diz metro e radiano para tudo; a skill registra as excecoes medidas (ex.: `HoleData.BottomAngle` em graus).",
        "- Busca rapida no terminal: `python apiq.py doc HoleData.BottomAngle` (em `scripts/` da skill).",
        "",
        f"Totais: {stats['types']} tipos · {stats['members']} membros ({stats['member_doc']} com descricao oficial) · "
        f"{stats['values']} constantes ({stats['value_doc']} com descricao) · {stats['noted']} membros com nota medida.",
        "",
        "| typelib | arquivo | tipos | descricao |",
        "|---|---|---:|---|",
    ]
    readme += [f"| [{n}]({safe(n)}/README.md) | `{f}` | {c} | {md(d)} |" for n, f, c, d in lib_rows]
    readme += ["", "Comece por: [Application](SolidEdgeFramework/Application.md) · "
               "[PartDocument](SolidEdgePart/PartDocument.md) · [Models](SolidEdgePart/Models.md) · "
               "[Face](SolidEdgeGeometry/Face.md) · [Occurrence](SolidEdgeAssembly/Occurrence.md) · "
               "[DraftDocument](SolidEdgeDraft/DraftDocument.md) · [constantes](SolidEdgeConstants/README.md)", ""]
    (out / "README.md").write_text("\n".join(readme), encoding="utf-8")
    print(f"build_sdk: {out} - " + ", ".join(f"{k}={v}" for k, v in stats.items()))


if __name__ == "__main__":
    main()
