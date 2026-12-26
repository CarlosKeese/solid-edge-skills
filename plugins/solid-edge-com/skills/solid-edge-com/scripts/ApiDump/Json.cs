using System;
using System.Collections;
using System.Globalization;
using System.IO;

namespace SeApiRecon.ApiDump
{
/// <summary>
/// Escreve os registros do inventário em JSON: propriedades públicas em camelCase, sem as nulas, recuo de 2.
/// Direto no arquivo: são ~45 MB, que não precisam existir inteiros na memória.
/// </summary>
internal static class Json
{
    public static void Write(TextWriter w, object value) { Write(w, value, 0); }

    private static void Write(TextWriter w, object value, int depth)
    {
        if (value == null) { w.Write("null"); return; }
        if (value is string) { Quote(w, (string)value); return; }
        if (value is IList) { WriteList(w, (IList)value, depth); return; }
        if (value.GetType().IsPrimitive || value is decimal) { w.Write(Scalar(value)); return; }

        var first = true;
        w.Write('{');
        foreach (var p in value.GetType().GetProperties())
        {
            var v = p.GetValue(value, null);
            if (v == null) continue;
            NewLine(w, depth + 1, ref first);
            Quote(w, char.ToLowerInvariant(p.Name[0]) + p.Name.Substring(1));
            w.Write(": ");
            Write(w, v, depth + 1);
        }
        Close(w, depth, first, '}');
    }

    private static void WriteList(TextWriter w, IList list, int depth)
    {
        var first = true;
        w.Write('[');
        foreach (var v in list) { NewLine(w, depth + 1, ref first); Write(w, v, depth + 1); }
        Close(w, depth, first, ']');
    }

    private static void NewLine(TextWriter w, int depth, ref bool first)
    {
        if (!first) w.Write(',');
        first = false;
        w.Write("\r\n");
        for (var i = 0; i < depth; i++) w.Write("  ");
    }

    private static void Close(TextWriter w, int depth, bool empty, char bracket)
    {
        var ignored = true;
        if (!empty) NewLine(w, depth, ref ignored);
        w.Write(bracket);
    }

    /// <summary>true/false, inteiro, ou o menor decimal que volta ao mesmo valor. NaN e infinito não existem em JSON.</summary>
    public static string Scalar(object value)
    {
        if (value is bool) return (bool)value ? "true" : "false";
        if (value is double || value is float)
        {
            var d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (double.IsNaN(d) || double.IsInfinity(d)) return "null";
            return ((IFormattable)value).ToString("R", CultureInfo.InvariantCulture);
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    public static void Quote(TextWriter w, string s)
    {
        w.Write('"');
        foreach (var c in s)
        {
            if (c == '"' || c == '\\') { w.Write('\\'); w.Write(c); }
            else if (c == '\n') w.Write("\\n");
            else if (c == '\r') w.Write("\\r");
            else if (c == '\t') w.Write("\\t");
            else if (c < ' ' || char.IsSurrogate(c) || c == '\u2028' || c == '\u2029') w.Write("\\u" + ((int)c).ToString("x4"));
            else w.Write(c);
        }
        w.Write('"');
    }
}
}
