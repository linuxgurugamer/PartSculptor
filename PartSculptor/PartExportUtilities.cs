using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using UnityEngine;

namespace PartSculptor
{
    // Shared configuration operations for sculpted, generated and welded parts.
    internal static partial class PartExportUtilities
    {
        internal static bool SkipValue(string key)
        {
            return key == "mesh" || key == "scale" || key == "rescaleFactor" || key == "node_attach" ||
                key.StartsWith("node_stack_", StringComparison.Ordinal) || key == "name" || key == "title" ||
                key == "mass" || key == "cost" || key == "CrewCapacity" || key == "CoMOffset" ||
                key == "CoLOffset" || key == "CoPOffset" || key == "PartSculptorBakedExport";
        }

        internal static string Number(double n)
        {
            return double.IsNaN(n) || double.IsInfinity(n)
                ? throw new InvalidOperationException("Non-finite part value.")
                : n.ToString("R", CultureInfo.InvariantCulture);
        }
        internal static string Vector(Vector3 v)
        {
            return Number(v.x) + ", " + Number(v.y) + ", " + Number(v.z);
        }
        internal static string NormalizePartName(string s)
        {
            return (s ?? "").Replace('_', '.');
        }

        internal static double ConfigNumber(ConfigNode cfg, string key, double fallback)
        {
            double value;
            return double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? value : fallback;
        }

        internal static ConfigNode Copy(ConfigNode source)
        {
            return Copy(source, source.name);
        }
        internal static ConfigNode Copy(ConfigNode source, string name)
        {
            ConfigNode result = new ConfigNode(name);
            foreach (ConfigNode.Value v in source.values)
            {
                result.AddValue(v.name, v.value);
            }

            foreach (ConfigNode child in source.nodes)
            {
                result.AddNode(Copy(child));
            }

            return result;
        }

        internal static void WriteConfigNode(StringBuilder text, ConfigNode node, int depth)
        {
            string indent = new string('\t', depth);
            text.Append(indent).AppendLine(node.name);
            text.Append(indent).AppendLine("{");
            foreach (ConfigNode.Value value in node.values)
            {
                text.Append(indent).Append('\t').Append(value.name).Append(" = ").AppendLine(value.name == "description"
                    ? (value.value ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n") : value.value);
            }

            foreach (ConfigNode child in node.nodes)
            {
                WriteConfigNode(text, child, depth + 1);
            }

            text.Append(indent).AppendLine("}");
        }

        internal static ConfigNode ParseOriginalFile(string path, string snapshot)
        {
            // Parse exactly the disk snapshot, never a GameDatabase node or MM cache.
            if (!string.Equals(Path.GetExtension(path), ".cfg", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Expected an original .cfg file, not a database/cache: " + path);
            }

            ConfigNode root = ConfigNode.Parse(snapshot) ?? throw new InvalidOperationException("Cannot parse original part config: " + path);

            return root;
        }

        internal static ConfigNode FindOriginalPart(AvailablePart info, string path, ConfigNode root)
        {
            ConfigNode[] candidates = root.name == "PART" ? new[] { root } : root.GetNodes("PART");
            ConfigNode result = null;
            foreach (ConfigNode candidate in candidates)
            {
                // KSP normalizes underscores in internal part names to dots.
                string candidateName = candidate.GetValue("name");
                if (string.IsNullOrEmpty(candidateName) ||
                    !string.Equals(NormalizePartName(candidateName), NormalizePartName(info.name), StringComparison.Ordinal))
                {
                    continue;
                }

                if (result != null)
                {
                    throw new InvalidOperationException("More than one matching PART in original config: " + path);
                }

                result = candidate;
            }
            return result ?? throw new InvalidOperationException("No matching literal PART block in original config: " + path + ". Use the loaded config for parts created or renamed by patches.");
        }

        // Locate direct PART display fields without reserializing the CFG (weld comments must survive).
        internal static Match[] PartDisplayFields(string text, string key)
        {
            List<Match> fields = new List<Match>();
            int depth = 0;
            foreach (Match line in Regex.Matches(text, @"[^\r\n]+(?:\r?\n|$)"))
            {
                string code = line.Value.Trim();
                if (code.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                if (code.IndexOf('=') >= 0)
                {
                    if (depth == 1 && Regex.IsMatch(code, @"^" + Regex.Escape(key) + @"\s*="))
                    {
                        fields.Add(line);
                    }

                    continue;
                }
                int comment = code.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0)
                {
                    code = code.Substring(0, comment);
                }

                foreach (char ch in code)
                {
                    if (ch == '{')
                    {
                        ++depth;
                    }
                    else if (ch == '}')
                    {
                        --depth;
                    }
                }
            }
            return fields.ToArray();
        }
        internal static string ReadPartDisplayField(string text, string key)
        {
            Match[] fields = PartDisplayFields(text, key);
            if (fields.Length == 0)
            {
                return null;
            }

            string line = fields[0].Value;
            // Only whitespace-prefixed // marks an inline comment here; https:// is literal text.
            string value = line.Substring(line.IndexOf('=') + 1).Trim();
            int comment = value.IndexOf(" //", StringComparison.Ordinal);
            if (comment >= 0)
            {
                value = value.Substring(0, comment).TrimEnd();
            }

            return value;
        }
        internal static string SetPartDisplayField(string text, string key, string value)
        {
            Match[] fields = PartDisplayFields(text, key);
            if (fields.Length == 0)
            {
                Match opening = Regex.Match(text, @"(?m)^\s*PART\s*\{[ \t]*\r?\n");
                return !opening.Success
                    ? throw new InvalidOperationException("Cannot locate the PART opening for localization.")
                    : text.Insert(opening.Index + opening.Length, "\t" + key + " = " + value + Environment.NewLine);
            }
            for (int i = fields.Length - 1; i >= 0; --i)
            {
                string oldLine = fields[i].Value.TrimEnd('\r', '\n');
                int comment = oldLine.IndexOf(" //", StringComparison.Ordinal);
                string suffix = comment < 0 ? "" : oldLine.Substring(comment);
                string replacement = i == 0 ? "\t" + key + " = " + value + suffix + Environment.NewLine :
                    (suffix.Length == 0 ? "" : "\t" + suffix.TrimStart() + Environment.NewLine);
                text = text.Remove(fields[i].Index, fields[i].Length).Insert(fields[i].Index, replacement);
            }
            return text;
        }
    }
}
