// ApiDump — inventário estático da API de automação do Solid Edge.
//
// Lê as TYPE LIBRARIES instaladas (.tlb) direto via ITypeLib/ITypeInfo e emite JSON com
// interfaces, coclasses, métodos, propriedades, parâmetros (tipo + direção + opcional +
// default), DISPIDs, offsets de vtable, enums com valores e interfaces de evento.
//
// POR QUE ITypeLib e não reflection sobre os interops:
//   A typelib é a única fonte que carrega a DIREÇÃO do parâmetro ([in]/[out]/[in,out]/
//   [opt]/[retval]) e o DISPID exatamente como o servidor COM os declara. O interop
//   gerenciado já traduziu isso para a convenção do C#, e essa tradução é justamente
//   onde as duas fontes divergem (há caso conhecido de um [in,out] importado como `out`,
//   o que faria o dado de entrada ser descartado no caminho). Aqui queremos a verdade
//   do servidor, para depois cruzar com a visão do interop (REA).
//
// Nada é registrado no sistema: LoadTypeLibEx usa REGKIND_NONE.
// Nada é executado: a typelib é metadata, não código.
//
// Também escreve o SDK navegável (SdkPages.cs), a partir dos mesmos dados.
//
// C# 5 e só o .NET Framework: compila com o csc.exe que já vem no Windows, sem SDK, sem Python e
// sem NuGet. Quem compila e chama é o build-sdk.ps1. Por isso nada de $"", ?., => em membro, out var.
//
// Uso:
//   ApiDump --dir "C:\Program Files\Siemens\Solid Edge 2026\Program" ^
//           --out api.json --typelibs typelibs.json --sdk sdk --skill <pasta da skill>
//   ApiDump --file "...\Part.tlb" --out part.json

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
// Um a um: System.Runtime.InteropServices ainda tem versões antigas destes nomes.
using ITypeInfo = System.Runtime.InteropServices.ComTypes.ITypeInfo;
using ITypeLib = System.Runtime.InteropServices.ComTypes.ITypeLib;
using TYPEKIND = System.Runtime.InteropServices.ComTypes.TYPEKIND;
using TYPEDESC = System.Runtime.InteropServices.ComTypes.TYPEDESC;
using INVOKEKIND = System.Runtime.InteropServices.ComTypes.INVOKEKIND;
using FUNCKIND = System.Runtime.InteropServices.ComTypes.FUNCKIND;
using PARAMFLAG = System.Runtime.InteropServices.ComTypes.PARAMFLAG;
using TYPEFLAGS = System.Runtime.InteropServices.ComTypes.TYPEFLAGS;
using IMPLTYPEFLAGS = System.Runtime.InteropServices.ComTypes.IMPLTYPEFLAGS;
using TYPELIBATTR = System.Runtime.InteropServices.ComTypes.TYPELIBATTR;
using TYPEATTR = System.Runtime.InteropServices.ComTypes.TYPEATTR;
using FUNCDESC = System.Runtime.InteropServices.ComTypes.FUNCDESC;
using VARDESC = System.Runtime.InteropServices.ComTypes.VARDESC;
using ELEMDESC = System.Runtime.InteropServices.ComTypes.ELEMDESC;
using VARKIND = System.Runtime.InteropServices.ComTypes.VARKIND;

namespace SeApiRecon.ApiDump
{
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            var options = CliOptions.Parse(args);
            if (options == null)
            {
                Console.Error.WriteLine(CliOptions.Usage);
                return 2;
            }

            var files = options.ResolveFiles();
            if (files.Count == 0)
            {
                Console.Error.WriteLine("ApiDump: nenhuma .tlb encontrada nos caminhos informados.");
                return 1;
            }
            // Antes da leitura: uma pasta errada em --sdk tem de falhar já, e sem tocar em nada.
            if (options.SdkPath != null) SdkPages.CheckOutput(options.SdkPath);

