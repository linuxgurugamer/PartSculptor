using System;
using System.Collections.Generic;

namespace PartSculptor
{
    // Explicit registrations only: configuration never instantiates arbitrary types.
    internal static class WeldHandlerRegistry
    {
        internal sealed class Registration
        {
            internal readonly string Name;
            internal readonly Func<WeldRule, bool> Accepts;
            // Each handler owns the names, types and defaults it accepts.
            internal readonly Dictionary<string, Func<WeldRule, bool>> BooleanOptions =
                new Dictionary<string, Func<WeldRule, bool>>(StringComparer.Ordinal);
            internal readonly string MergeModule;
            internal readonly Action<ConfigNode, IList<ConfigNode>> Merge;
            internal readonly Func<ConfigNode, string> GroupKey;
            internal readonly bool MapBindingsBeforeGrouping;
            internal readonly Action<ConfigNode, List<WeldEngineModuleGroup>, List<WeldSource>, HashSet<string>> FinalizeDefinition;
            // Merged by its own planner together with linked modules, not by PlanGeneralWeldModules.
            internal readonly bool DedicatedPlanner;

            internal Registration(string name, Func<WeldRule, bool> accepts, string mergeModule = null,
                Action<ConfigNode, IList<ConfigNode>> merge = null, Func<ConfigNode, string> groupKey = null,
                bool mapBindingsBeforeGrouping = false,
                Action<ConfigNode, List<WeldEngineModuleGroup>, List<WeldSource>, HashSet<string>> finalizeDefinition = null,
                bool dedicatedPlanner = false)
            {
                Name = name;
                Accepts = accepts;
                MergeModule = mergeModule;
                Merge = merge;
                GroupKey = groupKey;
                MapBindingsBeforeGrouping = mapBindingsBeforeGrouping;
                FinalizeDefinition = finalizeDefinition;
                DedicatedPlanner = dedicatedPlanner;
            }
        }

        static readonly Dictionary<string, Registration> handlers = Build();
        static readonly Dictionary<string, Registration> mergeModules = BuildMergeIndex();

        static Dictionary<string, Registration> BuildMergeIndex()
        {
            var result = new Dictionary<string, Registration>(StringComparer.Ordinal);
            foreach (var registration in handlers.Values)
                if (registration.Merge != null) result.Add(registration.MergeModule, registration);
            return result;
        }

        // Capability lookup does not opt a module into merging. Used by engine
        // copy isolation and retained modules that need renderer finalization.
        internal static Registration MergeCapability(string moduleName)
        {
            Registration registration;
            return moduleName != null && mergeModules.TryGetValue(moduleName, out registration) ? registration : null;
        }

        internal static Registration MergeHandler(WeldRule rule)
        {
            Registration registration;
            return rule != null && rule.Action == WeldModuleAction.Merge && rule.Handler != null &&
                handlers.TryGetValue(rule.Handler, out registration) && registration.Merge != null &&
                registration.Accepts(rule) ? registration : null;
        }

        static void AddMerge(Dictionary<string, Registration> result, string name, string moduleName,
            Action<ConfigNode, IList<ConfigNode>> merge, Func<ConfigNode, string> groupKey = null,
            bool mapBindingsBeforeGrouping = false,
            Action<ConfigNode, List<WeldEngineModuleGroup>, List<WeldSource>, HashSet<string>> finalizeDefinition = null,
            bool dedicatedPlanner = false)
        {
            result.Add(name, new Registration(name, r => Exact(r) && r.Action == WeldModuleAction.Merge &&
                r.Module == moduleName, moduleName, merge, groupKey, mapBindingsBeforeGrouping, finalizeDefinition, dedicatedPlanner));
        }

        static bool Exact(WeldRule rule) => rule.Selector == "module";
        static bool Family(WeldRule rule) => Exact(rule) || rule.Selector == "modulePattern" || rule.Selector == "baseClass";
        static bool Retain(WeldRule rule) => rule.Action == WeldModuleAction.Retain;
        static bool Bake(WeldRule rule) => rule.Action == WeldModuleAction.Bake;
        static bool Visual(WeldRule rule) => rule.Action == WeldModuleAction.VisualOnly && (Exact(rule) || rule.IsPartSelector);

