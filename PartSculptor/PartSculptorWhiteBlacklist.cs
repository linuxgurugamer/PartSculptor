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
        private static readonly HashSet<string> weldingLockedModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                foreach (string value in node.GetValues("ignoreModule"))
                {
                    string name = (value ?? "").Trim();
                    if (name.Length != 0) ignoredModules.Add(name);
                }
                foreach (string value in node.GetValues("excludePartsWithModule"))
                {
                    string name = (value ?? "").Trim();
                    if (name.Length != 0) weldingLockedModules.Add(name);
                }
                foreach (string key in keys)
                    foreach (string value in node.GetValues(key))
                    {
                        string name = Normalize(value);
                        if (name.Length != 0) locks[key].Add(name);
                    }
            }
            loaded = true;
        }

        internal static bool IgnoreModule(string moduleName)
        {
            Load();
            return loaded && ignoredModules.Contains((moduleName ?? "").Trim());
        }

        private static bool PartNameLocked(Part part, string key)
        {
            string name = Normalize(part.partInfo != null ? part.partInfo.name : part.name);
            return locks["lockPart"].Contains(name) || locks[key].Contains(name);
        }

        // A module lock excludes the entire source part, including static snapshots.
        // Check live module names, class inheritance and loaded configurations even
        // when the module is disabled or cannot be instantiated by KSP.
        private static string WeldingLockedModule(Part part)
        {
            if (weldingLockedModules.Count == 0) return null;
            if (part.Modules != null)
                foreach (PartModule module in part.Modules)
                {
                    if (module == null) continue;
                    string name = (module.moduleName ?? "").Trim();
                    if (weldingLockedModules.Contains(name)) return name;
                    for (Type type = module.GetType(); type != null; type = type.BaseType)
                        if (weldingLockedModules.Contains(type.Name)) return type.Name;
                }
            ConfigNode config = part.partInfo == null ? null : part.partInfo.partConfig;
            if (config != null)
                foreach (ConfigNode module in config.GetNodes("MODULE"))
                    foreach (string value in module.GetValues("name"))
                    {
                        string name = (value ?? "").Trim();
                        if (weldingLockedModules.Contains(name)) return name;
                    }
            return null;
        }

        internal static string WeldingLockReason(Part part)
        {
            if (part == null) return null;
            Load();
            if (!loaded) return null;
            if (PartNameLocked(part, "lockWelding")) return "PartSculptor config: welding locked";
            string module = WeldingLockedModule(part);
            return module == null ? null : "PartSculptor config: welding locked by module " + module;
        }

        internal static bool Locked(Part part, string key)
        {
            if (part == null) return false;
            Load();
            if (!loaded) return false;
            if (key == "lockWelding") return WeldingLockReason(part) != null;
            return PartNameLocked(part, key);
        }
    }
}
