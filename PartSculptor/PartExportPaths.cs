using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static class PartExportPaths
    {
        // Use ASCII explicitly, not \w (which also accepts Unicode characters).
        private static readonly Regex ValidName = new Regex(@"\A[A-Za-z0-9_-]+\z", RegexOptions.CultureInvariant);
        private static readonly Regex DeviceName = new Regex(@"\A(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal const string ExportDirectory = "PartSculptor/Exports";
        internal const string FuelConfigExportDirectory = "PartSculptor/ExportedParts";

        internal const string GeneratedPartsDirectory = "PartSculptor/GeneratedParts";
        internal const string WeldExportRoot = "PartSculptor/ExportedPart";
        internal static string WeldExportDirectory => WeldExportRoot + (EditorDriver.editorFacility == EditorFacility.SPH ? "/SPH" : "/VAB");
        internal static string[] WeldExportDirectories()
        {
            // Keep legacy welds discoverable; never move existing files or change their MODEL URLs.
            return new[] { WeldExportRoot + "/VAB", WeldExportRoot + "/SPH", ExportDirectory };
        }
        internal static string WeldExportPath(string directory)
        {
            return Path.GetFullPath(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), directory));
        }
        internal static string WeldExportUrl(string name, string destination)
        {
            if (NameError(name) != null)
            {
                throw new ArgumentException("Invalid welded part name.");
            }

            string actual = Path.GetFullPath(destination);
            StringComparison comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            foreach (string directory in WeldExportDirectories())
            {
                if (string.Equals(Path.Combine(WeldExportPath(directory), name), actual, comparison))
                {
                    return directory + "/" + name;
                }
            }

            throw new InvalidOperationException("Export path does not match the welded part name or a supported weld directory.");
        }

        internal static bool WeldNameInUse(string name)
        {
            return NameInUse(name, WeldExportPath(WeldExportDirectory));
        }


        // Explicit procedural exports use Exports. Only editor placement uses
        // GeneratedParts for its persistent backing files.
        internal static string ParentFor(PartExportKind kind, bool editorPlacement = false)
        {
            if (editorPlacement && kind != PartExportKind.Generated)
            {
                throw new ArgumentException("Only generated parts have editor backing files.", nameof(editorPlacement));
            }

            switch (kind)
            {
                case PartExportKind.Sculpted:
                    return Path.GetFullPath(ExportParent());
                case PartExportKind.Generated:
                    return Path.GetFullPath(editorPlacement ? GeneratedPartsParent() : ExportParent());
                case PartExportKind.Welded:
                    return WeldExportPath(WeldExportDirectory);
                case PartExportKind.FuelConfigured:
                    return WeldExportPath(FuelConfigExportDirectory);
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        internal static string ExportParent()
        {
            return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), ExportDirectory);
        }
        internal static string GeneratedPartsParent()
        {
            return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), GeneratedPartsDirectory);
        }
        internal static bool NameInUse(string name, string parent)
        {
            foreach (AvailablePart loaded in PartLoader.LoadedPartsList)
            {
                if (string.Equals(NormalizePartName(loaded.name), NormalizePartName(name), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            // A generated editor part and an explicit export share the same KSP part-name namespace.
            foreach (string folder in new[] { parent, ExportParent(), GeneratedPartsParent(), WeldExportPath(FuelConfigExportDirectory) }.Concat(WeldExportDirectories().Select(WeldExportPath)).Distinct())
            {
                if (Directory.Exists(folder))
                {
                    foreach (string existing in Directory.GetFileSystemEntries(folder))
                    {
                        if (string.Equals(NormalizePartName(Path.GetFileName(existing)), NormalizePartName(name), StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        internal static string NameError(string name)
        {
            return string.IsNullOrEmpty(name) || name.Length > 80 || !ValidName.IsMatch(name)
                ? "Enter 1-80 letters, numbers, underscores or dashes. No spaces."
                : DeviceName.IsMatch(name) ? "That name is reserved by Windows." : null;
        }

        // Attachment IDs share the character set, without the part-name length or device restrictions.
        internal static bool ValidAttachmentId(string key)
        {
            return ValidName.IsMatch(key);
        }

        internal static string SuggestName(string original, PartExportKind kind)
        {
            if (kind == PartExportKind.Generated)
            {
                return SuggestGeneratedName();
            }

            if (kind == PartExportKind.FuelConfigured)
            {
                return SuggestFuelName(original);
            }

            bool welded = kind == PartExportKind.Welded;
            Settings.Load();
            string prefix = welded ? ScaleUserSettings.WeldPartNamePrefix : ScaleUserSettings.ExportPartNamePrefix;
            string stem = Regex.Replace(original ?? "", "[^A-Za-z0-9_-]+", "_");
            if (stem.Length == 0)
            {
                stem = "Part";
            }

            string parent = ParentFor(kind);
            for (int i = 1; i < 10000; ++i)
            {
                string suffix = welded ? (i == 1 ? "_Welded" : "_Welded_" + i.ToString(CultureInfo.InvariantCulture)) :
                    (i == 1 ? "_Morphed" : "_Morphed_" + i.ToString(CultureInfo.InvariantCulture));
                string candidate = prefix + stem.Substring(0, Math.Min(stem.Length, 80 - prefix.Length - suffix.Length)) + suffix;
                if (NameError(candidate) == null && !NameInUse(candidate, parent))
                {
                    return candidate;
                }
            }
            throw new InvalidOperationException("No unused suggested name was found. Enter a new name.");
        }

        private static string SuggestGeneratedName()
        {
            string parent = ParentFor(PartExportKind.Generated);
            for (int i = 1; i < 10000; ++i)
            {
                string candidate = i == 1 ? "ProceduralPart" : "ProceduralPart_" + i.ToString(CultureInfo.InvariantCulture);
                if (!NameInUse(candidate, parent))
                {
                    return candidate;
                }
            }
            throw new InvalidOperationException("No unused procedural part name was found.");
        }

        private static string SuggestFuelName(string original)
        {
            string parent = ParentFor(PartExportKind.FuelConfigured);
            string stem = Regex.Replace(original ?? "Part", "[^A-Za-z0-9_-]+", "_");
            if (stem.Length > 55)
            {
                stem = stem.Substring(0, 55);
            }

            for (int i = 1; i < 10000; ++i)
            {
                string candidate = stem + "_Fuel" + (i == 1 ? "" : "_" + i.ToString(CultureInfo.InvariantCulture));
                if (NameError(candidate) == null && !NameInUse(candidate, parent))
                {
                    return candidate;
                }
            }
            throw new IOException("Cannot allocate a unique fuel-configured part name.");
        }
    }
}