            Console.Error.WriteLine("ApiDump: lendo " + files.Count + " type libraries...");
            var libs = new List<TypeLibRecord>(files.Count);
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var record = TypeLibDumper.Dump(file);
                // A mesma typelib pode vir solta (--dir) e embutida num .exe/.ocx (--file):
                // SE3Dtrans, SEAcisTrans, SEPreview e SeThumbnail no SE 2023. Entra uma vez só.
                if (record.Error == null && record.Libid != null)
                {
                    var key = record.Libid + " " + record.Major + "." + record.Minor;
                    string first;
                    if (seen.TryGetValue(key, out first))
                    {
                        Console.Error.WriteLine("  {0,-28} ignorada: mesma typelib de {1}", Path.GetFileName(file), first);
                        continue;
                    }
                    seen[key] = Path.GetFileName(file);
                }
                libs.Add(record);
                Console.Error.WriteLine("  {0,-28} {1}", Path.GetFileName(file), record.Error == null
                    ? record.TypeCount + " tipos, " + record.Types.Sum(t => t.Members.Count) + " membros"
                    : "ERRO: " + record.Error);
            }

            var root = new DumpRoot
            {
                GeneratedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                Tool = "ApiDump (solid-edge-skills) — ITypeLib/ITypeInfo, REGKIND_NONE",
                Host = new HostInfo
                {
                    Os = WindowsVersion(),
                    Is64BitProcess = Environment.Is64BitProcess,
                    Runtime = ".NET Framework " + Environment.Version,
                    Architecture = Environment.Is64BitProcess ? "X64" : "X86",
                },
                SolidEdge = SolidEdgeInstall.Find(options.Directory ?? options.Files.Select(Path.GetDirectoryName).FirstOrDefault()),
                Totals = Totals.From(libs),
                Typelibs = libs,
            };
            var se = root.SolidEdge;
            if (se != null)
                Console.Error.WriteLine("ApiDump: " + se.Product + ", build " + se.Build + ", language " + se.Language);

            if (options.OutPath != null || options.SdkPath == null) WriteOut(options.OutPath, root);
            if (options.TypelibsPath != null)
                WriteOut(options.TypelibsPath, new TypelibsRoot
                {
                    GeneratedAtUtc = root.GeneratedAtUtc,
                    SourceDirectory = options.Directory,
                    Count = libs.Count,
                    Typelibs = libs.Select(l => new TypeLibSummary
                    {
                        File = l.File,
                        FileName = l.FileName,
                        Sha256 = l.Sha256,
                        Bytes = l.Bytes,
                        FileVersion = l.FileVersion,
                        FileLastWriteUtc = l.FileLastWriteUtc,
                        Name = l.Name,
                        Doc = l.Doc,
                        Libid = l.Libid,
                        Major = l.Major,
                        Minor = l.Minor,
                        Lcid = l.Lcid,
                        Flags = l.Flags,
                        TypeCount = l.TypeCount,
                        MemberCount = l.Types.Sum(t => t.Members.Count),
                        Error = l.Error,
                    }).ToList(),
                });

            var n = root.Totals;
            Console.Error.WriteLine("ApiDump: " + n.Typelibs + " typelibs lidas (" + n.TypelibsFailed + " com erro), "
                + n.Types + " tipos, " + n.Interfaces + " interfaces/dispinterfaces, " + n.CoClasses + " coclasses, "
                + n.Enums + " enums (" + n.EnumValues + " valores), " + n.Members + " membros, " + n.Parameters + " parâmetros.");

            if (options.SdkPath != null)
                Console.Error.WriteLine(SdkPages.Write(root, options.SdkPath, options.SkillPath, options.ProjectPath));
            return 0;
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine("ApiDump: " + ex.Message);
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ApiDump: falha inesperada: " + ex);
            return 1;
        }
    }

    /// <summary>Do registro: sem manifesto, Environment.OSVersion diz 6.2 em qualquer Windows novo.</summary>
    private static string WindowsVersion()
    {
        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
        {
            var build = k == null ? null : k.GetValue("CurrentBuildNumber") as string;
            return build == null ? Environment.OSVersion.VersionString : "Microsoft Windows NT 10.0." + build + ".0";
        }
    }

    private static void WriteOut(string path, object value)
    {
        if (path == null)
        {
            Json.Write(Console.Out, value);
            return;
        }
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using (var w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16)) Json.Write(w, value);
        Console.Error.WriteLine("ApiDump: escrito " + path + " (" + new FileInfo(path).Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes)");
    }
}

/// <summary>Erro de quem chamou (caminho errado): só a mensagem, sem pilha.</summary>
internal sealed class UsageException : Exception
{
    public UsageException(string message) : base(message) { }
}

internal sealed class CliOptions
{
    public const string Usage =
        "Uso:\n" +
        "  ApiDump --dir <pasta com .tlb> [--out api.json] [--typelibs typelibs.json]\n" +
        "  ApiDump --file <arquivo.tlb> [--file ...] [--out api.json]\n" +
        "  ... --sdk <pasta de saída> --skill <pasta da skill> [--project <pasta do projeto>]\n\n" +
        "Sem --out nem --sdk, o JSON vai para stdout. Mensagens de progresso vão para stderr.";

    public string Directory, OutPath, TypelibsPath, SdkPath, SkillPath, ProjectPath;
    public readonly List<string> Files = new List<string>();

    public static CliOptions Parse(string[] args)
    {
        var o = new CliOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "-h" || a == "--help") return null;
            if (i + 1 >= args.Length) throw new UsageException(a + " exige um valor.");
            var value = args[++i];
            switch (a)
            {
                case "--dir": o.Directory = value; break;
                case "--file": o.Files.Add(value); break;
                case "--out": o.OutPath = value; break;
                case "--typelibs": o.TypelibsPath = value; break;
                case "--sdk": o.SdkPath = Path.GetFullPath(value); break;
                case "--skill": o.SkillPath = Path.GetFullPath(value); break;
                case "--project": o.ProjectPath = Path.GetFullPath(value); break;
                default: throw new UsageException("argumento desconhecido: " + a);
            }
        }
        if (o.Directory == null && o.Files.Count == 0) return null;
        if (o.SdkPath != null && (o.SkillPath == null || !File.Exists(Path.Combine(o.SkillPath, "SKILL.md"))))
            throw new UsageException("--sdk pede --skill com a pasta do SKILL.md.");
        if (o.ProjectPath != null && !System.IO.Directory.Exists(o.ProjectPath))
            throw new UsageException("pasta do projeto não encontrada: " + o.ProjectPath);
        return o;
    }

    public List<string> ResolveFiles()
    {
        var result = new List<string>();
        if (Directory != null && System.IO.Directory.Exists(Directory))
            result.AddRange(System.IO.Directory.EnumerateFiles(Directory, "*.tlb", SearchOption.TopDirectoryOnly)
                .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase));
        foreach (var f in Files)
        {
            if (File.Exists(f)) result.Add(Path.GetFullPath(f));
            else Console.Error.WriteLine("ApiDump: aviso — não existe: " + f);
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}

