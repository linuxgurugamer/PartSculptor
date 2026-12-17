// Module classification, dispatch, merging, exclusion and reference indices.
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

namespace PartSculptor
{
    internal static partial class MorphedPartExporter
    {
        internal sealed class WeldEngineModuleGroup
        {
            internal WeldSource Source;
            internal ConfigNode Module;
        }

        // Match configured instances by name and ordinal, like the single-part exporter.
        // Only removed/unmapped modifiers are baked; retained modules can calculate their own modifiers.
        static HashSet<PartModule> RetainedWeldModules(Part p, bool removeFunctionality, ConfigNode sourceConfig = null, HashSet<ConfigNode> duplicateEngineModules = null, WeldInstanceIgnores ignoredInstances = null)
        {
            var retained = new HashSet<PartModule>();
            if (removeFunctionality) return retained;
            var matched = new HashSet<PartModule>();
            foreach (ConfigNode config in WeldConfigModules(sourceConfig ?? p.partInfo.partConfig))
            {
                string type = config.GetValue("name") ?? "";
                if (IsIgnoredWeldModule(config) || IsBakedWeldModule(p, config) || type == "Welded") continue;
                if (IsWeldJettison(config)) continue;
                if (IsWeldB9(config))
                {
                    PartModule live = FindWeldB9Live(p, config);
                    if (live != null && (duplicateEngineModules == null || !duplicateEngineModules.Contains(config))) retained.Add(live);
                    continue;
                }
                foreach (PartModule m in WeldInstanceLiveModules(p, ignoredInstances))
                    if (m != null && m.moduleName == type && matched.Add(m))
                    {
                        // Advance the ordinal even for a duplicate that will not be exported.
                        if (duplicateEngineModules == null || !duplicateEngineModules.Contains(config)) retained.Add(m);
                        break;
                    }
            }
            return retained;
        }

        static bool IsWeldVisualSwitcher(ConfigNode module)
        {
            string type = module.GetValue("name") ?? "";
            if (type == "ModulePartVariants" || type == "KSPTextureSwitch" || type == "FStextureSwitch2" ||
                type == "FSmeshSwitch" || type == "FStextureSwitch") return true;
            if (type != "ModuleB9PartSwitch") return false;
            return WeldB9Subtypes(module).Any(subtype =>
                subtype.HasValue("transform") || subtype.HasValue("node") ||
                subtype.nodes.Cast<ConfigNode>().Any(n => n.name == "TEXTURE" || n.name == "MATERIAL" ||
                    n.name == "TRANSFORM" || n.name == "NODE" || n.name == "MODULE" ||
                    new[] { "TEXTURE:", "MATERIAL:", "TRANSFORM:", "NODE:", "MODULE:" }.Any(prefix => n.name.StartsWith(prefix, StringComparison.Ordinal))));
        }
        static bool IsBakedWeldModule(Part part, ConfigNode module)
        {
            string type = module.GetValue("name") ?? "";
            if (Baked.Contains(type) || IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type)) return true;
            if (IsWeldSeparatorModule(type) || HasWeldSeparator(part) || HasWeldCompound(part)) return true;
            if (IsWeldPartInfo(type)) return true;
            if (IsWeldGlowStrip(type)) return true;
            if (type != "ModuleB9PartSwitch" || part == null || part.partInfo == null || part.partInfo.partConfig == null) return false;
            // A patch can turn an original fuel-only switch into a visual switch.
            string id = module.GetValue("moduleID");
            var patched = WeldConfigModules(part.partInfo.partConfig).Where(m => m.GetValue("name") == type).ToArray();
            var exact = patched.Where(m => (m.GetValue("moduleID") ?? "") == (id ?? "")).ToArray();
            return exact.Length != 0 ? exact.Any(IsWeldVisualSwitcher) :
                string.IsNullOrEmpty(id) && patched.Any(IsWeldVisualSwitcher);
        }