        static Dictionary<string, Registration> Build()
        {
            var result = new Dictionary<string, Registration>(StringComparer.OrdinalIgnoreCase);
            Action<string, Func<WeldRule, bool>> add = (name, accepts) => result.Add(name, new Registration(name, accepts));
            foreach (string name in new[] { "Wheel", "Deployable" })
                add(name, r => Retain(r) && Family(r));
            foreach (string name in new[] { "Parachute", "Engine", "Gimbal", "RCS", "RCSAnimation",
                "Animation", "AnimationGroup", "Docking", "Light", "CargoBay", "Seat", "Drill", "FuelSwitch", "SurfaceFX" })
                add(name, r => Retain(r) && Exact(r));
            add("ControlSurface", r => Exact(r) && ((Retain(r) && WeldRules.IsControlSurfaceSchema(r.Module)) ||
                (r.Action == WeldModuleAction.Convert && r.Module == WeldRules.ControlSurfaceSourceName)));
            add("SolarPanel", r => Exact(r) && Retain(r) && r.Module == nameof(ModuleDeployableSolarPanel));
            add("Inventory", r => Exact(r) && r.Module == WeldRules.InventoryModuleName &&
                (Retain(r) || r.Action == WeldModuleAction.Merge));
            AddMerge(result, "Command", "ModuleCommand", WeldedPartExporter.MergeWeldCommand);
            AddMerge(result, "SAS", "ModuleSAS", WeldedPartExporter.MergeWeldSAS);
            AddMerge(result, "ProbeControlPoint", "ModuleProbeControlPoint", WeldedPartExporter.MergeWeldProbeControlPoint);
            AddMerge(result, "ReactionWheel", "ModuleReactionWheel", WeldedPartExporter.MergeWeldReactionWheel);
            AddMerge(result, "ColorChanger", "ModuleColorChanger", WeldedPartExporter.MergeWeldFirst,
                WeldedPartExporter.ColorChangerWeldKey, finalizeDefinition: WeldedPartExporter.ScopeWeldColorChanger);
            AddMerge(result, "ScienceContainer", "ModuleScienceContainer", WeldedPartExporter.MergeWeldScienceContainer);
            AddMerge(result, "DataTransmitter", "ModuleDataTransmitter", WeldedPartExporter.MergeWeldDataTransmitter,
                WeldedPartExporter.WeldSignature);
            AddMerge(result, "LiftingSurface", "ModuleLiftingSurface", WeldedPartExporter.MergeWeldLiftingSurface);
            AddMerge(result, "FlagDecal", "FlagDecal", WeldedPartExporter.MergeWeldFirst, WeldedPartExporter.FlagDecalWeldKey);
            AddMerge(result, "AnimateThrottle", "FXModuleAnimateThrottle", WeldedPartExporter.MergeWeldFirst,
                WeldedPartExporter.WeldSignature, mapBindingsBeforeGrouping: true);
            AddMerge(result, "Alternator", "ModuleAlternator", WeldedPartExporter.MergeWeldAlternator);
            AddMerge(result, "SystemHeatRadiator", "ModuleSystemHeatRadiator", WeldedPartExporter.MergeWeldSystemHeatRadiator,
                dedicatedPlanner: true);
            // Linked to the radiators above; the SystemHeat planner owns all three.
            add("SystemHeat", r => Exact(r) && Retain(r) &&
                (r.Module == WeldedPartExporter.SystemHeatName || r.Module == WeldedPartExporter.SystemHeatAnimatorName));
            add("B9PartSwitch", r => Exact(r) && Bake(r) && r.Module == "ModuleB9PartSwitch");
            add("Variant", r => Exact(r) && Bake(r));
            add("GlowStrip", r => Exact(r) && Bake(r));
            add("Separator", Visual);
            add("Compound", Visual);

            result["Inventory"].BooleanOptions.Add("defaultMerge", r => r.Action == WeldModuleAction.Merge);
            result["SolarPanel"].BooleanOptions.Add("allowFreeze", r => true);
            result["RCS"].BooleanOptions.Add("allowEmptyAnimation", r => true);
            result["RCSAnimation"].BooleanOptions.Add("allowEmptyAnimation", r => true);
            result["Light"].BooleanOptions.Add("allowMissingAnimationFallback", r => true);
            return result;
        }