// ---------------------------------------------------------------------------
// Leitura da typelib
// ---------------------------------------------------------------------------

internal static class TypeLibDumper
{
    private const int RegkindNone = 2;
    private const int MemberIdNil = -1;

    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void LoadTypeLibEx(
        string szFile, int regkind, [MarshalAs(UnmanagedType.Interface)] out ITypeLib pptlib);

    public static TypeLibRecord Dump(string path)
    {
        var fi = new FileInfo(path);
        var record = new TypeLibRecord
        {
            File = path,
            FileName = fi.Name,
            Bytes = fi.Exists ? fi.Length : 0,
            Sha256 = fi.Exists ? Sha256File(path) : null,
            FileLastWriteUtc = fi.Exists ? fi.LastWriteTimeUtc.ToString("O", CultureInfo.InvariantCulture) : null,
            FileVersion = TryFileVersion(path),
        };

        ITypeLib lib = null;
        try
        {
            // REGKIND_NONE: carrega sem registrar nada no sistema.
            LoadTypeLibEx(path, RegkindNone, out lib);
        }
        catch (Exception ex)
        {
            record.Error = "LoadTypeLibEx: 0x" + ex.HResult.ToString("X8") + " " + ex.Message;
            return record;
        }

        try
        {
            string libName, libDoc, file;
            int context;
            lib.GetDocumentation(MemberIdNil, out libName, out libDoc, out context, out file);
            record.Name = libName;
            record.Doc = NullIfBlank(libDoc);

            var attrPtr = IntPtr.Zero;
            try
            {
                lib.GetLibAttr(out attrPtr);
                var attr = Marshal.PtrToStructure<TYPELIBATTR>(attrPtr);
                record.Libid = attr.guid.ToString("B");
                record.Major = attr.wMajorVerNum;
                record.Minor = attr.wMinorVerNum;
                record.Lcid = attr.lcid;
                record.Flags = Names.LibFlags((short)attr.wLibFlags);
            }
            finally
            {
                if (attrPtr != IntPtr.Zero) lib.ReleaseTLibAttr(attrPtr);
            }

            var count = lib.GetTypeInfoCount();
            record.TypeCount = count;

            for (var i = 0; i < count; i++)
            {
                try
                {
                    ITypeInfo ti;
                    lib.GetTypeInfo(i, out ti);
                    record.Types.Add(DumpType(ti));
                }
                catch (Exception ex)
                {
                    record.Types.Add(new TypeRecord
                    {
                        Name = "<índice " + i + ">",
                        Kind = "error",
                        Error = "0x" + ex.HResult.ToString("X8") + " " + ex.Message,
                    });
                }
            }
        }
        catch (Exception ex)
        {
            record.Error = "leitura: 0x" + ex.HResult.ToString("X8") + " " + ex.Message;
        }
        finally
        {
            if (lib != null) Marshal.ReleaseComObject(lib);
        }

        return record;
    }

    private static TypeRecord DumpType(ITypeInfo ti)
    {
        string doc, name = NameAndDoc(ti, MemberIdNil, out doc);
        var rec = new TypeRecord { Name = name, Doc = doc };

        var attrPtr = IntPtr.Zero;
        try
        {
            ti.GetTypeAttr(out attrPtr);
            var attr = Marshal.PtrToStructure<TYPEATTR>(attrPtr);

            rec.Kind = Names.TypeKind(attr.typekind);
            rec.Guid = attr.guid == Guid.Empty ? null : attr.guid.ToString("B");
            rec.MajorVersion = attr.wMajorVerNum;
            rec.MinorVersion = attr.wMinorVerNum;
            rec.Flags = Names.TypeFlags(attr.wTypeFlags);
            rec.SizeInstance = attr.cbSizeInstance;
            rec.VtableSize = attr.cbSizeVft;

            if (attr.typekind == TYPEKIND.TKIND_ALIAS)
                rec.AliasFor = TypeNames.Of(attr.tdescAlias, ti);

            // Interfaces herdadas / implementadas. Numa coclass, a flag `source`
            // marca a interface de EVENTOS — é por aí que se descobre o que dá
            // para assinar com um sink.
            for (var i = 0; i < attr.cImplTypes; i++)
            {
                try
                {
                    int href;
                    ITypeInfo impl;
                    IMPLTYPEFLAGS implFlags;
                    string implDoc;
                    ti.GetRefTypeOfImplType(i, out href);
                    ti.GetRefTypeInfo(href, out impl);
                    var implName = NameAndDoc(impl, MemberIdNil, out implDoc);
                    ti.GetImplTypeFlags(i, out implFlags);
                    rec.Implements.Add(new ImplRecord
                    {
                        Name = implName,
                        Flags = Names.ImplTypeFlags(implFlags),
                    });
                    Marshal.ReleaseComObject(impl);
                }
                catch (Exception ex)
                {
                    rec.Implements.Add(new ImplRecord { Name = "<impl " + i + ">", Flags = new List<string> { "error:0x" + ex.HResult.ToString("X8") } });
                }
            }

            for (var i = 0; i < attr.cFuncs; i++)
                rec.Members.Add(DumpFunc(ti, i));

            for (var i = 0; i < attr.cVars; i++)
                rec.Vars.Add(DumpVar(ti, i, attr.typekind));
        }
        catch (Exception ex)
        {
            rec.Error = rec.Error ?? "0x" + ex.HResult.ToString("X8") + " " + ex.Message;
        }
        finally
        {
            if (attrPtr != IntPtr.Zero) ti.ReleaseTypeAttr(attrPtr);
        }

        return rec;
    }

