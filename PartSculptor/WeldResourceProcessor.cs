// Resource and inventory consolidation, tank switching and fuel configuration.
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
        internal static string InventorySummary(ModuleInventoryPart[] items, bool sum)
        {
            if (items.Length == 0)
            {
                return "No available inventory";
            }

            var largest = items.OrderByDescending(m => !m.HasPackedVolumeLimit).ThenByDescending(m => m.packedVolumeLimit).First();
            long slots = sum ? items.Sum(m => (long)m.InventorySlots) : largest.InventorySlots;
            double volume = sum ? items.Sum(m => (double)m.packedVolumeLimit) : largest.packedVolumeLimit;
            return slots + " slots, " + (largest.HasPackedVolumeLimit ? volume.ToString("0.##") + " L" : "unlimited volume");
        }

        private static bool IsWeldB9(ConfigNode module)
        {
            return module.GetValue("name") == "ModuleB9PartSwitch";
        }
        private static IEnumerable<ConfigNode> WeldB9Subtypes(ConfigNode module)
        {
            return module.nodes.Cast<ConfigNode>().Where(n => n.name == "SUBTYPE" ||
                n.name.StartsWith("SUBTYPE:", StringComparison.Ordinal));
        }
        internal static object WeldB9Member(object target, string name)
        {
            if (target == null)
            {
                return null;
            }

            var member = ExponentBinding.FindMember(target.GetType(), name);
            return member == null ? null : ExponentBinding.Read(member, target);
        }
        private static PartModule FindWeldB9Live(Part part, ConfigNode config, bool strict = false, WeldInstanceIgnores ignores = null)
        {
            if (part.Modules == null)
            {
                return null;
            }

            string id = config.GetValue("moduleID") ?? "";
            PartModule found = null;
            foreach (PartModule live in WeldInstanceLiveModules(part, ignores))
            {
                if (live == null || live.moduleName != "ModuleB9PartSwitch")
                {
                    continue;
                }

                string liveId;
                try
                {
                    liveId = Convert.ToString(WeldB9Member(live, "moduleID"), CultureInfo.InvariantCulture);
                }
                catch (Exception) { if (strict) { throw; } continue; }
                if ((liveId ?? "") != id)
                {
                    continue;
                }

                if (found != null)
                {
                    return strict ? throw new InvalidOperationException("Ambiguous B9 moduleID '" + id + "' on " + part.partInfo.title) : (PartModule)null;
                }
                found = live;
            }
            return found;
        }
        private static double WeldB9Number(ConfigNode node, string field, double fallback = 0)
        {
            string[] values = node.GetValues(field);
            if (values.Length == 0)
            {
                return fallback;
            }

            double value;
            return values.Length != 1 || !double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > float.MaxValue
                ? throw new InvalidOperationException("Cannot merge B9PartSwitch: invalid " + field + " in " + (node.GetValue("name") ?? node.name))
                : value;
        }
        private static readonly string[] WeldB9AdditiveFields = { "volumeAdded", "addedMass", "addedCost" };
        private static readonly string[] WeldB9PartFields = { "maxTemp", "skinMaxTemp", "attachNode", "crashTolerance", "CoMOffset", "CoPOffset", "CoLOffset", "CenterOfBuoyancy", "CenterOfDisplacement", "stackSymmetry" };
        // Compare everything except additive values and the module identifier. Subtype order
        // is significant (B9 uses it to break equal defaultSubtypePriority values).
        private static string WeldB9Signature(ConfigNode module)
        {
            ConfigNode shape = new ConfigNode(module.name);
            foreach (ConfigNode.Value v in module.values)
            {
                if (v.name != "baseVolume" && v.name != "moduleID")
                {
                    shape.AddValue(v.name, v.value);
                }
            }

            foreach (ConfigNode node in module.nodes)
            {
                if (!WeldB9Subtypes(module).Contains(node))
                {
                    shape.AddNode(Copy(node));
                    continue;
                }
                var subtype = shape.AddNode(node.name);
                foreach (ConfigNode.Value v in node.values)
                {
                    if (!WeldB9AdditiveFields.Contains(v.name))
                    {
                        subtype.AddValue(v.name, v.value);
                    }
                }

                foreach (ConfigNode child in node.nodes)
                {
                    subtype.AddNode(Copy(child));
                }
            }
            return WeldSignature(shape);
        }
        private static bool WeldB9Linked(WeldSource source, ConfigNode module)
        {
            string id = module.GetValue("moduleID");
            return !string.IsNullOrEmpty(module.GetValue("parentID")) ||
                WeldB9Subtypes(module).Any(s => s.HasValue("volumeAddedToParent")) ||
                (!string.IsNullOrEmpty(id) && WeldConfigModules(source.Config).Any(m => IsWeldB9(m) && m.GetValue("parentID") == id));
        }
        private static double WeldB9Volume(WeldEngineModuleGroup item)
        {
            PartModule live = FindWeldB9Live(item.Source.Part, item.Module, true, item.Source.InstanceIgnores);
            object value = WeldB9Member(live, "baseVolume");
            double volume = value != null ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : WeldB9Number(item.Module, "baseVolume");
            return double.IsNaN(volume) || double.IsInfinity(volume) || volume < 0 || volume > float.MaxValue
                ? throw new InvalidOperationException("Invalid B9PartSwitch baseVolume on " + item.Source.Part.partInfo.title)
                : volume;
        }
        private static double WeldB9Sum(IEnumerable<double> values)
        {
            double total = values.Sum();
            return double.IsNaN(total) || double.IsInfinity(total) || Math.Abs(total) > float.MaxValue
                ? throw new InvalidOperationException("Combined B9PartSwitch value exceeds the supported range.")
                : total;
        }
        private static string WeldB9CurrentSubtype(WeldEngineModuleGroup item)
        {
            PartModule live = FindWeldB9Live(item.Source.Part, item.Module, true, item.Source.InstanceIgnores);
            object current = WeldB9Member(live, "CurrentSubtype");
            return Convert.ToString(WeldB9Member(current, "Name") ?? WeldB9Member(current, "subtypeName") ??
                WeldB9Member(live, "currentSubtype"), CultureInfo.InvariantCulture);
        }
        private static ConfigNode MergeWeldB9Definition(List<WeldEngineModuleGroup> group)
        {
            ConfigNode result = Copy(group[0].Module);
            result.SetValue("baseVolume", Number(WeldB9Sum(group.Select(WeldB9Volume))), true);
            string[] current = group.Select(WeldB9CurrentSubtype).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToArray();
            if (current.Length > 1)
            {
                throw new InvalidOperationException("Cannot merge B9PartSwitch tanks with different active subtypes. Select the same subtype before welding.");
            }

            ConfigNode[] subtypes = WeldB9Subtypes(result).ToArray();
            var originals = group.Select(g => WeldB9Subtypes(g.Module).ToArray()).ToArray();
            for (int i = 0; i < subtypes.Length; ++i)
            {
                foreach (string field in WeldB9AdditiveFields)
                {
                    if (originals.Any(s => s[i].HasValue(field)))
                    {
                        subtypes[i].SetValue(field, Number(WeldB9Sum(originals.Select(s => WeldB9Number(s[i], field)))), true);
                    }
                }
            }
            // Use the common live subtype as the new part's initial selection, without
            // removing upgrades or changing the resource definitions of any subtype.
            if (current.Length == 1)
            {
                ConfigNode[] selected = subtypes.Where(s => s.GetValue("name") == current[0]).ToArray();
                if (selected.Length != 1)
                {
                    throw new InvalidOperationException("Selected B9 subtype is absent or ambiguous in the chosen config source. Try After ModuleManager patches.");
                }

                double max = subtypes.Max(s => WeldB9Number(s, "defaultSubtypePriority"));
                if (!ReferenceEquals(subtypes.OrderByDescending(s => WeldB9Number(s, "defaultSubtypePriority")).First(), selected[0]))
                {
                    double priority = max + Math.Max(1d, Math.Abs(max) * 1e-6);
                    selected[0].SetValue("defaultSubtypePriority", Number(WeldB9Sum(new[] { priority })), true);
                }
            }
            return result;
        }
        // B9 forbids separate modules managing the same resource. Resolve both tank
        // definitions and inline RESOURCE overrides before accepting independent switches.
        private static HashSet<string> WeldB9Resources(ConfigNode module, ConfigNode[] tankTypes)
        {
            HashSet<string> resources = new HashSet<string>(StringComparer.Ordinal);
            foreach (ConfigNode subtype in WeldB9Subtypes(module))
            {
                string tank = subtype.GetValue("tankType") ?? "Structural";
                ConfigNode[] defs = tankTypes.Where(n => n.GetValue("name") == tank).ToArray();
                if (defs.Length != 1 && !(defs.Length == 0 && tank == "Structural"))
                {
                    throw new InvalidOperationException("Cannot verify independent B9PartSwitch modules: unknown or ambiguous tank type " + tank + ". Use After ModuleManager patches or static welding.");
                }

                IEnumerable<ConfigNode> nodes = subtype.nodes.Cast<ConfigNode>();
                if (defs.Length == 1)
                {
                    nodes = nodes.Concat(defs[0].nodes.Cast<ConfigNode>());
                }

                foreach (ConfigNode resource in nodes.Where(n => n.name == "RESOURCE" || n.name.StartsWith("RESOURCE:", StringComparison.Ordinal)))
                {
                    string name = resource.GetValue("name");
                    if (!string.IsNullOrEmpty(name))
                    {
                        resources.Add(name);
                    }
                }
            }
            return resources;
        }
        private static void PlanWeldB9Modules(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            List<List<WeldEngineModuleGroup>> groups = new List<List<WeldEngineModuleGroup>>();
            Dictionary<string, List<WeldEngineModuleGroup>> compatible = new Dictionary<string, List<WeldEngineModuleGroup>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(IsWeldB9))
                {
                    if (!RetainWeldConfigModule(source, module))
                    {
                        continue;
                    }

                    string parent = module.GetValue("parentID");
                    if (!string.IsNullOrEmpty(parent) && WeldConfigModules(source.Config).Count(m =>
                        IsWeldB9(m) && m.GetValue("moduleID") == parent && RetainWeldConfigModule(source, m)) != 1)
                    {
                        throw new InvalidOperationException("Cannot weld B9PartSwitch: missing or ambiguous retained parent " + parent);
                    }

                    List<WeldEngineModuleGroup> group;
                    // Linked switches and global part-property modifiers cannot be safely
                    // consolidated merely by adding volume. Keep them independent.
                    bool independent = WeldB9Linked(source, module) || WeldB9Subtypes(module).Any(s => WeldB9PartFields.Any(f => s.HasValue(f)));
                    string key = WeldB9Signature(module);
                    if (independent || !compatible.TryGetValue(key, out group))
                    {
                        group = new List<WeldEngineModuleGroup>();
                        groups.Add(group);
                        if (!independent)
                        {
                            compatible.Add(key, group);
                        }
                    }
                    group.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                }
            }

            List<ConfigNode> definitions = new List<ConfigNode>();
            foreach (var group in groups)
            {
                var first = group[0];
                ConfigNode definition = group.Count > 1 ? MergeWeldB9Definition(group) : Copy(first.Module);
                if (group.Count > 1)
                {
                    first.Source.GeneralModuleCopies.Add(first.Module, group.Count);
                    foreach (var duplicate in group.Skip(1))
                    {
                        duplicate.Source.MergedModules.Add(duplicate.Module);
                        duplicate.Source.MergeProviders.Add(duplicate.Module, first);
                        duplicate.Source.MergedB9Modules.Add(duplicate.Module);
                    }
                }
                first.Source.MergedDefinitions.Add(first.Module, definition);
                definitions.Add(definition);
            }
            if (definitions.Count < 2)
            {
                if (definitions.Any(d => !string.IsNullOrEmpty(d.GetValue("parentID"))))
                {
                    throw new InvalidOperationException("Missing parent B9PartSwitch module in weld.");
                }

                return;
            }
            var tankTypes = GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE");
            HashSet<string> managed = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> globalFields = new HashSet<string>(StringComparer.Ordinal);
            foreach (ConfigNode definition in definitions)
            {
                foreach (string resource in WeldB9Resources(definition, tankTypes))
                {
                    if (!managed.Add(resource))
                    {
                        throw new InvalidOperationException("Cannot merge incompatible B9PartSwitch definitions that manage " + resource + ". Use matching tank setups or static welding.");
                    }
                }

                foreach (string field in WeldB9PartFields.Where(f => WeldB9Subtypes(definition).Any(s => s.HasValue(f))))
                {
                    if (!globalFields.Add(field))
                    {
                        throw new InvalidOperationException("Multiple B9PartSwitch modules manage " + field + ". Use static welding.");
                    }
                }
            }
            // Reserve all explicit IDs; rename collisions only where no parent/child
            // references can be broken. Distinct resource sets may remain independent.
            HashSet<string> reserved = new HashSet<string>(definitions.Select(d => d.GetValue("moduleID") ?? ""), StringComparer.Ordinal);
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> parents = new HashSet<string>(definitions.Select(d => d.GetValue("parentID")).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            int ordinal = 0;
            foreach (ConfigNode definition in definitions)
            {
                string id = definition.GetValue("moduleID") ?? "";
                if (!string.IsNullOrEmpty(id) && used.Add(id))
                {
                    continue;
                }

                if (parents.Contains(id))
                {
                    throw new InvalidOperationException("Ambiguous linked B9PartSwitch moduleID: " + id);
                }

                string unique;
                do
                {
                    unique = "weldedB9_" + (++ordinal).ToString(CultureInfo.InvariantCulture);
                } while (!reserved.Add(unique));
                used.Add(unique);
                definition.SetValue("moduleID", unique, true);
            }
            foreach (string parent in parents)
            {
                if (!used.Contains(parent))
                {
                    throw new InvalidOperationException("Missing parent B9PartSwitch module: " + parent);
                }
            }
        }

        // Fuel is a live engine property, not a property of the selected tank subtype.
        // Preserve the effective propellant definitions even when using the disk config.
        private static bool IsWeldPropellantNode(ConfigNode node)
        {
            return node.name == "PROPELLANT" || node.name.StartsWith("PROPELLANT:", StringComparison.Ordinal);
        }
        private static void PreserveWeldEnginePropellants(WeldSource source, bool removeFunctionality, bool log)
        {
            if (removeFunctionality || HasWeldVisualOnlyPart(source.Part))
            {
                return;
            }

            var configured = WeldConfigModules(source.Config).Where(IsWeldEngine).ToArray();
            if (configured.Length == 0)
            {
                return;
            }

            var loaded = ActiveWeldModules(source.Part, source.Part.partInfo.partConfig, source.InstanceIgnores).Where(IsWeldEngine).ToArray();
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleEngines>().ToArray();
            if (configured.Length != loaded.Length || loaded.Length != live.Length)
            {
                throw new InvalidOperationException("Cannot match engine propellant definitions on " + source.Part.partInfo.title + ". Try After ModuleManager patches.");
            }
            // The planner has already cloned engine configs before recording module slots.
            for (int i = 0; i < configured.Length; ++i)
            {
                var target = configured[i];
                var effective = loaded[i];
                if (target.GetValue("name") != effective.GetValue("name") || effective.GetValue("name") != live[i].moduleName ||
                    (target.GetValue("engineID") ?? "") != (effective.GetValue("engineID") ?? ""))
                {
                    throw new InvalidOperationException("Cannot match engine mode on " + source.Part.partInfo.title + ". Try After ModuleManager patches.");
                }

                var definitions = effective.nodes.Cast<ConfigNode>().Where(IsWeldPropellantNode).ToArray();
                if (live[i].propellants == null || live[i].propellants.Count == 0)
                {
                    throw new InvalidOperationException("No live engine propellants on " + source.Part.partInfo.title);
                }

                List<ConfigNode> replacement = new List<ConfigNode>();
                foreach (var propellant in live[i].propellants)
                {
                    var matches = definitions.Where(n => n.GetValue("name") == propellant.name).ToArray();
                    if (matches.Length != 1)
                    {
                        throw new InvalidOperationException("Cannot preserve live engine propellant '" + propellant.name + "' on " + source.Part.partInfo.title + ": missing or ambiguous loaded definition.");
                    }

                    var node = Copy(matches[0]);
                    node.name = "PROPELLANT";
                    node.SetValue("ratio", propellant.ratio.ToString("R", CultureInfo.InvariantCulture), true);
                    replacement.Add(node);
                }
                foreach (var node in target.nodes.Cast<ConfigNode>().Where(IsWeldPropellantNode).ToArray())
                {
                    target.RemoveNode(node);
                }

                foreach (var node in replacement)
                {
                    target.AddNode(node);
                }

                if (log)
                {
                    Log.Info("[weld-engine-fuel] " + source.Part.partInfo.name + "; engine=" + i + "; propellants=" +
                    string.Join(", ", replacement.Select(n => n.GetValue("name") + ":" + n.GetValue("ratio")).ToArray()));
                }
            }
        }

        private static bool IsWeldRateResource(ConfigNode node, bool includeConditional)
        {
            return node.name == "RESOURCE" || (includeConditional &&
                node.name.StartsWith("RESOURCE:", StringComparison.Ordinal));
        }
        private static void MergeWeldResourceRates(ConfigNode result, IList<ConfigNode> modules,
            bool includeConditional = false)
        {
            // Keep separately conditioned output nodes separate, just like MODULE headers.
            var groups = modules.SelectMany(m => m.nodes.Cast<ConfigNode>()
                .Where(r => IsWeldRateResource(r, includeConditional)))
                .GroupBy(r => new { Header = r.name, Resource = r.GetValue("name") ?? "" }).ToArray();
            foreach (string header in result.nodes.Cast<ConfigNode>()
                .Where(r => IsWeldRateResource(r, includeConditional))
                .Select(r => r.name).Distinct(StringComparer.Ordinal).ToArray())
            {
                result.RemoveNodes(header);
            }

            foreach (var group in groups)
            {
                ConfigNode resource = Copy(group.First());
                if (group.Any(r => r.HasValue("rate")))
                {
                    resource.SetValue("rate", Number(group.Sum(r => ConfigNumber(r, "rate", 0))), true);
                }

                result.AddNode(resource);
            }
        }

        internal static IEnumerable<ModuleInventoryPart> WeldInventories(IEnumerable<Part> parts, WeldInstanceIgnores ignoredInstances = null)
        {
            return parts.Where(p => p != null && !HasWeldVisualOnlyPart(p) && !HasWeldCompound(p)).SelectMany(p => WeldInstanceLiveModules(p, ignoredInstances))
                .OfType<ModuleInventoryPart>().Where(m => m.moduleName == "ModuleInventoryPart" && !PartSculptorWhiteBlacklist.IgnoreModule(m.moduleName));
        }
        internal static ConfigNode CreateWeldInventory(IEnumerable<Part> parts, bool sum, WeldInstanceIgnores ignoredInstances = null,
            Action<ModuleInventoryPart> retain = null)
        {
            var inventories = WeldInventories(parts, ignoredInstances).ToArray();
            if (inventories.Length == 0)
            {
                return null;
            }
            // Use live capacities (including scaling and MM changes), never saved cargo state.
            // KSP's stock CFG and field use the capitalized InventorySlots name.
            var largest = inventories.OrderByDescending(m => !m.HasPackedVolumeLimit)
                .ThenByDescending(m => m.packedVolumeLimit).First();
            long slots = sum ? inventories.Sum(m => (long)m.InventorySlots) : largest.InventorySlots;
            double volume = sum ? (inventories.Any(m => !m.HasPackedVolumeLimit) ?
                inventories.First(m => !m.HasPackedVolumeLimit).packedVolumeLimit :
                inventories.Sum(m => (double)m.packedVolumeLimit)) : largest.packedVolumeLimit;
            if (slots < 0 || slots > int.MaxValue || double.IsNaN(volume) || Math.Abs(volume) > float.MaxValue)
            {
                throw new InvalidOperationException("Welded inventory capacity is outside the supported range.");
            }

            if (retain != null)
            {
                retain(largest);
            }

            ConfigNode inventory = new ConfigNode("MODULE");
            inventory.AddValue("name", "ModuleInventoryPart");
            inventory.AddValue("InventorySlots", slots.ToString(CultureInfo.InvariantCulture));
            inventory.AddValue("packedVolumeLimit", Number(volume));
            // Keep the largest inventory's other limits rather than silently increasing mass capacity.
            inventory.AddValue("massLimit", Number(largest.massLimit));
            // EVA inventory interaction distance is governed by GameSettings.EVA_INVENTORY_RANGE.
            return inventory;
        }
        internal static string RestoreWeldInventory(string text, ConfigNode inventory)
        {
            if (inventory == null)
            {
                return text;
            }

            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            RemoveWeldManagedModules(cfg);
            cfg.AddNode(Copy(inventory));
            StringBuilder result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }

        // Format the accepted saved blocks once, rather than rebuilding a weld every IMGUI frame.
        internal static string FormatSavedWeldFuelConfig(string fuelBlocks, string name)
        {
            ConfigNode cfg = new ConfigNode("PART");
            var tanks = FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, fuelBlocks, name);
            StringBuilder text = new StringBuilder();
            foreach (ConfigNode node in cfg.nodes)
            {
                WriteConfigNode(text, node, 0);
            }

            foreach (ConfigNode tank in tanks)
            {
                WriteConfigNode(text, tank, 0);
            }

            return text.Length == 0 ? "No fuel resources or switcher modules in the saved configuration." : text.ToString();
        }
        private static ConfigNode[] ApplyWeldFuelBlocks(ConfigNode cfg, string fuelBlocks, string name, bool removeFunctionality, bool subassemblyOnly, WeldPlan plan = null, double? dryCost = null)
        {
            if (string.IsNullOrEmpty(fuelBlocks))
            {
                return new ConfigNode[0];
            }

            if (removeFunctionality)
            {
                throw new InvalidOperationException("Saved fuel configuration requires a functional weld.");
            }

            ConfigNode root = ConfigNode.Parse(fuelBlocks);
            var metadata = (root?.GetNode("FSC_MANAGED")) ?? throw new InvalidOperationException("Missing saved welded fuel configuration metadata.");

            var setups = FuelSwitchConfigurator.EditorWindow.ReadWeldSetups(metadata, WeldConfigModules(root).Any());
            if (plan != null)
            {
                foreach (string nameInTank in metadata.GetValues("resource"))
                {
                    WeldResourcePlan replaced;
                    if (plan.SourceResources.TryGetValue(nameInTank, out replaced))
                    {
                        foreach (var owner in replaced.Contributors)
                        {
                            if (!plan.FuelContributors.Contains(owner))
                            {
                                plan.FuelContributors.Add(owner);
                            }
                        }
                    }
                }
                plan.FuelSetups.AddRange(setups);
                foreach (var resource in setups.SelectMany(s => s.Resources))
                {
                    LinkWeldContributors(plan, resource);
                }
            }
            // Replacing an existing switcher can shift stock module indices. Refuse the
            // replacement rather than break cargo bay or thrust-provider dependencies.
            if (!string.IsNullOrEmpty(metadata.GetValue("module")) && WeldConfigModules(cfg).Any(m => m.HasValue("DeployModuleIndex") || m.HasValue("thrustProviderModuleIndex")))
            {
                throw new InvalidOperationException("Cannot replace a fuel switcher in a weld with index-bound cargo bays or thrust providers.");
            }

            var tanks = FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, fuelBlocks, name);
            // Reprice the actual initial loadout, not the replaced live tanks.
            if (dryCost.HasValue)
            {
                var loadout = ReadWeldResources(cfg);
                AddInitialWeldFuel(cfg, setups, loadout);
                double mass, cost;
                WeldResourceTotals(loadout, out mass, out cost);
                cfg.SetValue("cost", Number(Math.Max(0, dryCost.Value + cost)), true);
            }
            return subassemblyOnly && tanks.Length != 0
                ? throw new InvalidOperationException("New B9 tank definitions require a restart. Export as a regular catalog part instead of a subassembly-only weld.")
                : tanks;
        }

        private static void ValidateWeldResource(string name, double amount, double capacity)
        {
            if (string.IsNullOrWhiteSpace(name) || double.IsNaN(amount) || double.IsNaN(capacity) ||
                double.IsInfinity(amount) || double.IsInfinity(capacity) || amount < 0 || capacity < 0 ||
                amount > capacity + Math.Max(1e-9, capacity * 1e-10))
            {
                throw new InvalidOperationException("Invalid welded amount or capacity for " + name);
            }
        }

        internal static List<WeldResourcePlan> ReadWeldResources(ConfigNode cfg)
        {
            List<WeldResourcePlan> result = new List<WeldResourcePlan>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ConfigNode node in cfg.nodes)
            {
                if (node.name != "RESOURCE" && !node.name.StartsWith("RESOURCE:", StringComparison.Ordinal))
                {
                    continue;
                }

                string name = node.GetValue("name");
                double capacity = ConfigNumber(node, "maxAmount", double.NaN);
                double amount = node.HasValue("amount") ? ConfigNumber(node, "amount", double.NaN) : capacity;
                ValidateWeldResource(name, amount, capacity);
                if (!seen.Add(name))
                {
                    throw new InvalidOperationException("Duplicate welded resource: " + name);
                }

                result.Add(new WeldResourcePlan { ResourceName = name, Amount = amount, MaxAmount = capacity });
            }
            return result;
        }

        private static void LinkWeldContributors(WeldPlan plan, WeldResourcePlan resource)
        {
            WeldResourcePlan original;
            if (plan.SourceResources.TryGetValue(resource.ResourceName, out original))
            {
                resource.Contributors.AddRange(original.Contributors);
            }
            else if (plan.FuelSetups.Any(s => s.Resources.Any(r => r.ResourceName == resource.ResourceName)))
            {
                resource.Contributors.AddRange(plan.FuelContributors);
            }
        }

        internal static void ResolveWeldResources(WeldPlan plan, ConfigNode cfg)
        {
            var resources = ReadWeldResources(cfg);
            HashSet<string> managed = new HashSet<string>(plan.FuelSetups.SelectMany(s => s.Resources)
                .Where(r => r.ManagedByFuelSwitcher).Select(r => r.ResourceName), StringComparer.Ordinal);
            // Imported switchers can survive without a new configurator setup.
            ConfigNode[] tanks = null;
            foreach (var module in WeldConfigModules(cfg))
            {
                string type = module.GetValue("name");
                if (type == "FSfuelSwitch" || type == "InterstellarFuelSwitch")
                {
                    foreach (string list in module.GetValues("resourceNames"))
                    {
                        managed.UnionWith(list.Split(',', ';').Select(n => n.Trim()));
                    }
                }

                if (type != "ModuleB9PartSwitch")
                {
                    continue;
                }

                foreach (var subtype in WeldB9Subtypes(module))
                {
                    string tank = subtype.GetValue("tankType");
                    var nodes = subtype.GetNodes("RESOURCE").AsEnumerable();
                    if (!string.IsNullOrEmpty(tank) && tank != "Structural")
                    {
                        if (tanks == null)
                        {
                            tanks = GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE");
                        }

                        nodes = nodes.Concat(tanks.Where(t => t.GetValue("name") == tank).SelectMany(t => t.GetNodes("RESOURCE")));
                    }
                    managed.UnionWith(nodes.Select(r => r.GetValue("name")));
                }
            }
            foreach (var resource in resources)
            {
                LinkWeldContributors(plan, resource);
                resource.ManagedByFuelSwitcher = managed.Contains(resource.ResourceName);
            }
            AddInitialWeldFuel(cfg, plan.FuelSetups, resources);
            plan.Resources.Clear();
            plan.Resources.AddRange(resources.OrderBy(r => r.ResourceName, StringComparer.Ordinal));
        }

        private static void AddInitialWeldFuel(ConfigNode cfg, List<WeldFuelSetup> setups, List<WeldResourcePlan> resources)
        {
            // A switch-only config has no stock RESOURCE nodes. The first setup
            // is the initial loadout. Never sum mutually exclusive alternatives.
            if (setups.Count != 0 && WeldConfigModules(cfg).Any(m =>
                m.GetValue("name") == "ModuleB9PartSwitch" || m.GetValue("name") == "FSfuelSwitch" ||
                m.GetValue("name") == "InterstellarFuelSwitch"))
            {
                foreach (var fuel in setups[0].Resources)
                {
                    if (fuel.ManagedByFuelSwitcher && !resources.Any(r => r.ResourceName == fuel.ResourceName))
                    {
                        resources.Add(fuel);
                    }
                }
            }
        }

        internal static void WeldResourceTotals(IEnumerable<WeldResourcePlan> resources, out double mass, out double cost)
        {
            mass = cost = 0;
            foreach (var resource in resources)
            {
                var definition = PartResourceLibrary.Instance.GetDefinition(resource.ResourceName) ?? throw new InvalidOperationException("Unknown welded resource " + resource.ResourceName);

                mass += resource.Amount * definition.density;
                cost += resource.Amount * definition.unitCost;
            }
            Number(mass);
            Number(cost);
        }

        internal static void PlanWeldResources(WeldSession session, WeldPlan plan)
        {
            SortedDictionary<string, WeldedResource> totals = new SortedDictionary<string, WeldedResource>(StringComparer.Ordinal);
            foreach (var owner in plan.Parts.Where(p => p.Included).OrderByDescending(p => p.IsReferencePart))
            {
                CollectWeldResources(owner.Part, owner.Source?.Config, totals);
            }

            ConfigNode cfg = new ConfigNode("PART");
            double cost = 0;
            WriteWeldResources(cfg, totals, ref cost);
            plan.SourceResourceCost = cost;
            plan.ResourceNodes.AddRange(cfg.GetNodes("RESOURCE").Select(node => Copy(node)));
            foreach (var resource in ReadWeldResources(cfg))
            {
                foreach (var part in totals[resource.ResourceName].Contributors)
                {
                    resource.Contributors.Add(plan.PartLookup[part]);
                }

                plan.SourceResources.Add(resource.ResourceName, resource);
            }
            foreach (var module in plan.Modules.Where(m => m.ProducesModule && m.OutputConfig != null))
            {
                cfg.AddNode(Copy(module.OutputConfig));
            }

            ApplyWeldFuelBlocks(cfg, session.FuelSwitchConfig, plan.PartName, session.RemoveFunctionality,
                session.SaveAsSubassembly, plan);
            ResolveWeldResources(plan, cfg);
        }

        private static void CollectWeldResources(Part p, ConfigNode original, SortedDictionary<string, WeldedResource> resources)
        {
            if (p.Resources == null)
            {
                return;
            }

            foreach (PartResource r in p.Resources)
            {
                if (r == null || r.info == null)
                {
                    continue;
                }

                ValidateWeldResource(r.resourceName, r.amount, r.maxAmount);
                WeldedResource welded;
                if (!resources.TryGetValue(r.resourceName, out welded))
                {
                    resources.Add(r.resourceName, welded = new WeldedResource());
                }

                if (original != null && welded.Template == null)
                {
                    foreach (ConfigNode resourceConfig in original.GetNodes("RESOURCE"))
                    {
                        if (resourceConfig.GetValue("name") == r.resourceName)
                        {
                            welded.Template = Copy(resourceConfig);
                            break;
                        }
                    }
                }

                if (!welded.Contributors.Contains(p))
                {
                    welded.Contributors.Add(p);
                }

                welded.Amount += r.amount;
                welded.Capacity += r.maxAmount;
                welded.Cost += r.amount * r.info.unitCost;
                welded.Flow &= r.flowState;
            }
        }

        private static void WriteWeldResources(ConfigNode cfg, SortedDictionary<string, WeldedResource> resources, ref double cost)
        {
            foreach (var item in resources)
            {
                var r = item.Value;
                ConfigNode resource = r.Template ?? new ConfigNode("RESOURCE");
                resource.SetValue("name", item.Key, true);
                resource.SetValue("amount", Number(r.Amount), true);
                resource.SetValue("maxAmount", Number(r.Capacity), true);
                resource.SetValue("flowState", r.Flow.ToString(), true);
                cfg.AddNode(resource);
                cost += r.Cost;
            }
        }
    }
}
