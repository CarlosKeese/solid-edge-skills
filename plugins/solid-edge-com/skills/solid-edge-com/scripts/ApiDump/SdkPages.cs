using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SeApiRecon.ApiDump
{
/// <summary>
/// O SDK navegável, em Markdown: uma página por objeto, enum e typelib da SUA instalação.
///
/// As descrições de tipos, membros e constantes são os helpstrings que a Siemens embute na typelib, o mesmo texto do
/// campo "Description" do SDK online. O que a typelib não traz (descrição de parâmetro, Remarks, exemplos) fica atrás
/// do link para a página oficial de cada membro.
///
/// Cada membro leva também as NOTAS MEDIDAS: as linhas destas skills que citam `Tipo.Membro`, mais as de um projeto
/// (docs/MEMORIA_SOLID_EDGE_COM.md e docs/INTER-PART.md).
///
/// As páginas são geradas por máquina e têm texto da Siemens: nunca versionar.
/// </summary>
internal sealed class SdkPages
{
    private const string Title = "# SDK local do Solid Edge (gerado)";
    private const string Siemens = "https://docs.sw.siemens.com/documentation/external/PL20211001099989437/en-US/api/";
    private const string Plugins = "https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/";
    private const string ThisSkill = "solid-edge-com/skills/solid-edge-com/";

    private static readonly Dictionary<string, string> KindLabels = new Dictionary<string, string>
    {
        { "interface", "interface" }, { "dispinterface", "objeto (dispinterface)" }, { "coclass", "coclass" }, { "enum", "enum" },
        { "record", "estrutura" }, { "module", "modulo" }, { "alias", "typedef" }, { "union", "union" }
    };
    private static readonly string[] KindOrder = { "dispinterface", "coclass", "interface", "enum", "record", "module", "alias", "union" };

    private sealed class Lib { public string Name, FileName, Doc; public List<TypeRecord> Types; }

    private sealed class Note { public string Text, Link, Section, Snippet; public int Line; }

    private readonly DumpRoot _db;
    private readonly string _out, _skill, _family, _project;
    private readonly List<Lib> _libs = new List<Lib>();
    private readonly Dictionary<string, HashSet<string>> _membersOf = new Dictionary<string, HashSet<string>>();
    private readonly Dictionary<string, SortedSet<string>> _implementedBy = new Dictionary<string, SortedSet<string>>();
    private readonly Dictionary<string, string> _where = new Dictionary<string, string>();
    private readonly Dictionary<string, List<Note>> _notes = new Dictionary<string, List<Note>>();
    private int _types, _members, _memberDocs, _values, _valueDocs, _noted;

    public static string Write(DumpRoot db, string output, string skill, string project)
    {
        return new SdkPages(db, output, skill, project).Run();
    }

    private SdkPages(DumpRoot db, string output, string skill, string project)
    {
        _db = db;
        _out = output;
        _skill = skill.TrimEnd('\\', '/');
        _project = project == null ? null : project.TrimEnd('\\', '/');
        // Num clone a skill fica em plugins/<plugin>/skills/<plugin>, com as irmãs (draft, mold, mesh, add-in, motion) ao
        // lado, que também têm notas medidas. A cópia instalada do plugin não as tem.
        var skills = Path.GetDirectoryName(_skill);
        var plugins = Path.GetDirectoryName(Path.GetDirectoryName(skills) ?? "");
        _family = Path.GetFileName(skills) == "skills" && Path.GetFileName(plugins) == "plugins" ? plugins : null;
    }

    /// <summary>Recusa uma pasta que tenha outra coisa que não um SDK anterior: um caminho errado não pode apagar arquivos de alguém.</summary>
    public static void CheckOutput(string output)
    {
        if (!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any()) return;
        var readme = Path.Combine(output, "README.md");
        if (!File.Exists(readme) || !File.ReadAllText(readme).StartsWith(Title, StringComparison.Ordinal))
            throw new UsageException(output + " não está vazia e não é um SDK anterior: escolha outra pasta.");
    }

    /// <summary>Esvazia a pasta (não a própria: um terminal pode estar nela).</summary>
    private void ClearOutput()
    {
        CheckOutput(_out);
        Directory.CreateDirectory(_out);
        foreach (var d in Directory.GetDirectories(_out)) Directory.Delete(d, true);
        // README por último: se uma página estiver presa no meio, a próxima rodada ainda reconhece a pasta.
        var readme = Path.Combine(_out, "README.md");
        foreach (var f in Directory.GetFiles(_out).Where(f => !f.Equals(readme, StringComparison.OrdinalIgnoreCase))) File.Delete(f);
        File.Delete(readme);
    }

    private string Run()
    {
        MergeLibs();
        foreach (var l in _libs)
            foreach (var t in l.Types)
            {
                HashSet<string> names;
                if (!_membersOf.TryGetValue(t.Name, out names)) _membersOf[t.Name] = names = new HashSet<string>();
                names.UnionWith(t.Members.Select(m => m.Name));
                names.UnionWith(t.Vars.Select(v => v.Name));
                // Quem implementa ou herda de quem, para ir de _IFooAuto a Foo e voltar.
                foreach (var i in t.Implements)
                {
                    SortedSet<string> by;
                    if (!_implementedBy.TryGetValue(i.Name, out by)) _implementedBy[i.Name] = by = new SortedSet<string>(StringComparer.Ordinal);
                    by.Add(t.Name);
                }
                if (!_where.ContainsKey(t.Name)) _where[t.Name] = l.Name;
            }
        foreach (var file in NoteFiles().Where(File.Exists)) ReadNotes(file);

        ClearOutput();
        var rows = new List<string>();
        foreach (var l in _libs.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            WriteLib(l);
            rows.Add("| [" + l.Name + "](" + Safe(l.Name) + "/README.md) | `" + l.FileName + "` | " + l.Types.Count + " | " + Md(l.Doc) + " |");
        }
        WriteReadme(rows);
        return "SDK: " + _out + " - " + _types + " tipos, " + _members + " membros (" + _memberDocs + " com descrição), "
             + _values + " constantes (" + _valueDocs + " com descrição), " + _noted + " membros com nota medida";
    }

    /// <summary>A mesma typelib pode vir do .tlb e de um .dll que a embute: junta pelo nome, sem repetir tipos.</summary>
    private void MergeLibs()
    {
        foreach (var l in _db.Typelibs.Where(l => l.Types.Count > 0))
        {
            var known = _libs.FirstOrDefault(x => x.Name == l.Name);
            if (known == null)
            {
                _libs.Add(new Lib { Name = l.Name, FileName = l.FileName, Doc = l.Doc, Types = l.Types.ToList() });
                continue;
            }
            var have = new HashSet<string>(known.Types.Select(t => t.Name));
            known.Types.AddRange(l.Types.Where(t => !have.Contains(t.Name)));
            known.FileName += " + " + l.FileName;
        }
    }

    // ------------------------------------------------------------------ notas medidas

    private static readonly Regex Qualified = new Regex(@"\b([A-Z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)\b");
    private static readonly Regex Bare = new Regex(@"`([A-Za-z_][A-Za-z0-9_]*)`");
    private static readonly Regex CommandExample = new Regex(@"apiq(\.py)?\b");

    private IEnumerable<string> NoteFiles()
    {
        yield return Path.Combine(_skill, "SKILL.md");
        foreach (var f in References(_skill)) yield return f;
        if (_family != null)
            foreach (var f in Directory.GetDirectories(_family).Where(p => Directory.Exists(Path.Combine(p, "skills")))
                         .SelectMany(p => Directory.GetDirectories(Path.Combine(p, "skills")))
                         .Where(s => !s.Equals(_skill, StringComparison.OrdinalIgnoreCase))
                         .SelectMany(References).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                yield return f;
        if (_project == null) yield break;
        yield return Path.Combine(_project, "docs", "MEMORIA_SOLID_EDGE_COM.md");
        yield return Path.Combine(_project, "docs", "INTER-PART.md");
    }

    private static IEnumerable<string> References(string skill)
    {
        var dir = Path.Combine(skill, "references");
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.md").OrderBy(f => f, StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>();
    }

    /// <summary>De onde a nota veio: arquivo do projeto por URI local, arquivo de skill no GitHub.</summary>
    private void Source(string file, out string text, out string link)
    {
        if (_project != null && file.StartsWith(_project + "\\", StringComparison.OrdinalIgnoreCase))
        {
            text = file.Substring(_project.Length + 1).Replace('\\', '/');
            link = new Uri(file).AbsoluteUri;
            return;
        }
        if (file.StartsWith(_skill + "\\", StringComparison.OrdinalIgnoreCase))
        {
            var inSkill = file.Substring(_skill.Length + 1).Replace('\\', '/');
            text = "solid-edge-com/" + inSkill;
            link = Plugins + ThisSkill + inSkill;
            return;
        }
        var rel = file.Substring(_family.Length + 1).Replace('\\', '/');   // <plugin>/skills/<plugin>/references/x.md
        var parts = rel.Split('/');
        text = parts[0] + "/" + string.Join("/", parts.Skip(3));
        link = Plugins + rel;
    }

    private void ReadNotes(string file)
    {
        string text, link;
        Source(file, out text, out link);
        var section = "";
        var block = new List<KeyValuePair<int, string>>();
        var n = 0;
        foreach (var line in File.ReadAllLines(file))
        {
            n++;
            var heading = line.StartsWith("#", StringComparison.Ordinal);
            if (!heading && line.Trim().Length > 0) { block.Add(new KeyValuePair<int, string>(n, line)); continue; }
            ReadParagraph(block, section, text, link);
            block.Clear();
            if (heading) section = line.TrimStart('#').Trim();
        }
        ReadParagraph(block, section, text, link);
    }

    /// <summary>
    /// Cada linha cita `Tipo.Membro` inteiro, ou só `Membro` entre crases quando o parágrafo cita o Tipo (ex.:
    /// "HoleData.ThreadTaperAngle ...; `BottomAngle` is degrees").
    /// </summary>
    private void ReadParagraph(List<KeyValuePair<int, string>> block, string section, string text, string link)
    {
        var typesHere = new HashSet<string>();
        foreach (var line in block)
        {
            foreach (Match m in Qualified.Matches(line.Value)) if (_membersOf.ContainsKey(m.Groups[1].Value)) typesHere.Add(m.Groups[1].Value);
            foreach (Match m in Bare.Matches(line.Value)) if (_membersOf.ContainsKey(m.Groups[1].Value)) typesHere.Add(m.Groups[1].Value);
        }
        foreach (var line in block)
        {
            if (CommandExample.IsMatch(line.Value)) continue;
            var hits = new HashSet<string>();
            foreach (Match m in Qualified.Matches(line.Value)) if (_membersOf.ContainsKey(m.Groups[1].Value)) hits.Add(m.Value);
            foreach (Match m in Bare.Matches(line.Value))
                foreach (var t in typesHere) if (_membersOf[t].Contains(m.Groups[1].Value)) hits.Add(t + "." + m.Groups[1].Value);
            if (hits.Count == 0) continue;
            var note = new Note { Text = text, Link = link, Line = line.Key, Section = section, Snippet = Clip(Regex.Replace(line.Value.Trim(), @"\s+", " "), 220) };
            foreach (var key in hits)
            {
                List<Note> list;
                if (!_notes.TryGetValue(key, out list)) _notes[key] = list = new List<Note>();
                list.Add(note);
            }
        }
    }

    /// <summary>Corta por caractere, sem partir um emoji ao meio.</summary>
    private static string Clip(string s, int max)
    {
        int i = 0;
        for (var n = 0; n < max && i < s.Length; n++) i += char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1;
        return s.Substring(0, i);
    }

    // ------------------------------------------------------------------ páginas

    private static string Md(string s) { return (s ?? "").Replace("|", "\\|").Replace('\r', ' ').Replace('\n', ' ').Trim(); }
    private static string Safe(string name) { return Regex.Replace(name, "[<>:\"/\\\\|?*]", "_"); }
    private static string Label(string kind) { string s; return KindLabels.TryGetValue(kind, out s) ? s : kind; }
    private void Save(string dir, string name, IEnumerable<string> lines) { File.WriteAllText(Path.Combine(_out, dir, name), string.Join("\r\n", lines), new UTF8Encoding(false)); }

    private string LinkType(string name, string fromLib)
    {
        string lib;
        if (!_where.TryGetValue(name, out lib)) return "`" + name + "`";
        return "[`" + name + "`](" + (lib == fromLib ? "" : "../" + Safe(lib) + "/") + Safe(name) + ".md)";
    }

    private static string Signature(TypeRecord t, MemberRecord m)
    {
        var ps = m.Params.Select(p =>
        {
            var direction = string.Join(",", new[] { "in", "out" }.Where(p.Flags.Contains));
            var tag = direction.Length == 0 ? "in" : direction;
            if (p.Flags.Contains("optional")) tag += " opt";
            if (p.Flags.Contains("retval")) tag += " retval";
            if (p.Flags.Contains("lcid")) tag += " lcid";
            if (p.Default != null) tag += " =" + JsonText(p.Default);
            return "[" + tag + "] " + p.Type + " " + p.Name;
        });
        return t.Name + "." + m.Name + "(" + string.Join(", ", ps) + ") -> " + (m.EffectiveReturns ?? m.Returns);
    }

    private static string JsonText(object value)
    {
        using (var w = new StringWriter()) { Json.Write(w, value); return w.ToString(); }
    }

    private void WriteLib(Lib l)
    {
        var dir = Safe(l.Name);
        Directory.CreateDirectory(Path.Combine(_out, dir));
        var types = l.Types.OrderBy(t => t.Name.ToLowerInvariant(), StringComparer.Ordinal).ToList();
        foreach (var t in types) Save(dir, Safe(t.Name) + ".md", TypePage(l, t));

        var index = new List<string> { "# " + l.Name, "", "`" + l.FileName + "`" + (l.Doc == null ? "" : " — " + Md(l.Doc)), "" };
        foreach (var kind in KindOrder)
        {
            var group = types.Where(t => t.Kind == kind).ToList();
            if (group.Count == 0) continue;
            index.AddRange(new[] { "## " + Label(kind) + " (" + group.Count + ")", "", "| nome | descricao |", "|---|---|" });
            index.AddRange(group.Select(t => "| [`" + t.Name + "`](" + Safe(t.Name) + ".md) | " + Md(t.Doc) + " |"));
            index.Add("");
        }
        Save(dir, "README.md", index);
    }

    private List<string> TypePage(Lib l, TypeRecord t)
    {
        _types++;
        var isPublic = !t.Name.StartsWith("_", StringComparison.Ordinal);
        var o = new List<string>
        {
            "# " + t.Name, "",
            "**" + Label(t.Kind) + "** da typelib `" + l.Name + "` (`" + l.FileName + "`)" + (t.Guid == null ? "" : " · GUID `" + t.Guid + "`"), ""
        };
        if (t.Doc != null) { o.Add("> " + Md(t.Doc)); o.Add(""); }
        var bases = t.Implements.Select(i => i.Name).Where(n => n != "IDispatch" && n != "IUnknown").ToList();
        if (bases.Count > 0) o.Add("Implementa / herda: " + string.Join(", ", bases.Select(n => LinkType(n, l.Name))));
        SortedSet<string> by;
        if (_implementedBy.TryGetValue(t.Name, out by)) o.Add("Implementado por: " + string.Join(", ", by.Select(n => LinkType(n, l.Name))));
        if (isPublic && (t.Kind == "dispinterface" || t.Kind == "coclass" || t.Kind == "enum" || t.Kind == "interface"))
            o.Add("SDK oficial (2023, online): [" + l.Name + "~" + t.Name + "](" + Siemens + l.Name + "~" + t.Name + ".html)");
        o.Add("");

        if (t.Vars.Count > 0)
        {
            o.AddRange(new[] { "## Valores", "", "| constante | valor | hex | descricao |", "|---|---:|---|---|" });
            foreach (var v in t.Vars)
            {
                _values++;
                if (v.Doc != null) _valueDocs++;
                o.Add("| `" + v.Name + "` | " + ValueText(v.Value) + " | " + Hex(v.Value) + " | " + Md(v.Doc) + " |");
            }
            o.Add("");
        }
        if (t.Members.Count > 0) AddMembers(o, l, t, isPublic);
        return o;
    }

    private static string ValueText(object v) { return v == null ? "" : v is string ? (string)v : Json.Scalar(v); }

    private static string Hex(object v)
    {
        if (v == null || v is string || v is double || v is float || v is decimal || v is bool) return "";
        var bits = v is ulong ? (ulong)v : unchecked((ulong)Convert.ToInt64(v, CultureInfo.InvariantCulture));
        return "0x" + (bits & 0xFFFFFFFF).ToString("X8");
    }

    private void AddMembers(List<string> o, Lib l, TypeRecord t, bool isPublic)
    {
        // propget/propput/propputref do mesmo nome viram uma entrada só, na ordem da typelib (o GroupBy a mantém).
        var members = t.Members.GroupBy(m => m.Name).Select(g => new
        {
            Name = g.Key,
            Variants = g.ToList(),
            Label = LabelOf(g.Select(m => m.Kind).ToList()),
            Doc = g.Select(m => m.Doc).FirstOrDefault(d => d != null),
            Notes = _notes.ContainsKey(t.Name + "." + g.Key) ? _notes[t.Name + "." + g.Key] : null
        }).ToList();

        o.AddRange(new[] { "## Membros", "", "| membro | tipo | descricao |", "|---|---|---|" });
        o.AddRange(members.Select(e => "| [`" + e.Name + "`](#" + e.Name.ToLowerInvariant() + ")" + (e.Notes == null ? "" : " 📝") + " | " + e.Label + " | " + Md(e.Doc) + " |"));
        o.AddRange(new[] { "", "📝 = tem nota medida no projeto.", "" });
        foreach (var e in members)
        {
            _members++;
            if (e.Doc != null) _memberDocs++;
            o.AddRange(new[] { "### " + e.Name, "", "*" + e.Label + "*", "" });
            if (e.Doc != null) { o.Add("> " + Md(e.Doc)); o.Add(""); }
            foreach (var v in e.Variants)
                o.Add("- `" + v.Kind + "` `" + Signature(t, v) + "` · dispid " + v.DispId + (v.Flags.Count == 0 ? "" : " · " + string.Join(", ", v.Flags)));
            o.Add("");
            if (e.Notes != null)
            {
                _noted++;
                o.Add("**Notas medidas (o que o SDK nao conta):**");
                o.Add("");
                foreach (var n in e.Notes.Take(12))
                    o.Add("- [" + n.Text + ":" + n.Line + "](" + n.Link + ") — *" + Md(n.Section) + "* — " + Md(n.Snippet));
                if (e.Notes.Count > 12) o.Add("- … e mais " + (e.Notes.Count - 12) + " citacoes");
                o.Add("");
            }
            if (!isPublic) continue;
            var page = l.Name + "~" + t.Name + "~" + e.Name;
            o.Add("SDK oficial: [" + page + "](" + Siemens + page + ".html)");
            o.Add("");
        }
    }

    private static string LabelOf(List<string> kinds)
    {
        if (kinds.All(k => k == "method")) return "metodo";
        var rw = new List<string>();
        if (kinds.Contains("propget")) rw.Add("leitura");
        if (kinds.Contains("propput") || kinds.Contains("propputref")) rw.Add("escrita");
        return "propriedade (" + string.Join("/", rw) + ")";
    }

    private void WriteReadme(List<string> rows)
    {
        var se = _db.SolidEdge;
        var lines = new List<string>
        {
            Title,
            "",
            "Gerado pelo `ApiDump`, da skill `solid-edge-com`, a partir das type libraries **desta** instalacao"
                + (se == null ? "" : " (" + Md(se.Product + ", build " + se.Build) + ")") + ", em " + _db.GeneratedAtUtc + ".",
            "**Nao versionar** (o texto das descricoes e da Siemens).",
            "Para refazer: `scripts\\build-sdk.ps1` da skill (no AutoEDM, `tools\\build-sdk.ps1`, que inclui as notas do projeto).",
            "",
            "Como ler:",
            "- **Descricao** de tipos, membros e constantes: helpstring oficial embutido no typelib.",
            "- **Assinatura** com direcao de cada parametro (`[in]`, `[out]`, `[in,out]`, `opt`, `retval`) e DISPID — o que o SDK online nao mostra e o que decide os erros de marshaling.",
            "- **Notas medidas** (📝): onde a skill `solid-edge-com` registrou o comportamento real. Prevalecem sobre a descricao.",
            "- **SDK oficial**: link da pagina do membro (SDK 2023 online) para Remarks, parametros e exemplos; membros novos do 2026 podem nao ter pagina.",
            "- Unidades: o SDK diz metro e radiano para tudo; a skill registra as excecoes medidas (ex.: `HoleData.BottomAngle` em graus).",
            "- Busca rapida no terminal, com Python: `python apiq.py doc HoleData.BottomAngle` (em `scripts/` da skill).",
            "",
            "Totais: " + _types + " tipos · " + _members + " membros (" + _memberDocs + " com descricao oficial) · "
                + _values + " constantes (" + _valueDocs + " com descricao) · " + _noted + " membros com nota medida.",
            "",
            "| typelib | arquivo | tipos | descricao |",
            "|---|---|---:|---|"
        };
        lines.AddRange(rows);
        lines.AddRange(new[]
        {
            "",
            "Comece por: [Application](SolidEdgeFramework/Application.md) · [PartDocument](SolidEdgePart/PartDocument.md) · "
                + "[Models](SolidEdgePart/Models.md) · [Face](SolidEdgeGeometry/Face.md) · [Occurrence](SolidEdgeAssembly/Occurrence.md) · "
                + "[DraftDocument](SolidEdgeDraft/DraftDocument.md) · [constantes](SolidEdgeConstants/README.md)",
            ""
        });
        Save("", "README.md", lines);
    }
}
}