    private static MemberRecord DumpFunc(ITypeInfo ti, int index)
    {
        var fdPtr = IntPtr.Zero;
        var m = new MemberRecord();
        try
        {
            ti.GetFuncDesc(index, out fdPtr);
            var fd = Marshal.PtrToStructure<FUNCDESC>(fdPtr);

            m.DispId = fd.memid;
            m.Kind = Names.InvokeKind(fd.invkind);
            m.FuncKind = Names.FuncKind(fd.funckind);
            m.CallConv = fd.callconv.ToString();
            m.VtblOffset = fd.oVft;
            m.Flags = Names.FuncFlags(fd.wFuncFlags);
            m.OptionalParams = fd.cParamsOpt;
            m.Returns = TypeNames.Of(fd.elemdescFunc.tdesc, ti);

            // Nomes: índice 0 é o nome do membro, os demais são os parâmetros.
            var names = new string[fd.cParams + 1];
            try
            {
                int fetched;
                ti.GetNames(fd.memid, names, names.Length, out fetched);
                m.Name = fetched > 0 ? names[0] : "<memid " + fd.memid + ">";
            }
            catch
            {
                string ignored;
                m.Name = NameAndDoc(ti, fd.memid, out ignored) ?? "<memid " + fd.memid + ">";
            }

            try
            {
                string doc;
                NameAndDoc(ti, fd.memid, out doc);
                m.Doc = doc;
            }
            catch { /* documentação é opcional */ }

            var elemSize = Marshal.SizeOf<ELEMDESC>();
            for (var p = 0; p < fd.cParams; p++)
            {
                var elem = Marshal.PtrToStructure<ELEMDESC>(IntPtr.Add(fd.lprgelemdescParam, p * elemSize));
                var flags = elem.desc.paramdesc.wParamFlags;

                var pr = new ParamRecord
                {
                    Name = p + 1 < names.Length && !string.IsNullOrEmpty(names[p + 1])
                        ? names[p + 1]
                        : "arg" + (p + 1),
                    Type = TypeNames.Of(elem.tdesc, ti),
                    Flags = Names.ParamFlags(flags),
                };

                if ((flags & PARAMFLAG.PARAMFLAG_FHASDEFAULT) != 0 &&
                    elem.desc.paramdesc.lpVarValue != IntPtr.Zero)
                {
                    // PARAMDESCEX { ULONG cBytes; VARIANTARG varDefaultValue; }
                    // O VARIANT fica alinhado em 8 bytes depois do cBytes.
                    pr.Default = TryVariant(IntPtr.Add(elem.desc.paramdesc.lpVarValue, 8));
                }

                if ((flags & PARAMFLAG.PARAMFLAG_FRETVAL) != 0)
                    m.EffectiveReturns = pr.Type.TrimEnd('*');

                m.Params.Add(pr);
            }
        }
        catch (Exception ex)
        {
            m.Name = m.Name ?? "<func " + index + ">";
            m.Error = "0x" + ex.HResult.ToString("X8") + " " + ex.Message;
        }
        finally
        {
            if (fdPtr != IntPtr.Zero) ti.ReleaseFuncDesc(fdPtr);
        }

        m.Name = m.Name ?? "<func " + index + ">";
        m.Kind = m.Kind ?? "unknown";
        return m;
    }

    private static VarRecord DumpVar(ITypeInfo ti, int index, TYPEKIND kind)
    {
        var vdPtr = IntPtr.Zero;
        var v = new VarRecord();
        try
        {
            ti.GetVarDesc(index, out vdPtr);
            var vd = Marshal.PtrToStructure<VARDESC>(vdPtr);

            v.DispId = vd.memid;
            v.VarKind = vd.varkind.ToString();
            v.Flags = Names.VarFlags(vd.wVarFlags);
            v.Type = TypeNames.Of(vd.elemdescVar.tdesc, ti);

            var names = new string[1];
            try
            {
                int fetched;
                ti.GetNames(vd.memid, names, 1, out fetched);
                v.Name = fetched > 0 ? names[0] : "<memid " + vd.memid + ">";
            }
            catch { v.Name = "<memid " + vd.memid + ">"; }

            try
            {
                string doc;
                NameAndDoc(ti, vd.memid, out doc);
                v.Doc = doc;
            }
            catch { /* opcional */ }

            if (vd.varkind == VARKIND.VAR_CONST)
                v.Value = TryVariant(vd.desc.lpvarValue);
            else
                v.Offset = vd.desc.oInst;
        }
        catch (Exception ex)
        {
            v.Name = v.Name ?? "<var " + index + ">";
            v.Error = "0x" + ex.HResult.ToString("X8") + " " + ex.Message;
        }
        finally
        {
            if (vdPtr != IntPtr.Zero) ti.ReleaseVarDesc(vdPtr);
        }

        v.Name = v.Name ?? "<var " + index + ">";
        return v;
    }

