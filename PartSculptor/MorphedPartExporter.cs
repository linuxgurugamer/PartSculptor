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
using static PartSculptor.PartExportLocalization;
using static PartSculptor.PartExportUtilities;
using static PartSculptor.PartExportPaths;

namespace PartSculptor
{
    public partial class ModulePartSculptor
    {
        [KSPEvent(guiActiveEditor = true, guiName = "Export morphed part...",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ExportMorphedPart()
        {
            if (initialized && !IgnoreKerbalOrFlag && HighLogic.LoadedSceneIsEditor && !PartSculptorWhiteBlacklist.Locked(part, "lockPart"))
            {
                MorphedPartExportWindow.Open(this);
            }
        }

        internal MorphedPartExporter.ExportPlan GetExportPlan(bool useOriginalConfig = false)
        {
            return MorphedPartExporter.CreatePlan(part, model, useOriginalConfig);
        }

        internal string PreviewExportConfig(string name, MorphedPartExporter.ExportPlan plan)
        {
            double mass, cost;
            PrepareExport(plan, out mass, out cost);
            return MorphedPartExporter.BuildConfigText(part, name, plan, mass, cost);
        }

        internal string ExportCurrentPart(string name, MorphedPartExporter.ExportPlan plan,
            string editedConfig = null, string editBaseline = null)
        {
            double mass, cost;
            PrepareExport(plan, out mass, out cost);
            faceMorph?.SyncRingColliderStates();

            return MorphedPartExporter.Export(part, model, name, plan, mass, cost, faceMorph, editedConfig, editBaseline);
        }

        // Preview and export share the same mass/cost and config preparation.
        private void PrepareExport(MorphedPartExporter.ExportPlan plan, out double mass, out double cost)
        {
            if (!initialized || IgnoreKerbalOrFlag || !HighLogic.LoadedSceneIsEditor || part == null || model == null)
            {
                throw new InvalidOperationException("Select an initialized part in the editor.");
            }

            if (PartSculptorWhiteBlacklist.Locked(part, "lockPart"))
            {
                throw new InvalidOperationException("Part locked by PartSculptor configuration");
            }

            plan.Validate(part, model);
            float baseMass = NativeDryMass(part.mass);
            float baseCost = BaseDryCost(0f);
            ModifierStagingSituation situation = default(ModifierStagingSituation);
            // Bake only modifiers that will NOT exist on the exported part.
            mass = baseMass + GetModuleMass(baseMass, situation);
            cost = baseCost + GetModuleCost(baseCost, situation);
            foreach (PartModule m in part.Modules)
            {
                if (m == null || m == this || !m.isEnabled || plan.Keep(m))
                {
                    continue;
                }

                IPartMassModifier mm = m as IPartMassModifier;
                IPartCostModifier cm = m as IPartCostModifier;
                if (mm != null)
                {
                    mass += mm.GetModuleMass(baseMass, situation);
                }

                if (cm != null)
                {
                    cost += cm.GetModuleCost(baseCost, situation);
                }
            }
        }
    }

    internal static class ExportPartPathExtensions
    {
        public static string GetPartFilePath(this Part part)
        {
            string gameDataPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameData");
            return Path.Combine(gameDataPath, part.GetPartGameDataFilePath().Replace('/', Path.DirectorySeparatorChar));
        }

        // Resolve the actual config filename, not partUrl (which ends in a PART name).
        internal static string GetPartGameDataFilePath(this Part part)
        {
            string path = part != null && part.partInfo != null ? part.partInfo.configFileFullName : null;
            if (string.IsNullOrEmpty(path))
            {
                throw new InvalidOperationException("No original config filename is available for this part.");
            }

            string gameData = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameData"));
            string prefix = gameData.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            path = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            if (!Path.IsPathRooted(path))
            {
                string gameDataPrefix = "GameData" + Path.DirectorySeparatorChar;
                path = path.StartsWith(gameDataPrefix, StringComparison.OrdinalIgnoreCase)
                    ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path) : Path.Combine(gameData, path);
            }
            path = Path.GetFullPath(path);
            return !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? throw new InvalidOperationException("Original config is outside GameData: " + path)
                : path.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar, '/');
        }
    }

