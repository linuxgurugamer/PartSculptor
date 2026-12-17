// Weld destinations, preview orchestration and export coordination.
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
        static string WeldFuelBaseText()
        {
            return MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, keepIVAAndCrew: keepWeldIVAAndCrew, removeWheelModules: includeWeldSeparators, ignoredModules: weldIgnoredModules, ignoredInstances: weldIgnoredInstances);
        }

        static string WeldConfigText(Dictionary<Part, Dictionary<string, string>> instanceStates = null)
        {
            ValidateWeldFuelBasis();
            return MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, weldFuelBlocks, keepWeldIVAAndCrew, includeWeldSeparators, weldIgnoredModules, weldIgnoredInstances, instanceStates);
        }

        static void FinishWeldExport()
        {
            ValidateWeldFuelBasis();
            completedWeldDestination = MorphedPartExporter.ExportWelded(weldAnchor, SelectedWeldParts(), name, weldTitle, savedConfig, savedBaseline, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, weldFuelBlocks, keepWeldIVAAndCrew, includeWeldSeparators, weldIgnoredModules, weldIgnoredInstances);
            status = "Exported to " + completedWeldDestination;
            failed = false;
            weldCompletionPending = true;
        }
    }

    internal static partial class MorphedPartExporter
    {
        internal const string WeldExportRoot = "PartSculptor/ExportedPart";
        internal static string WeldExportDirectory
        {
            get { return WeldExportRoot + (EditorDriver.editorFacility == EditorFacility.SPH ? "/SPH" : "/VAB"); }
        }
        internal static string[] WeldExportDirectories()
        {
            // Keep legacy welds discoverable; never move existing files or change their MODEL URLs.
            return new[] { WeldExportRoot + "/VAB", WeldExportRoot + "/SPH", ExportDirectory };
        }
        internal static string WeldExportPath(string directory)
        {
            return Path.GetFullPath(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), directory));
        }
        internal static string WeldExportUrl(string name, string destination)
        {
            if (NameError(name) != null) throw new ArgumentException("Invalid welded part name.");
            string actual = Path.GetFullPath(destination);
            StringComparison comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            foreach (string directory in WeldExportDirectories())
                if (string.Equals(Path.Combine(WeldExportPath(directory), name), actual, comparison))
                    return directory + "/" + name;
            throw new InvalidOperationException("Export path does not match the welded part name or a supported weld directory.");
        }

        internal static bool WeldNameInUse(string name) { return NameInUse(name, WeldExportPath(WeldExportDirectory)); }

        internal static string BuildWeldedConfigText(Part anchor, List<Part> parts, string name, string title, bool removeFunctionality, bool useOriginalConfig = true, bool subassemblyOnly = false, Collider selectedHatch = null, bool sumInventories = false, bool freezeSolar = false, string fuelBlocks = null, bool keepIVAAndCrew = false, bool removeWheelModules = false, HashSet<string> ignoredModules = null, WeldInstanceIgnores ignoredInstances = null, Dictionary<Part, Dictionary<string, string>> instanceStates = null)
        {
            string error = NameError(name); if (error != null) throw new ArgumentException(error);
            string titleError = WeldTitleError(title); if (titleError != null) throw new ArgumentException(titleError);
            StaticMuWriter.ResolveWeldHatch(anchor, parts, removeFunctionality && !keepIVAAndCrew, selectedHatch);
            ignoredInstances = WeldInstanceIgnores.Combine(ignoredInstances, ignoredModules);
            var sources = PrepareWeld(anchor, parts, false, removeFunctionality, useOriginalConfig, freezeSolar, keepIVAAndCrew, removeWheelModules, ignoredInstances);
            if (instanceStates != null)
            {
                var inventories = WeldInventories(parts, ignoredInstances).ToArray();
                var largest = inventories.OrderByDescending(m => !m.HasPackedVolumeLimit).ThenByDescending(m => m.packedVolumeLimit).FirstOrDefault();
                foreach (WeldSource source in sources)
                {
                    var states = new Dictionary<string, string>(StringComparer.Ordinal);
                    instanceStates.Add(source.Part, states);
                    if (removeFunctionality || HasWeldSeparator(source.Part) || source.CompoundVisualOnly) continue;
                    foreach (var entry in source.InstanceModules)
                    {
                        string type = entry.Value.GetValue("name");
                        if (IsUserIgnoredWeldModule(type, ignoredModules) || IsIgnoredWeldModule(entry.Value) || IsBakedWeldModule(source.Part, entry.Value) ||
                            source.RemovedWheelModules.Contains(entry.Value) || IsExcludedExportModule(entry.Value) || IsWeldJettison(entry.Value) || type == "Welded") continue;
                        if (source.MergedModules.Contains(entry.Value) || source.DuplicateEngineModules.Contains(entry.Value))
                            states.Add(entry.Key, "Contributes to merged definition");
                        else if (RetainWeldConfigModule(source, entry.Value))
                            states.Add(entry.Key, "Included in generated weld");
                    }
                    if (!IsUserIgnoredWeldModule("ModuleInventoryPart", ignoredModules))
                        foreach (var entry in WeldInstanceSlots(source.Part.Modules.Cast<PartModule>().Where(m => m != null), m => m.moduleName))
                            if (entry.Value is ModuleInventoryPart inventory && inventories.Contains(inventory) && (sumInventories || inventory == largest))
                                states[entry.Key] = sumInventories ? "Contributes to merged inventory" : "Selected inventory";
                }
            }
            if (string.IsNullOrEmpty(fuelBlocks) && (ignoredModules == null || ignoredModules.Count == 0)) return WeldedText(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories);
            ConfigNode[] tanks;
            return WeldedTextWithFuel(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories, fuelBlocks, out tanks, ignoredModules);
        }
        internal static string ExportWelded(Part anchor, List<Part> parts, string name, string title, string editedConfig, string editBaseline, bool removeFunctionality, bool useOriginalConfig = true, bool subassemblyOnly = false, Collider selectedHatch = null, bool sumInventories = false, bool freezeSolar = false, string fuelBlocks = null, bool keepIVAAndCrew = false, bool removeWheelModules = false, HashSet<string> ignoredModules = null, WeldInstanceIgnores ignoredInstances = null)
        {
            string error = NameError(name); if (error != null) throw new ArgumentException(error);
            string titleError = WeldTitleError(title); if (titleError != null) throw new ArgumentException(titleError);
            string parent = WeldExportPath(WeldExportDirectory);
            if (NameInUse(name, parent)) throw new IOException("A loaded part or export folder already has that name.");
            if (subassemblyOnly) WeldedRuntimeLoader.ValidateNewSubassemblyName(name);
            ignoredInstances = WeldInstanceIgnores.Combine(ignoredInstances, ignoredModules);
            List<WeldSource> sources = PrepareWeld(anchor, parts, true, removeFunctionality, useOriginalConfig, freezeSolar, keepIVAAndCrew, removeWheelModules, ignoredInstances);
            Collider retainedHatch = StaticMuWriter.ResolveWeldHatch(anchor, parts, removeFunctionality && !keepIVAAndCrew, selectedHatch);
            ConfigNode[] fuelTanks;
            string configText = WeldedTextWithFuel(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories, fuelBlocks, out fuelTanks, ignoredModules);
            string filteredBaseline = configText;
            string displayDescription = WeldDescription(ResolveDisplayText(ReadPartDisplayField(editedConfig ?? configText, "description")));
            if (editedConfig != null)
            {
                if (!string.Equals(configText, editBaseline, StringComparison.Ordinal))
                    throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                ValidateEditedConfig(editedConfig, name, welded: true);
                ConfigNode editedRoot = ConfigNode.Parse(editedConfig);
                ConfigNode editedPart = editedRoot.name == "PART" ? editedRoot : editedRoot.GetNode("PART");
                if (WeldConfigModules(editedPart).Any(IsWeldVisualSwitcher))
                    throw new InvalidOperationException("Cannot re-add a visual variant switcher: the active variant is already baked into the welded model.");
                ValidateWeldTitleConfig(editedConfig, name, title);
                configText = editedConfig;
                configText = EnsureExportOrganizer(configText);
                if (!removeFunctionality && !IsUserIgnoredWeldModule("ModuleInventoryPart", ignoredModules)) configText = RestoreWeldInventory(configText, parts, sumInventories, ignoredInstances);
                configText = EnsureWeldDescription(configText);
                configText = AddWeldReport(configText, sources, removeFunctionality, ignoredModules: ignoredModules);
            }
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
            ValidateWeldControlSurfaceConfig(configText);
            ConfigNode wheelRoot = ConfigNode.Parse(configText);
            ValidateWeldWheelConfig(wheelRoot.name == "PART" ? wheelRoot : wheelRoot.GetNode("PART"));
            ValidateWeldWheelDefinitions(configText, parts);
            ValidateWeldRcsConfig(configText, filteredBaseline);
            if (ignoredModules != null && ignoredModules.Count != 0)
                ValidateWeldFilteredBindings(configText, filteredBaseline);
            else
            {
                ValidateWeldAnimationConfig(configText, sources, removeFunctionality);
                if (ignoredInstances != null && ignoredInstances.Any)
                    ValidateWeldFilteredBindings(configText, filteredBaseline);
            }
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            string destination = Path.Combine(parent, name);
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorWeld-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(WeldExportPath(WeldExportRoot + "/VAB"));
            Directory.CreateDirectory(WeldExportPath(WeldExportRoot + "/SPH"));
            Directory.CreateDirectory(parent); Directory.CreateDirectory(temporary);
            try
            {
                var writer = new StaticMuWriter(anchor, gameData, temporary, true, removeFunctionality && !keepIVAAndCrew, null);
                writer.SaveWelded(sources, Path.Combine(temporary, "model.mu"), name, retainedHatch);
                WriteLocalizedPartConfig(temporary, name, configText, title, displayDescription);
                if (fuelTanks.Length != 0)
                {
                    var fuelText = new StringBuilder();
                    foreach (ConfigNode tank in fuelTanks) WriteConfigNode(fuelText, tank, 0);
                    File.WriteAllText(Path.Combine(temporary, "FuelTankTypes.cfg"), fuelText.ToString(), new UTF8Encoding(false));
                }
                Directory.Move(temporary, destination);
                return destination;
            }
            finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
        }
    }
}