        // Resolve the handler before parsing its options, including inferred names
        // and aliases. Reject invalid or misplaced settings rather than silently ignore them.
        internal static void ReadOptions(WeldRule rule, ConfigNode node)
        {
            Registration registration = null;
            if (rule.Handler != null) handlers.TryGetValue(rule.Handler, out registration);
            foreach (ConfigNode.Value field in node.values)
            {
                const string prefix = "option.";
                if (!field.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string key = field.name.Substring(prefix.Length);
                if (registration == null || !registration.BooleanOptions.ContainsKey(key))
                    throw new FormatException("Unsupported handler option " + field.name + " for " + rule.Label);
                bool value;
                if (rule.BooleanOptions.ContainsKey(key) || !bool.TryParse(field.value, out value))
                    throw new FormatException("Expected one boolean value for " + field.name + " on " + rule.Label);
                rule.BooleanOptions.Add(key, value);
            }
        }

        internal static bool BoolOption(WeldRule rule, string handler, string name)
        {
            Registration registration;
            Func<WeldRule, bool> defaultValue;
            if (rule == null || rule.Handler != handler || !handlers.TryGetValue(handler, out registration) ||
                !registration.BooleanOptions.TryGetValue(name, out defaultValue)) return false;
            bool value;
            return rule.BooleanOptions.TryGetValue(name, out value) ? value : defaultValue(rule);
        }

        internal static IEnumerable<KeyValuePair<string, bool>> EffectiveOptions(WeldRule rule)
        {
            Registration registration;
            if (rule == null || rule.Handler == null || !handlers.TryGetValue(rule.Handler, out registration)) yield break;
            foreach (var option in registration.BooleanOptions)
                yield return new KeyValuePair<string, bool>(option.Key, BoolOption(rule, registration.Name, option.Key));
        }

        // Preserve legacy implicit handlers and stock control-surface conversion.
        // All explicit names are normalized through the same registration table.
        internal static void Resolve(WeldRule rule, string requested)
        {
            string required = null;
            if (Exact(rule))
            {
                if (Retain(rule) && WeldRules.IsControlSurfaceSchema(rule.Module))
                    required = "ControlSurface";
                else if (Retain(rule) && rule.Module == nameof(ModuleDeployableSolarPanel))
                    required = "SolarPanel";
                else if (Retain(rule) && rule.Module == WeldRules.InventoryModuleName &&
                    (requested.Length == 0 || requested.Equals("Inventory", StringComparison.OrdinalIgnoreCase)))
                    required = "Inventory";
                else if (rule.Action == WeldModuleAction.Merge)
                {
                    if (rule.Module == WeldRules.InventoryModuleName)
                        required = "Inventory";
                    else
                    {
                        var capability = MergeCapability(rule.Module);
                        if (capability == null)
                            throw new FormatException("Unsupported merge module: " + rule.Label);
                        required = capability.Name;
                        // Old rules used General for all eleven merge algorithms.
                        // Normalize the alias to the actual registered handler.
                        if (requested.Equals("General", StringComparison.OrdinalIgnoreCase))
                            requested = required;
                    }
                }
                else if (rule.Action == WeldModuleAction.Convert)
                    required = "ControlSurface";
            }
            if (required != null)
            {
                if (requested.Length != 0 && !requested.Equals(required, StringComparison.OrdinalIgnoreCase))
                    throw new FormatException("Unsupported handler for " + rule.Label + "; expected " + required);
                requested = required;
            }
            if (requested.Length == 0)
            {
                if (rule.Action == WeldModuleAction.Merge || rule.Action == WeldModuleAction.Convert)
                    throw new FormatException("Specialized handlers require an exact module name.");
                return;
            }
            Registration registration;
            if (!handlers.TryGetValue(requested, out registration) || !registration.Accepts(rule))
                throw new FormatException("Unsupported handler for " + rule.Label + ": " + requested);
            rule.Handler = registration.Name;
            if (rule.Handler == "ControlSurface" && rule.Module == WeldRules.ControlSurfaceSourceName)
                rule.Action = WeldModuleAction.Convert;
        }
    }
}