    internal static partial class MorphedPartExporter
    {
        internal sealed class ModuleChoice
        {
            internal ConfigNode Config;
            internal PartModule Live;
            internal string Label, Reason;
            internal bool Remove;
            internal bool Required => Reason != null;
        }
        internal sealed class ExportPlan
        {
            internal string SourceName;
            internal bool UseOriginalConfig;
            internal ConfigNode Source;
            internal string OriginalConfigPath, OriginalFileText;
            internal readonly List<ModuleChoice> Modules = new List<ModuleChoice>();
            internal readonly List<string> UnsupportedSections = new List<string>();
            internal bool HasEffects, FreezeEffects, DropSections, RemoveIVA;
            internal bool HasIssues => HasEffects || UnsupportedSections.Count != 0 || Modules.Exists(c => c.Required);
            internal bool Modified => FreezeEffects || DropSections || RemoveIVA || Modules.Exists(c => c.Remove);
            internal string BlockReason
            {
                get
                {
                    if (!UseOriginalConfig)
                    {
                        foreach (ModuleChoice c in Modules)
                        {
                            if (c.Required && !c.Remove)
                            {
                                return "Remove unsupported module: " + c.Label;
                            }
                        }
                    }

                    return HasEffects && !FreezeEffects
                        ? "Confirm freezing the animated/effect model."
                        : UnsupportedSections.Count != 0 && !DropSections ? "Confirm omitting unsupported config sections." : null;
                }
            }
            internal void SelectUnsupported()
            {
                foreach (ModuleChoice c in Modules)
                {
                    c.Remove = c.Required;
                }
            }
            internal void SelectAll()
            {
                foreach (ModuleChoice c in Modules)
                {
                    c.Remove = true;
                }
            }
            internal bool Keep(PartModule m)
            {
                // Raw mode retains original functional modules, without guessing which
                // patched live instance owns their original config. Avoid double-baking modifiers.
                return UseOriginalConfig
                    ? m != null && !PartExportPolicy.IsBaked(m.moduleName) && Modules.Exists(c => c.Config.GetValue("name") == m.moduleName)
                    : Modules.Exists(c => c.Live == m && !c.Remove);
            }
            internal void Validate(Part part, Transform model)
            {
                ExportPlan fresh = CreatePlan(part, model, UseOriginalConfig);
                // Parsing the raw file creates new objects every time. Check the
                // original file contents, not ConfigNode object identity, in that mode.
                if (UseOriginalConfig && (!string.Equals(fresh.OriginalConfigPath, OriginalConfigPath, StringComparison.Ordinal) ||
                    !string.Equals(fresh.OriginalFileText, OriginalFileText, StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException("The original config file changed. Close and reopen the export dialog.");
                }

                if (!UseOriginalConfig && fresh.Source != Source)
                {
                    throw new InvalidOperationException("The loaded config changed. Close and reopen the export dialog.");
                }

                if (fresh.Modules.Count != Modules.Count || fresh.HasEffects != HasEffects ||
                    !string.Equals(string.Join("\n", fresh.UnsupportedSections.ToArray()), string.Join("\n", UnsupportedSections.ToArray()), StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The part changed. Close and reopen the export dialog.");
                }

                for (int i = 0; i < Modules.Count; ++i)
                {
                    if ((!UseOriginalConfig && fresh.Modules[i].Config != Modules[i].Config) || fresh.Modules[i].Live != Modules[i].Live || fresh.Modules[i].Reason != Modules[i].Reason || fresh.Modules[i].Label != Modules[i].Label)
                    {
                        throw new InvalidOperationException("The part modules changed. Close and reopen the export dialog.");
                    }
                }

                string reason = BlockReason;
                if (reason != null)
                {
                    throw new InvalidOperationException(reason);
                }
            }
        }

        internal static ExportPlan CreatePlan(Part part, Transform model, bool useOriginalConfig = false)
        {
            if (part == null || part.partInfo == null || part.partInfo.partConfig == null || model == null)
            {
                throw new InvalidOperationException("Original part config or model is unavailable.");
            }

            ExportPlan plan = new ExportPlan { SourceName = part.partInfo.name, UseOriginalConfig = useOriginalConfig };
            if (useOriginalConfig)
            {
                OriginalPartConfig originalConfig = PartConfigLoader.LoadOriginal(part);
                plan.Source = originalConfig.Config;
                plan.OriginalConfigPath = originalConfig.FilePath;
                plan.OriginalFileText = originalConfig.FileText;
            }
            else
            {
                plan.Source = part.partInfo.partConfig;
            }

            HashSet<PartModule> used = new HashSet<PartModule>();
            Dictionary<string, int> ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            ConfigNode source = plan.Source;
            foreach (ConfigNode original in source.GetNodes("MODULE"))
            {
                string type = original.GetValue("name") ?? "";
                if (PartExportPolicy.IsBaked(type))
                {
                    continue;
                }

                if (useOriginalConfig)
                {
                    // Keep literal original module definitions. Do not offer removals,
                    // require a live match, or copy patched live module values.
                    AddChoice(plan, ordinals, type, original, null, null);
                    continue;
                }
                PartModule match = null;
                foreach (PartModule m in part.Modules)
                {
                    if (m != null && m.moduleName == type && !used.Contains(m))
                    {
                        match = m;
                        break;
                    }
                }

                if (match != null)
                {
                    used.Add(match);
                }

                string reason = !PartExportPolicy.IsPassive(type) ? "Unsupported functional module: " + type :
                    match == null ? "Configured module is absent from the live part." : null;
                AddChoice(plan, ordinals, type, original, match, reason);
            }
            if (!useOriginalConfig)
            {
                foreach (PartModule m in part.Modules)
                {
                    if (m != null && !PartExportPolicy.IsBaked(m.moduleName) && !used.Contains(m))
                    {
                        AddChoice(plan, ordinals, m.moduleName ?? "", null, m,
                            "Unmapped live module (no matching loaded config).");
                    }
                }
            }

            foreach (ConfigNode child in source.nodes)
            {
                if (child.name != "MODEL" && child.name != "MODULE" && child.name != "RESOURCE" &&
                    child.name != "INTERNAL" && child.name != "DRAG_CUBE" && child.name != "NODE" && child.name != "TWEAKSCALEEXPONENTS" &&
                    !IsExcludedExportModule(child))
                {
                    plan.UnsupportedSections.Add(child.name);
                }
            }

            plan.HasEffects = HasModelEffects(part, model);
            return plan;
        }
        private static void AddChoice(ExportPlan plan, Dictionary<string, int> ordinals, string type, ConfigNode cfg, PartModule live, string reason)
        {
            int index;
            ordinals.TryGetValue(type, out index);
            ordinals[type] = ++index;
            plan.Modules.Add(new ModuleChoice { Config = cfg, Live = live, Label = (type.Length == 0 ? "(unnamed MODULE)" : type) + " #" + index, Reason = reason, Remove = reason != null });
        }
        private static bool HasModelEffects(Part part, Transform t)
        {
            if (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null || t.GetComponent<Light>() != null || t.GetComponent<ParticleSystem>() != null)
            {
                return true;
            }

            foreach (Transform child in t)
            {
                if (child.gameObject.activeSelf && child.GetComponentInParent<Part>() == part && HasModelEffects(part, child))
                {
                    return true;
                }
            }

            return false;
        }
        internal static string Export(Part part, Transform model, string name, ExportPlan plan, double mass, double dryCost, FaceMorphSupport morph, string editedConfig = null, string editBaseline = null)
        {
            string error = NameError(name);
            if (error != null)
            {
                throw new ArgumentException(error);
            }

            if (model == null || !model.gameObject.activeInHierarchy)
            {
                throw new InvalidOperationException("The model is not active in the editor.");
            }

            if (part.partInfo == null || part.partInfo.partConfig == null)
            {
                throw new InvalidOperationException("Original PART config is unavailable.");
            }

            plan.Validate(part, model);
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            string parent = ParentFor(PartExportKind.Sculpted);
            if (NameInUse(name, parent))
            {
                throw new IOException("A loaded part or export folder already has that name. Choose another name.");
            }

            string destination = Path.Combine(parent, name);
            string configText = BuildConfigText(part, name, plan, mass, dryCost);
            string displayTitle = ResolveDisplayText(ReadPartDisplayField(editedConfig ?? configText, "title") ?? name);
            string displayDescription = ResolveDisplayText(ReadPartDisplayField(editedConfig ?? configText, "description"));
            if (editedConfig != null)
            {
                if (!string.Equals(configText, editBaseline, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                }

                MorphedPartValidator.Validate(editedConfig, name);
                configText = editedConfig;
                configText = EnsureExportOrganizer(configText);
            }
            Directory.CreateDirectory(parent);
            // Stage outside GameData; never expose a half-written part to the loader.
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorExport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                StaticMuWriter writer = new StaticMuWriter(part, gameData, temporary, plan.FreezeEffects, false, morph);
                writer.Save(model, Path.Combine(temporary, "model.mu"), name);
                string configPath = Path.Combine(temporary, "part.cfg");
                WriteLocalizedPartConfig(temporary, name, configText, displayTitle, displayDescription);
                var fuelTanks = ApplySavedSculptedFuel(part, BuildConfig(part, name, plan, mass, dryCost), name);
                if (fuelTanks.Length > 0)
                {
                    StringBuilder fuelText = new StringBuilder();
                    foreach (ConfigNode tank in fuelTanks)
                    {
                        WriteConfigNode(fuelText, tank, 0);
                    }

                    File.WriteAllText(Path.Combine(temporary, "FuelTankTypes.cfg"), fuelText.ToString(), new UTF8Encoding(false));
                }
                if (!File.Exists(configPath) || new FileInfo(configPath).Length == 0)
                {
                    throw new IOException("Config file was not saved.");
                }

                Directory.Move(temporary, destination);
                return destination;
            }
            finally
            {
                if (Directory.Exists(temporary))
                {
                    Directory.Delete(temporary, true);
                }
            }
        }
        internal static string BuildGeneratedConfigText(GeneratedPrimitive primitive, string name, GeneratedFuelConfig fuelConfig = null)
        {
            string error = NameError(name);
            if (error != null)
            {
                throw new ArgumentException(error);
            }

            ConfigNode cfg = new ConfigNode("PART");
            cfg.AddValue("name", name);
            cfg.AddValue("module", "Part");
            cfg.AddValue("title", name);
            cfg.AddValue("author", "PartSculptor");
            cfg.AddValue("manufacturer", "PartSculptor");
            cfg.AddValue("description", "Procedurally generated structural part.");
            cfg.AddValue("category", "Structural");
            cfg.AddValue("subcategory", "0");
            cfg.AddValue("TechRequired", "start");
            cfg.AddValue("entryCost", "0");
            cfg.AddValue("scale", "1");
            cfg.AddValue("rescaleFactor", "1");
            // Suggested structural mass and price only; editable in the config preview.
            double volume = primitive.MaterialVolume, mass = Math.Max(.001, volume * .1);
            cfg.AddValue("mass", Number(mass));
            cfg.AddValue("cost", Number(Math.Max(1, volume * 100)));
            cfg.AddValue("crashTolerance", "8");
            cfg.AddValue("maxTemp", "1200");
            cfg.AddValue("breakingForce", "50");
            cfg.AddValue("breakingTorque", "50");
            cfg.AddValue("attachRules", "1,1,1,1,0");
            cfg.AddValue("bulkheadProfiles", "size" + Mathf.Clamp(Mathf.RoundToInt(primitive.Diameter / 1.25f), 0, 4));
            int topSize = Mathf.Clamp(Mathf.RoundToInt(primitive.TopDiameter / 1.25f), 0, 4);
            int bottomSize = Mathf.Clamp(Mathf.RoundToInt(primitive.BottomDiameter / 1.25f), 0, 4);
            if (primitive.Leaves.Count == 0)
            {
                cfg.AddValue("node_stack_top", Vector(primitive.TopNode) + ", " + Vector(primitive.TopNormal) + ", " + topSize);
                cfg.AddValue("node_stack_bottom", Vector(primitive.BottomNode) + ", " + Vector(primitive.BottomNormal) + ", " + bottomSize);
            }
            cfg.AddValue("node_attach", Vector(primitive.SurfacePoint) + ", " + Vector(-primitive.SurfaceNormal) + ", 0");
            if (primitive.Leaves.Count > 0)
            {
                cfg.SetValue("attachRules", "0,1,0,0,0", true);
                cfg.SetValue("description", "Procedurally generated hinged door. Moving petals are not attachment points. Requires PartSculptor.", true);
                var door = cfg.AddNode("MODULE");
                door.AddValue("name", "ModulePartSculptorDoor");
                List<string> axes = new List<string>();
                foreach (var leaf in primitive.Leaves)
                {
                    axes.Add(Vector(leaf.Axis));
                }

                door.AddValue("hingeAxes", string.Join("|", axes.ToArray()));
                door.AddValue("openingAngle", Number(primitive.DoorAngle));
                door.AddValue("openingSpeed", Number(primitive.DoorSpeed));
            }
            cfg.AddNode("MODEL").AddValue("model", ExportDirectory + "/" + name + "/model");
            fuelConfig?.Append(cfg, primitive);
            // Explicit module: live compilation does not run ModuleManager.
            cfg.AddNode("MODULE").AddValue("name", "ModulePartSculptor");
            RemoveExcludedExportModules(cfg);
            AddExportOrganizer(cfg);
            StringBuilder text = new StringBuilder();
            WriteConfigNode(text, cfg, 0);
            return text.ToString();
        }
        internal static string ExportGenerated(GeneratedPrimitive primitive, string name, string cfg)
        {
            GeneratedPartValidator.Validate(cfg, name);
            string parent = ParentFor(PartExportKind.Generated);
            return NameError(name) != null || NameInUse(name, parent)
                ? throw new IOException("Choose a valid unused part name.")
                : SaveGeneratedAssets(primitive, name, EnsureExportOrganizer(cfg), parent, ResolveDisplayText(ReadPartDisplayField(cfg, "title") ?? name), ResolveDisplayText(ReadPartDisplayField(cfg, "description")));
        }
        internal static string SaveGeneratedEditorPart(GeneratedPrimitive primitive, string name, string cfg)
        {
            // Validate the preview as edited, then change only the generated MODEL URL
            // for the persistent editor-part backing files. No explicit export is made.
            GeneratedPartValidator.Validate(cfg, name);
            string parent = ParentFor(PartExportKind.Generated, editorPlacement: true);
            if (NameError(name) != null || NameInUse(name, parent))
            {
                throw new IOException("Choose a valid unused part name.");
            }

            ConfigNode root = ConfigNode.Parse(cfg);
            ConfigNode part = root.name == "PART" ? root : root.GetNode("PART");
            part.GetNode("MODEL").SetValue("model", GeneratedPartsDirectory + "/" + name + "/model", true);
            RemoveExcludedExportModules(part);
            AddExportOrganizer(part);
            StringBuilder text = new StringBuilder();
            WriteConfigNode(text, part, 0);
            return SaveGeneratedAssets(primitive, name, text.ToString(), parent, ResolveDisplayText(ReadPartDisplayField(cfg, "title") ?? name), ResolveDisplayText(ReadPartDisplayField(cfg, "description")));
        }
        private static string SaveGeneratedAssets(GeneratedPrimitive primitive, string name, string cfg, string parent, string title, string description)
        {
            string destination = Path.Combine(parent, name);
            Directory.CreateDirectory(parent);
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorExport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                StaticMuWriter.SaveGenerated(primitive, Path.Combine(temporary, "model.mu"), name);
                WriteLocalizedPartConfig(temporary, name, cfg, title, description);
                Directory.Move(temporary, destination);
                return destination;
            }
            finally
            {
                if (Directory.Exists(temporary))
                {
                    Directory.Delete(temporary, true);
                }
            }
        }
        internal static string ExportFuelConfiguredPart(Part source, string fuelBlocks)
        {
            if (source == null || source.partInfo == null || source.partInfo.partConfig == null)
            {
                throw new InvalidOperationException("The loaded PART configuration is unavailable.");
            }

            string parent = ParentFor(PartExportKind.FuelConfigured);
            string name = SuggestName(source.partInfo.name, PartExportKind.FuelConfigured);
            ConfigNode cfg = Copy(source.partInfo.partConfig, "PART");
            cfg.SetValue("name", name, true);
            cfg.SetValue("title", source.partInfo.title + " (Fuel Config)", true);
            // Legacy mesh paths are relative to the original cfg. Convert to a GameData
            // MODEL URL, so moving the config does not change which asset is loaded.
            if (cfg.GetNodes("MODEL").Length == 0)
            {
                string mesh = cfg.GetValue("mesh");
                if (string.IsNullOrEmpty(mesh) || !string.Equals(Path.GetExtension(mesh), ".mu", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Cannot resolve the source model. Export a morphed part instead.");
                }

                string original = source.GetPartGameDataFilePath();
                string directory = Path.GetDirectoryName(original) ?? "";
                string asset = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData", directory, mesh));
                string data = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!asset.StartsWith(data, StringComparison.OrdinalIgnoreCase) || !File.Exists(asset))
                {
                    throw new IOException("The original model file could not be resolved: " + mesh);
                }

                string url = asset.Substring(data.Length).Replace('\\', '/');
                cfg.AddNode("MODEL").AddValue("model", url.Substring(0, url.Length - 3));
            }
            while (cfg.HasValue("mesh"))
            {
                cfg.RemoveValue("mesh");
            }

            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
            {
                if (module.GetValue("name") == "ModulePartSculptor")
                {
                    cfg.RemoveNode(module);
                }
            }

            var tanks = FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, fuelBlocks, name);
            StringBuilder text = new StringBuilder();
            WriteConfigNode(text, cfg, 0);
            foreach (ConfigNode tank in tanks)
            {
                WriteConfigNode(text, tank, 0);
            }

            Directory.CreateDirectory(parent);
            string destination = Path.Combine(parent, name);
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorFuelExport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                WriteLocalizedPartConfig(temporary, name, text.ToString(), source.partInfo.title + " (Fuel Config)", null);
                Directory.Move(temporary, destination);
                return Path.Combine(destination, "part.cfg");
            }
            finally
            {
                if (Directory.Exists(temporary))
                {
                    Directory.Delete(temporary, true);
                }
            }
        }