    private static object TryVariant(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return null;
        try
        {
            var value = Marshal.GetObjectForNativeVariant(ptr);
            if (value == null || value is string || value is decimal || value.GetType().IsPrimitive) return value;
            return value is DateTime ? ((DateTime)value).ToString("O", CultureInfo.InvariantCulture) : value.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string TryFileVersion(string path)
    {
        try
        {
            var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            return NullIfBlank(vi.FileVersion);
        }
        catch { return null; }
    }

    private static string Sha256File(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private static string NullIfBlank(string s) { return string.IsNullOrWhiteSpace(s) ? null : s.Trim(); }

    internal static string NameAndDoc(ITypeInfo ti, int memberId, out string doc)
    {
        string name, text, file;
        int context;
        ti.GetDocumentation(memberId, out name, out text, out context, out file);
        doc = NullIfBlank(text);
        return name;
    }
}

// ---------------------------------------------------------------------------
// Nomes de tipo
// ---------------------------------------------------------------------------

internal static class TypeNames
{
    public static string Of(TYPEDESC td, ITypeInfo ti, int depth = 0)
    {
        if (depth > 12) return "…";
        var vt = (VarEnum)(ushort)td.vt;

        switch (vt)
        {
            case VarEnum.VT_PTR:
                return Of(Marshal.PtrToStructure<TYPEDESC>(td.lpValue), ti, depth + 1) + "*";

            case VarEnum.VT_SAFEARRAY:
                return "SAFEARRAY(" + Of(Marshal.PtrToStructure<TYPEDESC>(td.lpValue), ti, depth + 1) + ")";

            case VarEnum.VT_CARRAY:
                return Of(Marshal.PtrToStructure<TYPEDESC>(td.lpValue), ti, depth + 1) + "[]";

            case VarEnum.VT_USERDEFINED:
                try
                {
                    ITypeInfo refTi;
                    string doc;
                    // HREFTYPE tem 32 bits; no .NET Framework a conversão direta de IntPtr estoura com lixo na metade de cima.
                    ti.GetRefTypeInfo(unchecked((int)td.lpValue.ToInt64()), out refTi);
                    var name = TypeLibDumper.NameAndDoc(refTi, -1, out doc);
                    Marshal.ReleaseComObject(refTi);
                    return name ?? "UserDefined";
                }
                catch { return "UserDefined"; }

            default:
                return Scalar(vt);
        }
    }

    private static string Scalar(VarEnum vt)
    {
        switch (vt)
        {
            case VarEnum.VT_EMPTY: return "void";
            case VarEnum.VT_NULL: return "NULL";
            case VarEnum.VT_VOID: return "void";
            case VarEnum.VT_HRESULT: return "HRESULT";
            case VarEnum.VT_I1: return "char";
            case VarEnum.VT_UI1: return "byte";
            case VarEnum.VT_I2: return "short";
            case VarEnum.VT_UI2: return "ushort";
            case VarEnum.VT_I4: return "int";
            case VarEnum.VT_UI4: return "uint";
            case VarEnum.VT_I8: return "long";
            case VarEnum.VT_UI8: return "ulong";
            case VarEnum.VT_INT: return "int";
            case VarEnum.VT_UINT: return "uint";
            case VarEnum.VT_R4: return "float";
            case VarEnum.VT_R8: return "double";
            case VarEnum.VT_CY: return "CURRENCY";
            case VarEnum.VT_DATE: return "DATE";
            case VarEnum.VT_BSTR: return "BSTR";
            case VarEnum.VT_BOOL: return "VARIANT_BOOL";
            case VarEnum.VT_VARIANT: return "VARIANT";
            case VarEnum.VT_DECIMAL: return "DECIMAL";
            case VarEnum.VT_DISPATCH: return "IDispatch";
            case VarEnum.VT_UNKNOWN: return "IUnknown";
            case VarEnum.VT_LPSTR: return "LPSTR";
            case VarEnum.VT_LPWSTR: return "LPWSTR";
            case VarEnum.VT_RECORD: return "RECORD";
            default: return vt.ToString().Replace("VT_", string.Empty);
        }
    }
}

// ---------------------------------------------------------------------------
// Tradução de flags para nomes legíveis
// ---------------------------------------------------------------------------

internal static class Names
{
    public static string TypeKind(TYPEKIND k)
    {
        switch (k)
        {
            case TYPEKIND.TKIND_ENUM: return "enum";
            case TYPEKIND.TKIND_RECORD: return "struct";
            case TYPEKIND.TKIND_MODULE: return "module";
            case TYPEKIND.TKIND_INTERFACE: return "interface";
            case TYPEKIND.TKIND_DISPATCH: return "dispinterface";
            case TYPEKIND.TKIND_COCLASS: return "coclass";
            case TYPEKIND.TKIND_ALIAS: return "typedef";
            case TYPEKIND.TKIND_UNION: return "union";
            default: return k.ToString();
        }
    }

    public static string InvokeKind(INVOKEKIND k)
    {
        switch (k)
        {
            case INVOKEKIND.INVOKE_FUNC: return "method";
            case INVOKEKIND.INVOKE_PROPERTYGET: return "propget";
            case INVOKEKIND.INVOKE_PROPERTYPUT: return "propput";
            case INVOKEKIND.INVOKE_PROPERTYPUTREF: return "propputref";
            default: return k.ToString();
        }
    }

    public static string FuncKind(FUNCKIND k)
    {
        switch (k)
        {
            case FUNCKIND.FUNC_VIRTUAL: return "virtual";
            case FUNCKIND.FUNC_PUREVIRTUAL: return "purevirtual";
            case FUNCKIND.FUNC_NONVIRTUAL: return "nonvirtual";
            case FUNCKIND.FUNC_STATIC: return "static";
            case FUNCKIND.FUNC_DISPATCH: return "dispatch";
            default: return k.ToString();
        }
    }

    public static List<string> ParamFlags(PARAMFLAG f)
    {
        var r = new List<string>(4);
        if ((f & PARAMFLAG.PARAMFLAG_FIN) != 0) r.Add("in");
        if ((f & PARAMFLAG.PARAMFLAG_FOUT) != 0) r.Add("out");
        if ((f & PARAMFLAG.PARAMFLAG_FLCID) != 0) r.Add("lcid");
        if ((f & PARAMFLAG.PARAMFLAG_FRETVAL) != 0) r.Add("retval");
        if ((f & PARAMFLAG.PARAMFLAG_FOPT) != 0) r.Add("optional");
        if ((f & PARAMFLAG.PARAMFLAG_FHASDEFAULT) != 0) r.Add("hasdefault");
        if ((f & PARAMFLAG.PARAMFLAG_FHASCUSTDATA) != 0) r.Add("hascustdata");
        return r;
    }

    public static List<string> FuncFlags(short f)
    {
        var r = new List<string>();
        if ((f & 0x0001) != 0) r.Add("restricted");
        if ((f & 0x0002) != 0) r.Add("source");
        if ((f & 0x0004) != 0) r.Add("bindable");
        if ((f & 0x0008) != 0) r.Add("requestedit");
        if ((f & 0x0010) != 0) r.Add("displaybind");
        if ((f & 0x0020) != 0) r.Add("defaultbind");
        if ((f & 0x0040) != 0) r.Add("hidden");
        if ((f & 0x0080) != 0) r.Add("usesgetlasterror");
        if ((f & 0x0100) != 0) r.Add("defaultcollelem");
        if ((f & 0x0200) != 0) r.Add("uidefault");
        if ((f & 0x0400) != 0) r.Add("nonbrowsable");
        if ((f & 0x0800) != 0) r.Add("replaceable");
        if ((f & 0x1000) != 0) r.Add("immediatebind");
        return r;
    }

    public static List<string> TypeFlags(TYPEFLAGS f)
    {
        var r = new List<string>();
        if ((f & TYPEFLAGS.TYPEFLAG_FAPPOBJECT) != 0) r.Add("appobject");
        if ((f & TYPEFLAGS.TYPEFLAG_FCANCREATE) != 0) r.Add("cancreate");
        if ((f & TYPEFLAGS.TYPEFLAG_FLICENSED) != 0) r.Add("licensed");
        if ((f & TYPEFLAGS.TYPEFLAG_FPREDECLID) != 0) r.Add("predeclid");
        if ((f & TYPEFLAGS.TYPEFLAG_FHIDDEN) != 0) r.Add("hidden");
        if ((f & TYPEFLAGS.TYPEFLAG_FCONTROL) != 0) r.Add("control");
        if ((f & TYPEFLAGS.TYPEFLAG_FDUAL) != 0) r.Add("dual");
        if ((f & TYPEFLAGS.TYPEFLAG_FNONEXTENSIBLE) != 0) r.Add("nonextensible");
        if ((f & TYPEFLAGS.TYPEFLAG_FOLEAUTOMATION) != 0) r.Add("oleautomation");
        if ((f & TYPEFLAGS.TYPEFLAG_FRESTRICTED) != 0) r.Add("restricted");
        if ((f & TYPEFLAGS.TYPEFLAG_FAGGREGATABLE) != 0) r.Add("aggregatable");
        if ((f & TYPEFLAGS.TYPEFLAG_FREPLACEABLE) != 0) r.Add("replaceable");
        if ((f & TYPEFLAGS.TYPEFLAG_FDISPATCHABLE) != 0) r.Add("dispatchable");
        if ((f & TYPEFLAGS.TYPEFLAG_FREVERSEBIND) != 0) r.Add("reversebind");
        if ((f & TYPEFLAGS.TYPEFLAG_FPROXY) != 0) r.Add("proxy");
        return r;
    }

    public static List<string> ImplTypeFlags(IMPLTYPEFLAGS f)
    {
        var r = new List<string>();
        if ((f & IMPLTYPEFLAGS.IMPLTYPEFLAG_FDEFAULT) != 0) r.Add("default");
        if ((f & IMPLTYPEFLAGS.IMPLTYPEFLAG_FSOURCE) != 0) r.Add("source");
        if ((f & IMPLTYPEFLAGS.IMPLTYPEFLAG_FRESTRICTED) != 0) r.Add("restricted");
        if ((f & IMPLTYPEFLAGS.IMPLTYPEFLAG_FDEFAULTVTABLE) != 0) r.Add("defaultvtable");
        return r;
    }

    public static List<string> VarFlags(short f)
    {
        var r = new List<string>();
        if ((f & 0x0001) != 0) r.Add("readonly");
        if ((f & 0x0002) != 0) r.Add("source");
        if ((f & 0x0004) != 0) r.Add("bindable");
        if ((f & 0x0008) != 0) r.Add("requestedit");
        if ((f & 0x0010) != 0) r.Add("displaybind");
        if ((f & 0x0020) != 0) r.Add("defaultbind");
        if ((f & 0x0040) != 0) r.Add("hidden");
        if ((f & 0x0080) != 0) r.Add("restricted");
        if ((f & 0x0100) != 0) r.Add("defaultcollelem");
        if ((f & 0x0200) != 0) r.Add("uidefault");
        if ((f & 0x0400) != 0) r.Add("nonbrowsable");
        if ((f & 0x0800) != 0) r.Add("replaceable");
        if ((f & 0x1000) != 0) r.Add("immediatebind");
        return r;
    }

    public static List<string> LibFlags(short f)
    {
        var r = new List<string>();
        if ((f & 0x01) != 0) r.Add("restricted");
        if ((f & 0x02) != 0) r.Add("control");
        if ((f & 0x04) != 0) r.Add("hidden");
        if ((f & 0x08) != 0) r.Add("hasdiskimage");
        return r;
    }
}

// ---------------------------------------------------------------------------
// Modelo de saída
// ---------------------------------------------------------------------------

internal sealed class DumpRoot
{
    public string GeneratedAtUtc { get; set; }
    public string Tool { get; set; }
    public HostInfo Host { get; set; }
    public SolidEdgeInstall SolidEdge { get; set; }
    public Totals Totals { get; set; }
    private List<TypeLibRecord> _Typelibs = new List<TypeLibRecord>();
    public List<TypeLibRecord> Typelibs { get { return _Typelibs; } set { _Typelibs = value; } }
}

internal sealed class HostInfo
{
    public string Os { get; set; }
    public bool Is64BitProcess { get; set; }
    public string Runtime { get; set; }
    public string Architecture { get; set; }
}

internal sealed class Totals
{
    public int Typelibs { get; set; }
    public int TypelibsFailed { get; set; }
    public int Types { get; set; }
    public int Interfaces { get; set; }
    public int CoClasses { get; set; }
    public int Enums { get; set; }
    public int EnumValues { get; set; }
    public int Structs { get; set; }
    public int Modules { get; set; }
    public int Typedefs { get; set; }
    public int Members { get; set; }
    public int Methods { get; set; }
    public int PropertyGets { get; set; }
    public int PropertyPuts { get; set; }
    public int Parameters { get; set; }
    public int OutParameters { get; set; }
    public int OptionalParameters { get; set; }
    public int EventInterfaceLinks { get; set; }

    public static Totals From(List<TypeLibRecord> libs)
    {
        var t = new Totals { Typelibs = libs.Count, TypelibsFailed = libs.Count(l => l.Error != null) };
        foreach (var lib in libs)
        {
            foreach (var ty in lib.Types)
            {
                t.Types++;
                switch (ty.Kind)
                {
                    case "interface": case "dispinterface": t.Interfaces++; break;
                    case "coclass": t.CoClasses++; break;
                    case "enum": t.Enums++; t.EnumValues += ty.Vars.Count; break;
                    case "struct": case "union": t.Structs++; break;
                    case "module": t.Modules++; break;
                    case "typedef": t.Typedefs++; break;
                }

                t.EventInterfaceLinks += ty.Implements.Count(i => i.Flags.Contains("source"));

                foreach (var m in ty.Members)
                {
                    t.Members++;
                    switch (m.Kind)
                    {
                        case "method": t.Methods++; break;
                        case "propget": t.PropertyGets++; break;
                        case "propput": case "propputref": t.PropertyPuts++; break;
                    }

                    foreach (var p in m.Params)
                    {
                        t.Parameters++;
                        if (p.Flags.Contains("out") && !p.Flags.Contains("retval")) t.OutParameters++;   // [retval] is the return value
                        if (p.Flags.Contains("optional")) t.OptionalParameters++;
                    }
                }
            }
        }

        return t;
    }
}

internal sealed class TypeLibRecord
{
    public string File { get; set; }
    public string FileName { get; set; }
    public string Sha256 { get; set; }
    public long Bytes { get; set; }
    public string FileVersion { get; set; }
    public string FileLastWriteUtc { get; set; }
    public string Name { get; set; }
    public string Doc { get; set; }
    public string Libid { get; set; }
    public short Major { get; set; }
    public short Minor { get; set; }
    public int Lcid { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
    public int TypeCount { get; set; }
    public string Error { get; set; }
    private List<TypeRecord> _Types = new List<TypeRecord>();
    public List<TypeRecord> Types { get { return _Types; } set { _Types = value; } }
}

internal sealed class TypeRecord
{
    public string Name { get; set; }
    public string Kind { get; set; }
    public string Guid { get; set; }
    public short MajorVersion { get; set; }
    public short MinorVersion { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
    public string Doc { get; set; }
    public int SizeInstance { get; set; }
    public short VtableSize { get; set; }
    public string AliasFor { get; set; }
    public string Error { get; set; }
    private List<ImplRecord> _Implements = new List<ImplRecord>();
    public List<ImplRecord> Implements { get { return _Implements; } set { _Implements = value; } }
    private List<MemberRecord> _Members = new List<MemberRecord>();
    public List<MemberRecord> Members { get { return _Members; } set { _Members = value; } }
    private List<VarRecord> _Vars = new List<VarRecord>();
    public List<VarRecord> Vars { get { return _Vars; } set { _Vars = value; } }
}

internal sealed class ImplRecord
{
    public string Name { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
}

internal sealed class MemberRecord
{
    public string Name { get; set; }
    public string Kind { get; set; }
    public int DispId { get; set; }
    public string FuncKind { get; set; }
    public string CallConv { get; set; }
    public short VtblOffset { get; set; }
    public string Returns { get; set; }
    public string EffectiveReturns { get; set; }
    public short OptionalParams { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
    public string Doc { get; set; }
    public string Error { get; set; }
    private List<ParamRecord> _Params = new List<ParamRecord>();
    public List<ParamRecord> Params { get { return _Params; } set { _Params = value; } }
}

internal sealed class ParamRecord
{
    public string Name { get; set; }
    public string Type { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
    public object Default { get; set; }
}

internal sealed class VarRecord
{
    public string Name { get; set; }
    public int DispId { get; set; }
    public string Type { get; set; }
    public string VarKind { get; set; }
    public object Value { get; set; }
    public int? Offset { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
    public string Doc { get; set; }
    public string Error { get; set; }
}

internal sealed class TypelibsRoot
{
    public string GeneratedAtUtc { get; set; }
    public string SourceDirectory { get; set; }
    public int Count { get; set; }
    private List<TypeLibSummary> _Typelibs = new List<TypeLibSummary>();
    public List<TypeLibSummary> Typelibs { get { return _Typelibs; } set { _Typelibs = value; } }
}

internal sealed class TypeLibSummary
{
    public string File { get; set; }
    public string FileName { get; set; }
    public string Sha256 { get; set; }
    public long Bytes { get; set; }
    public string FileVersion { get; set; }
    public string FileLastWriteUtc { get; set; }
    public string Name { get; set; }
    public string Doc { get; set; }
    public string Libid { get; set; }
    public short Major { get; set; }
    public short Minor { get; set; }
    public int Lcid { get; set; }
    private List<string> _Flags = new List<string>();
    public List<string> Flags { get { return _Flags; } set { _Flags = value; } }
    public int TypeCount { get; set; }
    public int MemberCount { get; set; }
    public string Error { get; set; }
}

/// <summary>
/// The Solid Edge install whose Program folder holds the typelibs, read from its setup key
/// (HKLM\SOFTWARE\Siemens\Solid Edge\Version NNN\CurrentVersion; older releases used
/// "Unigraphics Solutions"). <c>Build</c> there is the real build ("223.00.13.005 x64") — Edge.exe's
/// FileVersion stays at the base release (223.00.00.101) after maintenance packs. Recorded in api.json
/// so an index always says which build it describes.
/// </summary>
internal sealed class SolidEdgeInstall
{
    public string Product { get; set; }
    public string Build { get; set; }
    public int? Language { get; set; }
    public string ProgramFolder { get; set; }

    public static SolidEdgeInstall Find(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return null;
        try
        {
            var target = Path.GetFullPath(folder).TrimEnd('\\');
            foreach (var rootKey in new[] { @"SOFTWARE\Siemens\Solid Edge", @"SOFTWARE\Unigraphics Solutions\Solid Edge" })
            {
                using (var se = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(rootKey))
                {
                    if (se == null) continue;
                    foreach (var version in se.GetSubKeyNames())
                    {
                        using (var cv = se.OpenSubKey(version + @"\CurrentVersion"))
                        {
                            if (cv == null) continue;
                            var path = (cv.GetValue("PathName") ?? cv.GetValue("InstallPath")) as string;
                            if (string.IsNullOrEmpty(path) || !string.Equals(Path.GetFullPath(path).TrimEnd('\\'), target, StringComparison.OrdinalIgnoreCase)) continue;
                            int lcid;
                            return new SolidEdgeInstall
                            {
                                Product = cv.GetValue("BaseProduct") as string,
                                Build = cv.GetValue("Build") as string,
                                Language = int.TryParse(Convert.ToString(cv.GetValue("InstalledLanguage"), CultureInfo.InvariantCulture), out lcid) ? lcid : (int?)null,
                                ProgramFolder = path,
                            };
                        }
                    }
                }
            }
        }
        catch (System.Security.SecurityException) { }   // registry unreadable: the dump is still valid, it just does not name its build
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        catch (ArgumentException) { }
        return null;
    }
}
}
