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
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExportWindow
    {
        private static WeldSelection selectionView;

        private static WeldSelection CurrentSelection()
        {
            if (selectionView == null)
            {
                selectionView = WeldPlanBuilder.ResolveSelection(session, session.SelectedParts, weldEligible);
            }

            return selectionView;
        }

        private static HashSet<Part> EffectiveWeldSelection()
        {
            return new HashSet<Part>(CurrentSelection().Connected);
        }

        private static List<Part> SelectedWeldParts()
        {
            return SelectedWeldParts(WeldPlanBuilder.ResolveSelection(session, session.Candidates));
        }

        private static List<Part> SelectedWeldParts(WeldSelection resolved)
        {
            if (session.ReferencePart == null || !resolved.Connected.Contains(session.ReferencePart))
            {
                throw new InvalidOperationException("The reference part must remain included.");
            }

            if (!session.SelectedParts.IsSubsetOf(session.Candidates))
            {
                throw new InvalidOperationException("Selection changed. Reopen Weld parts.");
            }

            if (resolved.NeedCompound)
            {
                throw new InvalidOperationException("Choose whether to include compound parts for show or remove them.");
            }

            if (resolved.NeedSeparator)
            {
                throw new InvalidOperationException("Choose whether to include or remove engine plates, decouplers and separators.");
            }

            List<Part> selected = new List<Part> { session.ReferencePart };
            foreach (Part candidate in session.Candidates)
            {
                if (candidate != session.ReferencePart && resolved.Connected.Contains(candidate))
                {
                    selected.Add(candidate);
                }
            }

            return selected.Count != resolved.Connected.Count || selected.Count < 2
                ? throw new InvalidOperationException("Select at least two connected parts after exclusions; use a reference part that will be retained.")
                : selected;
        }

        private static void ReadSettingsSources(WeldPlan draft)
        {
            interiors.Clear();
            solarRows.Clear();
            specialRows.Clear();
            crewTotal = solarWarnings = 0;
            hiddenAnimatedSolar = false;
            double generation = 0;
            int unknownRates = 0;
            foreach (Part p in weldPhysicalParts.Where(p => p != null).OrderBy(p => p == session.ReferencePart ? 0 : 1))
            {
                string title = p.partInfo == null ? p.name : p.partInfo.title;
                WeldPartPlan entry;
                draft.PartLookup.TryGetValue(p, out entry);
                bool included = entry != null && entry.Included;
                if (entry == null && WeldedPartExporter.HasAnimatedWeldSolar(p))
                {
                    hiddenAnimatedSolar = true;
                }

                bool special = WeldedPartExporter.HasWeldVisualOnlyPart(p) || WeldedPartExporter.HasWeldCompound(p);
                if (entry != null && entry.Selected && (special || WeldedPartExporter.HasWeldWheel(p) || !included))
                {
                    string kind = WeldedPartExporter.HasWeldCompound(p) ? "Strut or fuel line" :
                        WeldedPartExporter.HasWeldSeparator(p) ? "Plate or separator" :
                        WeldedPartExporter.HasWeldVisualOnlyPart(p) ? "Appearance only" :
                        WeldedPartExporter.HasWeldWheel(p) ? "Wheel or gear" : "Disconnected branch";
                    specialRows.Add(kind + " — " + title + " — " + entry.Reason);
                }
                ConfigNode cfg = included ? entry.ConfigBasis : null;
                if (included && !WeldedPartExporter.HasWeldVisualOnlyPart(p))
                {
                    crewTotal += p.CrewCapacity;

                    if (cfg != null)
                    {
                        foreach (var node in cfg.GetNodes("INTERNAL"))
                        {
                            interiors.Add(new KeyValuePair<Part, ConfigNode>(p, node));
                        }
                    }
                }
                if (p.Modules == null)
                {
                    continue;
                }

                int ordinal = 0;
                foreach (var panel in p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>())
                {
                    int index = ordinal++;
                    bool ignored = session.IgnoredModules.Contains(panel.moduleName) || session.IgnoredInstances.Contains(p, panel.moduleName, index);
                    string kind = panel.isTracking ? "Tracking" : WeldedPartExporter.HasAnimatedWeldSolar(p) ? "Deployable" : "Fixed";
                    string issue = !included ? (entry == null ? WeldOmissionReason(p, weldEligible) : entry.Reason) : ignored || session.RemoveFunctionality || WeldedPartExporter.HasWeldVisualOnlyPart(p) ? "Generation removed" :
                        session.FreezeSolarPanels ? WeldedPartExporter.FrozenSolarError(p, WeldExclusions) : null;
                    if (issue == "Solar panel" && WeldedPartExporter.WeldExclusionReason(p, true) == null)
                    {
                        issue = "Enable static conversion and select the panel";
                    }

                    if (issue != null && issue != "Not selected")
                    {
                        ++solarWarnings;
                    }

                    if (issue == null)
                    {
                        var definition = cfg?.GetNodes("MODULE").Where(m => m.GetValue("name") == panel.moduleName).ElementAtOrDefault(index);
                        double rate;
                        if (definition != null && (definition.GetValue("resourceName") ?? "ElectricCharge") == "ElectricCharge" &&
                            double.TryParse(definition.GetValue("chargeRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out rate))
                        {
                            generation += rate;
                        }
                        else
                        {
                            ++unknownRates;
                        }
                    }
                    solarRows.Add(title + " — " + kind + " — " + (issue ?? (session.FreezeSolarPanels && kind != "Fixed" ? "Converted to fixed" : "Included")));
                }
            }
            if (solarRows.Count > 0)
            {
                solarRows.Add("Estimated nominal output " + generation.ToString("0.###") + " EC/s before lighting and orientation losses." +
                (unknownRates == 0 ? "" : " Excludes " + unknownRates + " panel(s) without a known electric rate."));
            }

            if (session.InteriorSource is object && draft.Audit != null &&
                draft.Parts.All(p => p.Action != WeldPartAction.PendingDecision) &&
                (!draft.IncludedParts.Contains(session.InteriorSource) ||
                    draft.Parts.Any(p => p.Part == session.InteriorSource && p.ConfigBasis != null)) &&
                interiors.Count(pair => pair.Key == session.InteriorSource) <= session.InteriorIndex)
            {
                session.InteriorSource = null;
                session.InteriorIndex = 0;
                session.Invalidate();
            }
        }

        private static string WeldNumber(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private static void ReadWeldOutput(WeldPlan draft)
        {
            outputStats = "Final totals unavailable until the weld validates.";
            geometryNotes = "";
            fuelSummary = session.FuelSwitchConfig == null ? "No saved override" : "Saved setup needs review";
            fuelContents = "Resolve the weld errors to view the generated configuration.";
            if (draft.FinalConfig == null || string.IsNullOrEmpty(draft.FinalConfigText))
            {
                if (session.FuelSwitchConfig != null)
                {
                    fuelContents = weldFuelDisplay;
                    if (draft.FuelBasis != null && draft.FuelBasis != session.FuelBasis)
                    {
                        fuelSummary = "Saved setup out of date";
                        fuelContents = "Current generated setup\n" + draft.FuelBasis +
                            "\nPrevious saved setup (inactive)\n" + weldFuelDisplay;
                    }
                }
                return;
            }
            outputStats = "Dry mass " + WeldNumber(draft.DryMass) + " t   •   Wet mass " + WeldNumber(draft.WetMass) +
                " t\nDry cost " + WeldNumber(draft.DryCost) + "   •   Total cost " + WeldNumber(draft.TotalCost) +
                "\nCrew " + draft.CrewCapacity + "   •   Attachments " + draft.AttachmentCount;
            if (draft.InventoryConfig != null)
            {
                outputStats += "\nInventory " + draft.InventorySlots + " slots   •   " +
                    (draft.InventoryVolume < 0 ? "Unlimited volume" : WeldNumber(draft.InventoryVolume) + " L");
            }

            geometryNotes = string.Join("\n", draft.FinalConfigText.Split('\n')
                .Where(line => line.Contains(" -> ") || line.Contains("RCS thruster group:"))
                .Select(line => line.Trim().TrimStart('/').Trim()).ToArray());

            List<string> rows = new List<string>();
            if (draft.Resources.Count != 0)
            {
                rows.Add("Initial resources (amount / capacity)");
                foreach (var resource in draft.Resources)
                {
                    rows.Add(resource.ResourceName + "   " + WeldNumber(resource.Amount) + " / " +
                        WeldNumber(resource.MaxAmount) + (resource.ManagedByFuelSwitcher ? " (switched)" : ""));
                }

                rows.Add("Initial resource capacity " + WeldNumber(draft.ResourceCapacityLiters) + " L");
            }
            foreach (var setup in draft.FuelSetups)
            {
                rows.Add(setup.Name + "   " + WeldNumber(setup.UsedLiters) + " / " + WeldNumber(setup.AvailableLiters) +
                    " L   •   " + WeldNumber(Math.Max(0, setup.AvailableLiters - setup.UsedLiters)) + " L free");
            }

            try
            {
                // Retain switcher dependency notes and the detailed configuration.
                string details = FuelSwitchConfigurator.EditorWindow.DescribeWeldFuel(draft.FinalConfig,
                    session.EditedConfig == null ? weldFuelSnapshot : null, out fuelSummary);
                if (!string.IsNullOrEmpty(details))
                {
                    rows.Add(details);
                }

                if (session.FuelSwitchConfig != null && session.EditedConfig == null)
                {
                    rows.Add(weldFuelDisplay);
                }
            }
            catch (Exception ex) { rows.Add("Cannot display switcher details. " + ex.Message); }
            fuelContents = string.Join("\n", rows.ToArray());
        }
    }

    internal static partial class WeldedPartExporter
    {
        internal static string WeldVariantName(PartModule variants)
        {
            object active = WeldB9Member(variants, "SelectedVariant") ?? WeldB9Member(variants, "selectedVariant");
            return Convert.ToString(WeldB9Member(active, "Name") ?? WeldB9Member(active, "name")
                ?? active ?? WeldB9Member(variants, "variantIndex"), CultureInfo.InvariantCulture);
        }

        internal static List<WeldSource> PrepareWeld(Part anchor, List<Part> parts, bool syncColliders, bool removeFunctionality, bool useOriginalConfig, bool freezeSolar = false, bool keepIVAAndCrew = false, bool removeWheelModules = false, WeldInstanceIgnores ignoredInstances = null, WeldPlan draft = null)
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null || EditorLogic.fetch.ship == null ||
                anchor == null || parts == null || parts.Count == 0 || (draft == null && parts.Count < 2) || parts[0] != anchor)
            {
                throw new InvalidOperationException("Select at least two connected editor parts.");
            }

            HashSet<Part> selected = new HashSet<Part>(parts);
            if (selected.Count != parts.Count)
            {
                throw new InvalidOperationException("Duplicate selected part.");
            }

            HashSet<Part> vessel = new HashSet<Part>(EditorLogic.fetch.ship.parts);
            if (parts.Any(p => p == null || p.partInfo == null || !vessel.Contains(p)))
            {
                throw new InvalidOperationException("A selected part is no longer available. Reopen Weld parts.");
            }

            var reached = ConnectedWeldParts(anchor, selected, true);
            if (reached.Count != parts.Count)
            {
                throw new InvalidOperationException("Selected parts must form one connected assembly.");
            }
            // Enforce the same rule for all callers, including config preview and direct export.
            bool requiresPatched = ReStockInstalled || parts.Any(UsesReStockWeldModel);
            if (requiresPatched)
            {
                useOriginalConfig = false;
            }

            List<WeldSource> result = new List<WeldSource>();
            var configs = draft?.Configs ?? new WeldConfigCache();
            // Resolve each distinct part definition once per build.
            Dictionary<AvailablePart, OriginalPartConfig> originals = new Dictionary<AvailablePart, OriginalPartConfig>();
            Dictionary<AvailablePart, string> originalErrors = new Dictionary<AvailablePart, string>();
            Quaternion inverse = Quaternion.Inverse(anchor.transform.rotation);
            foreach (Part p in parts)
            {
                try
                {
                    if (p.partInfo.partConfig == null)
                    {
                        throw new InvalidOperationException("A selected part is no longer in the vessel or has no config. Reopen Weld parts.");
                    }

                    string exclusion = WeldExclusionReason(p, freezeSolar);
                    if (!removeFunctionality && freezeSolar)
                    {
                        string poseError = FrozenSolarError(p, ignoredInstances);
                        if (poseError != null)
                        {
                            throw new InvalidOperationException(poseError);
                        }
                    }
                    if (exclusion != null)
                    {
                        throw new InvalidOperationException("Cannot weld " + p.partInfo.title + ": " + exclusion);
                    }

                    Transform model = p.transform.Find("model");
                    if (model == null || !model.gameObject.activeInHierarchy || model.parent != p.transform)
                    {
                        throw new InvalidOperationException("Missing active model on " + p.name);
                    }
                    // Source part roots normally have unit scale; model child transforms own the sculpt.
                    // Reject non-rigid root frames rather than silently dropping scale/shear.
                    if ((p.transform.lossyScale - Vector3.one).sqrMagnitude > 1e-8f)
                    {
                        throw new InvalidOperationException("Non-unit part root scale is not supported: " + p.name);
                    }

                    var sculptor = p.FindModuleImplementing<ModulePartSculptor>();
                    WeldSource source = new WeldSource
                    {
                        Part = p,
                        Model = model,
                        Morph = sculptor?.GetWeldMorph(model, syncColliders),
                        Position = inverse * (p.transform.position - anchor.transform.position),
                        Rotation = inverse * p.transform.rotation,
                        UseOriginalConfig = useOriginalConfig,
                        KeepIVAAndCrew = keepIVAAndCrew,
                        RemoveWheelModules = removeWheelModules,
                        InstanceIgnores = ignoredInstances
                    };
                    OriginalPartConfig original;
                    if (!originals.TryGetValue(p.partInfo, out original) && !originalErrors.ContainsKey(p.partInfo))
                    {
                        try
                        {
                            original = useOriginalConfig ? configs.Original(p) : configs.CommentsOnly(p);
                            originals.Add(p.partInfo, original);
                        }
                        catch (Exception ex) { originalErrors.Add(p.partInfo, ex.Message); }
                    }
                    if (original != null)
                    {
                        source.OriginalPath = p.GetPartGameDataFilePath();
                        source.OriginalText = original.FileText;
                    }
                    else
                    {
                        source.OriginalReadError = originalErrors[p.partInfo];
                        if (useOriginalConfig)
                        {
                            throw new InvalidOperationException("Cannot use original config for " + p.partInfo.name + ": " + source.OriginalReadError);
                        }
                    }
                    // Select the authoritative node exactly once. No loaded-config fallback in raw mode.
                    source.Config = useOriginalConfig ? original.Config : p.partInfo.partConfig;
                    if (source.Config == null || (useOriginalConfig && ReferenceEquals(source.Config, p.partInfo.partConfig)))
                    {
                        throw new InvalidOperationException("Could not obtain the requested config source for " + p.partInfo.name);
                    }

                    Part prefab = p.partInfo.partPrefab;
                    float baseMass = prefab != null ? prefab.mass : p.mass;
                    double baseCost = p.partInfo.cost;
                    if (prefab != null)
                    {
                        foreach (PartResource r in prefab.Resources)
                        {
                            if (r != null && r.info != null)
                            {
                                baseCost -= r.amount * r.info.unitCost;
                            }
                        }
                    }

                    source.Mass = baseMass;
                    source.DryCost = baseCost;
                    source.InitialMass = baseMass;
                    source.InitialDryCost = baseCost;
                    source.RequiresPatchedConfig = requiresPatched;
                    source.ActiveRenderers = model.GetComponentsInChildren<Renderer>(false)
                        .Where(r => r != null && r.enabled && r.GetComponentInParent<Part>() == p).ToArray();
                    var variants = p.Modules?.Cast<PartModule>().FirstOrDefault(m => m != null && m.moduleName == "ModulePartVariants");
                    source.ActiveVariant = WeldVariantName(variants);
                    source.InputConfig = source.Config;
                    source.OriginalModuleSlots = WeldConfigModules(source.InputConfig).ToArray();
                    source.Config = Copy(source.InputConfig);
                    result.Add(source);
                }
                catch (InvalidOperationException ex)
                {
                    if (draft == null)
                    {
                        throw;
                    }

                    draft.AddDiagnostic(new WeldDiagnostic
                    {
                        Code = "SOURCE001",
                        Severity = WeldSeverity.Error,
                        Part = draft.PartLookup[p],
                        Message = ex.Message
                    });
                }
            }
            // Direct exports still run the entire pipeline. The builder audits the
            // original slots first, then resumes with the same private working copies.
            if (draft == null)
            {
                CompleteWeldSources(result, syncColliders, removeFunctionality, freezeSolar);
            }

            return result;
        }

        internal static void CompleteWeldSources(List<WeldSource> result, bool syncColliders,
            bool removeFunctionality, bool freezeSolar)
        {
            List<Part> parts = result.Select(s => s.Part).ToList();
            var ignoredInstances = result[0].InstanceIgnores;
            bool removeWheelModules = result[0].RemoveWheelModules;
            bool useOriginalConfig = result[0].UseOriginalConfig;
            string controlSurfaceError = removeFunctionality ? null : WeldControlSurfaceSelectionError(parts, ignoredInstances);
            if (controlSurfaceError != null)
            {
                throw new InvalidOperationException(controlSurfaceError);
            }

            string engineError = removeFunctionality ? null : WeldEngineSelectionError(parts, ignoredInstances);
            if (engineError != null)
            {
                throw new InvalidOperationException(engineError);
            }

            foreach (WeldSource source in result)
            {
                Part p = source.Part;
                // Work on a copy; never remove modules from the loaded or original part config.
                if (HasWeldVisualOnlyPart(p))
                {
                    foreach (ConfigNode module in WeldConfigModules(source.Config).ToArray())
                    {
                        if (!IsWeldJettison(module))
                        {
                            source.Config.RemoveNode(module);
                        }
                    }

                    foreach (ConfigNode effects in source.Config.GetNodes("EFFECTS"))
                    {
                        source.Config.RemoveNode(effects);
                    }

                    foreach (string key in source.Config.values.Cast<ConfigNode.Value>()
                        .Where(v => v.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase) ||
                                    v.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase))
                        .Select(v => v.name).Distinct().ToArray())
                    {
                        while (source.Config.HasValue(key))
                        {
                            source.Config.RemoveValue(key);
                        }
                    }
                }

                if (!removeFunctionality && freezeSolar && HasAnimatedWeldSolar(p) && WeldInstanceLiveModules(p, ignoredInstances).OfType<ModuleDeployableSolarPanel>().Any())
                {
                    var solarConfigs = ActiveWeldModules(p, source.Config, ignoredInstances).Where(m => m.GetValue("name") == "ModuleDeployableSolarPanel").ToArray();
                    var solarLive = WeldInstanceLiveModules(p, ignoredInstances).OfType<ModuleDeployableSolarPanel>().ToArray();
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
                source.WorkingModuleSlots = WeldConfigModules(source.Config).ToArray();
                source.CompoundVisualOnly = HasWeldCompound(p);
                if (!source.CompoundVisualOnly && ActiveWeldModules(p, source.Config, ignoredInstances).Any(m => m.GetValues("name").Any(IsWeldCompoundModule)))
                {
                    throw new InvalidOperationException("Original config contains a compound controller not present in the loaded part. Use the loaded config or exclude this part.");
                }

                if (source.CompoundVisualOnly)
                {
                    if (syncColliders)
                    {
                        Log.Info("[weld-compound] " + p.partInfo.name + ": included for show; controllers and colliders omitted.");
                    }
                    // No functional controllers (including patched replacements)
                    // or effects may leak out of a visual-only compound source.
                    foreach (ConfigNode module in WeldConfigModules(source.Config).ToArray())
                    {
                        source.Config.RemoveNode(module);
                    }

                    foreach (ConfigNode effects in source.Config.GetNodes("EFFECTS"))
                    {
                        source.Config.RemoveNode(effects);
                    }

                    source.WorkingModuleSlots = new ConfigNode[0];
                }
                if (removeWheelModules)
                {
                    foreach (ConfigNode module in WeldConfigModules(source.Config))
                    {
                        if (IsWeldWheelDefinition(p, module))
                        {
                            source.RemovedWheelModules.Add(module);
                        }
                    }
                }

                if (syncColliders)
                {
                    Log.Info("[weld-config] " + p.partInfo.name + " basis=" +
                        (useOriginalConfig ? "original disk file " + source.OriginalPath : "loaded after ModuleManager") +
                        "; configured modules=" + string.Join(", ", WeldConfigModules(source.Config).Select(m => m.GetValue("name") ?? "(unnamed)").ToArray()));
                }
            }
            foreach (WeldSource source in result)
            {
                ApplySourceInstanceIgnores(source, removeFunctionality);
                if (!HasWeldVisualOnlyPart(source.Part))
                {
                    ValidateWeldDecoupleConfig(source.Config);
                }
            }
            if (!removeFunctionality && !removeWheelModules && result.Any(source => HasWeldWheel(source.Part, ignoredInstances) ||
                HasWeldWheelConfig(source.Config)))
            {
                throw new InvalidOperationException(WeldWheelError);
            }

            if (!removeFunctionality && result.Any(source => HasWeldParachute(source.Part, ignoredInstances) ||
                WeldConfigModules(source.Config).Any(m => m.GetValues("name").Any(IsWeldParachuteModule))))
            {
                throw new InvalidOperationException(WeldParachuteError);
            }

            if (!removeFunctionality && result.Any(source => HasWeldDeployable(source.Part, freezeSolar, ignoredInstances) ||
                WeldConfigModules(source.Config).Any(IsUnsupportedWeldDeployable)))
            {
                throw new InvalidOperationException(WeldDeployableError);
            }
            // Also check the actual chosen config basis, including raw conditional MODULE nodes.
            if (!removeFunctionality && result.Sum(source => CountWeldControlSurfaceConfig(source.Config)) > 1)
            {
                throw new InvalidOperationException(WeldControlSurfaceError);
            }

            foreach (WeldSource source in result)
            {
                PreserveWeldEnginePropellants(source, removeFunctionality, syncColliders);
            }

            if (!removeFunctionality)
            {
                ValidateWeldEngineConfigs(result);
            }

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
            // Keep the plan, config validator and MU writer on the same set of
            // controllers after module consolidation and dependency resolution.
            foreach (var source in result)
            {
                source.OwnedAnimationGroups.RemoveAll(group => !RetainWeldConfigModule(source, group.Module));
            }
            // General module consolidation changes the absolute engine slots.
            PlanWeldThrustProviderIndices(result, removeFunctionality);
            foreach (WeldSource source in result)
            {
                Part p = source.Part;
                float baseMass = source.InitialMass;
                double baseCost = source.InitialDryCost;
                ModifierStagingSituation situation = default(ModifierStagingSituation);
                // Bake modifiers only if their module will not exist in the exported config.
                HashSet<ConfigNode> omitted = new HashSet<ConfigNode>(source.DuplicateEngineModules);
                omitted.UnionWith(source.MergedModules);
                omitted.UnionWith(source.RemovedWheelModules);
                // Do not bake the removed B9 switcher's live mass/cost: its share is
                // already represented by the summed volume and subtype modifiers.
                omitted.ExceptWith(source.MergedB9Modules);
                var retained = RetainedWeldModules(p, removeFunctionality, source.Config, omitted, source.InstanceIgnores);
                foreach (PartModule m in p.Modules)
                {
                    if (m == null || !m.isEnabled || retained.Contains(m))
                    {
                        continue;
                    }

                    IPartMassModifier mm = m as IPartMassModifier;
                    IPartCostModifier cm = m as IPartCostModifier;
                    if (mm != null)
                    {
                        source.Mass += mm.GetModuleMass(baseMass, situation);
                    }

                    if (cm != null)
                    {
                        source.DryCost += cm.GetModuleCost((float)baseCost, situation);
                    }
                }
                if (!(source.Mass > 0) || double.IsInfinity(source.Mass))
                {
                    throw new InvalidOperationException("Invalid dry mass: " + p.name);
                }

                Number(source.DryCost);
            }
        }
    }
}
