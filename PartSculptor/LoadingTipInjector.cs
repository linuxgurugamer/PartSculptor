using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using KSP.Localization;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class LoadingTipInjector : MonoBehaviour
    {
        private const string ConfigNodeName = "PARTSCULPTOR_LOADING_TIPS";

        private IEnumerator Start()
        {
            string[] tips = ReadTips();
            if (tips.Length == 0)
                yield break;

            // Allow the loading screen to initialize before looking for its states.
            for (int attempt = 0; attempt < 120; attempt++)
            {
                if (TryInject(tips))
                    yield break;
                yield return null;
            }

            Log.Warning("[PartSculptor] Loading tips: no compatible loading screen found.");
        }

        private static string[] ReadTips()
        {
            var tips = new List<string>();
            try
            {
                string path = Path.Combine(KSPUtil.ApplicationRootPath,
                    "GameData/PartSculptor/PluginData/LoadingTips.cfg");
                if (!File.Exists(path))
                    return tips.ToArray();

                ConfigNode root = ConfigNode.Load(path);
                ConfigNode node = root == null ? null : root.GetNode(ConfigNodeName);
                if (node == null)
                    return tips.ToArray();

                bool enabled;
                if (bool.TryParse(node.GetValue("enabled"), out enabled) && !enabled)
                    return tips.ToArray();

                foreach (string value in node.GetValues("tip"))
                {
                    string tip = value.Trim();
                    if (tip.StartsWith("#", StringComparison.Ordinal))
                        tip = Localizer.Format(tip);
                    if (!string.IsNullOrWhiteSpace(tip) && !tips.Contains(tip))
                        tips.Add(tip);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[PartSculptor] Loading tips: " + ex);
            }
            return tips.ToArray();
        }

        private static bool TryInject(string[] Tips)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance | BindingFlags.Static;
            bool found = false;
            int added = 0;
            try
            {
                foreach (LoadingScreen screen in Resources.FindObjectsOfTypeAll<LoadingScreen>())
                {
                    Type type = screen.GetType();
                    FieldInfo field = type.GetField("screens", flags);
                    PropertyInfo property = type.GetProperty("Screens", flags);
                    IEnumerable states = field != null ? field.GetValue(screen) as IEnumerable : null;
                    if (states == null && property != null)
                        states = property.GetValue(screen, null) as IEnumerable;
                    if (states == null)
                        continue;

                    foreach (object state in states)
                    {
                        if (state == null || state.GetType().IsValueType)
                            continue;
                        FieldInfo tipField = state.GetType().GetField("tips", flags);
                        if (tipField == null || tipField.FieldType != typeof(string[]) || tipField.IsInitOnly)
                            continue;
                        string[] original = tipField.GetValue(state) as string[];
                        if (original == null || original.Length == 0)
                            continue;
                        found = true;
                        var merged = new List<string>(original);
                        var seen = new HashSet<string>(original, StringComparer.Ordinal);
                        foreach (string tip in Tips)
                            if (seen.Add(tip))
                                merged.Add(tip);
                        if (merged.Count != original.Length)
                        {
                            tipField.SetValue(state, merged.ToArray());
                            added += merged.Count - original.Length;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[PartSculptor] Loading tips injection: " + ex);
            }
            if (found)
                Log.Info("[PartSculptor] Loading tips: added " + added + " entries across loading screens.");
            return found;
        }
    }
}
