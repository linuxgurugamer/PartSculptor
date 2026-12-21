// Compatibility checks and validation of generated or edited definitions.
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
        private static string WeldNameError()
        {
            string syntax = PartExportPaths.NameError(session.PartName);
            if (syntax != null)
            {
                return syntax;
            }

            float now = Time.realtimeSinceStartup;
            // Syntax feedback is immediate. The plan is stale during typing, so
            // defer catalog and directory scans until the same quiet period ends.
            if (weldTextRevision == session.Revision && now < weldTextDeadline && session.Plan != null &&
                session.Plan.State == WeldPlanState.Stale)
            {
                return null;
            }

            if (checkedWeldName != session.PartName || (Event.current.type == EventType.Layout && now >= nextWeldNameCheck))
            {
                checkedWeldName = session.PartName;
                nextWeldNameCheck = now + 1f;
                try
                {
                    checkedWeldNameError = PartExportPaths.WeldNameInUse(session.PartName) ? "A loaded part or export folder already has that name." : null;
                }
                catch (Exception ex) { checkedWeldNameError = "Cannot check part name: " + ex.Message; }
            }
            return checkedWeldNameError;
        }

        private static void ValidateWeldWarning()
        {
            if (!HasWeldIntroAcknowledgment())
            {
                throw new InvalidOperationException("Acknowledge the experimental welding notice before continuing.");
            }
            // UI caches are never trusted for action-time validation. PrepareWeld
            // independently checks live eligibility and connectivity as well.
            if (!RemoveWeldIVAAndCrew)
            {
                int revision = session.Revision;
                RefreshWeldHatches();
                if (revision != session.Revision)
                {
                    throw new InvalidOperationException("Available hatches changed. Review the hatch selection before continuing.");
                }
            }
            var selectedParts = SelectedWeldParts();
            if (session.UseOriginalConfig && (WeldedPartExporter.ReStockInstalled || selectedParts.Any(WeldedPartExporter.UsesReStockWeldModel)))
            {
                RefreshWeldConfigRequirement();
                RefreshWeldModuleWarnings();
                throw new InvalidOperationException("ReStock installation or model detected. After ModuleManager patches is now required; review the updated weld before continuing.");
            }
            if (!session.RemoveFunctionality && !session.KeepSeparators && selectedParts.Any(p => WeldedPartExporter.HasWeldWheel(p, WeldExclusions)))
            {
                throw new InvalidOperationException(WeldedPartExporter.WeldWheelError);
            }

            string controlSurfaceError = session.RemoveFunctionality ? null : WeldedPartExporter.WeldControlSurfaceSelectionError(selectedParts, WeldExclusions);
            if (controlSurfaceError != null)
            {
                throw new InvalidOperationException(controlSurfaceError);
            }
            // Recheck disk independently of the UI snapshot, sharing that fresh
            // read between the two warning passes.
            WeldConfigCache actionConfigs = new WeldConfigCache();
            SortedSet<string> liveUnmappedModules = new SortedSet<string>(StringComparer.Ordinal);
            var liveFeatures = WeldedPartExporter.GetWeldFeatures(selectedParts, removeFunctionality: session.RemoveFunctionality,
                useOriginalConfig: session.UseOriginalConfig, unmappedModules: liveUnmappedModules, keepIVAAndCrew: session.KeepIVAAndCrew, removeWheelModules: session.KeepSeparators, ignores: WeldExclusions, configsCache: actionConfigs);
            if (liveFeatures != weldFeatures || !liveUnmappedModules.SetEquals(weldUnmappedModules))
            {
                confirmWeldWarning = false;
                weldCacheDirty = true;
                throw new InvalidOperationException("Selected part functionality changed. Review the updated weld warning before continuing.");
            }
            List<string> experimental = new List<string>();
            string liveModuleWarnings = WeldedPartExporter.GetWeldModuleWarnings(selectedParts, session.UseOriginalConfig, session.RemoveFunctionality, experimentalWarnings: experimental, removeWheelModules: session.KeepSeparators, ignores: WeldExclusions, configsCache: actionConfigs);
            string liveExperimentalWarnings = string.Join("\n", experimental.ToArray());
            if (!string.Equals(liveModuleWarnings, weldModuleWarnings, StringComparison.Ordinal) ||
                !string.Equals(liveExperimentalWarnings, weldExperimentalModuleWarnings, StringComparison.Ordinal))
            {
                confirmWeldWarning = false;
                weldCacheDirty = true;
                throw new InvalidOperationException("Selected part module warnings changed. Review the updated weld warning before continuing.");
            }
            if ((session.UseOriginalConfig || liveFeatures != WeldFeatures.None || !string.IsNullOrEmpty(liveModuleWarnings) || !string.IsNullOrEmpty(liveExperimentalWarnings)) && !confirmWeldWarning)
            {
                throw new InvalidOperationException("Acknowledge the weld warning before continuing.");
            }
        }
    }

    internal static partial class WeldedPartExporter
    {
        internal static void ValidateWeldCompoundConfig(ConfigNode cfg)
        {
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldCompoundModule)))
            {
                throw new InvalidOperationException("Compound modules cannot be retained in welded parts; include their geometry for show only.");
            }
        }
        internal static void ValidateWeldCompoundConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ValidateWeldCompoundConfig(root.name == "PART" ? root : root.GetNode("PART"));
        }

        // ReStock can be installed without an assembly. Check both the standard
        // GameData folder and loaded plugin identities, case-insensitively.
        // The loaded mod set is fixed until KSP restarts.
        private static bool? reStockInstalled, freeIVAInstalled;
        internal static bool ReStockInstalled
        {
            get
            {
                if (!reStockInstalled.HasValue)
                {
                    reStockInstalled = WeldModInstalled("ReStock");
                }

                return reStockInstalled.Value;
            }
        }
        internal static bool FreeIVAInstalled
        {
            get
            {
                if (!freeIVAInstalled.HasValue)
                {
                    freeIVAInstalled = WeldModInstalled("FreeIVA");
                }

                return freeIVAInstalled.Value;
            }
        }
        private static bool WeldModInstalled(string modName)
        {
            foreach (var loaded in AssemblyLoader.loadedAssemblies)
            {
                if (loaded.assembly != null && string.Equals(loaded.assembly.GetName().Name, modName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(loaded.url) && loaded.url.Split('/', '\\').Any(segment => string.Equals(segment, modName, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            string gameData = Path.Combine(KSPUtil.ApplicationRootPath, "GameData");
            try
            {
                return Directory.GetDirectories(gameData).Any(folder => string.Equals(Path.GetFileName(folder), modName, StringComparison.OrdinalIgnoreCase));
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        private static bool IsReStockModelPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string normalized = path.Trim().Replace('\\', '/').TrimStart('/');
            if (normalized.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring("GameData/".Length);
            }

            return normalized.StartsWith("ReStock/", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool UsesReStockWeldModel(Part part)
        {
            if (part == null)
            {
                return false;
            }

            ConfigNode config = part.partInfo?.partConfig;
            // The loaded MODEL path is authoritative for ModuleManager model replacements.
            if (config != null && config.GetNodes("MODEL").Any(node => IsReStockModelPath(node.GetValue("model"))))
            {
                return true;
            }
            // KSP also names instantiated model roots after their asset paths.
            // Check only immediate model children, not arbitrary mesh/transform names.
            Transform model = part.transform.Find("model");
            if (model != null)
            {
                for (int i = 0; i < model.childCount; ++i)
                {
                    if (IsReStockModelPath(model.GetChild(i).name))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool CanFreezeWeldSolar(ModuleDeployableSolarPanel panel)
        {
            return panel != null && panel.GetType() == typeof(ModuleDeployableSolarPanel) &&
                (!string.IsNullOrWhiteSpace(panel.animationName) || HasConfiguredSolarAnimation(panel));
        }
        private static bool HasConfiguredSolarAnimation(ModuleDeployableSolarPanel panel)
        {
            Part p = panel.part;
            if (p == null || p.partInfo == null || p.partInfo.partConfig == null || p.Modules == null)
            {
                return false;
            }

            var live = p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>().ToArray();
            var configs = WeldConfigModules(p.partInfo.partConfig).Where(m => m.GetValue("name") == "ModuleDeployableSolarPanel").ToArray();
            int index = Array.IndexOf(live, panel);
            return live.Length == configs.Length && index >= 0 && !string.IsNullOrWhiteSpace(configs[index].GetValue("animationName"));
        }
        internal static bool HasAnimatedWeldSolar(Part p)
        {
            if (p == null)
            {
                return false;
            }
            // Discovery is deliberately broader than conversion eligibility. Show unsupported
            // controller types as disabled rows rather than silently hiding deployable panels.
            if (p.Modules != null && p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>()
                .Any(panel => !string.IsNullOrWhiteSpace(panel.animationName) || HasConfiguredSolarAnimation(panel)))
            {
                return true;
            }

            ConfigNode cfg = p.partInfo?.partConfig;
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValue("name") == "ModuleDeployableSolarPanel" && !string.IsNullOrWhiteSpace(m.GetValue("animationName")));
        }
        private static bool FrozenSolarConfig(Part p, ConfigNode module, bool freezeSolar)
        {
            return freezeSolar && module.GetValue("name") == "ModuleDeployableSolarPanel" && p != null && p.Modules != null &&
                p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>().Any(CanFreezeWeldSolar);
        }
        internal static string FrozenSolarError(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || p.Modules == null || HasWeldCompound(p) || HasWeldVisualOnlyPart(p) || !HasAnimatedWeldSolar(p))
            {
                return null;
            }

            foreach (var panel in WeldInstanceLiveModules(p, ignores).OfType<ModuleDeployableSolarPanel>().Where(CanFreezeWeldSolar))
            {
                // Stock deployState is the authoritative deployment state, not a guessed mesh pose.
                if (!string.Equals(panel.deployState.ToString(), "EXTENDED", StringComparison.OrdinalIgnoreCase))
                {
                    return "Fully extend solar panel before welding: " + p.partInfo.title;
                }
            }
            return null;
        }

        // Wheel controllers depend on native wheel colliders, suspension and deployment
        // bindings that the static MU export does not reconstruct. Do not emit them.
        internal const string WeldWheelError = "Functional wheel and landing-leg welding is not supported. Keep wheels and landing legs separate, or enable Include engine plates, decouplers, seperators, wheels and landing gear without functionality or either Remove functional modules option (no working wheels or landing legs).";
        private static bool HasWeldWheelConfig(ConfigNode cfg)
        {
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(ModulePartSculptor.IsWheelModuleName));
        }
        private static bool IsWeldWheelModule(PartModule module)
        {
            if (module == null)
            {
                return false;
            }

            if (ModulePartSculptor.IsWheelModuleName(module.moduleName))
            {
                return true;
            }

            for (Type type = module.GetType(); type != null; type = type.BaseType)
            {
                if (ModulePartSculptor.IsWheelModuleName(type.Name))
                {
                    return true;
                }
            }

            return false;
        }
        private static bool IsWeldWheelDefinition(Part part, ConfigNode definition)
        {
            if (definition.GetValues("name").Any(ModulePartSculptor.IsWheelModuleName))
            {
                return true;
            }

            string name = definition.GetValue("name");
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            Part prefab = part.partInfo?.partPrefab;
            return new[] { part, prefab }.Any(p => p != null && p.Modules != null &&
                p.Modules.Cast<PartModule>().Any(m => m != null && m.moduleName == name && IsWeldWheelModule(m)));
        }
        internal static void ValidateWeldWheelDefinitions(string text, IEnumerable<Part> parts)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ValidateWeldWheelConfig(cfg);
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (Part part in parts)
            {
                foreach (Part p in new[] { part, part.partInfo?.partPrefab })
                {
                    if (p != null && p.Modules != null)
                    {
                        foreach (PartModule module in p.Modules)
                        {
                            if (IsWeldWheelModule(module))
                            {
                                names.Add(module.moduleName);
                            }
                        }
                    }
                }
            }

            if (WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(names.Contains)))
            {
                throw new InvalidOperationException(WeldWheelError);
            }
        }
        private static bool HasWeldWheelModules(Part p)
        {
            if (p == null || p.Modules == null)
            {
                return false;
            }

            foreach (PartModule module in p.Modules)
            {
                if (module == null)
                {
                    continue;
                }

                if (ModulePartSculptor.IsWheelModuleName(module.moduleName))
                {
                    return true;
                }

                for (Type type = module.GetType(); type != null; type = type.BaseType)
                {
                    if (ModulePartSculptor.IsWheelModuleName(type.Name))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        internal static bool HasWeldWheel(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p) || HasWeldVisualOnlyPart(p))
            {
                return false;
            }

            if (ignores != null)
            {
                if (WeldInstanceLiveModules(p, ignores).Any(IsWeldWheelModule))
                {
                    return true;
                }

                if (p.partInfo == null)
                {
                    return false;
                }

                Part prefab = p.partInfo.partPrefab;
                return (prefab != null && prefab.Modules != null && WeldInstanceSlots(prefab.Modules.Cast<PartModule>().Where(m => m != null), m => m.moduleName)
                    .Any(pair => !ignores.Omits(p, pair.Key) && !PartSculptorWhiteBlacklist.IgnoreModule(pair.Value.moduleName) && IsWeldWheelModule(pair.Value))) ||
                    ActiveWeldModules(p, p.partInfo.partConfig, ignores).Any(m => IsWeldWheelDefinition(p, m));
            }
            return HasWeldWheelModules(p) || (p.partInfo != null &&
                (HasWeldWheelModules(p.partInfo.partPrefab) || HasWeldWheelConfig(p.partInfo.partConfig)));
        }
        internal static void ValidateWeldWheelConfig(ConfigNode cfg)
        {
            if (HasWeldWheelConfig(cfg))
            {
                throw new InvalidOperationException(WeldWheelError);
            }
        }
        // Stock/RealChute deployment animations and inactive canopy geometry remain unsupported.
        internal static bool IsWeldParachuteModule(string type)
        {
            return type == "ModuleParachute" || type == "RealChuteModule" || type == "RealChuteFAR";
        }
        internal const string WeldParachuteError = "Functional parachute welding is not supported: the exported model does not preserve deployment animations or inactive canopy geometry. Keep parachutes separate, or explicitly select a static snapshot (no working parachute).";
        internal static bool HasWeldParachute(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p) || HasWeldVisualOnlyPart(p))
            {
                return false;
            }

            if (p.Modules != null)
            {
                foreach (PartModule module in WeldInstanceLiveModules(p, ignores))
                {
                    if (module != null && (module is ModuleParachute || IsWeldParachuteModule(module.moduleName)))
                    {
                        return true;
                    }
                }
            }

            ConfigNode cfg = p.partInfo?.partConfig;
            return cfg != null && ActiveWeldModules(p, cfg, ignores).Any(m => m.GetValues("name").Any(IsWeldParachuteModule));
        }
        internal static void ValidateWeldParachuteConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldParachuteModule)))
            {
                throw new InvalidOperationException(WeldParachuteError);
            }
        }
        // Only stock solar controllers with explicit non-tracking configuration are allowed.
        internal const string WeldDeployableError = "Tracking solar panels require the animated solar panel static option and full extension. Other deployable-part controllers are not supported. Non-tracking ModuleDeployableSolarPanel is allowed experimentally. Keep other deployables separate, or choose a static snapshot (no working deployment or solar generation from these modules).";
        private static bool IsWeldNonTrackingSolar(ConfigNode module)
        {
            string[] tracking = module.GetValues("isTracking");
            bool value;
            return module.GetValues("name").Length == 1 && module.GetValue("name") == "ModuleDeployableSolarPanel" &&
                tracking.Length == 1 && bool.TryParse(tracking[0], out value) && !value;
        }
        private static bool IsUnsupportedWeldDeployable(ConfigNode module)
        {
            return module.GetValues("name").Any(IsWeldDeployableModule) && !IsWeldNonTrackingSolar(module);
        }
        private static HashSet<string> weldDeployableModuleNames;
        internal static bool IsWeldDeployableModule(string type)
        {
            if (string.IsNullOrEmpty(type))
            {
                return false;
            }

            if (type.StartsWith("ModuleDeployable", StringComparison.Ordinal))
            {
                return true;
            }
            // Also recognize installed mod subclasses with non-stock names, including
            // in config preview edits. Assemblies are loaded before the editor.
            if (weldDeployableModuleNames == null)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var loaded in AssemblyLoader.loadedAssemblies)
                {
                    if (loaded.assembly == null)
                    {
                        continue;
                    }

                    Type[] types;
                    try
                    {
                        types = loaded.assembly.GetTypes();
                    }
                    catch (System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types; }
                    catch (Exception) { continue; }
                    foreach (Type candidate in types)
                    {
                        if (candidate != null && typeof(ModuleDeployablePart).IsAssignableFrom(candidate))
                        {
                            names.Add(candidate.Name);
                            if (candidate.FullName != null)
                            {
                                names.Add(candidate.FullName);
                            }
                        }
                    }
                }
                weldDeployableModuleNames = names;
            }
            return weldDeployableModuleNames.Contains(type);
        }
        internal static bool HasWeldDeployable(Part p, bool freezeSolar = false, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p) || HasWeldVisualOnlyPart(p))
            {
                return false;
            }

            if (p.Modules != null)
            {
                foreach (PartModule module in WeldInstanceLiveModules(p, ignores))
                {
                    if (module != null && (module is ModuleDeployablePart || IsWeldDeployableModule(module.moduleName)))
                    {
                        ModuleDeployableSolarPanel panel = module as ModuleDeployableSolarPanel;
                        if (panel == null || panel.GetType() != typeof(ModuleDeployableSolarPanel) || (panel.isTracking && !(freezeSolar && CanFreezeWeldSolar(panel))))
                        {
                            return true;
                        }
                    }
                }
            }

            ConfigNode cfg = p.partInfo?.partConfig;
            return cfg != null && ActiveWeldModules(p, cfg, ignores).Any(m => IsUnsupportedWeldDeployable(m) && !FrozenSolarConfig(p, m, freezeSolar));
        }
        internal static bool HasWeldSeparator(Part p)
        {
            return WeldRules.IsSeparator(p);
        }
        // Only Separator participates in the existing include/remove choice.
        internal static bool HasWeldVisualOnlyPart(Part p)
        {
            return HasWeldSeparator(p) || WeldRules.VisualOnlyReason(p) != null;
        }

        internal static void ValidateWeldDecoupleConfig(ConfigNode cfg)
        {
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(WeldRules.IsVisualOnlyModule)))
            {
                throw new InvalidOperationException("A module governed by a VisualOnly rule cannot be retained in a welded part. Check the selected config basis.");
            }
        }
        internal static void ValidateWeldDecoupleConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ValidateWeldDecoupleConfig(root.name == "PART" ? root : root.GetNode("PART"));
        }
        internal static void ValidateWeldDeployableConfig(ConfigNode cfg)
        {
            if (cfg != null && WeldConfigModules(cfg).Any(IsUnsupportedWeldDeployable))
            {
                throw new InvalidOperationException(WeldDeployableError);
            }
        }
        internal static void ValidateWeldDeployableConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ValidateWeldDeployableConfig(root.name == "PART" ? root : root.GetNode("PART"));
        }
        // GlowStripX depends on the original strip's runtime setup. A static MU
        // snapshot does not reconstruct that setup; retaining the controller can
        // throw on every OnGUI call. Do not disable unrelated light modules.
        internal const string WeldGlowStripWarning = "GlowStripX is omitted from welded parts. The exported strip is a visual snapshot; its interactive color, brightness and on/off controls are not retained.";
        private static bool IsWeldGlowStrip(string type)
        {
            return type == "GlowStripX";
        }
        private static bool HasWeldGlowStrip(Part p)
        {
            if (p == null)
            {
                return false;
            }

            if (p.Modules != null)
            {
                foreach (PartModule module in p.Modules)
                {
                    if (module != null && IsWeldGlowStrip(module.moduleName))
                    {
                        return true;
                    }
                }
            }

            ConfigNode cfg = p.partInfo?.partConfig;
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldGlowStrip));
        }
        internal static void ValidateWeldGlowStripConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldGlowStrip)))
            {
                throw new InvalidOperationException(WeldGlowStripWarning + " Remove GlowStripX from the config preview.");
            }
        }

        // Required generated marker modules are not source functionality.
        internal static void ValidateIgnoredWeldModules(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (cfg == null)
            {
                return;
            }

            WeldRules.ValidateLimits(WeldConfigModules(cfg));
            foreach (ConfigNode module in WeldConfigModules(cfg))
            {
                if (module.GetValues("name").Any(n => n != "Welded" && n != "ExcludePartSculptor" && PartSculptorWhiteBlacklist.IgnoreModule(n)))
                {
                    throw new InvalidOperationException("Remove ignored module from the weld config: " + module.GetValue("name"));
                }
            }
        }

        // Compare propulsion configuration, not cosmetic geometry or engine orientation.
        internal static string WeldEngineConfigIdentity(Part part, ConfigNode config, WeldInstanceIgnores ignores = null, bool filtered = false)
        {
            if (part == null || HasWeldCompound(part) || HasWeldVisualOnlyPart(part))
            {
                return null;
            }

            ConfigNode[] modules = config == null ? new ConfigNode[0] : ActiveWeldModules(part, config, filtered ? null : ignores).ToArray();
            List<ModuleEngines> live = new List<ModuleEngines>();
            if (part.Modules != null)
            {
                foreach (PartModule module in WeldInstanceLiveModules(part, ignores))
                {
                    if (module is ModuleEngines engine)
                    {
                        live.Add(engine);
                    }
                }
            }

            if (!modules.Any(IsWeldEngine) && live.Count == 0)
            {
                return null;
            }

            StringBuilder signature = new StringBuilder(part.partInfo != null ? part.partInfo.name : part.name);
            foreach (ConfigNode module in modules.Where(m => IsWeldEngine(m) || m.GetValue("name") == "ModuleGimbal"))
            {
                signature.Append("\n").Append(WeldSignature(module));
            }

            if (config != null)
            {
                foreach (ConfigNode effect in WeldEffectStanzas(config))
                {
                    signature.Append("\n").Append(WeldSignature(effect));
                }
            }

            if (config != null && modules.Any(m => m.GetValue("name") == "ModuleEngines"))
            {
                foreach (ConfigNode.Value value in config.values)
                {
                    if (value.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase) || value.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase))
                    {
                        signature.Append("\nlegacy:").Append(value.name).Append('=').Append(value.value);
                    }
                }
            }
            // Same part definition can have different live propulsion values after scaling/switching.
            foreach (ModuleEngines engine in live)
            {
                signature.Append("\nlive:").Append(engine.GetType().FullName).Append('|')
                    .Append(engine.maxThrust.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(engine.minThrust.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(engine.heatProduction.ToString("R", CultureInfo.InvariantCulture));
            }

            foreach (ModuleEngines engine in live)
            {
                if (engine.propellants != null)
                {
                    foreach (var propellant in engine.propellants)
                    {
                        signature.Append("\npropellant:").Append(propellant.name).Append('|')
                            .Append(propellant.ratio.ToString("R", CultureInfo.InvariantCulture));
                    }
                }
            }

            return signature.ToString();
        }
        private static string WeldEngineMismatch(Part first, Part other)
        {
            return "Cannot weld different engines. Only identical engines may be welded together: " +
                (first.partInfo != null ? first.partInfo.title : first.name) + " and " +
                (other.partInfo != null ? other.partInfo.title : other.name) + ". Deselect the different engine(s).";
        }
        internal static string WeldEngineSelectionError(IEnumerable<Part> parts, WeldInstanceIgnores ignores = null)
        {
            Part first = null;
            string identity = null;
            foreach (Part part in parts)
            {
                if (part == null || part.partInfo == null)
                {
                    continue;
                }

                string current = WeldEngineConfigIdentity(part, part.partInfo.partConfig, ignores);
                if (current == null)
                {
                    continue;
                }

                if (first == null)
                {
                    first = part;
                    identity = current;
                }
                else if (!string.Equals(identity, current, StringComparison.Ordinal))
                {
                    return WeldEngineMismatch(first, part);
                }
            }
            return null;
        }
        private static void ValidateWeldEngineConfigs(List<WeldSource> sources)
        {
            WeldSource first = null;
            string identity = null;
            foreach (WeldSource source in sources)
            {
                string current = WeldEngineConfigIdentity(source.Part, source.Config, source.InstanceIgnores, true);
                if (current == null)
                {
                    continue;
                }

                if (first == null)
                {
                    first = source;
                    identity = current;
                }
                else if (!string.Equals(identity, current, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(WeldEngineMismatch(first.Part, source.Part));
                }
            }
        }

        // Use the same identity for module consolidation and transform partitioning.
        // Distinct configurations of the same engine part must not share thrust/gimbal groups.
        private static void ValidateWeldThrustTransforms(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            foreach (WeldSource source in sources)
            {
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(IsWeldEngine))
                {
                    if (module.name != "MODULE" || WeldBool(module, "nonThrustMotor", false))
                    {
                        continue;
                    }

                    string name = module.GetValue("thrustVectorTransformName");
                    if (string.IsNullOrEmpty(name))
                    {
                        continue; // Leave implicit/custom engine defaults alone.
                    }

                    int count = source.Model.GetComponentsInChildren<Transform>(false).Count(t =>
                        t.name == name && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part);
                    if (count == 0)
                    {
                        throw new InvalidOperationException("Cannot weld " + source.Part.partInfo.name +
                            ": no active model transform named " + name + ". Check the config source and model replacement mods.");
                    }
                }
            }
        }

        // Check the final model plan after all other transform and animation planners.
        private static void ValidateWeldRcsTransforms(List<WeldSource> sources)
        {
            foreach (WeldSource source in sources)
            {
                foreach (var group in source.RcsThrusterCounts)
                {
                    int count = source.Model.GetComponentsInChildren<Transform>(false).Count(t =>
                        t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part &&
                        WeldExportTransformName(source, t) == group.Key) +
                        source.LegacyTransforms.Count(t => t.Name == group.Key);
                    if (count != group.Value)
                    {
                        throw new InvalidOperationException("Cannot preserve RCS thruster group '" + group.Key +
                            "' on " + source.Part.partInfo.title + ": another weld binding changed the nozzle transforms.");
                    }
                }
            }
        }

        internal const string WeldControlSurfaceError = "Only one control surface module is allowed per weld. Deselect parts with additional ModuleControlSurface or ModuleWeldedControlSurface modules.";
        private static bool IsWeldControlSurface(ConfigNode module)
        {
            return module.GetValues("name").Any(WeldRules.IsControlSurfaceName);
        }
        private static int CountWeldControlSurfaceConfig(ConfigNode config)
        {
            return config == null ? 0 : WeldConfigModules(config).Count(IsWeldControlSurface);
        }
        internal static int CountWeldControlSurfaces(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p) || HasWeldVisualOnlyPart(p))
            {
                return 0;
            }

            int live = p.Modules == null ? 0 : WeldInstanceLiveModules(p, ignores).Count(m =>
                m != null && (m is ModuleControlSurface || WeldRules.IsControlSurfaceName(m.moduleName)));
            int configured = ActiveWeldModules(p, p.partInfo?.partConfig, ignores).Count(IsWeldControlSurface);
            // Live and loaded definitions describe the same modules; do not count twice.
            return Math.Max(live, configured);
        }
        internal static string WeldControlSurfaceSelectionError(IEnumerable<Part> parts, WeldInstanceIgnores ignores = null)
        {
            int total = 0;
            foreach (Part p in parts)
            {
                total += CountWeldControlSurfaces(p, ignores);
                if (total > 1)
                {
                    return WeldControlSurfaceError;
                }
            }
            return null;
        }
        internal static void ValidateWeldControlSurfaceConfig(ConfigNode config)
        {
            if (CountWeldControlSurfaceConfig(config) > 1)
            {
                throw new InvalidOperationException(WeldControlSurfaceError);
            }
        }
        private static void ValidateWeldAnimationConfig(string text, List<WeldSource> sources, bool removeFunctionality = false)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ConfigNode[] modules = WeldConfigModules(cfg).ToArray();
            HashSet<string> expected = new HashSet<string>(sources.SelectMany(s => s.OwnedAnimationGroups).Select(g => g.Name), StringComparer.Ordinal);
            var controllers = modules.Where(HasWeldAnimationName).ToArray();
            string[] actual = modules.SelectMany(WeldConfiguredAnimationNames).ToArray();
            if (controllers.Any(m => m.GetValues("animationName").Length != 1) ||
                actual.Length != expected.Count || !expected.SetEquals(actual))
            {
                throw new InvalidOperationException("Weld animation names were changed or removed in the config preview. Reset to generated animation bindings.");
            }
            // Check each pair, not just the global name set: swapping the running
            // and deploy clips or binding one drill to another must be rejected.
            if (!removeFunctionality)
            {
                ResolveWeldDockingIndices(cfg, sources, true);
            }

            foreach (WeldSource source in sources)
            {
                foreach (ConfigNode airlock in source.FixedAirlockCrewModules)
                {
                    string clip = source.AnimationProviders[airlock].Name;
                    var matches = modules.Where(m => IsWeldAnimationModule(m) && m.GetValue("animationName") == clip).ToArray();
                    if (matches.Length != 1 || matches[0].GetValues("CrewCapacity").Length != 1 ||
                        matches[0].GetValue("CrewCapacity") != "0")
                    {
                        throw new InvalidOperationException("Weld airlock dynamic crew capacity must remain zero for '" + clip + "'. Reset to generated airlock bindings.");
                    }
                }
            }

            var animationGroups = modules.Where(IsWeldAnimationGroup).ToArray();
            var expectedGroups = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldAnimationGroup(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => source.MergedDefinitions[m])).ToArray();
            if (animationGroups.Length != expectedGroups.Length || animationGroups.Where((m, i) =>
                WeldGroupAnimationFields.Any(field => m.GetValues(field).Length > 1 ||
                    (m.GetValue(field) ?? "") != (expectedGroups[i].GetValue(field) ?? ""))).Any())
            {
                throw new InvalidOperationException("Weld animation group bindings were changed in the config preview. Reset to generated deployment and running animations.");
            }

            var solar = modules.Where(IsWeldNonTrackingSolar).ToArray();
            var expectedSolar = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldNonTrackingSolar(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => CopyWeldEngineModule(source, m))).ToArray();
            if (solar.Length != expectedSolar.Length || solar.Where((m, i) =>
                new[] { "animationName", "pivotName", "raycastTransformName", "secondaryTransformName" }.Any(field =>
                    m.GetValues(field).Length > 1 || (m.GetValue(field) ?? "") != (expectedSolar[i].GetValue(field) ?? ""))).Any())
            {
                throw new InvalidOperationException("Weld solar panel bindings were changed in the config preview. Reset to generated solar panel bindings.");
            }

            var controlSurfaces = modules.Where(IsWeldControlSurface).ToArray();
            var expectedControlSurfaces = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldControlSurface(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => CopyWeldEngineModule(source, m))).ToArray();
            if (controlSurfaces.Length != expectedControlSurfaces.Length || controlSurfaces.Where((m, i) =>
                new[] { "name", "transformName", "weldFrameName", "weldLiftPointName", "weldPressurePointName" }.Any(field =>
                    m.GetValues(field).Length != 1 || m.GetValue(field) != expectedControlSurfaces[i].GetValue(field))).Any())
            {
                throw new InvalidOperationException("Weld control surface bindings were changed in the config preview. Reset to generated control surface bindings.");
            }

            var seats = modules.Where(IsWeldKerbalSeat).ToArray();
            string[] expectedSeats = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldKerbalSeat(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => CopyWeldEngineModule(source, m).GetValue("seatPivotName"))).ToArray();
            HashSet<string> seatNames = new HashSet<string>(seats.Select(m => m.GetValue("seatPivotName")), StringComparer.Ordinal);
            if (seats.Length != expectedSeats.Length || seatNames.Count != seats.Length ||
                seats.Any(m => m.GetValues("name").Length != 1 || m.GetValues("seatPivotName").Length != 1 || string.IsNullOrEmpty(m.GetValue("seatPivotName"))) ||
                !seatNames.SetEquals(expectedSeats))
            {
                throw new InvalidOperationException("Weld KerbalSeat bindings were changed in the config preview. Reset to generated seat pivots.");
            }

            var bays = modules.Where(IsWeldCargoBay).ToArray();
            string[] providers = sources.SelectMany(s => WeldConfigModules(s.Config).Where(m => s.CargoAnimationProviders.ContainsKey(m))
                .Select(m => s.CargoAnimationProviders[m].Name)).ToArray();
            if (bays.Length != providers.Length)
            {
                throw new InvalidOperationException("Weld cargo bay definitions were added or removed in the config preview. Reset to generated cargo bay bindings.");
            }

            for (int i = 0; i < bays.Length; ++i)
            {
                int provider;
                if (!int.TryParse(bays[i].GetValue("DeployModuleIndex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out provider) ||
                    provider < 0 || provider >= modules.Length || !IsWeldAnimationModule(modules[provider]) ||
                    modules[provider].GetValue("animationName") != providers[i])
                {
                    throw new InvalidOperationException("Cargo bay DeployModuleIndex no longer refers to its welded animation. Reset to generated module order or correct the index.");
                }
            }
        }

        internal static void ValidateWeldTitleConfig(string text, string name, string title)
        {
            string encoded;
            string expected = WeldTitleConfigValue(title, name, out encoded);
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"));
            if (cfg == null || cfg.GetValues("title").Length != 1 || cfg.GetValue("title") != expected)
            {
                throw new InvalidOperationException("Change the part title in the welding window, not in the config preview.");
            }

            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            if ((encoded != null && (markers.Length != 1 || markers[0].GetValues(WeldTitleEncodedKey).Length != 1 ||
                markers[0].GetValue(WeldTitleEncodedKey) != encoded)) ||
                (encoded == null && markers.Any(m => m.GetValues(WeldTitleEncodedKey).Length != 0)))
            {
                throw new InvalidOperationException("Keep the generated Welded title metadata. Change the title in the welding window instead.");
            }
        }
        internal static void ValidateWeldDestination(string text, bool subassemblyOnly)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = (root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"))) ?? throw new InvalidOperationException("Cannot parse the weld destination.");

            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            if (markers.Length != 1)
            {
                // Ordinary weld previews historically allow report generation to
                // normalize missing or duplicate markers. Subassembly mode does not.
                if (subassemblyOnly || markers.Any(m => m.GetValues("subassemblyOnly").Length != 0))
                {
                    throw new InvalidOperationException("Keep the generated Welded marker.");
                }

                return;
            }
            string[] values = markers[0].GetValues("subassemblyOnly");
            bool value = false;
            if (values.Length > 1 || (values.Length == 1 && !bool.TryParse(values[0], out value)) ||
                value != subassemblyOnly ||
                (subassemblyOnly && (cfg.GetValues("category").Length != 1 ||
                    !string.Equals(cfg.GetValue("category"), "none", StringComparison.OrdinalIgnoreCase))))
            {
                throw new InvalidOperationException("Change the weld destination in the welding window, not in the config preview.");
            }
        }

        // Refuse edited previews that reintroduce IDs KSP would truncate or duplicate.
        // The same check runs for generated and manually edited final configs.
        internal static void ValidateWeldStackNodeIds(ConfigNode cfg)
        {
            const string prefix = "node_stack_";
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ConfigNode.Value field in cfg.values)
            {
                if (!field.name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string id = field.name.Substring(prefix.Length);
                if (!Regex.IsMatch(id, "^[A-Za-z0-9]+$") || !ids.Add(id))
                {
                    throw new InvalidOperationException("Invalid or duplicate welded stack node ID '" + id +
                        "'. Use unique alphanumeric IDs without underscores and update all module references.");
                }
            }
        }
        // Stock Part.CheckBodyLiftAttachment expects an existing stack node ID.
        // The original command pod's bottom node may have been consumed by the weld.
        // Validate the final PART, including edited previews, rather than guessing a
        // replacement node on a different source part.
        private static string ValidateWeldBodyLiftAttachment(string text, ConfigNode cfg)
        {
            const string field = "bodyLiftOnlyAttachName";
            const string restriction = "bodyLiftOnlyUnattachedLift";
            const string prefix = "node_stack_";
            string[] references = cfg.GetValues(field);
            string id = references.Length == 1 ? (references[0] ?? "").Trim() : "";
            if (id.StartsWith(prefix, StringComparison.Ordinal))
            {
                id = id.Substring(prefix.Length);
            }

            bool valid = id.Length != 0 && cfg.HasValue(prefix + id);
            if (valid)
            {
                return references[0] == id ? text : SetPartDisplayField(text, field, id);
            }

            if (references.Length == 0 && !WeldBool(cfg, restriction, false))
            {
                return text;
            }
            // Omit the name entirely, restoring the stock default; clear the flag too.
            // Preserve unrelated preview comments and formatting.
            foreach (Match line in PartDisplayFields(text, field).Reverse())
            {
                text = text.Remove(line.Index, line.Length);
            }

            return SetPartDisplayField(text, restriction, "False");
        }

        internal static void ValidateUserIgnoredWeldModules(string text, HashSet<string> ignoredModules)
        {
            if (ignoredModules == null || ignoredModules.Count == 0)
            {
                return;
            }

            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            foreach (ConfigNode module in WeldConfigModules(cfg))
            {
                if (module.GetValues("name").Any(n => WeldInstanceIgnores.IsTypeIgnored(n, ignoredModules)))
                {
                    throw new InvalidOperationException("Remove ignored module from preview: " + module.GetValue("name") + ". To retain it, clear Ignore during weld in Modules.");
                }
            }
        }
        internal static void ValidateInstanceIgnoredWeldModules(string text, string baseline, IEnumerable<Part> parts, WeldInstanceIgnores ignoredInstances)
        {
            if (ignoredInstances == null || !ignoredInstances.Any)
            {
                return;
            }

            HashSet<string> names = new HashSet<string>(parts.SelectMany(p => ignoredInstances.ForPart(p)).Select(WeldInstanceIgnores.Name), StringComparer.Ordinal);
            if (names.Any(WeldRules.IsControlSurfaceName))
            {
                names.Add("ModuleControlSurface");
                names.Add("ModuleWeldedControlSurface");
            }
            Func<string, IEnumerable<string>> signatures = value =>
            {
                ConfigNode root = ConfigNode.Parse(value);
                ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
                return WeldConfigModules(cfg).Where(m => names.Contains(m.GetValue("name") ?? ""))
                    .OrderBy(m => m.GetValue("name"), StringComparer.Ordinal).Select(WeldSignature);
            };
            if (!signatures(text).SequenceEqual(signatures(baseline)))
            {
                throw new InvalidOperationException("The edited config changes a module type with an individually ignored source. Restore the generated definitions or change the Modules selection.");
            }
        }

        // When intentional omissions change the animation/controller inventory, compare
        // retained bindings with the generated, filtered baseline, rather than expecting
        // removed source controllers to still exist. Full unfiltered bindings are checked
        // before filtering. Reject module-order edits when numeric references are present.
        private static void ValidateWeldRcsConfig(string text, string baseline)
        {
            Func<string, ConfigNode[]> modules = value =>
            {
                ConfigNode root = ConfigNode.Parse(value);
                return WeldConfigModules(root.name == "PART" ? root : root.GetNode("PART"))
                    .Where(m => IsWeldRcs(m) || IsRcsAnimationDriver(m.GetValue("name"))).ToArray();
            };
            var actual = modules(text);
            var expected = modules(baseline);
            Func<ConfigNode, string> binding = m => m.GetValue("name") + "|" + m.GetValue("thrusterTransformName") +
                "|" + string.Join("\u001f", m.GetValues("animationName")) +
                "|" + string.Join("\u001f", m.GetValues("runningEffectName"));
            var thrusters = actual.Where(IsWeldRcs).ToArray();
            if (thrusters.Any(m => m.GetValues("thrusterTransformName").Length != 1 ||
                    string.IsNullOrEmpty(m.GetValue("thrusterTransformName"))) ||
                thrusters.Select(m => m.GetValue("thrusterTransformName")).Distinct(StringComparer.Ordinal).Count() != thrusters.Length ||
                !actual.Select(binding).SequenceEqual(expected.Select(binding)))
            {
                throw new InvalidOperationException("Weld RCS thruster, running effect or animation bindings changed in the edited config. Reset to generated RCS bindings.");
            }
        }
        private static void ValidateWeldFilteredBindings(string text, string baseline)
        {
            Func<string, ConfigNode[]> modules = value =>
            {
                ConfigNode root = ConfigNode.Parse(value);
                return WeldConfigModules(root.name == "PART" ? root : root.GetNode("PART")).ToArray();
            };
            var actual = modules(text);
            var expected = modules(baseline);
            string[] fields = new[] { "animationName", "deployAnimationName", "activeAnimationName", "pivotName", "raycastTransformName", "secondaryTransformName", "transformName", "weldFrameName", "weldLiftPointName", "weldPressurePointName", "seatPivotName", "CrewCapacity" }.Concat(WeldModuleIndexFields).ToArray();
            Func<ConfigNode, bool> bound = m => HasWeldAnimationName(m) || IsWeldAnimationGroup(m) || IsWeldNonTrackingSolar(m) ||
                IsWeldControlSurface(m) || IsWeldKerbalSeat(m) || IsWeldCargoBay(m) || IsWeldDockingNode(m) || WeldModuleIndexFields.Any(m.HasValue);
            Func<ConfigNode, string> signature = m => m.name + "|" + m.GetValue("name") + "|" +
                string.Join("|", fields.Select(f => string.Join("\u001f", m.GetValues(f))).ToArray());
            if (!actual.Where(bound).Select(signature).SequenceEqual(expected.Where(bound).Select(signature)) ||
                ((actual.Concat(expected).Any(m => WeldModuleIndexFields.Any(m.HasValue))) &&
                 !actual.Select(m => m.name + "|" + m.GetValue("name")).SequenceEqual(expected.Select(m => m.name + "|" + m.GetValue("name")))))
            {
                throw new InvalidOperationException("Weld module bindings changed in the edited config. Reset to generated after changing ignored modules.");
            }
        }
    }
}
