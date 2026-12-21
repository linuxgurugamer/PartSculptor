using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static class PartExportLocalization
    {
        internal static string ResolveDisplayText(string value)
        {
            return string.IsNullOrEmpty(value)
                ? ""
                : Regex.IsMatch(value, @"^#[A-Za-z0-9_-]+$") ? KSP.Localization.Localizer.Format(value) : value;
        }
        private static string LocalizationKey(string name, string field)
        {
            // Escape separators injectively, so A-B and A_B cannot share a localization key.
            return "#LOC_PartSculptor_" + name.Replace("_", "_5F").Replace("-", "_2D") + "_" + field;
        }
        internal static string LocalizationValue(string value)
        {
            return (value ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
        }
        internal static void WriteLocalizedPartConfig(string folder, string name, string text, string title = null, string description = null)
        {
            title = title ?? ResolveDisplayText(ReadPartDisplayField(text, "title") ?? name);
            description = description ?? ResolveDisplayText(ReadPartDisplayField(text, "description"));
            string titleKey = LocalizationKey(name, "title"), descriptionKey = LocalizationKey(name, "description");
            StringBuilder localization = new StringBuilder();
            localization.AppendLine("Localization").AppendLine("{").AppendLine("\ten-us").AppendLine("\t{");
            localization.Append("\t\t").Append(titleKey).Append(" = ").AppendLine(LocalizationValue(title));
            localization.Append("\t\t").Append(descriptionKey).Append(" = ").AppendLine(LocalizationValue(description));
            localization.AppendLine("\t}").AppendLine("}");
            File.WriteAllText(Path.Combine(folder, "Localization.cfg"), localization.ToString(), new UTF8Encoding(false));
            text = SetPartDisplayField(text, "title", titleKey);
            text = SetPartDisplayField(text, "description", descriptionKey);
            File.WriteAllText(Path.Combine(folder, "part.cfg"), text, new UTF8Encoding(false));
        }
        // New files are not yet registered with KSP's localizer during live compilation or export management.
        internal static string ResolveExportLocalization(string folder, string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("#LOC_PartSculptor_", StringComparison.Ordinal))
            {
                return value;
            }

            string path = Path.Combine(folder, "Localization.cfg");
            if (File.Exists(path))
            {
                foreach (string line in File.ReadLines(path))
                {
                    string trimmed = line.TrimStart();
                    int equals = trimmed.IndexOf('=');
                    if (equals >= 0 && trimmed.Substring(0, equals).TrimEnd() == value)
                    {
                        return trimmed.Substring(equals + 1).TrimStart(' ', '\t');
                    }
                }
            }

            return ResolveDisplayText(value);
        }

        // All generated exports use the PartSculptor subcategory, independent of source category.
        internal static void AddExportOrganizer(ConfigNode cfg)
        {
            foreach (ConfigNode node in cfg.nodes.Cast<ConfigNode>().ToArray())
            {
                if (IsExportOrganizerNode(node))
                {
                    cfg.RemoveNode(node);
                }
            }

            cfg.AddNode("VABORGANIZER:NEEDS[VABOrganizer]").AddValue("organizerSubcategory", "morphed");
        }
        private static bool IsExportOrganizerNode(ConfigNode node)
        {
            return node.name.Equals("VABORGANIZER", StringComparison.OrdinalIgnoreCase) ||
                node.name.StartsWith("VABORGANIZER:", StringComparison.OrdinalIgnoreCase);
        }
        // Preserve existing search tags and append missing whole words only.
        internal static bool EnsureExportTags(ConfigNode cfg)
        {
            string tags = cfg.GetValue("tags") ?? "";
            HashSet<string> words = new HashSet<string>(Regex.Split(tags.Trim(), @"\s+"), StringComparer.OrdinalIgnoreCase);
            string updated = tags.TrimEnd();
            foreach (string tag in new[] { "weld", "welded" })
            {
                if (words.Add(tag))
                {
                    updated += (updated.Length == 0 ? "" : " ") + tag;
                }
            }

            if (updated == tags)
            {
                return false;
            }

            cfg.SetValue("tags", updated, true);
            return true;
        }
        internal static string EnsureExportOrganizer(string text, Func<ConfigNode, bool> removeExcludedModules)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ConfigNode[] before = cfg.GetNodes("VABORGANIZER:NEEDS[VABOrganizer]");
            string previous = before.Length == 1 && cfg.nodes.Cast<ConfigNode>().Count(IsExportOrganizerNode) == 1
                && before[0].GetValues("organizerSubcategory").Length == 1
                ? before[0].GetValue("organizerSubcategory") : null;
            bool modulesRemoved = removeExcludedModules(cfg);
            bool tagsChanged = EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            if (!modulesRemoved && !tagsChanged && previous == cfg.GetNode("VABORGANIZER:NEEDS[VABOrganizer]").GetValue("organizerSubcategory"))
            {
                return text;
            }

            StringBuilder result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
    }
}
