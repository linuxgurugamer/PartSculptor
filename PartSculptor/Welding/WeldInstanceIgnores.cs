using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PartSculptor
{
    // The key is local to a source part and to the chosen config basis. Repeated
    // module names remain separately addressable, even on two identical parts.
    internal sealed class WeldInstanceIgnores
    {
        private readonly Dictionary<Part, HashSet<string>> byPart = new Dictionary<Part, HashSet<string>>();
        internal static string Key(string name, int occurrence)
        {
            return name + "\u001f" + occurrence.ToString(CultureInfo.InvariantCulture);
        }
        internal static string Name(string key)
        {
            return key.Substring(0, key.LastIndexOf('\u001f'));
        }
        // Read-only view of the current selections. Keep group choices separate
        // so clearing a group restores its previous per-instance settings.
        internal HashSet<string> Types
        {
            get; private set;
        }
        internal static WeldInstanceIgnores Combine(WeldInstanceIgnores instances, HashSet<string> types)
        {
            if (types == null)
            {
                return instances;
            }

            var view = instances == null ? new WeldInstanceIgnores() : (WeldInstanceIgnores)instances.MemberwiseClone();
            view.Types = types;
            return view;
        }
        internal bool Any => byPart.Count != 0 || (Types != null && Types.Count != 0);
        internal static bool IsTypeIgnored(string type, HashSet<string> ignoredModules)
        {
            return ignoredModules != null && !string.IsNullOrEmpty(type) && type != "Welded" && (ignoredModules.Contains(type) || (WeldRules.IsControlSurfaceGroup(type) &&
                ignoredModules.Any(WeldRules.IsControlSurfaceGroup)));
        }

        internal bool Omits(Part part, string key)
        {
            return IsTypeIgnored(Name(key), Types) || ForPart(part).Contains(key);
        }
        internal void Clear()
        {
            byPart.Clear();
        }
        internal IEnumerable<string> ForPart(Part part)
        {
            HashSet<string> keys;
            return byPart.TryGetValue(part, out keys) ? keys : Enumerable.Empty<string>();
        }
        internal bool Contains(Part part, string name, int occurrence)
        {
            return ForPart(part).Contains(Key(name, occurrence));
        }
        internal void Set(Part part, string name, int occurrence, bool value)
        {
            HashSet<string> keys;
            if (!byPart.TryGetValue(part, out keys))
            {
                if (!value)
                {
                    return;
                }

                byPart.Add(part, keys = new HashSet<string>(StringComparer.Ordinal));
            }
            if (value)
            {
                keys.Add(Key(name, occurrence));
            }
            else
            {
                keys.Remove(Key(name, occurrence));
                if (keys.Count == 0)
                {
                    byPart.Remove(part);
                }
            }
        }
    }
}
