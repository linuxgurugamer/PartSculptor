using System;
using System.Collections.Generic;

namespace PartSculptor
{
    // These are global GameDatabase nodes, not PartModule instances.
    internal static class PartSculptorWhiteBlacklist
    {
        private static readonly Dictionary<string, HashSet<string>> locks =
            new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private static bool loaded;
        private static readonly string[] keys = { "lockScaling", "lockVertexDeformation",
            "lockGeometryTransforms", "lockWelding", "lockPart" };

        private static string Normalize(string name)
        { return (name ?? "").Trim().Replace('_', '.'); }

        private static void Load()
        {
            if (loaded || GameDatabase.Instance == null || !GameDatabase.Instance.IsReady()) return;
            foreach (string key in keys) locks[key] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("PARTSCULPTORWHITEBLACKLIST"))
            {
                foreach (string key in keys)
                    foreach (string value in node.GetValues(key))
                    {
                        string name = Normalize(value);
                        if (name.Length != 0) locks[key].Add(name);
                    }
            }
            loaded = true;
        }

        internal static bool Locked(Part part, string key)
        {
            if (part == null) return false;
            Load();
            if (!loaded) return false;
            string name = Normalize(part.partInfo != null ? part.partInfo.name : part.name);
            return locks["lockPart"].Contains(name) || locks[key].Contains(name);
        }
    }
}