        private static ConfigNode[] ApplySavedSculptedFuel(Part part, ConfigNode cfg, string name)
        {
            var owner = part.FindModuleImplementing<ModulePartSculptor>();
            if (owner == null || string.IsNullOrEmpty(owner.sculptedFuelBlocks))
            {
                return new ConfigNode[0];
            }

            string serialized = Encoding.UTF8.GetString(Convert.FromBase64String(owner.sculptedFuelBlocks));
            return FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, serialized, name);
        }

        internal static string BuildConfigText(Part part, string name, ExportPlan plan, double mass, double dryCost)
        {
            string error = NameError(name);
            if (error != null)
            {
                throw new ArgumentException(error);
            }

            StringBuilder text = new StringBuilder();
            ConfigNode cfg = BuildConfig(part, name, plan, mass, dryCost);
            // The preview is a single PART; its B9 tank types are written in a companion file.
            ApplySavedSculptedFuel(part, cfg, name);
            WriteConfigNode(text, cfg, 0);
            return text.ToString();
        }
        private static bool IsExcludedExportModule(ConfigNode node)
        {
            return (node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal)) &&
                node.GetValues("name").Any(PartExportPolicy.ShouldOmit);
        }
        private static bool RemoveExcludedExportModules(ConfigNode cfg)
        {
            // Take a snapshot so repeated and conditional MODULE nodes can all be removed safely.
            ConfigNode[] excluded = cfg.nodes.Cast<ConfigNode>().Where(IsExcludedExportModule).ToArray();
            foreach (ConfigNode module in excluded)
            {
                cfg.RemoveNode(module);
            }

            return excluded.Length != 0;
        }
        internal static string StripExcludedExportModules(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (!RemoveExcludedExportModules(cfg))
            {
                return text;
            }

            StringBuilder result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        // Keep module policy in the exporter. Normalize edited text in one parse
        // so an unchanged configuration can retain its comments and formatting.
        private static string EnsureExportOrganizer(string text)
        {
            return PartExportLocalization.EnsureExportOrganizer(text, RemoveExcludedExportModules);
        }
        private static void CopyLiveNumbers(ConfigNode source, ConfigNode dest, object live, bool partFields = false)
        {
            // Only numeric/vector values already declared in the original config;
            // never copy a PartModule's saved runtime state (events, crew, staging, etc.).
            foreach (ConfigNode.Value v in source.values)
            {
                if (partFields && SkipValue(v.name))
                {
                    continue;
                }

                double original;
                Vector3 originalVector;
                bool numeric = double.TryParse(v.value, NumberStyles.Float, CultureInfo.InvariantCulture, out original);
                bool vector = B9PartSwitchSupport.TryReadNodeVector(v.value, out originalVector);
                if (!numeric && !vector)
                {
                    continue;
                }

                var member = ExponentBinding.FindMember(live.GetType(), v.name);
                if (member == null)
                {
                    continue;
                }

                object value = ExponentBinding.Read(member, live);
                double number;
                if (numeric && ExponentBinding.Number(value, out number))
                {
                    dest.SetValue(v.name, Number(number), true);
                }
                else if (vector && value is Vector3)
                {
                    dest.SetValue(v.name, Vector((Vector3)value), true);
                }
            }
        }
        private static ConfigNode BuildConfig(Part part, string name, ExportPlan plan, double mass, double dryCost)
        {
            ConfigNode source = plan.Source;
            ConfigNode cfg = new ConfigNode("PART");
            foreach (ConfigNode.Value v in source.values)
            {
                if (!SkipValue(v.name))
                {
                    cfg.AddValue(v.name, v.value);
                }
            }
            // In original mode these fields must come from disk, not patched runtime values.
            // Geometry and explicitly baked additive properties below still use the live part.
            if (!plan.UseOriginalConfig)
            {
                CopyLiveNumbers(source, cfg, part, true);
            }

            cfg.AddValue("name", name);
            cfg.AddValue("title", name);
            cfg.AddValue("scale", "1");
            cfg.AddValue("rescaleFactor", "1");
            cfg.AddValue("mass", Number(mass));
            if (mass <= 0)
            {
                throw new InvalidOperationException("Exported dry mass must be positive.");
            }

            cfg.AddValue("CrewCapacity", part.CrewCapacity.ToString(CultureInfo.InvariantCulture));
            cfg.AddValue("CoMOffset", Vector(part.CoMOffset));
            cfg.AddValue("CoLOffset", Vector(part.CoLOffset));
            cfg.AddValue("CoPOffset", Vector(part.CoPOffset));

            cfg.AddNode("MODEL").AddValue("model", ExportDirectory + "/" + name + "/model");
            // Do not copy stale DRAG_CUBE or MODEL, NODE, variant, or sculpting records.
            // Rebuild ordinary stack and surface nodes from their current part-local geometry.
            foreach (AttachNode node in part.attachNodes)
            {
                if (node != null && node != part.srfAttachNode)
                {
                    AddNode(cfg, source, "node_stack_" + node.id, node);
                }
            }

            if (part.srfAttachNode != null)
            {
                AddNode(cfg, source, "node_attach", part.srfAttachNode);
            }

            double cost = dryCost;
            foreach (PartResource r in part.Resources)
            {
                if (r == null || r.info == null)
                {
                    continue;
                }

                ConfigNode resource = null;
                foreach (ConfigNode candidate in source.GetNodes("RESOURCE"))
                {
                    if (candidate.GetValue("name") == r.resourceName)
                    {
                        resource = Copy(candidate);
                        break;
                    }
                }

                if (resource == null)
                {
                    resource = new ConfigNode("RESOURCE");
                }

                resource.SetValue("name", r.resourceName, true);
                resource.SetValue("amount", Number(r.amount), true);
                resource.SetValue("maxAmount", Number(r.maxAmount), true);
                resource.SetValue("flowState", r.flowState.ToString(), true);
                cfg.AddNode(resource);
                cost += r.amount * r.info.unitCost;
            }
            cfg.AddValue("cost", Number(Math.Max(0, cost)));
            // Each configured module is matched by occurrence; only checked rows are omitted.
            foreach (ModuleChoice choice in plan.Modules)
            {
                if (plan.UseOriginalConfig)
                {
                    cfg.AddNode(Copy(choice.Config));
                    continue;
                }
                if (choice.Remove)
                {
                    continue;
                }

                if (choice.Required || choice.Config == null || choice.Live == null)
                {
                    throw new InvalidOperationException("Unsupported module retained: " + choice.Label);
                }

                ConfigNode copy = Copy(choice.Config);
                CopyLiveNumbers(choice.Config, copy, choice.Live);
                cfg.AddNode(copy);
            }
            if (!plan.RemoveIVA)
            {
                foreach (ConfigNode iva in source.GetNodes("INTERNAL"))
                {
                    cfg.AddNode(Copy(iva));
                }
            }

            RemoveExcludedExportModules(cfg);
            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }
        private static void AddNode(ConfigNode cfg, ConfigNode source, string key, AttachNode node)
        {
            if (node == null)
            {
                return;
            }

            if (!ValidAttachmentId(key))
            {
                throw new InvalidOperationException("Unsupported attachment node ID: " + key);
            }

            string text = Vector(node.position) + ", " + Vector(node.orientation) + ", " + node.size.ToString(CultureInfo.InvariantCulture);
            // Preserve optional attach-method/crossfeed/rigid flags from legacy node syntax.
            string original = source.GetValue(key);
            if (original != null)
            {
                string[] fields = original.Split(',');
                for (int i = 7; i < fields.Length; ++i)
                {
                    text += ", " + fields[i].Trim();
                }
            }
            cfg.AddValue(key, text);
        }
    }
}
