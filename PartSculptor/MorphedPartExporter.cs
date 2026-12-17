using System.Linq;
// Native KSP .mu v5 writer for static snapshots of the live editor model.
// File-format reference: https://github.com/taniwha/io_object_mu/blob/master/mu.py
// Independent implementation: Unity coordinates are already the native MU coordinates.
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
    public partial class ModulePartSculptor
    {
        [KSPEvent(guiActiveEditor = true, guiName = "Export morphed part...",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ExportMorphedPart()
        {
            if (initialized && !IgnoreKerbalOrFlag && HighLogic.LoadedSceneIsEditor && !PartSculptorWhiteBlacklist.Locked(part, "lockPart"))
                MorphedPartExportWindow.Open(this);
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
            if (faceMorph != null) faceMorph.SyncRingColliderStates();
            return MorphedPartExporter.Export(part, model, name, plan, mass, cost, faceMorph, editedConfig, editBaseline);
        }

        // Preview and export share the same mass/cost and config preparation.
        void PrepareExport(MorphedPartExporter.ExportPlan plan, out double mass, out double cost)
        {
            if (!initialized || IgnoreKerbalOrFlag || !HighLogic.LoadedSceneIsEditor || part == null || model == null)
                throw new InvalidOperationException("Select an initialized part in the editor.");
            if (PartSculptorWhiteBlacklist.Locked(part, "lockPart")) throw new InvalidOperationException("Part locked by PartSculptor configuration");
            plan.Validate(part, model);
            float baseMass = NativeDryMass(part.mass);
            float baseCost = BaseDryCost(0f);
            var situation = default(ModifierStagingSituation);
            // Bake only modifiers that will NOT exist on the exported part.
            mass = baseMass + GetModuleMass(baseMass, situation);
            cost = baseCost + GetModuleCost(baseCost, situation);
            foreach (PartModule m in part.Modules)
            {
                if (m == null || m == this || !m.isEnabled || plan.Keep(m)) continue;
                var mm = m as IPartMassModifier;
                var cm = m as IPartCostModifier;
                if (mm != null) mass += mm.GetModuleMass(baseMass, situation);
                if (cm != null) cost += cm.GetModuleCost(baseCost, situation);
            }
        }
    }

    internal static partial class MorphedPartExportWindow
    {
        internal static void Open(ModulePartSculptor module)
        {
            if (weldIntroOpen) return;
            if (WeldedRuntimeLoader.Busy) return;
            owner = module;
            ClearPreview();
            welding = false;
            weldCompleted = weldCompletionPending = false;
            completedWeldDestination = null; weldLiveLoad = null;
            weldLiveStartError = null; weldLiveErrorScroll = Vector2.zero;
            confirmRestart = false; restartError = null;
            checkedWeldName = checkedWeldNameError = null; nextWeldNameCheck = 0f;
            ClearWeldCache();
            name = "";
            status = "";
            failed = false;
            plan = null;
            review = false;
            requestedOriginalConfig = null;
            bodyScroll = Vector2.zero;
            try
            {
                plan = owner.GetExportPlan();
                review = plan.HasIssues;
                name = MorphedPartExporter.SuggestName(plan.SourceName);
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }

        static void ApplyRequestedConfigSource()
        {
            // A source change can replace the entire variable-height module list.
            // Apply before the next Layout, not halfway through a mouse event.
            if (Event.current.type != EventType.Layout || !requestedOriginalConfig.HasValue) return;
            bool originalConfig = requestedOriginalConfig.Value;
            requestedOriginalConfig = null;
            if (plan == null || originalConfig == plan.UseOriginalConfig) return;
            try
            {
                // Build a complete new plan before replacing the old one.
                // Choices from a different source must not be silently reused.
                var replacement = owner.GetExportPlan(originalConfig);
                plan = replacement;
                ClearPreview();
                review = plan.HasIssues;
                failed = false;
                bodyScroll = Vector2.zero;
                status = plan.UseOriginalConfig ? "Original config selected; original functional modules will be retained." :
                    "Config source changed; review the updated module choices.";
            }
            catch (Exception ex)
            {
                failed = true;
                status = "Cannot change config source: " + ex.Message + " Previous source retained.";
            }
        }

        static void Draw(int id)
        {
            ApplyRequestedConfigSource();
            // All variable-height content scrolls. The fixed action row below is
            // outside the scroll view and cannot be pushed off the window.
            Rect body = new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight));
            GUILayout.BeginArea(body);
            bodyScroll = GUILayout.BeginScrollView(bodyScroll, GUILayout.ExpandHeight(true));
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUILayout.Label("New part name (letters, numbers, underscores and dashes only)", wrap);
            name = GUILayout.TextField(name, 80);
            string error = MorphedPartExporter.NameError(name);
            GUILayout.Label("Output: GameData/" + MorphedPartExporter.ExportDirectory + "/" + (error == null ? name : "<part-name>"), wrap);
            if (plan != null)
            {
                bool originalConfig = GUILayout.Toggle(plan.UseOriginalConfig, "Use original part cfg as the basis");
                if (originalConfig != plan.UseOriginalConfig)
                    requestedOriginalConfig = originalConfig;
                GUILayout.Label(plan.UseOriginalConfig ? "Config basis: " + plan.OriginalConfigPath :
                    "Config basis: loaded part config (including applied patches)", wrap);
                GUILayout.Label("Both sources bake the current model, nodes, resource capacities, mass and cost. Changing source resets module removal choices.", wrap);
                if (plan.UseOriginalConfig)
                {
                    GUILayout.Label("Original functional module definitions are retained without changes. Modules added only by patches are omitted. Patches may still apply to the new part on restart.", wrap);
                    GUILayout.Label("The exported model is static; retained modules may refer to missing animations or transforms. Test the exported part before use.", wrap);
                }
                else
                {
                    if (plan.HasIssues)
                        GUILayout.Label("Some modules or model/config features cannot be exported normally. Review the removal choices before exporting a modified static snapshot.", wrap);
                    if (!plan.HasIssues) review = GUILayout.Toggle(review, "Review modules / modified static snapshot");
                    if (review || plan.HasIssues)
                    {
                        GUILayout.Label("Checked modules will be removed from the new part only.", wrap);
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("Remove unsupported only")) plan.SelectUnsupported();
                        if (GUILayout.Button("Remove all modules")) plan.SelectAll();
                        GUILayout.EndHorizontal();
                        foreach (MorphedPartExporter.ModuleChoice choice in plan.Modules)
                        {
                            choice.Remove = GUILayout.Toggle(choice.Remove, choice.Label);
                            if (choice.Required) GUILayout.Label("Required removal: " + choice.Reason, wrap);
                        }
                        if (plan.Modules.Count == 0) GUILayout.Label("No functional modules.");
                        plan.RemoveIVA = GUILayout.Toggle(plan.RemoveIVA, "Remove IVA (keep crew capacity)");
                        if (plan.Modified) GUILayout.Label("Retained modules may depend on removed features; check the exported part in KSP.", wrap);
                    }
                }
                if (plan.HasEffects)
                    plan.FreezeEffects = GUILayout.Toggle(plan.FreezeEffects, "Freeze animated/effect model (omit animations, lights and effects)");
                if (plan.UnsupportedSections.Count != 0)
                {
                    GUILayout.Label("Unsupported config sections: " + string.Join(", ", plan.UnsupportedSections.ToArray()), wrap);
                    plan.DropSections = GUILayout.Toggle(plan.DropSections, "Omit unsupported config sections");
                }
                string blocked = plan.BlockReason;
                if (blocked != null) GUILayout.Label(blocked, wrap);
            }
            if (savedConfig != null)
                GUILayout.Label("Saved config edits will be used on export. If part values or choices change, reopen Preview config and reset to generated. Edits to module definitions do not recalculate mass/cost.", wrap);
            if (error != null) GUILayout.Label(error, wrap);
            if (status.Length != 0)
            {
                GUIStyle style = new GUIStyle(GUI.skin.label) { wordWrap = true };
                if (failed) { style.fontStyle = FontStyle.Bold; style.normal.textColor = Color.red; }
                GUILayout.Label(status, style);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // Use explicit rectangles for the footer so GUILayout content size
            // (including long warnings) cannot move or hide the buttons.
            float footerY = window.height - FooterHeight + 5f;
            float buttonHeight = FooterHeight - 12f;
            float closeWidth = Mathf.Min(90f, (window.width - 4f * Padding) * 0.23f);
            float previewWidth = Mathf.Min(150f, (window.width - 4f * Padding) * 0.35f);
            Rect previewRect = new Rect(Padding, footerY, previewWidth, buttonHeight);
            Rect exportRect = new Rect(Padding * 2f + previewWidth, footerY,
                window.width - 4f * Padding - closeWidth - previewWidth, buttonHeight);
            Rect closeRect = new Rect(window.width - Padding - closeWidth, footerY, closeWidth, buttonHeight);
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && error == null && plan != null && plan.BlockReason == null;
                if (GUI.Button(previewRect, "Preview config")) OpenPreview();
                if (GUI.Button(exportRect, plan != null && plan.Modified ? "Export modified snapshot" : "Export"))
                {
                    try { status = "Exported to " + owner.ExportCurrentPart(name, plan, savedConfig, savedBaseline) + "\nRestart KSP to load the new part."; failed = false; }
                    catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part export failed: " + ex); }
                    // Reveal the result at the bottom of the scrollable body.
                    bodyScroll.y = float.MaxValue;
                }
            }
            finally { GUI.enabled = enabled; }
            if (GUI.Button(closeRect, "Close") | WindowCloseButton.Draw(window)) { owner = null; ClearPreview(); }
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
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
                throw new InvalidOperationException("No original config filename is available for this part.");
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
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Original config is outside GameData: " + path);
            return path.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar, '/');
        }
    }

    internal static partial class MorphedPartExporter
    {
        // Use ASCII explicitly, not \w (which also accepts Unicode characters).
        static readonly Regex ValidName = new Regex(@"\A[A-Za-z0-9_-]+\z", RegexOptions.CultureInvariant);
        static readonly Regex DeviceName = new Regex(@"\A(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly HashSet<string> Passive = new HashSet<string>(StringComparer.Ordinal)
        {
            "ModuleTestSubject", "ModulePartInfo",
            "ModuleCommand", "ModuleReactionWheel", "ModuleSAS", "ModuleScienceContainer", "ModuleDataTransmitter"
        };
        // Never copy source cargo/inventory definitions verbatim; functional welds synthesize one empty inventory.
        static readonly HashSet<string> AlwaysOmit = new HashSet<string>(StringComparer.Ordinal)
        { "ModuleCargoPart", "ModuleInventoryPart" };
        // Omitted modules are also excluded from retained-modifier calculations and weld warnings.
        static readonly HashSet<string> Baked = new HashSet<string>(new[]
        { "ModulePartSculptor", "TweakScale", "ModulePartVariants", "ExcludePartSculptor" }.Concat(AlwaysOmit), StringComparer.Ordinal);
        internal const string ExportDirectory = "PartSculptor/Exports";
        internal const string FuelConfigExportDirectory = "PartSculptor/ExportedParts";

        internal const string GeneratedPartsDirectory = "PartSculptor/GeneratedParts";
        internal sealed class ModuleChoice
        {
            internal ConfigNode Config;
            internal PartModule Live;
            internal string Label, Reason;
            internal bool Remove;
            internal bool Required { get { return Reason != null; } }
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
            internal bool HasIssues
            {
                get { return HasEffects || UnsupportedSections.Count != 0 || Modules.Exists(c => c.Required); }
            }
            internal bool Modified
            {
                get { return FreezeEffects || DropSections || RemoveIVA || Modules.Exists(c => c.Remove); }
            }
            internal string BlockReason
            {
                get
                {
                    if (!UseOriginalConfig)
                        foreach (ModuleChoice c in Modules)
                            if (c.Required && !c.Remove) return "Remove unsupported module: " + c.Label;
                    if (HasEffects && !FreezeEffects) return "Confirm freezing the animated/effect model.";
                    if (UnsupportedSections.Count != 0 && !DropSections) return "Confirm omitting unsupported config sections.";
                    return null;
                }
            }
            internal void SelectUnsupported()
            {
                foreach (ModuleChoice c in Modules) c.Remove = c.Required;
            }
            internal void SelectAll()
            {
                foreach (ModuleChoice c in Modules) c.Remove = true;
            }
            internal bool Keep(PartModule m)
            {
                // Raw mode retains original functional modules, without guessing which
                // patched live instance owns their original config. Avoid double-baking modifiers.
                if (UseOriginalConfig)
                    return m != null && !Baked.Contains(m.moduleName) && Modules.Exists(c => c.Config.GetValue("name") == m.moduleName);
                return Modules.Exists(c => c.Live == m && !c.Remove);
            }
            internal void Validate(Part part, Transform model)
            {
                ExportPlan fresh = CreatePlan(part, model, UseOriginalConfig);
                // Parsing the raw file creates new objects every time. Check the
                // original file contents, not ConfigNode object identity, in that mode.
                if (UseOriginalConfig && (!string.Equals(fresh.OriginalConfigPath, OriginalConfigPath, StringComparison.Ordinal) ||
                    !string.Equals(fresh.OriginalFileText, OriginalFileText, StringComparison.Ordinal)))
                    throw new InvalidOperationException("The original config file changed. Close and reopen the export dialog.");
                if (!UseOriginalConfig && fresh.Source != Source)
                    throw new InvalidOperationException("The loaded config changed. Close and reopen the export dialog.");
                if (fresh.Modules.Count != Modules.Count || fresh.HasEffects != HasEffects ||
                    !string.Equals(string.Join("\n", fresh.UnsupportedSections.ToArray()), string.Join("\n", UnsupportedSections.ToArray()), StringComparison.Ordinal))
                    throw new InvalidOperationException("The part changed. Close and reopen the export dialog.");
                for (int i = 0; i < Modules.Count; ++i)
                    if ((!UseOriginalConfig && fresh.Modules[i].Config != Modules[i].Config) || fresh.Modules[i].Live != Modules[i].Live || fresh.Modules[i].Reason != Modules[i].Reason || fresh.Modules[i].Label != Modules[i].Label)
                        throw new InvalidOperationException("The part modules changed. Close and reopen the export dialog.");
                string reason = BlockReason;
                if (reason != null) throw new InvalidOperationException(reason);
            }
        }

        static ConfigNode LoadOriginalConfig(Part part, ExportPlan plan)
        {
            AvailablePart info = part.partInfo;
            string path = part.GetPartFilePath();
            path = Path.GetFullPath(path);
            if (!File.Exists(path)) throw new FileNotFoundException("Original part config not found: " + path);
            string snapshot = File.ReadAllText(path);
            // Parse exactly the disk snapshot, never a GameDatabase node or MM cache.
            if (!string.Equals(Path.GetExtension(path), ".cfg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected an original .cfg file, not a database/cache: " + path);
            ConfigNode root = ConfigNode.Parse(snapshot);
            if (root == null) throw new InvalidOperationException("Cannot parse original part config: " + path);
            ConfigNode[] candidates = root.name == "PART" ? new[] { root } : root.GetNodes("PART");
            ConfigNode result = null;
            foreach (ConfigNode candidate in candidates)
            {
                // KSP normalizes underscores in internal part names to dots.
                string candidateName = candidate.GetValue("name");
                if (string.IsNullOrEmpty(candidateName) ||
                    !string.Equals(NormalizePartName(candidateName), NormalizePartName(info.name), StringComparison.Ordinal)) continue;
                if (result != null)
                    throw new InvalidOperationException("More than one matching PART in original config: " + path);
                result = candidate;
            }
            if (result == null)
                throw new InvalidOperationException("No matching literal PART block in original config: " + path + ". Use the loaded config for parts created or renamed by patches.");
            plan.OriginalConfigPath = path;
            plan.OriginalFileText = snapshot;
            return result;
        }
        internal static ExportPlan CreatePlan(Part part, Transform model, bool useOriginalConfig = false)
        {
            if (part == null || part.partInfo == null || part.partInfo.partConfig == null || model == null)
                throw new InvalidOperationException("Original part config or model is unavailable.");
            var plan = new ExportPlan { SourceName = part.partInfo.name, UseOriginalConfig = useOriginalConfig };
            plan.Source = useOriginalConfig ? LoadOriginalConfig(part, plan) : part.partInfo.partConfig;
            var used = new HashSet<PartModule>();
            var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            ConfigNode source = plan.Source;
            foreach (ConfigNode original in source.GetNodes("MODULE"))
            {
                string type = original.GetValue("name") ?? "";
                if (Baked.Contains(type)) continue;
                if (useOriginalConfig)
                {
                    // Keep literal original module definitions. Do not offer removals,
                    // require a live match, or copy patched live module values.
                    AddChoice(plan, ordinals, type, original, null, null);
                    continue;
                }
                PartModule match = null;
                foreach (PartModule m in part.Modules)
                    if (m != null && m.moduleName == type && !used.Contains(m)) { match = m; break; }
                if (match != null) used.Add(match);
                string reason = !Passive.Contains(type) ? "Unsupported functional module: " + type :
                    match == null ? "Configured module is absent from the live part." : null;
                AddChoice(plan, ordinals, type, original, match, reason);
            }
            if (!useOriginalConfig)
                foreach (PartModule m in part.Modules)
                    if (m != null && !Baked.Contains(m.moduleName) && !used.Contains(m))
                        AddChoice(plan, ordinals, m.moduleName ?? "", null, m,
                            "Unmapped live module (no matching loaded config).");
            foreach (ConfigNode child in source.nodes)
                if (child.name != "MODEL" && child.name != "MODULE" && child.name != "RESOURCE" &&
                    child.name != "INTERNAL" && child.name != "DRAG_CUBE" && child.name != "NODE" && child.name != "TWEAKSCALEEXPONENTS" &&
                    !IsExcludedExportModule(child))
                    plan.UnsupportedSections.Add(child.name);
            plan.HasEffects = HasModelEffects(part, model);
            return plan;
        }
        static void AddChoice(ExportPlan plan, Dictionary<string, int> ordinals, string type, ConfigNode cfg, PartModule live, string reason)
        {
            int index;
            ordinals.TryGetValue(type, out index);
            ordinals[type] = ++index;
            plan.Modules.Add(new ModuleChoice { Config = cfg, Live = live, Label = (type.Length == 0 ? "(unnamed MODULE)" : type) + " #" + index, Reason = reason, Remove = reason != null });
        }
        static bool HasModelEffects(Part part, Transform t)
        {
            if (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null || t.GetComponent<Light>() != null || t.GetComponent<ParticleSystem>() != null) return true;
            foreach (Transform child in t)
                if (child.gameObject.activeSelf && child.GetComponentInParent<Part>() == part && HasModelEffects(part, child)) return true;
            return false;
        }
        static string ExportParent()
        {
            return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), ExportDirectory);
        }
        static string GeneratedPartsParent()
        {
            return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), GeneratedPartsDirectory);
        }
        static bool NameInUse(string name, string parent)
        {
            foreach (AvailablePart loaded in PartLoader.LoadedPartsList)
                if (string.Equals(NormalizePartName(loaded.name), NormalizePartName(name), StringComparison.OrdinalIgnoreCase)) return true;
            // A generated editor part and an explicit export share the same KSP part-name namespace.
            foreach (string folder in new[] { parent, ExportParent(), GeneratedPartsParent(), WeldExportPath(FuelConfigExportDirectory) }.Concat(WeldExportDirectories().Select(WeldExportPath)).Distinct())
                if (Directory.Exists(folder))
                    foreach (string existing in Directory.GetFileSystemEntries(folder))
                        if (string.Equals(NormalizePartName(Path.GetFileName(existing)), NormalizePartName(name), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static string SuggestName(string original, bool welded = false)
        {
            Settings.Load();
            string prefix = welded ? ScaleUserSettings.WeldPartNamePrefix : ScaleUserSettings.ExportPartNamePrefix;
            string stem = Regex.Replace(original ?? "", "[^A-Za-z0-9_-]+", "_");
            if (stem.Length == 0) stem = "Part";
            string parent = welded ? WeldExportPath(WeldExportDirectory) : ExportParent();
            for (int i = 1; i < 10000; ++i)
            {
                string suffix = welded ? (i == 1 ? "_Welded" : "_Welded_" + i.ToString(CultureInfo.InvariantCulture)) :
                    (i == 1 ? "_Morphed" : "_Morphed_" + i.ToString(CultureInfo.InvariantCulture));
                string candidate = prefix + stem.Substring(0, Math.Min(stem.Length, 80 - prefix.Length - suffix.Length)) + suffix;
                if (NameError(candidate) == null && !NameInUse(candidate, parent)) return candidate;
            }
            throw new InvalidOperationException("No unused suggested name was found. Enter a new name.");
        }
        internal static string NameError(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 80 || !ValidName.IsMatch(name))
                return "Enter 1-80 letters, numbers, underscores or dashes. No spaces.";
            if (DeviceName.IsMatch(name)) return "That name is reserved by Windows.";
            return null;
        }
        static string Number(double n)
        {
            if (double.IsNaN(n) || double.IsInfinity(n)) throw new InvalidOperationException("Non-finite part value.");
            return n.ToString("R", CultureInfo.InvariantCulture);
        }
        static string Vector(Vector3 v) { return Number(v.x) + ", " + Number(v.y) + ", " + Number(v.z); }
        static string NormalizePartName(string s) { return (s ?? "").Replace('_', '.'); }
        internal static string Export(Part part, Transform model, string name, ExportPlan plan, double mass, double dryCost, FaceMorphSupport morph, string editedConfig = null, string editBaseline = null)
        {
            string error = NameError(name);
            if (error != null) throw new ArgumentException(error);
            if (model == null || !model.gameObject.activeInHierarchy) throw new InvalidOperationException("The model is not active in the editor.");
            if (part.partInfo == null || part.partInfo.partConfig == null) throw new InvalidOperationException("Original PART config is unavailable.");
            plan.Validate(part, model);
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            string parent = Path.GetFullPath(ExportParent());
            if (NameInUse(name, parent)) throw new IOException("A loaded part or export folder already has that name. Choose another name.");
            string destination = Path.Combine(parent, name);
            string configText = BuildConfigText(part, name, plan, mass, dryCost);
            string displayTitle = ResolveDisplayText(ReadPartDisplayField(editedConfig ?? configText, "title") ?? name);
            string displayDescription = ResolveDisplayText(ReadPartDisplayField(editedConfig ?? configText, "description"));
            if (editedConfig != null)
            {
                if (!string.Equals(configText, editBaseline, StringComparison.Ordinal))
                    throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                ValidateEditedConfig(editedConfig, name);
                configText = editedConfig;
                configText = EnsureExportOrganizer(configText);
            }
            Directory.CreateDirectory(parent);
            // Stage outside GameData; never expose a half-written part to the loader.
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorExport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                var writer = new StaticMuWriter(part, gameData, temporary, plan.FreezeEffects, false, morph);
                writer.Save(model, Path.Combine(temporary, "model.mu"), name);
                string configPath = Path.Combine(temporary, "part.cfg");
                WriteLocalizedPartConfig(temporary, name, configText, displayTitle, displayDescription);
                var fuelTanks = ApplySavedSculptedFuel(part, BuildConfig(part, name, plan, mass, dryCost), name);
                if (fuelTanks.Length > 0)
                {
                    var fuelText = new StringBuilder();
                    foreach (ConfigNode tank in fuelTanks) WriteConfigNode(fuelText, tank, 0);
                    File.WriteAllText(Path.Combine(temporary, "FuelTankTypes.cfg"), fuelText.ToString(), new UTF8Encoding(false));
                }
                if (!File.Exists(configPath) || new FileInfo(configPath).Length == 0) throw new IOException("Config file was not saved.");
                Directory.Move(temporary, destination);
                return destination;
            }
            finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
        }
        internal static string SuggestGeneratedName()
        {
            string parent=ExportParent();
            for(int i=1;i<10000;++i)
            {
                string candidate=i==1?"ProceduralPart":"ProceduralPart_"+i.ToString(CultureInfo.InvariantCulture);
                if(!NameInUse(candidate,parent))return candidate;
            }
            throw new InvalidOperationException("No unused procedural part name was found.");
        }
        internal static string BuildGeneratedConfigText(GeneratedPrimitive primitive, string name, GeneratedFuelConfig fuelConfig = null)
        {
            string error=NameError(name); if(error!=null)throw new ArgumentException(error);
            var cfg=new ConfigNode("PART");
            cfg.AddValue("name",name); cfg.AddValue("module","Part"); cfg.AddValue("title",name);
            cfg.AddValue("author","PartSculptor"); cfg.AddValue("manufacturer","PartSculptor");
            cfg.AddValue("description","Procedurally generated structural part.");
            cfg.AddValue("category","Structural");cfg.AddValue("subcategory","0");cfg.AddValue("TechRequired","start");
            cfg.AddValue("entryCost","0");cfg.AddValue("scale","1");cfg.AddValue("rescaleFactor","1");
            // Suggested structural mass and price only; editable in the config preview.
            double volume=primitive.MaterialVolume, mass=Math.Max(.001,volume*.1);
            cfg.AddValue("mass",Number(mass));cfg.AddValue("cost",Number(Math.Max(1,volume*100)));
            cfg.AddValue("crashTolerance","8");cfg.AddValue("maxTemp","1200");cfg.AddValue("breakingForce","50");cfg.AddValue("breakingTorque","50");
            cfg.AddValue("attachRules","1,1,1,1,0");cfg.AddValue("bulkheadProfiles","size"+Mathf.Clamp(Mathf.RoundToInt(primitive.Diameter/1.25f),0,4));
            int topSize=Mathf.Clamp(Mathf.RoundToInt(primitive.TopDiameter/1.25f),0,4);
            int bottomSize=Mathf.Clamp(Mathf.RoundToInt(primitive.BottomDiameter/1.25f),0,4);
            if(primitive.Leaves.Count==0)
            {
                cfg.AddValue("node_stack_top",Vector(primitive.TopNode)+", "+Vector(primitive.TopNormal)+", "+topSize);
                cfg.AddValue("node_stack_bottom",Vector(primitive.BottomNode)+", "+Vector(primitive.BottomNormal)+", "+bottomSize);
            }
            cfg.AddValue("node_attach",Vector(primitive.SurfacePoint)+", "+Vector(-primitive.SurfaceNormal)+", 0");
            if(primitive.Leaves.Count>0)
            {
                cfg.SetValue("attachRules","0,1,0,0,0",true);
                cfg.SetValue("description","Procedurally generated hinged door. Moving petals are not attachment points. Requires PartSculptor.",true);
                var door=cfg.AddNode("MODULE");door.AddValue("name","ModulePartSculptorDoor");
                var axes=new List<string>();foreach(var leaf in primitive.Leaves)axes.Add(Vector(leaf.Axis));
                door.AddValue("hingeAxes",string.Join("|",axes.ToArray()));
                door.AddValue("openingAngle",Number(primitive.DoorAngle));door.AddValue("openingSpeed",Number(primitive.DoorSpeed));
            }
            cfg.AddNode("MODEL").AddValue("model",ExportDirectory+"/"+name+"/model");
            if(fuelConfig!=null)fuelConfig.Append(cfg,primitive);
            // Explicit module: live compilation does not run ModuleManager.
            cfg.AddNode("MODULE").AddValue("name","ModulePartSculptor");
            RemoveExcludedExportModules(cfg);
            AddExportOrganizer(cfg);
            var text=new StringBuilder();WriteConfigNode(text,cfg,0);return text.ToString();
        }
        internal static string ExportGenerated(GeneratedPrimitive primitive,string name,string cfg)
        {
            ValidateEditedConfig(cfg,name,generated: true);
            string parent=Path.GetFullPath(ExportParent());
            if(NameError(name)!=null||NameInUse(name,parent))throw new IOException("Choose a valid unused part name.");
            return SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent, ResolveDisplayText(ReadPartDisplayField(cfg, "title") ?? name), ResolveDisplayText(ReadPartDisplayField(cfg, "description")));
        }
        internal static string SaveGeneratedEditorPart(GeneratedPrimitive primitive,string name,string cfg)
        {
            // Validate the preview as edited, then change only the generated MODEL URL
            // for the persistent editor-part backing files. No explicit export is made.
            ValidateEditedConfig(cfg,name,generated: true);
            string parent=Path.GetFullPath(GeneratedPartsParent());
            if(NameError(name)!=null||NameInUse(name,parent))throw new IOException("Choose a valid unused part name.");
            ConfigNode root=ConfigNode.Parse(cfg);
            ConfigNode part=root.name=="PART"?root:root.GetNode("PART");
            part.GetNode("MODEL").SetValue("model",GeneratedPartsDirectory+"/"+name+"/model",true);
            RemoveExcludedExportModules(part);
            AddExportOrganizer(part);
            var text=new StringBuilder();WriteConfigNode(text,part,0);
            return SaveGeneratedAssets(primitive,name,text.ToString(),parent, ResolveDisplayText(ReadPartDisplayField(cfg, "title") ?? name), ResolveDisplayText(ReadPartDisplayField(cfg, "description")));
        }
        static string SaveGeneratedAssets(GeneratedPrimitive primitive,string name,string cfg,string parent,string title,string description)
        {
            string destination=Path.Combine(parent,name);
            Directory.CreateDirectory(parent);
            string temporary=Path.Combine(KSPUtil.ApplicationRootPath,".PartSculptorExport-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                StaticMuWriter.SaveGenerated(primitive,Path.Combine(temporary,"model.mu"),name);
                WriteLocalizedPartConfig(temporary, name, cfg, title, description);
                Directory.Move(temporary,destination);return destination;
            }
            finally{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}
        }
        internal static string ExportFuelConfiguredPart(Part source, string fuelBlocks)
        {
            if (source == null || source.partInfo == null || source.partInfo.partConfig == null)
                throw new InvalidOperationException("The loaded PART configuration is unavailable.");
            string parent = WeldExportPath(FuelConfigExportDirectory);
            string stem = Regex.Replace(source.partInfo.name ?? "Part", "[^A-Za-z0-9_-]+", "_");
            if (stem.Length > 55) stem = stem.Substring(0, 55);
            string name = null;
            for (int i = 1; i < 10000; ++i)
            {
                string candidate = stem + "_Fuel" + (i == 1 ? "" : "_" + i.ToString(CultureInfo.InvariantCulture));
                if (NameError(candidate) == null && !NameInUse(candidate, parent)) { name = candidate; break; }
            }
            if (name == null) throw new IOException("Cannot allocate a unique fuel-configured part name.");
            ConfigNode cfg = Copy(source.partInfo.partConfig, "PART");
            cfg.SetValue("name", name, true);
            cfg.SetValue("title", source.partInfo.title + " (Fuel Config)", true);
            // Legacy mesh paths are relative to the original cfg. Convert to a GameData
            // MODEL URL, so moving the config does not change which asset is loaded.
            if (cfg.GetNodes("MODEL").Length == 0)
            {
                string mesh = cfg.GetValue("mesh");
                if (string.IsNullOrEmpty(mesh) || !string.Equals(Path.GetExtension(mesh), ".mu", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Cannot resolve the source model. Export a morphed part instead.");
                string original = source.GetPartGameDataFilePath();
                string directory = Path.GetDirectoryName(original) ?? "";
                string asset = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData", directory, mesh));
                string data = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!asset.StartsWith(data, StringComparison.OrdinalIgnoreCase) || !File.Exists(asset))
                    throw new IOException("The original model file could not be resolved: " + mesh);
                string url = asset.Substring(data.Length).Replace('\\', '/');
                cfg.AddNode("MODEL").AddValue("model", url.Substring(0, url.Length - 3));
            }
            while (cfg.HasValue("mesh")) cfg.RemoveValue("mesh");
            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
                if (module.GetValue("name") == "ModulePartSculptor") cfg.RemoveNode(module);
            var tanks = FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, fuelBlocks, name);
            var text = new StringBuilder(); WriteConfigNode(text, cfg, 0);
            foreach (ConfigNode tank in tanks) WriteConfigNode(text, tank, 0);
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
            finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
        }

        static ConfigNode[] ApplySavedSculptedFuel(Part part, ConfigNode cfg, string name)
        {
            var owner = part.FindModuleImplementing<ModulePartSculptor>();
            if (owner == null || string.IsNullOrEmpty(owner.sculptedFuelBlocks)) return new ConfigNode[0];
            string serialized = Encoding.UTF8.GetString(Convert.FromBase64String(owner.sculptedFuelBlocks));
            return FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, serialized, name);
        }

        internal static string BuildConfigText(Part part, string name, ExportPlan plan, double mass, double dryCost)
        {
            string error = NameError(name);
            if (error != null) throw new ArgumentException(error);
            var text = new StringBuilder();
            ConfigNode cfg = BuildConfig(part, name, plan, mass, dryCost);
            // The preview is a single PART; its B9 tank types are written in a companion file.
            ApplySavedSculptedFuel(part, cfg, name);
            WriteConfigNode(text, cfg, 0);
            return text.ToString();
        }
        // All generated exports use the PartSculptor subcategory, independent of source category.
        static void AddExportOrganizer(ConfigNode cfg)
        {
            foreach (ConfigNode node in cfg.nodes.Cast<ConfigNode>().ToArray())
                if (IsExportOrganizerNode(node)) cfg.RemoveNode(node);
            cfg.AddNode("VABORGANIZER:NEEDS[VABOrganizer]").AddValue("organizerSubcategory", "morphed");
        }
        static bool IsExportOrganizerNode(ConfigNode node)
        {
            return node.name.Equals("VABORGANIZER", StringComparison.OrdinalIgnoreCase) ||
                node.name.StartsWith("VABORGANIZER:", StringComparison.OrdinalIgnoreCase);
        }
        // Preserve existing search tags and append missing whole words only.
        static bool EnsureExportTags(ConfigNode cfg)
        {
            string tags = cfg.GetValue("tags") ?? "";
            var words = new HashSet<string>(Regex.Split(tags.Trim(), @"\s+"), StringComparer.OrdinalIgnoreCase);
            string updated = tags.TrimEnd();
            foreach (string tag in new[] { "weld", "welded" })
                if (words.Add(tag)) updated += (updated.Length == 0 ? "" : " ") + tag;
            if (updated == tags) return false;
            cfg.SetValue("tags", updated, true);
            return true;
        }
        static bool IsExcludedExportModule(ConfigNode node)
        {
            return (node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal)) &&
                node.GetValues("name").Any(AlwaysOmit.Contains);
        }
        static bool RemoveExcludedExportModules(ConfigNode cfg)
        {
            // Take a snapshot so repeated and conditional MODULE nodes can all be removed safely.
            ConfigNode[] excluded = cfg.nodes.Cast<ConfigNode>().Where(IsExcludedExportModule).ToArray();
            foreach (ConfigNode module in excluded) cfg.RemoveNode(module);
            return excluded.Length != 0;
        }
        internal static string StripExcludedExportModules(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (!RemoveExcludedExportModules(cfg)) return text;
            var result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        static string EnsureExportOrganizer(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ConfigNode[] before = cfg.GetNodes("VABORGANIZER:NEEDS[VABOrganizer]");
            string previous = before.Length == 1 && cfg.nodes.Cast<ConfigNode>().Count(IsExportOrganizerNode) == 1
                && before[0].GetValues("organizerSubcategory").Length == 1
                ? before[0].GetValue("organizerSubcategory") : null;
            bool modulesRemoved = RemoveExcludedExportModules(cfg);
            bool tagsChanged = EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            if (!modulesRemoved && !tagsChanged && previous == cfg.GetNode("VABORGANIZER:NEEDS[VABOrganizer]").GetValue("organizerSubcategory")) return text;
            var result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        // Locate direct PART display fields without reserializing the CFG (weld comments must survive).
        static Match[] PartDisplayFields(string text, string key)
        {
            var fields = new List<Match>();
            int depth = 0;
            foreach (Match line in Regex.Matches(text, @"[^\r\n]+(?:\r?\n|$)"))
            {
                string code = line.Value.Trim();
                if (code.StartsWith("//", StringComparison.Ordinal)) continue;
                if (code.IndexOf('=') >= 0)
                {
                    if (depth == 1 && Regex.IsMatch(code, @"^" + Regex.Escape(key) + @"\s*=")) fields.Add(line);
                    continue;
                }
                int comment = code.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0) code = code.Substring(0, comment);
                foreach (char ch in code) { if (ch == '{') ++depth; else if (ch == '}') --depth; }
            }
            return fields.ToArray();
        }
        static string ReadPartDisplayField(string text, string key)
        {
            Match[] fields = PartDisplayFields(text, key);
            if (fields.Length == 0) return null;
            string line = fields[0].Value;
            // Only whitespace-prefixed // marks an inline comment here; https:// is literal text.
            string value = line.Substring(line.IndexOf('=') + 1).Trim();
            int comment = value.IndexOf(" //", StringComparison.Ordinal);
            if (comment >= 0) value = value.Substring(0, comment).TrimEnd();
            return value;
        }
        static string SetPartDisplayField(string text, string key, string value)
        {
            Match[] fields = PartDisplayFields(text, key);
            if (fields.Length == 0)
            {
                Match opening = Regex.Match(text, @"(?m)^\s*PART\s*\{[ \t]*\r?\n");
                if (!opening.Success) throw new InvalidOperationException("Cannot locate the PART opening for localization.");
                return text.Insert(opening.Index + opening.Length, "\t" + key + " = " + value + Environment.NewLine);
            }
            for (int i = fields.Length - 1; i >= 0; --i)
            {
                string oldLine = fields[i].Value.TrimEnd('\r', '\n');
                int comment = oldLine.IndexOf(" //", StringComparison.Ordinal);
                string suffix = comment < 0 ? "" : oldLine.Substring(comment);
                string replacement = i == 0 ? "\t" + key + " = " + value + suffix + Environment.NewLine :
                    (suffix.Length == 0 ? "" : "\t" + suffix.TrimStart() + Environment.NewLine);
                text = text.Remove(fields[i].Index, fields[i].Length).Insert(fields[i].Index, replacement);
            }
            return text;
        }
        static string ResolveDisplayText(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (Regex.IsMatch(value, @"^#[A-Za-z0-9_-]+$"))
                return KSP.Localization.Localizer.Format(value);
            return value;
        }
        static string LocalizationKey(string name, string field)
        {
            // Escape separators injectively, so A-B and A_B cannot share a localization key.
            return "#LOC_PartSculptor_" + name.Replace("_", "_5F").Replace("-", "_2D") + "_" + field;
        }
        static string LocalizationValue(string value)
        {
            return (value ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
        }
        static void WriteLocalizedPartConfig(string folder, string name, string text, string title = null, string description = null)
        {
            title = title ?? ResolveDisplayText(ReadPartDisplayField(text, "title") ?? name);
            description = description ?? ResolveDisplayText(ReadPartDisplayField(text, "description"));
            string titleKey = LocalizationKey(name, "title"), descriptionKey = LocalizationKey(name, "description");
            var localization = new StringBuilder();
            localization.AppendLine("Localization").AppendLine("{").AppendLine("\ten-us").AppendLine("\t{");
            localization.Append("\t\t").Append(titleKey).Append(" = ").AppendLine(LocalizationValue(title));
            localization.Append("\t\t").Append(descriptionKey).Append(" = ").AppendLine(LocalizationValue(description));
            localization.AppendLine("\t}").AppendLine("}");
            File.WriteAllText(Path.Combine(folder, "Localization.cfg"), localization.ToString(), new UTF8Encoding(false));
            text = SetPartDisplayField(text, "title", titleKey);
            text = SetPartDisplayField(text, "description", descriptionKey);
            File.WriteAllText(Path.Combine(folder, "part.cfg"), text, new UTF8Encoding(false));
        }
        // New files are not yet registered with KSP's localizer during live compilation or export management.
        internal static string ResolveExportLocalization(string folder, string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("#LOC_PartSculptor_", StringComparison.Ordinal)) return value;
            string path = Path.Combine(folder, "Localization.cfg");
            if (File.Exists(path))
                foreach (string line in File.ReadLines(path))
                {
                    string trimmed = line.TrimStart();
                    int equals = trimmed.IndexOf('=');
                    if (equals >= 0 && trimmed.Substring(0, equals).TrimEnd() == value)
                        return trimmed.Substring(equals + 1).TrimStart(' ', '\t');
                }
            return ResolveDisplayText(value);
        }
        static void WriteConfigNode(StringBuilder text, ConfigNode node, int depth)
        {
            string indent = new string('\t', depth);
            text.Append(indent).AppendLine(node.name);
            text.Append(indent).AppendLine("{");
            foreach (ConfigNode.Value value in node.values)
                text.Append(indent).Append('\t').Append(value.name).Append(" = ").AppendLine(value.name == "description"
                    ? (value.value ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n") : value.value);
            foreach (ConfigNode child in node.nodes) WriteConfigNode(text, child, depth + 1);
            text.Append(indent).AppendLine("}");
        }
        internal static void ValidateEditedConfig(string text, string name, bool generated = false, bool welded = false)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("The config is empty.");
            // ConfigNode.Parse can be forgiving of incomplete braces. Check structural
            // lines first; braces in values and // comments are not node delimiters.
            int depth = 0;
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) line = line.Substring(0, comment);
                    if (line.IndexOf('=') >= 0) continue;
                    foreach (char c in line)
                    {
                        if (c == '{') ++depth;
                        else if (c == '}' && --depth < 0) throw new InvalidOperationException("Unmatched closing brace.");
                    }
                }
            }
            if (depth != 0) throw new InvalidOperationException("Unmatched config braces. Put node braces on separate lines from values.");
            ConfigNode root = ConfigNode.Parse(text);
            if (root == null) throw new InvalidOperationException("Cannot parse the config.");
            ConfigNode cfg;
            if (root.name == "PART") cfg = root;
            else
            {
                ConfigNode[] parts = root.GetNodes("PART");
                if (parts.Length != 1 || root.nodes.Count != 1 || root.values.Count != 0)
                    throw new InvalidOperationException("The export config must contain exactly one PART block.");
                cfg = parts[0];
            }
            if (cfg.GetValues("name").Length != 1 || cfg.GetValue("name") != name)
                throw new InvalidOperationException("The PART name must match the export name. Change the name in the export dialog instead.");
            ConfigNode[] models = cfg.GetNodes("MODEL");
            if (models.Length != 1 || models[0].GetValues("model").Length != 1 || models[0].GetValue("model") != (welded ? WeldExportDirectory + "/" + name + "/model" : ExportDirectory + "/" + name + "/model") || cfg.GetValue("mesh") != null)
                throw new InvalidOperationException("Keep the generated MODEL path and do not add a legacy mesh entry.");
            foreach (string key in new[] { "scale", "rescaleFactor" })
            {
                double scale;
                if (cfg.GetValues(key).Length != 1 || !double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) || scale != 1d)
                    throw new InvalidOperationException("Keep " + key + " = 1; the model is already scaled.");
            }
            if (welded) ValidateWeldControlSurfaceConfig(cfg);
            if (welded) ValidateWeldWheelConfig(cfg);
            int markers = 0, sculptors = 0;
            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
            {
                string type = module.GetValue("name");
                if (string.IsNullOrEmpty(type) || module.GetValues("name").Length != 1)
                    throw new InvalidOperationException("Each MODULE needs one name.");
                if (type == "ExcludePartSculptor") ++markers;
                else if (generated && type == "ModulePartSculptor") ++sculptors;
                else if (Baked.Contains(type) && !AlwaysOmit.Contains(type)) throw new InvalidOperationException("Cannot re-add baked module: " + type);
            }
            if (generated)
            {
                if (sculptors != 1 || markers != 0 || cfg.GetValues("PartSculptorBakedExport").Length != 0)
                    throw new InvalidOperationException("Generated parts require exactly one ModulePartSculptor and no baked-export exclusion markers.");
            }
            // Normal exports no longer require an opt-out; an explicit manual opt-out is still allowed.
            else if (markers > 1)
                throw new InvalidOperationException("Use at most one ExcludePartSculptor module.");
            double mass;
            if (cfg.GetValues("mass").Length != 1 || !double.TryParse(cfg.GetValue("mass"), NumberStyles.Float, CultureInfo.InvariantCulture, out mass) || !(mass > 0) || double.IsInfinity(mass))
                throw new InvalidOperationException("The exported part needs a positive, finite mass.");
        }
        static ConfigNode Copy(ConfigNode source) { return Copy(source, source.name); }
        static ConfigNode Copy(ConfigNode source, string name)
        {
            var result = new ConfigNode(name);
            foreach (ConfigNode.Value v in source.values) result.AddValue(v.name, v.value);
            foreach (ConfigNode child in source.nodes) result.AddNode(Copy(child));
            return result;
        }
        static bool SkipValue(string key)
        {
            return key == "mesh" || key == "scale" || key == "rescaleFactor" || key == "node_attach" ||
                key.StartsWith("node_stack_", StringComparison.Ordinal) || key == "name" || key == "title" ||
                key == "mass" || key == "cost" || key == "CrewCapacity" || key == "CoMOffset" ||
                key == "CoLOffset" || key == "CoPOffset" || key == "PartSculptorBakedExport";
        }
        static void CopyLiveNumbers(ConfigNode source, ConfigNode dest, object live, bool partFields = false)
        {
            // Only numeric/vector values already declared in the original config;
            // never copy a PartModule's saved runtime state (events, crew, staging, etc.).
            foreach (ConfigNode.Value v in source.values)
            {
                if (partFields && SkipValue(v.name)) continue;
                double original;
                Vector3 originalVector;
                bool numeric = double.TryParse(v.value, NumberStyles.Float, CultureInfo.InvariantCulture, out original);
                bool vector = B9PartSwitchSupport.TryReadNodeVector(v.value, out originalVector);
                if (!numeric && !vector) continue;
                var member = ExponentBinding.FindMember(live.GetType(), v.name);
                if (member == null) continue;
                object value = ExponentBinding.Read(member, live);
                double number;
                if (numeric && ExponentBinding.Number(value, out number)) dest.SetValue(v.name, Number(number), true);
                else if (vector && value is Vector3) dest.SetValue(v.name, Vector((Vector3)value), true);
            }
        }
        static ConfigNode BuildConfig(Part part, string name, ExportPlan plan, double mass, double dryCost)
        {
            ConfigNode source = plan.Source;
            var cfg = new ConfigNode("PART");
            foreach (ConfigNode.Value v in source.values)
                if (!SkipValue(v.name)) cfg.AddValue(v.name, v.value);
            // In original mode these fields must come from disk, not patched runtime values.
            // Geometry and explicitly baked additive properties below still use the live part.
            if (!plan.UseOriginalConfig) CopyLiveNumbers(source, cfg, part, true);
            cfg.AddValue("name", name);
            cfg.AddValue("title", name);
            cfg.AddValue("scale", "1");
            cfg.AddValue("rescaleFactor", "1");
            cfg.AddValue("mass", Number(mass));
            if (mass <= 0) throw new InvalidOperationException("Exported dry mass must be positive.");
            cfg.AddValue("CrewCapacity", part.CrewCapacity.ToString(CultureInfo.InvariantCulture));
            cfg.AddValue("CoMOffset", Vector(part.CoMOffset));
            cfg.AddValue("CoLOffset", Vector(part.CoLOffset));
            cfg.AddValue("CoPOffset", Vector(part.CoPOffset));

            cfg.AddNode("MODEL").AddValue("model", ExportDirectory + "/" + name + "/model");
            // Do not copy stale DRAG_CUBE or MODEL, NODE, variant, or sculpting records.
            // Rebuild ordinary stack and surface nodes from their current part-local geometry.
            foreach (AttachNode node in part.attachNodes)
                if (node != null && node != part.srfAttachNode) AddNode(cfg, source, "node_stack_" + node.id, node);
            if (part.srfAttachNode != null) AddNode(cfg, source, "node_attach", part.srfAttachNode);
            double cost = dryCost;
            foreach (PartResource r in part.Resources)
            {
                if (r == null || r.info == null) continue;
                ConfigNode resource = null;
                foreach (ConfigNode candidate in source.GetNodes("RESOURCE"))
                    if (candidate.GetValue("name") == r.resourceName) { resource = Copy(candidate); break; }
                if (resource == null) resource = new ConfigNode("RESOURCE");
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
                if (choice.Remove) continue;
                if (choice.Required || choice.Config == null || choice.Live == null)
                    throw new InvalidOperationException("Unsupported module retained: " + choice.Label);
                ConfigNode copy = Copy(choice.Config);
                CopyLiveNumbers(choice.Config, copy, choice.Live);
                cfg.AddNode(copy);
            }
            if (!plan.RemoveIVA)
                foreach (ConfigNode iva in source.GetNodes("INTERNAL")) cfg.AddNode(Copy(iva));
            RemoveExcludedExportModules(cfg);
            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }
        static void AddNode(ConfigNode cfg, ConfigNode source, string key, AttachNode node)
        {
            if (node == null) return;
            if (!ValidName.IsMatch(key)) throw new InvalidOperationException("Unsupported attachment node ID: " + key);
            string text = Vector(node.position) + ", " + Vector(node.orientation) + ", " + node.size.ToString(CultureInfo.InvariantCulture);
            // Preserve optional attach-method/crossfeed/rigid flags from legacy node syntax.
            string original = source.GetValue(key);
            if (original != null)
            {
                string[] fields = original.Split(',');
                for (int i = 7; i < fields.Length; ++i) text += ", " + fields[i].Trim();
            }
            cfg.AddValue(key, text);
        }
    }

    internal sealed partial class StaticMuWriter
    {
        const int Child = 0, EndChild = 1, AnimationRecord = 2, Filter = 7, RendererRecord = 8, Materials = 10,
            SkinnedRendererRecord = 9, BoneWeights = 20, BindPoses = 21,
            Textures = 12, MeshStart = 13, Vertices = 14, UV = 15, UV2 = 16, Normals = 17,
            Tangents = 18, Triangles = 19, MeshEnd = 22, LightRecord = 23, TagLayer = 24, MeshColliderRecord = 25,
            SphereRecord = 26, CapsuleRecord = 27, BoxRecord = 28, VertexColors = 32;
        Part part;
        readonly string gameData, folder;
        readonly bool freezeEffects, removeIVA;

        FaceMorphSupport morph;
        readonly List<Material> materials = new List<Material>();

        readonly List<TextureRecord> textures = new List<TextureRecord>();
        int renderCount, solidCount;
        // Prepared once per source, only during export (never in the window GUI).
        readonly Dictionary<Collider, bool> exportColliders = new Dictionary<Collider, bool>();

        readonly List<string> colliderDiagnostics = new List<string>();
        sealed class TextureRecord { internal Texture Texture; internal bool Normal; internal string FileName; }
        internal StaticMuWriter(Part part, string gameData, string folder, bool freezeEffects, bool removeIVA, FaceMorphSupport morph)
        { this.part = part; this.gameData = gameData; this.folder = folder; this.freezeEffects = freezeEffects; this.removeIVA = removeIVA; this.morph = morph; }
        internal void Save(Transform model, string path, string name)
        {
            bakeSkinnedMeshes = false;
            using (var w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
            {
                w.Write(76543); w.Write(5); w.Write(name);
                TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                PrepareExportColliders(model);
                w.Write(Child); WriteObject(w, model); w.Write(EndChild);
                ValidateGeometry(0, 0);
                w.Write(Materials); w.Write(materials.Count);
                foreach (Material material in materials) WriteMaterial(w, material);
                w.Write(Textures); w.Write(textures.Count);
                foreach (TextureRecord texture in textures) { w.Write(texture.FileName); w.Write(texture.Normal ? 1 : 0); }
            }
        }
        internal static void SaveGenerated(GeneratedPrimitive primitive,string path,string name)
        {
            // Use an actual KSP diffuse material with an exported neutral texture.
            // No source part, texture database lookup, or live editor collider needed.
            var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                var color=new Color(.74f,.74f,.74f,1);texture.SetPixels(new[]{color,color,color,color});texture.Apply();
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path),"generated.png"),texture.EncodeToPNG());
            }
            finally{UnityEngine.Object.Destroy(texture);}
            using(var w=new BinaryWriter(File.Create(path),new UTF8Encoding(false)))
            {
                w.Write(76543);w.Write(5);w.Write(name);TransformRecord(w,name,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                if(primitive.Leaves.Count>0)
                {
                    int leafIndex=0;
                    foreach(var leaf in primitive.Leaves)
                    {
                        w.Write(Child);TransformRecord(w,"door_leaf_"+leafIndex++,leaf.Pivot,Quaternion.identity,Vector3.one,"Untagged",0);
                        w.Write(Child);TransformRecord(w,"generated_surface",Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                        Mesh leafVisual=leaf.Visual.ToMesh(true);
                        try{w.Write(Filter);WriteMesh(w,leafVisual,true);}finally{UnityEngine.Object.Destroy(leafVisual);}
                        w.Write(RendererRecord);w.Write((byte)1);w.Write((byte)1);w.Write(1);w.Write(0);w.Write(EndChild);
                        int ci=0;foreach(var section in leaf.Colliders)
                        {
                            w.Write(Child);TransformRecord(w,"COL_"+ci++,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                            Mesh leafCollider=section.ToMesh(false);
                            try{w.Write(MeshColliderRecord);w.Write((byte)0);w.Write((byte)1);WriteMesh(w,leafCollider,false);}finally{UnityEngine.Object.Destroy(leafCollider);}
                            w.Write(EndChild);
                        }
                        w.Write(EndChild);
                    }
                }
                else
                {
                w.Write(Child);TransformRecord(w,"generated_surface",Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                Mesh visual=primitive.Visual.ToMesh(true);
                try{w.Write(Filter);WriteMesh(w,visual,true);}finally{UnityEngine.Object.Destroy(visual);}
                w.Write(RendererRecord);w.Write((byte)1);w.Write((byte)1);w.Write(1);w.Write(0);w.Write(EndChild);
                int index=0;
                foreach(var section in primitive.Colliders)
                {
                    w.Write(Child);TransformRecord(w,"COL_"+index++,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                    Mesh collider=section.ToMesh(false);
                    try{w.Write(MeshColliderRecord);w.Write((byte)0);w.Write((byte)1);WriteMesh(w,collider,false);}finally{UnityEngine.Object.Destroy(collider);}
                    w.Write(EndChild);
                }
                }
                w.Write(Materials);w.Write(1);w.Write("Generated diffuse");w.Write("KSP/Diffuse");w.Write(1);
                w.Write("_MainTex");w.Write(4);w.Write(0);V2(w,Vector2.one);V2(w,Vector2.zero);
                w.Write(Textures);w.Write(1);w.Write("generated.png");w.Write(0);
            }
        }

        static void F(BinaryWriter w, float v)
        { if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidOperationException("Mesh contains a non-finite coordinate."); w.Write(v); }
        static void V(BinaryWriter w, Vector3 v) { F(w, v.x); F(w, v.y); F(w, v.z); }
        static void V2(BinaryWriter w, Vector2 v) { F(w, v.x); F(w, v.y); }
        static void V4(BinaryWriter w, Vector4 v) { F(w, v.x); F(w, v.y); F(w, v.z); F(w, v.w); }
        static void TransformRecord(BinaryWriter w, string name, Vector3 p, Quaternion q, Vector3 s, string tag, int layer)
        {
            w.Write(name); V(w, p); V4(w, new Vector4(q.x, q.y, q.z, q.w)); V(w, s);
            w.Write(TagLayer); w.Write(tag); w.Write(layer);
        }
        // A trigger-only source can contribute visuals and interaction volumes to a
        // weld without contributing physical collision. Require positive prefab
        // evidence rather than treating any failed collider export as acceptable.
        // Check owned active objects outside the model too: an omitted physical
        // collider there must not be mistaken for an intentionally trigger-only part.
        bool HasAuthoredTriggerOnlyGeometry(Transform model)
        {
            bool hasAuthoredTrigger = false;
            foreach (Collider c in part.GetComponentsInChildren<Collider>(false))
            {
                if (c == null || !c.gameObject.activeInHierarchy || c.GetComponentInParent<Part>() != part ||
                    IsSurfaceAttachHelper(c.transform)) continue;
                Collider original = FindPrefabCollider(part, c);
                if (!c.isTrigger || original == null || !original.isTrigger) return false;
                MeshCollider mc = c as MeshCollider;
                if (mc != null && !FaceMorphSupport.IsAuxiliaryCollision(c.transform) &&
                    ((morph != null && morph.IsExportBodyCollider(mc)) || FaceMorphSupport.IsConventionalExportBody(mc)))
                    return false;
                if (!c.enabled || !original.enabled || !SupportedCollider(c) ||
                    (c.transform != model && !c.transform.IsChildOf(model))) continue;
                bool exportedTrigger;
                if (removeIVA || (exportColliders.TryGetValue(c, out exportedTrigger) && exportedTrigger))
                    hasAuthoredTrigger = true;
            }
            return hasAuthoredTrigger;
        }

        void ValidateGeometry(int beforeRender, int beforeSolid, bool visualOnly = false)
        {
            string label = part.partInfo != null ? part.partInfo.title + " (" + part.name + ")" : part.name;
            if (renderCount == beforeRender || (!visualOnly && solidCount == beforeSolid))
                DumpColliderDiagnostics();
            if (renderCount == beforeRender)
                throw new InvalidOperationException("Selected part has no exportable visible geometry: " + label);
            if (!visualOnly && solidCount == beforeSolid)
                throw new InvalidOperationException("Selected part has no exportable solid collider: " + label +
                    ". See KSP.log for Export collider: entries.");
        }

        // Match by part-relative transform path (including repeated sibling names)
        // and ordinal among components of the exact same collider type.
        static Collider FindPrefabCollider(Part owner, Collider live)
        {
            Transform original = FaceMorphSupport.PrefabTransform(owner, live.transform);
            if (original == null) return null;
            Type type = live.GetType();
            Component[] candidates = live.transform.GetComponents(type);
            int index = Array.IndexOf(candidates, (Component)live);
            Component[] native = original.GetComponents(type);
            return index >= 0 && index < native.Length ? native[index] as Collider : null;
        }

        static string ColliderPath(Transform t)
        {
            string path = t.name;
            while (t.parent != null && t.GetComponent<Part>() == null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        void LogExportCollider(Collider c, Collider original, string reason)
        {
            string message = "Export collider: " + part.name + "; path=" + ColliderPath(c.transform) +
                "; type=" + c.GetType().Name + "; active=" + c.gameObject.activeInHierarchy +
                "; enabled=" + c.enabled + "; trigger=" + c.isTrigger +
                "; prefab=" + (original == null ? "no match" : "enabled=" + original.enabled + ", trigger=" + original.isTrigger) +
                "; " + reason;
            colliderDiagnostics.Add(message);
            if (Settings.DebugLogChanges) Log.Info(message);
        }

        // The shared logger defaults to ERROR. Dump the complete inventory on
        // failure even with debugLogChanges off; normal exports stay quiet.
        void DumpColliderDiagnostics()
        {
            if (colliderDiagnostics.Count == 0)
                Log.Error("Export collider: " + part.name + "; no owned colliders found.");
            else
                foreach (string message in colliderDiagnostics) Log.Error(message);
        }

        static bool IsSurfaceAttachHelper(Transform t)
        {
            for (; t != null && t.GetComponent<Part>() == null; t = t.parent)
                if (t.name.IndexOf("Surface Attach Collider", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static bool SupportedCollider(Collider c)
        {
            MeshCollider mc = c as MeshCollider;
            if (mc != null)
                return mc.convex && mc.sharedMesh != null && mc.sharedMesh.isReadable &&
                    mc.sharedMesh.vertexCount > 0 && mc.sharedMesh.subMeshCount > 0;
            return c is BoxCollider || c is SphereCollider || c is CapsuleCollider;
        }

        static string EvaTag(string tag)
        {
            if (string.Equals(tag, "Airlock", StringComparison.OrdinalIgnoreCase)) return "Airlock";
            if (string.Equals(tag, "Ladder", StringComparison.OrdinalIgnoreCase)) return "Ladder";
            return null;
        }

        void PrepareExportColliders(Transform model)
        {
            exportColliders.Clear();
            weldEvaTags.Clear();
            detachedEvaColliders.Clear();
            colliderDiagnostics.Clear();
            var recovery = new List<Collider>();
            var disabledRings = new List<MeshCollider>();
            bool hasSolid = false;
            foreach (Collider c in bakeSkinnedMeshes ? model.GetComponentsInChildren<Collider>(false) : part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part) continue;
                Collider original = FindPrefabCollider(part, c);
                if (!c.transform.IsChildOf(model) && c.transform != model)
                { LogExportCollider(c, original, "skipped: outside exported model hierarchy"); continue; }
                if (!c.gameObject.activeInHierarchy)
                { LogExportCollider(c, original, "skipped: inactive model object"); continue; }
                if (IsSurfaceAttachHelper(c.transform))
                { LogExportCollider(c, original, "skipped: surface attachment helper"); continue; }
                if (bakeSkinnedMeshes && staticLegWheelColliders.Contains(c))
                { LogExportCollider(c, original, "[weld-leg] wheel controller collider replaced by static contact"); continue; }
                if (bakeSkinnedMeshes && staticLegFeet.Contains(c))
                {
                    exportColliders.Add(c, false);
                    hasSolid = true;
                    LogExportCollider(c, original, "[weld-leg] authored foot exported as solid");
                    continue;
                }
                // EVA volumes may be disabled on an otherwise active editor
                // object. Recover only with explicit trigger evidence, using
                // the live shape and transform, never prefab geometry.
                // Do this before generic auxiliary/solid recovery so the EVA
                // collider cannot be mistaken for a physical body collider.
                string evaTag = bakeSkinnedMeshes ? WeldEvaTag(c, original) : null;
                if (evaTag != null)
                {
                    if (removeIVA)
                    { LogExportCollider(c, original, "skipped: EVA interaction (static weld)"); continue; }
                    if (evaTag == "Airlock" && c != retainedWeldHatch)
                    { LogExportCollider(c, original, "skipped: unselected airlock"); continue; }
                    if (!CanRecoverEva(c, original))
                    {
                        LogExportCollider(c, original, "skipped: disabled EVA collider without reliable trigger evidence");
                        WeldVariantLog.Info("[weld-eva] skipped disabled " + evaTag + "; path=" + ColliderPath(c.transform));
                        continue;
                    }
                    if (!SupportedCollider(c))
                    {
                        DumpColliderDiagnostics();
                        throw new InvalidOperationException("Unsupported EVA trigger collider: " + part.name + "/" + c.name);
                    }
                    exportColliders.Add(c, true);
                    weldEvaTags[c.transform] = evaTag;
                    LogExportCollider(c, original, "exported EVA trigger: " + evaTag);
                    WeldVariantLog.Info("[weld-eva] source=" + weldSourceIndex + "; path=" + ColliderPath(c.transform) +
                        "; tag=" + evaTag + "; layer=" + EvaTriggerLayer + "; trigger=True; liveTag=" + c.gameObject.tag +
                        "; liveLayer=" + c.gameObject.layer + "; liveEnabled=" + c.enabled +
                        "; prefabTag=" + (original == null ? "no match" : original.gameObject.tag));
                    continue;
                }
                if (IsMovingWeldDrillCollider(c))
                {
                    if (!c.enabled)
                    {
                        LogExportCollider(c, original, "[weld-drill-collider] skipped disabled moving drill collider");
                        continue;
                    }
                    if (!SupportedCollider(c))
                    {
                        DumpColliderDiagnostics();
                        throw new InvalidOperationException("Unsupported moving drill collider: " + part.name + "/" + c.name);
                    }
                    exportColliders.Add(c, true);
                    LogExportCollider(c, original, "[weld-drill-collider] moving drill collider exported as trigger");
                    Log.Info("[weld-drill-collider] " + ColliderPath(c.transform) + "; liveTrigger=" + c.isTrigger + "; exportedTrigger=True");
                    continue;
                }
                MeshCollider mc = c as MeshCollider;
                Collider nativePrimitive = mc != null && morph != null ? morph.ExportProxyNative(mc) : null;
                if (nativePrimitive != null) original = FindPrefabCollider(part, nativePrimitive);
                bool prefabSolid = original != null && original.enabled && !original.isTrigger;
                // A model or ancestor name is only a heuristic. A matched,
                // enabled solid prefab collider is stronger evidence of a body
                // collider (e.g. InflatableAirlock/Top). Explicit EVA tags and
                // the drill-specific policy above still take precedence.
                bool auxiliaryByNameOrTag = FaceMorphSupport.IsAuxiliaryCollision(c.transform);
                bool auxiliary = auxiliaryByNameOrTag && (!prefabSolid || WeldEvaTag(c, original) != null);
                if (auxiliaryByNameOrTag && !auxiliary)
                    LogExportCollider(c, original, "solid prefab overrides auxiliary name heuristic");
                bool knownBody = !auxiliary && mc != null &&
                    ((morph != null && morph.IsExportBodyCollider(mc)) || FaceMorphSupport.IsConventionalExportBody(mc));
                // Auxiliary volumes may be retained as triggers with IVA, but
                // must never become solid simply because editor state changed.
                bool trigger = auxiliary || (c.isTrigger && !prefabSolid && !knownBody);
                if (!c.enabled)
                {
                    if (auxiliary || (morph != null && morph.IsReplacedExportCollider(c)))
                    { LogExportCollider(c, original, "skipped: disabled auxiliary or replaced native collider"); continue; }
                    if (prefabSolid && SupportedCollider(c)) recovery.Add(c);
                    else if (mc != null && morph != null && morph.ExportRingParent(mc) != null && SupportedCollider(c)) disabledRings.Add(mc);
                    else LogExportCollider(c, original, "skipped: disabled without supported solid prefab match");
                    continue;
                }
                if (trigger && removeIVA)
                { LogExportCollider(c, original, "skipped: interaction/trigger volume (IVA removed)"); continue; }
                if (!SupportedCollider(c))
                {
                    LogExportCollider(c, original, "rejected: unsupported collider or missing/unreadable/non-convex mesh");
                    // Do not silently omit active collision geometry. Keep the
                    // writer's validation/error behavior for unsupported shapes.
                    DumpColliderDiagnostics();
                    throw new InvalidOperationException("Unsupported or unreadable export collider: " + part.name + "/" + c.name + ". See KSP.log.");
                }
                exportColliders.Add(c, trigger);
                if (!trigger) hasSolid = true;
                LogExportCollider(c, original, trigger ? "exported as trigger (not a solid)" :
                    c.isTrigger ? "exported as solid: editor trigger restored" : "exported as solid");
            }
            // Only recover temporarily disabled native body colliders when the
            // source otherwise has no solid. Never enable a GameObject or edit
            // a live/prefab collider. Use the current live shape, not prefab mesh.
            foreach (Collider c in recovery)
            {
                if (!hasSolid) exportColliders.Add(c, false);
                LogExportCollider(c, FindPrefabCollider(part, c), hasSolid ?
                    "skipped: disabled, another active solid exists" : "exported as solid: disabled body recovered from prefab");
            }
            foreach (MeshCollider c in disabledRings)
            {
                bool parentTrigger;
                MeshCollider parent = morph.ExportRingParent(c);
                if (parent != null && exportColliders.TryGetValue(parent, out parentTrigger) && !parentTrigger && !hasSolid)
                {
                    exportColliders.Add(c, false);
                    LogExportCollider(c, null, "exported as solid: recovered ring section");
                }
                else LogExportCollider(c, null, "skipped: disabled ring section");
            }
            PrepareDetachedEvaColliders(model);
        }

        void WriteObject(BinaryWriter w, Transform t)
        {
            // The live hierarchy is the sole authority. Never serialize an inactive
            // object, even if a variant definition would enable it on the prefab.
            if (!t.gameObject.activeInHierarchy || t.GetComponentInParent<Part>() != part)
                throw new InvalidOperationException("Inactive or foreign export object: " + t.name);
            // KSP applies editor selection layers at runtime. Keep interaction tags
            // but do not bake temporary editor layers into the new asset.
            string exportName;
            if (weldTransformNames == null || !weldTransformNames.TryGetValue(t.name, out exportName)) exportName = t.name;
            string evaTag;
            bool eva = weldEvaTags.TryGetValue(t, out evaTag);
            // A static weld has no EVA functionality. Do not leave a dangling
            // Airlock/Ladder tag on a transform whose trigger was omitted.
            string exportTag = eva ? evaTag : (bakeSkinnedMeshes && EvaTag(t.tag) != null ? "Untagged" : t.tag);
            int exportLayer = eva ? EvaTriggerLayer : 0;
            TransformRecord(w, exportName, t.localPosition, t.localRotation, t.localScale, exportTag, exportLayer);
            if (!bakeSkinnedMeshes && t.GetComponent<SkinnedMeshRenderer>() != null)
                throw new InvalidOperationException("Skinned meshes are not supported: " + t.name);
            if (!freezeEffects && (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null || t.GetComponent<Light>() != null || t.GetComponent<ParticleSystem>() != null))
                throw new InvalidOperationException("Animated/effect model: " + t.name + ". Use Static snapshot to freeze visible geometry.");
            if (bakeSkinnedMeshes && weldLightSource)
            {
                Light light = t.GetComponent<Light>();
                if (light != null) WriteWeldLight(w, light);
            }
            MeshRenderer renderer = t.GetComponent<MeshRenderer>();
            MeshFilter filter = t.GetComponent<MeshFilter>();
            bool hasVisual = renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy;
            if (hasVisual)
            {
                if (filter == null || filter.sharedMesh == null) throw new InvalidOperationException("Missing visual mesh: " + t.name);
                WriteVisualMesh(w, renderer, filter.sharedMesh);
            }
            if (bakeSkinnedMeshes)
            {
                int skinIndex = 0;
                foreach (SkinnedMeshRenderer skin in t.GetComponents<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || !skin.gameObject.activeInHierarchy) continue;
                    // Keep the original transform for the first visual. If a regular
                    // renderer or another skin is present, give it an identity child
                    // instead of writing duplicate mesh/renderer records on one object.
                    if (hasVisual)
                    {
                        w.Write(Child);
                        TransformRecord(w, exportName + "_skin_" + ++skinIndex, Vector3.zero, Quaternion.identity, Vector3.one, eva ? "Untagged" : exportTag, 0);
                    }
                    if (currentWeldSource != null && currentWeldSource.PreservedWeldSkins.Contains(skin))
                        WriteNativeWeldSkin(w, skin);
                    else WriteBakedSkin(w, skin);
                    if (hasVisual) w.Write(EndChild);
                    hasVisual = true;
                }
            }
            // Multiple colliders on a transform need independent MU child records.
            int colliderIndex = 0;
            foreach (Collider c in t.GetComponents<Collider>().OrderByDescending(c => bakeSkinnedMeshes && c == retainedWeldHatch))
            {
                bool trigger;
                if (!exportColliders.TryGetValue(c, out trigger)) continue;
                if (colliderIndex++ == 0) WriteCollider(w, c, trigger);
                else
                {
                    w.Write(Child);
                    if (eva && evaTag == "Airlock")
                        TransformRecord(w, t.name + "_collision_" + colliderIndex, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    else
                        TransformRecord(w, t.name + "_collision_" + colliderIndex, Vector3.zero, Quaternion.identity, Vector3.one, exportTag, exportLayer);
                    WriteCollider(w, c, trigger);
                    w.Write(EndChild);
                }
                if (bakeSkinnedMeshes && c == retainedWeldHatch) ++writtenWeldHatches;
                if (bakeSkinnedMeshes && trigger && evaTag == "Ladder") ++writtenWeldLadders;
                if (!trigger) ++solidCount;
            }
            List<KeyValuePair<Vector3, float>> legProxies;
            if (bakeSkinnedMeshes && staticLegSpheres.TryGetValue(t, out legProxies))
            {
                int legIndex = 0;
                foreach (var proxy in legProxies)
                {
                    w.Write(Child);
                    TransformRecord(w, exportName + "_static_leg_" + ++legIndex, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    w.Write(SphereRecord); w.Write((byte)0); F(w, proxy.Value); V(w, proxy.Key);
                    w.Write(EndChild);
                    ++solidCount;
                }
            }
            foreach (Transform child in t)
                if (child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part)
                {
                    string wrapper;
                    if (currentWeldSource != null && currentWeldSource.AnimationParents.TryGetValue(child, out wrapper))
                    {
                        w.Write(Child);
                        TransformRecord(w, wrapper, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                        w.Write(Child); WriteObject(w, child); w.Write(EndChild);
                        w.Write(EndChild);
                    }
                    else { w.Write(Child); WriteObject(w, child); w.Write(EndChild); }
                }
            WriteLegacyTransforms(w, t);
        }

        void WriteBakedSkin(BinaryWriter w, SkinnedMeshRenderer skin)
        {
            if (skin.sharedMesh == null)
                throw new InvalidOperationException("Missing skinned visual mesh: " + part.name + "/" + skin.name);
            var bakedMesh = new Mesh();
            try
            {
                // Unity 2019 can bake the hierarchy scale into the vertex positions.
                // The MU retains that same hierarchy, so remove the baked scale when
                // the live renderer bounds show it has already been applied.
                skin.BakeMesh(bakedMesh);
                NormalizeBakedSkin(skin, bakedMesh);
                WriteVisualMesh(w, skin, bakedMesh);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Unable to bake skinned mesh: " + part.name + "/" + skin.name + ". " + ex.Message, ex);
            }
            finally { UnityEngine.Object.Destroy(bakedMesh); }
        }
        // Compare the two coordinate conventions against the live renderer. Some
        // skins already return unscaled local vertices; do not divide those again.
        // Use complete hierarchy matrices rather than localScale: ReStock often
        // places a factor of ten on a parent, not the renderer itself.
        static void NormalizeBakedSkin(SkinnedMeshRenderer skin, Mesh mesh)
        {
            Transform t = skin.transform;
            Matrix4x4 localToWorld = t.localToWorldMatrix;
            Matrix4x4 poseOnly = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            Matrix4x4 correction = t.worldToLocalMatrix * poseOnly;
            float determinant = correction.determinant;
            if (float.IsNaN(determinant) || float.IsInfinity(determinant) || determinant == 0f)
                throw new InvalidOperationException("Invalid baked skin transform: " + skin.name);
            Vector3[] vertices = mesh.vertices;
            if (vertices.Length == 0)
                throw new InvalidOperationException("Empty baked skin: " + skin.name);
            Bounds live = skin.bounds;
            Bounds rawWorld = SkinWorldBounds(vertices, localToWorld);
            Bounds poseWorld = SkinWorldBounds(vertices, poseOnly);
            float rawError = SkinBoundsError(rawWorld, live);
            float poseError = SkinBoundsError(poseWorld, live);
            // Skin bounds can be conservative. Only correct if there is clear
            // evidence of duplicated scaling rather than a small bounds difference.
            bool correct = rawError > 0.05f && poseError < rawError * 0.8f;
            if (correct)
            {
                for (int i = 0; i < vertices.Length; ++i)
                    vertices[i] = correction.MultiplyVector(vertices[i]);
                mesh.vertices = vertices;
                // For a non-uniform or mirrored hierarchy, normals transform
                // by inverse transpose, tangents by the vertex linear transform.
                Matrix4x4 normalMatrix = correction.inverse.transpose;
                Vector3[] normals = mesh.normals;
                for (int i = 0; i < normals.Length; ++i)
                    normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
                if (normals.Length == vertices.Length) mesh.normals = normals;
                Vector4[] tangents = mesh.tangents;
                for (int i = 0; i < tangents.Length; ++i)
                {
                    Vector4 v = tangents[i];
                    Vector3 direction = correction.MultiplyVector(new Vector3(v.x, v.y, v.z)).normalized;
                    tangents[i] = new Vector4(direction.x, direction.y, direction.z,
                        determinant < 0f ? -v.w : v.w);
                }
                if (tangents.Length == vertices.Length) mesh.tangents = tangents;
                mesh.RecalculateBounds();
            }
            WeldVariantLog.Info("[weld-skin] " + ColliderPath(t) + "; corrected=" + correct +
                "; hierarchyScale=" + t.lossyScale.ToString("F4") +
                "; live=" + Welded.GeometryBounds(live) +
                "; rawWorld=" + Welded.GeometryBounds(rawWorld) +
                "; poseWorld=" + Welded.GeometryBounds(poseWorld) +
                "; exportedLocal=" + Welded.GeometryBounds(mesh.bounds));
        }
        static Bounds SkinWorldBounds(Vector3[] vertices, Matrix4x4 matrix)
        {
            Bounds result = new Bounds(matrix.MultiplyPoint3x4(vertices[0]), Vector3.zero);
            for (int i = 1; i < vertices.Length; ++i)
                result.Encapsulate(matrix.MultiplyPoint3x4(vertices[i]));
            return result;
        }
        static float SkinBoundsError(Bounds candidate, Bounds live)
        {
            float size = Mathf.Max(live.size.magnitude, 0.00001f);
            return ((candidate.size - live.size).magnitude +
                (candidate.center - live.center).magnitude) / size;
        }

        void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh)
        { WriteVisualMesh(w, renderer, mesh, null); }
        void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh, SkinnedMeshRenderer nativeSkin)
        {
            if (!renderer.gameObject.activeInHierarchy || !renderer.enabled)
                throw new InvalidOperationException("Inactive or disabled export renderer: " + renderer.name);
            if (bakeSkinnedMeshes)
                if (MorphedPartExportWindow.logDetails) WeldVariantLog.Info("[weld-variant] source=" + weldSourceIndex + "; part=" + part.partInfo.name +
                    "; exportedMesh=" + ColliderPath(renderer.transform) + "; mesh=" + mesh.name +
                    "; vertices=" + mesh.vertexCount + "; active=" + renderer.gameObject.activeInHierarchy +
                    "; enabled=" + renderer.enabled + "; type=" + renderer.GetType().Name +
                    "; localScale=" + renderer.transform.localScale.ToString("F4") +
                    "; lossyScale=" + renderer.transform.lossyScale.ToString("F4") +
                    "; exportedBounds " + Welded.GeometryBounds(mesh.bounds) +
                    "; liveWorldBounds " + Welded.GeometryBounds(renderer.bounds));
            Material[] slots = renderer.sharedMaterials;
            // Unity permits extra materials on the last submesh as overlay passes.
            // Strip only the known transient selection shader; never substitute it
            // with a permanent material or modify the live mesh/renderer.
            var retainedSlots = new List<int>();
            for (int slot = 0; slot < slots.Length; ++slot)
            {
                Material m = slots[slot];
                if (m == null) throw new InvalidOperationException("Missing material: " + renderer.name);
                if (m.shader != null && string.Equals(m.shader.name, "ConformalDecals/SelectionGlow", StringComparison.Ordinal))
                {
                    WeldVariantLog.Info("[export-selection-glow] skipped; path=" + ColliderPath(renderer.transform) + "; slot=" + slot);
                    continue;
                }
                if (slot >= mesh.subMeshCount)
                    throw new InvalidOperationException("Material/submesh mismatch: " + renderer.name);
                retainedSlots.Add(slot);
            }
            if (slots.Length < mesh.subMeshCount)
                throw new InvalidOperationException("Material/submesh mismatch: " + renderer.name);
            if (retainedSlots.Count == 0) return;
            if (nativeSkin == null)
            {
                w.Write(Filter); WriteMesh(w, mesh, true, retainedSlots);
                w.Write(RendererRecord); w.Write((byte)(renderer.shadowCastingMode != ShadowCastingMode.Off ? 1 : 0));
                w.Write((byte)(renderer.receiveShadows ? 1 : 0));
            }
            else w.Write(SkinnedRendererRecord);
            w.Write(retainedSlots.Count);
            foreach (int slot in retainedSlots)
            {
                Material m = slots[slot];
                if (bakeSkinnedMeshes) m = SnapshotWeldMaterial(renderer, slot, m);
                int index = materials.IndexOf(m);
                if (index < 0) { index = materials.Count; materials.Add(m); }
                w.Write(index);
            }
            if (nativeSkin != null)
            {
                // MU v5 skin record: material indices, local bounds, quality,
                // offscreen flag, ordered bone names, then the weighted mesh.
                Bounds bounds = nativeSkin.localBounds;
                V(w, bounds.center); V(w, bounds.size);
                w.Write((int)nativeSkin.quality);
                w.Write((byte)1); // Recalculate bounds as the bones animate.
                Transform[] bones = nativeSkin.bones;
                w.Write(bones.Length);
                foreach (Transform bone in bones)
                    w.Write(MorphedPartExporter.WeldExportTransformName(currentWeldSource, bone));
                WriteMesh(w, mesh, true, retainedSlots, bones.Length);
            }
            ++renderCount;
        }

        static void WriteCollider(BinaryWriter w, Collider c, bool trigger)
        {
            byte flag = (byte)(trigger ? 1 : 0);
            var mc = c as MeshCollider;
            if (mc != null)
            {
                if (!mc.convex) throw new InvalidOperationException("Non-convex moving-part collider: " + c.name);
                w.Write(MeshColliderRecord); w.Write(flag); w.Write((byte)1); WriteMesh(w, mc.sharedMesh, false); return;
            }
            var box = c as BoxCollider;
            if (box != null) { w.Write(BoxRecord); w.Write(flag); V(w, box.size); V(w, box.center); return; }
            var sphere = c as SphereCollider;
            if (sphere != null) { w.Write(SphereRecord); w.Write(flag); F(w, sphere.radius); V(w, sphere.center); return; }
            var capsule = c as CapsuleCollider;
            if (capsule != null) { w.Write(CapsuleRecord); w.Write(flag); F(w, capsule.radius); F(w, capsule.height); w.Write(capsule.direction); V(w, capsule.center); return; }
            throw new InvalidOperationException("Unsupported collider: " + c.GetType().Name);
        }
        static void WriteMesh(BinaryWriter w, Mesh m, bool visual, List<int> retainedSlots = null, int boneCount = 0)
        {
            if (m == null || !m.isReadable || m.vertexCount == 0 || m.subMeshCount == 0) throw new InvalidOperationException("Missing or unreadable mesh.");
            int count = m.vertexCount;
            int submeshCount = retainedSlots == null ? m.subMeshCount : retainedSlots.Count;
            w.Write(MeshStart); w.Write(count); w.Write(submeshCount);
            w.Write(Vertices); foreach (Vector3 p in m.vertices) V(w, p);
            if (visual)
            {
                Vector2[] uv = m.uv; if (uv.Length == count) { w.Write(UV); foreach (Vector2 v in uv) V2(w, v); }
                Vector2[] uv2 = m.uv2; if (uv2.Length == count) { w.Write(UV2); foreach (Vector2 v in uv2) V2(w, v); }
                Vector3[] normals = m.normals; if (normals.Length == count) { w.Write(Normals); foreach (Vector3 v in normals) V(w, v); }
                Vector4[] tangents = m.tangents; if (tangents.Length == count) { w.Write(Tangents); foreach (Vector4 v in tangents) V4(w, v); }
                Color32[] colors = m.colors32; if (colors.Length == count) { w.Write(VertexColors); foreach (Color32 c in colors) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); } }
            }
            if (boneCount > 0)
            {
                BoneWeight[] weights = m.boneWeights;
                Matrix4x4[] poses = m.bindposes;
                if (weights.Length != count || poses.Length != boneCount)
                    throw new InvalidOperationException("Invalid weighted mesh data.");
                w.Write(BoneWeights);
                foreach (BoneWeight weight in weights)
                {
                    WriteBoneInfluence(w, weight.boneIndex0, weight.weight0, boneCount);
                    WriteBoneInfluence(w, weight.boneIndex1, weight.weight1, boneCount);
                    WriteBoneInfluence(w, weight.boneIndex2, weight.weight2, boneCount);
                    WriteBoneInfluence(w, weight.boneIndex3, weight.weight3, boneCount);
                    if (Mathf.Abs(weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3 - 1f) > 0.01f)
                        throw new InvalidOperationException("Unsupported non-normalized skin weights.");
                }
                w.Write(BindPoses); w.Write(poses.Length);
                foreach (Matrix4x4 pose in poses)
                    for (int row = 0; row < 4; ++row)
                        for (int column = 0; column < 4; ++column)
                            F(w, pose[row, column]);
            }
            for (int exportedSlot = 0; exportedSlot < submeshCount; ++exportedSlot)
            {
                int i = retainedSlots == null ? exportedSlot : retainedSlots[exportedSlot];
                if (m.GetTopology(i) != MeshTopology.Triangles) throw new InvalidOperationException("Only triangle meshes can be exported.");
                int[] indices = m.GetTriangles(i);
                w.Write(Triangles); w.Write(indices.Length);
                foreach (int index in indices) { if (index < 0 || index >= count) throw new InvalidOperationException("Invalid mesh index."); w.Write(index); }
            }
            w.Write(MeshEnd);
        }
        static void WriteBoneInfluence(BinaryWriter w, int index, float weight, int boneCount)
        {
            if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f || weight > 1f ||
                (weight > 0f && (index < 0 || index >= boneCount)))
                throw new InvalidOperationException("Invalid skin bone influence.");
            w.Write(weight == 0f ? 0 : index);
            F(w, weight);
        }
        void WriteMaterial(BinaryWriter w, Material m)
        {
            Shader shader = m.shader;
            if (shader == null || (!shader.name.StartsWith("KSP/", StringComparison.Ordinal) && !string.Equals(shader.name, "DepthMask", StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("Unsupported material shader: " + (shader == null ? "(none)" : shader.name));
            w.Write(m.name); w.Write(shader.name);
            // Material property table is variable length; collect serialized records first.
            using (var buffer = new MemoryStream())
            using (var b = new BinaryWriter(buffer))
            {
                int count = 0;
                for (int i = 0; i < shader.GetPropertyCount(); ++i)
                {
                    string p = shader.GetPropertyName(i);
                    ShaderPropertyType type = shader.GetPropertyType(i);
                    if (type == ShaderPropertyType.Texture)
                    {
                        Texture tex = m.GetTexture(p);
                        if (tex == null) continue;
                        b.Write(p); b.Write(4); b.Write(TextureIndex(tex, p == "_BumpMap" || p.IndexOf("normal", StringComparison.OrdinalIgnoreCase) >= 0));
                        V2(b, m.GetTextureScale(p)); V2(b, m.GetTextureOffset(p));
                    }
                    else if (type == ShaderPropertyType.Color) { b.Write(p); b.Write(0); V4(b, (Vector4)m.GetColor(p)); }
                    else if (type == ShaderPropertyType.Vector) { b.Write(p); b.Write(1); V4(b, m.GetVector(p)); }
                    else if (type == ShaderPropertyType.Float || type == ShaderPropertyType.Range) { b.Write(p); b.Write(3); F(b, m.GetFloat(p)); }
                    else continue;
                    ++count;
                }
                b.Flush(); w.Write(count); w.Write(buffer.ToArray());
            }
        }
        int TextureIndex(Texture tex, bool normal)
        {
            for (int i = 0; i < textures.Count; ++i) if (textures[i].Texture == tex && textures[i].Normal == normal) return i;
            string source = ResolveTexture(tex, normal);
            string stem = "texture_" + textures.Count.ToString("D3", CultureInfo.InvariantCulture) + (normal ? "_NRM" : "");
            string file;
            if (source != null)
            {
                file = stem + Path.GetExtension(source).ToLowerInvariant();
                File.Copy(source, Path.Combine(folder, file));
            }
            else
            {
                // Only welded exports permit a color texture snapshot fallback.
                // Normal maps must retain their original encoded channels.
                file = stem + ".png";
                WriteWeldTextureSnapshot(tex, Path.Combine(folder, file));
            }
            textures.Add(new TextureRecord { Texture = tex, Normal = normal, FileName = file });
            return textures.Count - 1;
        }
        static readonly string[] TextureExtensions = { ".dds", ".png", ".mbm", ".tga", ".jpg", ".jpeg" };
        string ResolveTexture(Texture tex, bool normal)
        {
            // Match a real GameDatabase texture by object identity. Never guess from
            // a basename alone, or re-encode a GPU-compressed normal map as a PNG.
            string prefix = gameData.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string url = (tex.name ?? "").Replace('\\', '/');
            // Prefer the actual file record for a verified live texture. A second
            // URL lookup may return a different object (especially for normal maps).
            // Only inspect the normalMap property on named candidates: it can lazily
            // create a converted texture, so do not invoke it for the entire database.
            var database = GameDatabase.Instance;
            if (database != null && database.databaseTexture != null)
                foreach (var entry in database.databaseTexture)
                {
                    if (entry == null) continue;
                    bool named = string.Equals(entry.name, url, StringComparison.OrdinalIgnoreCase) ||
                        (entry.file != null && string.Equals(entry.file.url, url, StringComparison.OrdinalIgnoreCase));
                    bool direct = entry.texture == tex;
                    if (!direct && !named) continue;
                    bool verified = normal ? (direct && entry.isNormalMap) || entry.normalMap == tex : direct;
                    if (verified && entry.file != null && !string.IsNullOrEmpty(entry.file.fullPath))
                    {
                        string registeredPath = Path.GetFullPath(entry.file.fullPath);
                        if (registeredPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            Array.IndexOf(TextureExtensions, Path.GetExtension(registeredPath).ToLowerInvariant()) >= 0 &&
                            File.Exists(registeredPath))
                        {
                            WeldVariantLog.Info("[weld-texture] verified database source: " + tex.name +
                                "; normal=" + normal + "; file=" + registeredPath);
                            return registeredPath;
                        }
                    }
                    if (normal && (named || direct))
                        WeldVariantLog.Info("[weld-texture] normal source candidate: " + tex.name +
                            "; database name=" + entry.name + "; direct=" + direct +
                            "; isNormalMap=" + entry.isNormalMap + "; verified=" + verified +
                            "; file=" + (entry.file == null ? "<none>" : entry.file.fullPath));
                    // Keep the original verified URL fallback for entries without
                    // usable file metadata. Never accept a path on name alone.
                    if (entry.texture != tex || string.IsNullOrEmpty(entry.name)) continue;
                    string entryPath = Path.GetFullPath(Path.Combine(gameData, entry.name));
                    if (!entryPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (string ext in TextureExtensions)
                    {
                        string candidate = entryPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? entryPath : entryPath + ext;
                        if (File.Exists(candidate) && MatchesTexture(candidate, prefix, tex, normal)) return candidate;
                    }
                }
            string path = null;
            string stem = null;
            try
            {
                path = Path.GetFullPath(Path.Combine(gameData, url));
                stem = Path.GetFileNameWithoutExtension(url);
            }
            catch (ArgumentException) { } // A runtime texture name need not be a legal file path.
            catch (NotSupportedException) { }
            catch (PathTooLongException) { }
            if (path != null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                foreach (string ext in TextureExtensions)
                {
                    string candidate = path.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? path : path + ext;
                    if (File.Exists(candidate) && MatchesTexture(candidate, prefix, tex, normal)) return candidate;
                }
            // Some loaded normal maps are cloned or converted by KSP/mods and
            // no longer compare equal to the database object. A complete asset
            // URL is stronger evidence than a basename. Use its unique existing
            // source file, preserving encoded channels, before scanning all of GameData.
            if (normal)
            {
                string namedSource = ResolveQualifiedNormalSource(url, prefix);
                if (namedSource != null) return namedSource;
            }
            if (!string.IsNullOrEmpty(stem))
                foreach (string file in Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories))
                {
                    if (!string.Equals(Path.GetFileNameWithoutExtension(file), stem, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Array.IndexOf(TextureExtensions, Path.GetExtension(file).ToLowerInvariant()) < 0) continue;
                    if (MatchesTexture(file, prefix, tex, normal)) return file;
                }
            if (bakeSkinnedMeshes && !normal && tex is Texture2D)
                return null;
            throw new InvalidOperationException("Texture has no identifiable source asset: " + tex.name +
                (normal ? ". Normal maps require a verified source asset." : ". Runtime-generated textures are not supported for this export or texture type."));
        }
        // Only accept full, GameData-relative asset names with no traversal or
        // absolute paths. Do not substitute another file with the same basename.
        string ResolveQualifiedNormalSource(string url, string prefix)
        {
            if (string.IsNullOrEmpty(url) || url.IndexOf('/') < 0 || url.StartsWith("/", StringComparison.Ordinal) ||
                url.IndexOf(':') >= 0 || url.Split('/').Any(segment => segment.Length == 0 || segment == "." || segment == ".."))
                return null;
            var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string assetPath = Path.GetFullPath(Path.Combine(gameData, url));
                if (!assetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
                string extension = Path.GetExtension(assetPath).ToLowerInvariant();
                bool explicitExtension = Array.IndexOf(TextureExtensions, extension) >= 0;
                if (explicitExtension)
                {
                    if (File.Exists(assetPath)) candidates.Add(assetPath);
                }
                else
                    foreach (string ext in TextureExtensions)
                        if (File.Exists(assetPath + ext)) candidates.Add(assetPath + ext);
                string assetUrl = explicitExtension ? url.Substring(0, url.Length - extension.Length) : url;
                var database = GameDatabase.Instance;
                if (database != null && database.databaseTexture != null)
                    foreach (var entry in database.databaseTexture)
                    {
                        if (entry == null || entry.file == null || string.IsNullOrEmpty(entry.file.fullPath)) continue;
                        if (!string.Equals(entry.name, assetUrl, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(entry.file.url, assetUrl, StringComparison.OrdinalIgnoreCase)) continue;
                        string registeredPath = Path.GetFullPath(entry.file.fullPath);
                        if (registeredPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            Array.IndexOf(TextureExtensions, Path.GetExtension(registeredPath).ToLowerInvariant()) >= 0 &&
                            File.Exists(registeredPath)) candidates.Add(registeredPath);
                    }
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
            if (candidates.Count == 1)
            {
                string source = candidates.First();
                WeldVariantLog.Warning("[weld-texture] exact normal asset URL fallback (texture object identity differs): " + url +
                    "; file=" + source);
                return source;
            }
            WeldVariantLog.Warning("[weld-texture] exact normal asset URL unresolved: " + url +
                "; source candidates=" + candidates.Count + "; files=" + string.Join(", ", candidates.ToArray()));
            return null;
        }

        static bool MatchesTexture(string file, string prefix, Texture tex, bool normal)
        {
            string relative = file.Substring(prefix.Length).Replace('\\', '/');
            string url = relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
            return GameDatabase.Instance.GetTexture(url, normal) == tex;
        }
    }
}
