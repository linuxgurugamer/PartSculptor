// Source snapshots, effective selection and resolved welding decisions.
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
    internal static partial class MorphedPartExportWindow
    {
        static HashSet<Part> EffectiveWeldSelection()
        {
            if (includeWeldCompounds != false && includeWeldSeparators != false) return new HashSet<Part>(weldSelection);
            var allowed = new HashSet<Part>(weldSelection.Where(p =>
                (includeWeldCompounds != false || !MorphedPartExporter.HasWeldCompound(p)) &&
                (includeWeldSeparators != false || !MorphedPartExporter.HasWeldSeparator(p))));
            return MorphedPartExporter.ConnectedWeldParts(weldAnchor, allowed, true);
        }
        static List<Part> SelectedWeldParts()
        {
            var selected = new List<Part>();
            // Anchor first for a stable coordinate system and node IDs.
            if (weldAnchor != null) selected.Add(weldAnchor);
            foreach (Part candidate in weldCandidates)
                if (candidate != weldAnchor && weldSelection.Contains(candidate)) selected.Add(candidate);
            if (selected.Count != weldSelection.Count)
                throw new InvalidOperationException("Selection changed. Reopen Weld parts.");
            if (selected.Any(MorphedPartExporter.HasWeldCompound) && !includeWeldCompounds.HasValue)
                throw new InvalidOperationException("Choose whether to include compound parts for show or remove them.");
            var effective = EffectiveWeldSelection();
            selected.RemoveAll(p => !effective.Contains(p));
            if (selected.Count < 2 || selected[0] != weldAnchor)
                throw new InvalidOperationException("Select at least two connected parts after exclusions; use a reference part that will be retained.");
            return selected;
        }

        static void ReadSettingsSources(HashSet<Part> parts)
        {
            interiors.Clear();
            solarRows.Clear();
            specialRows.Clear();
            crewTotal = solarWarnings = 0;
            double generation = 0;
            int unknownRates = 0;
            foreach (Part p in weldPhysicalParts.Where(p => p != null).OrderBy(p => p == weldAnchor ? 0 : 1))
            {
                string title = p.partInfo == null ? p.name : p.partInfo.title;
                bool included = parts.Contains(p);
                bool special = MorphedPartExporter.HasWeldSeparator(p) || MorphedPartExporter.HasWeldCompound(p);
                if (weldSelection.Contains(p) && (special || MorphedPartExporter.HasWeldWheel(p) || !included))
                {
                    string kind = MorphedPartExporter.HasWeldCompound(p) ? "Strut or fuel line" :
                        MorphedPartExporter.HasWeldSeparator(p) ? "Plate or separator" :
                        MorphedPartExporter.HasWeldWheel(p) ? "Wheel or gear" : "Disconnected branch";
                    specialRows.Add(kind + " — " + title + (included ? WeldInclusionLabel(p) : " — excluded"));
                }
                ConfigNode cfg = included ? MorphedPartExporter.SettingsSource(p, weldUseOriginalConfig) : null;
                if (included && !MorphedPartExporter.HasWeldSeparator(p))
                {
                    crewTotal += p.CrewCapacity;

                    if (cfg != null)
                        foreach (var node in cfg.GetNodes("INTERNAL")) interiors.Add(new KeyValuePair<Part, ConfigNode>(p, node));
                }
                if (p.Modules == null) continue;
                int ordinal = 0;
                foreach (var panel in p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>())
                {
                    int index = ordinal++;
                    bool ignored = weldIgnoredModules.Contains(panel.moduleName) || weldIgnoredInstances.Contains(p, panel.moduleName, index);
                    string kind = panel.isTracking ? "Tracking" : MorphedPartExporter.HasAnimatedWeldSolar(p) ? "Deployable" : "Fixed";
                    string issue = !included ? WeldOmissionReason(p, weldEligible) : ignored || removeWeldFunctionality ? "Generation removed" :
                        freezeWeldSolar ? MorphedPartExporter.FrozenSolarError(p, WeldExclusions) : null;
                    if (issue == "Solar panel" && MorphedPartExporter.WeldExclusionReason(p, true) == null)
                        issue = "Enable static conversion and select the panel";
                    if (issue != null && issue != "Not selected") ++solarWarnings;
                    if (issue == null)
                    {
                        var definition = cfg == null ? null : cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == panel.moduleName).ElementAtOrDefault(index);
                        double rate;
                        if (definition != null && (definition.GetValue("resourceName") ?? "ElectricCharge") == "ElectricCharge" &&
                            double.TryParse(definition.GetValue("chargeRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out rate)) generation += rate;
                        else ++unknownRates;
                    }
                    solarRows.Add(title + " — " + kind + " — " + (issue ?? (freezeWeldSolar && kind != "Fixed" ? "Converted to fixed" : "Included")));
                }
            }
            if (solarRows.Count > 0) solarRows.Add("Estimated nominal output " + generation.ToString("0.###") + " EC/s before lighting and orientation losses." +
                (unknownRates == 0 ? "" : " Excludes " + unknownRates + " panel(s) without a known electric rate."));
            if (interiors.Count(pair => pair.Key == interiorSource) <= interiorIndex) { interiorSource = null; interiorIndex = 0; }
        }

        static void ReadWeldOutput(string text)
        {
            fuelSummary = weldFuelBlocks == null ? "No saved override" : "Saved setup needs review";
            fuelContents = weldFuelBlocks == null ? "Resolve the weld errors to view the generated configuration." : weldFuelDisplay;
            outputStats = "Final mass and cost unavailable until the weld validates.";
            geometryNotes = "";
            if (string.IsNullOrEmpty(text))
            {
                if (weldFuelBlocks != null && !removeWeldFunctionality)
                {
                    try
                    {
                        string current = WeldFuelBaseText();
                        if (current != weldFuelBasis)
                        {
                            ReadWeldOutputBase(current, false);
                            fuelSummary = "Saved setup out of date";
                            fuelContents = "Current generated setup\n" + fuelContents + "\nPrevious saved setup (inactive)\n" + weldFuelDisplay;
                        }
                    }
                    catch (Exception) { /* The module audit already reports the blocking export error. */ }
                }
                return;
            }
            ReadWeldOutputBase(text, savedConfig == null);
        }
        static void ReadWeldOutputBase(string text, bool useSnapshot)
        {
            try
            {
                ConfigNode root = ConfigNode.Parse(text);
                var cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (cfg == null) return;
                outputStats = "Dry mass " + cfg.GetValue("mass") + " t   •   Cost " + cfg.GetValue("cost") + "   •   Crew " + cfg.GetValue("CrewCapacity");
                geometryNotes = string.Join("\n", text.Split('\n').Where(line => line.Contains(" -> ") || line.Contains("RCS thruster group:"))
                    .Select(line => line.Trim().TrimStart('/').Trim()).ToArray());
                string details = FuelSwitchConfigurator.EditorWindow.DescribeWeldFuel(cfg, useSnapshot ? weldFuelSnapshot : null, out fuelSummary);
                fuelContents = weldFuelBlocks != null && useSnapshot ? details + "\n" + weldFuelDisplay : details;
            }
            catch (Exception ex) { fuelContents = "Cannot display current setup. " + ex.Message; }
        }
    }

    internal static partial class MorphedPartExporter
    {
        internal static ConfigNode SettingsSource(Part p, bool original)
        {
            if (p == null || p.partInfo == null) return null;
            if (!original) return p.partInfo.partConfig;
            try { return LoadOriginalConfig(p, new ExportPlan()); }
            catch (Exception) { return null; } // Preview reports the exact source error.
        }

        // Fresh welded PART, with optional retention of configured functionality.
        // The native model is mostly a static snapshot; supported generic transform clips are experimental.
        internal sealed class WeldSource
        {
            internal Part Part;
            internal Transform Model;
            internal FaceMorphSupport Morph;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal double Mass, DryCost;
            internal ConfigNode Config;
            // Keep the chosen source's original slots before ignored modules are removed.
            internal ConfigNode[] OriginalModuleSlots;
            internal WeldInstanceIgnores InstanceIgnores;
            internal readonly Dictionary<string, ConfigNode> InstanceModules = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
            internal readonly Dictionary<ConfigNode, string> DockingAnimationProviders = new Dictionary<ConfigNode, string>();
            internal readonly HashSet<ConfigNode> FixedAirlockCrewModules = new HashSet<ConfigNode>();
            internal string OriginalPath, OriginalText, OriginalReadError;
            internal bool UseOriginalConfig;
            internal bool CompoundVisualOnly;
            internal bool KeepIVAAndCrew, RemoveWheelModules;
            internal readonly HashSet<ConfigNode> RemovedWheelModules = new HashSet<ConfigNode>();
            // ConfigNodes may be shared by repeated source parts; track decisions per instance.
            internal readonly HashSet<ConfigNode> DuplicateEngineModules = new HashSet<ConfigNode>();
            internal readonly Dictionary<ConfigNode, int> EngineModuleCopies = new Dictionary<ConfigNode, int>();
            internal readonly Dictionary<ConfigNode, double> EngineHeatTotals = new Dictionary<ConfigNode, double>();
            internal readonly Dictionary<ConfigNode, WeldEngineModuleGroup> DuplicateEngineProviders = new Dictionary<ConfigNode, WeldEngineModuleGroup>();
            internal readonly Dictionary<ConfigNode, int> WeldEngineIndices = new Dictionary<ConfigNode, int>();
            internal readonly Dictionary<ConfigNode, int> ThrustProviderIndices = new Dictionary<ConfigNode, int>();
            internal readonly List<string> ThrustProviderWarnings = new List<string>();
            internal readonly HashSet<ConfigNode> MergedModules = new HashSet<ConfigNode>();
            // Merged B9 modules still contribute through the combined runtime switcher.
            internal readonly HashSet<ConfigNode> MergedB9Modules = new HashSet<ConfigNode>();
            internal readonly Dictionary<ConfigNode, ConfigNode> MergedDefinitions = new Dictionary<ConfigNode, ConfigNode>();
            internal readonly Dictionary<ConfigNode, int> GeneralModuleCopies = new Dictionary<ConfigNode, int>();
            internal readonly Dictionary<string, string> AttachmentNodeNames = new Dictionary<string, string>(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> TransformNames = new Dictionary<string, string>(StringComparer.Ordinal);
            // RCS modules are independent controllers, not additive engine copies.
            internal readonly Dictionary<ConfigNode, string> RcsThrusterNames = new Dictionary<ConfigNode, string>();
            internal readonly Dictionary<string, int> RcsThrusterCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            internal readonly Dictionary<ConfigNode, string> RcsOriginalTargets = new Dictionary<ConfigNode, string>();
            internal readonly Dictionary<ConfigNode, string> RcsRunningEffects = new Dictionary<ConfigNode, string>();
            internal readonly Dictionary<ConfigNode, Dictionary<string, string>> RcsEmitterNames = new Dictionary<ConfigNode, Dictionary<string, string>>();
            internal readonly HashSet<string> PrivateRcsGroups = new HashSet<string>(StringComparer.Ordinal);
            internal bool UsesSharedEffects;
            internal Dictionary<string, string> EffectTransformNames;
            internal readonly Dictionary<string, string> EffectNames = new Dictionary<string, string>(StringComparer.Ordinal);
            internal readonly List<WeldLegacyTransform> LegacyTransforms = new List<WeldLegacyTransform>();
            // Explicit opt-in for a lens whose original animation could not be exported.
            internal readonly HashSet<string> LightEmissionFallbackIds = new HashSet<string>(StringComparer.Ordinal);
            internal readonly List<WeldAnimationGroup> OwnedAnimationGroups = new List<WeldAnimationGroup>();
            internal readonly Dictionary<ConfigNode, WeldAnimationGroup> AnimationProviders = new Dictionary<ConfigNode, WeldAnimationGroup>();
            internal readonly Dictionary<ConfigNode, WeldAnimationGroup> CargoAnimationProviders = new Dictionary<ConfigNode, WeldAnimationGroup>();
            internal readonly HashSet<Collider> WeldCargoContainers = new HashSet<Collider>();
            internal readonly Dictionary<Transform, string> AnimationParents = new Dictionary<Transform, string>();
            internal readonly HashSet<Transform> AnimatedWeldTransforms = new HashSet<Transform>();
            internal readonly HashSet<Transform> DrillAnimatedWeldTransforms = new HashSet<Transform>();
            internal readonly HashSet<SkinnedMeshRenderer> PreservedWeldSkins = new HashSet<SkinnedMeshRenderer>();
            internal string EngineIdentity;
        }

        static List<WeldSource> PrepareWeld(Part anchor, List<Part> parts, bool syncColliders, bool removeFunctionality, bool useOriginalConfig, bool freezeSolar = false, bool keepIVAAndCrew = false, bool removeWheelModules = false, WeldInstanceIgnores ignoredInstances = null)
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null || EditorLogic.fetch.ship == null ||
                anchor == null || parts == null || parts.Count < 2 || parts[0] != anchor)
                throw new InvalidOperationException("Select at least two connected editor parts.");
            var selected = new HashSet<Part>(parts);
            if (selected.Count != parts.Count) throw new InvalidOperationException("Duplicate selected part.");
            foreach (Part p in parts)
            {
                if (p == null || !EditorLogic.fetch.ship.parts.Contains(p) || p.partInfo == null || p.partInfo.partConfig == null)
                    throw new InvalidOperationException("A selected part is no longer in the vessel or has no config. Reopen Weld parts.");
                string exclusion = WeldExclusionReason(p, freezeSolar);
                if (freezeSolar)
                {
                    string poseError = FrozenSolarError(p, ignoredInstances);
                    if (poseError != null) throw new InvalidOperationException(poseError);
                }
                if (exclusion != null)
                    throw new InvalidOperationException("Cannot weld " + p.partInfo.title + ": " + exclusion);
            }
            string controlSurfaceError = WeldControlSurfaceSelectionError(parts, ignoredInstances);
            if (controlSurfaceError != null) throw new InvalidOperationException(controlSurfaceError);
            string engineError = WeldEngineSelectionError(parts, ignoredInstances);
            if (engineError != null) throw new InvalidOperationException(engineError);
            var reached = ConnectedWeldParts(anchor, selected, true);
            if (reached.Count != parts.Count) throw new InvalidOperationException("Selected parts must form one connected assembly.");
            // Enforce the same rule for all callers, including config preview and direct export.
            if (ReStockInstalled || parts.Any(UsesReStockWeldModel)) useOriginalConfig = false;
            var result = new List<WeldSource>();
            // Read each distinct source once per preview/export operation.
            var originalPlans = new Dictionary<AvailablePart, ExportPlan>();
            var originalErrors = new Dictionary<AvailablePart, string>();
            Quaternion inverse = Quaternion.Inverse(anchor.transform.rotation);
            foreach (Part p in parts)
            {
                Transform model = p.transform.Find("model");
                if (model == null || !model.gameObject.activeInHierarchy || model.parent != p.transform)
                    throw new InvalidOperationException("Missing active model on " + p.name);
                // Source part roots normally have unit scale; model child transforms own the sculpt.
                // Reject non-rigid root frames rather than silently dropping scale/shear.
                if ((p.transform.lossyScale - Vector3.one).sqrMagnitude > 1e-8f)
                    throw new InvalidOperationException("Non-unit part root scale is not supported: " + p.name);
                var sculptor = p.FindModuleImplementing<ModulePartSculptor>();
                var source = new WeldSource { Part = p, Model = model,
                    Morph = sculptor != null ? sculptor.GetWeldMorph(model, syncColliders) : null,
                    Position = inverse * (p.transform.position - anchor.transform.position),
                    Rotation = inverse * p.transform.rotation };
                source.UseOriginalConfig = useOriginalConfig;
                source.KeepIVAAndCrew = keepIVAAndCrew;
                source.RemoveWheelModules = removeWheelModules;
                source.InstanceIgnores = ignoredInstances;
                ExportPlan originalPlan;
                string originalError;
                if (!originalPlans.TryGetValue(p.partInfo, out originalPlan) && !originalErrors.TryGetValue(p.partInfo, out originalError))
                {
                    originalPlan = new ExportPlan();
                    try
                    {
                        // Read comments even if the literal PART is absent (patch-created parts).
                        if (useOriginalConfig) originalPlan.Source = LoadOriginalConfig(p, originalPlan);
                        else
                        {
                            originalPlan.OriginalConfigPath = p.GetPartFilePath();
                            originalPlan.OriginalFileText = File.ReadAllText(originalPlan.OriginalConfigPath);
                        }
                        originalPlans.Add(p.partInfo, originalPlan);
                    }
                    catch (Exception ex) { originalErrors.Add(p.partInfo, ex.Message); originalPlan = null; }
                }
                if (originalPlan != null)
                {
                    source.OriginalPath = p.GetPartGameDataFilePath();
                    source.OriginalText = originalPlan.OriginalFileText;
                }
                else
                {
                    source.OriginalReadError = originalErrors[p.partInfo];
                    if (useOriginalConfig) throw new InvalidOperationException("Cannot use original config for " + p.partInfo.name + ": " + source.OriginalReadError);
                }
                // Select the authoritative node exactly once. No loaded-config fallback in raw mode.
                source.Config = useOriginalConfig ? originalPlan.Source : p.partInfo.partConfig;
                if (source.Config == null || (useOriginalConfig && ReferenceEquals(source.Config, p.partInfo.partConfig)))
                    throw new InvalidOperationException("Could not obtain the requested config source for " + p.partInfo.name);
                // Work on a copy; never remove modules from the loaded or original part config.
                if (HasWeldSeparator(p))
                {
                    source.Config = Copy(source.Config);
                    foreach (ConfigNode module in WeldConfigModules(source.Config).ToArray())
                        if (!IsWeldJettison(module)) source.Config.RemoveNode(module);
                    foreach (ConfigNode effects in source.Config.GetNodes("EFFECTS")) source.Config.RemoveNode(effects);
                }

                if (freezeSolar && HasAnimatedWeldSolar(p) && WeldInstanceLiveModules(p, ignoredInstances).OfType<ModuleDeployableSolarPanel>().Any())
                {
                    source.Config = Copy(source.Config);
                    var solarConfigs = ActiveWeldModules(p, source.Config, ignoredInstances).Where(m => m.GetValue("name") == "ModuleDeployableSolarPanel").ToArray();
                    var solarLive = WeldInstanceLiveModules(p, ignoredInstances).OfType<ModuleDeployableSolarPanel>().ToArray();
                    if (solarConfigs.Length != solarLive.Length)
                        throw new InvalidOperationException("Cannot match solar panel configuration on " + p.partInfo.title);
                    for (int i = 0; i < solarConfigs.Length; ++i)
                        if (CanFreezeWeldSolar(solarLive[i]))
                        {
                            solarConfigs[i].SetValue("isTracking", "false", true);
                            solarConfigs[i].SetValue("animationName", "", true);
                        }
                }
                if (!removeFunctionality && WeldConfigModules(source.Config).Any(IsWeldEngine))
                    source.Config = Copy(source.Config);
                source.OriginalModuleSlots = WeldConfigModules(source.Config).ToArray();
                if (WeldConfigModules(source.Config).Any(IsIgnoredWeldModule))
                {
                    source.Config = Copy(source.Config);
                    RemoveIgnoredWeldModules(source.Config);
                }
                source.CompoundVisualOnly = HasWeldCompound(p);
                if (!source.CompoundVisualOnly && ActiveWeldModules(p, source.Config, ignoredInstances).Any(m => m.GetValues("name").Any(IsWeldCompoundModule)))
                    throw new InvalidOperationException("Original config contains a compound controller not present in the loaded part. Use the loaded config or exclude this part.");
                if (source.CompoundVisualOnly)
                {
                    if (syncColliders)
                        Log.Info("[weld-compound] " + p.partInfo.name + ": included for show; controllers and colliders omitted.");
                    // No functional controllers (including patched replacements)
                    // or effects may leak out of a visual-only compound source.
                    source.Config = Copy(source.Config);
                    foreach (ConfigNode module in WeldConfigModules(source.Config).ToArray()) source.Config.RemoveNode(module);
                    foreach (ConfigNode effects in source.Config.GetNodes("EFFECTS")) source.Config.RemoveNode(effects);
                    source.OriginalModuleSlots = new ConfigNode[0];
                }
                if (removeWheelModules)
                    foreach (ConfigNode module in WeldConfigModules(source.Config))
                        if (IsWeldWheelDefinition(p, module)) source.RemovedWheelModules.Add(module);
                if (syncColliders)
                    Log.Info("[weld-config] " + p.partInfo.name + " basis=" +
                        (useOriginalConfig ? "original disk file " + source.OriginalPath : "loaded after ModuleManager") +
                        "; configured modules=" + string.Join(", ", WeldConfigModules(source.Config).Select(m => m.GetValue("name") ?? "(unnamed)").ToArray()));
                result.Add(source);
            }
            foreach (WeldSource source in result)
            {
                ApplySourceInstanceIgnores(source, removeFunctionality);
                if (!HasWeldSeparator(source.Part)) ValidateWeldDecoupleConfig(source.Config);
            }
            if (!removeFunctionality && !removeWheelModules && result.Any(source => HasWeldWheel(source.Part, ignoredInstances) ||
                HasWeldWheelConfig(source.Config)))
                throw new InvalidOperationException(WeldWheelError);
            if (!removeFunctionality && result.Any(source => HasWeldParachute(source.Part, ignoredInstances) ||
                WeldConfigModules(source.Config).Any(m => m.GetValues("name").Any(IsWeldParachuteModule))))
                throw new InvalidOperationException(WeldParachuteError);
            if (!removeFunctionality && result.Any(source => HasWeldDeployable(source.Part, freezeSolar, ignoredInstances) ||
                WeldConfigModules(source.Config).Any(IsUnsupportedWeldDeployable)))
                throw new InvalidOperationException(WeldDeployableError);
            // Also check the actual chosen config basis, including raw conditional MODULE nodes.
            if (result.Sum(source => CountWeldControlSurfaceConfig(source.Config)) > 1)
                throw new InvalidOperationException(WeldControlSurfaceError);
            foreach (WeldSource source in result) PreserveWeldEnginePropellants(source, removeFunctionality, syncColliders);
            ValidateWeldEngineConfigs(result);
            ValidateWeldThrustTransforms(result, removeFunctionality);
            PlanWeldAttachmentNodes(result);
            PlanWeldEngineTransforms(result, removeFunctionality);
            PlanWeldSolarPanels(result, removeFunctionality, freezeSolar);
            PlanWeldControlSurfaces(result, removeFunctionality);
            PlanWeldAnimationPathNames(result, removeFunctionality);
            PlanWeldKerbalSeats(result, removeFunctionality);
            PlanWeldRcsTransforms(result, removeFunctionality);
            PlanWeldAnimations(result, removeFunctionality);
            PlanWeldSkinnedMeshes(result, removeFunctionality);
            ValidateWeldRcsTransforms(result);
            PlanWeldEffects(result, removeFunctionality);
            PlanDuplicateEngineModules(result, removeFunctionality);
            PlanWeldThrustProviderIndices(result, removeFunctionality);
            PlanGeneralWeldModules(result, removeFunctionality);
            PlanWeldB9Modules(result, removeFunctionality);
            PlanWeldCargoBays(result, removeFunctionality);
            PlanWeldDockingAnimations(result, removeFunctionality);
            // General module consolidation changes the absolute engine slots.
            PlanWeldThrustProviderIndices(result, removeFunctionality);
            foreach (WeldSource source in result)
            {
                Part p = source.Part;
                Part prefab = p.partInfo.partPrefab;
                float baseMass = prefab != null ? prefab.mass : p.mass;
                double baseCost = p.partInfo.cost;
                if (prefab != null)
                    foreach (PartResource r in prefab.Resources)
                        if (r != null && r.info != null) baseCost -= r.amount * r.info.unitCost;
                source.Mass = baseMass; source.DryCost = baseCost;
                var situation = default(ModifierStagingSituation);
                // Bake modifiers only if their module will not exist in the exported config.
                var omitted = new HashSet<ConfigNode>(source.DuplicateEngineModules);
                omitted.UnionWith(source.MergedModules);
                omitted.UnionWith(source.RemovedWheelModules);
                // Do not bake the removed B9 switcher's live mass/cost: its share is
                // already represented by the summed volume and subtype modifiers.
                omitted.ExceptWith(source.MergedB9Modules);
                var retained = RetainedWeldModules(p, removeFunctionality, source.Config, omitted, source.InstanceIgnores);
                foreach (PartModule m in p.Modules)
                {
                    if (m == null || !m.isEnabled || retained.Contains(m)) continue;
                    var mm = m as IPartMassModifier;
                    var cm = m as IPartCostModifier;
                    if (mm != null) source.Mass += mm.GetModuleMass(baseMass, situation);
                    if (cm != null) source.DryCost += cm.GetModuleCost((float)baseCost, situation);
                }
                if (!(source.Mass > 0) || double.IsInfinity(source.Mass))
                    throw new InvalidOperationException("Invalid dry mass: " + p.name);
                Number(source.DryCost);
            }
            return result;
        }
    }
}
