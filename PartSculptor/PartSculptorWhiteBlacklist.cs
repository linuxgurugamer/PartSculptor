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
        private static readonly HashSet<string> ignoredModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] keys = { "lockScaling", "lockVertexDeformation",
            "lockGeometryTransforms", "lockWelding", "lockPart" };

        private static string Normalize(string name)
        {
            return (name ?? "").Trim().Replace('_', '.');
        }

        private static void Load()
        {
            if (loaded || GameDatabase.Instance == null || !GameDatabase.Instance.IsReady())
            {
                return;
            }

            foreach (string key in keys)
            {
                locks[key] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            foreach (ConfigNode node in PartSculptorRuleConfig.Nodes("LOCKS"))
            {
                foreach (string value in node.GetValues("ignoreModule"))
                {
                    string name = (value ?? "").Trim();
                    if (name.Length != 0)
                    {
                        ignoredModules.Add(name);
                    }
                }
                foreach (string key in keys)
                {
                    foreach (string value in node.GetValues(key))
                    {
                        string name = Normalize(value);
                        if (name.Length != 0)
                        {
                            locks[key].Add(name);
                        }
                    }
                }
            }
            loaded = true;
        }

        internal static bool IgnoreModule(string moduleName)
        {
            return WeldRules.FilterSource(moduleName) || LegacyIgnoredModule(moduleName);
        }

        internal static bool LegacyIgnoredModule(string moduleName)
        {
            Load();
            return loaded && ignoredModules.Contains((moduleName ?? "").Trim());
        }

        private static bool PartNameLocked(Part part, string key)
        {
            string name = Normalize(part.partInfo != null ? part.partInfo.name : part.name);
            return locks["lockPart"].Contains(name) || locks[key].Contains(name);
        }

        internal static string WeldingLockReason(Part part)
        {
            if (part == null)
            {
                return null;
            }

            Load();
            return !loaded ? null : PartNameLocked(part, "lockWelding") ? "PartSculptor config: welding locked" : null;
        }

        internal static bool Locked(Part part, string key)
        {
            if (part == null)
            {
                return false;
            }

            Load();
            return !loaded ? false : key == "lockWelding" ? WeldingLockReason(part) != null : PartNameLocked(part, key);
        }
    }
}
