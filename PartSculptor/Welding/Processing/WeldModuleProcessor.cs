// Module classification, dispatch, merging, exclusion and reference indices.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

using UnityEngine;

using static PartSculptor.RegisterToolbar;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExporter
    {
        // Match configured instances by name and ordinal, like the single-part exporter.
        // Only removed/unmapped modifiers are baked; retained modules can calculate their own modifiers.
        private static HashSet<PartModule> RetainedWeldModules(Part p, bool removeFunctionality, ConfigNode sourceConfig = null, HashSet<ConfigNode> duplicateEngineModules = null, WeldInstanceIgnores ignoredInstances = null)
        {
            HashSet<PartModule> retained = new HashSet<PartModule>();
            if (removeFunctionality)
            {
                return retained;
            }

            HashSet<PartModule> matched = new HashSet<PartModule>();
            // Mass processing already has filtered working nodes. Warning scans
            // still use the input config and must apply the original ordinals.
            var basis = sourceConfig ?? p.partInfo.partConfig;
            var configs = duplicateEngineModules == null ? ActiveWeldModules(p, basis, ignoredInstances) : WeldConfigModules(basis);
            foreach (var config in configs)
            {
                string type = config.GetValue("name") ?? "";
                if (IsIgnoredWeldModule(config) || IsBakedWeldModule(p, config))
                {
                    continue;
                }

                if (IsWeldJettison(config))
                {
                    continue;
                }

                if (IsWeldB9(config))
                {
                    var live = FindWeldB9Live(p, config, false, ignoredInstances);
                    if (live != null && (duplicateEngineModules == null || !duplicateEngineModules.Contains(config)))
                    {
                        retained.Add(live);
                    }

                    continue;
                }
                foreach (var m in WeldInstanceLiveModules(p, ignoredInstances))
                {
                    if (m != null && m.moduleName == type && matched.Add(m))
                    {
                        // Advance the ordinal even for a duplicate that will not be exported.
                        if (duplicateEngineModules == null || !duplicateEngineModules.Contains(config))
                        {
                            retained.Add(m);
                        }

                        break;
                    }
                }
            }
            return retained;
        }

        internal static bool IsWeldVisualSwitcher(ConfigNode module)
        {
            string type = module.GetValue("name") ?? "";
            var rule = WeldRules.Find(type);
            return rule?.Action != WeldModuleAction.Bake
                ? false
                : rule.UnconditionalBake
                ? true
                : rule.Handler == "B9PartSwitch" && WeldB9Subtypes(module).Any(subtype =>
                subtype.HasValue("transform") || subtype.HasValue("node") ||
                subtype.nodes.Cast<ConfigNode>().Any(n => n.name == "TEXTURE" || n.name == "MATERIAL" ||
                    n.name == "TRANSFORM" || n.name == "NODE" || n.name == "MODULE" ||
                    new[] { "TEXTURE:", "MATERIAL:", "TRANSFORM:", "NODE:", "MODULE:" }.Any(prefix => n.name.StartsWith(prefix, StringComparison.Ordinal))));
        }
        internal static bool IsBakedWeldModule(Part part, ConfigNode module)
        {
            string type = module.GetValue("name") ?? "";
            if (IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type))
            {
                return true;
            }

            if (HasWeldVisualOnlyPart(part) || HasWeldCompound(part))
            {
                return true;
            }

            if (!WeldRules.IsB9PartSwitch(type) || part == null || part.partInfo == null || part.partInfo.partConfig == null)
            {
                return false;
            }
            // A patch can turn an original fuel-only switch into a visual switch.
            string id = module.GetValue("moduleID");
            var patched = WeldConfigModules(part.partInfo.partConfig).Where(m => m.GetValue("name") == type).ToArray();
            var exact = patched.Where(m => (m.GetValue("moduleID") ?? "") == (id ?? "")).ToArray();
            return exact.Length != 0 ? exact.Any(IsWeldVisualSwitcher) :
                string.IsNullOrEmpty(id) && patched.Any(IsWeldVisualSwitcher);
        }

        internal static IEnumerable<ConfigNode> WeldConfigModules(ConfigNode config)
        {
            return config.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal));
        }

        internal static bool IsIgnoredWeldModule(ConfigNode module)
        {
            return module.GetValues("name").Any(PartSculptorWhiteBlacklist.IgnoreModule);
        }
        // Inventory always comes from
        // ProcessInventory, including when the largest single inventory wins.
        private static bool IsWeldManagedSource(string name)
        {
            return WeldRules.IsInventory(name) || WeldRules.StripFromPreview(name);
        }

        private static bool IsWeldManagedModule(ConfigNode module)
        {
            return module.GetValues("name").Any(IsWeldManagedSource);
        }

        private static bool RemoveWeldManagedModules(ConfigNode cfg)
        {
            var originals = WeldConfigModules(cfg).Where(IsWeldManagedModule).ToArray();
            foreach (var original in originals)
            {
                cfg.RemoveNode(original);
            }

            return originals.Length != 0;
        }

        internal static bool StaticWheelModule(WeldModulePlan item)
        {
            return (item.OriginalConfig != null && IsWeldWheelDefinition(item.Owner.Part, item.OriginalConfig)) ||
                (item.RuntimeModule != null && IsWeldWheelModule(item.RuntimeModule));
        }

        internal static string StripWeldPreviewModules(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            var cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (!RemoveWeldManagedModules(cfg))
            {
                return text;
            }

            StringBuilder result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        private static bool IsWeldEngine(ConfigNode module)
        {
            string type = module.GetValue("name");
            return WeldRules.IsEngine(type);
        }
        private static bool IsWeldRcs(ConfigNode module)
        {
            string type = module.GetValue("name");
            return WeldRules.IsRcs(type);
        }

        private static bool TryWeldEngineHeat(WeldSource source, ConfigNode module, out double heat)
        {
            heat = 0;
            string[] values = module.GetValues("heatProduction");
            if (values.Length != 0)
            {
                return values.Length == 1 && double.TryParse(values[0], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out heat) && heat >= 0 && heat <= float.MaxValue;
            }
            // An omitted value is not necessarily zero. Resolve the matching live engine
            // only when the configured and live engine order/types agree.
            var configured = WeldConfigModules(source.Config).Where(IsWeldEngine).ToArray();
            List<ModuleEngines> live = new List<ModuleEngines>();
            if (source.Part.Modules != null)
            {
                foreach (var item in WeldInstanceLiveModules(source.Part, source.InstanceIgnores))
                {
                    if (item is ModuleEngines engine && WeldRules.IsEngine(item.moduleName))
                    {
                        live.Add(engine);
                    }
                }
            }

            if (configured.Length != live.Count)
            {
                return false;
            }

            for (int i = 0; i < configured.Length; ++i)
            {
                if (configured[i].GetValue("name") != live[i].moduleName)
                {
                    return false;
                }
            }

            int index = Array.IndexOf(configured, module);
            if (index < 0)
            {
                return false;
            }

            heat = live[index].heatProduction;
            return heat >= 0 && heat <= float.MaxValue;
        }
        private static bool TryWeldEngineThrust(ConfigNode module, string field, out double thrust)
        {
            thrust = 0;
            string[] values = module.GetValues(field);
            return values.Length == 0
                ? field == "minThrust"
                : values.Length == 1 && double.TryParse(values[0], NumberStyles.Float,
                CultureInfo.InvariantCulture, out thrust) && thrust >= 0 && thrust <= float.MaxValue;
        }
        internal static string WeldSignature(ConfigNode module)
        {
            StringBuilder text = new StringBuilder();
            WriteConfigNode(text, module, 0);
            return text.ToString();
        }

        private static bool WeldBool(ConfigNode node, string field, bool fallback)
        {
            bool value;
            return bool.TryParse(node.GetValue(field), out value) ? value : fallback;
        }
        private static void WeldNumber(ConfigNode result, IList<ConfigNode> modules, string field, double fallback,
            Func<IEnumerable<double>, double> combine)
        {
            if (modules.Any(m => m.HasValue(field)))
            {
                result.SetValue(field, Number(combine(modules.Select(m => ConfigNumber(m, field, fallback)))), true);
            }
        }
        private static void WeldBoolean(ConfigNode result, IList<ConfigNode> modules, string field, bool fallback, bool any)
        {
            if (modules.Any(m => m.HasValue(field)))
            {
                result.SetValue(field, (any ? modules.Any(m => WeldBool(m, field, fallback)) :
                    modules.All(m => WeldBool(m, field, fallback))).ToString(), true);
            }
        }

        private static string GeneralWeldKey(ConfigNode module, WeldHandlerRegistry.Registration handler)
        {
            string type = module.GetValue("name");
            // Never merge different ModuleManager conditions: they may be mutually exclusive.
            string key = module.name + "\n" + type;
            return handler.GroupKey == null ? key : key + "\n" + handler.GroupKey(module);
        }

        internal static string ColorChangerWeldKey(ConfigNode module)
        {
            string property = module.GetValue("shaderProperty");
            if (string.IsNullOrEmpty(property))
            {
                property = module.GetValue("ShaderProperty");
            }
            // Different moduleIDs, renderer bindings, curves and controls are not interchangeable.
            // In particular, do not merge an engine heatColor controller into pod lights.
            return property + "\n" + WeldSignature(module);
        }

        internal static string FlagDecalWeldKey(ConfigNode module)
        {
            string quad = module.GetValue("textureQuadName");
            return string.IsNullOrEmpty(quad) ? WeldSignature(module) : quad;
        }

        private static ConfigNode MergeGeneralWeldDefinition(IList<ConfigNode> modules, WeldHandlerRegistry.Registration handler)
        {
            var result = Copy(modules[0]);
            handler.Merge(result, modules);
            return result;
        }

        // Capability is independent of the rule. Engine-copy isolation must not
        // accidentally merge a retained general-merge module.
        internal static bool SupportsGeneralWeldMerge(string type) => WeldHandlerRegistry.MergeCapability(type) != null;

        internal static void MergeWeldFirst(ConfigNode result, IList<ConfigNode> modules)
        {
            // Matching definitions use the first compatible copy unchanged.
        }

        internal static void MergeWeldCommand(ConfigNode result, IList<ConfigNode> modules)
        {
            WeldNumber(result, modules, "minimumCrew", 0, v => v.Min());
            WeldBoolean(result, modules, "requiresPilot", true, false);
            WeldBoolean(result, modules, "requiresTelemetry", true, false);
            WeldBoolean(result, modules, "remoteControl", true, true);
            WeldBoolean(result, modules, "hasHibernation", false, true);
            var firstPoint = modules.SelectMany(m => m.GetNodes("CONTROLPOINT")).FirstOrDefault();
            result.RemoveNodes("CONTROLPOINT");
            if (firstPoint != null)
            {
                result.AddNode(Copy(firstPoint));
            }

            MergeWeldResourceRates(result, modules);
        }

        internal static void MergeWeldSAS(ConfigNode result, IList<ConfigNode> modules)
        {
            WeldNumber(result, modules, "SASServiceLevel", 0, v => v.Max());
            WeldBoolean(result, modules, "RequireCrew", false, false);
        }

        internal static void MergeWeldProbeControlPoint(ConfigNode result, IList<ConfigNode> modules)
        {
            WeldNumber(result, modules, "minimumCrew", 1, v => v.Min());
            WeldBoolean(result, modules, "multiHop", false, true);
        }

        internal static void MergeWeldReactionWheel(ConfigNode result, IList<ConfigNode> modules)
        {
            foreach (string field in new[] { "PitchTorque", "YawTorque", "RollTorque" })
            {
                result.SetValue(field, Number(modules.Sum(m => ConfigNumber(m, field, 5))), true);
            }

            MergeWeldResourceRates(result, modules);
        }

        internal static void MergeWeldAlternator(ConfigNode result, IList<ConfigNode> modules)
        {
            // Output rates are additive, including different resources in one alternator.
            MergeWeldResourceRates(result, modules, true);
        }

        internal static void MergeWeldScienceContainer(ConfigNode result, IList<ConfigNode> modules)
        {
            WeldNumber(result, modules, "storageRange", 1, v => v.Max());
            WeldBoolean(result, modules, "evaOnlyStorage", true, false);
            WeldBoolean(result, modules, "dataIsStorable", true, true);
            WeldBoolean(result, modules, "dataIsRecoverable", true, true);
        }

        internal static void MergeWeldDataTransmitter(ConfigNode result, IList<ConfigNode> modules)
        {
            if (WeldBool(result, "antennaCombinable", false))
            {
                double power = ConfigNumber(result, "antennaPower", 500000);
                double exponent = ConfigNumber(result, "antennaCombinableExponent", 0.75);
                result.SetValue("antennaPower", Number(power * Math.Pow(modules.Count, exponent)), true);
            }
        }

        internal static void MergeWeldLiftingSurface(ConfigNode result, IList<ConfigNode> modules)
        {
            result.SetValue("deflectionLiftCoeff", Number(modules.Sum(m => ConfigNumber(m, "deflectionLiftCoeff", 1.5))), true);
        }

        private sealed class GeneralWeldGroup
        {
            internal WeldHandlerRegistry.Registration Handler;
            internal readonly List<WeldEngineModuleGroup> Modules = new List<WeldEngineModuleGroup>();
        }

        private static void PlanGeneralWeldModules(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            Dictionary<string, GeneralWeldGroup> groups = new Dictionary<string, GeneralWeldGroup>(StringComparer.Ordinal);
            foreach (var source in sources)
            {
                foreach (var module in WeldConfigModules(source.Config))
                {
                    string type = module.GetValue("name");
                    var rule = WeldRules.Find(type);
                    var handler = WeldHandlerRegistry.MergeHandler(rule);
                    if (handler?.DedicatedPlanner == true)
                    {
                        continue;
                    }

                    if (handler == null)
                    {
                        // Even unmerged color changers need source-specific renderer bindings.
                        // Finalization capability does not allow merging without a Merge rule.
                        var capability = WeldHandlerRegistry.MergeCapability(type);
                        if (capability?.FinalizeDefinition == null)
                        {
                            continue;
                        }

                        GeneralWeldGroup retained = new GeneralWeldGroup { Handler = capability };
                        retained.Modules.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                        groups.Add("retain:" + groups.Count.ToString(CultureInfo.InvariantCulture), retained);
                        continue;
                    }
                    string key = GeneralWeldKey(module, handler);
                    if (handler.MapBindingsBeforeGrouping)
                    {
                        var mapped = Copy(module);
                        RemapWeldTransformReferences(mapped, source.TransformNames);
                        RemapWeldEffectReferences(mapped, source.EffectNames);
                        RemapWeldThrustProviderIndex(mapped, source, module);
                        key = GeneralWeldKey(mapped, handler);
                    }
                    else
                    {
                        int providerIndex;
                        if (source.ThrustProviderIndices.TryGetValue(module, out providerIndex))
                        {
                            key += "\nprovider=" + providerIndex.ToString(CultureInfo.InvariantCulture);
                        }
                    }
                    GeneralWeldGroup group;
                    if (!groups.TryGetValue(key, out group))
                    {
                        groups.Add(key, group = new GeneralWeldGroup { Handler = handler });
                    }

                    group.Modules.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                }
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(false)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            foreach (var entry in groups.Values)
            {
                var group = entry.Modules;
                var handler = entry.Handler;
                var first = group[0];
                if (group.Count < 2 && handler.FinalizeDefinition == null)
                {
                    continue;
                }

                var definition = group.Count > 1 ?
                    MergeGeneralWeldDefinition(group.Select(g => g.Module).ToList(), handler) : Copy(first.Module);
                handler.FinalizeDefinition?.Invoke(definition, group, sources, used);
                first.Source.MergedDefinitions.Add(first.Module, definition);
                if (group.Count > 1)
                {
                    first.Source.GeneralModuleCopies.Add(first.Module, group.Count);
                }

                foreach (var duplicate in group.Skip(1))
                {
                    duplicate.Source.MergedModules.Add(duplicate.Module);
                    duplicate.Source.MergeProviders.Add(duplicate.Module, first);
                }
            }
        }

        // Normalize only the chosen source's private config copies. The
        // original module slots still exist for matching and diagnostics.
        private static void PrepareWeldSolarConfigs(WeldSource source, bool removeFunctionality, bool freezeSolar)
        {
            if (removeFunctionality || !freezeSolar || SolarForShow(source.Part))
            {
                return;
            }

            var p = source.Part;
            var solarLive = WeldInstanceLiveModules(p, source.InstanceIgnores)
                .OfType<ModuleDeployableSolarPanel>().Where(WeldRules.IsSolarController).ToArray();
            if (!solarLive.Any(CanFreezeWeldSolar))
            {
                return;
            }

            var solarConfigs = ActiveWeldModules(p, source.Config, source.InstanceIgnores)
                .Where(m => WeldRules.IsSolar(m.GetValue("name"))).ToArray();
            if (solarConfigs.Length != solarLive.Length)
            {
                throw new InvalidOperationException("Cannot match solar panel configuration on " + p.partInfo.title);
            }

            for (int i = 0; i < solarConfigs.Length; ++i)
            {
                if (CanFreezeWeldSolar(solarLive[i]))
                {
                    solarConfigs[i].SetValue("isTracking", "false", true);
                    solarConfigs[i].SetValue("animationName", "", true);
                }
            }
        }

        private static void PlanWeldSolarPanels(List<WeldSource> sources, bool removeFunctionality, bool freezeSolar)
        {
            if (removeFunctionality)
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                var source = sources[index];
                if (source.CompoundVisualOnly)
                {
                    continue;
                }

                if (SolarForShow(source.Part))
                {
                    continue;
                }
                var modules = WeldConfigModules(source.Config).Where(IsWeldNonTrackingSolar).ToArray();
                var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleDeployableSolarPanel>().Where(WeldRules.IsSolarController).ToArray();
                if (modules.Length == 0 && live.Length == 0)
                {
                    continue;
                }

                if (modules.Length != live.Length || live.Any(m => !IsSupportedWeldSolar(m, freezeSolar)))
                {
                    throw new InvalidOperationException("Cannot match non-tracking solar panel configuration on " + source.Part.partInfo.title);
                }

                for (int i = 0; i < modules.Length; ++i)
                {
                    var module = modules[i];
                    var panel = live[i];
                    // Do not mutate the part's loaded or original config. Bind the actual live model names.
                    var definition = Copy(module);
                    definition.SetValue("isTracking", "false", true);
                    definition.SetValue("animationName", panel.animationName ?? "", true);
                    definition.SetValue("pivotName", panel.pivotName ?? "", true);
                    definition.SetValue("raycastTransformName", panel.raycastTransformName ?? "", true);
                    definition.SetValue("secondaryTransformName", panel.secondaryTransformName ?? "", true);
                    bool frozen = freezeSolar && CanFreezeWeldSolar(panel);
                    if (frozen)
                    {
                        source.FrozenSolarModules.Add(module);
                        definition.SetValue("animationName", "", true);
                        definition.SetValue("pivotName", "", true);
                        definition.SetValue("secondaryTransformName", "", true);
                        definition.SetValue("retractable", "false", true);
                        if (WeldedPartExportWindow.session.LogSolar)
                        {
                            Log.Info("[weld-solar] freezing extended solar panel: " + source.Part.partInfo.name);
                        }
                    }
                    foreach (string field in new[] { "pivotName", "raycastTransformName", "secondaryTransformName" })
                    {
                        string target = definition.GetValue(field);
                        if (string.IsNullOrEmpty(target))
                        {
                            if (frozen && field == "raycastTransformName")
                            {
                                throw new InvalidOperationException("Frozen solar panel has no raycast reference: " + source.Part.partInfo.title);
                            }

                            continue;
                        }
                        var matches = source.Model.GetComponentsInChildren<Transform>(false)
                            .Where(t => t.name == target && t.GetComponentInParent<Part>() == source.Part).ToArray();
                        if (matches.Length == 0 && field != "raycastTransformName" && string.IsNullOrEmpty(module.GetValue(field)))
                        {
                            definition.SetValue(field, "", true);
                            continue;
                        }
                        if (matches.Length != 1 || (frozen && field == "raycastTransformName"))
                        {
                            string alias;
                            if (field == "raycastTransformName" && (frozen || string.IsNullOrEmpty(panel.animationName)) &&
                                TryWeldFixedSolarRaycast(source, panel, target, index, used, out alias))
                            {
                                definition.SetValue(field, alias, true);
                                continue;
                            }
                            throw new InvalidOperationException("Cannot weld solar panel: missing or ambiguous " + field + " '" + target + "' on " + source.Part.partInfo.title + "; active matches=" + matches.Length + ". See [weld-solar] diagnostics.");
                        }
                        string mapped;
                        if (source.TransformNames.TryGetValue(target, out mapped))
                        {
                            if (sources.Any(other => other != source && other.TransformNames.Values.Contains(mapped)))
                            {
                                throw new InvalidOperationException("Solar panel transform shares an engine binding: " + target);
                            }
                        }
                        else
                        {
                            ReserveWeldAnimationTransformName(source, target, index, used);
                        }
                    }
                    source.MergedDefinitions.Add(module, definition);
                    if (WeldedPartExportWindow.session.LogSolar)
                    {
                        Log.Info("[weld-solar] non-tracking panel: " + source.Part.partInfo.name + "; raycast=" + definition.GetValue("raycastTransformName"));
                    }
                }
            }
        }

        // Merge repeated copies of the same engine part, not unrelated engines or distinct
        // modes. A full serialized module signature includes conditional node names, IDs,
        // propellants, curves and other values. The ordinal preserves intentional repeats
        // within a single original part (including identical multi-nozzle modules).
        private static void PlanDuplicateEngineModules(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            Dictionary<string, List<WeldEngineModuleGroup>> groups = new Dictionary<string, List<WeldEngineModuleGroup>>(StringComparer.Ordinal);
            foreach (var source in sources)
            {
                var modules = WeldConfigModules(source.Config).ToArray();
                if (!modules.Any(IsWeldEngine))
                {
                    continue;
                }

                Dictionary<string, int> occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var module in modules)
                {
                    string type = module.GetValue("name") ?? "";
                    if (source.RemovedWheelModules.Contains(module) || IsBakedWeldModule(source.Part, module) || IsWeldJettison(module) || SupportsGeneralWeldMerge(type))
                    {
                        continue;
                    }
                    // B9 has its own additive consolidation, not engine-copy semantics.
                    if (IsWeldB9(module))
                    {
                        continue;
                    }

                    if (IsWeldAnimationModule(module) || IsWeldCargoBay(module) || IsWeldAnimationGroup(module))
                    {
                        continue;
                    }

                    if (IsWeldLightModule(module) || IsWeldNonTrackingSolar(module) || IsWeldControlSurface(module))
                    {
                        continue;
                    }

                    if (IsWeldKerbalSeat(module))
                    {
                        continue;
                    }

                    if (IsWeldRcs(module))
                    {
                        continue;
                    }

                    if (IsRcsAnimationDriver(type))
                    {
                        continue;
                    }
                    // Docking ports are independent spatial controllers, even on engine parts.
                    if (IsWeldDockingNode(module))
                    {
                        continue;
                    }

                    double maxThrust = 0, minThrust = 0;
                    // Do not consolidate a propulsion definition whose thrust is ambiguous.
                    bool engine = IsWeldEngine(module);
                    if (engine && (!TryWeldEngineThrust(module, "maxThrust", out maxThrust) ||
                        !TryWeldEngineThrust(module, "minThrust", out minThrust)))
                    {
                        if (sources.Count(s => WeldConfigModules(s.Config).Any(IsWeldEngine)) > 1)
                        {
                            throw new InvalidOperationException("Cannot combine engines with invalid or ambiguous thrust values: " + source.Part.partInfo.title);
                        }

                        continue;
                    }
                    StringBuilder signature = new StringBuilder();
                    WriteConfigNode(signature, module, 0);
                    string key = source.Part.partInfo.name + "\n" + signature.ToString();
                    key += "\n" + source.EngineIdentity;
                    int ordinal;
                    occurrences.TryGetValue(key, out ordinal);
                    occurrences[key] = ordinal + 1;
                    List<WeldEngineModuleGroup> matches;
                    if (!groups.TryGetValue(key, out matches))
                    {
                        groups.Add(key, matches = new List<WeldEngineModuleGroup>());
                    }

                    if (ordinal == matches.Count)
                    {
                        matches.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                        source.EngineModuleCopies.Add(module, 1);
                        continue;
                    }
                    var first = matches[ordinal];
                    int copies = first.Source.EngineModuleCopies[first.Module] + 1;
                    if (engine)
                    {
                        if (maxThrust * copies > float.MaxValue || minThrust * copies > float.MaxValue)
                        {
                            throw new InvalidOperationException("Combined engine thrust exceeds the supported range.");
                        }

                        double heat, previousHeat;
                        if (!TryWeldEngineHeat(source, module, out heat) ||
                            (!first.Source.EngineHeatTotals.TryGetValue(first.Module, out previousHeat) &&
                             !TryWeldEngineHeat(first.Source, first.Module, out previousHeat)) ||
                            previousHeat + heat > float.MaxValue)
                        {
                            throw new InvalidOperationException("Cannot sum heatProduction for " + source.Part.partInfo.title +
                                ": invalid or ambiguous value, or combined heat exceeds the supported range.");
                        }

                        first.Source.EngineHeatTotals[first.Module] = previousHeat + heat;
                    }
                    source.DuplicateEngineModules.Add(module);
                    source.MergeProviders.Add(module, first);
                    if (engine)
                    {
                        source.DuplicateEngineProviders.Add(module, first);
                    }

                    first.Source.EngineModuleCopies[first.Module] = copies;
                }
            }
        }
        // Use the complete zero-based PartModule order, not an engine-only list.
        // The preliminary pass supplies unique engine identities for general merging;
        // the second pass counts only retained definitions after all merges are planned.
        private static void PlanWeldThrustProviderIndices(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            foreach (var source in sources)
            {
                source.WeldEngineIndices.Clear();
                source.ThrustProviderIndices.Clear();
                source.ThrustProviderWarnings.Clear();
            }
            int nextIndex = 0;
            foreach (var source in sources)
            {
                foreach (var module in WeldConfigModules(source.Config))
                {
                    if (!RetainWeldConfigModule(source, module))
                    {
                        continue;
                    }

                    if (IsWeldEngine(module))
                    {
                        source.WeldEngineIndices.Add(module, nextIndex);
                    }

                    ++nextIndex;
                }
            }
            // A removed duplicate still refers to the retained engine, including multi-mode parts.
            foreach (var source in sources)
            {
                foreach (var duplicate in source.DuplicateEngineProviders)
                {
                    source.WeldEngineIndices.Add(duplicate.Key,
                        duplicate.Value.Source.WeldEngineIndices[duplicate.Value.Module]);
                }
            }

            foreach (var source in sources)
            {
                // Resolve the original index before filtering: even omitted source modules
                // occupy a slot in the original configuration.
                var modules = WeldConfigModules(source.Config).ToArray();
                foreach (var module in modules)
                {
                    if (IsBakedWeldModule(source.Part, module) || IsWeldJettison(module))
                    {
                        continue;
                    }

                    string raw = module.GetValue("thrustProviderModuleIndex");
                    if (raw == null && !WeldRules.IsSurfaceFX(module.GetValue("name")))
                    {
                        continue;
                    }

                    int localIndex, finalIndex;
                    if (!int.TryParse(raw ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out localIndex) ||
                        localIndex < 0 || localIndex >= modules.Length || !IsWeldEngine(modules[localIndex]) ||
                        !source.WeldEngineIndices.TryGetValue(modules[localIndex], out finalIndex))
                    {
                        // Do not silently interpret an index pointing at a non-engine as an engine ordinal.
                        source.ThrustProviderWarnings.Add((module.GetValue("name") ?? "(unnamed)") +
                            ": cannot resolve source thrustProviderModuleIndex=" + (raw ?? "0") + "; review manually.");
                        continue;
                    }
                    source.ThrustProviderIndices.Add(module, finalIndex);
                }
            }
        }
        // Use the exact working nodes selected by the existing planners. Absolute
        // indices refer to the original slots, even after providers are rebased.
        internal static void RecordModuleBindings(WeldPlan plan)
        {
            Dictionary<ConfigNode, WeldModulePlan> nodes = new Dictionary<ConfigNode, WeldModulePlan>();
            foreach (var item in plan.Modules)
            {
                if (!item.ProducesModule && item.Action != WeldModuleAction.Merge)
                {
                    continue;
                }

                var source = item.Owner.Source;
                ConfigNode node;
                if (source == null || !source.InstanceModules.TryGetValue(item.InstanceKey, out node))
                {
                    continue;
                }

                nodes.Add(node, item);
                if (item.ProducesModule && !WeldRules.IsInventory(item.ModuleName))
                {
                    item.OutputConfig = CopyWeldEngineModule(source, node);
                    string outputName = item.OutputConfig.GetValue("name");
                    if (source.FrozenSolarModules.Contains(node))
                    {
                        item.Action = item.RecommendedAction = WeldModuleAction.Convert;
                        item.Reason = "Solar panel converted to fixed generation; tracking and deployment removed.";
                    }
                    else if (outputName != item.ModuleName)
                    {
                        item.Action = item.RecommendedAction = WeldModuleAction.Convert;
                        item.Reason = "Converted to " + outputName + ".";
                    }
                }
            }
            foreach (var pair in nodes)
            {
                var item = pair.Value;
                var source = item.Owner.Source;
                WeldEngineModuleGroup provider;
                WeldModulePlan target;
                if (source.MergeProviders.TryGetValue(pair.Key, out provider) && nodes.TryGetValue(provider.Module, out target))
                {
                    item.MergeTarget = target;
                }
            }
            foreach (var pair in nodes)
            {
                var item = pair.Value;
                if (!item.ProducesModule || item.OriginalConfig == null)
                {
                    continue;
                }

                string parentId = item.OriginalConfig.GetValue("parentID");
                if (IsWeldB9(pair.Key) && !string.IsNullOrEmpty(parentId))
                {
                    var parent = item.Owner.Modules.FirstOrDefault(m => m != item && m.ProducesModule &&
                        m.OriginalConfig != null && IsWeldB9(m.OriginalConfig) && m.OriginalConfig.GetValue("moduleID") == parentId);
                    if (parent != null)
                    {
                        item.Dependencies.Add(parent);
                    }
                }
                foreach (string field in WeldModuleIndexFields)
                {
                    string raw = item.OriginalConfig.GetValue(field);
                    if (raw == null && ((field == "DeployModuleIndex" && IsWeldCargoBay(pair.Key)) ||
                        (field == "thrustProviderModuleIndex" && WeldRules.IsSurfaceFX(item.ModuleName))))
                    {
                        raw = "0";
                    }

                    int index;
                    if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index < 0)
                    {
                        continue;
                    }

                    var dependency = item.Owner.Modules.FirstOrDefault(m => m.OriginalModuleIndex == index);
                    if (dependency == null)
                    {
                        continue;
                    }

                    dependency = dependency.MergeTarget ?? dependency;
                    if (dependency.ProducesModule && dependency != item && !item.Dependencies.Contains(dependency))
                    {
                        item.Dependencies.Add(dependency);
                    }
                }
            }
            // Pair separate RCS drivers by their original occurrence, never by
            // their positions in a shortened list after an instance exclusion.
            foreach (var owner in plan.Parts.Where(p => p.Included))
            {
                var controllers = owner.Modules.Where(m => m.OriginalModuleIndex >= 0 && IsWeldRcs(m.OriginalConfig)).ToArray();
                var drivers = owner.Modules.Where(m => m.OriginalModuleIndex >= 0 && IsRcsAnimationDriver(m.ModuleName)).ToArray();
                for (int i = 0; i < drivers.Length; i++)
                {
                    if (!drivers[i].ProducesModule)
                    {
                        continue;
                    }

                    var controller = controllers.Length == 1 ? controllers[0] :
                        controllers.Length == drivers.Length ? controllers[i] : null;
                    if (controller != null && controller.ProducesModule && !controller.Dependencies.Contains(drivers[i]))
                    {
                        controller.Dependencies.Add(drivers[i]);
                    }
                }
            }
        }

        private static bool RetainWeldConfigModule(WeldSource source, ConfigNode module)
        {
            return !source.RemovedWheelModules.Contains(module) && !IsBakedWeldModule(source.Part, module) && !IsIgnoredWeldModule(module) &&
                !IsWeldJettison(module) && !IsWeldManagedModule(module) &&
                !source.DuplicateEngineModules.Contains(module) && !source.MergedModules.Contains(module);
        }
        private static void RemapWeldThrustProviderIndex(ConfigNode copy, WeldSource source, ConfigNode module)
        {
            int index;
            if (source.ThrustProviderIndices.TryGetValue(module, out index))
            {
                copy.SetValue("thrustProviderModuleIndex", index.ToString(CultureInfo.InvariantCulture), true);
            }
        }
        private static ConfigNode CopyWeldEngineModule(WeldSource source, ConfigNode module)
        {
            ConfigNode merged;
            var copy = source.MergedDefinitions.TryGetValue(module, out merged) ? Copy(merged) : Copy(module);
            RemapWeldTransformReferences(copy, source.TransformNames);
            string thrusterName;
            if (source.RcsThrusterNames.TryGetValue(module, out thrusterName))
            {
                copy.SetValue("thrusterTransformName", thrusterName, true);
            }

            RemapWeldEffectReferences(copy, source.EffectNames);
            string runningEffect;
            if (source.RcsRunningEffects.TryGetValue(module, out runningEffect))
            {
                copy.SetValue("runningEffectName", runningEffect, true);
            }

            RemapWeldNodeReferences(copy, source.AttachmentNodeNames);
            RemapWeldThrustProviderIndex(copy, source, module);
            WeldAnimationGroup animationGroup;
            if (source.AnimationProviders.TryGetValue(module, out animationGroup))
            {
                while (copy.HasValue("animationName"))
                {
                    copy.RemoveValue("animationName");
                }

                copy.AddValue("animationName", animationGroup.Name);
            }
            int copies;
            if (!source.EngineModuleCopies.TryGetValue(module, out copies) || copies <= 1)
            {
                return copy;
            }

            if (IsWeldEngine(module))
            {
                // KSP engine modules can address multiple same-named thrust transforms.
                // Preserve combined configured thrust and heat, without multiplying ISP or ratios.
                foreach (string field in new[] { "maxThrust", "minThrust" })
                {
                    double thrust;
                    if (module.GetValue(field) != null && TryWeldEngineThrust(module, field, out thrust))
                    {
                        copy.SetValue(field, Number(thrust * copies), true);
                    }
                }
                double heat;
                if (source.EngineHeatTotals.TryGetValue(module, out heat))
                {
                    copy.SetValue("heatProduction", Number(heat), true);
                }
            }
            return copy;
        }
        private static IEnumerable<KeyValuePair<string, T>> WeldInstanceSlots<T>(IEnumerable<T> modules, Func<T, string> nameOf)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var module in modules)
            {
                string name = nameOf(module);
                if (string.IsNullOrEmpty(name))
                {
                    name = "(unnamed)";
                }

                int occurrence;
                counts.TryGetValue(name, out occurrence);
                counts[name] = occurrence + 1;
                yield return new KeyValuePair<string, T>(WeldInstanceIgnores.Key(name, occurrence), module);
            }
        }
        private static IEnumerable<PartModule> WeldInstanceLiveModules(Part part, WeldInstanceIgnores ignores)
        {
            if (part == null || part.Modules == null || HasWeldCompound(part) || HasWeldVisualOnlyPart(part))
            {
                return Enumerable.Empty<PartModule>();
            }

            var live = part.Modules.Cast<PartModule>().Where(m => m != null && !PartSculptorWhiteBlacklist.IgnoreModule(m.moduleName));
            return ignores == null || !ignores.Any
                ? live
                : WeldInstanceSlots(live, m => m.moduleName).Where(pair => !ignores.Omits(part, pair.Key)).Select(pair => pair.Value);
        }
        private static IEnumerable<ConfigNode> ActiveWeldModules(Part part, ConfigNode config, WeldInstanceIgnores ignores)
        {
            return config == null || HasWeldCompound(part) || HasWeldVisualOnlyPart(part)
                ? Enumerable.Empty<ConfigNode>()
                : ignores == null || !ignores.Any
                ? WeldConfigModules(config).Where(m => !IsIgnoredWeldModule(m))
                : WeldInstanceSlots(WeldConfigModules(config), m => m.GetValue("name"))
                .Where(pair => !IsIgnoredWeldModule(pair.Value) && !ignores.Omits(part, pair.Key)).Select(pair => pair.Value);
        }
        private static void ApplySourceInstanceIgnores(WeldSource source, bool removeFunctionality)
        {
            // The config basis is selected. Clone only
            // when necessary; never mutate the source part or its shared prefab config.
            var ignored = source.InstanceIgnores == null ? new HashSet<string>() :
                new HashSet<string>(source.InstanceIgnores.ForPart(source.Part), StringComparer.Ordinal);
            var slots = WeldInstanceSlots(WeldConfigModules(source.Config), m => m.GetValue("name")).ToArray();
            // Filter once, using pre-exclusion ordinals in both preview and export.
            ignored.UnionWith(source.ExcludedSlots);
            foreach (var pair in slots)
            {
                string type = pair.Value.GetValue("name");
                if (IsIgnoredWeldModule(pair.Value) || (source.InstanceIgnores != null &&
                    WeldInstanceIgnores.IsTypeIgnored(type, source.InstanceIgnores.Types)))
                {
                    ignored.Add(pair.Key);
                }
            }
            // A separate FX driver has no functional target after its RCS
            // controller is removed. Never shift it onto a surviving sibling.
            var controllers = slots.Where(pair => IsWeldRcs(pair.Value)).ToArray();
            var drivers = slots.Where(pair => IsRcsAnimationDriver(pair.Value.GetValue("name"))).ToArray();
            for (int i = 0; i < drivers.Length; ++i)
            {
                if (controllers.Length > 0 && (controllers.All(c => ignored.Contains(c.Key)) ||
                    (controllers.Length == drivers.Length && ignored.Contains(controllers[i].Key))))
                {
                    ignored.Add(drivers[i].Key);
                    source.OrphanedDrivers.Add(drivers[i].Key);
                }
            }

            bool changed = slots.Any(pair => ignored.Contains(pair.Key));
            if (changed)
            {
                source.Config = Copy(source.Config);
                slots = WeldInstanceSlots(WeldConfigModules(source.Config), m => m.GetValue("name")).ToArray();
                var original = WeldInstanceSlots(source.WorkingModuleSlots, m => m.GetValue("name")).ToArray();
                var retained = slots.Where(pair => !ignored.Contains(pair.Key)).ToArray();
                // Remove only effect groups whose last explicit consumer was excluded.
                // Keep unreferenced legacy groups and groups shared by retained modules.
                HashSet<string> orphaned = new HashSet<string>(slots.Where(pair => ignored.Contains(pair.Key))
                    .SelectMany(pair => WeldEffectReferences(pair.Value)), StringComparer.Ordinal);
                orphaned.ExceptWith(retained.SelectMany(pair => WeldEffectReferences(pair.Value)));
                foreach (var stanza in WeldEffectStanzas(source.Config))
                {
                    foreach (var group in stanza.nodes.Cast<ConfigNode>().Where(g => orphaned.Contains(g.name)).ToArray())
                    {
                        stanza.RemoveNode(group);
                    }
                }
                // Source-local numeric references are absolute module slots. Rebase
                // before the existing planners translate them into final weld indices.
                foreach (var pair in retained)
                {
                    foreach (string field in WeldModuleIndexFields)
                    {
                        var node = pair.Value;
                        if (removeFunctionality || IsBakedWeldModule(source.Part, node) || IsWeldManagedModule(node) ||
                            IsWeldJettison(node) || (source.RemoveWheelModules && IsWeldWheelDefinition(source.Part, node)))
                        {
                            continue;
                        }

                        string[] values = node.GetValues(field);
                        if (values.Length == 0 && ((field == "DeployModuleIndex" && IsWeldCargoBay(node)) ||
                            (field == "thrustProviderModuleIndex" && WeldRules.IsSurfaceFX(node.GetValue("name")))))
                        {
                            values = new[] { "0" };
                        }

                        if (values.Length == 0)
                        {
                            continue;
                        }

                        int index;
                        if (values.Length != 1 || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index >= original.Length)
                        {
                            throw new InvalidOperationException(node.GetValue("name") + ": cannot remap " + field + " on " + source.Part.partInfo.title);
                        }

                        if (index < 0)
                        {
                            continue;
                        }

                        int next = Array.FindIndex(retained, entry => entry.Key == original[index].Key);
                        if (next < 0)
                        {
                            throw new InvalidOperationException(node.GetValue("name") + ": required module " + original[index].Value.GetValue("name") +
                                " was omitted (" + field + ") on " + source.Part.partInfo.title + ". Restore the provider or ignore its dependent module.");
                        }

                        node.SetValue(field, next.ToString(CultureInfo.InvariantCulture), true);
                    }
                }

                foreach (var pair in slots.Where(pair => ignored.Contains(pair.Key)))
                {
                    source.Config.RemoveNode(pair.Value);
                }

                source.WorkingModuleSlots = retained.Select(pair => pair.Value).ToArray();
                // Wheel removals are stored by node identity; the copy above changes it.
                source.RemovedWheelModules.Clear();
                if (source.RemoveWheelModules)
                {
                    foreach (var pair in retained)
                    {
                        if (IsWeldWheelDefinition(source.Part, pair.Value))
                        {
                            source.RemovedWheelModules.Add(pair.Value);
                        }
                    }
                }

                foreach (var pair in retained)
                {
                    source.InstanceModules.Add(pair.Key, pair.Value);
                }
            }
            else
            {
                foreach (var pair in slots)
                {
                    source.InstanceModules.Add(pair.Key, pair.Value);
                }
            }
        }

        private static readonly string[] WeldModuleIndexFields = { "DeployModuleIndex", "thrustProviderModuleIndex", "deployAnimationController" };
        private static void ApplyUserIgnoredWeldModules(ConfigNode cfg, HashSet<string> ignoredModules)
        {
            if (ignoredModules == null || ignoredModules.Count == 0)
            {
                return;
            }

            var before = WeldConfigModules(cfg).ToArray();
            var retained = before.Where(m => !m.GetValues("name").Any(n => WeldInstanceIgnores.IsTypeIgnored(n, ignoredModules))).ToArray();
            if (before.Length == retained.Length)
            {
                return;
            }
            // Rebase known stock MODULE indices in the same order used by the weld planner.
            // A missing provider is a real error, not permission to bind to a different module.
            foreach (var module in retained)
            {
                foreach (string field in WeldModuleIndexFields)
                {
                    string[] values = module.GetValues(field);
                    if (values.Length == 0)
                    {
                        continue;
                    }

                    int index;
                    if (values.Length != 1 || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index >= before.Length)
                    {
                        throw new InvalidOperationException(module.GetValue("name") + ": cannot remap " + field + " after ignoring modules.");
                    }

                    if (index < 0)
                    {
                        continue;
                    }

                    int next = Array.IndexOf(retained, before[index]);
                    if (next < 0)
                    {
                        throw new InvalidOperationException(module.GetValue("name") + ": required module " + before[index].GetValue("name") + " was ignored (" + field + "). Restore the provider before welding.");
                    }

                    module.SetValue(field, next.ToString(CultureInfo.InvariantCulture), true);
                }
            }

            foreach (var module in before.Except(retained))
            {
                cfg.RemoveNode(module);
            }
        }
    }
}