        static IEnumerable<ConfigNode> WeldConfigModules(ConfigNode config)
        {
            return config.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal));
        }

        // PartInfo metadata describes each original part, not the resulting weld.
        // Match the exact built-in name; other metadata can be omitted by ignoreModule.
        static bool IsWeldPartInfo(string type)
        { return type == "ModulePartInfo"; }
        static bool IsIgnoredWeldModule(ConfigNode module)
        { return module.GetValues("name").Any(PartSculptorWhiteBlacklist.IgnoreModule); }
        static void RemoveIgnoredWeldModules(ConfigNode cfg)
        {
            foreach (ConfigNode module in WeldConfigModules(cfg).Where(IsIgnoredWeldModule).ToArray())
                cfg.RemoveNode(module);
        }

        static bool RemoveWeldPartInfoModules(ConfigNode cfg)
        {
            ConfigNode[] omitted = WeldConfigModules(cfg)
                .Where(m => m.GetValues("name").Any(IsWeldPartInfo)).ToArray();
            foreach (ConfigNode module in omitted) cfg.RemoveNode(module);
            return omitted.Length != 0;
        }
        internal static string StripWeldPartInfoModules(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (!RemoveWeldPartInfoModules(cfg)) return text;
            var result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        static bool IsWeldEngine(ConfigNode module)
        {
            string type = module.GetValue("name");
            return type == "ModuleEngines" || type == "ModuleEnginesFX";
        }
        static bool IsWeldRcs(ConfigNode module)
        {
            string type = module.GetValue("name");
            return type == "ModuleRCS" || type == "ModuleRCSFX";
        }

        static bool TryWeldEngineHeat(WeldSource source, ConfigNode module, out double heat)
        {
            heat = 0;
            string[] values = module.GetValues("heatProduction");
            if (values.Length != 0)
                return values.Length == 1 && double.TryParse(values[0], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out heat) && heat >= 0 && heat <= float.MaxValue;
            // An omitted value is not necessarily zero. Resolve the matching live engine
            // only when the configured and live engine order/types agree.
            ConfigNode[] configured = WeldConfigModules(source.Config).Where(IsWeldEngine).ToArray();
            var live = new List<ModuleEngines>();
            if (source.Part.Modules != null)
                foreach (PartModule item in WeldInstanceLiveModules(source.Part, source.InstanceIgnores))
                    if (item is ModuleEngines engine) live.Add(engine);
            if (configured.Length != live.Count) return false;
            for (int i = 0; i < configured.Length; ++i)
                if (configured[i].GetValue("name") != live[i].moduleName) return false;
            int index = Array.IndexOf(configured, module);
            if (index < 0) return false;
            heat = live[index].heatProduction;
            return heat >= 0 && heat <= float.MaxValue;
        }
        static bool TryWeldEngineThrust(ConfigNode module, string field, out double thrust)
        {
            thrust = 0;
            string[] values = module.GetValues(field);
            if (values.Length == 0) return field == "minThrust";
            return values.Length == 1 && double.TryParse(values[0], NumberStyles.Float,
                CultureInfo.InvariantCulture, out thrust) && thrust >= 0 && thrust <= float.MaxValue;
        }
        static readonly HashSet<string> GeneralWeldMergeTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "ModuleCommand", "ModuleSAS", "ModuleProbeControlPoint", "ModuleReactionWheel",
            "ModuleColorChanger", "ModuleScienceContainer", "ModuleDataTransmitter",
            "ModuleLiftingSurface", "FlagDecal", "FXModuleAnimateThrottle", "ModuleAlternator"
        };
        static bool IsGeneralWeldMerge(string type) { return GeneralWeldMergeTypes.Contains(type); }
        static string WeldSignature(ConfigNode module)
        {
            var text = new StringBuilder(); WriteConfigNode(text, module, 0); return text.ToString();
        }

        static bool WeldBool(ConfigNode node, string field, bool fallback)
        {
            bool value; return bool.TryParse(node.GetValue(field), out value) ? value : fallback;
        }
        static void WeldNumber(ConfigNode result, IList<ConfigNode> modules, string field, double fallback,
            Func<IEnumerable<double>, double> combine)
        {
            if (modules.Any(m => m.HasValue(field)))
                result.SetValue(field, Number(combine(modules.Select(m => ConfigNumber(m, field, fallback)))), true);
        }
        static void WeldBoolean(ConfigNode result, IList<ConfigNode> modules, string field, bool fallback, bool any)
        {
            if (modules.Any(m => m.HasValue(field)))
                result.SetValue(field, (any ? modules.Any(m => WeldBool(m, field, fallback)) :
                    modules.All(m => WeldBool(m, field, fallback))).ToString(), true);
        }

        static string GeneralWeldKey(ConfigNode module)
        {
            string type = module.GetValue("name");
            // Never merge different ModuleManager conditions: they may be mutually exclusive.
            string key = module.name + "\n" + type;
            if (type == "ModuleColorChanger")
            {
                string property = module.GetValue("shaderProperty");
                if (string.IsNullOrEmpty(property)) property = module.GetValue("ShaderProperty");
                // Different moduleIDs, renderer bindings, curves and controls are not interchangeable.
                // In particular, do not merge an engine heatColor controller into pod lights.
                return key + "\n" + property + "\n" + WeldSignature(module);
            }
            if (type == "FlagDecal")
            {
                string quad = module.GetValue("textureQuadName");
                return key + "\n" + (string.IsNullOrEmpty(quad) ? WeldSignature(module) : quad);
            }
            // Different antenna types/packet settings remain independent; only exact duplicates combine.
            if (type == "ModuleDataTransmitter") return key + "\n" + WeldSignature(module);
            // Only consolidate identical throttle animations: different clips, engine IDs,
            // response settings or other fields must keep their own definitions.
            if (type == "FXModuleAnimateThrottle") return key + "\n" + WeldSignature(module);
            return key;
        }
        static ConfigNode MergeGeneralWeldDefinition(IList<ConfigNode> modules)
        {
            ConfigNode result = Copy(modules[0]);
            switch (result.GetValue("name"))
            {
                case "ModuleCommand":
                    WeldNumber(result, modules, "minimumCrew", 0, v => v.Min());
                    WeldBoolean(result, modules, "requiresPilot", true, false);
                    WeldBoolean(result, modules, "requiresTelemetry", true, false);
                    WeldBoolean(result, modules, "remoteControl", true, true);
                    WeldBoolean(result, modules, "hasHibernation", false, true);
                    ConfigNode firstPoint = modules.SelectMany(m => m.GetNodes("CONTROLPOINT")).FirstOrDefault();
                    result.RemoveNodes("CONTROLPOINT");
                    if (firstPoint != null) result.AddNode(Copy(firstPoint));
                    MergeWeldResourceRates(result, modules);
                    break;
                case "ModuleSAS":
                    WeldNumber(result, modules, "SASServiceLevel", 0, v => v.Max());
                    WeldBoolean(result, modules, "RequireCrew", false, false);
                    break;
                case "ModuleProbeControlPoint":
                    WeldNumber(result, modules, "minimumCrew", 1, v => v.Min());
                    WeldBoolean(result, modules, "multiHop", false, true);
                    break;
                case "ModuleReactionWheel":
                    foreach (string field in new[] { "PitchTorque", "YawTorque", "RollTorque" })
                        result.SetValue(field, Number(modules.Sum(m => ConfigNumber(m, field, 5))), true);
                    MergeWeldResourceRates(result, modules);
                    break;
                case "FXModuleAnimateThrottle":
                    // Matching definitions use the first copy without scaling its animation settings.
                    break;
                case "ModuleAlternator":
                    // Output rates are additive, including different resources in one alternator.
                    MergeWeldResourceRates(result, modules, true);
                    break;
                case "ModuleScienceContainer":
                    WeldNumber(result, modules, "storageRange", 1, v => v.Max());
                    WeldBoolean(result, modules, "evaOnlyStorage", true, false);
                    WeldBoolean(result, modules, "dataIsStorable", true, true);
                    WeldBoolean(result, modules, "dataIsRecoverable", true, true);
                    break;
                case "ModuleDataTransmitter":
                    if (WeldBool(result, "antennaCombinable", false))
                    {
                        double power = ConfigNumber(result, "antennaPower", 500000);
                        double exponent = ConfigNumber(result, "antennaCombinableExponent", 0.75);
                        result.SetValue("antennaPower", Number(power * Math.Pow(modules.Count, exponent)), true);
                    }
                    break;
                case "ModuleLiftingSurface":
                    result.SetValue("deflectionLiftCoeff", Number(modules.Sum(m => ConfigNumber(m, "deflectionLiftCoeff", 1.5))), true);
                    break;
            }
            return result;
        }

        static void PlanGeneralWeldModules(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var groups = new Dictionary<string, List<WeldEngineModuleGroup>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
                foreach (ConfigNode module in WeldConfigModules(source.Config))
                {
                    if (!IsGeneralWeldMerge(module.GetValue("name") ?? "")) continue;
                    // If a throttle animation has a named transform remapped for this engine,
                    // compare the exported binding as well as the original definition.
                    string key = GeneralWeldKey(module);
                    if (module.GetValue("name") == "FXModuleAnimateThrottle")
                    {
                        ConfigNode mapped = Copy(module);
                        RemapWeldTransformReferences(mapped, source.TransformNames);
                        RemapWeldEffectReferences(mapped, source.EffectNames);
                        RemapWeldThrustProviderIndex(mapped, source, module);
                        key = GeneralWeldKey(mapped);
                    }
                    else
                    {
                        int providerIndex;
                        if (source.ThrustProviderIndices.TryGetValue(module, out providerIndex))
                            key += "\nprovider=" + providerIndex.ToString(CultureInfo.InvariantCulture);
                    }
                    List<WeldEngineModuleGroup> group;
                    if (!groups.TryGetValue(key, out group)) groups.Add(key, group = new List<WeldEngineModuleGroup>());
                    group.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                }
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(false)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            foreach (var group in groups.Values)
            {
                var first = group[0];
                bool colorChanger = first.Module.GetValue("name") == "ModuleColorChanger";
                if (group.Count < 2 && !colorChanger) continue;
                ConfigNode definition = MergeGeneralWeldDefinition(group.Select(g => g.Module).ToList());
                if (colorChanger) ScopeWeldColorChanger(definition, group, sources, used);
                first.Source.MergedDefinitions.Add(first.Module, definition);
                if (group.Count > 1) first.Source.GeneralModuleCopies.Add(first.Module, group.Count);
                foreach (var duplicate in group.Skip(1)) duplicate.Source.MergedModules.Add(duplicate.Module);
            }
        }

        static void PlanWeldSolarPanels(List<WeldSource> sources, bool removeFunctionality, bool freezeSolar)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                if (source.CompoundVisualOnly) continue;
                var modules = WeldConfigModules(source.Config).Where(IsWeldNonTrackingSolar).ToArray();
                var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleDeployableSolarPanel>().ToArray();
                if (modules.Length == 0 && live.Length == 0) continue;
                if (modules.Length != live.Length || live.Any(m => m.GetType() != typeof(ModuleDeployableSolarPanel) || (m.isTracking && !(freezeSolar && CanFreezeWeldSolar(m)))))
                    throw new InvalidOperationException("Cannot match non-tracking solar panel configuration on " + source.Part.partInfo.title);
                for (int i = 0; i < modules.Length; ++i)
                {
                    ConfigNode module = modules[i];
                    ModuleDeployableSolarPanel panel = live[i];
                    // Do not mutate the part's loaded or original config. Bind the actual live model names.
                    ConfigNode definition = Copy(module);
                    definition.SetValue("isTracking", "false", true);
                    definition.SetValue("animationName", panel.animationName ?? "", true);
                    definition.SetValue("pivotName", panel.pivotName ?? "", true);
                    definition.SetValue("raycastTransformName", panel.raycastTransformName ?? "", true);
                    definition.SetValue("secondaryTransformName", panel.secondaryTransformName ?? "", true);
                    bool frozen = freezeSolar && CanFreezeWeldSolar(panel);
                    if (frozen)
                    {
                        definition.SetValue("animationName", "", true);
                        definition.SetValue("pivotName", "", true);
                        definition.SetValue("secondaryTransformName", "", true);
                        definition.SetValue("retractable", "false", true);
                        if (MorphedPartExportWindow.logSolar) Log.Info("[weld-solar] freezing extended solar panel: " + source.Part.partInfo.name);
                    }
                    foreach (string field in new[] { "pivotName", "raycastTransformName", "secondaryTransformName" })
                    {
                        string target = definition.GetValue(field);
                        if (string.IsNullOrEmpty(target))
                        {
                            if (frozen && field == "raycastTransformName")
                                throw new InvalidOperationException("Frozen solar panel has no raycast reference: " + source.Part.partInfo.title);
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
                                throw new InvalidOperationException("Solar panel transform shares an engine binding: " + target);
                        }
                        else ReserveWeldAnimationTransformName(source, target, index, used);
                    }
                    source.MergedDefinitions.Add(module, definition);
                    if (MorphedPartExportWindow.logSolar) Log.Info("[weld-solar] non-tracking panel: " + source.Part.partInfo.name + "; raycast=" + definition.GetValue("raycastTransformName"));
                }
            }
        }

        // Merge repeated copies of the same engine part, not unrelated engines or distinct
        // modes. A full serialized module signature includes conditional node names, IDs,
        // propellants, curves and other values. The ordinal preserves intentional repeats
        // within a single original part (including identical multi-nozzle modules).
        static void PlanDuplicateEngineModules(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var groups = new Dictionary<string, List<WeldEngineModuleGroup>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                if (!modules.Any(IsWeldEngine)) continue;
                var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (ConfigNode module in modules)
                {
                    string type = module.GetValue("name") ?? "";
                    if (source.RemovedWheelModules.Contains(module) || IsBakedWeldModule(source.Part, module) || type == "Welded" || IsWeldJettison(module) || IsGeneralWeldMerge(type)) continue;
                    // B9 has its own additive consolidation, not engine-copy semantics.
                    if (IsWeldB9(module)) continue;
                    if (IsWeldAnimationModule(module) || IsWeldCargoBay(module) || IsWeldAnimationGroup(module)) continue;
                    if (IsWeldLightModule(module) || IsWeldNonTrackingSolar(module) || IsWeldControlSurface(module)) continue;
                    if (IsWeldKerbalSeat(module)) continue;
                    if (IsWeldRcs(module)) continue;
                    if (IsRcsAnimationDriver(type)) continue;
                    // Docking ports are independent spatial controllers, even on engine parts.
                    if (IsWeldDockingNode(module)) continue;
                    double maxThrust = 0, minThrust = 0;
                    // Do not consolidate a propulsion definition whose thrust is ambiguous.
                    bool engine = IsWeldEngine(module);
                    if (engine && (!TryWeldEngineThrust(module, "maxThrust", out maxThrust) ||
                        !TryWeldEngineThrust(module, "minThrust", out minThrust)))
                    {
                        if (sources.Count(s => WeldConfigModules(s.Config).Any(IsWeldEngine)) > 1)
                            throw new InvalidOperationException("Cannot combine engines with invalid or ambiguous thrust values: " + source.Part.partInfo.title);
                        continue;
                    }
                    var signature = new StringBuilder();
                    WriteConfigNode(signature, module, 0);
                    string key = source.Part.partInfo.name + "\n" + signature.ToString();
                    key += "\n" + source.EngineIdentity;
                    int ordinal;
                    occurrences.TryGetValue(key, out ordinal);
                    occurrences[key] = ordinal + 1;
                    List<WeldEngineModuleGroup> matches;
                    if (!groups.TryGetValue(key, out matches))
                        groups.Add(key, matches = new List<WeldEngineModuleGroup>());
                    if (ordinal == matches.Count)
                    {
                        matches.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                        source.EngineModuleCopies.Add(module, 1);
                        continue;
                    }
                    WeldEngineModuleGroup first = matches[ordinal];
                    int copies = first.Source.EngineModuleCopies[first.Module] + 1;
                    if (engine)
                    {
                        if (maxThrust * copies > float.MaxValue || minThrust * copies > float.MaxValue)
                            throw new InvalidOperationException("Combined engine thrust exceeds the supported range.");
                        double heat, previousHeat;
                        if (!TryWeldEngineHeat(source, module, out heat) ||
                            (!first.Source.EngineHeatTotals.TryGetValue(first.Module, out previousHeat) &&
                             !TryWeldEngineHeat(first.Source, first.Module, out previousHeat)) ||
                            previousHeat + heat > float.MaxValue)
                            throw new InvalidOperationException("Cannot sum heatProduction for " + source.Part.partInfo.title +
                                ": invalid or ambiguous value, or combined heat exceeds the supported range.");
                        first.Source.EngineHeatTotals[first.Module] = previousHeat + heat;
                    }
                    source.DuplicateEngineModules.Add(module);
                    if (engine) source.DuplicateEngineProviders.Add(module, first);
                    first.Source.EngineModuleCopies[first.Module] = copies;
                }
            }
        }
        // Use the complete zero-based PartModule order, not an engine-only list.
        // The preliminary pass supplies unique engine identities for general merging;
        // the second pass counts only retained definitions after all merges are planned.
        static void PlanWeldThrustProviderIndices(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            foreach (WeldSource source in sources)
            {
                source.WeldEngineIndices.Clear();
                source.ThrustProviderIndices.Clear();
                source.ThrustProviderWarnings.Clear();
            }
            int nextIndex = 0;
            foreach (WeldSource source in sources)
                foreach (ConfigNode module in WeldConfigModules(source.Config))
                {
                    if (!RetainWeldConfigModule(source, module)) continue;
                    if (IsWeldEngine(module)) source.WeldEngineIndices.Add(module, nextIndex);
                    ++nextIndex;
                }
            // A removed duplicate still refers to the retained engine, including multi-mode parts.
            foreach (WeldSource source in sources)
                foreach (var duplicate in source.DuplicateEngineProviders)
                    source.WeldEngineIndices.Add(duplicate.Key,
                        duplicate.Value.Source.WeldEngineIndices[duplicate.Value.Module]);
            foreach (WeldSource source in sources)
            {
                // Resolve the original index before filtering: even omitted source modules
                // occupy a slot in the original configuration.
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                foreach (ConfigNode module in modules)
                {
                    if (IsBakedWeldModule(source.Part, module) || IsWeldJettison(module)) continue;
                    string raw = module.GetValue("thrustProviderModuleIndex");
                    if (raw == null && module.GetValue("name") != "ModuleSurfaceFX") continue;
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
        static bool RetainWeldConfigModule(WeldSource source, ConfigNode module)
        {
            return !source.RemovedWheelModules.Contains(module) && !IsBakedWeldModule(source.Part, module) && !IsIgnoredWeldModule(module) && module.GetValue("name") != "Welded" &&
                !IsWeldJettison(module) && !IsExcludedExportModule(module) &&
                !source.DuplicateEngineModules.Contains(module) && !source.MergedModules.Contains(module);
        }
        static void RemapWeldThrustProviderIndex(ConfigNode copy, WeldSource source, ConfigNode module)
        {
            int index;
            if (source.ThrustProviderIndices.TryGetValue(module, out index))
                copy.SetValue("thrustProviderModuleIndex", index.ToString(CultureInfo.InvariantCulture), true);
        }
        static ConfigNode CopyWeldEngineModule(WeldSource source, ConfigNode module)
        {
            ConfigNode merged;
            ConfigNode copy = source.MergedDefinitions.TryGetValue(module, out merged) ? Copy(merged) : Copy(module);
            RemapWeldTransformReferences(copy, source.TransformNames);
            string thrusterName;
            if (source.RcsThrusterNames.TryGetValue(module, out thrusterName))
                copy.SetValue("thrusterTransformName", thrusterName, true);
            RemapWeldEffectReferences(copy, source.EffectNames);
            string runningEffect;
            if (source.RcsRunningEffects.TryGetValue(module, out runningEffect))
                copy.SetValue("runningEffectName", runningEffect, true);
            RemapWeldNodeReferences(copy, source.AttachmentNodeNames);
            RemapWeldThrustProviderIndex(copy, source, module);
            WeldAnimationGroup animationGroup;
            if (source.AnimationProviders.TryGetValue(module, out animationGroup))
            {
                while (copy.HasValue("animationName")) copy.RemoveValue("animationName");
                copy.AddValue("animationName", animationGroup.Name);
            }
            int copies;
            if (!source.EngineModuleCopies.TryGetValue(module, out copies) || copies <= 1) return copy;
            if (IsWeldEngine(module))
            {
                // KSP engine modules can address multiple same-named thrust transforms.
                // Preserve combined configured thrust and heat, without multiplying ISP or ratios.
                foreach (string field in new[] { "maxThrust", "minThrust" })
                {
                    double thrust;
                    if (module.GetValue(field) != null && TryWeldEngineThrust(module, field, out thrust))
                        copy.SetValue(field, Number(thrust * copies), true);
                }
                double heat;
                if (source.EngineHeatTotals.TryGetValue(module, out heat))
                    copy.SetValue("heatProduction", Number(heat), true);
            }
            return copy;
        }
        static IEnumerable<KeyValuePair<string, T>> WeldInstanceSlots<T>(IEnumerable<T> modules, Func<T, string> nameOf)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (T module in modules)
            {
                string name = nameOf(module);
                if (string.IsNullOrEmpty(name)) name = "(unnamed)";
                int occurrence;
                counts.TryGetValue(name, out occurrence);
                counts[name] = occurrence + 1;
                yield return new KeyValuePair<string, T>(WeldInstanceIgnores.Key(name, occurrence), module);
            }
        }
        static IEnumerable<PartModule> WeldInstanceLiveModules(Part part, WeldInstanceIgnores ignores)
        {
            if (part == null || part.Modules == null) return Enumerable.Empty<PartModule>();
            var live = part.Modules.Cast<PartModule>().Where(m => m != null);
            if (ignores == null || !ignores.Any) return live;
            return WeldInstanceSlots(live, m => m.moduleName).Where(pair => !ignores.Omits(part, pair.Key)).Select(pair => pair.Value);
        }
        static IEnumerable<ConfigNode> ActiveWeldModules(Part part, ConfigNode config, WeldInstanceIgnores ignores)
        {
            if (config == null) return Enumerable.Empty<ConfigNode>();
            if (ignores == null || !ignores.Any) return WeldConfigModules(config);
            return WeldInstanceSlots(WeldConfigModules(config), m => m.GetValue("name"))
                .Where(pair => !ignores.Omits(part, pair.Key)).Select(pair => pair.Value);
        }
        static void ApplySourceInstanceIgnores(WeldSource source, bool removeFunctionality)
        {
            // The config basis is selected. Clone only
            // when necessary; never mutate the source part or its shared prefab config.
            var ignored = source.InstanceIgnores == null ? new HashSet<string>() :
                new HashSet<string>(source.InstanceIgnores.ForPart(source.Part), StringComparer.Ordinal);
            var slots = WeldInstanceSlots(WeldConfigModules(source.Config), m => m.GetValue("name")).ToArray();
            if (source.InstanceIgnores != null)
                foreach (var pair in slots)
                    if (IsUserIgnoredWeldModule(pair.Value.GetValue("name"), source.InstanceIgnores.Types)) ignored.Add(pair.Key);
            bool changed = slots.Any(pair => ignored.Contains(pair.Key) && pair.Value.GetValue("name") != "Welded");
            if (changed)
            {
                source.Config = Copy(source.Config);
                slots = WeldInstanceSlots(WeldConfigModules(source.Config), m => m.GetValue("name")).ToArray();
                var original = WeldInstanceSlots(source.OriginalModuleSlots, m => m.GetValue("name")).ToArray();
                var retained = slots.Where(pair => !ignored.Contains(pair.Key) || pair.Value.GetValue("name") == "Welded").ToArray();
                // Source-local numeric references are absolute module slots. Rebase
                // before the existing planners translate them into final weld indices.
                foreach (var pair in retained)
                    foreach (string field in WeldModuleIndexFields)
                    {
                        var node = pair.Value;
                        if (removeFunctionality || IsBakedWeldModule(source.Part, node) || IsExcludedExportModule(node) ||
                            IsWeldJettison(node) || (source.RemoveWheelModules && IsWeldWheelDefinition(source.Part, node))) continue;
                        string[] values = node.GetValues(field);
                        if (values.Length == 0 && ((field == "DeployModuleIndex" && IsWeldCargoBay(node)) ||
                            (field == "thrustProviderModuleIndex" && node.GetValue("name") == "ModuleSurfaceFX")))
                            values = new[] { "0" };
                        if (values.Length == 0) continue;
                        int index;
                        if (values.Length != 1 || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index >= original.Length)
                            throw new InvalidOperationException(node.GetValue("name") + ": cannot remap " + field + " on " + source.Part.partInfo.title);
                        if (index < 0) continue;
                        int next = Array.FindIndex(retained, entry => entry.Key == original[index].Key);
                        if (next < 0)
                            throw new InvalidOperationException(node.GetValue("name") + ": required module " + original[index].Value.GetValue("name") +
                                " was omitted (" + field + ") on " + source.Part.partInfo.title + ". Restore the provider or ignore its dependent module.");
                        node.SetValue(field, next.ToString(CultureInfo.InvariantCulture), true);
                    }
                foreach (var pair in slots.Where(pair => ignored.Contains(pair.Key) && pair.Value.GetValue("name") != "Welded"))
                    source.Config.RemoveNode(pair.Value);
                source.OriginalModuleSlots = retained.Select(pair => pair.Value).ToArray();
                // Wheel removals are stored by node identity; the copy above changes it.
                source.RemovedWheelModules.Clear();
                if (source.RemoveWheelModules)
                    foreach (var pair in retained)
                        if (IsWeldWheelDefinition(source.Part, pair.Value)) source.RemovedWheelModules.Add(pair.Value);
                foreach (var pair in retained) source.InstanceModules.Add(pair.Key, pair.Value);
            }
            else foreach (var pair in slots) source.InstanceModules.Add(pair.Key, pair.Value);
        }

        internal static bool IsUserIgnoredWeldModule(string type, HashSet<string> ignoredModules)
        {
            if (ignoredModules == null || string.IsNullOrEmpty(type) || type == "Welded") return false;
            return ignoredModules.Contains(type) || (IsWeldControlSurfaceName(type) &&
                (ignoredModules.Contains("ModuleControlSurface") || ignoredModules.Contains("ModuleWeldedControlSurface")));
        }

        static readonly string[] WeldModuleIndexFields = { "DeployModuleIndex", "thrustProviderModuleIndex", "deployAnimationController" };
        static void ApplyUserIgnoredWeldModules(ConfigNode cfg, HashSet<string> ignoredModules)
        {
            if (ignoredModules == null || ignoredModules.Count == 0) return;
            var before = WeldConfigModules(cfg).ToArray();
            var retained = before.Where(m => !m.GetValues("name").Any(n => IsUserIgnoredWeldModule(n, ignoredModules))).ToArray();
            if (before.Length == retained.Length) return;
            // Rebase known stock MODULE indices in the same order used by the weld planner.
            // A missing provider is a real error, not permission to bind to a different module.
            foreach (ConfigNode module in retained)
                foreach (string field in WeldModuleIndexFields)
                {
                    string[] values = module.GetValues(field);
                    if (values.Length == 0) continue;
                    int index;
                    if (values.Length != 1 || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index >= before.Length)
                        throw new InvalidOperationException(module.GetValue("name") + ": cannot remap " + field + " after ignoring modules.");
                    if (index < 0) continue;
                    int next = Array.IndexOf(retained, before[index]);
                    if (next < 0)
                        throw new InvalidOperationException(module.GetValue("name") + ": required module " + before[index].GetValue("name") + " was ignored (" + field + "). Restore the provider before welding.");
                    module.SetValue(field, next.ToString(CultureInfo.InvariantCulture), true);
                }
            foreach (ConfigNode module in before.Except(retained)) cfg.RemoveNode(module);
        }
    }
}
