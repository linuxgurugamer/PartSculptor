// Effect groups, shared definitions and individual emitter bindings.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using UnityEngine;
using UnityEngine.Rendering;

using ClickThroughFix;

using static PartSculptor.RegisterToolbar;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExporter
    {
        private static IEnumerable<ConfigNode> WeldEffectStanzas(ConfigNode config)
        {
            return config.nodes.Cast<ConfigNode>().Where(n => n.name == "EFFECTS" || n.name.StartsWith("EFFECTS:", StringComparison.Ordinal));
        }

        internal static IEnumerable<string> WeldEffectTransforms(ConfigNode node)
        {
            foreach (ConfigNode.Value value in node.values)
            {
                if (IsWeldTransformField(value.name) && !string.IsNullOrEmpty(value.value))
                {
                    yield return value.value;
                }
            }

            foreach (ConfigNode child in node.nodes)
            {
                foreach (string name in WeldEffectTransforms(child))
                {
                    yield return name;
                }
            }
        }
        private static bool IsWeldEffectField(string field)
        {
            return field.EndsWith("EffectName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("effectName", StringComparison.OrdinalIgnoreCase);
        }
        private static IEnumerable<string> WeldEffectReferences(ConfigNode node)
        {
            foreach (ConfigNode.Value value in node.values)
            {
                if (IsWeldEffectField(value.name) && !string.IsNullOrEmpty(value.value))
                {
                    yield return value.value;
                }
            }

            foreach (ConfigNode child in node.nodes)
            {
                foreach (string name in WeldEffectReferences(child))
                {
                    yield return name;
                }
            }
        }
        private static void PlanWeldEffects(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }
            // Compare the authored definitions before source-local transform renames.
            Dictionary<WeldSource, string> identities = sources.ToDictionary(s => s, s => s.Part.partInfo.name + "\n" +
                string.Join("\n", WeldEffectStanzas(s.Config).Select(WeldSignature).ToArray()));
            Dictionary<string, List<WeldSource>> owners = new Dictionary<string, List<WeldSource>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                // Include referenced names even if the source has no EFFECTS definition.
                var names = WeldEffectStanzas(source.Config).SelectMany(n => n.nodes.Cast<ConfigNode>().Select(g => g.name))
                    .Concat(WeldConfigModules(source.Config).SelectMany(WeldEffectReferences)).Distinct(StringComparer.Ordinal);
                foreach (string name in names)
                {
                    List<WeldSource> list;
                    if (!owners.TryGetValue(name, out list))
                    {
                        owners.Add(name, list = new List<WeldSource>());
                    }

                    list.Add(source);
                }
            }
            HashSet<string> used = new HashSet<string>(owners.Keys, StringComparer.Ordinal);
            HashSet<string> defined = new HashSet<string>(sources.SelectMany(source => WeldEffectStanzas(source.Config))
                .SelectMany(stanza => stanza.nodes.Cast<ConfigNode>()).Select(group => group.name), StringComparer.Ordinal);
            foreach (string name in owners.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                if (!defined.Contains(name))
                {
                    continue;
                }

                List<IGrouping<string, WeldSource>> groups = owners[name].GroupBy(source => identities[source], StringComparer.Ordinal).ToList();
                if (groups.Count < 2)
                {
                    continue;
                }

                int ordinal = 0;
                foreach (var group in groups)
                {
                    string renamed;
                    do
                    {
                        renamed = name + "_weld_" + (++ordinal).ToString(CultureInfo.InvariantCulture);
                    }
                    while (!used.Add(renamed));
                    foreach (WeldSource source in group)
                    {
                        source.EffectNames.Add(name, renamed);
                    }
                }
            }
            PlanRcsRunningEffects(sources, identities, used);
            PlanSharedEffectTransforms(sources, identities);
        }
        // Each running effect with independently controlled nozzles needs its own
        // playback state. All other groups still use the common source stanza.
        private static void PlanRcsRunningEffects(List<WeldSource> sources, Dictionary<WeldSource, string> identities,
            HashSet<string> used)
        {
            HashSet<string> reserved = null;
            int emitter = 0;
            foreach (var group in sources.GroupBy(s => identities[s], StringComparer.Ordinal))
            {
                var controllers = group.SelectMany(s => WeldConfigModules(s.Config)
                    .Where(m => m.GetValue("name") == "ModuleRCSFX" && s.RcsThrusterNames.ContainsKey(m))
                    .Select(m => new { Source = s, Module = m, Effect = m.GetValue("runningEffectName") }))
                    .Where(x => !string.IsNullOrWhiteSpace(x.Effect)).ToArray();
                foreach (var repeated in controllers.GroupBy(x => x.Effect, StringComparer.Ordinal))
                {
                    string name = repeated.Key;
                    if (group.Count() == 1 && repeated.Count() == 1)
                    {
                        continue;
                    }

                    var definitions = WeldEffectStanzas(group.First().Config).SelectMany(n => n.GetNodes(name)).ToArray();
                    if (definitions.Length == 0)
                    {
                        continue;
                    }

                    foreach (var item in repeated)
                    {
                        string stem = name + "_" + item.Source.RcsThrusterNames[item.Module];
                        string unique = stem;
                        int suffix = 0;
                        while (!used.Add(unique))
                        {
                            unique = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                        }

                        item.Source.RcsRunningEffects.Add(item.Module, unique);
                        var source = item.Source;
                        Dictionary<string, string> local = new Dictionary<string, string>(source.TransformNames, StringComparer.Ordinal);
                        string nozzle = source.RcsOriginalTargets[item.Module];
                        local[nozzle] = source.RcsThrusterNames[item.Module];
                        // Some parts use separate particle anchors. Keep those at their
                        // authored offsets while restricting lookup to this source.
                        foreach (string target in definitions.SelectMany(WeldEffectTransforms).Distinct(StringComparer.Ordinal))
                        {
                            if (target == nozzle || group.Count() == 1)
                            {
                                continue;
                            }

                            var anchors = source.Model.GetComponentsInChildren<Transform>(false).Where(t => t.name == target &&
                                t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                            if (anchors.Length == 0)
                            {
                                continue;
                            }

                            if (reserved == null)
                            {
                                reserved = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true))
                                    .Select(t => t.name).Concat(sources.SelectMany(s => s.TransformNames.Values))
                                    .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name))), StringComparer.Ordinal);
                            }

                            string alias;
                            do
                            {
                                alias = "weld_rcs_fx_" + (++emitter).ToString(CultureInfo.InvariantCulture);
                            }
                            while (!reserved.Add(alias));
                            local[target] = alias;
                            foreach (var anchor in anchors)
                            {
                                source.LegacyTransforms.Add(new WeldLegacyTransform
                                {
                                    Name = alias,
                                    Parent = anchor,
                                    Position = Vector3.zero,
                                    Rotation = Quaternion.identity,
                                    Scale = Vector3.one
                                });
                            }
                        }
                        source.RcsEmitterNames.Add(item.Module, local);
                    }
                    // Preserve the original group when a different field still uses it.
                    if (!group.Any(s => WeldConfigModules(s.Config).Any(m =>
                        WeldEffectReferences(m).Count(value => value == name) > (s.RcsRunningEffects.ContainsKey(m) &&
                            m.GetValue("runningEffectName") == name ? 1 : 0))))
                    {
                        foreach (var source in group)
                        {
                            source.PrivateRcsGroups.Add(name);
                        }
                    }
                }
            }
        }
        // A shared particle definition needs one transform name present at every
        // emitter. Keep module bindings independent, including each RCS nozzle group.
        private static void PlanSharedEffectTransforms(List<WeldSource> sources, Dictionary<WeldSource, string> identities)
        {
            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.TransformNames.Values)
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((s, i) => WeldWrapperName(s, i))), StringComparer.Ordinal);
            int ordinal = 0;
            foreach (var group in sources.GroupBy(s => identities[s], StringComparer.Ordinal))
            {
                if (group.Count() < 2)
                {
                    continue;
                }

                foreach (var duplicate in group.Skip(1))
                {
                    duplicate.UsesSharedEffects = true;
                    duplicate.SharedEffectOwner = group.First();
                }
                var targets = WeldEffectStanzas(group.First().Config).SelectMany(n => n.nodes.Cast<ConfigNode>())
                    .Where(effect => !group.First().PrivateRcsGroups.Contains(effect.name)).SelectMany(WeldEffectTransforms)
                    .Distinct(StringComparer.Ordinal);
                foreach (string target in targets)
                {
                    if (group.Select(s => s.TransformNames.ContainsKey(target) ? s.TransformNames[target] : target)
                        .Distinct(StringComparer.Ordinal).Count() == 1)
                    {
                        continue;
                    }

                    if (ordinal == 0)
                    {
                        used.UnionWith(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)).Select(t => t.name));
                    }

                    string alias;
                    do
                    {
                        alias = "weld_fx_" + (++ordinal).ToString(CultureInfo.InvariantCulture);
                    }
                    while (!used.Add(alias));
                    foreach (WeldSource source in group)
                    {
                        if (source.EffectTransformNames == null)
                        {
                            source.EffectTransformNames = new Dictionary<string, string>(source.TransformNames, StringComparer.Ordinal);
                        }

                        source.EffectTransformNames[target] = alias;
                        foreach (Transform nozzle in source.Model.GetComponentsInChildren<Transform>(false))
                        {
                            if (nozzle.name == target && nozzle.gameObject.activeInHierarchy && nozzle.GetComponentInParent<Part>() == source.Part)
                            {
                                source.LegacyTransforms.Add(new WeldLegacyTransform
                                {
                                    Name = alias,
                                    Parent = nozzle,
                                    Position = Vector3.zero,
                                    Rotation = Quaternion.identity,
                                    Scale = Vector3.one
                                });
                            }
                        }
                    }
                }
            }
        }
        private static void RemapWeldEffectReferences(ConfigNode node, Dictionary<string, string> names)
        {
            foreach (ConfigNode.Value value in node.values)
            {
                string replacement;
                if (IsWeldEffectField(value.name) && !string.IsNullOrEmpty(value.value) && names.TryGetValue(value.value, out replacement))
                {
                    value.value = replacement;
                }
            }
            foreach (ConfigNode child in node.nodes)
            {
                RemapWeldEffectReferences(child, names);
            }
        }
        private static void RecordPlannedEffect(WeldPlan plan, WeldSource source, string original, ConfigNode output, string stanza, bool independent)
        {
            if (plan == null)
            {
                return;
            }

            WeldEffectPlan effect = new WeldEffectPlan
            {
                Owner = plan.PartLookup[source.Part],
                OriginalName = original,
                OutputName = output.name,
                OutputConfig = output,
                Stanza = stanza,
                Independent = independent
            };
            effect.Contributors.Add(effect.Owner);
            if (!independent)
            {
                foreach (var duplicate in plan.Sources.Where(s => s.SharedEffectOwner == source))
                {
                    effect.Contributors.Add(plan.PartLookup[duplicate.Part]);
                }
            }

            HashSet<string> names = new HashSet<string>(WeldEffectTransforms(output), StringComparer.Ordinal);
            effect.Emitters.AddRange(plan.Transforms.Where(t => t.Include && effect.Contributors.Contains(t.Owner) && names.Contains(t.OutputName)));
            foreach (var emitter in effect.Emitters)
            {
                emitter.TransformGroup = emitter.OutputName;
            }

            effect.Shared = effect.Emitters.Any(t => t.Owner != effect.Owner);
            foreach (var item in plan.Modules.Where(m => m.ProducesModule && m.OutputConfig != null))
            {
                if (effect.Contributors.Contains(item.Owner) && WeldEffectReferences(item.OutputConfig).Contains(effect.OutputName))
                {
                    item.Effects.Add(effect);
                    effect.Consumers.Add(item);
                    effect.Running |= item.OutputConfig.GetValues("runningEffectName").Contains(effect.OutputName);
                }
            }

            effect.Shared |= !independent && (effect.Contributors.Count > 1 || effect.Consumers.Count > 1);
            // Plugins may play groups by convention. Report unreferenced definitions
            // separately without deleting them from the existing export.
            if (effect.Consumers.Count == 0)
            {
                plan.UnusedEffects.Add(effect);
            }
            else
            {
                plan.Effects.Add(effect);
            }
        }

        internal static void CopyWeldEffects(ConfigNode cfg, List<WeldSource> sources, WeldPlan plan = null)
        {
            Dictionary<string, ConfigNode> stanzas = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
            HashSet<string> signatures = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                // The first copy supplies shared groups. Each RCS controller
                // additionally supplies its own running group.
                if (source.UsesSharedEffects && source.RcsRunningEffects.Count == 0)
                {
                    continue;
                }

                Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (ConfigNode original in WeldEffectStanzas(source.Config))
                {
                    ConfigNode target;
                    if (!stanzas.TryGetValue(original.name, out target))
                    {
                        target = cfg.AddNode(original.name);
                        stanzas.Add(original.name, target);
                    }
                    foreach (ConfigNode.Value value in original.values)
                    {
                        if (!target.GetValues(value.name).Contains(value.value))
                        {
                            target.AddValue(value.name, value.value);
                        }
                    }
                    // Repeated copies of the same engine share the same effect definitions and
                    // named transforms; preserve intentional repeats within a source stanza.
                    foreach (ConfigNode effect in original.nodes)
                    {
                        foreach (var pair in source.RcsRunningEffects)
                        {
                            if (pair.Key.GetValue("runningEffectName") != effect.name)
                            {
                                continue;
                            }

                            var local = Copy(effect, pair.Value);
                            RemapWeldTransformReferences(local, source.RcsEmitterNames[pair.Key]);
                            target.AddNode(local);
                            RecordPlannedEffect(plan, source, effect.name, local, original.name, true);
                        }
                        if (source.UsesSharedEffects || source.PrivateRcsGroups.Contains(effect.name))
                        {
                            continue;
                        }

                        string renamed;
                        ConfigNode copy = Copy(effect, source.EffectNames.TryGetValue(effect.name, out renamed) ? renamed : effect.name);
                        RemapWeldTransformReferences(copy, source.EffectTransformNames ?? source.TransformNames);
                        string signature = original.name + "\n" + WeldSignature(copy);
                        int count;
                        counts.TryGetValue(signature, out count);
                        counts[signature] = count + 1;
                        if (signatures.Add(signature + "\n" + count.ToString(CultureInfo.InvariantCulture)))
                        {
                            target.AddNode(copy);
                            RecordPlannedEffect(plan, source, effect.name, copy, original.name, false);
                        }
                    }
                }
            }
        }

        // ModuleColorChanger normally scans the entire PART model. A welded model
        // contains unrelated emissive meshes, so resolve its original renderer
        // selection before combining any identical controller definitions.
        internal static bool HasWeldColorChanger(WeldSource source)
        {
            return WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleColorChanger");
        }
        private static ConfigNode WeldColorRendererConfig(WeldSource source, ConfigNode module)
        {
            string id = module.GetValue("moduleID") ?? "colorChanger";
            ConfigNode loaded = source.Part.partInfo.partConfig;
            if (loaded != null)
            {
                var matches = WeldConfigModules(loaded).Where(m => m.GetValue("name") == "ModuleColorChanger" &&
                    (m.GetValue("moduleID") ?? "colorChanger") == id).ToArray();
                if (matches.Length == 1)
                {
                    return matches[0];
                }
            }
            return module;
        }
        private static IEnumerable<Renderer> WeldColorRenderers(WeldSource source, ConfigNode module)
        {
            ConfigNode filters = WeldColorRendererConfig(source, module);
            HashSet<string> included = new HashSet<string>(filters.GetValues("includedRenderer"), StringComparer.Ordinal);
            HashSet<string> excluded = new HashSet<string>(filters.GetValues("excludedRenderer"), StringComparer.Ordinal);
            return source.Model.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled &&
                (r is MeshRenderer || r is SkinnedMeshRenderer) && r.GetComponentInParent<Part>() == source.Part &&
                (included.Count == 0 || included.Contains(r.name)) && !excluded.Contains(r.name));
        }
        private static void ScopeWeldColorChanger(ConfigNode definition, List<WeldEngineModuleGroup> group,
            List<WeldSource> sources, HashSet<string> used)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in group)
            {
                WeldSource source = entry.Source;
                int index = sources.IndexOf(source);
                foreach (Renderer renderer in WeldColorRenderers(source, entry.Module))
                {
                    string name = renderer.name;
                    // Leave uniquely named renderers intact (other modules can refer
                    // to these names). Reserve source-specific names only for collisions.
                    if (!source.TransformNames.ContainsKey(name) && sources.Any(other => other != source &&
                        other.Model.GetComponentsInChildren<Transform>(false).Any(t =>
                            t.GetComponentInParent<Part>() == other.Part && t.name == name)))
                    {
                        ReserveWeldAnimationTransformName(source, name, index, used);
                    }

                    string exportedName = WeldExportTransformName(source, renderer.transform);
                    names.Add(exportedName);
                    // Extra skinned visuals on the same transform are emitted as
                    // independent identity children by the MU writer.
                    var mesh = renderer.transform.GetComponent<MeshRenderer>();
                    int skins = renderer.transform.GetComponents<SkinnedMeshRenderer>().Count(r => r.enabled && r.gameObject.activeInHierarchy);
                    int extras = Math.Max(0, skins - (mesh != null && mesh.enabled ? 0 : 1));
                    for (int i = 1; i <= extras; ++i)
                    {
                        names.Add(exportedName + "_skin_" + i);
                    }
                }
            }
            // Existing engine transform remaps can intentionally share a name. Do
            // not permit a renderer whitelist to reach a source outside this group.
            HashSet<WeldSource> groupSources = new HashSet<WeldSource>(group.Select(g => g.Source));
            foreach (WeldSource other in sources.Where(s => !groupSources.Contains(s)))
            {
                if (other.Model.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled &&
                    r.GetComponentInParent<Part>() == other.Part && names.Contains(WeldExportTransformName(other, r.transform))))
                {
                    throw new InvalidOperationException("Cannot isolate welded color changer renderer names on " + other.Part.partInfo.title);
                }
            }
            // Empty include lists are wildcard searches in the stock controller.
            // Never allow an unresolved source binding to become a global search.
            if (names.Count == 0)
            {
                string absent = "weld_missing_color_renderer";
                while (!used.Add(absent))
                {
                    absent += "_";
                }

                names.Add(absent);
            }
            while (definition.HasValue("includedRenderer"))
            {
                definition.RemoveValue("includedRenderer");
            }

            while (definition.HasValue("excludedRenderer"))
            {
                definition.RemoveValue("excludedRenderer");
            }

            foreach (string name in names.OrderBy(n => n, StringComparer.Ordinal))
            {
                definition.AddValue("includedRenderer", name);
            }

            Log.Info("[weld-light] scoped ModuleColorChanger; moduleID=" + definition.GetValue("moduleID") +
                "; renderers=" + string.Join(", ", names.OrderBy(n => n, StringComparer.Ordinal).ToArray()));
        }

        // Keep native legacy effects as PART values, without synthesizing EFFECTS
        // or changing the engine module type. Static snapshots omit engine effects.
        private static bool IsNativeEngineEffect(ConfigNode.Value field)
        {
            if (!field.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase) &&
                !field.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string[] fields = field.value.Split(',');
            switch (fields[fields.Length - 1].Trim().ToLowerInvariant())
            {
                case "running":
                case "power":
                case "engage":
                case "disengage":
                case "flameout":
                    return true;
                default:
                    return false;
            }
        }
        internal static void RecordLegacyWeldEffects(WeldPlan plan)
        {
            // CopyWeldValues keeps every repeated value from the first supplying source.
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in plan.Sources)
            {
                foreach (var fields in source.Config.values.Cast<ConfigNode.Value>().GroupBy(v => v.name))
                {
                    if (!seen.Add(fields.Key))
                    {
                        continue;
                    }

                    foreach (var value in fields.Where(IsNativeEngineEffect))
                    {
                        var owner = plan.PartLookup[source.Part];
                        WeldEffectPlan record = new WeldEffectPlan
                        {
                            Owner = owner,
                            Legacy = true,
                            Stanza = "PART",
                            OriginalName = value.name,
                            OutputName = value.name,
                            OutputConfig = new ConfigNode("PART"),
                            Running = value.value.Split(',').Last().Trim().Equals("running", StringComparison.OrdinalIgnoreCase)
                        };
                        record.OutputConfig.AddValue(value.name, value.value);
                        record.Contributors.Add(owner);
                        foreach (var engine in plan.Modules.Where(m => m.ProducesModule && m.ModuleName == "ModuleEngines"))
                        {
                            engine.Effects.Add(record);
                            record.Consumers.Add(engine);
                        }
                        record.Shared = record.Consumers.Count > 1;
                        if (record.Consumers.Count == 0)
                        {
                            plan.UnusedEffects.Add(record);
                        }
                        else
                        {
                            plan.Effects.Add(record);
                        }
                    }
                }
            }
        }

        private static string[] WeldNativeValues(WeldSource source, string key, bool removeFunctionality)
        {
            return !removeFunctionality || !WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleEngines")
                ? source.Config.GetValues(key)
                : source.Config.values.Cast<ConfigNode.Value>().Where(v => v.name == key && !IsNativeEngineEffect(v))
                .Select(v => v.value).ToArray();
        }
    }
}
