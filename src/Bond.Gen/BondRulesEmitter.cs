using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Bond;
using Bond.Author;

namespace Bond.Gen
{
    public static class BondRulesEmitter
    {
        public static string Emit<TNames>(string ns, List<BondRuleRows.Loaded> rows, ref TNames names, out List<string> errors)
            where TNames : struct, IRuleNames
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try { return EmitInvariant(ns, rows, ref names, out errors); }
            finally { CultureInfo.CurrentCulture = culture; }
        }

        static string EmitInvariant<TNames>(string ns, List<BondRuleRows.Loaded> rows, ref TNames names, out List<string> errors)
            where TNames : struct, IRuleNames
        {
            errors = new List<string>();
            var texts = new List<string>();
            var words = new List<string>();
            byte[] buffer = new byte[2048];
            foreach (var row in rows)
            {
                string label = row.Name ?? ("row " + row.Index.ToString(CultureInfo.InvariantCulture));
                if (!row.Ok) { errors.Add(BondRuleRows.FileName + ": " + label + ": " + row.Reason + (row.Error != null ? " (" + row.Error + ")" : "")); continue; }
                ReactorDef on = row.Rule.On;
                TextResult w = RuleText.Write(ref on, buffer, ref names);
                if (!w.Ok) { errors.Add(label + ": the rule cannot be written as text: " + w.Error); continue; }
                texts.Add(Encoding.UTF8.GetString(buffer, 0, w.Position));
                RuleWords.Write(ref on, ref names, out string said);
                words.Add(said ?? "");

            }
            if (errors.Count > 0) return null;

            var sb = new StringBuilder();
            sb.Append("namespace ").AppendLine(ns);
            sb.AppendLine("{");
            sb.AppendLine("    public static class BondGeneratedRules");
            sb.AppendLine("    {");
            sb.Append("        public const int Count = ").Append(rows.Count.ToString(CultureInfo.InvariantCulture)).AppendLine(";");
            List(sb, "Names", rows.ConvertAll(r => r.Name ?? ""));
            List(sb, "Texts", texts);
            List(sb, "Words", words);
            sb.Append("        public static readonly ulong[] Hashes = { ");
            for (int i = 0; i < rows.Count; i++) sb.Append(i > 0 ? ", " : "").Append("0x").Append(rows[i].Rule.Hash.ToString("X16", CultureInfo.InvariantCulture)).Append("UL");
            sb.AppendLine(" };");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static void List(StringBuilder sb, string name, List<string> values)
        {
            sb.Append("        public static readonly string[] ").Append(name).AppendLine(" =");
            sb.AppendLine("        {");
            foreach (string v in values) sb.Append("            ").Append(v == null ? "null" : Quote(v)).AppendLine(",");
            sb.AppendLine("        };");
        }

        static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20 || c == '\u0085' || c == '\u2028' || c == '\u2029') sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
