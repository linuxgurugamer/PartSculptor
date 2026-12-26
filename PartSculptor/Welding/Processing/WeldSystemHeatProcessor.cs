// Linked SystemHeat controllers: heat interfaces, radiators and radiator glow.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

using UnityEngine;

using static PartSculptor.RegisterToolbar;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExporter
    {
        internal const string SystemHeatName = "ModuleSystemHeat";
        internal const string SystemHeatRadiatorName = "ModuleSystemHeatRadiator";
        internal const string SystemHeatAnimatorName = "ModuleSystemHeatColorAnimator";
        internal const string SystemHeatHandler = "SystemHeat";

        // Summed by the merge, so they never separate two radiators. The last three
        // are leftovers in some SystemHeat patches which the controller never reads.
        private static readonly string[] SystemHeatRadiatorFreeFields = { "moduleID", "systemHeatModuleID",
            "scalarModuleID", "maxEnergyTransfer", "convectiveArea",
            "usePhysicalTemperatureModeling", "maxRadiatorTemperature", "emissivity" };
        private static readonly string[] SystemHeatAnimatorFreeFields = { "moduleID", "includedTransformList",
            "useRate", "animRate", "toggleInEditor", "toggleInFlight" };

        // One source controller and its private output definition. ConfigNodes can be
        // shared by repeated source parts, so identity always includes the source.
        private sealed class SystemHeatItem
        {
            internal WeldSource Source;
            internal ConfigNode Module, Definition;
            internal SystemHeatItem Heat, Animator, Target;
            internal bool RadiatorOnly;
            internal string Loop = "0";
            internal SystemHeatItem Output => Target ?? this;
        }

        private static bool IsSystemHeatReference(string field) =>
            field.IndexOf("HeatModuleID", StringComparison.OrdinalIgnoreCase) >= 0;

        // SystemHeat resolves controllers by ID and stores flux by radiator ID.
        // Repeated IDs in one part therefore overwrite each other. Merge compatible
        // radiators and give every remaining controller an unambiguous identity.
        private static void PlanWeldSystemHeat(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            List<SystemHeatItem> heats = new List<SystemHeatItem>();
            List<SystemHeatItem> radiators = new List<SystemHeatItem>();
            List<SystemHeatItem> animators = new List<SystemHeatItem>();
            foreach (var source in sources)
            {
                foreach (var module in WeldConfigModules(source.Config).Where(m => RetainWeldConfigModule(source, m)))
                {
                    string type = module.GetValue("name");
                    var list = type == SystemHeatName ? heats : type == SystemHeatRadiatorName ? radiators :
                        type == SystemHeatAnimatorName ? animators : null;
                    list?.Add(new SystemHeatItem { Source = source, Module = module, Definition = Copy(module) });
                }
            }

            if (heats.Count == 0 && radiators.Count == 0)
            {
                return;
            }

            foreach (var item in heats.Concat(radiators))
            {
                ReadSystemHeatLiveValues(item);
            }

            foreach (var heat in heats)
            {
                var consumers = SystemHeatConsumers(heat.Source).Where(m => ResolveSystemHeat(heat.Source, m, heats) == heat).ToArray();
                heat.RadiatorOnly = consumers.Length != 0 && consumers.All(m => m.GetValue("name") == SystemHeatRadiatorName);
            }

            bool merge = WeldHandlerRegistry.MergeHandler(WeldRules.Find(SystemHeatRadiatorName)) != null;
            if (merge && WeldRules.Find(SystemHeatName)?.Handler == SystemHeatHandler)
            {
                foreach (var group in heats.Where(h => h.RadiatorOnly).GroupBy(SystemHeatInterfaceKey, StringComparer.Ordinal))
                {
                    MergeSystemHeatItems(group.ToList(), (result, modules) =>
                        WeldNumber(result, modules, "volume", 10, v => v.Sum()));
                }
            }

            foreach (var radiator in radiators)
            {
                radiator.Heat = ResolveSystemHeat(radiator.Source, radiator.Module, heats)?.Output;
                radiator.Animator = ResolveSystemHeatAnimator(radiator, animators);
            }

            var groups = (merge ? radiators.GroupBy(SystemHeatRadiatorKey, StringComparer.Ordinal).Select(g => g.ToList()) :
                radiators.Select(r => new List<SystemHeatItem> { r })).ToList();
            foreach (var group in groups)
            {
                MergeSystemHeatItems(group, MergeWeldSystemHeatRadiator);
            }

            AssignSystemHeatIds(heats, "heatModule");
            foreach (var heat in heats.Where(h => h.Target == null && h.Loop != "0"))
            {
                // The controller otherwise starts in loop 0, unlike its source part.
                heat.Definition.SetValue("currentLoopID", heat.Loop, true);
            }

            AssignSystemHeatIds(radiators, "radiator");
            foreach (var radiator in radiators.Where(r => r.Target == null && r.Heat != null))
            {
                radiator.Definition.SetValue("systemHeatModuleID", radiator.Heat.Definition.GetValue("moduleID"), true);
            }

            PlanSystemHeatAnimators(sources, groups, animators, merge &&
                WeldRules.Find(SystemHeatAnimatorName)?.Handler == SystemHeatHandler);
            BindSystemHeatConsumers(sources, heats);

            foreach (var item in heats.Concat(radiators).Concat(animators))
            {
                CommitSystemHeatItem(item);
            }

            if (radiators.Count > 1)
            {
                Log.Info("[weld-heat] radiators=" + radiators.Count + " -> " + radiators.Count(r => r.Target == null) +
                    "; heat interfaces=" + heats.Count + " -> " + heats.Count(h => h.Target == null));
            }
        }

        // Every module, other than the interface itself, which names an interface.
        // Engine copies are represented by their retained definition.
        private static IEnumerable<ConfigNode> SystemHeatConsumers(WeldSource source) =>
            WeldConfigModules(source.Config).Where(m => RetainWeldConfigModule(source, m) &&
                m.GetValue("name") != SystemHeatName && (m.GetValue("name") == SystemHeatRadiatorName ||
                m.values.Cast<ConfigNode.Value>().Any(v => IsSystemHeatReference(v.name))));

        // Mirrors ModuleUtils.FindHeatModule: the named interface, or else the first.
        private static SystemHeatItem ResolveSystemHeat(WeldSource source, string id, List<SystemHeatItem> heats)
        {
            var configured = WeldConfigModules(source.Config).Where(m => m.GetValue("name") == SystemHeatName &&
                !IsBakedWeldModule(source.Part, m) && !IsIgnoredWeldModule(m)).ToArray();
            var match = configured.FirstOrDefault(m => (m.GetValue("moduleID") ?? "heatModule") == id) ?? configured.FirstOrDefault();
            if (match == null)
            {
                return null;
            }

            return FindSystemHeatItem(source, match, heats);
        }

        // A controller removed as an engine copy lives on in the first engine.
        private static SystemHeatItem FindSystemHeatItem(WeldSource source, ConfigNode module, List<SystemHeatItem> items)
        {
            WeldEngineModuleGroup provider;
            while (source.DuplicateEngineModules.Contains(module) && source.MergeProviders.TryGetValue(module, out provider))
            {
                source = provider.Source;
                module = provider.Module;
            }

            return items.FirstOrDefault(i => i.Source == source && i.Module == module);
        }

        private static SystemHeatItem ResolveSystemHeat(WeldSource source, ConfigNode consumer, List<SystemHeatItem> heats)
        {
            var references = consumer.values.Cast<ConfigNode.Value>().Where(v => IsSystemHeatReference(v.name)).ToArray();
            return ResolveSystemHeat(source, references.Length == 0 ? null : references[0].value, heats);
        }

        // An animator can follow a radiator only if nothing else on the part drives it.
        private static SystemHeatItem ResolveSystemHeatAnimator(SystemHeatItem radiator, List<SystemHeatItem> animators)
        {
            string id = radiator.Module.GetValue("scalarModuleID");
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            var modules = WeldConfigModules(radiator.Source.Config).ToArray();
            var match = modules.FirstOrDefault(m => m.GetValue("name") == SystemHeatAnimatorName && m.GetValue("moduleID") == id);
            bool shared = modules.Any(m => m.GetValue("name") != SystemHeatRadiatorName &&
                m.values.Cast<ConfigNode.Value>().Any(v => v.name != "moduleID" && v.name != "name" && v.value == id));
            return match == null || shared ? null : FindSystemHeatItem(radiator.Source, match, animators);
        }

        private static string SystemHeatSignature(ConfigNode module, string[] free)
        {
            var copy = Copy(module);
            foreach (string field in free)
            {
                copy.RemoveValues(field);
            }

            // Patches list the same fields in different orders.
            return module.name + "\n" + string.Join("\n", copy.values.Cast<ConfigNode.Value>()
                .Select(v => v.name + "=" + v.value).OrderBy(v => v, StringComparer.Ordinal)
                .Concat(copy.nodes.Cast<ConfigNode>().Select(WeldSignature).OrderBy(v => v, StringComparer.Ordinal)).ToArray());
        }

        private static string SystemHeatInterfaceKey(SystemHeatItem heat) =>
            heat.Loop + "\n" + SystemHeatSignature(heat.Definition, new[] { "moduleID", "volume", "currentLoopID" });

        private static string SystemHeatRadiatorKey(SystemHeatItem radiator)
        {
            var copy = Copy(radiator.Definition);
            copy.RemoveNodes("RESOURCE");
            copy.RemoveNodes("temperatureCurve");
            string key = SystemHeatSignature(copy, SystemHeatRadiatorFreeFields);
            key += "\ninterface=" + (radiator.Heat == null ? "" : SystemHeatIdentity(radiator.Heat));
            key += "\nanimator=" + (radiator.Animator != null ?
                SystemHeatSignature(radiator.Animator.Definition, SystemHeatAnimatorFreeFields) :
                string.IsNullOrEmpty(radiator.Module.GetValue("scalarModuleID")) ? "" : SystemHeatIdentity(radiator));
            // Heat output is additive only for curves sampled at the same temperatures.
            // Any other curve stays independent, and so does an unreadable one.
            string[] shape = SystemHeatCurveShape(radiator.Definition);
            return key + "\ncurve=" + (shape == null ? SystemHeatIdentity(radiator) : string.Join(";", shape));
        }

        private static string SystemHeatIdentity(SystemHeatItem item) =>
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item.Source).ToString(CultureInfo.InvariantCulture) + ":" +
            Array.IndexOf(WeldConfigModules(item.Source.Config).ToArray(), item.Module).ToString(CultureInfo.InvariantCulture);

        private static double[][] SystemHeatCurve(ConfigNode module)
        {
            var nodes = module.GetNodes("temperatureCurve");
            if (nodes.Length != 1 || nodes[0].GetValues("key").Length == 0)
            {
                return null;
            }

            List<double[]> keys = new List<double[]>();
            foreach (string text in nodes[0].GetValues("key"))
            {
                string[] parts = text.Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                double[] values = new double[parts.Length];
                if (parts.Length != 2 && parts.Length != 4)
                {
                    return null;
                }

                for (int i = 0; i < parts.Length; ++i)
                {
                    if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                        double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    {
                        return null;
                    }
                }

                keys.Add(values);
            }
            return keys.OrderBy(k => k[0]).ToArray();
        }

        // Temperature positions, and whether each key has explicit tangents.
        private static string[] SystemHeatCurveShape(ConfigNode module) =>
            SystemHeatCurve(module)?.Select(k => Number(k[0]) + "/" + k.Length).ToArray();

        internal static void MergeWeldSystemHeatRadiator(ConfigNode result, IList<ConfigNode> modules)
        {
            WeldNumber(result, modules, "maxEnergyTransfer", 0, v => v.Sum());
            // An omitted convective area is one, not zero.
            WeldNumber(result, modules, "convectiveArea", 1, v => v.Sum());
            if (!modules.Any(m => m.HasValue("convectiveArea")))
            {
                result.SetValue("convectiveArea", Number(modules.Count), true);
            }

            MergeWeldResourceRates(result, modules);
            var curves = modules.Select(SystemHeatCurve).ToArray();
            ConfigNode curve = new ConfigNode("temperatureCurve");
            for (int i = 0; i < curves[0].Length; ++i)
            {
                // Values and tangents are both linear in the summed output.
                double[] sum = curves[0][i].Select((value, field) => field == 0 ? value : curves.Sum(c => c[i][field])).ToArray();
                curve.AddValue("key", string.Join(" ", sum.Select(Number).ToArray()));
            }
            result.RemoveNodes("temperatureCurve");
            result.AddNode(curve);
        }

        private static void MergeSystemHeatItems(List<SystemHeatItem> group, Action<ConfigNode, IList<ConfigNode>> combine)
        {
            if (group.Count < 2)
            {
                return;
            }

            var first = group[0];
            combine(first.Definition, group.Select(g => Copy(g.Definition)).ToList());
            first.Source.GeneralModuleCopies.Add(first.Module, group.Count);
            foreach (var duplicate in group.Skip(1))
            {
                duplicate.Target = first;
            }
        }

        private static void CommitSystemHeatItem(SystemHeatItem item)
        {
            if (item.Target == null)
            {
                item.Source.MergedDefinitions[item.Module] = item.Definition;
                return;
            }

            item.Source.MergedModules.Add(item.Module);
            item.Source.MergeProviders[item.Module] = new WeldEngineModuleGroup { Source = item.Target.Source, Module = item.Target.Module };
        }

        // Preserve the first use of each ID; other mods can refer to it.
        private static void AssignSystemHeatIds(IEnumerable<SystemHeatItem> items, string fallback, IEnumerable<string> occupied = null)
        {
            var retained = items.Where(i => i.Target == null).ToArray();
            HashSet<string> used = new HashSet<string>(occupied ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            HashSet<string> reserved = new HashSet<string>(used.Concat(retained.Select(i => i.Definition.GetValue("moduleID") ?? "")), StringComparer.Ordinal);
            foreach (var item in retained)
            {
                string id = item.Definition.GetValue("moduleID");
                if (string.IsNullOrEmpty(id))
                {
                    id = fallback;
                }

                string unique = id;
                for (int i = 2; used.Contains(unique) || (unique != id && reserved.Contains(unique)); ++i)
                {
                    unique = id + "_weld_" + i.ToString(CultureInfo.InvariantCulture);
                }

                used.Add(unique);
                item.Definition.SetValue("moduleID", unique, true);
            }
        }

        private static void BindSystemHeatConsumers(List<WeldSource> sources, List<SystemHeatItem> heats)
        {
            foreach (var source in sources)
            {
                foreach (var module in SystemHeatConsumers(source).Where(m => m.GetValue("name") != SystemHeatRadiatorName))
                {
                    ConfigNode definition;
                    bool planned = source.MergedDefinitions.TryGetValue(module, out definition);
                    foreach (string field in module.values.Cast<ConfigNode.Value>().Select(v => v.name).Where(IsSystemHeatReference).Distinct().ToArray())
                    {
                        string id = module.GetValue(field);
                        string mapped = ResolveSystemHeat(source, id, heats)?.Output.Definition.GetValue("moduleID");
                        if (mapped == null || mapped == id)
                        {
                            continue;
                        }

                        if (definition == null)
                        {
                            definition = Copy(module);
                        }

                        definition.SetValue(field, mapped, true);
                    }
                    if (!planned && definition != null)
                    {
                        source.MergedDefinitions.Add(module, definition);
                    }
                }
            }
        }

        // A radiator drives a single animator. An unrestricted animator covers every
        // renderer of the part, so bind the merged one to its original panels only.
        private static void PlanSystemHeatAnimators(List<WeldSource> sources, List<List<SystemHeatItem>> groups,
            List<SystemHeatItem> animators, bool merge)
        {
            List<SystemHeatItem> driven = new List<SystemHeatItem>();
            foreach (var group in groups)
            {
                var fresh = group.Select(r => r.Animator).Where(a => a != null && !driven.Contains(a)).Distinct().ToList();
                driven.AddRange(fresh);
                if (fresh.Count == 0)
                {
                    continue;
                }

                // Without the merge handler, only the first radiator's animator is driven.
                var members = merge ? fresh : fresh.Take(1).ToList();
                ScopeSystemHeatAnimator(fresh[0].Definition, members, sources);
                MergeSystemHeatItems(members, (result, modules) => { });
            }

            AssignSystemHeatIds(driven, "heat", animators.Except(driven).Select(a => a.Module.GetValue("moduleID") ?? ""));
            foreach (var radiator in groups.Select(g => g[0]).Where(r => r.Animator != null))
            {
                radiator.Definition.SetValue("scalarModuleID", radiator.Animator.Output.Definition.GetValue("moduleID"), true);
            }
        }

        private static void ScopeSystemHeatAnimator(ConfigNode definition, List<SystemHeatItem> group, List<WeldSource> sources)
        {
            if (sources.Count < 2 || group.Any(a => a.Source.Model == null))
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            HashSet<WeldSource> members = new HashSet<WeldSource>(group.Select(a => a.Source));
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            string property = definition.GetValue("shaderProperty");
            foreach (var animator in group)
            {
                var source = animator.Source;
                string listed = animator.Module.GetValue("includedTransformList");
                HashSet<string> included = new HashSet<string>((listed ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                foreach (var renderer in source.Model.GetComponentsInChildren<Renderer>(false))
                {
                    if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) ||
                        renderer.GetComponentInParent<Part>() != source.Part || renderer.sharedMaterial == null ||
                        string.IsNullOrEmpty(property) || !renderer.sharedMaterial.HasProperty(property) ||
                        (included.Count != 0 && !included.Contains(renderer.name)))
                    {
                        continue;
                    }

                    string name = renderer.name;
                    // Panels in this group may share a name: the controller finds them all.
                    // The list is comma-separated, so such a name needs an alias as well.
                    if (!source.TransformNames.ContainsKey(name) && (name.Contains(",") || sources.Any(other => !members.Contains(other) &&
                        other.Model.GetComponentsInChildren<Transform>(false).Any(t =>
                            t.GetComponentInParent<Part>() == other.Part && WeldExportTransformName(other, t) == name))))
                    {
                        ReserveWeldAnimationTransformName(source, name, sources.IndexOf(source), used);
                    }

                    names.Add(WeldExportTransformName(source, renderer.transform));
                }
            }

            // An empty list would select every renderer again.
            string list = names.Count == 0 ? "weld_missing_heat_renderer" :
                string.Join(",", names.OrderBy(n => n, StringComparer.Ordinal).ToArray());
            definition.SetValue("includedTransformList", list, true);
            Log.Info("[weld-heat] scoped radiator glow; renderers=" + list);
        }

        // B9PartSwitch and scaling change the live controller, not the loaded config.
        // The switch itself is baked, so its active values must be baked as well.
        private static void ReadSystemHeatLiveValues(SystemHeatItem item)
        {
            string type = item.Module.GetValue("name");
            var configured = WeldConfigModules(item.Source.Config).Where(m => m.GetValue("name") == type).ToArray();
            var live = WeldInstanceLiveModules(item.Source.Part, item.Source.InstanceIgnores).Where(m => m.moduleName == type).ToArray();
            if (live.Length != configured.Length)
            {
                if (live.Length != 0)
                {
                    Log.Warning("[weld-heat] cannot match live " + type + " on " + item.Source.Part.partInfo.name + "; using configured values.");
                }

                return;
            }

            var module = live[Array.IndexOf(configured, item.Module)];
            if (type == SystemHeatName)
            {
                CopySystemHeatNumber(item.Definition, module, "volume");
                object loop = SystemHeatMember(module, "currentLoopID");
                item.Loop = loop is int ? ((int)loop).ToString(CultureInfo.InvariantCulture) : "0";
                return;
            }

            CopySystemHeatNumber(item.Definition, module, "maxEnergyTransfer");
            CopySystemHeatNumber(item.Definition, module, "convectiveArea");
            var inputs = module.resHandler?.inputResources;
            foreach (var resource in item.Definition.GetNodes("RESOURCE"))
            {
                var match = inputs?.Where(r => r.name == resource.GetValue("name")).ToArray();
                if (match != null && match.Length == 1 && resource.HasValue("rate"))
                {
                    resource.SetValue("rate", Number(match[0].rate), true);
                }
            }

            var curve = SystemHeatMember(module, "temperatureCurve") as FloatCurve;
            if (curve?.Curve == null || curve.Curve.length == 0)
            {
                return;
            }

            ConfigNode node = new ConfigNode("temperatureCurve");
            foreach (var key in curve.Curve.keys)
            {
                node.AddValue("key", string.Join(" ", new[] { key.time, key.value, key.inTangent, key.outTangent }
                    .Select(SystemHeatFloat).ToArray()));
            }
            item.Definition.RemoveNodes("temperatureCurve");
            item.Definition.AddNode(node);
        }

        private static object SystemHeatMember(PartModule module, string name) =>
            module.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(module);

        private static string SystemHeatFloat(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static void CopySystemHeatNumber(ConfigNode definition, PartModule module, string field)
        {
            object value = SystemHeatMember(module, field);
            if (value is float)
            {
                definition.SetValue(field, SystemHeatFloat((float)value), true);
            }
            else if (value is double)
            {
                definition.SetValue(field, Number((double)value), true);
            }
        }
    }
}
