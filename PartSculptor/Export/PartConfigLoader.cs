using System;
using System.IO;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static class PartConfigLoader
    {
        internal static string OriginalPath(Part part)
        {
            return Path.GetFullPath(part.GetPartFilePath());
        }

        internal static string ReadText(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Original part config not found: " + path);
            return File.ReadAllText(path);
        }

        // Individual exports always read a fresh snapshot, including on revalidation.
        internal static OriginalPartConfig LoadOriginal(Part part)
        {
            string path = OriginalPath(part);
            string text = ReadText(path);
            return Resolve(part.partInfo, path, text, ParseOriginalFile(path, text));
        }

        // Weld sessions can reuse a parsed root for several PARTs in the same file.
        internal static OriginalPartConfig Resolve(AvailablePart info, string path, string text, ConfigNode root)
        {
            return new OriginalPartConfig(path, text, FindOriginalPart(info, path, root));
        }
    }
}
