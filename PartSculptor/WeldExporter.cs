// Preview and confirmation flow, module decisions and prepared weld validation.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PartSculptor
{
    internal static partial class WeldedPartExportWindow
    {
        private static string WeldConfigText()
        {
            // Preview can remain open across vessel edits. Recheck live inputs at
            // open, reset and save, even when the main window is not drawing.
            RefreshWeldCache();
            var current = session.GetPlan();
            if (reviewedPlan != current)
            {
                weldModulesDirty = true;
            }

            if (current.SessionRevision != session.Revision || current.State == WeldPlanState.Stale)
            {
                throw new InvalidOperationException("The vessel changed while preparing the preview. Try again.");
            }
            // Reset must still work when only the previously saved edits are stale.
            return !string.IsNullOrEmpty(current.GeneratedConfigText)
                ? current.GeneratedConfigText
                : throw new InvalidOperationException(current.BuildDiagnostics.FirstOrDefault(d => d.Severity == WeldSeverity.Error)?.Message
                ?? "Resolve pending weld decisions before previewing.");
        }

        private static void FinishWeldExport()
        {
            // Both the direct button and the omissions confirmation arrive here
            // after RefreshWeldCache and ValidateWeldWarning. Never write from a
            // cached model. A forced build does not increment the edit revision.
            var reviewed = session.Plan;
            if (reviewed == null || reviewed.SessionRevision != session.Revision || reviewed.State == WeldPlanState.Stale || !reviewed.CanExport)
            {
                throw new InvalidOperationException("The weld changed. Review the updated plan before exporting.");
            }

            weldModulesDirty = true;
            var fresh = session.GetPlan(forceRefresh: true);
            if (session.RefreshLiveState() || fresh.SessionRevision != session.Revision)
            {
                confirmWeldWarning = false;
                throw new InvalidOperationException("The vessel changed during validation. Review the updated plan.");
            }
            if (!fresh.CanExport)
            {
                throw new InvalidOperationException(fresh.BuildDiagnostics.FirstOrDefault(d => d.Severity == WeldSeverity.Error)?.Message
                    ?? "The weld changed or is incomplete. Review the updated plan before exporting.");
            }

            if (!string.Equals(fresh.FinalConfigText, reviewed.FinalConfigText, StringComparison.Ordinal) ||
                !string.Equals(fresh.FuelTankConfigText, reviewed.FuelTankConfigText, StringComparison.Ordinal) ||
                fresh.SelectedHatch != reviewed.SelectedHatch ||
                !fresh.Sources.Select(s => s.Part).SequenceEqual(reviewed.Sources.Select(s => s.Part)))
            {
                confirmWeldWarning = false;
                throw new InvalidOperationException("Generated configuration changed. Review the new weld before exporting.");
            }
            string destination = WeldedPartExporter.Export(fresh);
            completedWeld = new CompletedWeld(fresh, destination);
            status = "Exported to " + completedWeld.Destination;
            failed = false;
            weldCompletionPending = true;
        }
    }

    internal static partial class WeldedPartExporter
    {
        internal static void DescribeWeldModules(List<WeldSource> sources, List<Part> parts,
            bool removeFunctionality, bool sumInventories, HashSet<string> ignoredModules,
            WeldInstanceIgnores ignoredInstances, Dictionary<Part, Dictionary<string, string>> instanceStates,
            Action<Part, string, WeldModuleAction> record = null)
        {
            if (instanceStates != null)
            {
                var inventories = WeldInventories(parts, ignoredInstances).ToArray();
                var largest = inventories.OrderByDescending(m => !m.HasPackedVolumeLimit).ThenByDescending(m => m.packedVolumeLimit).FirstOrDefault();
                foreach (WeldSource source in sources)
                {
                    Dictionary<string, string> states = new Dictionary<string, string>(StringComparer.Ordinal);
                    instanceStates.Add(source.Part, states);
                    if (removeFunctionality || HasWeldVisualOnlyPart(source.Part) || source.CompoundVisualOnly)
                    {
                        continue;
                    }

                    foreach (var entry in source.InstanceModules)
                    {
                        string type = entry.Value.GetValue("name");
                        if (WeldInstanceIgnores.IsTypeIgnored(type, ignoredModules) || IsIgnoredWeldModule(entry.Value) || IsBakedWeldModule(source.Part, entry.Value) ||
                            source.RemovedWheelModules.Contains(entry.Value) || IsWeldManagedModule(entry.Value) || IsWeldJettison(entry.Value) || type == "Welded")
                        {
                            continue;
                        }

                        if (source.MergedModules.Contains(entry.Value) || source.DuplicateEngineModules.Contains(entry.Value))
                        {
                            states.Add(entry.Key, "Contributes to merged definition");
                            record?.Invoke(source.Part, entry.Key, WeldModuleAction.Merge);
                        }
                        else if (RetainWeldConfigModule(source, entry.Value))
                        {
                            states.Add(entry.Key, "Included in generated weld");
                            record?.Invoke(source.Part, entry.Key, WeldModuleAction.Retain);
                        }
                    }
                    if (!WeldInstanceIgnores.IsTypeIgnored("ModuleInventoryPart", ignoredModules))
                    {
                        foreach (var entry in WeldInstanceSlots(source.Part.Modules.Cast<PartModule>().Where(m => m != null), m => m.moduleName))
                        {
                            if (entry.Value is ModuleInventoryPart inventory && inventories.Contains(inventory) && (sumInventories || inventory == largest))
                            {
                                states[entry.Key] = sumInventories ? "Contributes to merged inventory" : "Selected inventory";
                                record?.Invoke(source.Part, entry.Key, sumInventories ? WeldModuleAction.Merge : WeldModuleAction.Retain);
                            }
                        }
                    }
                }
            }
        }

        internal static void ValidatePreparedWeld(ConfigNode finalPart, string configText, string filteredBaseline,
            string name, string title, bool subassemblyOnly, List<Part> parts, List<WeldSource> sources,
            bool removeFunctionality, HashSet<string> ignoredModules, WeldInstanceIgnores ignoredInstances, string fuelBlocks = null)
        {
            ValidateIgnoredWeldModules(configText);
            ValidateUserIgnoredWeldModules(configText, ignoredModules);
            ValidateInstanceIgnoredWeldModules(configText, filteredBaseline, parts, ignoredInstances);
            ValidateWeldTitleConfig(configText, name, title);
            ValidateWeldDestination(configText, subassemblyOnly);
            ValidateWeldParachuteConfig(configText);
            ValidateWeldDeployableConfig(configText);
            ValidateWeldDecoupleConfig(configText);
            ValidateWeldCompoundConfig(configText);
            ValidateWeldGlowStripConfig(configText);
            ValidateWeldControlSurfaceConfig(finalPart);
            ValidateWeldWheelConfig(finalPart);
            WeldPlanValidator.ValidateAttachments(finalPart);
            var resources = ReadWeldResources(finalPart);
            if (!string.IsNullOrEmpty(fuelBlocks) && configText != filteredBaseline)
            {
                var metadata = ConfigNode.Parse(fuelBlocks).GetNode("FSC_MANAGED");
                FuelSwitchConfigurator.EditorWindow.ValidateWeldFuelEdits(metadata, resources);
            }
            ValidateWeldWheelDefinitions(configText, parts);
            ValidateWeldRcsConfig(configText, filteredBaseline);
            if (ignoredModules != null && ignoredModules.Count != 0)
            {
                ValidateWeldFilteredBindings(configText, filteredBaseline);
            }
            else
            {
                ValidateWeldAnimationConfig(configText, sources, removeFunctionality);
                if (ignoredInstances != null && ignoredInstances.Any)
                {
                    ValidateWeldFilteredBindings(configText, filteredBaseline);
                }
            }
        }

        internal static string NormalizeWeldPreview(string text, WeldPlan plan)
        {
            return AddWeldReport(EnsureWeldDescription(text), plan);
        }
    }
}
