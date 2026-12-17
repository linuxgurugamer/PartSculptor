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

        [KSPEvent(guiActiveEditor = true, guiName = "Weld parts...",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void WeldParts()
        {
            if (!initialized || IgnoreKerbalOrFlag || !HighLogic.LoadedSceneIsEditor) return;
            string reason = MorphedPartExporter.WeldExclusionReason(part);
            if (reason != null)
            {
                PartSculptorScreenMessages.Post(part, "Cannot weld: " + reason,
                    Settings.screenMessageTime, ScreenMessageStyle.UPPER_CENTER, "WeldParts");
                return;
            }
            MorphedPartExportWindow.OpenWeld(this, part);
        }

        internal FaceMorphSupport GetWeldMorph(Transform liveModel, bool syncColliders)
        {
            if (!initialized || model != liveModel || IgnoreKerbalOrFlag)
                throw new InvalidOperationException("PartSculptor model is not ready for welding: " + part.name);
            if (syncColliders && faceMorph != null) faceMorph.SyncRingColliderStates();
            return faceMorph;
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

    internal static class MorphedPartExportWindow
    {
        const int WindowId = 0x514347;
        static ModulePartSculptor owner;
        const int WeldIntroWindowId = 0x51434B;
        const string WeldIntroLockId = "PartSculptor_WeldIntroModal";
        // Session-only acknowledgment; debug.txt is an optional developer bypass.
        static bool weldIntroAcknowledged, weldIntroOpen;
        static bool weldIntroChecked, weldIntroContinue, weldIntroLocked;
        static bool weldIntroReachedBottom;
        static Part weldIntroAnchor;
        static Rect weldIntroWindow;
        static Vector2 weldIntroScroll;
        static string weldIntroText;

        static bool HasWeldIntroAcknowledgment()
        {
            // The marker is checked each time; it does not set the session acknowledgment.
            // Removing it restores the notice unless the user has already accepted it.
            return weldIntroAcknowledged || File.Exists(Path.Combine(
                Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor"), "debug.txt"));
        }
        static void AcknowledgeWeldIntro()
        {
            weldIntroAcknowledged = true;
        }
        static string LocalizedWeldIntro(string tag)
        {
            // A literal // in a CFG value can start a comment. Decode the tokens
            // only after KSP has loaded/localized the text. Support either form of newline.
            return KSP.Localization.Localizer.Format(tag)
                .Replace("[[slash]]", "/").Replace("[[backslash]]", "\\")
                .Replace("\\n", "\n").Replace("<bold>", "<b>").Replace("</bold>", "</b>");
        }
        static void OpenWeldIntro(ModulePartSculptor module, Part anchor)
        {
            owner = module;
            ClearPreview();
            ClearWeldCache();
            weldIntroAnchor = anchor;
            weldIntroChecked = weldIntroContinue = false;
            weldIntroReachedBottom = false;
            weldIntroScroll = Vector2.zero;
            weldIntroText = LocalizedWeldIntro("#PartSculptor_WeldIntro_Body");
            weldIntroOpen = true;
            // The modal blocks other IMGUI windows; this lock also blocks stock
            // editor picking, camera, shortcuts and other game controls.
            InputLockManager.SetControlLock(WeldIntroLockId);
            weldIntroLocked = true;
        }
        static void CloseWeldIntro()
        {
            weldIntroOpen = weldIntroChecked = weldIntroContinue = false;
            weldIntroReachedBottom = false;
            weldIntroAnchor = null;
            weldIntroText = null;
            if (weldIntroLocked)
            {
                InputLockManager.RemoveControlLock(WeldIntroLockId);
                weldIntroLocked = false;
            }
        }
        internal static void CloseWeldIntroFor(ModulePartSculptor module)
        {
            if (weldIntroOpen && owner == module) CloseFor(module);
        }
        static void DrawWeldIntro()
        {
            float w = Mathf.Min(Screen.width, Mathf.Max(760f, Screen.width * .65f));
            float h = Mathf.Min(Screen.height, Mathf.Max(480f, Screen.height * .65f));
            weldIntroWindow = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GUISkin old = GUI.skin;
            int oldDepth = GUI.depth;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                GUI.depth = -1000;
                GUI.ModalWindow(WeldIntroWindowId, weldIntroWindow, DrawWeldIntroContent,
                    LocalizedWeldIntro("#PartSculptor_WeldIntro_Title"));
            }
            finally { GUI.depth = oldDepth; GUI.skin = old; }
        }
        static void DrawWeldIntroContent(int id)
        {
            float width = Mathf.Max(1f, weldIntroWindow.width - 2f * Padding);
            // Twice the base body font size, without skin-imposed dimensions.
            GUIStyle text = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true,
                fontSize = 2 * Mathf.Max(16, GUI.skin.label.fontSize),
                fixedWidth = 0f, fixedHeight = 0f, alignment = TextAnchor.UpperLeft };
            // A skin may give its toggle a fixed width intended for just the check mark.
            // Draw the check mark and its clickable label separately across a full footer row.
            GUIStyle toggle = new GUIStyle(GUI.skin.toggle) { wordWrap = false,
                fixedWidth = 0f, fixedHeight = 0f };
            GUIStyle toggleLabel = new GUIStyle(GUI.skin.label) { wordWrap = true,
                fontSize = Mathf.Max(20, GUI.skin.label.fontSize), fixedWidth = 0f,
                fixedHeight = 0f, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0) };
            string acknowledgment = LocalizedWeldIntro("#PartSculptor_WeldIntro_Acknowledge");
            const float checkSize = 24f, checkGap = 8f;
            float labelWidth = Mathf.Max(1f, width - checkSize - checkGap);
            float toggleHeight = Mathf.Max(28f, toggleLabel.CalcHeight(new GUIContent(acknowledgment), labelWidth) + 4f);
            float okY = weldIntroWindow.height - Padding - 32f;
            float toggleY = okY - toggleHeight - 8f;
            Rect viewport = new Rect(Padding, TitleHeight, width, Mathf.Max(1f, toggleY - TitleHeight - 12f));
            // Measure the actual wrapped content, reserving room for the skin's
            // vertical scrollbar so a horizontal scrollbar cannot hide the last line.
            GUIStyle scrollbar = GUI.skin.verticalScrollbar;
            float scrollReserve = Mathf.Max(24f, scrollbar.fixedWidth + scrollbar.margin.left + 1f);
            float textWidth = Mathf.Max(1f, width - scrollReserve);
            float textHeight = Mathf.Max(viewport.height, text.CalcHeight(new GUIContent(weldIntroText), textWidth) + 8f);
            float maxScrollY = Mathf.Max(0f, textHeight - viewport.height);
            bool needsScroll = maxScrollY > 0f;
            weldIntroScroll = GUI.BeginScrollView(viewport, weldIntroScroll,
                new Rect(0, 0, textWidth, textHeight), false, needsScroll);
            GUI.Label(new Rect(0, 0, textWidth, textHeight), weldIntroText, text);
            GUI.EndScrollView();
            // Allow sub-pixel rounding at the bottom, but do not unlock a scrollable
            // notice at its initial position. Once reached, keep the footer unlocked.
            if (needsScroll && weldIntroScroll.y > 0f && weldIntroScroll.y >= maxScrollY - .5f)
                weldIntroReachedBottom = true;
            bool canAcknowledge = !needsScroll || weldIntroReachedBottom;
            // A resize before reaching the bottom may make previously fitting text scrollable.
            if (!canAcknowledge) weldIntroChecked = false;
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && canAcknowledge && !weldIntroContinue;
                weldIntroChecked = GUI.Toggle(new Rect(Padding, toggleY + (toggleHeight - checkSize) * .5f,
                    checkSize, checkSize), weldIntroChecked, GUIContent.none, toggle);
                if (GUI.Button(new Rect(Padding + checkSize + checkGap, toggleY, labelWidth, toggleHeight),
                    acknowledgment, toggleLabel))
                    weldIntroChecked = !weldIntroChecked;
                GUI.enabled = enabled && canAcknowledge && weldIntroChecked && !weldIntroContinue;
                const float okWidth = 120f;
                if (GUI.Button(new Rect((weldIntroWindow.width - okWidth) * .5f, okY, okWidth, 32f),
                    LocalizedWeldIntro("#PartSculptor_WeldIntro_OK")))
                {
                    AcknowledgeWeldIntro();
                    // Switch to the weld selector on the next Layout pass.
                    weldIntroContinue = true;
                }
            }
            finally { GUI.enabled = enabled; }
            if (WindowCloseButton.Draw(weldIntroWindow)) CloseFor(owner);
        }
        const float PreferredWidth = 600f, PreferredHeight = 480f;
        const float ScreenMargin = 8f, Padding = 12f, TitleHeight = 28f, FooterHeight = 44f;
        static Rect window = new Rect(180, 160, PreferredWidth, PreferredHeight);
        const float WeldResizeGrip = 22f, WeldMinWidth = 480f, WeldMinHeight = 320f;
        static Vector2 weldWindowSize = new Vector2(PreferredWidth, PreferredHeight);
        static Vector2 weldResizeMouse, weldResizeStart, weldResizeRequested;
        static int weldResizeControl;
        static bool weldResizePending;
        static string name = "";
        static string weldTitle = "";
        static string status = "";
        const string WeldReStockInstalledStatus = "ReStock installed: Using After ModuleManager patches for all welded parts.";
        static MorphedPartExporter.ExportPlan plan;
        static bool review;
        static bool? requestedOriginalConfig;
        static Vector2 bodyScroll;
        static bool failed;
        const int PreviewWindowId = 0x514348;
        static Rect previewWindow = new Rect(150, 100, 760, 600);
        static bool previewOpen;
        static bool? requestedPreview;
        static Vector2 previewScroll;
        static string previewText, previewBaseline, previewStatus;
        static string savedConfig, savedBaseline;
        static bool welding, removeWeldFunctionality, confirmWeldWarning, weldUseOriginalConfig;
        static bool weldRequiresPatchedConfig;
        static bool keepWeldIVAAndCrew;
        static bool RemoveWeldIVAAndCrew { get { return removeWeldFunctionality && !keepWeldIVAAndCrew; } }
        static bool sumWeldInventories;
        static bool freezeWeldSolar;
        static bool? includeWeldCompounds;
        static bool includeWeldSeparators;
        enum WeldTab { PartSelection, ModWarnings, Instructions, Settings, Warnings, Errors, Weld }
        static readonly string[] WeldTabLabels = { "Part Selection", "Mod Warnings", "Instructions", "Weld Settings", "Warnings", "Errors", "Weld" };
        static bool showWeldHelpButton;
        static WeldTab weldReturnTab;
        static WeldTab[] weldVisibleTabs;
        static string[] weldVisibleTabLabels;
        static WeldTab[] VisibleWeldTabs(bool hasModWarnings)
        {
            return Enumerable.Range(0, WeldTabLabels.Length).Select(i => (WeldTab)i)
                .Where(tab => tab != WeldTab.Instructions &&
                    (tab != WeldTab.ModWarnings || hasModWarnings)).ToArray();
        }
        static bool weldReStockInstalled, weldFreeIVAInstalled;
        static bool HasWeldModWarnings { get { return weldReStockInstalled || weldFreeIVAInstalled; } }
        static WeldTab weldTab;
        static WeldTab? requestedWeldTab;
        const string WeldingInstructionsFile = "GameData/PartSculptor/PluginData/WeldingInstructions.md";
        sealed class WeldInstructionLine
        {
            internal int Heading;
            internal string Text;
        }
        static List<WeldInstructionLine> weldInstructionLines;
        static string weldInstructionsError;
        static string weldInstructionsPreferenceError;
        static bool weldModulesDirty = true;
        // Apply changes on Layout so IMGUI row counts remain stable for Repaint.
        static string weldModuleFilterInput = "", weldModuleFilter = "";
        static int weldModulesRevision;
        static MorphedPartExporter.WeldModuleAudit weldModules;
        static string weldModulesError;
        static bool weldShowPartModules, weldShowPartModulesInput, weldHasIgnoredModules;
        // View-only state. Commit requested expansion changes on Layout to keep
        // the immediate-mode control tree identical during input and Repaint.
        static readonly HashSet<Part> weldCollapsedModuleParts = new HashSet<Part>();
        static readonly HashSet<Part> requestedCollapsedModuleParts = new HashSet<Part>();
        static readonly MorphedPartExporter.WeldInstanceIgnores weldIgnoredInstances = new MorphedPartExporter.WeldInstanceIgnores();
        static readonly HashSet<string> weldIgnoredModules = new HashSet<string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> weldModuleErrors = new Dictionary<string, string>(StringComparer.Ordinal);
        static bool showAdvancedWeldWarnings;
        static bool? requestedAdvancedWeldWarnings;
        static readonly Vector2[] weldTabScroll = new Vector2[WeldTabLabels.Length];
        static bool weldCompleted, weldCompletionPending, confirmRestart;
        static bool weldAsSubassembly;
        static Dictionary<Part, string> weldOmissions;
        static int weldConfirmationRevision;
        static bool weldConfirmationOpen;
        static bool? requestedWeldConfirmation;
        static Vector2 weldConfirmationScroll;

        static string restartError, weldLiveStartError;
        static Vector2 weldLiveErrorScroll;
        static string completedWeldDestination;
        static WeldedRuntimeLoader.Operation weldLiveLoad;
        static string checkedWeldName, checkedWeldNameError;
        static float nextWeldNameCheck;
        static int weldRevision, previewWeldRevision, savedWeldRevision;
        static string weldFuelBlocks, weldFuelSnapshot, weldFuelBasis, weldFuelDisplay;
        static Part weldAnchor;
        static readonly List<Part> weldCandidates = new List<Part>();
        static readonly HashSet<Part> weldSelection = new HashSet<Part>();
        // The original row order remains fixed for the life of the dialog. IMGUI
        // runs multiple times per frame; expensive eligibility checks are not UI work.
        static readonly List<string> weldRowLabels = new List<string>();
        static HashSet<Part> weldEligible = new HashSet<Part>();
        static readonly HashSet<Part> weldFrontier = new HashSet<Part>();
        static readonly Dictionary<Part, string> weldEngineIdentities = new Dictionary<Part, string>();
        static readonly HashSet<Part> weldIncompatibleEngines = new HashSet<Part>();
        static bool weldCacheDirty;
        static List<Collider> weldHatches = new List<Collider>();
        static Collider selectedWeldHatch, referenceWeldHatch;
        static MorphedPartExporter.WeldFeatures weldFeatures;
        static string weldRetainWarning, weldRemoveWarning, weldRemoveLabel, weldEngineError;
        static readonly SortedSet<string> weldUnmappedModules = new SortedSet<string>(StringComparer.Ordinal);
        static string weldModuleWarnings, weldExperimentalModuleWarnings;
        static readonly SortedDictionary<string, List<Part>> weldExperimentalWarningGroups = new SortedDictionary<string, List<Part>>(StringComparer.Ordinal);
        static readonly HashSet<Part> weldRedWarningParts = new HashSet<Part>();
        static readonly HashSet<Part> weldYellowWarningParts = new HashSet<Part>();
        static readonly SortedDictionary<string, List<Part>> weldRedWarningGroups = new SortedDictionary<string, List<Part>>(StringComparer.Ordinal);
        static readonly Dictionary<MorphedPartExporter.WeldFeatures, HashSet<Part>> weldYellowWarningGroups = new Dictionary<MorphedPartExporter.WeldFeatures, HashSet<Part>>();
        // Missing entries default to checked. Stable keys preserve user choices across cache refreshes.
        static readonly HashSet<string> uncheckedWeldWarnings = new HashSet<string>(StringComparer.Ordinal);
        static HashSet<Part> requestedWarningDeselection;
        static float nextWeldRefresh, nextWeldDirtyRefresh;
        const float WeldRefreshInterval = 1f, WeldDirtyRefreshInterval = 0.2f;

        internal static void MarkWeldDirty()
        {
            if (owner != null && welding)
            {
                weldCacheDirty = true;
                weldModulesDirty = true;
            }
        }
        static void ClearWeldCache()
        {
            ResetSettingsView();
            FuelSwitchConfigurator.EditorWindow.CloseWeldedFuelEditor();
            weldFuelBlocks = weldFuelSnapshot = weldFuelBasis = weldFuelDisplay = null;
            weldRequiresPatchedConfig = false;
            weldReStockInstalled = weldFreeIVAInstalled = false;
            RestoreWeldHighlights();
            weldDisplayRevision = -1;
            weldPhysicalParts.Clear();
            weldRowStates.Clear();
            weldExcludedRows.Clear();
            weldTab = weldReturnTab = WeldTab.PartSelection;
            requestedWeldTab = null;
            weldInstructionLines = null;
            weldInstructionsError = null;
            weldInstructionsPreferenceError = null;
            weldVisibleTabs = null;
            weldVisibleTabLabels = null;
            weldModules = null;
            weldModuleFilterInput = weldModuleFilter = "";
            weldShowPartModules = weldShowPartModulesInput = weldHasIgnoredModules = false;
            weldCollapsedModuleParts.Clear();
            requestedCollapsedModuleParts.Clear();
            weldIgnoredInstances.Clear();
            weldIgnoredModules.Clear();
            weldModuleErrors.Clear();
            weldModulesError = null;
            weldModulesDirty = true;
            showAdvancedWeldWarnings = false;
            requestedAdvancedWeldWarnings = null;
            Array.Clear(weldTabScroll, 0, weldTabScroll.Length);
            CancelWeldResize();
            requestedWarningDeselection = null;
            weldRedWarningParts.Clear();
            weldYellowWarningParts.Clear();
            weldRedWarningGroups.Clear();
            weldExperimentalWarningGroups.Clear();
            weldExperimentalModuleWarnings = null;
            weldYellowWarningGroups.Clear();
            weldUnmappedModules.Clear();
            uncheckedWeldWarnings.Clear();
            weldConfirmationOpen = false;
            requestedWeldConfirmation = null;
            weldOmissions = null;
            weldAnchor = null;
            weldCandidates.Clear();
            weldSelection.Clear();
            weldRowLabels.Clear();
            weldEligible.Clear();
            weldFrontier.Clear();
            weldEngineIdentities.Clear();
            weldIncompatibleEngines.Clear();
            weldHatches.Clear();
            selectedWeldHatch = null;
            referenceWeldHatch = null;
            weldCacheDirty = true;
            weldFeatures = MorphedPartExporter.WeldFeatures.None;
            weldRetainWarning = weldRemoveWarning = weldEngineError = weldModuleWarnings = null;
            weldRemoveLabel = "Static snapshot (geometry and resources only)";
            nextWeldRefresh = nextWeldDirtyRefresh = 0f;
        }
        internal static void OpenWeld(ModulePartSculptor module, Part anchor)
        {
            if (weldIntroOpen) return;
            if (WeldedRuntimeLoader.Busy) return;
            if (!HasWeldIntroAcknowledgment())
            {
                OpenWeldIntro(module, anchor);
                return;
            }
            owner = module;
            ClearPreview();
            welding = true;
            weldCompleted = weldCompletionPending = false;
            completedWeldDestination = null; weldLiveLoad = null;
            weldLiveStartError = null; weldLiveErrorScroll = Vector2.zero;
            confirmRestart = false; restartError = null;
            checkedWeldName = checkedWeldNameError = null; nextWeldNameCheck = 0f;
            removeWeldFunctionality = false;
            keepWeldIVAAndCrew = false;
            sumWeldInventories = false;
            freezeWeldSolar = false;
            includeWeldCompounds = null;
            includeWeldSeparators = false;
            weldUseOriginalConfig = true;
            weldAsSubassembly = false;
            confirmWeldWarning = false;
            weldRevision = 0;
            ClearWeldCache();
            weldReStockInstalled = MorphedPartExporter.ReStockInstalled;
            weldFreeIVAInstalled = MorphedPartExporter.FreeIVAInstalled;
            Settings.Load();
            showWeldHelpButton = !ScaleUserSettings.HideWeldingInstructions;
            weldVisibleTabs = VisibleWeldTabs(HasWeldModWarnings);
            weldVisibleTabLabels = weldVisibleTabs.Select(tab => WeldTabLabels[(int)tab]).ToArray();
            weldTab = weldVisibleTabs[0];
            weldAnchor = anchor;
            plan = null;
            name = "";
            weldTitle = "";
            status = "";
            failed = false;
            bodyScroll = Vector2.zero;
            requestedOriginalConfig = null;
            try
            {
                if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null || anchor == null)
                    throw new InvalidOperationException("No editor vessel is available.");
                var vesselParts = new HashSet<Part>(EditorLogic.fetch.ship.parts);
                string exclusion = MorphedPartExporter.WeldExclusionReason(anchor);
                if (exclusion != null) throw new InvalidOperationException("Cannot weld reference part: " + exclusion);
                // Include blocked rows for explanation only; selection uses the eligible graph.
                var connected = MorphedPartExporter.ConnectedWeldParts(anchor, vesselParts, true);
                if (!connected.Contains(anchor)) throw new InvalidOperationException("Reference part is no longer attached to the vessel.");
                foreach (Part candidate in EditorLogic.fetch.ship.parts)
                    if (candidate != null && connected.Contains(candidate) &&
                        !MorphedPartExporter.HideWeldCandidate(candidate, freezeWeldSolar)) weldCandidates.Add(candidate);
                weldSelection.Add(anchor);
                name = MorphedPartExporter.SuggestName(anchor.partInfo.name, true);
                weldTitle = "Welded " + (string.IsNullOrWhiteSpace(anchor.partInfo.title) ? name : anchor.partInfo.title);
                RefreshWeldCache();
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }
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
        // Rebuild only on open, after an editor modification, or a slow fallback
        // refresh for mods that change modules/attachments without sending an event.
        // Keep the physical list for omissions, including parts hidden from selection.
        static void RefreshWeldCache()
        {
            var previousSelection = new HashSet<Part>(weldSelection);
            var vesselParts = EditorLogic.fetch != null && EditorLogic.fetch.ship != null
                ? new HashSet<Part>(EditorLogic.fetch.ship.parts) : new HashSet<Part>();
            var physical = MorphedPartExporter.ConnectedWeldParts(weldAnchor, vesselParts, true);
            weldDisplayRevision = -1;
            weldPhysicalParts.Clear();
            if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                weldPhysicalParts.AddRange(EditorLogic.fetch.ship.parts.Where(p => p != null && physical.Contains(p)));
            weldCandidates.Clear();
            if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                foreach (Part candidate in EditorLogic.fetch.ship.parts)
                    if (candidate != null && physical.Contains(candidate) &&
                        !MorphedPartExporter.HideWeldCandidate(candidate, freezeWeldSolar)) weldCandidates.Add(candidate);
            var allowed = new HashSet<Part>();
            var indices = new Dictionary<Part, int>();
            var exclusions = new Dictionary<Part, string>();
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                if (p == null || !vesselParts.Contains(p)) continue;
                indices[p] = i;
                string exclusion = MorphedPartExporter.WeldExclusionReason(p, freezeWeldSolar);
                if (exclusion == null) allowed.Add(p);
                else exclusions[p] = exclusion;
            }
            // 'allowed' is already filtered. Do not run module/config checks again
            // while traversing the attachment graph.
            weldEligible = MorphedPartExporter.ConnectedWeldParts(weldAnchor, allowed, true);
            // Cache the same live/loaded-config identity used by final weld validation.
            weldEngineIdentities.Clear();
            foreach (Part candidate in weldEligible)
            {
                string identity = MorphedPartExporter.WeldEngineConfigIdentity(candidate,
                    candidate.partInfo != null ? candidate.partInfo.partConfig : null, WeldExclusions);
                if (identity != null) weldEngineIdentities[candidate] = identity;
            }
            weldRowLabels.Clear();
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                if (p == null || !vesselParts.Contains(p))
                {
                    weldRowLabels.Add("(Removed part; reopen dialog)");
                    continue;
                }
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                int parentIndex;
                string parentLabel = p.parent != null && indices.TryGetValue(p.parent, out parentIndex)
                    ? " (parent #" + (parentIndex + 1) + ")" : " (root)";
                string exclusion;
                string blockedLabel = exclusions.TryGetValue(p, out exclusion) ? " [Cannot weld: " + (exclusion == "Solar panel" && MorphedPartExporter.HasAnimatedWeldSolar(p) ? (freezeWeldSolar ? "unsupported solar controller or missing animation binding" : "enable static solar conversion") : exclusion) + "]" :
                    (!weldEligible.Contains(p) ? " [Not connected through eligible parts]" : "");
                string compoundLabel = MorphedPartExporter.HasWeldCompound(p) ? " [Compound part]" : "";
                weldRowLabels.Add((i + 1) + ". " + title + parentLabel + (p == weldAnchor ? " [reference]" : "") + compoundLabel + blockedLabel);
            }
            UpdateWeldSelection(previousSelection);
            weldCacheDirty = false;
            float now = Time.realtimeSinceStartup;
            nextWeldRefresh = now + WeldRefreshInterval;
            nextWeldDirtyRefresh = now + WeldDirtyRefreshInterval;
        }
        static string SelectedWeldEngineIdentity()
        {
            // Prefer the fixed reference, otherwise use the stable vessel row order.
            string identity;
            if (weldAnchor != null && weldSelection.Contains(weldAnchor) &&
                weldEngineIdentities.TryGetValue(weldAnchor, out identity)) return identity;
            foreach (Part candidate in weldCandidates)
                if (candidate != null && weldSelection.Contains(candidate) &&
                    weldEngineIdentities.TryGetValue(candidate, out identity)) return identity;
            return null;
        }
        static bool CompatibleWeldEngine(Part p, string selectedIdentity)
        {
            string identity;
            return selectedIdentity == null || !weldEngineIdentities.TryGetValue(p, out identity) ||
                string.Equals(selectedIdentity, identity, StringComparison.Ordinal);
        }
        static void SelectBranch(Part p, HashSet<Part> eligible)
        {
            SelectConnectedWeldParts(p, eligible, true);
        }
        static void SelectConnectedWeldParts(Part p, HashSet<Part> eligible, bool descendantsOnly)
        {
            if (p == null || !eligible.Contains(p)) return;
            // Keep the existing engine choice. With no engine selected, the first
            // reachable engine in traversal order establishes the restriction.
            if (weldEngineError != null) return;
            string identity = SelectedWeldEngineIdentity();
            var visited = new HashSet<Part>();
            var queue = new Queue<Part>();
            visited.Add(p);
            queue.Enqueue(p);
            while (queue.Count != 0)
            {
                Part current = queue.Dequeue();
                if (!CompatibleWeldEngine(current, identity)) continue;
                weldSelection.Add(current);
                if (identity == null) weldEngineIdentities.TryGetValue(current, out identity);
                // An incompatible engine cuts the traversal; do not jump over it
                // to select otherwise disconnected parts on its far side.
                Part parent = current.parent;
                if (!descendantsOnly && parent != null && eligible.Contains(parent) &&
                    parent.children.Contains(current) && visited.Add(parent)) queue.Enqueue(parent);
                foreach (Part child in current.children)
                    if (child != null && child.parent == current && eligible.Contains(child) &&
                        visited.Add(child)) queue.Enqueue(child);
            }
        }
        static void UpdateWeldSelection(HashSet<Part> previousSelection)
        {
            // A previously detached reference may have returned to the vessel.
            if (weldAnchor != null && weldEligible.Contains(weldAnchor)) weldSelection.Add(weldAnchor);
            weldSelection.IntersectWith(weldEligible);
            weldSelection.IntersectWith(MorphedPartExporter.ConnectedWeldParts(weldAnchor, weldSelection, true));
            string selectedEngine = SelectedWeldEngineIdentity();
            weldIncompatibleEngines.Clear();
            foreach (Part candidate in weldEngineIdentities.Keys)
                if (!CompatibleWeldEngine(candidate, selectedEngine)) weldIncompatibleEngines.Add(candidate);
            weldFrontier.Clear();
            foreach (Part p in weldSelection)
            {
                if (p.parent != null && weldEligible.Contains(p.parent) && p.parent.children.Contains(p))
                    weldFrontier.Add(p.parent);
                foreach (Part child in p.children)
                    if (child != null && child.parent == p && weldEligible.Contains(child)) weldFrontier.Add(child);
            }
            RefreshWeldHatches();
            string engineError = MorphedPartExporter.WeldEngineSelectionError(EffectiveWeldSelection(), WeldExclusions);
            if (!previousSelection.SetEquals(weldSelection) || engineError != weldEngineError)
            {
                ++weldRevision; confirmWeldWarning = false;
            }
            weldEngineError = engineError;
            RefreshWeldConfigRequirement();
            RefreshWeldModuleWarnings();
        }
        static void RefreshWeldConfigRequirement()
        {
            bool required = weldReStockInstalled || EffectiveWeldSelection().Any(MorphedPartExporter.UsesReStockWeldModel);
            if (required != weldRequiresPatchedConfig)
            {
                weldRequiresPatchedConfig = required;
                ++weldRevision;
                confirmWeldWarning = false;
            }
            if (required && weldUseOriginalConfig)
            {
                weldUseOriginalConfig = false;
                weldIgnoredInstances.Clear();
                ++weldRevision;
                confirmWeldWarning = false;
                ClearPreview();
                failed = false;
                status = weldReStockInstalled
                    ? WeldReStockInstalledStatus
                    : "ReStock model detected: Using After ModuleManager patches for all welded parts.";
            }
        }
        static void WeldRemovalOptionsChanged()
        {
            ++weldRevision;
            ClearPreview();
            confirmWeldWarning = false;
            RefreshWeldModuleWarnings();
        }
        static void RefreshWeldModuleWarnings()
        {
            weldYellowWarningParts.Clear();
            weldYellowWarningGroups.Clear();
            weldUnmappedModules.Clear();
            var features = MorphedPartExporter.GetWeldFeatures(EffectiveWeldSelection(), weldYellowWarningParts, weldYellowWarningGroups,
                removeWeldFunctionality, weldUseOriginalConfig, weldUnmappedModules, keepWeldIVAAndCrew, includeWeldSeparators, WeldExclusions);
            string retainWarning = MorphedPartExporter.WeldWarning(features, false, weldUnmappedModules);
            string removeWarning = MorphedPartExporter.WeldWarning(features, true, weldUnmappedModules, keepWeldIVAAndCrew);
            if (features != weldFeatures || retainWarning != weldRetainWarning || removeWarning != weldRemoveWarning)
            {
                ++weldRevision; confirmWeldWarning = false;
            }
            weldFeatures = features;
            weldRetainWarning = retainWarning;
            weldRemoveWarning = removeWarning;
            weldRemoveLabel = MorphedPartExporter.WeldRemoveLabel(features);
            weldRedWarningParts.Clear();
            weldRedWarningGroups.Clear();
            weldExperimentalWarningGroups.Clear();
            var experimental = new List<string>();
            string current = MorphedPartExporter.GetWeldModuleWarnings(EffectiveWeldSelection(), weldUseOriginalConfig, removeWeldFunctionality, weldRedWarningParts, weldRedWarningGroups, experimental, weldExperimentalWarningGroups, includeWeldSeparators, WeldExclusions);
            string currentExperimental = string.Join("\n", experimental.ToArray());
            if (!string.Equals(current, weldModuleWarnings, StringComparison.Ordinal) ||
                !string.Equals(currentExperimental, weldExperimentalModuleWarnings, StringComparison.Ordinal))
            {
                weldModuleWarnings = current;
                weldExperimentalModuleWarnings = currentExperimental;
                ++weldRevision;
                confirmWeldWarning = false;
            }
        }
        // Buttons operate on actual Part instances, including grouped identical rows.
        // Defer selection changes to Layout so the warning controls remain stable.
        static void DrawWarningDeselection(string label, HashSet<Part> affected, GUIStyle wrap)
        {
            var removable = new HashSet<Part>(affected.Where(p => p != null && p != weldAnchor && weldSelection.Contains(p)));
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && removable.Count != 0;
            if (GUILayout.Button(label + " (" + removable.Count + ")", new GUIStyle(GUI.skin.button) { wordWrap = true }))
                requestedWarningDeselection = removable;
            GUI.enabled = enabled;
            if (affected.Count == 0)
                GUILayout.Label("No checked warnings identify specific selected parts to deselect.", wrap);
            if (affected.Contains(weldAnchor))
                GUILayout.Label("The reference part has this warning and cannot be deselected. Reopen welding with a different reference to remove it.", wrap);
        }
        static void ApplyWarningDeselection()
        {
            if (requestedWarningDeselection == null) return;
            var previous = new HashSet<Part>(weldSelection);
            weldSelection.ExceptWith(requestedWarningDeselection.Where(p => p != weldAnchor));
            requestedWarningDeselection = null;
            UpdateWeldSelection(previous);
            if (!previous.SetEquals(weldSelection))
            {
                ClearPreview();
                confirmWeldWarning = false;
                failed = false;
                status = "Deselected " + (previous.Count - weldSelection.Count) + " part(s), including any disconnected branches. Review the new selection.";
            }
        }
        static void RefreshWeldHatches()
        {
            var effective = EffectiveWeldSelection();
            var live = StaticMuWriter.GetWeldHatches(weldCandidates.Where(p => p != null && effective.Contains(p)));
            Collider preferred = StaticMuWriter.ReferenceWeldHatch(weldAnchor, live);
            if (!weldHatches.SequenceEqual(live) || referenceWeldHatch != preferred)
            {
                weldHatches = live;
                referenceWeldHatch = preferred;
                // The reference hatch takes priority. Otherwise a changed list
                // invalidates the manual choice (except for an unambiguous single hatch).
                selectedWeldHatch = referenceWeldHatch != null ? referenceWeldHatch :
                    (live.Count == 1 ? live[0] : null);
                ++weldRevision;
                confirmWeldWarning = false;
            }
        }
        static bool DrawWeldHatches(GUIStyle wrap)
        {
            if (RemoveWeldIVAAndCrew || weldHatches.Count == 0) return false;
            if (referenceWeldHatch != null)
            {
                bool unsupported = !StaticMuWriter.CanExportWeldHatch(referenceWeldHatch);
                GUILayout.Label((unsupported ? "Reference hatch is unsupported; see Errors: " : "Reference part hatch retained: ") + StaticMuWriter.WeldHatchLabel(referenceWeldHatch, weldCandidates), wrap);
                return unsupported;
            }
            GUILayout.Label(weldHatches.Count == 1 ? "Hatch available on another part:" : "Multiple hatches found. Select which hatch to retain. All other airlock triggers will be removed from the welded model.", wrap);
            GUIStyle checkboxStyle = HatchCheckboxStyle();
            GUIStyle labelStyle = HatchToggleStyle();
            for (int i = 0; i < weldHatches.Count; ++i)
            {
                Collider hatch = weldHatches[i];
                bool chosen = selectedWeldHatch == hatch;
                bool wasEnabled = GUI.enabled;
                GUI.enabled = wasEnabled && StaticMuWriter.CanExportWeldHatch(hatch);
                bool clicked = false;
                using (new GUILayout.HorizontalScope())
                {
                    clicked = GUILayout.Toggle(chosen, "", checkboxStyle, GUILayout.Width(24f), GUILayout.Height(24f), GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
                    GUILayout.Label("Hatch " + (i + 1) + " — " + StaticMuWriter.WeldHatchLabel(hatch, weldCandidates), labelStyle, GUILayout.ExpandWidth(true));
                }
                bool changed = GUI.enabled && clicked && !chosen;
                GUI.enabled = wasEnabled;
                if (changed)
                {
                    selectedWeldHatch = hatch;
                    ++weldRevision;
                    confirmWeldWarning = false;
                }
            }
            if (selectedWeldHatch == null)
                GUILayout.Label("Select one hatch before previewing or exporting.", wrap);
            return !StaticMuWriter.CanExportWeldHatch(selectedWeldHatch);
        }
        static GUIStyle HatchCheckboxStyle()
        {
            return new GUIStyle(GUI.skin.toggle) { wordWrap = false, stretchWidth = false,
                stretchHeight = false, fixedWidth = 24f, fixedHeight = 24f };
        }
        static GUIStyle HatchToggleStyle()
        {
            // This is a text label, not a toggle. Never stretch the skin's
            // checkbox textures behind the entire row or wrapped label.
            var style = new GUIStyle(GUI.skin.label) { wordWrap = true, stretchWidth = true,
                stretchHeight = false, fixedWidth = 0f, fixedHeight = 0f, alignment = TextAnchor.MiddleLeft };
            foreach (GUIStyleState state in new[] { style.normal, style.hover, style.active, style.focused,
                style.onNormal, style.onHover, style.onActive, style.onFocused }) state.background = null;
            return style;
        }
        static string WeldConfigBasis()
        {
            return weldUseOriginalConfig ? "original files before ModuleManager" : "loaded configs after ModuleManager";
        }
        static string WeldFuelBaseText()
        {
            return MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, keepIVAAndCrew: keepWeldIVAAndCrew, removeWheelModules: includeWeldSeparators, ignoredModules: weldIgnoredModules, ignoredInstances: weldIgnoredInstances);
        }
        static void ValidateWeldFuelBasis()
        {
            if (weldFuelBlocks != null && (removeWeldFunctionality || !string.Equals(weldFuelBasis, WeldFuelBaseText(), StringComparison.Ordinal)))
                throw new InvalidOperationException("Saved welded fuel config is out of date. Reopen Fuel Switch Configurator or remove the saved setup.");
        }
        static string WeldConfigText(Dictionary<Part, Dictionary<string, string>> instanceStates = null)
        {
            ValidateWeldFuelBasis();
            return MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, weldFuelBlocks, keepWeldIVAAndCrew, includeWeldSeparators, weldIgnoredModules, weldIgnoredInstances, instanceStates);
        }
        static void OpenWeldFuelConfig()
        {
            try
            {
                if (removeWeldFunctionality) throw new InvalidOperationException("Fuel switch configuration requires a functional weld.");
                if (savedConfig != null) throw new InvalidOperationException("Reset manual config preview edits to generated before configuring welded fuel.");
                RefreshWeldCache();
                string basis = WeldFuelBaseText();
                string snapshot = string.Equals(weldFuelBasis, basis, StringComparison.Ordinal) ? weldFuelSnapshot : null;
                Part anchor = weldAnchor;
                FuelSwitchConfigurator.EditorWindow.OpenForWeldedPart(anchor, basis, snapshot, (blocks, savedSnapshot) =>
                {
                    if (owner == null || !welding || weldAnchor != anchor || removeWeldFunctionality ||
                        !string.Equals(basis, WeldFuelBaseText(), StringComparison.Ordinal))
                        throw new InvalidOperationException("Weld changed during fuel editing. Reopen Fuel Switch Configurator.");
                    // Validate the same generated PART that will be exported before accepting the setup.
                    MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, blocks, keepWeldIVAAndCrew, includeWeldSeparators, ignoredModules: weldIgnoredModules, ignoredInstances: weldIgnoredInstances);
                    string display = MorphedPartExporter.FormatSavedWeldFuelConfig(blocks, name);
                    weldFuelBlocks = blocks; weldFuelSnapshot = savedSnapshot; weldFuelBasis = basis; weldFuelDisplay = display;
                    ++weldRevision;
                    ClearPreview();
                    failed = false; status = "Saved fuel configuration for the pending welded part.";
                }, window);
            }
            catch (Exception ex) { failed = true; status = ex.Message; requestedWeldTab = WeldTab.Errors; }
        }
        static void DrawWeldComplete(int id)
        {
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, alignment = TextAnchor.MiddleCenter };
            GUIStyle restart = new GUIStyle(wrap) { fontSize = Mathf.Max(20, GUI.skin.label.fontSize + 8), fontStyle = FontStyle.Bold };
            restart.normal.textColor = new Color(1f, 0.75f, 0.05f, 1f);
            float bodyWidth = window.width - 2f * Padding;
            GUI.Label(new Rect(Padding, TitleHeight, bodyWidth, 65f), status, wrap);
            bool loading = weldLiveLoad != null && weldLiveLoad.Busy;
            bool inserted = weldLiveLoad != null && weldLiveLoad.Success;
            string liveMessage = weldLiveLoad == null
                ? (weldLiveStartError ?? (weldAsSubassembly ? "Experimental: insert and save the welded part in Subassemblies before restarting. ModuleManager patches require a restart. Save your craft first." : "Experimental: load this export now, without applying a new ModuleManager patch pass. Save your craft first."))
                : weldLiveLoad.Message;
            bool reportInsertionError = !string.IsNullOrEmpty(weldLiveStartError) ||
                (weldLiveLoad != null && !loading && (!inserted || weldLiveLoad.ReportBug));
            if (reportInsertionError)
            {
                // Keep the report request ahead of potentially long exception text.
                // Scroll within this area so the existing action buttons remain visible.
                GUIStyle errorStyle = InvalidNameStyle(wrap);
                errorStyle.alignment = TextAnchor.UpperLeft;
                errorStyle.richText = false;
                GUIStyle detailStyle = new GUIStyle(wrap) { alignment = TextAnchor.UpperLeft, richText = false };
                string instructions = LocalizedWeldIntro("#PartSculptor_WeldInsert_BugReport") +
                    "\n" + MorphedPartExporter.WeldIssueUrl;
                float top = TitleHeight + 65f;
                Rect errorRect = new Rect(Padding, top, bodyWidth, Mathf.Max(1f, window.height / 2f + 60f - top));
                float textWidth = Mathf.Max(1f, bodyWidth - 24f);
                float reportHeight = errorStyle.CalcHeight(new GUIContent(instructions), textWidth);
                float detailHeight = detailStyle.CalcHeight(new GUIContent(liveMessage), textWidth);
                weldLiveErrorScroll = GUI.BeginScrollView(errorRect, weldLiveErrorScroll,
                    new Rect(0f, 0f, textWidth, reportHeight + 8f + detailHeight));
                GUI.Label(new Rect(0f, 0f, textWidth, reportHeight), instructions, errorStyle);
                GUI.Label(new Rect(0f, reportHeight + 8f, textWidth, detailHeight), liveMessage, detailStyle);
                GUI.EndScrollView();
            }
            else
            {
                GUI.Label(new Rect(Padding, window.height / 2f - 90f, bodyWidth, 66f),
                    inserted ? (weldAsSubassembly ? "Welded subassembly saved." : "Welded part loaded into the editor catalog.") :
                    (weldAsSubassembly ? "Insert subassembly to finish saving." : "Restart KSP to load the new part."), restart);
                GUI.Label(new Rect(Padding, window.height / 2f - 24f, bodyWidth, 86f), liveMessage, wrap);
            }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !loading && weldLiveLoad == null && !confirmRestart &&
                !WeldedRuntimeLoader.Busy && !string.IsNullOrEmpty(completedWeldDestination);
            float insertWidth = Mathf.Min(300f, bodyWidth);
            if (GUI.Button(new Rect((window.width - insertWidth) * .5f, window.height / 2f + 66f, insertWidth, 32f),
                weldAsSubassembly ? "Insert subassembly (experimental)" : "Insert part (experimental)"))
            {
                weldLiveStartError = null;
                weldLiveErrorScroll = Vector2.zero;
                try { weldLiveLoad = WeldedRuntimeLoader.InsertWeldedPart(name, completedWeldDestination); }
                catch (Exception ex)
                {
                    weldLiveStartError = "Live loading failed: " + ex.GetBaseException().Message +
                        "\nThe export is saved. Restart KSP to load it.";
                    ScaleDebug.RestoreWarning("[weld-live] insertion start failed: " + ex);
                }
            }
            GUI.enabled = enabled && !loading;
            if (confirmRestart)
                GUI.Label(new Rect(Padding, window.height - FooterHeight - 88f, bodyWidth, 80f),
                    "Restart KSP now? Save your craft first. Unsaved editor changes may be lost.", wrap);
            else if (!string.IsNullOrEmpty(restartError))
                GUI.Label(new Rect(Padding, window.height - FooterHeight - 88f, bodyWidth, 80f), restartError, InvalidNameStyle(wrap));
            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 3f * Padding) / 2f);
            if (GUI.Button(new Rect(Padding, y, w, h), confirmRestart ? "Confirm restart" : "Restart game..."))
            {
                if (!confirmRestart) { confirmRestart = true; restartError = null; }
                else
                {
                    confirmRestart = false;
                    try { WeldedPartsWindow.RestartGame(); }
                    catch (Exception ex) { restartError = "Could not restart KSP: " + ex.Message; }
                }
            }
            if (GUI.Button(new Rect(2f * Padding + w, y, w, h), confirmRestart ? "Cancel" : "Close") | WindowCloseButton.Draw(window))
            {
                if (confirmRestart) confirmRestart = false;
                else { owner = null; ClearPreview(); ClearWeldCache(); }
            }
            GUI.enabled = enabled;
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }
        static GUIStyle InvalidNameStyle(GUIStyle basis)
        {
            var style = new GUIStyle(basis) { fontStyle = FontStyle.Bold };
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = Color.red;
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = Color.red;
            return style;
        }
        // The checkbox selects a warning for bulk deselection; it is not an acknowledgment
        // and never changes whether a warning blocks export. Warnings remain visible.
        static void DrawWeldWarning(string key, string message, GUIStyle style,
            IEnumerable<Part> affected = null, HashSet<Part> toggledParts = null, bool allowDeselection = true,
            List<Action> deferredToggles = null, bool showNonToggleable = true)
        {
            if (string.IsNullOrEmpty(message)) return;
            // Informational warnings and warnings involving the fixed reference cannot
            // participate in bulk deselection, including grouped warnings.
            affected = affected == null ? null : affected.ToArray();
            if (!allowDeselection || affected == null || toggledParts == null ||
                affected.Contains(weldAnchor) || !affected.Any(p => p != null && weldSelection.Contains(p)))
            {
                if (showNonToggleable)
                    using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                        WarningLink(key, message, style);
                return;
            }
            // Render informational rows immediately, but defer toggleable rows until
            // every warning for the current tab has been classified. The same
            // eligibility check determines both the ordering and the actual toggle.
            if (deferredToggles != null)
            {
                deferredToggles.Add(() => DrawWeldWarning(key, message, style, affected, toggledParts, allowDeselection));
                return;
            }
            bool selected = !uncheckedWeldWarnings.Contains(key);
            using (new GUILayout.HorizontalScope())
            {
                selected = GUILayout.Toggle(selected, GUIContent.none, HatchCheckboxStyle(),
                    GUILayout.Width(24f), GUILayout.Height(24f), GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
                using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                    WarningLink(key, message, style);
            }
            if (selected) uncheckedWeldWarnings.Remove(key);
            else uncheckedWeldWarnings.Add(key);
            if (selected && affected != null && toggledParts != null)
                toggledParts.UnionWith(affected.Where(p => p != null && weldSelection.Contains(p)));
        }
        static string WarningPanelText(string message)
        {
            // Report comments retain their existing bullet format; only the UI changes.
            return string.Join("\n", message.Split('\n').Select(line =>
            {
                string text = line.TrimStart();
                return text.StartsWith("* ", StringComparison.Ordinal) ? text.Substring(2) : text;
            }).ToArray());
        }
        static string WeldNameError()
        {
            string syntax = MorphedPartExporter.NameError(name);
            if (syntax != null) return syntax;
            float now = Time.realtimeSinceStartup;
            if (checkedWeldName != name || (Event.current.type == EventType.Layout && now >= nextWeldNameCheck))
            {
                checkedWeldName = name;
                nextWeldNameCheck = now + 1f;
                try { checkedWeldNameError = MorphedPartExporter.WeldNameInUse(name) ? "A loaded part or export folder already has that name." : null; }
                catch (Exception ex) { checkedWeldNameError = "Cannot check part name: " + ex.Message; }
            }
            return checkedWeldNameError;
        }
        static void RefreshWeldModules()
        {
            weldModulesDirty = false;
            weldModulesRevision = weldRevision;
            weldModulesError = null;
            string finalText = null;
            var instanceStates = new Dictionary<Part, Dictionary<string, string>>();
            try
            {
                // Use exactly the same generated configuration as Preview config,
                // including any pending fuel configuration. Respect saved manual edits.
                finalText = weldShowPartModules ? WeldConfigText(instanceStates) : WeldConfigText();
                if (savedConfig != null)
                {
                    if (savedWeldRevision != weldRevision || !string.Equals(finalText, savedBaseline, StringComparison.Ordinal))
                        throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                    finalText = MorphedPartExporter.FinalWeldModuleAuditText(savedConfig, SelectedWeldParts(), removeWeldFunctionality, sumWeldInventories, weldIgnoredModules, weldIgnoredInstances);
                }
            }
            catch (Exception ex) { finalText = null; weldModulesError = ex.Message; }
            ReadWeldOutput(savedConfig != null && finalText != null ? savedConfig : finalText);
            // Even an incomplete or blocked weld must show its source modules.
            weldModules = MorphedPartExporter.GetWeldModuleAudit(weldCandidates.Where(p => weldSelection.Contains(p)),
                EffectiveWeldSelection(), weldUseOriginalConfig, finalText, instanceStates);
            // Preserve rows for ignored generated-only definitions so they can be restored.
            foreach (string type in weldIgnoredModules)
                if (!weldModules.Rows.Any(r => r.Name == type))
                    weldModules.Rows.Add(new MorphedPartExporter.WeldModuleAuditRow { Name = type });
            weldModules.Rows.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
            string sharedControlError = weldShowPartModules ? MorphedPartExporter.WeldControlSurfaceSelectionError(EffectiveWeldSelection(), WeldExclusions) : null;
            foreach (var partRow in weldModules.Parts)
            {
                if (!weldShowPartModules || !partRow.Effective) continue;
                MorphedPartExporter.CollectWeldModuleErrors(new[] { partRow.Part },
                    removeWeldFunctionality, includeWeldSeparators, freezeWeldSolar, weldEngineError, partRow.Errors, WeldExclusions);
                if (sharedControlError != null)
                    foreach (var instance in partRow.Modules.Where(m => m.Name == "ModuleControlSurface" || m.Name == "ModuleWeldedControlSurface"))
                        partRow.Errors[instance.Name] = sharedControlError;
                string reason = weldModulesError ?? (failed ? status : null);
                if (!string.IsNullOrEmpty(reason))
                    foreach (var instance in partRow.Modules)
                        if (instance.Name != "(unnamed)" && !weldIgnoredInstances.Contains(partRow.Part, instance.Name, instance.Ordinal) &&
                            Regex.IsMatch(reason, @"(?<![\w.])" + Regex.Escape(instance.Name) + @"(?![\w.])"))
                            partRow.Errors[instance.Name] = reason;
            }
            weldModuleErrors.Clear();
            MorphedPartExporter.CollectWeldModuleErrors(EffectiveWeldSelection(),
                removeWeldFunctionality, includeWeldSeparators, freezeWeldSolar, weldEngineError, weldModuleErrors, WeldExclusions);
            // Preview/export errors may explicitly identify a module in addition to the structured checks.
            foreach (var row in weldModules.Rows)
            {
                string reason = weldModulesError ?? (failed ? status : null);
                if (!string.IsNullOrEmpty(reason) && row.Name != "(unnamed)" &&
                    !MorphedPartExporter.IsUserIgnoredWeldModule(row.Name, weldIgnoredModules) &&
                    Regex.IsMatch(reason, @"(?<![\w.])" + Regex.Escape(row.Name) + @"(?![\w.])"))
                    weldModuleErrors[row.Name] = reason;
            }
        }
        static readonly MorphedPartExporter.WeldInstanceIgnores WeldExclusions =
            MorphedPartExporter.WeldInstanceIgnores.Combine(weldIgnoredInstances, weldIgnoredModules);
        static void WeldModuleIgnoreChanged()
        {
            ++weldRevision;
            weldModulesDirty = true;
            weldCacheDirty = true;
            nextWeldDirtyRefresh = 0f; // Rebuild errors and warnings on the next Layout.
            confirmWeldWarning = false;
            failed = false;
            status = "";
        }
        static void DrawWeldModules(GUIStyle wrap)
        {
            // A long module name, detail or error must not widen the scroll view
            // and put all right-aligned controls beyond the window edge.
            float scrollbar = Mathf.Max(24f, GUI.skin.verticalScrollbar.fixedWidth + 8f);
            float width = Mathf.Max(1f, window.width - 2f * Padding - scrollbar);
            using (new GUILayout.VerticalScope(GUILayout.Width(width)))
                DrawWeldModuleContents(wrap);
        }
        static void DrawWeldModuleContents(GUIStyle wrap)
        {
            // Defer expensive source/config inspection and row changes to Layout.
            if (Event.current.type == EventType.Layout)
            {
                weldModuleFilter = weldModuleFilterInput.Trim();
                if (weldShowPartModules != weldShowPartModulesInput) weldModulesDirty = true;
                weldShowPartModules = weldShowPartModulesInput;
                weldHasIgnoredModules = weldIgnoredModules.Count != 0 || weldIgnoredInstances.Any;
                weldCollapsedModuleParts.Clear();
                weldCollapsedModuleParts.UnionWith(requestedCollapsedModuleParts);
            }
            if (Event.current.type == EventType.Layout && (weldModulesDirty || weldModules == null || weldModulesRevision != weldRevision))
                RefreshWeldModules();
            weldShowPartModulesInput = GUILayout.Toggle(weldShowPartModulesInput, "Advanced mode (show modules for each selected part)");
            GUILayout.Label(weldShowPartModules ? "Modules grouped by individual selected part." :
                "All modules on selected source parts and in the pending welded PART. Counts are grouped by module name.", wrap);
            GUILayout.Label(weldUseOriginalConfig ? "Using Original config files." : "Using After ModuleManager patches.", wrap);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Filter:", GUILayout.ExpandWidth(false));
                weldModuleFilterInput = GUILayout.TextField(weldModuleFilterInput, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Clear", GUILayout.ExpandWidth(false))) weldModuleFilterInput = "";
            }
            if (GUILayout.Button("Refresh modules")) weldModulesDirty = true;
            GUILayout.Label(weldShowPartModules ?
                "Red modules have errors. Ignore during weld excludes only that source module instance. A type ignored in the grouped view stays ignored for all parts. Individual selections reset if the config source changes." :
                "Red modules have errors. Ignore during weld removes every definition of that module type from the exported part, without changing the source vessel. Individual exclusions also apply.", wrap);
            if (weldHasIgnoredModules && GUILayout.Button("Clear ignored modules"))
            {
                weldIgnoredModules.Clear();
                weldIgnoredInstances.Clear();
                WeldModuleIgnoreChanged();
            }
            if (savedConfig != null && savedWeldRevision != weldRevision)
                GUILayout.Label("Module settings changed. Reset the saved config preview to generated and review your edits.", wrap);
            if (weldModules == null) return;
            GUILayout.Label("Source = chosen config definitions; additional = loaded or live modules not represented by that count; excluded = modules on selected parts removed by Weld Settings. Final = exported config definitions, not a guarantee of runtime functionality.", wrap);
            if (savedConfig != null && weldModules.HasFinal) GUILayout.Label("Final counts use the saved config preview edits.", wrap);
            if (!string.IsNullOrEmpty(weldModulesError))
                GUILayout.Label("Final module list unavailable: " + weldModulesError + " Source modules are shown below; their final status is unknown.", wrap);
            foreach (string note in weldModules.Notes) GUILayout.Label(note, wrap);
            if (weldShowPartModules)
            {
                DrawWeldPartModules(wrap);
                return;
            }
            var visibleRows = weldModules.Rows.Where(r => r.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            GUILayout.Label("Showing " + visibleRows.Count + " of " + weldModules.Rows.Count + " module types.", wrap);
            if (weldModules.HasFinal)
            {
                GUILayout.Label("Included in final weld (" + visibleRows.Count(r => r.Final > 0) + " module types, " + visibleRows.Sum(r => r.Final) + " definitions)", GUI.skin.box);
                foreach (var row in visibleRows.Where(r => r.Final > 0)) DrawWeldModuleRow(row, true, wrap);
                GUILayout.Space(6f);
                GUILayout.Label("Not included in final weld (" + visibleRows.Count(r => r.Final == 0) + " module types)", GUI.skin.box);
                foreach (var row in visibleRows.Where(r => r.Final == 0)) DrawWeldModuleRow(row, true, wrap);
            }
            else
            {
                GUILayout.Label("Source modules (final status unknown)", GUI.skin.box);
                foreach (var row in visibleRows) DrawWeldModuleRow(row, false, wrap);
            }
            if (weldModules.Rows.Count == 0) GUILayout.Label("No module definitions found.", wrap);
            else if (visibleRows.Count == 0) GUILayout.Label("No modules match the filter.", wrap);
        }
        static void DrawWeldPartModules(GUIStyle wrap)
        {
            GUILayout.Space(16f);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show modules for all parts"))
                    requestedCollapsedModuleParts.Clear();
                if (GUILayout.Button("Hide modules for all parts"))
                {
                    requestedCollapsedModuleParts.Clear();
                    requestedCollapsedModuleParts.UnionWith(weldModules.Parts.Select(p => p.Part));
                }
            }
            GUILayout.Space(16f);
            int shown = 0;
            bool firstVisiblePart = true;
            var partHeading = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, wordWrap = true, stretchWidth = true };
            foreach (var partRow in weldModules.Parts)
            {
                var visible = partRow.Modules.Where(m => m.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    partRow.Label.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                if (visible.Length == 0 && weldModuleFilter.Length != 0) continue;
                if (!firstVisiblePart) GUILayout.Space(16f);
                firstVisiblePart = false;
                bool expanded = !weldCollapsedModuleParts.Contains(partRow.Part);
                using (new GUILayout.HorizontalScope())
                {
                    bool requestedExpanded = GUILayout.Toggle(expanded, new GUIContent("", "Show modules for this part (display only)"),
                        HatchCheckboxStyle(), GUILayout.Width(24f), GUILayout.Height(24f));
                    if (requestedExpanded != expanded)
                    {
                        if (requestedExpanded) requestedCollapsedModuleParts.Remove(partRow.Part);
                        else requestedCollapsedModuleParts.Add(partRow.Part);
                    }
                    GUILayout.Label(partRow.Label + (partRow.Effective ? "" : " (excluded by weld options)"), partHeading, GUILayout.ExpandWidth(true));
                }
                if (!expanded) continue;
                // Indent the entire module section without shifting the part heading
                // or the right edge of the ignore checkboxes.
                GUILayout.BeginHorizontal();
                GUILayout.Space(48f);
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                    if (visible.Length == 0) GUILayout.Label("No modules on this part.", wrap);
                    foreach (var instance in visible)
                    {
                        ++shown;
                        string error;
                        bool hasError = partRow.Errors.TryGetValue(instance.Name, out error);
                        bool ignoredType = MorphedPartExporter.IsUserIgnoredWeldModule(instance.Name, weldIgnoredModules);
                        bool ignored = weldIgnoredInstances.Contains(partRow.Part, instance.Name, instance.Ordinal);
                        if (ignored || ignoredType) hasError = false;
                        var style = hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(instance.Name, wrap);
                        GUILayout.BeginVertical(GUI.skin.box);
                        GUILayout.Label(instance.Name + " #" + (instance.Ordinal + 1), style, GUILayout.ExpandWidth(true));
                        bool chosen = DrawModuleIgnoreControl(instance.Name, ignored, ignoredType, hasError);
                        if (chosen != ignored)
                        {
                            weldIgnoredInstances.Set(partRow.Part, instance.Name, instance.Ordinal, chosen);
                            WeldModuleIgnoreChanged();
                        }
                        string state = ignored || ignoredType ? "Ignored by user" : !partRow.Effective ? "Excluded by weld options" :
                            weldModules.HasFinal ? instance.State : "Final status unknown";
                        GUILayout.Label((instance.Configured ? "Source config" : "Additional loaded/live module") + " — " + state, style);
                        if (!string.IsNullOrEmpty(instance.Detail)) GUILayout.Label(instance.Detail, style);
                        if (hasError) GUILayout.Label(error, style);
                        GUILayout.EndVertical();
                    }
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Showing " + shown + " of " + weldModules.Parts.Sum(p => p.Modules.Count) + " source module instances.", wrap);
            GUILayout.Label("Status reflects the generated source plan. Generated-only modules and final totals (including fuel setup and manual preview edits) are shown in the grouped view. Merged source modules may contribute to a single exported definition.", wrap);
        }
        static void DrawWeldModuleRow(MorphedPartExporter.WeldModuleAuditRow row, bool hasFinal, GUIStyle wrap)
        {
            string counts = "Source: " + row.Source + "; additional: " + row.Additional + "; excluded: " + row.Excluded;
            int individuallyIgnored = weldModules.Parts.Sum(p => p.Modules.Count(m => m.Name == row.Name &&
                weldIgnoredInstances.Contains(p.Part, m.Name, m.Ordinal)));
            if (individuallyIgnored != 0) counts += "; individually ignored: " + individuallyIgnored;
            if (hasFinal)
            {
                counts += "; final: " + row.Final;
                if (row.Conditional > 0) counts += " (" + row.Conditional + " conditional)";
                if (row.Final > 0 && row.Source + row.Additional == 0) counts += "; generated or added";
                else if (row.Final > 0 && row.Final < row.Source + row.Additional) counts += "; some source instances merged, replaced or omitted";
                else if (row.Final == 0)
                {
                    counts += "; no final definition";
                    if (row.Source + row.Additional == 0 && row.Excluded > 0) counts += " (source parts excluded)";
                    else if (removeWeldFunctionality) counts += " (static snapshot)";
                    else if (row.Source == 0 && row.Additional > 0) counts += " (not in chosen config source)";
                }
            }
            string moduleError;
            bool hasError = weldModuleErrors.TryGetValue(row.Name, out moduleError);
            bool ignored = MorphedPartExporter.IsUserIgnoredWeldModule(row.Name, weldIgnoredModules);
            if (ignored) hasError = false;
            var rowStyle = hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(row.Name, wrap);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(row.Name, new GUIStyle(rowStyle) { fontStyle = FontStyle.Bold }, GUILayout.ExpandWidth(true));
            bool chosen = DrawModuleIgnoreControl(row.Name, ignored, false, hasError);
            if (chosen != ignored)
            {
                if (chosen) weldIgnoredModules.Add(row.Name);
                else
                {
                    weldIgnoredModules.Remove(row.Name);
                    if (row.Name == "ModuleControlSurface" || row.Name == "ModuleWeldedControlSurface")
                    {
                        weldIgnoredModules.Remove("ModuleControlSurface");
                        weldIgnoredModules.Remove("ModuleWeldedControlSurface");
                    }
                }
                WeldModuleIgnoreChanged();
            }
            GUILayout.Label(counts + (ignored ? "; ignored by user" : ""), rowStyle);
            if (hasError) GUILayout.Label(moduleError, rowStyle);
            GUILayout.EndVertical();
        }
        // Reserve a separate line for the switch in both views. A text toggle
        // remains readable even in skins with invisible empty checkbox textures.
        static bool DrawModuleIgnoreControl(string type, bool ignored, bool ignoredType, bool hasError)
        {
            bool required = type == "Welded" || type == "(unnamed)";
            bool enabled = GUI.enabled;
            bool editable = enabled && !required && !ignoredType;
            bool selected = ignored || ignoredType;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                string label = required ? "Required metadata" : ignoredType ? "Ignored for all parts" : "Ignore during weld";
                GUILayout.Label(new GUIContent(label, hasError ? "Exclude this module to resolve its error." : ""), GUILayout.ExpandWidth(false));
                try
                {
                    GUI.enabled = editable;
                    bool chosen = GUILayout.Toggle(selected, selected ? "Yes" : "No", GUI.skin.button,
                        GUILayout.Width(64f), GUILayout.Height(28f));
                    return editable ? chosen : ignored;
                }
                finally { GUI.enabled = enabled; }
            }
        }
        // Lightweight renderer for the guide's Markdown subset. Cache parsed text
        // on opening the Instructions tab instead of doing disk I/O on every OnGUI pass.
        static string FormatWeldInstructionInline(string text)
        {
            // Don't let angle-bracket markup from the file become Unity rich text.
            text = text.Replace("<", "\uFF1C").Replace(">", "\uFF1E");
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "<b>$1</b>");
            text = Regex.Replace(text, @"(?<!\*)\*([^*]+)\*(?!\*)", "<i>$1</i>");
            text = Regex.Replace(text, @"\u0060([^\u0060]+)\u0060", "$1");
            return text;
        }
        static void LoadWeldInstructions()
        {
            weldInstructionLines = new List<WeldInstructionLine>();
            weldInstructionsError = null;
            try
            {
                string path = Path.Combine(KSPUtil.ApplicationRootPath, WeldingInstructionsFile);
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    var heading = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
                    int level = heading.Success ? heading.Groups[1].Value.Length : 0;
                    if (heading.Success) line = heading.Groups[2].Value.Trim();
                    else line = Regex.Replace(line, @"^[-+*]\s+", "• ");
                    weldInstructionLines.Add(new WeldInstructionLine { Heading = level, Text = FormatWeldInstructionInline(line) });
                }
                if (!weldInstructionLines.Any(line => !string.IsNullOrWhiteSpace(line.Text)))
                    weldInstructionsError = "Welding instructions file is empty: " + WeldingInstructionsFile;
            }
            catch (Exception ex)
            {
                weldInstructionLines.Clear();
                weldInstructionsError = "Cannot load welding instructions from " + WeldingInstructionsFile + ": " + ex.Message;
            }
        }
        static void DrawWeldInstructions(GUIStyle wrap)
        {
            bool hidden = ScaleUserSettings.HideWeldingInstructions;
            bool chosen = GUILayout.Toggle(hidden, "Hide welding help button");
            if (chosen != hidden)
                ScaleSettingsWindow.SetHideWeldingInstructionsFromWelder(chosen, out weldInstructionsPreferenceError);
            GUILayout.Label(weldInstructionsPreferenceError ?? "Takes effect after closing the welding window. Re-enable in Settings.",
                string.IsNullOrEmpty(weldInstructionsPreferenceError) ? wrap : InvalidNameStyle(wrap));
            GUILayout.Space(8f);
            if (Event.current.type == EventType.Layout && weldInstructionLines == null)
                LoadWeldInstructions();
            if (weldInstructionLines == null) return;
            if (!string.IsNullOrEmpty(weldInstructionsError))
            {
                GUILayout.Label(weldInstructionsError, InvalidNameStyle(wrap));
                return;
            }
            var body = new GUIStyle(wrap) { richText = true, alignment = TextAnchor.UpperLeft };
            var title = new GUIStyle(body) { fontStyle = FontStyle.Bold, fontSize = Mathf.Max(18, body.fontSize + 4) };
            var heading = new GUIStyle(body) { fontStyle = FontStyle.Bold, fontSize = Mathf.Max(15, body.fontSize + 2) };
            foreach (WeldInstructionLine line in weldInstructionLines)
            {
                if (string.IsNullOrEmpty(line.Text)) GUILayout.Space(8f);
                else GUILayout.Label(line.Text, line.Heading == 1 ? title : line.Heading > 1 ? heading : body, GUILayout.ExpandWidth(true));
            }
        }
        static void DrawWeldModWarnings(GUIStyle wrap, GUIStyle warning)
        {
            GUILayout.Label("It is recommended to remove both ReStock and FreeIVA if they are installed before welding.", warning);
            GUILayout.Label("Restart KSP after removing either mod so that its patches and loaded assets are no longer active.", wrap);
            if (weldReStockInstalled)
            {
                GUILayout.Space(8f);
                GUILayout.Label("ReStock is installed", warning);
                GUILayout.Label("ReStock replaces the part model and all textures, which can cause problems since the weld will be using the configs as modified by ModuleManager.", wrap);
                GUILayout.Label("If ReStock is installed, the configs used will be those generated AFTER ModuleManager has modified them.", wrap);
            }
            if (weldFreeIVAInstalled)
            {
                GUILayout.Space(8f);
                GUILayout.Label("FreeIVA is installed", warning);
                GUILayout.Label("FreeIVA includes configs for B9PartSwitch which cannot be moved into the welded part. While ModuleFreeIVA definitions will be part of a functional weld when present in the chosen configs and not ignored, their support is considered experimental and is not guaranteed to work.", wrap);
            }
        }
        sealed class WeldHighlight
        {
            internal Part.HighlightType Type;
            internal Color Color;
            internal bool Active;
        }
        static readonly Dictionary<Part, WeldHighlight> weldHighlights = new Dictionary<Part, WeldHighlight>();
        static readonly Dictionary<Part, string> weldRowStates = new Dictionary<Part, string>();
        static readonly List<string> weldExcludedRows = new List<string>();
        static readonly List<Part> weldPhysicalParts = new List<Part>();
        static int weldDisplayRevision = -1;

        static void RestoreWeldHighlights(HashSet<Part> keep = null)
        {
            foreach (Part p in weldHighlights.Keys.ToArray())
            {
                if (p != null && keep != null && keep.Contains(p)) continue;
                var saved = weldHighlights[p];
                weldHighlights.Remove(p);
                if (p == null) continue;
                try
                {
                    p.SetHighlightType(saved.Type);
                    p.SetHighlightColor(saved.Color);
                    p.SetHighlight(saved.Active, false);
                }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("PartSculptor: Unable to restore weld highlight " + ex.Message); }
            }
        }

        static string WeldOmissionReason(Part p, HashSet<Part> reachable)
        {
            string reason = MorphedPartExporter.WeldExclusionReason(p, freezeWeldSolar);
            if (reason != null) return reason;
            if (!reachable.Contains(p)) return "Not connected through eligible parts";
            if (weldIncompatibleEngines.Contains(p)) return "Incompatible engine";
            if (!weldSelection.Contains(p)) return "Not selected";
            if (!includeWeldSeparators && MorphedPartExporter.HasWeldSeparator(p))
                return "Engine plate, decoupler or separator removed by choice";
            if (includeWeldCompounds == false && MorphedPartExporter.HasWeldCompound(p))
                return "Compound part removed by choice";
            if (includeWeldCompounds == false && includeWeldSeparators) return "Disconnected by compound removal";
            if (includeWeldCompounds != false) return "Disconnected by removal of engine plate, decoupler or separator";
            return "Disconnected by removal of a compound part or separator";
        }

        static string WeldInclusionLabel(Part p)
        {
            if (MorphedPartExporter.HasWeldCompound(p))
                return includeWeldCompounds == true ? " [Appearance only]" : " [Choose in Weld Settings]";
            if (removeWeldFunctionality)
                return keepWeldIVAAndCrew ? " [Static, IVA and crew retained where applicable]" : " [Appearance only]";
            if (MorphedPartExporter.HasWeldSeparator(p)) return " [Appearance only]";
            if (MorphedPartExporter.HasWeldWheel(p))
                return includeWeldSeparators || !MorphedPartExporter.HasWeldWheel(p, WeldExclusions)
                    ? " [Appearance only — static gear]" : " [Wheel functionality blocks weld]";
            if (freezeWeldSolar && MorphedPartExporter.HasAnimatedWeldSolar(p)) return " [Fixed solar panel]";
            return "";
        }

        // Rebuild on Layout after a selection, option or vessel change. Keep the
        // control count stable during mouse events, including branch deselection.
        static void RefreshWeldDisplay()
        {
            if (weldDisplayRevision == weldRevision) return;
            var included = EffectiveWeldSelection();
            RestoreWeldHighlights(included);
            weldRowStates.Clear();
            weldExcludedRows.Clear();
            var listedParts = new HashSet<Part>(weldCandidates);
            int index = 0;
            foreach (Part p in weldPhysicalParts)
            {
                if (p == null) continue;
                bool listed = listedParts.Contains(p);
                if (listed) ++index;
                if (!included.Contains(p))
                {
                    string reason = WeldOmissionReason(p, weldEligible);
                    if (weldSelection.Contains(p)) weldRowStates[p] = " [Excluded — " + reason + "]";
                    string title = p.partInfo != null ? p.partInfo.title : p.name;
                    weldExcludedRows.Add((listed ? index + ". " : "") + title + " — " + reason);
                    continue;
                }
                weldRowStates[p] = WeldInclusionLabel(p);
                if (weldHighlights.ContainsKey(p)) continue;
                try
                {
                    weldHighlights[p] = new WeldHighlight { Type = p.highlightType, Color = p.highlightColor, Active = p.HighlightActive };
                    p.SetHighlightType(Part.HighlightType.AlwaysOn);
                    p.SetHighlightColor(p == weldAnchor ? Color.cyan : Color.green);
                    p.SetHighlight(true, false);
                }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("PartSculptor: Unable to highlight weld selection " + ex.Message); }
            }
            weldDisplayRevision = weldRevision;
        }
        enum Section { General, Modules, Crew, Inventory, Solar, Special, Fuel, Advanced, ModuleList }
        static readonly HashSet<Section> expanded = new HashSet<Section>();
        static readonly HashSet<Section> nextExpanded = new HashSet<Section>();
        static Section? focusSection;
        static bool needCompound, needWheel, needHatch, resetPending, resetConfirm;
        internal static bool omitInterior, reportSources = true, reportWarnings = true, reportComments = true;
        internal static bool logDetails, logRcs, logAnimations, logSolar, logColliders;
        internal static Part interiorSource;
        internal static int interiorIndex;
        static string fuelSummary, fuelContents, outputStats, geometryNotes;
        static readonly List<string> solarRows = new List<string>(), specialRows = new List<string>();
        static readonly List<KeyValuePair<Part, ConfigNode>> interiors = new List<KeyValuePair<Part, ConfigNode>>();
        static int crewTotal, solarWarnings;
        static void ResetAdvanced()
        {
            reportSources = reportWarnings = reportComments = true;
            logDetails = logRcs = logAnimations = logSolar = logColliders = false;
        }
        static void ResetSettingsView()
        {
            nextExpanded.Clear();
            nextExpanded.Add(Section.General);
            expanded.Clear();
            focusSection = null;
            needCompound = needWheel = needHatch = resetPending = resetConfirm = false;
            interiorSource = null;
            interiorIndex = 0;
            omitInterior = false;
            interiors.Clear();
            solarRows.Clear();
            specialRows.Clear();
            ResetAdvanced();
        }
        static void ResetSettings()
        {
            ResetSettingsView();
            removeWeldFunctionality = keepWeldIVAAndCrew = freezeWeldSolar = false;
            includeWeldCompounds = null;
            includeWeldSeparators = sumWeldInventories = weldAsSubassembly = false;
            weldUseOriginalConfig = !weldRequiresPatchedConfig;
            weldIgnoredModules.Clear();
            weldIgnoredInstances.Clear();
            weldModuleFilterInput = weldModuleFilter = "";
            weldShowPartModulesInput = weldShowPartModules = false;
            requestedCollapsedModuleParts.Clear();
            weldFuelBlocks = weldFuelSnapshot = weldFuelBasis = weldFuelDisplay = null;
            selectedWeldHatch = referenceWeldHatch != null ? referenceWeldHatch : (weldHatches.Count == 1 ? weldHatches[0] : null);
            ClearPreview();
            WeldModuleIgnoreChanged();
            RefreshWeldCache();
            weldTabScroll[(int)WeldTab.Settings] = Vector2.zero;
        }

        static bool Fold(Section id, string label, string summary, int errors = 0, int warnings = 0)
        {
            bool open = expanded.Contains(id);
            var style = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, wordWrap = true,
                fixedHeight = 0f, fontStyle = FontStyle.Bold };
            if (errors > 0) style.normal.textColor = Color.red;
            else if (warnings > 0) style.normal.textColor = Color.yellow;
            string caption = (open ? "−  " : "+  ") + label + (string.IsNullOrEmpty(summary) ? "" : "  —  " + summary);
            if (errors > 0) caption += "  •  " + errors + " error(s)";
            if (warnings > 0) caption += "  •  " + warnings + " warning(s)";
            GUILayout.Space(5f);
            if (GUILayout.Button(caption, style, GUILayout.ExpandWidth(true), GUILayout.MinHeight(30f)))
            {
                if (open) nextExpanded.Remove(id); else nextExpanded.Add(id);
            }
            if (focusSection == id && Event.current.type == EventType.Repaint)
            {
                weldTabScroll[(int)WeldTab.Settings] = new Vector2(0, GUILayoutUtility.GetLastRect().y);
                focusSection = null;
            }
            return open;
        }
        static void WarningLink(string key, string message, GUIStyle style)
        {
            if (!GUILayout.Button(message, style, GUILayout.ExpandWidth(true))) return;
            if (key == "red:selection" || key == "red:engine") { requestedWeldTab = WeldTab.PartSelection; return; }
            string hint = (key + " " + message).ToLowerInvariant();
            Section target = key == "red:name" || key == "red:title" ? Section.General :
                hint.Contains("solar") ? Section.Solar :
                hint.Contains("hatch") || hint.Contains("crew") || hint.Contains("iva ") ? Section.Crew :
                hint.Contains("inventory") ? Section.Inventory :
                hint.Contains("fuel config") || hint.Contains("fuel switch") ? Section.Fuel :
                hint.Contains("compound") || hint.Contains("wheel") || hint.Contains("separator") || hint.Contains("decoupl") ? Section.Special :
                Section.Modules;
            requestedWeldTab = WeldTab.Settings;
            focusSection = target;
            nextExpanded.Add(target);
            if (target == Section.Modules) nextExpanded.Add(Section.ModuleList);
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

        static GUIStyle ModuleStatusStyle(string type, GUIStyle normal)
        {
            if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(weldExperimentalModuleWarnings) ||
                !weldExperimentalModuleWarnings.Contains(type)) return normal;
            var style = new GUIStyle(normal);
            style.normal.textColor = Color.yellow;
            return style;
        }
        static GUIStyle WeldActionStyle(string left, string right, out float width, out float height)
        {
            var style = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedHeight = 0f, fixedWidth = 0f };
            // Reserve one third of the usable row for flexible space between the buttons.
            float usable = window.width - 2f * Padding - 24f - Mathf.Max(24f, GUI.skin.verticalScrollbar.fixedWidth + 8f) - 16f;
            width = Mathf.Max(1f, usable / 3f);
            height = Mathf.Max(30f, Mathf.Max(style.CalcHeight(new GUIContent(left), width),
                style.CalcHeight(new GUIContent(right), width)));
            return style;
        }

        static void DrawSettings(GUIStyle wrap, GUIStyle warning, HashSet<Part> parts, bool hasCompounds, bool hasSeparators,
            bool hatchError, bool wheelError, bool canFuel, string error, string titleError)
        {
            if (Event.current.type == EventType.Layout)
            {
                bool decision = hasCompounds && !includeWeldCompounds.HasValue;
                if (wheelError && !needWheel) nextExpanded.Add(Section.Special);
                needWheel = wheelError;
                if (decision && !needCompound) nextExpanded.Add(Section.Special);
                if (hatchError && !needHatch) nextExpanded.Add(Section.Crew);
                needCompound = decision;
                needHatch = hatchError;
                expanded.Clear();
                expanded.UnionWith(nextExpanded);
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Expand all")) nextExpanded.UnionWith(Enum.GetValues(typeof(Section)).Cast<Section>());
                if (GUILayout.Button("Collapse all")) nextExpanded.Clear();
            }
            if (Fold(Section.General, "General settings", parts.Count + " included • " + (weldPhysicalParts.Count - parts.Count) + " excluded",
                (error == null ? 0 : 1) + (titleError == null ? 0 : 1)))
            {
                GUILayout.Label(weldSelection.Count + " selected. " + outputStats, wrap);
                GUILayout.Label("New part name (letters, numbers, underscores and dashes only)", wrap);
                error = WeldNameError();
                string inputName = GUILayout.TextField(name, 80, error == null ? GUI.skin.textField : InvalidNameStyle(GUI.skin.textField));
                if (name != inputName) { name = inputName; ++weldRevision; }
                error = WeldNameError();
                GUILayout.Label("Part title (display name in the VAB/SPH)", wrap);
                titleError = MorphedPartExporter.WeldTitleError(weldTitle);
                GUIStyle titleStyle = new GUIStyle(titleError == null ? GUI.skin.textField : InvalidNameStyle(GUI.skin.textField)) { richText = false };
                string newTitle = GUILayout.TextField(weldTitle, titleStyle);
                if (!string.Equals(newTitle, weldTitle, StringComparison.Ordinal))
                {
                    weldTitle = newTitle;
                    ++weldRevision;
                }
                titleError = MorphedPartExporter.WeldTitleError(weldTitle);

                GUILayout.Label("Config source for all selected parts:", wrap);
                if (weldRequiresPatchedConfig)
                    GUILayout.Label(weldReStockInstalled ? "After ModuleManager patches (required: ReStock installed)" : "After ModuleManager patches (required: ReStock model in the weld)", wrap);
                else
                {
                    int configSource = GUILayout.SelectionGrid(weldUseOriginalConfig ? 0 : 1,
                        new[] { "Original config files", "After ModuleManager patches" }, 2);
                    if ((configSource == 0 || configSource == 1) && (configSource == 0) != weldUseOriginalConfig)
                    {
                        weldUseOriginalConfig = configSource == 0;
                        weldIgnoredInstances.Clear();
                        ++weldRevision; confirmWeldWarning = false;
                        // A preview saved under the other source must never be displayed or exported.
                        ClearPreview();
                        failed = false;
                        status = "Config source changed to " + WeldConfigBasis() + ". Preview will be regenerated.";
                        RefreshWeldModuleWarnings();
                    }
                }
                GUILayout.Label("Active config source: " + WeldConfigBasis(), wrap);
                bool subassembly = GUILayout.Toggle(weldAsSubassembly, "Save as subassembly instead of a regular catalog part (experimental)");
                if (subassembly != weldAsSubassembly)
                {
                    weldAsSubassembly = subassembly;
                    ++weldRevision;
                    ClearPreview();
                    confirmWeldWarning = false;
                }
                if (weldAsSubassembly)
                    GUILayout.Label("After exporting, click Insert subassembly (experimental) to save it in the current game's Subassemblies. The underlying PART and model must remain in GameData. Save your craft first. Do not restart before insertion succeeds.", wrap);
                GUILayout.Label("Advanced settings control which comments are kept. Live geometry, resources, mass, cost and crew are combined from the vessel.", wrap);

                if (error != null) GUILayout.Label(error, InvalidNameStyle(wrap));
                if (titleError != null) GUILayout.Label(titleError, InvalidNameStyle(wrap));
            }
            int ignored = weldModules == null ? 0 : weldModules.Parts.Sum(p => p.Modules.Count(m =>
                weldIgnoredModules.Contains(m.Name) || weldIgnoredInstances.Contains(p.Part, m.Name, m.Ordinal)));
            string moduleSummary = removeWeldFunctionality ? "Static snapshot" :
                weldModules != null && weldModules.HasFinal ? weldModules.Rows.Sum(r => r.Final) + " final • " + ignored + " ignored" : "Final counts unavailable";
            if (Fold(Section.Modules, "Functional modules", moduleSummary, weldModuleErrors.Count, weldExperimentalWarningGroups.Count))
            {
                int mode = !removeWeldFunctionality ? 0 : keepWeldIVAAndCrew ? 1 : 2;
                // Only a positive transition can change mode. Clicking the active toggle leaves it checked.
                int chosen = mode;
                if (GUILayout.Toggle(mode == 0, "Retain functional modules") && mode != 0) chosen = 0;
                if (GUILayout.Toggle(mode == 1, "Remove functional modules, leave IVA and crew") && mode != 1) chosen = 1;
                if (GUILayout.Toggle(mode == 2, "Remove functional modules, IVA and crew (static snapshot)") && mode != 2) chosen = 2;
                if (chosen != mode)
                {
                    removeWeldFunctionality = chosen != 0;
                    keepWeldIVAAndCrew = chosen == 1;
                    WeldRemovalOptionsChanged();
                }
                if (!removeWeldFunctionality && Fold(Section.ModuleList, "Module list", moduleSummary)) DrawWeldModules(wrap);
            }
            if ((crewTotal > 0 || interiors.Count > 0 || weldHatches.Count > 0 || omitInterior || focusSection == Section.Crew) &&
                Fold(Section.Crew, "Crew, IVA and hatches", (RemoveWeldIVAAndCrew ? 0 : crewTotal) + " crew • " +
                    (selectedWeldHatch != null && !RemoveWeldIVAAndCrew ? "1 hatch" : "No hatch"), hatchError ? 1 : 0,
                    !RemoveWeldIVAAndCrew && crewTotal > 0 ? (weldHatches.Count == 0 ? 1 : 0) + (omitInterior || interiors.Count == 0 ? 1 : 0) : 0))
            {
                GUILayout.Label("Source crew capacity " + crewTotal + "   •   Final capacity " + (RemoveWeldIVAAndCrew ? 0 : crewTotal), wrap);
                if (RemoveWeldIVAAndCrew) GUILayout.Label("The static snapshot removes crew, IVA and hatches.", wrap);
                else
                {
                    bool omit = GUILayout.Toggle(omitInterior, "Remove IVA (keep crew capacity)");
                    if (omit != omitInterior) { omitInterior = omit; WeldRemovalOptionsChanged(); }
                    if (crewTotal > 0 && weldHatches.Count == 0) GUILayout.Label("Crew will have no accessible hatch.", warning);
                    if (crewTotal > 0 && (omitInterior || interiors.Count == 0)) GUILayout.Label("Crew capacity retained without an IVA.", warning);
                    if (weldFreeIVAInstalled) GUILayout.Label("FreeIVA support is experimental. Review Mod Warnings.", warning);
                    if (!omitInterior && interiors.Count > 0)
                    {
                        if (interiors.Count > 1) GUILayout.Label("Only one IVA can be retained. Check seat compatibility.", warning);
                        int current = interiors.FindIndex(pair => pair.Key == interiorSource);
                        current = current < 0 ? 0 : Math.Min(interiors.Count - 1, current + interiorIndex);
                        int pick = GUILayout.SelectionGrid(current, interiors.Select(pair => pair.Key.partInfo.title + " — " + pair.Value.GetValue("name")).ToArray(), 1);
                        if (pick >= 0 && pick != current)
                        {
                            interiorSource = interiors[pick].Key;
                            interiorIndex = interiors.Take(pick).Count(pair => pair.Key == interiorSource);
                            WeldRemovalOptionsChanged();
                        }
                    }
                    DrawWeldHatches(wrap);
                }
            }
            var inventories = MorphedPartExporter.WeldInventories(parts, weldIgnoredInstances).ToArray();
            if (inventories.Length > 0 || weldIgnoredModules.Contains("ModuleInventoryPart") || focusSection == Section.Inventory)
            {
                bool removed = weldIgnoredModules.Contains("ModuleInventoryPart");
                string largest = MorphedPartExporter.InventorySummary(inventories, false);
                string combined = MorphedPartExporter.InventorySummary(inventories, true);
                if (Fold(Section.Inventory, "Inventory", removeWeldFunctionality || removed ? "Removed" : sumWeldInventories ? combined : largest))
                {
                    if (removeWeldFunctionality) GUILayout.Label("Static snapshots omit inventory functionality.", wrap);
                    else
                    {
                        int mode = removed ? 2 : sumWeldInventories ? 1 : 0;
                        int choice = GUILayout.SelectionGrid(mode, new[] { "Use largest single inventory — " + largest,
                            "Merge welded cargo volumes — " + combined, "Remove inventory functionality" }, 1);
                        if (choice != mode)
                        {
                            if (choice == 2) weldIgnoredModules.Add("ModuleInventoryPart");
                            else weldIgnoredModules.Remove("ModuleInventoryPart");
                            sumWeldInventories = choice == 1;
                            WeldModuleIgnoreChanged();
                        }
                        GUILayout.Label("The exported inventory starts empty. Stored items are not copied.", wrap);
                    }
                }
            }
            if ((solarRows.Count > 0 || focusSection == Section.Solar) && Fold(Section.Solar, "Solar panels", Math.Max(0, solarRows.Count - 1) + " panels", 0, solarWarnings))
            {
                bool hasAnimatedSolar = EditorLogic.fetch != null && EditorLogic.fetch.ship != null &&
                    EditorLogic.fetch.ship.parts.Any(MorphedPartExporter.HasAnimatedWeldSolar);
                if (hasAnimatedSolar)
                {
                    bool freeze = GUILayout.Toggle(freezeWeldSolar, "Treat animated solar panels as static (no tracking or deployment)");
                    GUILayout.Label("Fully extend the panels in the editor before welding. The current extended geometry and power generation are retained.", wrap);
                    if (freeze != freezeWeldSolar)
                    {
                        freezeWeldSolar = freeze;
                        ++weldRevision;
                        ClearPreview();
                        confirmWeldWarning = false;
                        RefreshWeldCache();
                    }
                }

                foreach (string line in solarRows) GUILayout.Label(line, wrap);
            }
            if ((specialRows.Count > 0 || hasCompounds || hasSeparators || includeWeldSeparators || focusSection == Section.Special) &&
                Fold(Section.Special, "Special parts and static geometry", specialRows.Count + " affected • " +
                    (weldSelection.Count - parts.Count) + " excluded", (needCompound ? 1 : 0) + (wheelError ? 1 : 0)))
            {
                if (hasCompounds)
                {
                    GUILayout.Label("Compound parts (struts and fuel lines, including External Fuel Duct)", wrap);
                    bool? choice = includeWeldCompounds;
                    bool showChosen = GUILayout.Toggle(includeWeldCompounds == true, "Include them for show");
                    bool removeChosen = GUILayout.Toggle(includeWeldCompounds == false, "Remove them from the weld");
                    if (includeWeldCompounds != true && showChosen) choice = true;
                    if (includeWeldCompounds != false && removeChosen) choice = false;
                    if (choice != includeWeldCompounds)
                    {
                        includeWeldCompounds = choice;
                        ++weldRevision;
                        confirmWeldWarning = false;
                        UpdateWeldSelection(new HashSet<Part>(weldSelection));
                    }
                    GUILayout.Label("Visual-only inclusion freezes the live mesh; no strut joint or fuel transfer is retained. Removal also omits mass and cost.", wrap);
                }
                // Shared static inclusion choice: separators and wheel-module removal.
                {
                    bool keep = GUILayout.Toggle(includeWeldSeparators, "Include engine plates, decouplers, seperators, wheels and landing gear without functionality");
                    if (keep != includeWeldSeparators)
                    {
                        includeWeldSeparators = keep;
                        ++weldRevision;
                        ClearPreview();
                        confirmWeldWarning = false;
                        UpdateWeldSelection(new HashSet<Part>(weldSelection));
                    }
                    if (hasSeparators)
                        GUILayout.Label("When unchecked, engine plates, decouplers, separators and branches disconnected from the reference part are excluded. Including retains geometry, solid colliders and attachment nodes, but no separation, jettison or dynamic node switching.", wrap);
                    if (weldSelection.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions)))
                        GUILayout.Label("Wheels and landing gear are static when included; extend landing legs before welding. No wheel or landing gear functionality is retained. When unchecked, functional wheel welding is blocked unless all functional modules are removed.", wrap);
                }

                foreach (string line in specialRows) GUILayout.Label(line, wrap);
            }
            if (Fold(Section.Fuel, "Fuel Switch Configurator", fuelSummary, 0, weldFuelBlocks != null && weldModulesError != null ? 1 : 0))
            {
                if (removeWeldFunctionality) GUILayout.Label("Fuel switching requires a functional weld.", warning);
                else if (savedConfig != null) GUILayout.Label("Reset manual preview edits before opening the configurator.", warning);
                else if (!canFuel) GUILayout.Label("Resolve selection and validation errors before editing fuel.", warning);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24f);
                    const string openLabel = "Open Fuel Switch Configurator", refreshLabel = "Refresh current configuration";
                    float actionWidth, actionHeight;
                    var actionStyle = WeldActionStyle(openLabel, refreshLabel, out actionWidth, out actionHeight);
                    bool enabled = GUI.enabled;
                    GUI.enabled = enabled && canFuel && savedConfig == null;
                    if (GUILayout.Button(openLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight))) OpenWeldFuelConfig();
                    GUI.enabled = enabled;
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(refreshLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight))) weldModulesDirty = true;
                }
                if (weldModulesError != null) GUILayout.Label(weldModulesError, warning);
                GUILayout.Label(weldModulesError == null ? "Current fuel configuration" : "Configuration unavailable or out of date", wrap);
                using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                    GUILayout.Label(fuelContents ?? "No configuration available.", wrap);
                if (weldFuelBlocks != null && GUILayout.Button("Remove saved welded fuel config"))
                {
                    weldFuelBlocks = weldFuelSnapshot = weldFuelBasis = weldFuelDisplay = null;
                    WeldModuleIgnoreChanged();
                    ClearPreview();
                }
            }
            if (Fold(Section.Advanced, "Advanced settings", reportComments && reportSources && reportWarnings &&
                !logDetails && !logRcs && !logAnimations && !logSolar && !logColliders ? "Defaults" : "Custom"))
            {
                GUILayout.Label("Export report • " + WeldConfigBasis(), wrap);
                bool comments = GUILayout.Toggle(reportComments, "Preserve original configuration comments");
                bool warnings = GUILayout.Toggle(reportWarnings, "Include welding warnings as comments");
                bool sources = GUILayout.Toggle(reportSources, "Include source part information");
                bool rcs = GUILayout.Toggle(logRcs, "Enable RCS diagnostic logging on export and in flight");
                if (comments != reportComments || warnings != reportWarnings || sources != reportSources || rcs != logRcs)
                {
                    reportComments = comments; reportWarnings = warnings; reportSources = sources; logRcs = rcs;
                    WeldModuleIgnoreChanged();
                }
                logDetails = GUILayout.Toggle(logDetails, "Detailed welding logging");
                logAnimations = GUILayout.Toggle(logAnimations, "Animation diagnostic logging");
                logSolar = GUILayout.Toggle(logSolar, "Solar panel diagnostic logging");
                logColliders = GUILayout.Toggle(logColliders, "Collider diagnostic logging");
                if (weldRequiresPatchedConfig) GUILayout.Label("ReStock requires the loaded configuration.", wrap);
                if (!string.IsNullOrEmpty(weldExperimentalModuleWarnings)) GUILayout.Label(weldExperimentalModuleWarnings, warning);
                if (!string.IsNullOrEmpty(weldModuleWarnings)) GUILayout.Label(weldModuleWarnings, wrap);
                if (!reportWarnings) GUILayout.Label("Enable the warning report to inspect binding details.", wrap);
                GUILayout.Label("Transform, animation and effect bindings", wrap);
                GUILayout.Label(string.IsNullOrEmpty(geometryNotes) ? "No binding changes available." : geometryNotes, wrap);
                GUILayout.Label("Collider checks run during model export. Static wheels and legs lose suspension. Extend legs before welding.", wrap);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24f);
                    const string advancedLabel = "Reset advanced settings", allLabel = "Reset all weld settings";
                    float actionWidth, actionHeight;
                    var actionStyle = WeldActionStyle(advancedLabel, allLabel, out actionWidth, out actionHeight);
                    if (GUILayout.Button(advancedLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)))
                    {
                        ResetAdvanced();
                        WeldModuleIgnoreChanged();
                    }
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(allLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight))) resetConfirm = true;
                }
                if (resetConfirm)
                {
                    GUILayout.Label("Discard module choices, fuel setup and preview edits? Name, title and eligible selections are retained.", warning);
                    if (GUILayout.Button("Confirm reset")) resetPending = true;
                    if (GUILayout.Button("Cancel reset")) resetConfirm = false;
                }
            }
        }

        const float WeldStatusHeight = 26f;

        // A grouped issue is displayed once per reason, even if several parts share it.
        static int WeldReasonCount(IEnumerable<string> groups)
        {
            return groups.Sum(key => key.Count(c => c == '\n'));
        }

        static void DrawWeldStatus(int included, int errors, int warnings, bool needsConfirmation)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool current = !weldModulesDirty && weldModules != null && weldModulesRevision == weldRevision;
            string modules = current && weldModules.HasFinal ? weldModules.Rows.Sum(r => r.Final).ToString() : "—";
            string state = !current ? "Updating…" : errors > 0 ? "Review Errors" :
                !weldModules.HasFinal ? "Review Settings" : needsConfirmation ? "Acknowledgment required on Weld tab" : "Ready to Weld";
            var items = new[] { new GUIContent(included + "/" + weldPhysicalParts.Count + " Parts"),
                new GUIContent(modules + " Modules"), new GUIContent(errors + (errors == 1 ? " Error" : " Errors")),
                new GUIContent(warnings + (warnings == 1 ? " Warning" : " Warnings")), new GUIContent(state) };
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false,
                fixedWidth = 0f, fixedHeight = 0f, padding = new RectOffset(), fontSize = 13 };
            var bar = new Rect(Padding, window.height - WeldStatusHeight - 2f, window.width - 2f * Padding - WeldResizeGrip, WeldStatusHeight);
            var divider = new GUIContent("|");
            float width;
            const float marker = 14f;
            do
            {
                width = items.Sum(item => style.CalcSize(item).x) + 2f * marker + 4f * style.CalcSize(divider).x;
                if (width + 24f <= bar.width || style.fontSize <= 10) break;
                --style.fontSize;
            } while (true);
            float gap = Mathf.Clamp((bar.width - width) / 8f, 0f, 12f);
            float x = bar.x + Mathf.Max(0f, (bar.width - width - 8f * gap) / 2f);
            Color old = GUI.color;
            try
            {
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = Color.white;
                style.normal.textColor = Color.white;
                for (int i = 0; i < items.Length; ++i)
                {
                    if (i > 0)
                    {
                        float separator = style.CalcSize(divider).x;
                        style.Draw(new Rect(x + gap, bar.y, separator, bar.height), divider, false, false, false, false);
                        x += separator + 2f * gap;
                    }
                    if (i == 2 || i == 3)
                    {
                        // IMGUI skins often lack emoji glyphs. Paint the two dots directly.
                        GUI.color = i == 2 ? new Color(1f, .22f, .22f) : new Color(1f, .58f, .1f);
                        float top = Mathf.Round(bar.center.y) - 5f;
                        for (int row = 0; row < 10; ++row)
                        {
                            float dy = row - 4.5f;
                            float half = Mathf.Round(Mathf.Sqrt(25f - dy * dy));
                            GUI.DrawTexture(new Rect(Mathf.Round(x) + 5f - half, top + row, half * 2f, 1f), Texture2D.whiteTexture);
                        }
                        GUI.color = Color.white;
                        x += marker;
                    }
                    float itemWidth = style.CalcSize(items[i]).x;
                    style.Draw(new Rect(x, bar.y, itemWidth, bar.height), items[i], false, false, false, false);
                    x += itemWidth;
                }
            }
            finally { GUI.color = old; }
        }

        static void DrawWeld(int id)
        {
            if (Event.current.type == EventType.Layout && resetPending) ResetSettings();
            DrawWeldResizeGrip();
            // Defer changes to Layout to keep IMGUI control IDs and scroll views stable.
            if (Event.current.type == EventType.Layout && requestedWeldTab.HasValue)
            {
                if (requestedWeldTab.Value == WeldTab.Instructions) weldReturnTab = weldTab;
                weldTab = requestedWeldTab.Value;
                if (weldTab != WeldTab.PartSelection)
                {
                    RestoreWeldHighlights();
                    weldDisplayRevision = -1;
                }
                requestedWeldTab = null;
                if (weldTab == WeldTab.Settings) weldModulesDirty = true;
                else focusSection = null;
                if (weldTab == WeldTab.Weld) weldModulesDirty = true;
                if (weldTab == WeldTab.Instructions) weldInstructionLines = null;
            }
            if (Event.current.type == EventType.Layout && requestedAdvancedWeldWarnings.HasValue)
            {
                showAdvancedWeldWarnings = requestedAdvancedWeldWarnings.Value;
                requestedAdvancedWeldWarnings = null;
            }
            if (showWeldHelpButton && WindowCloseButton.DrawHelp())
                requestedWeldTab = weldTab == WeldTab.Instructions ? weldReturnTab : WeldTab.Instructions;
            // Help has its own scroll position outside the tab grid.
            string[] tabLabels = weldVisibleTabLabels;
            int tabIndex = Array.IndexOf(weldVisibleTabs, weldTab);
            int tabColumns = window.width < 100f * tabLabels.Length ? 4 : tabLabels.Length;
            int tabRows = (tabLabels.Length + tabColumns - 1) / tabColumns;
            float tabsHeight = tabRows == 1 ? 42f : 36f * tabRows;
            GUIStyle tabStyle = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedWidth = 0f, fixedHeight = 0f };
            int tab = GUI.SelectionGrid(new Rect(Padding, TitleHeight, window.width - 2f * Padding, tabsHeight),
                tabIndex, tabLabels, tabColumns, tabStyle);
            if (tab >= 0 && tab < weldVisibleTabs.Length && weldVisibleTabs[tab] != weldTab)
                requestedWeldTab = weldVisibleTabs[tab];
            Rect body = new Rect(Padding, TitleHeight + tabsHeight + 4f, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - tabsHeight - 4f - FooterHeight - WeldStatusHeight));
            GUILayout.BeginArea(body);
            weldTabScroll[(int)weldTab] = GUILayout.BeginScrollView(weldTabScroll[(int)weldTab], GUILayout.ExpandHeight(true));
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUIStyle warning = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
            warning.normal.textColor = Color.yellow;
            var redParts = new HashSet<Part>();
            var yellowParts = new HashSet<Part>();
            string error = WeldNameError();
            string titleError = MorphedPartExporter.WeldTitleError(weldTitle);
            if (weldTab == WeldTab.ModWarnings) DrawWeldModWarnings(wrap, warning);
            if (weldTab == WeldTab.Instructions) DrawWeldInstructions(wrap);
            if (weldTab == WeldTab.PartSelection)
            {
                if (Event.current.type == EventType.Layout) RefreshWeldDisplay();
                int referenceIndex = weldCandidates.IndexOf(weldAnchor);
                GUILayout.Label(referenceIndex >= 0 && referenceIndex < weldRowLabels.Count
                    ? "Reference part — " + weldRowLabels[referenceIndex] : "Reference part unavailable", wrap);
                GUILayout.Label("Cyan marks the reference. Green marks other included parts. Checked parts excluded by Weld Settings are listed below.", wrap);
                var eligible = weldEligible;
                var selectionStyle = new GUIStyle(GUI.skin.toggle) { wordWrap = true, fixedHeight = 0f };
                GUILayout.BeginHorizontal();
                bool branch = GUILayout.Button("Select branch");
                bool all = GUILayout.Button("Select all");
                bool clear = GUILayout.Button("Clear selection");
                GUILayout.EndHorizontal();
                if (branch || all || clear)
                {
                    var previousSelection = new HashSet<Part>(weldSelection);
                    if (branch) SelectBranch(weldAnchor, eligible);
                    if (all) SelectConnectedWeldParts(weldAnchor, eligible, false);
                    if (clear) weldSelection.Clear();
                    UpdateWeldSelection(previousSelection);
                }
                for (int i = 0; i < weldCandidates.Count; ++i)
                {
                    Part p = weldCandidates[i];
                    bool anchor = p == weldAnchor;
                    bool oldEnabled = GUI.enabled;
                    bool wasSelected = p != null && weldSelection.Contains(p);
                    bool incompatible = p != null && weldIncompatibleEngines.Contains(p);
                    // An engine which became incompatible after a live change must
                    // still be removable; never allow a new incompatible selection.
                    GUI.enabled = oldEnabled && p != null && !anchor && eligible.Contains(p) &&
                        (wasSelected || (!incompatible && weldFrontier.Contains(p)));
                    // Always draw the same control type, even for a removed part.
                    string rowLabel = i < weldRowLabels.Count ? weldRowLabels[i] : "(Unavailable; reopen dialog)";
                    if (incompatible) rowLabel += " [Different engine]";
                    string state;
                    if (p != null && weldRowStates.TryGetValue(p, out state)) rowLabel += state;
                    using (new GUILayout.HorizontalScope())
                    {
                        bool selected = GUILayout.Toggle(wasSelected, "", selectionStyle);
                        GUILayout.Label(rowLabel);
                        bool changed = GUI.enabled && selected != wasSelected;
                        GUI.enabled = oldEnabled;
                        if (changed)
                        {
                            var previousSelection = new HashSet<Part>(weldSelection);
                            if (selected) weldSelection.Add(p); else weldSelection.Remove(p);
                            // Prune only after a real selection change, not for every row.
                            UpdateWeldSelection(previousSelection);
                        }
                    }
                }
                GUILayout.Label("Selected parts: " + weldSelection.Count + " (minimum 2). Only parts attached to the selection can be added; removing a bridge deselects its disconnected branch. Procedural parts, Infernal Robotics and stock robotics parts cannot be welded, even as static snapshots. Engine plates, decouplers, separators, wheels and landing gear may be included without functionality. Animated solar panels are listed; enable static solar conversion to select eligible tracking panels. Unsupported tracking panels remain excluded; Conformal Decals cannot be welded.", wrap);
                if (weldIncompatibleEngines.Count != 0)
                    GUILayout.Label("Only identical engines can be selected. Deselect all selected engines to choose a different engine type (unless the reference is an engine).", wrap);
            }
            bool hasCompounds = weldSelection.Any(MorphedPartExporter.HasWeldCompound);
            bool hasSeparators = weldSelection.Any(MorphedPartExporter.HasWeldSeparator);
            // Calculate validity independently of the current tab. Options can change
            // the effective selection without changing the checked rows.
            var effectiveSelection = EffectiveWeldSelection();
            // Share one revision-based audit between the status bar, settings and final review.
            if (Event.current.type == EventType.Layout && (weldModulesDirty || weldModules == null || weldModulesRevision != weldRevision))
            {
                ReadSettingsSources(effectiveSelection);
                RefreshWeldModules();
            }
            bool compoundError = (hasCompounds && !includeWeldCompounds.HasValue) || effectiveSelection.Count < 2;
            if (weldTab == WeldTab.PartSelection)
            {
                GUILayout.Label("Parts to weld after options: " + effectiveSelection.Count, wrap);
                GUILayout.Space(8f);
                GUILayout.Label("Excluded parts (" + weldExcludedRows.Count + ")", wrap);
                foreach (string row in weldExcludedRows) GUILayout.Label(row, wrap);
            }
            if (weldTab == WeldTab.Weld)
            {
                GUILayout.Label(weldTitle + " (" + name + ")", wrap);
                if (GUILayout.Button("Manage welded parts...")) WeldedPartsWindow.Open();
                GUILayout.Label("Output: GameData/" + MorphedPartExporter.WeldExportDirectory + "/" + (error == null ? name : "<part-name>"), wrap);
            }
            string controlSurfaceError = MorphedPartExporter.WeldControlSurfaceSelectionError(effectiveSelection, WeldExclusions);
            string solarPoseError = freezeWeldSolar ? effectiveSelection.Select(p => MorphedPartExporter.FrozenSolarError(p, WeldExclusions)).FirstOrDefault(e => e != null) : null;
            bool hatchError = !RemoveWeldIVAAndCrew && weldHatches.Count != 0 && !StaticMuWriter.CanExportWeldHatch(selectedWeldHatch);
            bool parachuteError = !removeWeldFunctionality && effectiveSelection.Any(p => MorphedPartExporter.HasWeldParachute(p, WeldExclusions));
            bool wheelError = !removeWeldFunctionality && !includeWeldSeparators && effectiveSelection.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions));
            bool deployableError = !removeWeldFunctionality && effectiveSelection.Any(p => MorphedPartExporter.HasWeldDeployable(p, freezeWeldSolar, WeldExclusions));
            bool hasFunctionality = weldUseOriginalConfig || weldFeatures != MorphedPartExporter.WeldFeatures.None || !string.IsNullOrEmpty(weldModuleWarnings) || !string.IsNullOrEmpty(weldExperimentalModuleWarnings);
            int errors = (error != null ? 1 : 0) + (titleError != null ? 1 : 0) +
                (effectiveSelection.Count < 2 ? 1 : 0) + (hasCompounds && !includeWeldCompounds.HasValue ? 1 : 0) +
                (hatchError ? 1 : 0) + (weldEngineError != null ? 1 : 0) + (controlSurfaceError != null ? 1 : 0) +
                (solarPoseError != null ? 1 : 0) + (parachuteError ? 1 : 0) + (wheelError ? 1 : 0) +
                (deployableError ? 1 : 0) + WeldReasonCount(weldRedWarningGroups.Keys);
            bool showAuditError = errors == 0 && !string.IsNullOrEmpty(weldModulesError) && (!failed || status != weldModulesError);
            if (showAuditError) ++errors;
            if (failed && !string.IsNullOrEmpty(status)) ++errors;
            int warnings = (weldUseOriginalConfig ? 1 : 0) + (hasCompounds ? 1 : 0) + (hasSeparators ? 1 : 0) +
                (!includeWeldSeparators && MorphedPartExporter.HasWeldSeparator(weldAnchor) ? 1 : 0) +
                (hasCompounds && includeWeldCompounds == false && !effectiveSelection.Contains(weldAnchor) ? 1 : 0) +
                weldYellowWarningGroups.Count + WeldReasonCount(weldExperimentalWarningGroups.Keys);
            if (weldTab == WeldTab.Settings)
                DrawSettings(wrap, warning, effectiveSelection, hasCompounds, hasSeparators, hatchError, wheelError,
                    !removeWeldFunctionality && error == null && titleError == null && !compoundError && !hatchError &&
                    !parachuteError && !deployableError && !wheelError && solarPoseError == null && controlSurfaceError == null && weldEngineError == null,
                    error, titleError);
            if (weldTab == WeldTab.Warnings)
            {
                bool advanced = GUILayout.Toggle(showAdvancedWeldWarnings, "Advanced");
                if (advanced != showAdvancedWeldWarnings) requestedAdvancedWeldWarnings = advanced;
                var deferredToggles = new List<Action>();
                if (weldUseOriginalConfig && showAdvancedWeldWarnings)
                    using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                        GUILayout.Label(MorphedPartExporter.WeldOriginalMeshWarning + " Original configs may contain different modules or conditional nodes. Review the preview carefully; a missing literal PART blocks export in this mode. ModuleManager will still process the new part on restart.", warning, GUILayout.ExpandWidth(true));
                if (hasCompounds)
                    DrawWeldWarning("yellow:compound", MorphedPartExporter.WeldCompoundChoiceWarning, warning,
                        weldSelection.Where(MorphedPartExporter.HasWeldCompound), yellowParts, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                if (hasSeparators)
                    DrawWeldWarning("yellow:separator", includeWeldSeparators ? MorphedPartExporter.WeldSeparatorChoiceWarning : "Engine plates, decouplers, separators and disconnected branches will be excluded. Enable inclusion in Weld Settings to retain them without functionality.", warning,
                        weldSelection.Where(MorphedPartExporter.HasWeldSeparator), yellowParts, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                if (!includeWeldSeparators && MorphedPartExporter.HasWeldSeparator(weldAnchor))
                    DrawWeldWarning("yellow:separator-reference", "Reopen welding with a different reference part to remove this reference.", warning, showNonToggleable: showAdvancedWeldWarnings);
                if (hasCompounds && includeWeldCompounds == false && !effectiveSelection.Contains(weldAnchor))
                    DrawWeldWarning("yellow:compound-reference", "The reference is a compound part. Reopen welding with a non-compound reference to remove it.", warning, showNonToggleable: showAdvancedWeldWarnings);
                if (weldFeatures != MorphedPartExporter.WeldFeatures.None)
                {
                    // Each feature has its own actual affected parts, not the union of all yellow warnings.
                    foreach (var feature in weldYellowWarningGroups.OrderBy(pair => (int)pair.Key))
                        DrawWeldWarning("yellow:feature:" + feature.Key, WarningPanelText(MorphedPartExporter.WeldWarning(feature.Key, removeWeldFunctionality, weldUnmappedModules, keepWeldIVAAndCrew)),
                            warning, feature.Value, yellowParts,
                            allowDeselection: RemoveWeldIVAAndCrew || feature.Key != MorphedPartExporter.WeldFeatures.Crew, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                }
                foreach (var group in weldExperimentalWarningGroups)
                {
                    int newline = group.Key.IndexOf('\n');
                    string heading = group.Key.Substring(0, newline);
                    string count = group.Value.Count > 1 ? " (" + group.Value.Count + " parts)" : "";
                    foreach (string reason in group.Key.Substring(newline + 1).Split('\n'))
                        DrawWeldWarning("yellow:module:" + group.Key + "\nreason:" + reason, heading + count + "\n" + WarningPanelText(reason),
                            warning, group.Value, yellowParts, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                }
                foreach (Action drawToggle in deferredToggles) drawToggle();
                if (deferredToggles.Count != 0)
                    DrawWarningDeselection("Deselect toggled parts with yellow warnings", yellowParts, wrap);
                else if (!showAdvancedWeldWarnings)
                    GUILayout.Label("No selectable yellow warnings. Enable Advanced to show informational warnings.", wrap);
                else if (!weldUseOriginalConfig && weldYellowWarningGroups.Count == 0 && weldExperimentalWarningGroups.Count == 0 && !hasCompounds && !hasSeparators)
                    GUILayout.Label("No yellow warnings.", wrap);
            }
            if (weldTab == WeldTab.Errors)
            {
                var deferredToggles = new List<Action>();
                GUILayout.Label("Parts listed here cannot be welded due to the specified errors.", wrap);
                DrawWeldWarning("red:name", error, InvalidNameStyle(wrap));
                DrawWeldWarning("red:title", titleError, InvalidNameStyle(wrap));
                if (effectiveSelection.Count < 2)
                    DrawWeldWarning("red:selection", "Select at least two connected parts after exclusions. Check Part Selection and Weld Settings.", InvalidNameStyle(wrap));
                if (hasCompounds && !includeWeldCompounds.HasValue)
                    DrawWeldWarning("red:compound-choice", "Choose whether to include or remove compound parts in Weld Settings.", InvalidNameStyle(wrap));
                if (hatchError)
                    DrawWeldWarning("red:hatch", referenceWeldHatch != null ? "Cannot retain reference hatch: " + StaticMuWriter.WeldHatchLabel(referenceWeldHatch, weldCandidates) : "Select an exportable hatch in Weld Settings before previewing or exporting.", InvalidNameStyle(wrap));
                if (weldEngineError != null) DrawWeldWarning("red:engine", weldEngineError, InvalidNameStyle(wrap),
                    EffectiveWeldSelection().Where(p => weldIncompatibleEngines.Contains(p)), redParts, deferredToggles: deferredToggles);
                if (controlSurfaceError != null) DrawWeldWarning("red:control-surface", controlSurfaceError, InvalidNameStyle(wrap),
                    effectiveSelection.Where(p => MorphedPartExporter.CountWeldControlSurfaces(p, WeldExclusions) != 0), redParts, deferredToggles: deferredToggles);
                if (solarPoseError != null) DrawWeldWarning("red:solar-pose", solarPoseError, InvalidNameStyle(wrap),
                    effectiveSelection.Where(p => MorphedPartExporter.FrozenSolarError(p, WeldExclusions) != null), redParts, deferredToggles: deferredToggles);
                if (parachuteError)
                {
                    var chuteErrorStyle = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
                    chuteErrorStyle.normal.textColor = Color.red;
                    DrawWeldWarning("red:parachute", MorphedPartExporter.WeldParachuteError, chuteErrorStyle,
                        effectiveSelection.Where(p => MorphedPartExporter.HasWeldParachute(p, WeldExclusions)), redParts, deferredToggles: deferredToggles);
                }
                if (wheelError)
                    DrawWeldWarning("red:wheel", MorphedPartExporter.WeldWheelError, InvalidNameStyle(wrap),
                        effectiveSelection.Where(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions)), redParts, deferredToggles: deferredToggles);
                if (deployableError)
                {
                    var deployableErrorStyle = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
                    deployableErrorStyle.normal.textColor = Color.red;
                    DrawWeldWarning("red:deployable", MorphedPartExporter.WeldDeployableError, deployableErrorStyle,
                        effectiveSelection.Where(p => MorphedPartExporter.HasWeldDeployable(p, freezeWeldSolar, WeldExclusions)), redParts, deferredToggles: deferredToggles);
                }
                foreach (var group in weldRedWarningGroups)
                {
                    int newline = group.Key.IndexOf('\n');
                    string heading = group.Key.Substring(0, newline);
                    string count = group.Value.Count > 1 ? " (" + group.Value.Count + " parts)" : "";
                    // One toggle per warning reason, with the original grouped part heading.
                    foreach (string reason in group.Key.Substring(newline + 1).Split('\n'))
                        DrawWeldWarning("red:module:" + group.Key + "\nreason:" + reason, heading + count + "\n" + WarningPanelText(reason),
                            InvalidNameStyle(wrap), group.Value, redParts, deferredToggles: deferredToggles);
                }
                if (showAuditError) DrawWeldWarning("red:audit", weldModulesError, InvalidNameStyle(wrap));
                if (failed && !string.IsNullOrEmpty(status)) DrawWeldWarning("red:status", status, InvalidNameStyle(wrap));
                foreach (Action drawToggle in deferredToggles) drawToggle();
                if (weldRedWarningGroups.Count != 0 || parachuteError || deployableError || wheelError || solarPoseError != null || controlSurfaceError != null || weldEngineError != null || hatchError || error != null || titleError != null || compoundError || failed || showAuditError)
                    DrawWarningDeselection("Deselect toggled parts with red warnings", redParts, wrap);
                else GUILayout.Label("No red warnings or errors.", wrap);
            }
            if (weldTab == WeldTab.Weld)
            {
                GUILayout.Label(outputStats, wrap);
                GUILayout.Label("Fuel setup — " + fuelSummary, wrap);
                if (weldModulesError != null) GUILayout.Label(weldModulesError, warning);
                GUILayout.Label("Parts to weld: " + effectiveSelection.Count + " (minimum 2).", wrap);
                GUILayout.Label("Geometry, mass, cost and resources are combined. Numeric config properties use the lowest value; the title comes from the title field and the description from the reference part. The original vessel is unchanged.", wrap);
                if (hasFunctionality)
                    GUILayout.Label("Review the Warnings and Errors tabs before acknowledging the weld warning. Retained functionality is experimental and may not work.", wrap);
                if (compoundError || hatchError || error != null || titleError != null || weldEngineError != null || parachuteError || deployableError || wheelError || solarPoseError != null || controlSurfaceError != null)
                    GUILayout.Label("Preview and export are unavailable. Review Part Selection, Weld Settings and Errors.", wrap);
                bool warningEnabled = GUI.enabled;
                GUI.enabled = warningEnabled && hasFunctionality;
                confirmWeldWarning = GUILayout.Toggle(hasFunctionality && confirmWeldWarning, "I understand the weld warning");
                GUI.enabled = warningEnabled;
                if (savedConfig != null) GUILayout.Label("Saved config edits will be used. If selection or values change, review the preview again.", wrap);
            }
            // The Mod Warnings tab already explains the installed ReStock config requirement.
            if (!string.IsNullOrEmpty(status) && !failed &&
                (weldTab != WeldTab.ModWarnings || status != WeldReStockInstalledStatus))
                GUILayout.Label(status, wrap);
            if (failed && weldTab != WeldTab.Errors) GUILayout.Label("See Errors for the last operation error.", wrap);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            DrawWeldStatus(effectiveSelection.Count, errors, warnings, hasFunctionality && !confirmWeldWarning);
            float y = window.height - FooterHeight - WeldStatusHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 4f * Padding - WeldResizeGrip) / 3f);
            bool enabled = GUI.enabled;
            if (weldTab == WeldTab.Weld)
            {
                try
                {
                    GUI.enabled = enabled && error == null && weldSelection.Count >= 2 && weldEngineError == null && !compoundError && !parachuteError && !deployableError && !wheelError && solarPoseError == null && controlSurfaceError == null && !hatchError && titleError == null && (!hasFunctionality || confirmWeldWarning);
                    if (GUI.Button(new Rect(Padding, y, w, h), "Preview config")) OpenPreview();
                    if (GUI.Button(new Rect(2f * Padding + w, y, w, h), "Export welded part"))
                    {
                        try
                        {
                            RefreshWeldCache();
                            ValidateWeldWarning();
                            if (savedConfig != null && savedWeldRevision != weldRevision)
                                throw new InvalidOperationException("Weld selection or settings changed. Reopen Preview config, reset to generated and review your edits.");
                            weldOmissions = CollectWeldOmissions();
                            if (weldOmissions.Count == 0)
                                FinishWeldExport();
                            else
                            {
                                weldConfirmationRevision = weldRevision;
                                weldConfirmationScroll = Vector2.zero;
                                requestedWeldConfirmation = true;
                            }
                        }
                        catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                        if (failed) requestedWeldTab = WeldTab.Errors;
                    }
                }
                finally { GUI.enabled = enabled; }
            }
            float closeWidth = weldTab == WeldTab.Weld ? w : Mathf.Min(160f, window.width - 2f * Padding - WeldResizeGrip);
            if (GUI.Button(new Rect(window.width - Padding - WeldResizeGrip - closeWidth, y, closeWidth, h), "Close") | WindowCloseButton.Draw(window))
            { owner = null; ClearPreview(); ClearWeldCache(); }
            // Draw last so buttons, fields, scrollbars and the resize grip take priority.
            GUI.DragWindow();
        }

        // Re-scan the physical vessel, not the filtered candidate list: hidden
        // tracking solar panels and decals must appear in the confirmation as omissions.
        static Dictionary<Part, string> CollectWeldOmissions()
        {
            if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
                throw new InvalidOperationException("No editor vessel is available.");
            var vessel = new HashSet<Part>(EditorLogic.fetch.ship.parts);
            var connected = MorphedPartExporter.ConnectedWeldParts(weldAnchor, vessel, true);
            if (!connected.Contains(weldAnchor) || !weldSelection.IsSubsetOf(connected) || weldSelection.Count < 2)
                throw new InvalidOperationException("Weld selection changed. Review the selected parts.");
            var allowed = new HashSet<Part>(connected.Where(p => MorphedPartExporter.WeldExclusionReason(p, freezeWeldSolar) == null));
            var reachable = MorphedPartExporter.ConnectedWeldParts(weldAnchor, allowed, true);
            var effective = new HashSet<Part>(SelectedWeldParts());
            var omitted = new Dictionary<Part, string>();
            foreach (Part p in EditorLogic.fetch.ship.parts)
            {
                if (p == null || !connected.Contains(p) || effective.Contains(p)) continue;
                string reason = WeldOmissionReason(p, reachable);
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                omitted[p] = title + " — " + reason;
            }
            return omitted;
        }
        static void FinishWeldExport()
        {
            ValidateWeldFuelBasis();
            completedWeldDestination = MorphedPartExporter.ExportWelded(weldAnchor, SelectedWeldParts(), name, weldTitle, savedConfig, savedBaseline, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, weldFuelBlocks, keepWeldIVAAndCrew, includeWeldSeparators, weldIgnoredModules, weldIgnoredInstances);
            status = "Exported to " + completedWeldDestination;
            failed = false;
            weldCompletionPending = true;
        }
        static void DrawWeldConfirmation(int id)
        {
            var wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            GUILayout.BeginArea(new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight)));
            GUILayout.Label("Parts to weld: " + EffectiveWeldSelection().Count + "    Excluded parts: " + weldOmissions.Count, wrap);
            GUILayout.Label("The following parts will not be included in the exported part. The original vessel is unchanged.", wrap);
            weldConfirmationScroll = GUILayout.BeginScrollView(weldConfirmationScroll, GUILayout.ExpandHeight(true));
            if (weldOmissions.Count == 0) GUILayout.Label("No excluded parts.", wrap);
            foreach (string line in weldOmissions.Values) GUILayout.Label(line, wrap);
            GUILayout.EndScrollView();
            GUILayout.Label("Continue with welding?", wrap);
            GUILayout.EndArea();
            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 3f * Padding) / 2f);
            if (GUI.Button(new Rect(Padding, y, w, h), "Continue welding"))
            {
                try
                {
                    RefreshWeldCache();
                    ValidateWeldWarning();
                    var current = CollectWeldOmissions();
                    if (weldConfirmationRevision != weldRevision || current.Count != weldOmissions.Count ||
                        current.Any(pair => !weldOmissions.TryGetValue(pair.Key, out string previous) || previous != pair.Value))
                        throw new InvalidOperationException("The vessel or exclusions changed. Review the selection and confirm again.");
                    if (savedConfig != null && savedWeldRevision != weldRevision)
                        throw new InvalidOperationException("Weld selection or settings changed. Review your config edits again.");
                    FinishWeldExport();
                }
                catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                requestedWeldConfirmation = false;
                if (failed) requestedWeldTab = WeldTab.Errors;
            }
            if (GUI.Button(new Rect(2f * Padding + w, y, w, h), "Cancel") | WindowCloseButton.Draw(window))
                requestedWeldConfirmation = false;
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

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
        static void CancelWeldResize()
        {
            if (weldResizeControl != 0 && GUIUtility.hotControl == weldResizeControl)
                GUIUtility.hotControl = 0;
            weldResizeControl = 0;
            weldResizePending = false;
        }
        static void DrawWeldResizeGrip()
        {
            Rect grip = new Rect(window.width - WeldResizeGrip - 3f, window.height - WeldResizeGrip - 3f,
                WeldResizeGrip, WeldResizeGrip);
            int control = GUIUtility.GetControlID(FocusType.Passive, grip);
            Event e = Event.current;
            switch (e.GetTypeForControl(control))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && grip.Contains(e.mousePosition))
                    {
                        weldResizeControl = control;
                        GUIUtility.hotControl = control;
                        weldResizeMouse = e.mousePosition;
                        weldResizeStart = new Vector2(window.width, window.height);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (weldResizeControl == control && GUIUtility.hotControl == control)
                    {
                        weldResizeRequested = weldResizeStart + e.mousePosition - weldResizeMouse;
                        weldResizePending = true;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (weldResizeControl == control && e.button == 0)
                    {
                        CancelWeldResize();
                        e.Use();
                    }
                    break;
                case EventType.Layout:
                    if (weldResizeControl != 0 && !Input.GetMouseButton(0)) CancelWeldResize();
                    break;
            }
            GUI.Box(grip, new GUIContent("///", "Drag to resize welding window"), GUI.skin.box);
        }
        static void ApplyWeldResize()
        {
            if (!weldResizePending) return;
            weldResizePending = false;
            // Limit growth to available space so the top-left corner remains fixed.
            float maxWidth = Mathf.Max(1f, Screen.width - ScreenMargin - window.x);
            float maxHeight = Mathf.Max(1f, Screen.height - ScreenMargin - window.y);
            weldWindowSize.x = Mathf.Clamp(weldResizeRequested.x, Mathf.Min(WeldMinWidth, maxWidth), maxWidth);
            weldWindowSize.y = Mathf.Clamp(weldResizeRequested.y, Mathf.Min(WeldMinHeight, maxHeight), maxHeight);
        }
        // Keep the entire dialog on-screen, not just a draggable title corner.
        static void FitWindowToScreen()
        {
            bool weldSize = welding && !weldCompleted;
            window.width = Mathf.Min(weldSize ? weldWindowSize.x : PreferredWidth, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            window.height = Mathf.Min(weldSize ? weldWindowSize.y : PreferredHeight, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            window.x = Mathf.Clamp(window.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - window.width));
            window.y = Mathf.Clamp(window.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - window.height));
        }
        internal static void CloseFor(ModulePartSculptor module)
        {
            if (owner == module && weldIntroOpen) CloseWeldIntro();
            if (owner == module) { owner = null; ClearPreview(); ClearWeldCache(); }
        }
        static void ClearPreview()
        {
            previewOpen = false;
            requestedPreview = null;
            previewText = previewBaseline = previewStatus = savedConfig = savedBaseline = null;
            previewScroll = Vector2.zero;
        }
        static void FitPreviewToScreen()
        {
            previewWindow.width = Mathf.Min(760f, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            previewWindow.height = Mathf.Min(600f, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            previewWindow.x = Mathf.Clamp(previewWindow.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - previewWindow.width));
            previewWindow.y = Mathf.Clamp(previewWindow.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - previewWindow.height));
        }
        internal static void DrawFor(ModulePartSculptor module)
        {
            if (owner == null || owner != module || !HighLogic.LoadedSceneIsEditor) return;
            if (welding && FuelSwitchConfigurator.EditorWindow.IsEditingWeldFuel) return;
            if (weldIntroOpen)
            {
                if (!weldIntroContinue || Event.current.type != EventType.Layout)
                {
                    DrawWeldIntro();
                    return;
                }
                Part anchor = weldIntroAnchor;
                CloseWeldIntro();
                if (anchor == null) { CloseFor(module); return; }
                OpenWeld(module, anchor);
            }
            FitWindowToScreen();
            GUISkin old = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                // Switch windows on Layout, keeping IMGUI control IDs stable.
                if (Event.current.type == EventType.Layout && requestedPreview.HasValue)
                {
                    previewOpen = requestedPreview.Value;
                    requestedPreview = null;
                }
                if (Event.current.type == EventType.Layout && requestedWeldConfirmation.HasValue)
                {
                    weldConfirmationOpen = requestedWeldConfirmation.Value;
                    requestedWeldConfirmation = null;
                    if (!weldConfirmationOpen) weldOmissions = null;
                }
                if (welding && weldConfirmationOpen)
                {
                    window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeldConfirmation, "PartSculptor - Confirm excluded parts");
                    FitWindowToScreen();
                }
                else if (previewOpen)
                {
                    FitPreviewToScreen();
                    previewWindow = ClickThruBlocker.GUIWindow(PreviewWindowId, previewWindow, DrawPreview, "PartSculptor - Edit export config");
                    FitPreviewToScreen();
                }
                else
                {
                    if (welding && weldCompletionPending && Event.current.type == EventType.Layout)
                    {
                        weldCompletionPending = false;
                        weldCompleted = true;
                        ClearPreview();
                        ClearWeldCache();
                        bodyScroll = Vector2.zero;
                    }
                    if (welding && weldCompleted)
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeldComplete, "PartSculptor - Weld complete");
                    else if (welding)
                    {
                        // Coalesce bursts of editor notifications; no scanning on Repaint.
                        if (Event.current.type == EventType.Layout)
                        {
                            float now = Time.realtimeSinceStartup;
                            if (now >= nextWeldRefresh || (weldCacheDirty && now >= nextWeldDirtyRefresh))
                                RefreshWeldCache();
                            ApplyWarningDeselection();
                        }
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeld, "PartSculptor - Weld parts");
                        ApplyWeldResize();
                    }
                    else window = ClickThruBlocker.GUIWindow(WindowId, window, Draw, "PartSculptor - Export morphed part");
                    FitWindowToScreen();
                }
            }
            finally { GUI.skin = old; }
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
        static void ValidateWeldWarning()
        {
            if (!HasWeldIntroAcknowledgment())
                throw new InvalidOperationException("Acknowledge the experimental welding notice before continuing.");
            // UI caches are never trusted for action-time validation. PrepareWeld
            // independently checks live eligibility and connectivity as well.
            if (!RemoveWeldIVAAndCrew)
            {
                int revision = weldRevision;
                RefreshWeldHatches();
                if (revision != weldRevision)
                    throw new InvalidOperationException("Available hatches changed. Review the hatch selection before continuing.");
            }
            var selectedParts = SelectedWeldParts();
            if (weldUseOriginalConfig && (MorphedPartExporter.ReStockInstalled || selectedParts.Any(MorphedPartExporter.UsesReStockWeldModel)))
            {
                RefreshWeldConfigRequirement();
                RefreshWeldModuleWarnings();
                throw new InvalidOperationException("ReStock installation or model detected. After ModuleManager patches is now required; review the updated weld before continuing.");
            }
            if (!removeWeldFunctionality && !includeWeldSeparators && selectedParts.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions)))
                throw new InvalidOperationException(MorphedPartExporter.WeldWheelError);
            string controlSurfaceError = MorphedPartExporter.WeldControlSurfaceSelectionError(selectedParts, WeldExclusions);
            if (controlSurfaceError != null) throw new InvalidOperationException(controlSurfaceError);
            var liveUnmappedModules = new SortedSet<string>(StringComparer.Ordinal);
            var liveFeatures = MorphedPartExporter.GetWeldFeatures(selectedParts, removeFunctionality: removeWeldFunctionality,
                useOriginalConfig: weldUseOriginalConfig, unmappedModules: liveUnmappedModules, keepIVAAndCrew: keepWeldIVAAndCrew, removeWheelModules: includeWeldSeparators, ignores: WeldExclusions);
            if (liveFeatures != weldFeatures || !liveUnmappedModules.SetEquals(weldUnmappedModules))
            {
                confirmWeldWarning = false;
                weldCacheDirty = true;
                throw new InvalidOperationException("Selected part functionality changed. Review the updated weld warning before continuing.");
            }
            var experimental = new List<string>();
            string liveModuleWarnings = MorphedPartExporter.GetWeldModuleWarnings(selectedParts, weldUseOriginalConfig, removeWeldFunctionality, experimentalWarnings: experimental, removeWheelModules: includeWeldSeparators, ignores: WeldExclusions);
            string liveExperimentalWarnings = string.Join("\n", experimental.ToArray());
            if (!string.Equals(liveModuleWarnings, weldModuleWarnings, StringComparison.Ordinal) ||
                !string.Equals(liveExperimentalWarnings, weldExperimentalModuleWarnings, StringComparison.Ordinal))
            {
                confirmWeldWarning = false;
                weldCacheDirty = true;
                throw new InvalidOperationException("Selected part module warnings changed. Review the updated weld warning before continuing.");
            }
            if ((weldUseOriginalConfig || liveFeatures != MorphedPartExporter.WeldFeatures.None || !string.IsNullOrEmpty(liveModuleWarnings) || !string.IsNullOrEmpty(liveExperimentalWarnings)) && !confirmWeldWarning)
                throw new InvalidOperationException("Acknowledge the weld warning before continuing.");
        }
        static void OpenPreview()
        {
            try
            {
                if (welding) ValidateWeldWarning();
                string generated = welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan);
                previewBaseline = savedConfig != null ? savedBaseline : generated;
                previewText = savedConfig ?? generated;
                previewWeldRevision = savedConfig != null ? savedWeldRevision : weldRevision;
                previewStatus = (!welding || previewWeldRevision == weldRevision) && string.Equals(previewBaseline, generated, StringComparison.Ordinal) ?
                    "Edit the generated part.cfg. Save keeps your edits for Export; Cancel discards this session's changes." :
                    "Export settings or part values changed. Copy any edits you want to keep, then use Reset to generated before saving.";
                previewScroll = Vector2.zero;
                requestedPreview = true;
            }
            catch (Exception ex) { failed = true; status = "Cannot preview config: " + ex.Message; if (welding) requestedWeldTab = WeldTab.Errors; else bodyScroll.y = float.MaxValue; }
        }
        static void DrawPreview(int id)
        {
            float width = Mathf.Max(1f, previewWindow.width - 2f * Padding);
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUIStyle editor = new GUIStyle(GUI.skin.textArea) { wordWrap = true, richText = false };
            string text = previewText ?? "";
            float statusHeight = Mathf.Min(96f, Mathf.Max(42f, wrap.CalcHeight(new GUIContent(previewStatus ?? ""), width)));
            GUI.Label(new Rect(Padding, TitleHeight, width, statusHeight), previewStatus ?? "", wrap);
            float top = TitleHeight + statusHeight + 4f;
            Rect scrollRect = new Rect(Padding, top, width, Mathf.Max(1f, previewWindow.height - top - FooterHeight));
            float textWidth = Mathf.Max(1f, scrollRect.width - 24f);
            float textHeight = Mathf.Max(scrollRect.height, editor.CalcHeight(new GUIContent(text + "\n"), textWidth) + 12f);
            previewScroll = GUI.BeginScrollView(scrollRect, previewScroll, new Rect(0f, 0f, textWidth, textHeight));
            previewText = GUI.TextArea(new Rect(0f, 0f, textWidth, textHeight), text, editor);
            GUI.EndScrollView();
            float y = previewWindow.height - FooterHeight + 5f;
            float h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (width - 8f) / 3f);
            if (GUI.Button(new Rect(Padding, y, w, h), "Reset to generated"))
            {
                try
                {
                    previewBaseline = welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan);
                    previewText = previewBaseline;
                    previewWeldRevision = weldRevision;
                    previewScroll = Vector2.zero;
                    previewStatus = "Generated config restored in the preview. Save to accept, or Cancel to keep the previous saved edits.";
                    GUI.FocusControl(null);
                }
                catch (Exception ex) { previewStatus = ex.Message; }
            }
            if (GUI.Button(new Rect(Padding + w + 4f, y, w, h), "Save"))
            {
                try
                {
                    string generated = welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan);
                    if ((welding && previewWeldRevision != weldRevision) || !string.Equals(generated, previewBaseline, StringComparison.Ordinal))
                        throw new InvalidOperationException("Export config changed. Reset to generated and review your edits again.");
                    MorphedPartExporter.ValidateEditedConfig(previewText, name, welded: welding);
                    if (welding)
                    {
                        MorphedPartExporter.ValidateIgnoredWeldModules(previewText);
                        MorphedPartExporter.ValidateUserIgnoredWeldModules(previewText, weldIgnoredModules);
                        MorphedPartExporter.ValidateWeldWheelDefinitions(previewText, SelectedWeldParts());
                        MorphedPartExporter.ValidateWeldTitleConfig(previewText, name, weldTitle);
                        MorphedPartExporter.ValidateWeldDestination(previewText, weldAsSubassembly);
                        MorphedPartExporter.ValidateWeldParachuteConfig(previewText);
                        MorphedPartExporter.ValidateWeldDeployableConfig(previewText);
                        MorphedPartExporter.ValidateWeldDecoupleConfig(previewText);
                        MorphedPartExporter.ValidateWeldCompoundConfig(previewText);
                        MorphedPartExporter.ValidateWeldGlowStripConfig(previewText);
                    }
                    if (welding) previewText = MorphedPartExporter.StripWeldPartInfoModules(previewText);
                    previewText = MorphedPartExporter.StripExcludedExportModules(previewText);
                    if (welding && !removeWeldFunctionality && !MorphedPartExporter.IsUserIgnoredWeldModule("ModuleInventoryPart", weldIgnoredModules))
                        previewText = MorphedPartExporter.RestoreWeldInventory(previewText, SelectedWeldParts(), sumWeldInventories, weldIgnoredInstances);
                    if (welding) MorphedPartExporter.ValidateInstanceIgnoredWeldModules(previewText, generated, SelectedWeldParts(), weldIgnoredInstances);
                    savedConfig = previewText;
                    savedBaseline = previewBaseline;
                    savedWeldRevision = previewWeldRevision;
                    if (welding) weldModulesDirty = true;
                    failed = false;
                    status = "Config saved for this export. No files written yet.";
                    requestedPreview = false;
                }
                catch (Exception ex) { previewStatus = "Cannot save config: " + ex.Message; }
            }
            if (GUI.Button(new Rect(Padding + 2f * (w + 4f), y, w, h), "Cancel") | WindowCloseButton.Draw(previewWindow))
                requestedPreview = false;
            GUI.DragWindow(new Rect(0f, 0f, previewWindow.width, TitleHeight));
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

    internal static class MorphedPartExporter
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
        internal static ConfigNode SettingsSource(Part p, bool original)
        {
            if (p == null || p.partInfo == null) return null;
            if (!original) return p.partInfo.partConfig;
            try { return LoadOriginalConfig(p, new ExportPlan()); }
            catch (Exception) { return null; } // Preview reports the exact source error.
        }
        internal static string InventorySummary(ModuleInventoryPart[] items, bool sum)
        {
            if (items.Length == 0) return "No available inventory";
            var largest = items.OrderByDescending(m => !m.HasPackedVolumeLimit).ThenByDescending(m => m.packedVolumeLimit).First();
            long slots = sum ? items.Sum(m => (long)m.InventorySlots) : largest.InventorySlots;
            double volume = sum ? items.Sum(m => (double)m.packedVolumeLimit) : largest.packedVolumeLimit;
            return slots + " slots, " + (largest.HasPackedVolumeLimit ? volume.ToString("0.##") + " L" : "unlimited volume");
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
        internal static bool WeldNameInUse(string name) { return NameInUse(name, WeldExportPath(WeldExportDirectory)); }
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
        internal sealed class WeldLegacyTransform
        {
            internal string Name;
            internal Transform Parent; // null: the source part wrapper
            internal Vector3 Position, Scale;
            internal Quaternion Rotation;
        }
        internal sealed class WeldEngineModuleGroup
        {
            internal WeldSource Source;
            internal ConfigNode Module;
        }
        sealed class WeldedResource
        {
            internal double Amount, Capacity, Cost;
            internal bool Flow = true;
            internal ConfigNode Template;
        }
        // Detect the actual module, not the part's title. No optional mod or DLC
        // assembly reference is required. Config checks also cover disabled or
        // unloaded modules; source/model paths cover static parts from these packs.
        internal static bool HideWeldCandidate(Part p, bool freezeSolar = false)
        {
            string reason = WeldExclusionReason(p, freezeSolar);
            return reason == "Conformal Decal" || (reason == "Solar panel" && !HasAnimatedWeldSolar(p));
        }
        internal static bool IsWeldCompoundModule(string name)
        {
            // CModuleLinkedMesh alone is sufficient (e.g. a patched External Fuel Duct).
            name = name == null ? null : name.Trim();
            return string.Equals(name, "CModuleStrut", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "CModuleLinkedMesh", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "CModuleFuelLine", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "CompoundPartModule", StringComparison.OrdinalIgnoreCase);
        }
        static bool IsWeldCompoundPartClass(Part p)
        {
            if (p == null) return false;
            for (Type type = p.GetType(); type != null; type = type.BaseType)
                if (string.Equals(type.Name, "CompoundPart", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static bool HasWeldCompoundController(Part p)
        {
            if (p == null || p.Modules == null) return false;
            foreach (PartModule module in p.Modules)
            {
                if (module == null) continue;
                if (IsWeldCompoundModule(module.moduleName)) return true;
                for (Type type = module.GetType(); type != null; type = type.BaseType)
                    if (IsWeldCompoundModule(type.Name)) return true;
            }
            return false;
        }
        internal static bool HasWeldCompound(Part p)
        {
            if (p == null) return false;
            // Stock struts and External Fuel Duct are CompoundPart objects. A
            // patched config can replace/remove their original controller names.
            if (IsWeldCompoundPartClass(p)) return true;
            if (p.partInfo != null && (IsWeldCompoundPartClass(p.partInfo.partPrefab) ||
                string.Equals(p.partInfo.name, "fuelLine", StringComparison.OrdinalIgnoreCase))) return true;
            if (HasWeldCompoundController(p)) return true;
            if (p.partInfo != null && HasWeldCompoundController(p.partInfo.partPrefab)) return true;
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && (string.Equals(cfg.GetValue("module"), "CompoundPart", StringComparison.OrdinalIgnoreCase) ||
                WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldCompoundModule)));
        }
        internal static void ValidateWeldCompoundConfig(ConfigNode cfg)
        {
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldCompoundModule)))
                throw new InvalidOperationException("Compound modules cannot be retained in welded parts; include their geometry for show only.");
        }
        internal static void ValidateWeldCompoundConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ValidateWeldCompoundConfig(root.name == "PART" ? root : root.GetNode("PART"));
        }
        static string WeldModuleExclusion(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name.StartsWith("ModuleConformal", StringComparison.OrdinalIgnoreCase))
                return "Conformal Decal";
            
            if (name.StartsWith("ModuleRobotic", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("ModuleRobotArmScanner", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("BaseServo", StringComparison.OrdinalIgnoreCase))
                return "Stock robotics part";
            if (name.StartsWith("ModuleIRServo", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("ModuleIRRobotic", StringComparison.OrdinalIgnoreCase))
                return "Infernal Robotics part";
            if (name.Equals("MuMechToggle", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("MuMechServo", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("IRServo", StringComparison.OrdinalIgnoreCase))
                return "Infernal Robotics part";
            if (name.StartsWith("Procedural", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("ModuleProcedural", StringComparison.OrdinalIgnoreCase) ||
                name.IndexOf("WingProcedural", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("ProceduralWing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.Equals("WingManipulator", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("StretchyTanks", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("StretchySRB", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("ModulePartSculptorDoor", StringComparison.OrdinalIgnoreCase))
                return "Procedural part";
            return null;
        }
        // ReStock can be installed without an assembly. Check both the standard
        // GameData folder and loaded plugin identities, case-insensitively.
        // The loaded mod set is fixed until KSP restarts.
        static bool? reStockInstalled, freeIVAInstalled;
        internal static bool ReStockInstalled
        {
            get
            {
                if (!reStockInstalled.HasValue) reStockInstalled = WeldModInstalled("ReStock");
                return reStockInstalled.Value;
            }
        }
        internal static bool FreeIVAInstalled
        {
            get
            {
                if (!freeIVAInstalled.HasValue) freeIVAInstalled = WeldModInstalled("FreeIVA");
                return freeIVAInstalled.Value;
            }
        }
        static bool WeldModInstalled(string modName)
        {
            foreach (var loaded in AssemblyLoader.loadedAssemblies)
            {
                if (loaded.assembly != null && string.Equals(loaded.assembly.GetName().Name, modName, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(loaded.url) && loaded.url.Split('/', '\\').Any(segment => string.Equals(segment, modName, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            string gameData = Path.Combine(KSPUtil.ApplicationRootPath, "GameData");
            try
            {
                return Directory.GetDirectories(gameData).Any(folder => string.Equals(Path.GetFileName(folder), modName, StringComparison.OrdinalIgnoreCase));
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        static bool IsReStockModelPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string normalized = path.Trim().Replace('\\', '/').TrimStart('/');
            if (normalized.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring("GameData/".Length);
            return normalized.StartsWith("ReStock/", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool UsesReStockWeldModel(Part part)
        {
            if (part == null) return false;
            ConfigNode config = part.partInfo == null ? null : part.partInfo.partConfig;
            // The loaded MODEL path is authoritative for ModuleManager model replacements.
            if (config != null && config.GetNodes("MODEL").Any(node => IsReStockModelPath(node.GetValue("model"))))
                return true;
            // KSP also names instantiated model roots after their asset paths.
            // Check only immediate model children, not arbitrary mesh/transform names.
            Transform model = part.transform.Find("model");
            if (model != null)
                for (int i = 0; i < model.childCount; ++i)
                    if (IsReStockModelPath(model.GetChild(i).name)) return true;
            return false;
        }
        static string WeldPathExclusion(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string normalized = "/" + path.Replace('\\', '/').Trim('/') + "/";
            if (normalized.IndexOf("/ConformalDecals/", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Conformal Decal";
            foreach (string folder in new[] { "MagicSmokeIndustries", "InfernalRobotics", "InfernalRoboticsNext", "InfernalRobotics-Next" })
                if (normalized.IndexOf("/" + folder + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Infernal Robotics part";
            if (normalized.IndexOf("/SquadExpansion/Serenity/Parts/Robotics/", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Stock robotics part";
            foreach (string folder in new[] { GeneratedPartsDirectory, "ProceduralParts", "ProceduralFairings", "B9_Aerospace_ProceduralWings", "ProceduralDynamics", "StretchyTanks", "StretchySRB", "StretchySRBs" })
                if (normalized.IndexOf("/" + folder + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Procedural part";
            return null;
        }
        static bool CanFreezeWeldSolar(ModuleDeployableSolarPanel panel)
        {
            return panel != null && panel.GetType() == typeof(ModuleDeployableSolarPanel) &&
                (!string.IsNullOrWhiteSpace(panel.animationName) || HasConfiguredSolarAnimation(panel));
        }
        static bool HasConfiguredSolarAnimation(ModuleDeployableSolarPanel panel)
        {
            Part p = panel.part;
            if (p == null || p.partInfo == null || p.partInfo.partConfig == null || p.Modules == null) return false;
            var live = p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>().ToArray();
            var configs = WeldConfigModules(p.partInfo.partConfig).Where(m => m.GetValue("name") == "ModuleDeployableSolarPanel").ToArray();
            int index = Array.IndexOf(live, panel);
            return live.Length == configs.Length && index >= 0 && !string.IsNullOrWhiteSpace(configs[index].GetValue("animationName"));
        }
        internal static bool HasAnimatedWeldSolar(Part p)
        {
            if (p == null) return false;
            // Discovery is deliberately broader than conversion eligibility. Show unsupported
            // controller types as disabled rows rather than silently hiding deployable panels.
            if (p.Modules != null && p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>()
                .Any(panel => !string.IsNullOrWhiteSpace(panel.animationName) || HasConfiguredSolarAnimation(panel))) return true;
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValue("name") == "ModuleDeployableSolarPanel" && !string.IsNullOrWhiteSpace(m.GetValue("animationName")));
        }
        static bool FrozenSolarConfig(Part p, ConfigNode module, bool freezeSolar)
        {
            return freezeSolar && module.GetValue("name") == "ModuleDeployableSolarPanel" && p != null && p.Modules != null &&
                p.Modules.Cast<PartModule>().OfType<ModuleDeployableSolarPanel>().Any(CanFreezeWeldSolar);
        }
        internal static string FrozenSolarError(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || p.Modules == null || HasWeldCompound(p) || !HasAnimatedWeldSolar(p)) return null;
            foreach (var panel in WeldInstanceLiveModules(p, ignores).OfType<ModuleDeployableSolarPanel>().Where(CanFreezeWeldSolar))
            {
                // Stock deployState is the authoritative deployment state, not a guessed mesh pose.
                if (!string.Equals(panel.deployState.ToString(), "EXTENDED", StringComparison.OrdinalIgnoreCase))
                    return "Fully extend solar panel before welding: " + p.partInfo.title;
            }
            return null;
        }
        internal static string WeldExclusionReason(Part p, bool freezeSolar = false)
        {
            if (p == null) return "Part is no longer available";
            var savedFuel = p.FindModuleImplementing<ModulePartSculptor>();
            if (savedFuel != null && !string.IsNullOrEmpty(savedFuel.sculptedFuelBlocks))
                return "Saved sculpted fuel configuration; export the individual part first";
            string blacklistReason = PartSculptorWhiteBlacklist.WeldingLockReason(p);
            if (blacklistReason != null) return blacklistReason;
            if (p.Modules != null)
                foreach (PartModule module in p.Modules)
                {
                    if (module == null) continue;
                    if (module is ModuleDeployableSolarPanel panel &&
                        (panel.GetType() != typeof(ModuleDeployableSolarPanel) || (panel.isTracking && !(freezeSolar && CanFreezeWeldSolar(panel))))) return "Solar panel";
                    string reason = WeldModuleExclusion(module.moduleName);
                    if (reason != null) return reason;
                    for (Type type = module.GetType(); type != null; type = type.BaseType)
                    {
                        if (type.FullName == "Expansions.Serenity.BaseServo") return "Stock robotics part";
                        string ns = type.Namespace ?? "";
                        if (ns.Equals("ConformalDecals", StringComparison.OrdinalIgnoreCase) ||
                            ns.StartsWith("ConformalDecals.", StringComparison.OrdinalIgnoreCase))
                            return "Conformal Decal";
                        if (ns.Equals("InfernalRobotics", StringComparison.OrdinalIgnoreCase) ||
                            ns.StartsWith("InfernalRobotics.", StringComparison.OrdinalIgnoreCase) ||
                            ns.Equals("InfernalRobotics_v3", StringComparison.OrdinalIgnoreCase) ||
                            ns.StartsWith("InfernalRobotics_v3.", StringComparison.OrdinalIgnoreCase))
                            return "Infernal Robotics part";
                        reason = WeldModuleExclusion(type.Name);
                        if (reason != null) return reason;
                    }
                }
            if (p.partInfo == null) return null;
            string pathReason = WeldPathExclusion(p.partInfo.partUrl) ?? WeldPathExclusion(p.partInfo.configFileFullName);
            if (pathReason != null) return pathReason;
            ConfigNode config = p.partInfo.partConfig;
            if (config == null) return null;
            foreach (ConfigNode module in config.GetNodes("MODULE"))
            {
                if (module.GetValues("name").Any(n => n == "ModuleDeployableSolarPanel") && !IsWeldNonTrackingSolar(module) && !FrozenSolarConfig(p, module, freezeSolar)) return "Solar panel";
                string reason = WeldModuleExclusion(module.GetValue("name"));
                if (reason != null) return reason;
            }
            foreach (ConfigNode model in config.GetNodes("MODEL"))
            {
                string reason = WeldPathExclusion(model.GetValue("model"));
                if (reason != null) return reason;
            }
            return null;
        }
        // Only reciprocal, live editor parent/child links count as connected.
        // includeExcluded is for displaying the physical vessel graph only.
        internal static HashSet<Part> ConnectedWeldParts(Part anchor, HashSet<Part> allowed, bool includeExcluded = false)
        {
            var reached = new HashSet<Part>();
            if (anchor == null || !allowed.Contains(anchor) ||
                (!includeExcluded && WeldExclusionReason(anchor) != null)) return reached;
            var queue = new Queue<Part>();
            reached.Add(anchor); queue.Enqueue(anchor);
            while (queue.Count != 0)
            {
                Part p = queue.Dequeue();
                if (p.parent != null && !reached.Contains(p.parent) && p.parent.children.Contains(p) && allowed.Contains(p.parent) &&
                    (includeExcluded || WeldExclusionReason(p.parent) == null) && reached.Add(p.parent)) queue.Enqueue(p.parent);
                foreach (Part child in p.children)
                    if (child != null && !reached.Contains(child) && child.parent == p && allowed.Contains(child) &&
                        (includeExcluded || WeldExclusionReason(child) == null) && reached.Add(child)) queue.Enqueue(child);
            }
            return reached;
        }
        [Flags]
        internal enum WeldFeatures
        {
            None = 0, ConfigModules = 1, RuntimeModules = 2, IVA = 4, Crew = 8, GlowStrip = 16
        }
        internal static WeldFeatures GetWeldFeatures(IEnumerable<Part> parts, HashSet<Part> warningParts = null,
            Dictionary<WeldFeatures, HashSet<Part>> warningGroups = null, bool removeFunctionality = false,
            bool useOriginalConfig = false, SortedSet<string> unmappedModules = null, bool keepIVAAndCrew = false, bool removeWheelModules = false, WeldInstanceIgnores ignores = null)
        {
            WeldFeatures result = WeldFeatures.None;
            var configs = new Dictionary<Part, ConfigNode>();
            var originals = new Dictionary<AvailablePart, ConfigNode>();
            foreach (Part p in parts)
            {
                if (p == null || p.partInfo == null || p.partInfo.partConfig == null || HasWeldSeparator(p) || HasWeldCompound(p)) continue;
                ConfigNode config = p.partInfo.partConfig;
                if (useOriginalConfig && !originals.TryGetValue(p.partInfo, out config))
                {
                    try { config = LoadOriginalConfig(p, new ExportPlan()); }
                    catch (Exception) { config = null; } // Export separately rejects missing originals.
                    originals.Add(p.partInfo, config);
                }
                if (config != null) configs[p] = config;
            }
            int ivaCount = configs.Values.Sum(config => config.GetNodes("INTERNAL").Length);
            foreach (var entry in configs)
            {
                Part p = entry.Key;
                ConfigNode config = entry.Value;
                WeldFeatures partFeatures = WeldFeatures.None;
                if (p.CrewCapacity > 0) partFeatures |= WeldFeatures.Crew;
                if (HasWeldGlowStrip(p)) partFeatures |= WeldFeatures.GlowStrip;
                if (((removeFunctionality && !keepIVAAndCrew) || ivaCount > 1) && config.GetNodes("INTERNAL").Length > 0)
                    partFeatures |= WeldFeatures.IVA;
                foreach (ConfigNode m in ActiveWeldModules(p, config, ignores))
                    if (!IsIgnoredWeldModule(m) && !IsBakedWeldModule(p, m)) partFeatures |= WeldFeatures.ConfigModules;
                // Match against the chosen source. Intentional jettison omissions have their own warning.
                var retained = RetainedWeldModules(p, false, config, ignoredInstances: ignores);
                foreach (PartModule m in WeldInstanceLiveModules(p, ignores))
                    if (m != null && !(removeWheelModules && IsWeldWheelModule(m)) && !Baked.Contains(m.moduleName) && !IsWeldWarningMetadata(m.moduleName) && !retained.Contains(m) && !IsWeldGlowStrip(m.moduleName) && !IsWeldCompoundModule(m.moduleName) && m.moduleName != "ModuleJettison")
                    {
                        partFeatures |= WeldFeatures.RuntimeModules;
                        if (unmappedModules != null)
                        {
                            // Retain the source identity in the warning and live validation set.
                            // Identical module/part-type pairs are grouped by the sorted set.
                            string title = string.IsNullOrEmpty(p.partInfo.title) ? p.name : p.partInfo.title;
                            unmappedModules.Add(m.moduleName + " — " + title + " (" + p.partInfo.name + ")");
                        }
                    }
                if (partFeatures != WeldFeatures.None && warningParts != null) warningParts.Add(p);
                if (warningGroups != null)
                    foreach (WeldFeatures feature in Enum.GetValues(typeof(WeldFeatures)))
                    {
                        if (feature == WeldFeatures.None || (partFeatures & feature) == 0) continue;
                        HashSet<Part> group;
                        if (!warningGroups.TryGetValue(feature, out group))
                            warningGroups.Add(feature, group = new HashSet<Part>());
                        group.Add(p);
                    }
                result |= partFeatures;
            }
            return result;
        }
        // The warning follows the export policy, not the single-part export allowlist.
        // Unknown config modules are still passed through experimentally; do not claim
        // that their definitions were removed. Never report merged inventories as lost.
        static bool IsWeldWarningMetadata(string type)
        {
            return string.IsNullOrEmpty(type) || type == "ModulePartSculptor" ||
                type == "ExcludePartSculptor" || type == "Welded" || IsWeldPartInfo(type) || PartSculptorWhiteBlacklist.IgnoreModule(type);
        }
        static bool HasExplicitWeldSupport(string type)
        {
            return Passive.Contains(type) || IsGeneralWeldMerge(type) || IsWeldControlSurfaceName(type) ||
                type == "ModuleEngines" || type == "ModuleEnginesFX" || type == "ModuleGimbal" ||
                type == "ModuleRCS" || type == "ModuleRCSFX" || IsRcsAnimationDriver(type) ||
                type == "ModuleB9PartSwitch" || type == "ModuleDeployableSolarPanel" ||
                type == "ModuleAnimateGeneric" || type == "ModuleLight" || type == "ModuleCargoBay" ||
                type == "ModuleInventoryPart" || type == "KerbalSeat";
        }
        internal static string GetWeldModuleWarnings(IEnumerable<Part> parts, bool useOriginalConfig, bool removeFunctionality, HashSet<Part> warningParts = null,
            SortedDictionary<string, List<Part>> warningGroups = null, List<string> experimentalWarnings = null,
            SortedDictionary<string, List<Part>> experimentalGroups = null, bool removeWheelModules = false, WeldInstanceIgnores ignores = null)
        {
            var selected = parts.ToArray();
            if (useOriginalConfig)
            {
                if (ReStockInstalled || selected.Any(UsesReStockWeldModel)) useOriginalConfig = false;
            }
            var warnings = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var experimental = new SortedDictionary<string, int>(StringComparer.Ordinal);
            // Read each distinct original PART once per refresh, never per IMGUI draw.
            var originals = new Dictionary<AvailablePart, ConfigNode>();
            foreach (Part part in selected)
            {
                // Compound sources are always visual-only when included. Their
                // controllers are deliberately stripped, not unsupported functionality.
                // The separate Weld Settings choice still explains the loss of function.
                if (part == null || part.partInfo == null || part.partInfo.partConfig == null || HasWeldCompound(part)) continue;
                ConfigNode loaded = part.partInfo.partConfig;
                ConfigNode source = loaded;
                string title = part.partInfo.title ?? part.name;
                if (useOriginalConfig)
                {
                    if (!originals.TryGetValue(part.partInfo, out source))
                    {
                        try { source = LoadOriginalConfig(part, new ExportPlan()); }
                        catch (Exception) { source = null; } // Export independently rejects missing originals.
                        originals.Add(part.partInfo, source);
                    }
                    if (source == null) continue;
                }
                bool separator = HasWeldSeparator(part);
                var configured = ActiveWeldModules(part, source, ignores).ToArray();
                var retained = RetainedWeldModules(part, removeFunctionality, source, ignoredInstances: ignores);
                var reasons = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                var experimentalReasons = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                var omitted = new HashSet<string>(StringComparer.Ordinal);
                bool inventory = !removeFunctionality && !separator && WeldInventories(new[] { part }).Any();
                foreach (ConfigNode module in configured)
                {
                    string type = module.GetValue("name");
                    if (IsIgnoredWeldModule(module) || IsWeldWarningMetadata(type) || (type == "ModuleInventoryPart" && inventory)) continue;
                    // Jettison is intentionally disabled, not an unsupported-module error.
                    if (IsWeldJettison(module))
                    {
                        omitted.Add(type);
                        AddWeldWarningReason(experimentalReasons, "Jettison disabled: functionality will not be part of the welded part", type);
                        continue;
                    }
                    if (!removeFunctionality && removeWheelModules && IsWeldWheelDefinition(part, module))
                    {
                        omitted.Add(type);
                        AddWeldWarningReason(experimentalReasons, "Wheel modules removed: wheels and landing legs will be static", type);
                        continue;
                    }
                    string reason = null;
                    if (removeFunctionality) reason = "Static snapshot: functionality will not be part of the welded part";
                    else if (separator) { omitted.Add(type); continue; } // Already covered by the separator choice notice.
                    else if (IsWeldCompoundModule(type) || HasWeldCompound(part)) reason = "Visual-only part: functionality will not be part of the welded part";
                    else if (IsWeldVisualSwitcher(module))
                    {
                        omitted.Add(type);
                        AddWeldWarningReason(experimentalReasons, "Current appearance baked: switching functionality will not be part of the welded part", type);
                        continue;
                    }
                    else if (IsBakedWeldModule(part, module) || IsExcludedExportModule(module)) reason = "Unsupported or baked module: functionality will not be part of the welded part";
                    if (reason != null)
                    {
                        omitted.Add(type);
                        AddWeldWarningReason(reasons, reason, type);
                    }
                    else if (ModulePartSculptor.IsWheelModuleName(type))
                        continue; // Dedicated blocking wheel error.
                    else if (!HasExplicitWeldSupport(type))
                        AddWeldWarningReason(experimentalReasons, "No explicit welding support: definition is retained experimentally, but functionality is not guaranteed", type);
                }
                foreach (PartModule module in WeldInstanceLiveModules(part, ignores))
                {
                    if (module == null) continue;
                    string type = module.moduleName;
                    if (IsWeldWarningMetadata(type) || (type == "ModuleInventoryPart" && inventory) || omitted.Contains(type)) continue;
                    if (type == "ModuleJettison")
                    {
                        AddWeldWarningReason(experimentalReasons, "Jettison disabled: functionality will not be part of the welded part", type);
                        continue;
                    }
                    // Included separators deliberately omit their functional controllers.
                    // The dedicated separator choice notice already explains this.
                    if (separator && !removeFunctionality) continue;
                    if (!removeFunctionality && removeWheelModules && IsWeldWheelModule(module))
                    {
                        AddWeldWarningReason(experimentalReasons, "Wheel modules removed: wheels and landing legs will be static", type);
                        continue;
                    }
                    if (removeFunctionality || !retained.Contains(module))
                    {
                        if (removeFunctionality)
                            AddWeldWarningReason(reasons, "Static snapshot: functionality will not be part of the welded part", type);
                        else if (IsWeldCompoundModule(type) || HasWeldCompound(part))
                            AddWeldWarningReason(reasons, "Visual-only part: functionality will not be part of the welded part", type);
                        else
                            AddWeldWarningReason(experimentalReasons, "Unmapped live module: functionality will not be part of the welded part", type);
                    }
                }
                string heading = title + " (" + part.partInfo.name + ")";
                if (reasons.Count != 0)
                {
                    if (warningParts != null) warningParts.Add(part);
                    AddWeldWarningGroup(heading, reasons, part, warnings, warningGroups);
                }
                if (experimentalReasons.Count != 0)
                    AddWeldWarningGroup(heading, experimentalReasons, part, experimental, experimentalGroups);
            }
            string experimentalText = FormatWeldWarningGroups(experimental);
            if (experimentalWarnings != null && !string.IsNullOrEmpty(experimentalText))
                experimentalWarnings.Add(experimentalText);
            return FormatWeldWarningGroups(warnings);
        }
        // Group identical part types and reasons independently for each severity.
        static void AddWeldWarningGroup(string heading, SortedDictionary<string, SortedSet<string>> reasons,
            Part part, SortedDictionary<string, int> warnings, SortedDictionary<string, List<Part>> warningGroups)
        {
            string group = heading + "\n" + string.Join("\n", reasons.Select(pair =>
                "  * " + pair.Key + ": " + string.Join(", ", pair.Value.ToArray())).ToArray());
            int count;
            warnings.TryGetValue(group, out count);
            warnings[group] = count + 1;
            if (warningGroups != null)
            {
                List<Part> groupParts;
                if (!warningGroups.TryGetValue(group, out groupParts))
                    warningGroups.Add(group, groupParts = new List<Part>());
                groupParts.Add(part);
            }
        }
        static string FormatWeldWarningGroups(SortedDictionary<string, int> warnings)
        {
            return string.Join("\n", warnings.Select(pair =>
            {
                int newline = pair.Key.IndexOf('\n');
                return "* " + pair.Key.Substring(0, newline) + (pair.Value > 1 ? " (" + pair.Value + " parts)" : "") + pair.Key.Substring(newline);
            }).ToArray());
        }
        static void AddWeldWarningReason(SortedDictionary<string, SortedSet<string>> reasons, string reason, string type)
        {
            SortedSet<string> modules;
            if (!reasons.TryGetValue(reason, out modules)) reasons.Add(reason, modules = new SortedSet<string>(StringComparer.Ordinal));
            modules.Add(type);
        }

        internal static string WeldRemoveLabel(WeldFeatures features)
        {
            var items = new List<string>();
            if ((features & (WeldFeatures.ConfigModules | WeldFeatures.RuntimeModules)) != 0) items.Add("functional modules");
            if ((features & WeldFeatures.IVA) != 0) items.Add("IVA");
            if ((features & WeldFeatures.Crew) != 0) items.Add("crew capacity");
            return items.Count == 0 ? "Static snapshot (geometry and resources only)" :
                "Remove " + string.Join(", ", items.ToArray()) + " (static snapshot)";
        }
        internal const string WeldOriginalMeshWarning = "Meshes are using the loaded meshes.  If a mod replaces the meshes, then you may run into problems using the new mesh with the old config";
        internal const string WeldCompoundChoiceWarning = "There are compound parts (struts and/or fuel lines, including External Fuel Duct) included in the weld. Do you want to include them for show, or remove them from the weld?";
        internal const string WeldSeparatorChoiceWarning = "Engine plates, decouplers and/or separators are included without functionality. Uncheck their inclusion in Weld Settings to remove them and any disconnected downstream parts from the weld.";

        internal static string WeldWarning(WeldFeatures features, bool removeFunctionality, IEnumerable<string> unmappedModules, bool keepIVAAndCrew = false)
        {
            if (features == WeldFeatures.None) return null;
            var messages = new List<string>();
            if ((features & WeldFeatures.ConfigModules) != 0)
                messages.Add(removeFunctionality ? "Functional module definitions will be removed." :
                    "Functional module definitions are retained (duplicate engine-part modules and selected stock modules are consolidated and ModuleJettison is commented out), but may not work. EFFECTS config definitions are copied; ModuleAnimateGeneric transform clips, ModuleLight clips and linked cargo bays are experimental. Other animation clips and embedded effects are not exported; named transforms, node IDs, module dependencies and mass/cost modifiers may need manual fixes.");
            if ((features & WeldFeatures.RuntimeModules) != 0)
                messages.Add("Unmapped runtime modules are omitted:\n  " + string.Join("\n  ", unmappedModules.ToArray()));
            if ((features & WeldFeatures.GlowStrip) != 0)
                messages.Add(WeldGlowStripWarning);
            if ((features & WeldFeatures.IVA) != 0)
                messages.Add(removeFunctionality && !keepIVAAndCrew ? "IVA will be removed." :
                    "One IVA reference is retained (reference part preferred); any additional IVAs are omitted. IVA placement may need manual fixes.");
            if ((features & WeldFeatures.Crew) != 0)
                messages.Add(removeFunctionality && !keepIVAAndCrew ? "Crew capacity will be removed." :
                    "Crew capacity is summed; seat counts may need manual fixes.");
            return string.Join("\n", messages.Select(message => "* " + message).ToArray());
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
        static bool IsWeldB9(ConfigNode module)
        { return module.GetValue("name") == "ModuleB9PartSwitch"; }
        static IEnumerable<ConfigNode> WeldB9Subtypes(ConfigNode module)
        {
            return module.nodes.Cast<ConfigNode>().Where(n => n.name == "SUBTYPE" ||
                n.name.StartsWith("SUBTYPE:", StringComparison.Ordinal));
        }
        static object WeldB9Member(object target, string name)
        {
            if (target == null) return null;
            var member = ExponentBinding.FindMember(target.GetType(), name);
            return member == null ? null : ExponentBinding.Read(member, target);
        }
        static PartModule FindWeldB9Live(Part part, ConfigNode config, bool strict = false)
        {
            if (part.Modules == null) return null;
            string id = config.GetValue("moduleID") ?? "";
            PartModule found = null;
            foreach (PartModule live in part.Modules)
            {
                if (live == null || live.moduleName != "ModuleB9PartSwitch") continue;
                string liveId;
                try { liveId = Convert.ToString(WeldB9Member(live, "moduleID"), CultureInfo.InvariantCulture); }
                catch (Exception) { if (strict) throw; continue; }
                if ((liveId ?? "") != id) continue;
                if (found != null)
                {
                    if (strict) throw new InvalidOperationException("Ambiguous B9 moduleID '" + id + "' on " + part.partInfo.title);
                    return null;
                }
                found = live;
            }
            return found;
        }
        static double WeldB9Number(ConfigNode node, string field, double fallback = 0)
        {
            string[] values = node.GetValues(field);
            if (values.Length == 0) return fallback;
            double value;
            if (values.Length != 1 || !double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > float.MaxValue)
                throw new InvalidOperationException("Cannot merge B9PartSwitch: invalid " + field + " in " + (node.GetValue("name") ?? node.name));
            return value;
        }
        static readonly string[] WeldB9AdditiveFields = { "volumeAdded", "addedMass", "addedCost" };
        static readonly string[] WeldB9PartFields = { "maxTemp", "skinMaxTemp", "attachNode", "crashTolerance", "CoMOffset", "CoPOffset", "CoLOffset", "CenterOfBuoyancy", "CenterOfDisplacement", "stackSymmetry" };
        // Compare everything except additive values and the module identifier. Subtype order
        // is significant (B9 uses it to break equal defaultSubtypePriority values).
        static string WeldB9Signature(ConfigNode module)
        {
            var shape = new ConfigNode(module.name);
            foreach (ConfigNode.Value v in module.values)
                if (v.name != "baseVolume" && v.name != "moduleID") shape.AddValue(v.name, v.value);
            foreach (ConfigNode node in module.nodes)
            {
                if (!WeldB9Subtypes(module).Contains(node)) { shape.AddNode(Copy(node)); continue; }
                var subtype = shape.AddNode(node.name);
                foreach (ConfigNode.Value v in node.values)
                    if (!WeldB9AdditiveFields.Contains(v.name)) subtype.AddValue(v.name, v.value);
                foreach (ConfigNode child in node.nodes) subtype.AddNode(Copy(child));
            }
            return WeldSignature(shape);
        }
        static bool WeldB9Linked(WeldSource source, ConfigNode module)
        {
            string id = module.GetValue("moduleID");
            return !string.IsNullOrEmpty(module.GetValue("parentID")) ||
                WeldB9Subtypes(module).Any(s => s.HasValue("volumeAddedToParent")) ||
                (!string.IsNullOrEmpty(id) && WeldConfigModules(source.Config).Any(m => IsWeldB9(m) && m.GetValue("parentID") == id));
        }
        static double WeldB9Volume(WeldEngineModuleGroup item)
        {
            PartModule live = FindWeldB9Live(item.Source.Part, item.Module, true);
            object value = WeldB9Member(live, "baseVolume");
            double volume = value != null ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : WeldB9Number(item.Module, "baseVolume");
            if (double.IsNaN(volume) || double.IsInfinity(volume) || volume < 0 || volume > float.MaxValue)
                throw new InvalidOperationException("Invalid B9PartSwitch baseVolume on " + item.Source.Part.partInfo.title);
            return volume;
        }
        static double WeldB9Sum(IEnumerable<double> values)
        {
            double total = values.Sum();
            if (double.IsNaN(total) || double.IsInfinity(total) || Math.Abs(total) > float.MaxValue)
                throw new InvalidOperationException("Combined B9PartSwitch value exceeds the supported range.");
            return total;
        }
        static string WeldB9CurrentSubtype(WeldEngineModuleGroup item)
        {
            PartModule live = FindWeldB9Live(item.Source.Part, item.Module, true);
            object current = WeldB9Member(live, "CurrentSubtype");
            return Convert.ToString(WeldB9Member(current, "Name") ?? WeldB9Member(current, "subtypeName") ??
                WeldB9Member(live, "currentSubtype"), CultureInfo.InvariantCulture);
        }
        static ConfigNode MergeWeldB9Definition(List<WeldEngineModuleGroup> group)
        {
            ConfigNode result = Copy(group[0].Module);
            result.SetValue("baseVolume", Number(WeldB9Sum(group.Select(WeldB9Volume))), true);
            var current = group.Select(WeldB9CurrentSubtype).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToArray();
            if (current.Length > 1)
                throw new InvalidOperationException("Cannot merge B9PartSwitch tanks with different active subtypes. Select the same subtype before welding.");
            ConfigNode[] subtypes = WeldB9Subtypes(result).ToArray();
            var originals = group.Select(g => WeldB9Subtypes(g.Module).ToArray()).ToArray();
            for (int i = 0; i < subtypes.Length; ++i)
                foreach (string field in WeldB9AdditiveFields)
                    if (originals.Any(s => s[i].HasValue(field)))
                        subtypes[i].SetValue(field, Number(WeldB9Sum(originals.Select(s => WeldB9Number(s[i], field)))), true);
            // Use the common live subtype as the new part's initial selection, without
            // removing upgrades or changing the resource definitions of any subtype.
            if (current.Length == 1)
            {
                ConfigNode[] selected = subtypes.Where(s => s.GetValue("name") == current[0]).ToArray();
                if (selected.Length != 1)
                    throw new InvalidOperationException("Selected B9 subtype is absent or ambiguous in the chosen config source. Try After ModuleManager patches.");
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
        static HashSet<string> WeldB9Resources(ConfigNode module, ConfigNode[] tankTypes)
        {
            var resources = new HashSet<string>(StringComparer.Ordinal);
            foreach (ConfigNode subtype in WeldB9Subtypes(module))
            {
                string tank = subtype.GetValue("tankType") ?? "Structural";
                ConfigNode[] defs = tankTypes.Where(n => n.GetValue("name") == tank).ToArray();
                if (defs.Length != 1 && !(defs.Length == 0 && tank == "Structural"))
                    throw new InvalidOperationException("Cannot verify independent B9PartSwitch modules: unknown or ambiguous tank type " + tank + ". Use After ModuleManager patches or static welding.");
                IEnumerable<ConfigNode> nodes = subtype.nodes.Cast<ConfigNode>();
                if (defs.Length == 1) nodes = nodes.Concat(defs[0].nodes.Cast<ConfigNode>());
                foreach (ConfigNode resource in nodes.Where(n => n.name == "RESOURCE" || n.name.StartsWith("RESOURCE:", StringComparison.Ordinal)))
                {
                    string name = resource.GetValue("name");
                    if (!string.IsNullOrEmpty(name)) resources.Add(name);
                }
            }
            return resources;
        }
        static void PlanWeldB9Modules(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var groups = new List<List<WeldEngineModuleGroup>>();
            var compatible = new Dictionary<string, List<WeldEngineModuleGroup>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(IsWeldB9))
                {
                    if (!RetainWeldConfigModule(source, module)) continue;
                    string parent = module.GetValue("parentID");
                    if (!string.IsNullOrEmpty(parent) && WeldConfigModules(source.Config).Count(m =>
                        IsWeldB9(m) && m.GetValue("moduleID") == parent && RetainWeldConfigModule(source, m)) != 1)
                        throw new InvalidOperationException("Cannot weld B9PartSwitch: missing or ambiguous retained parent " + parent);
                    List<WeldEngineModuleGroup> group;
                    // Linked switches and global part-property modifiers cannot be safely
                    // consolidated merely by adding volume. Keep them independent.
                    bool independent = WeldB9Linked(source, module) || WeldB9Subtypes(module).Any(s => WeldB9PartFields.Any(f => s.HasValue(f)));
                    string key = WeldB9Signature(module);
                    if (independent || !compatible.TryGetValue(key, out group))
                    {
                        group = new List<WeldEngineModuleGroup>();
                        groups.Add(group);
                        if (!independent) compatible.Add(key, group);
                    }
                    group.Add(new WeldEngineModuleGroup { Source = source, Module = module });
                }
            var definitions = new List<ConfigNode>();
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
                        duplicate.Source.MergedB9Modules.Add(duplicate.Module);
                    }
                }
                first.Source.MergedDefinitions.Add(first.Module, definition);
                definitions.Add(definition);
            }
            if (definitions.Count < 2)
            {
                if (definitions.Any(d => !string.IsNullOrEmpty(d.GetValue("parentID"))))
                    throw new InvalidOperationException("Missing parent B9PartSwitch module in weld.");
                return;
            }
            var tankTypes = GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE");
            var managed = new HashSet<string>(StringComparer.Ordinal);
            var globalFields = new HashSet<string>(StringComparer.Ordinal);
            foreach (ConfigNode definition in definitions)
            {
                foreach (string resource in WeldB9Resources(definition, tankTypes))
                    if (!managed.Add(resource))
                        throw new InvalidOperationException("Cannot merge incompatible B9PartSwitch definitions that manage " + resource + ". Use matching tank setups or static welding.");
                foreach (string field in WeldB9PartFields.Where(f => WeldB9Subtypes(definition).Any(s => s.HasValue(f))))
                    if (!globalFields.Add(field))
                        throw new InvalidOperationException("Multiple B9PartSwitch modules manage " + field + ". Use static welding.");
            }
            // Reserve all explicit IDs; rename collisions only where no parent/child
            // references can be broken. Distinct resource sets may remain independent.
            var reserved = new HashSet<string>(definitions.Select(d => d.GetValue("moduleID") ?? ""), StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            var parents = new HashSet<string>(definitions.Select(d => d.GetValue("parentID")).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            int ordinal = 0;
            foreach (ConfigNode definition in definitions)
            {
                string id = definition.GetValue("moduleID") ?? "";
                if (!string.IsNullOrEmpty(id) && used.Add(id)) continue;
                if (parents.Contains(id)) throw new InvalidOperationException("Ambiguous linked B9PartSwitch moduleID: " + id);
                string unique;
                do { unique = "weldedB9_" + (++ordinal).ToString(CultureInfo.InvariantCulture); } while (!reserved.Add(unique));
                used.Add(unique);
                definition.SetValue("moduleID", unique, true);
            }
            foreach (string parent in parents)
                if (!used.Contains(parent)) throw new InvalidOperationException("Missing parent B9PartSwitch module: " + parent);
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
        // Attribute errors by actual module type, not by matching a part title.
        internal static void CollectWeldModuleErrors(IEnumerable<Part> parts,
            bool removeFunctionality, bool removeWheelModules, bool freezeSolar, string engineError,
            Dictionary<string, string> errors, WeldInstanceIgnores ignores)
        {
            var selected = parts.ToArray();
            // Omission warnings (including static snapshots) are informational.
            // Keep failing modules selectable so the user can exclude them.
            string controlError = WeldControlSurfaceSelectionError(selected, ignores);
            foreach (Part part in selected)
            {
                if (part == null || HasWeldCompound(part)) continue;
                var cfg = part.partInfo == null ? null : part.partInfo.partConfig;
                var definitions = cfg == null ? new ConfigNode[0] : ActiveWeldModules(part, cfg, ignores).ToArray();
                var live = WeldInstanceLiveModules(part, ignores).ToArray();
                if (controlError != null && CountWeldControlSurfaces(part, ignores) != 0)
                {
                    errors["ModuleControlSurface"] = controlError;
                    errors["ModuleWeldedControlSurface"] = controlError;
                    foreach (var m in live.Where(m => m is ModuleControlSurface)) errors[m.moduleName] = controlError;
                }
                if (engineError != null && (live.Any(m => m is ModuleEngines) || definitions.Any(IsWeldEngine)))
                {
                    foreach (var m in live.Where(m => m is ModuleEngines || m.moduleName == "ModuleGimbal")) errors[m.moduleName] = engineError;
                    foreach (var m in definitions.Where(m => IsWeldEngine(m) || m.GetValue("name") == "ModuleGimbal")) errors[m.GetValue("name")] = engineError;
                }
                if (!removeFunctionality && HasWeldParachute(part, ignores))
                {
                    foreach (var m in live.Where(m => m is ModuleParachute || IsWeldParachuteModule(m.moduleName))) errors[m.moduleName] = WeldParachuteError;
                    foreach (var m in definitions.Where(m => IsWeldParachuteModule(m.GetValue("name")))) errors[m.GetValue("name")] = WeldParachuteError;
                }
                if (!removeFunctionality && !removeWheelModules && HasWeldWheel(part, ignores))
                {
                    foreach (var m in live.Where(IsWeldWheelModule)) errors[m.moduleName] = WeldWheelError;
                    foreach (var m in definitions.Where(m => IsWeldWheelDefinition(part, m))) errors[m.GetValue("name")] = WeldWheelError;
                }
                if (!removeFunctionality && HasWeldDeployable(part, freezeSolar, ignores))
                {
                    foreach (var m in definitions.Where(m => IsUnsupportedWeldDeployable(m) && !FrozenSolarConfig(part, m, freezeSolar))) errors[m.GetValue("name")] = WeldDeployableError;
                    foreach (var m in live.Where(m => m is ModuleDeployablePart || IsWeldDeployableModule(m.moduleName)))
                    {
                        var solar = m as ModuleDeployableSolarPanel;
                        if (solar == null || solar.GetType() != typeof(ModuleDeployableSolarPanel) ||
                            (solar.isTracking && !(freezeSolar && CanFreezeWeldSolar(solar)))) errors[m.moduleName] = WeldDeployableError;
                    }
                }
                string solarError = freezeSolar ? FrozenSolarError(part, ignores) : null;
                if (solarError != null) errors["ModuleDeployableSolarPanel"] = solarError;
            }
        }
        // The key is local to a source part and to the chosen config basis. Repeated
        // module names remain separately addressable, even on two identical parts.
        internal sealed class WeldInstanceIgnores
        {
            readonly Dictionary<Part, HashSet<string>> byPart = new Dictionary<Part, HashSet<string>>();
            internal static string Key(string name, int occurrence) { return name + "\u001f" + occurrence.ToString(CultureInfo.InvariantCulture); }
            internal static string Name(string key) { return key.Substring(0, key.LastIndexOf('\u001f')); }
            // Read-only view of the current selections. Keep group choices separate
            // so clearing a group restores its previous per-instance settings.
            internal HashSet<string> Types { get; private set; }
            internal static WeldInstanceIgnores Combine(WeldInstanceIgnores instances, HashSet<string> types)
            {
                if (types == null) return instances;
                var view = instances == null ? new WeldInstanceIgnores() : (WeldInstanceIgnores)instances.MemberwiseClone();
                view.Types = types;
                return view;
            }
            internal bool Any { get { return byPart.Count != 0 || (Types != null && Types.Count != 0); } }
            internal bool Omits(Part part, string key)
            { return IsUserIgnoredWeldModule(Name(key), Types) || ForPart(part).Contains(key); }
            internal void Clear() { byPart.Clear(); }
            internal IEnumerable<string> ForPart(Part part)
            {
                HashSet<string> keys;
                return byPart.TryGetValue(part, out keys) ? keys : Enumerable.Empty<string>();
            }
            internal bool Contains(Part part, string name, int occurrence) { return ForPart(part).Contains(Key(name, occurrence)); }
            internal void Set(Part part, string name, int occurrence, bool value)
            {
                HashSet<string> keys;
                if (!byPart.TryGetValue(part, out keys))
                {
                    if (!value) return;
                    byPart.Add(part, keys = new HashSet<string>(StringComparer.Ordinal));
                }
                if (value) keys.Add(Key(name, occurrence));
                else { keys.Remove(Key(name, occurrence)); if (keys.Count == 0) byPart.Remove(part); }
            }
        }
        internal sealed class WeldModuleInstanceRow
        {
            internal string Name, State, Detail;
            internal int Ordinal;
            internal bool Configured;
        }
        internal sealed class WeldModulePartAudit
        {
            internal Part Part;
            internal string Label;
            internal bool Effective;
            internal readonly List<WeldModuleInstanceRow> Modules = new List<WeldModuleInstanceRow>();
            internal readonly Dictionary<string, string> Errors = new Dictionary<string, string>(StringComparer.Ordinal);
        }
        internal sealed class WeldModuleAuditRow
        {
            internal string Name;
            internal int Source, Additional, Excluded, Final, Conditional;
        }
        internal sealed class WeldModuleAudit
        {
            internal readonly List<WeldModulePartAudit> Parts = new List<WeldModulePartAudit>();
            internal readonly List<WeldModuleAuditRow> Rows = new List<WeldModuleAuditRow>();
            internal readonly List<string> Notes = new List<string>();
            internal bool HasFinal;
        }
        static Dictionary<string, int> WeldModuleCounts(IEnumerable<string> names)
        {
            return names.Select(n => string.IsNullOrEmpty(n) ? "(unnamed)" : n)
                .GroupBy(n => n, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }
        static Dictionary<string, int> WeldModuleCounts(ConfigNode cfg)
        {
            return WeldModuleCounts(cfg == null ? Enumerable.Empty<string>() : WeldConfigModules(cfg).Select(m => m.GetValue("name")));
        }
        static int WeldModuleCount(Dictionary<string, int> counts, string name)
        {
            int count;
            return counts.TryGetValue(name, out count) ? count : 0;
        }
        internal static WeldModuleAudit GetWeldModuleAudit(IEnumerable<Part> selected, HashSet<Part> effective, bool useOriginalConfig, string finalText, Dictionary<Part, Dictionary<string, string>> instanceStates = null)
        {
            var report = new WeldModuleAudit();
            var rows = new SortedDictionary<string, WeldModuleAuditRow>(StringComparer.Ordinal);
            Func<string, WeldModuleAuditRow> getRow = name =>
            {
                name = string.IsNullOrEmpty(name) ? "(unnamed)" : name;
                WeldModuleAuditRow row;
                if (!rows.TryGetValue(name, out row)) rows.Add(name, row = new WeldModuleAuditRow { Name = name });
                return row;
            };
            var originals = new Dictionary<AvailablePart, ConfigNode>();
            if (ReStockInstalled || effective.Any(UsesReStockWeldModel)) useOriginalConfig = false;
            foreach (Part part in selected)
            {
                if (part == null) continue;
                ConfigNode loaded = part.partInfo == null ? null : part.partInfo.partConfig;
                ConfigNode basis = loaded;
                if (useOriginalConfig && part.partInfo != null)
                {
                    if (!originals.TryGetValue(part.partInfo, out basis))
                    {
                        try { basis = LoadOriginalConfig(part, new ExportPlan()); }
                        catch (Exception ex)
                        {
                            basis = null;
                            report.Notes.Add("Original config unavailable for " + part.partInfo.title + ": " + ex.Message + ". Loaded/live modules are still listed as additional.");
                        }
                        originals.Add(part.partInfo, basis);
                    }
                }
                var partRow = new WeldModulePartAudit { Part = part, Effective = effective.Contains(part),
                    Label = "Part #" + (report.Parts.Count + 1) + " — " + (part.partInfo == null ? part.name : part.partInfo.title + " (" + part.partInfo.name + ")") };
                report.Parts.Add(partRow);
                Dictionary<string, string> states = null;
                if (instanceStates != null) instanceStates.TryGetValue(part, out states);
                var basisSlots = basis == null ? new Dictionary<string, ConfigNode>() :
                    WeldInstanceSlots(WeldConfigModules(basis), m => m.GetValue("name")).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                var configured = WeldModuleCounts(basis);
                var patched = WeldModuleCounts(loaded);
                var live = WeldModuleCounts(part.Modules.Cast<PartModule>().Where(m => m != null).Select(m => m.moduleName));
                // The same module commonly occurs in all three representations.
                // Count maximum multiplicity per part rather than summing duplicates.
                foreach (string name in configured.Keys.Union(patched.Keys).Union(live.Keys).OrderBy(n => n, StringComparer.Ordinal))
                {
                    int chosen = WeldModuleCount(configured, name);
                    int total = Math.Max(chosen, Math.Max(WeldModuleCount(patched, name), WeldModuleCount(live, name)));
                    for (int i = 0; i < total; ++i)
                    {
                        string state;
                        if (states == null || !states.TryGetValue(WeldInstanceIgnores.Key(name, i), out state))
                            state = "Not included in generated weld";
                        ConfigNode definition;
                        string detail = null;
                        if (basisSlots.TryGetValue(WeldInstanceIgnores.Key(name, i), out definition))
                            detail = string.Join("; ", new[] { "moduleID", "engineID", "animationName", "experimentID", "transformName", "seatPivotName" }
                                .Where(field => !string.IsNullOrEmpty(definition.GetValue(field))).Select(field => field + ": " + definition.GetValue(field)).ToArray());
                        partRow.Modules.Add(new WeldModuleInstanceRow { Name = name, Ordinal = i, Configured = i < chosen, State = state, Detail = detail });
                    }
                    var row = getRow(name);
                    if (effective.Contains(part))
                    {
                        row.Source += chosen;
                        row.Additional += total - chosen;
                    }
                    else row.Excluded += total;
                }
            }
            if (finalText != null)
            {
                try
                {
                    ConfigNode root = ConfigNode.Parse(finalText);
                    ConfigNode cfg = root == null ? null : root.name == "PART" ? root : root.GetNode("PART");
                    if (cfg == null) throw new InvalidOperationException("Missing final PART config.");
                    foreach (ConfigNode module in WeldConfigModules(cfg))
                    {
                        var row = getRow(module.GetValue("name"));
                        ++row.Final;
                        if (module.name != "MODULE") ++row.Conditional;
                    }
                    report.HasFinal = true;
                }
                catch (Exception ex) { report.Notes.Add("Cannot read final module definitions: " + ex.Message); }
            }
            report.Rows.AddRange(rows.Values);
            return report;
        }
        internal static string FinalWeldModuleAuditText(string edited, IEnumerable<Part> parts, bool removeFunctionality, bool sumInventories, HashSet<string> ignoredModules = null, WeldInstanceIgnores ignoredInstances = null)
        {
            // Mirror the final export's normalization of saved preview edits.
            string text = EnsureExportOrganizer(edited);
            if (!removeFunctionality && !IsUserIgnoredWeldModule("ModuleInventoryPart", ignoredModules)) text = RestoreWeldInventory(text, parts, sumInventories, ignoredInstances);
            ValidateUserIgnoredWeldModules(text, ignoredModules);
            return text;
        }
        static IEnumerable<ConfigNode> WeldConfigModules(ConfigNode config)
        {
            return config.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal));
        }
        // Wheel controllers depend on native wheel colliders, suspension and deployment
        // bindings that the static MU export does not reconstruct. Do not emit them.
        internal const string WeldWheelError = "Functional wheel and landing-leg welding is not supported. Keep wheels and landing legs separate, or enable Include engine plates, decouplers, seperators, wheels and landing gear without functionality or either Remove functional modules option (no working wheels or landing legs).";
        static bool HasWeldWheelConfig(ConfigNode cfg)
        {
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(ModulePartSculptor.IsWheelModuleName));
        }
        static bool IsWeldWheelModule(PartModule module)
        {
            if (module == null) return false;
            if (ModulePartSculptor.IsWheelModuleName(module.moduleName)) return true;
            for (Type type = module.GetType(); type != null; type = type.BaseType)
                if (ModulePartSculptor.IsWheelModuleName(type.Name)) return true;
            return false;
        }
        static bool IsWeldWheelDefinition(Part part, ConfigNode definition)
        {
            if (definition.GetValues("name").Any(ModulePartSculptor.IsWheelModuleName)) return true;
            string name = definition.GetValue("name");
            if (string.IsNullOrEmpty(name)) return false;
            Part prefab = part.partInfo == null ? null : part.partInfo.partPrefab;
            return new[] { part, prefab }.Any(p => p != null && p.Modules != null &&
                p.Modules.Cast<PartModule>().Any(m => m != null && m.moduleName == name && IsWeldWheelModule(m)));
        }
        internal static void ValidateWeldWheelDefinitions(string text, IEnumerable<Part> parts)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ValidateWeldWheelConfig(cfg);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (Part part in parts)
                foreach (Part p in new[] { part, part.partInfo == null ? null : part.partInfo.partPrefab })
                    if (p != null && p.Modules != null)
                        foreach (PartModule module in p.Modules)
                            if (IsWeldWheelModule(module)) names.Add(module.moduleName);
            if (WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(names.Contains)))
                throw new InvalidOperationException(WeldWheelError);
        }
        static bool HasWeldWheelModules(Part p)
        {
            if (p == null || p.Modules == null) return false;
            foreach (PartModule module in p.Modules)
            {
                if (module == null) continue;
                if (ModulePartSculptor.IsWheelModuleName(module.moduleName)) return true;
                for (Type type = module.GetType(); type != null; type = type.BaseType)
                    if (ModulePartSculptor.IsWheelModuleName(type.Name)) return true;
            }
            return false;
        }
        internal static bool HasWeldWheel(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p) || HasWeldSeparator(p)) return false;
            if (ignores != null && ignores.Any)
            {
                if (WeldInstanceLiveModules(p, ignores).Any(IsWeldWheelModule)) return true;
                if (p.partInfo == null) return false;
                Part prefab = p.partInfo.partPrefab;
                return (prefab != null && prefab.Modules != null && WeldInstanceSlots(prefab.Modules.Cast<PartModule>().Where(m => m != null), m => m.moduleName)
                    .Any(pair => !ignores.Omits(p, pair.Key) && IsWeldWheelModule(pair.Value))) ||
                    ActiveWeldModules(p, p.partInfo.partConfig, ignores).Any(m => IsWeldWheelDefinition(p, m));
            }
            return HasWeldWheelModules(p) || (p.partInfo != null &&
                (HasWeldWheelModules(p.partInfo.partPrefab) || HasWeldWheelConfig(p.partInfo.partConfig)));
        }
        static void ValidateWeldWheelConfig(ConfigNode cfg)
        {
            if (HasWeldWheelConfig(cfg)) throw new InvalidOperationException(WeldWheelError);
        }
        // Stock/RealChute deployment animations and inactive canopy geometry remain unsupported.
        internal static bool IsWeldParachuteModule(string type)
        {
            return type == "ModuleParachute" || type == "RealChuteModule" || type == "RealChuteFAR";
        }
        internal const string WeldParachuteError = "Functional parachute welding is not supported: the exported model does not preserve deployment animations or inactive canopy geometry. Keep parachutes separate, or explicitly select a static snapshot (no working parachute).";
        internal static bool HasWeldParachute(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p)) return false;
            if (p.Modules != null)
                foreach (PartModule module in WeldInstanceLiveModules(p, ignores))
                    if (module != null && (module is ModuleParachute || IsWeldParachuteModule(module.moduleName))) return true;
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && ActiveWeldModules(p, cfg, ignores).Any(m => m.GetValues("name").Any(IsWeldParachuteModule));
        }
        internal static void ValidateWeldParachuteConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldParachuteModule)))
                throw new InvalidOperationException(WeldParachuteError);
        }
        // Only stock solar controllers with explicit non-tracking configuration are allowed.
        internal const string WeldDeployableError = "Tracking solar panels require the animated solar panel static option and full extension. Other deployable-part controllers are not supported. Non-tracking ModuleDeployableSolarPanel is allowed experimentally. Keep other deployables separate, or choose a static snapshot (no working deployment or solar generation from these modules).";
        static bool IsWeldNonTrackingSolar(ConfigNode module)
        {
            string[] tracking = module.GetValues("isTracking");
            bool value;
            return module.GetValues("name").Length == 1 && module.GetValue("name") == "ModuleDeployableSolarPanel" &&
                tracking.Length == 1 && bool.TryParse(tracking[0], out value) && !value;
        }
        static bool IsUnsupportedWeldDeployable(ConfigNode module)
        {
            return module.GetValues("name").Any(IsWeldDeployableModule) && !IsWeldNonTrackingSolar(module);
        }
        static HashSet<string> weldDeployableModuleNames;
        internal static bool IsWeldDeployableModule(string type)
        {
            if (string.IsNullOrEmpty(type)) return false;
            if (type.StartsWith("ModuleDeployable", StringComparison.Ordinal)) return true;
            // Also recognize installed mod subclasses with non-stock names, including
            // in config preview edits. Assemblies are loaded before the editor.
            if (weldDeployableModuleNames == null)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var loaded in AssemblyLoader.loadedAssemblies)
                {
                    if (loaded.assembly == null) continue;
                    Type[] types;
                    try { types = loaded.assembly.GetTypes(); }
                    catch (System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types; }
                    catch (Exception) { continue; }
                    foreach (Type candidate in types)
                        if (candidate != null && typeof(ModuleDeployablePart).IsAssignableFrom(candidate))
                        {
                            names.Add(candidate.Name);
                            if (candidate.FullName != null) names.Add(candidate.FullName);
                        }
                }
                weldDeployableModuleNames = names;
            }
            return weldDeployableModuleNames.Contains(type);
        }
        internal static bool HasWeldDeployable(Part p, bool freezeSolar = false, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p)) return false;
            if (p.Modules != null)
                foreach (PartModule module in WeldInstanceLiveModules(p, ignores))
                    if (module != null && (module is ModuleDeployablePart || IsWeldDeployableModule(module.moduleName)))
                    {
                        var panel = module as ModuleDeployableSolarPanel;
                        if (panel == null || panel.GetType() != typeof(ModuleDeployableSolarPanel) || (panel.isTracking && !(freezeSolar && CanFreezeWeldSolar(panel)))) return true;
                    }
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && ActiveWeldModules(p, cfg, ignores).Any(m => IsUnsupportedWeldDeployable(m) && !FrozenSolarConfig(p, m, freezeSolar));
        }
        internal static bool IsWeldSeparatorModule(string name)
        {
            return string.Equals(name, "ModuleDecouple", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "ModuleAnchoredDecoupler", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "ModuleDecouplerBase", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "ModuleDynamicNodes", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool HasWeldSeparator(Part p)
        {
            if (p == null) return false;
            if (p.Modules != null)
                foreach (PartModule module in p.Modules)
                {
                    if (module == null) continue;
                    if (IsWeldSeparatorModule(module.moduleName)) return true;
                    for (Type type = module.GetType(); type != null; type = type.BaseType)
                        if (IsWeldSeparatorModule(type.Name)) return true;
                }
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldSeparatorModule));
        }
        internal static void ValidateWeldDecoupleConfig(ConfigNode cfg)
        {
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldSeparatorModule)))
                throw new InvalidOperationException("Separation and dynamic-node modules cannot be retained in welded parts.");
        }
        internal static void ValidateWeldDecoupleConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ValidateWeldDecoupleConfig(root.name == "PART" ? root : root.GetNode("PART"));
        }
        internal static void ValidateWeldDeployableConfig(ConfigNode cfg)
        {
            if (cfg != null && WeldConfigModules(cfg).Any(IsUnsupportedWeldDeployable))
                throw new InvalidOperationException(WeldDeployableError);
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
        static bool IsWeldGlowStrip(string type)
        { return type == "GlowStripX"; }
        static bool HasWeldGlowStrip(Part p)
        {
            if (p == null) return false;
            if (p.Modules != null)
                foreach (PartModule module in p.Modules)
                    if (module != null && IsWeldGlowStrip(module.moduleName)) return true;
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldGlowStrip));
        }
        internal static void ValidateWeldGlowStripConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (cfg != null && WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldGlowStrip)))
                throw new InvalidOperationException(WeldGlowStripWarning + " Remove GlowStripX from the config preview.");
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
        // Required generated marker modules are not source functionality.
        internal static void ValidateIgnoredWeldModules(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            if (cfg == null) return;
            foreach (ConfigNode module in WeldConfigModules(cfg))
                if (module.GetValues("name").Any(n => n != "Welded" && n != "ExcludePartSculptor" && PartSculptorWhiteBlacklist.IgnoreModule(n)))
                    throw new InvalidOperationException("Remove ignored module from the weld config: " + module.GetValue("name"));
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
        // Fuel is a live engine property, not a property of the selected tank subtype.
        // Preserve the effective propellant definitions even when using the disk config.
        static bool IsWeldPropellantNode(ConfigNode node)
        { return node.name == "PROPELLANT" || node.name.StartsWith("PROPELLANT:", StringComparison.Ordinal); }
        static void PreserveWeldEnginePropellants(WeldSource source, bool removeFunctionality, bool log)
        {
            if (removeFunctionality || HasWeldSeparator(source.Part)) return;
            var configured = WeldConfigModules(source.Config).Where(IsWeldEngine).ToArray();
            if (configured.Length == 0) return;
            var loaded = ActiveWeldModules(source.Part, source.Part.partInfo.partConfig, source.InstanceIgnores).Where(IsWeldEngine).ToArray();
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleEngines>().ToArray();
            if (configured.Length != loaded.Length || loaded.Length != live.Length)
                throw new InvalidOperationException("Cannot match engine propellant definitions on " + source.Part.partInfo.title + ". Try After ModuleManager patches.");
            // The planner has already cloned engine configs before recording module slots.
            for (int i = 0; i < configured.Length; ++i)
            {
                var target = configured[i];
                var effective = loaded[i];
                if (target.GetValue("name") != effective.GetValue("name") || effective.GetValue("name") != live[i].moduleName ||
                    (target.GetValue("engineID") ?? "") != (effective.GetValue("engineID") ?? ""))
                    throw new InvalidOperationException("Cannot match engine mode on " + source.Part.partInfo.title + ". Try After ModuleManager patches.");
                var definitions = effective.nodes.Cast<ConfigNode>().Where(IsWeldPropellantNode).ToArray();
                if (live[i].propellants == null || live[i].propellants.Count == 0)
                    throw new InvalidOperationException("No live engine propellants on " + source.Part.partInfo.title);
                var replacement = new List<ConfigNode>();
                foreach (var propellant in live[i].propellants)
                {
                    var matches = definitions.Where(n => n.GetValue("name") == propellant.name).ToArray();
                    if (matches.Length != 1)
                        throw new InvalidOperationException("Cannot preserve live engine propellant '" + propellant.name + "' on " + source.Part.partInfo.title + ": missing or ambiguous loaded definition.");
                    var node = Copy(matches[0]);
                    node.name = "PROPELLANT";
                    node.SetValue("ratio", propellant.ratio.ToString("R", CultureInfo.InvariantCulture), true);
                    replacement.Add(node);
                }
                foreach (var node in target.nodes.Cast<ConfigNode>().Where(IsWeldPropellantNode).ToArray()) target.RemoveNode(node);
                foreach (var node in replacement) target.AddNode(node);
                if (log) Log.Info("[weld-engine-fuel] " + source.Part.partInfo.name + "; engine=" + i + "; propellants=" +
                    string.Join(", ", replacement.Select(n => n.GetValue("name") + ":" + n.GetValue("ratio")).ToArray()));
            }
        }
        // Compare propulsion configuration, not cosmetic geometry or engine orientation.
        internal static string WeldEngineConfigIdentity(Part part, ConfigNode config, WeldInstanceIgnores ignores = null, bool filtered = false)
        {
            if (part == null || HasWeldCompound(part)) return null;
            ConfigNode[] modules = config == null ? new ConfigNode[0] : ActiveWeldModules(part, config, filtered ? null : ignores).ToArray();
            var live = new List<ModuleEngines>();
            if (part.Modules != null)
                foreach (PartModule module in WeldInstanceLiveModules(part, ignores))
                    if (module is ModuleEngines engine) live.Add(engine);
            if (!modules.Any(IsWeldEngine) && live.Count == 0) return null;
            var signature = new StringBuilder(part.partInfo != null ? part.partInfo.name : part.name);
            foreach (ConfigNode module in modules.Where(m => IsWeldEngine(m) || m.GetValue("name") == "ModuleGimbal"))
                signature.Append("\n").Append(WeldSignature(module));
            if (config != null)
                foreach (ConfigNode effect in WeldEffectStanzas(config))
                    signature.Append("\n").Append(WeldSignature(effect));
            if (config != null && modules.Any(m => m.GetValue("name") == "ModuleEngines"))
                foreach (ConfigNode.Value value in config.values)
                    if (value.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase) || value.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase))
                        signature.Append("\nlegacy:").Append(value.name).Append('=').Append(value.value);
            // Same part definition can have different live propulsion values after scaling/switching.
            foreach (ModuleEngines engine in live)
                signature.Append("\nlive:").Append(engine.GetType().FullName).Append('|')
                    .Append(engine.maxThrust.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(engine.minThrust.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(engine.heatProduction.ToString("R", CultureInfo.InvariantCulture));
            foreach (ModuleEngines engine in live)
                if (engine.propellants != null)
                    foreach (var propellant in engine.propellants)
                        signature.Append("\npropellant:").Append(propellant.name).Append('|')
                            .Append(propellant.ratio.ToString("R", CultureInfo.InvariantCulture));
            return signature.ToString();
        }
        static string WeldEngineMismatch(Part first, Part other)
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
                if (part == null || part.partInfo == null) continue;
                string current = WeldEngineConfigIdentity(part, part.partInfo.partConfig, ignores);
                if (current == null) continue;
                if (first == null) { first = part; identity = current; }
                else if (!string.Equals(identity, current, StringComparison.Ordinal)) return WeldEngineMismatch(first, part);
            }
            return null;
        }
        static void ValidateWeldEngineConfigs(List<WeldSource> sources)
        {
            WeldSource first = null;
            string identity = null;
            foreach (WeldSource source in sources)
            {
                string current = WeldEngineConfigIdentity(source.Part, source.Config, source.InstanceIgnores, true);
                if (current == null) continue;
                if (first == null) { first = source; identity = current; }
                else if (!string.Equals(identity, current, StringComparison.Ordinal))
                    throw new InvalidOperationException(WeldEngineMismatch(first.Part, source.Part));
            }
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
        static IEnumerable<ConfigNode> WeldEffectStanzas(ConfigNode config)
        {
            return config.nodes.Cast<ConfigNode>().Where(n => n.name == "EFFECTS" || n.name.StartsWith("EFFECTS:", StringComparison.Ordinal));
        }
        static bool IsWeldTransformField(string field)
        {
            return field.EndsWith("TransformName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("transformName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("transform", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("textureQuadName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("pivotName", StringComparison.OrdinalIgnoreCase);
        }
        static IEnumerable<string> WeldEffectTransforms(ConfigNode node)
        {
            foreach (ConfigNode.Value value in node.values)
                if (IsWeldTransformField(value.name) && !string.IsNullOrEmpty(value.value)) yield return value.value;
            foreach (ConfigNode child in node.nodes)
                foreach (string name in WeldEffectTransforms(child)) yield return name;
        }
        static bool IsWeldEffectField(string field)
        {
            return field.EndsWith("EffectName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("effectName", StringComparison.OrdinalIgnoreCase);
        }
        static IEnumerable<string> WeldEffectReferences(ConfigNode node)
        {
            foreach (ConfigNode.Value value in node.values)
                if (IsWeldEffectField(value.name) && !string.IsNullOrEmpty(value.value)) yield return value.value;
            foreach (ConfigNode child in node.nodes)
                foreach (string name in WeldEffectReferences(child)) yield return name;
        }
        static void PlanWeldEffects(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            // Compare the authored definitions before source-local transform renames.
            var identities = sources.ToDictionary(s => s, s => s.Part.partInfo.name + "\n" +
                string.Join("\n", WeldEffectStanzas(s.Config).Select(WeldSignature).ToArray()));
            var owners = new Dictionary<string, List<WeldSource>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                // Include referenced names even if the source has no EFFECTS definition.
                var names = WeldEffectStanzas(source.Config).SelectMany(n => n.nodes.Cast<ConfigNode>().Select(g => g.name))
                    .Concat(WeldConfigModules(source.Config).SelectMany(WeldEffectReferences)).Distinct(StringComparer.Ordinal);
                foreach (string name in names)
                {
                    List<WeldSource> list;
                    if (!owners.TryGetValue(name, out list)) owners.Add(name, list = new List<WeldSource>());
                    list.Add(source);
                }
            }
            var used = new HashSet<string>(owners.Keys, StringComparer.Ordinal);
            var defined = new HashSet<string>(sources.SelectMany(source => WeldEffectStanzas(source.Config))
                .SelectMany(stanza => stanza.nodes.Cast<ConfigNode>()).Select(group => group.name), StringComparer.Ordinal);
            foreach (string name in owners.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                if (!defined.Contains(name)) continue;
                var groups = owners[name].GroupBy(source => identities[source], StringComparer.Ordinal).ToList();
                if (groups.Count < 2) continue;
                int ordinal = 0;
                foreach (var group in groups)
                {
                    string renamed;
                    do { renamed = name + "_weld_" + (++ordinal).ToString(CultureInfo.InvariantCulture); }
                    while (!used.Add(renamed));
                    foreach (WeldSource source in group) source.EffectNames.Add(name, renamed);
                }
            }
            PlanRcsRunningEffects(sources, identities, used);
            PlanSharedEffectTransforms(sources, identities);
        }
        // Each running effect with independently controlled nozzles needs its own
        // playback state. All other groups still use the common source stanza.
        static void PlanRcsRunningEffects(List<WeldSource> sources, Dictionary<WeldSource, string> identities,
            HashSet<string> used)
        {
            HashSet<string> reserved = null;
            int emitter = 0;
            foreach (var group in sources.GroupBy(s => identities[s], StringComparer.Ordinal))
            {
                var controllers = group.SelectMany(s => WeldConfigModules(s.Config)
                    .Where(m => m.GetValue("name") == "ModuleRCSFX" && s.RcsThrusterNames.ContainsKey(m))
                    .Select(m => new { Source = s, Module = m, Effect = m.GetValue("runningEffectName") }))
                    .Where(x => !string.IsNullOrWhiteSpace(x.Effect)).ToArray();
                foreach (var repeated in controllers.GroupBy(x => x.Effect, StringComparer.Ordinal))
                {
                    string name = repeated.Key;
                    if (group.Count() == 1 && repeated.Count() == 1) continue;
                    var definitions = WeldEffectStanzas(group.First().Config).SelectMany(n => n.GetNodes(name)).ToArray();
                    if (definitions.Length == 0)
                        continue;
                    foreach (var item in repeated)
                    {
                        string stem = name + "_" + item.Source.RcsThrusterNames[item.Module];
                        string unique = stem;
                        int suffix = 0;
                        while (!used.Add(unique)) unique = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                        item.Source.RcsRunningEffects.Add(item.Module, unique);
                        var source = item.Source;
                        var local = new Dictionary<string, string>(source.TransformNames, StringComparer.Ordinal);
                        string nozzle = source.RcsOriginalTargets[item.Module];
                        local[nozzle] = source.RcsThrusterNames[item.Module];
                        // Some parts use separate particle anchors. Keep those at their
                        // authored offsets while restricting lookup to this source.
                        foreach (string target in definitions.SelectMany(WeldEffectTransforms).Distinct(StringComparer.Ordinal))
                        {
                            if (target == nozzle || group.Count() == 1) continue;
                            var anchors = source.Model.GetComponentsInChildren<Transform>(false).Where(t => t.name == target &&
                                t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                            if (anchors.Length == 0) continue;
                            if (reserved == null)
                                reserved = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true))
                                    .Select(t => t.name).Concat(sources.SelectMany(s => s.TransformNames.Values))
                                    .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name))), StringComparer.Ordinal);
                            string alias;
                            do { alias = "weld_rcs_fx_" + (++emitter).ToString(CultureInfo.InvariantCulture); }
                            while (!reserved.Add(alias));
                            local[target] = alias;
                            foreach (var anchor in anchors)
                                source.LegacyTransforms.Add(new WeldLegacyTransform { Name = alias, Parent = anchor,
                                    Position = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one });
                        }
                        source.RcsEmitterNames.Add(item.Module, local);
                    }
                    // Preserve the original group when a different field still uses it.
                    if (!group.Any(s => WeldConfigModules(s.Config).Any(m =>
                        WeldEffectReferences(m).Count(value => value == name) > (s.RcsRunningEffects.ContainsKey(m) &&
                            m.GetValue("runningEffectName") == name ? 1 : 0))))
                        foreach (var source in group) source.PrivateRcsGroups.Add(name);
                }
            }
        }
        // A shared particle definition needs one transform name present at every
        // emitter. Keep module bindings independent, including each RCS nozzle group.
        static void PlanSharedEffectTransforms(List<WeldSource> sources, Dictionary<WeldSource, string> identities)
        {
            var used = new HashSet<string>(sources.SelectMany(s => s.TransformNames.Values)
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((s, i) => WeldWrapperName(s, i))), StringComparer.Ordinal);
            int ordinal = 0;
            foreach (var group in sources.GroupBy(s => identities[s], StringComparer.Ordinal))
            {
                if (group.Count() < 2) continue;
                foreach (var duplicate in group.Skip(1)) duplicate.UsesSharedEffects = true;
                var targets = WeldEffectStanzas(group.First().Config).SelectMany(n => n.nodes.Cast<ConfigNode>())
                    .Where(effect => !group.First().PrivateRcsGroups.Contains(effect.name)).SelectMany(WeldEffectTransforms)
                    .Distinct(StringComparer.Ordinal);
                foreach (string target in targets)
                {
                    if (group.Select(s => s.TransformNames.ContainsKey(target) ? s.TransformNames[target] : target)
                        .Distinct(StringComparer.Ordinal).Count() == 1) continue;
                    if (ordinal == 0)
                        used.UnionWith(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)).Select(t => t.name));
                    string alias;
                    do { alias = "weld_fx_" + (++ordinal).ToString(CultureInfo.InvariantCulture); }
                    while (!used.Add(alias));
                    foreach (WeldSource source in group)
                    {
                        if (source.EffectTransformNames == null)
                            source.EffectTransformNames = new Dictionary<string, string>(source.TransformNames, StringComparer.Ordinal);
                        source.EffectTransformNames[target] = alias;
                        foreach (Transform nozzle in source.Model.GetComponentsInChildren<Transform>(false))
                            if (nozzle.name == target && nozzle.gameObject.activeInHierarchy && nozzle.GetComponentInParent<Part>() == source.Part)
                                source.LegacyTransforms.Add(new WeldLegacyTransform { Name = alias, Parent = nozzle,
                                    Position = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one });
                    }
                }
            }
        }
        static void RemapWeldEffectReferences(ConfigNode node, Dictionary<string, string> names)
        {
            foreach (ConfigNode.Value value in node.values)
            {
                string replacement;
                if (IsWeldEffectField(value.name) && !string.IsNullOrEmpty(value.value) && names.TryGetValue(value.value, out replacement))
                    value.value = replacement;
            }
            foreach (ConfigNode child in node.nodes) RemapWeldEffectReferences(child, names);
        }
        static void CopyWeldEffects(ConfigNode cfg, List<WeldSource> sources)
        {
            var stanzas = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
            var signatures = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                // The first copy supplies shared groups. Each RCS controller
                // additionally supplies its own running group.
                if (source.UsesSharedEffects && source.RcsRunningEffects.Count == 0) continue;
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (ConfigNode original in WeldEffectStanzas(source.Config))
                {
                    ConfigNode target;
                    if (!stanzas.TryGetValue(original.name, out target))
                    {
                        target = cfg.AddNode(original.name);
                        stanzas.Add(original.name, target);
                    }
                    foreach (ConfigNode.Value value in original.values)
                        if (!target.GetValues(value.name).Contains(value.value)) target.AddValue(value.name, value.value);
                    // Repeated copies of the same engine share the same effect definitions and
                    // named transforms; preserve intentional repeats within a source stanza.
                    foreach (ConfigNode effect in original.nodes)
                    {
                        foreach (var pair in source.RcsRunningEffects)
                        {
                            if (pair.Key.GetValue("runningEffectName") != effect.name) continue;
                            var local = Copy(effect, pair.Value);
                            RemapWeldTransformReferences(local, source.RcsEmitterNames[pair.Key]);
                            target.AddNode(local);
                        }
                        if (source.UsesSharedEffects || source.PrivateRcsGroups.Contains(effect.name)) continue;
                        string renamed;
                        ConfigNode copy = Copy(effect, source.EffectNames.TryGetValue(effect.name, out renamed) ? renamed : effect.name);
                        RemapWeldTransformReferences(copy, source.EffectTransformNames ?? source.TransformNames);
                        string signature = original.name + "\n" + WeldSignature(copy);
                        int count; counts.TryGetValue(signature, out count); counts[signature] = count + 1;
                        if (signatures.Add(signature + "\n" + count.ToString(CultureInfo.InvariantCulture)))
                            target.AddNode(copy);
                    }
                }
            }
        }
        // Use the same identity for module consolidation and transform partitioning.
        // Distinct configurations of the same engine part must not share thrust/gimbal groups.
        static void ValidateWeldThrustTransforms(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            foreach (WeldSource source in sources)
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(IsWeldEngine))
                {
                    if (module.name != "MODULE" || WeldBool(module, "nonThrustMotor", false)) continue;
                    string name = module.GetValue("thrustVectorTransformName");
                    if (string.IsNullOrEmpty(name)) continue; // Leave implicit/custom engine defaults alone.
                    int count = source.Model.GetComponentsInChildren<Transform>(false).Count(t =>
                        t.name == name && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part);
                    if (count == 0)
                        throw new InvalidOperationException("Cannot weld " + source.Part.partInfo.name +
                            ": no active model transform named " + name + ". Check the config source and model replacement mods.");
                }
        }
        static void PlanWeldEngineTransforms(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(StringComparer.Ordinal);
            var modelNames = new Dictionary<WeldSource, HashSet<string>>();
            var requests = new Dictionary<string, List<WeldSource>>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                var names = new HashSet<string>(source.Model.GetComponentsInChildren<Transform>(false)
                    .Where(t => t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part)
                    .Select(t => t.name), StringComparer.Ordinal);
                modelNames.Add(source, names); used.UnionWith(names);
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                source.EngineIdentity = source.Part.partInfo.name + "\n" + string.Join("\n", modules
                    .Where(m => IsWeldEngine(m) || m.GetValue("name") == "ModuleGimbal")
                    .Select(WeldSignature).Concat(WeldEffectStanzas(source.Config).Select(WeldSignature)).ToArray());
                foreach (ConfigNode module in modules)
                {
                    string field = IsWeldEngine(module) ? "thrustVectorTransformName" :
                        module.GetValue("name") == "ModuleGimbal" ? "gimbalTransformName" : null;
                    if (field == null) continue;
                    foreach (string name in module.GetValues(field))
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        List<WeldSource> owners;
                        if (!requests.TryGetValue(name, out owners)) requests.Add(name, owners = new List<WeldSource>());
                        if (!owners.Contains(source)) owners.Add(source);
                    }
                }
                foreach (string name in WeldEffectStanzas(source.Config).SelectMany(WeldEffectTransforms).Distinct(StringComparer.Ordinal))
                {
                    List<WeldSource> owners;
                    if (!requests.TryGetValue(name, out owners)) requests.Add(name, owners = new List<WeldSource>());
                    if (!owners.Contains(source)) owners.Add(source);
                }
            }
            // Stable selection order, with names reserved globally to avoid collisions with existing suffixes.
            foreach (string name in requests.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                List<WeldSource> owners = requests[name];
                var groups = owners.GroupBy(source => source.EngineIdentity, StringComparer.Ordinal).ToList();
                bool unrelated = sources.Any(source => !owners.Contains(source) && modelNames[source].Contains(name));
                if (groups.Count <= 1 && !unrelated) continue;
                int ordinal = 0;
                foreach (var group in groups)
                {
                    string numbered;
                    do { numbered = name + "_" + (++ordinal).ToString(CultureInfo.InvariantCulture); }
                    while (!used.Add(numbered));
                    foreach (WeldSource source in group) source.TransformNames.Add(name, numbered);
                }
            }
        }
        // Isolate each retained RCS controller. All nozzles of one controller
        // retain a shared name, because KSP resolves the full named transform group.
        static void PlanWeldRcsTransforms(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values))
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((s, i) => WeldWrapperName(s, i))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                var modules = WeldConfigModules(source.Config).Where(m => IsWeldRcs(m) && RetainWeldConfigModule(source, m)).ToArray();
                var bound = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < modules.Length; ++i)
                {
                    ConfigNode module = modules[i];
                    string[] values = module.GetValues("thrusterTransformName");
                    string target = values.Length == 1 ? values[0] : null;
                    // Resolve an implicit default from the matching live module; do
                    // not assume a particular stock or modded thruster name.
                    if (values.Length == 0)
                    {
                        string type = module.GetValue("name");
                        var configs = modules.Where(m => m.GetValue("name") == type).ToArray();
                        var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores)
                            .Where(m => m.moduleName == type).ToArray();
                        int slot = Array.IndexOf(configs, module);
                        if (configs.Length == live.Length && slot >= 0)
                        {
                            var member = ExponentBinding.FindMember(live[slot].GetType(), "thrusterTransformName");
                            if (member != null) target = ExponentBinding.Read(member, live[slot]) as string;
                        }
                    }
                    if (string.IsNullOrEmpty(target))
                        throw new InvalidOperationException("Cannot weld " + module.GetValue("name") +
                            " on " + source.Part.partInfo.title + ": missing or ambiguous thrusterTransformName. Check the config source.");
                    var matches = source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.name == target && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                    if (matches.Length == 0)
                        throw new InvalidOperationException("Cannot weld " + module.GetValue("name") + " on " +
                            source.Part.partInfo.title + ": no active thruster transform named '" + target + "'. Check the config source.");
                    string stem = "weld_rcs_" + index.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                    string renamed = stem;
                    int suffix = 0;
                    while (!used.Add(renamed)) renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    // Normally rename the actual exported nozzles (including EFFECTS
                    // references). If another controller needs the original group,
                    // create coincident identity children instead: they follow the
                    // original nozzle's position, rotation, scale and animation.
                    bool first = bound.Add(target);
                    bool shared = WeldConfigModules(source.Config).Any(m => !IsWeldRcs(m) &&
                        RetainWeldConfigModule(source, m) && WeldEffectTransforms(m).Contains(target));
                    if (first && !shared)
                        source.TransformNames[target] = renamed;
                    else
                        foreach (Transform t in matches)
                            source.LegacyTransforms.Add(new WeldLegacyTransform { Name = renamed, Parent = t,
                                Position = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one });
                    source.RcsOriginalTargets.Add(module, target);
                    source.RcsThrusterNames.Add(module, renamed);
                    source.RcsThrusterCounts.Add(renamed, matches.Length);
                }
            }
        }

        // Check the final model plan after all other transform and animation planners.
        static void ValidateWeldRcsTransforms(List<WeldSource> sources)
        {
            foreach (WeldSource source in sources)
                foreach (var group in source.RcsThrusterCounts)
                {
                    int count = source.Model.GetComponentsInChildren<Transform>(false).Count(t =>
                        t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part &&
                        WeldExportTransformName(source, t) == group.Key) +
                        source.LegacyTransforms.Count(t => t.Name == group.Key);
                    if (count != group.Value)
                        throw new InvalidOperationException("Cannot preserve RCS thruster group '" + group.Key +
                            "' on " + source.Part.partInfo.title + ": another weld binding changed the nozzle transforms.");
                }
        }
        // Rewrite known transform references in copied CFG nodes only, never the live model/config.
        static void RemapWeldTransformReferences(ConfigNode node, Dictionary<string, string> names)
        {
            if (names.Count == 0) return;
            foreach (ConfigNode.Value value in node.values)
            {
                string replacement;
                if ((value.name.EndsWith("TransformName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("transformName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("transform", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("textureQuadName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("pivotName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("seatPivotName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("lightName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("lightMeshRendererName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("flareRendererName", StringComparison.OrdinalIgnoreCase)) &&
                    !string.IsNullOrEmpty(value.value) && names.TryGetValue(value.value, out replacement)) value.value = replacement;
            }
            foreach (ConfigNode child in node.nodes) RemapWeldTransformReferences(child, names);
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
        static bool IsWeldRateResource(ConfigNode node, bool includeConditional)
        {
            return node.name == "RESOURCE" || (includeConditional &&
                node.name.StartsWith("RESOURCE:", StringComparison.Ordinal));
        }
        static void MergeWeldResourceRates(ConfigNode result, IList<ConfigNode> modules,
            bool includeConditional = false)
        {
            // Keep separately conditioned output nodes separate, just like MODULE headers.
            var groups = modules.SelectMany(m => m.nodes.Cast<ConfigNode>()
                .Where(r => IsWeldRateResource(r, includeConditional)))
                .GroupBy(r => new { Header = r.name, Resource = r.GetValue("name") ?? "" }).ToArray();
            foreach (string header in result.nodes.Cast<ConfigNode>()
                .Where(r => IsWeldRateResource(r, includeConditional))
                .Select(r => r.name).Distinct(StringComparer.Ordinal).ToArray())
                result.RemoveNodes(header);
            foreach (var group in groups)
            {
                ConfigNode resource = Copy(group.First());
                if (group.Any(r => r.HasValue("rate")))
                    resource.SetValue("rate", Number(group.Sum(r => ConfigNumber(r, "rate", 0))), true);
                result.AddNode(resource);
            }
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
        // ModuleColorChanger normally scans the entire PART model. A welded model
        // contains unrelated emissive meshes, so resolve its original renderer
        // selection before combining any identical controller definitions.
        internal static bool HasWeldColorChanger(WeldSource source)
        { return WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleColorChanger"); }
        static ConfigNode WeldColorRendererConfig(WeldSource source, ConfigNode module)
        {
            string id = module.GetValue("moduleID") ?? "colorChanger";
            ConfigNode loaded = source.Part.partInfo.partConfig;
            if (loaded != null)
            {
                var matches = WeldConfigModules(loaded).Where(m => m.GetValue("name") == "ModuleColorChanger" &&
                    (m.GetValue("moduleID") ?? "colorChanger") == id).ToArray();
                if (matches.Length == 1) return matches[0];
            }
            return module;
        }
        static IEnumerable<Renderer> WeldColorRenderers(WeldSource source, ConfigNode module)
        {
            ConfigNode filters = WeldColorRendererConfig(source, module);
            var included = new HashSet<string>(filters.GetValues("includedRenderer"), StringComparer.Ordinal);
            var excluded = new HashSet<string>(filters.GetValues("excludedRenderer"), StringComparer.Ordinal);
            return source.Model.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled &&
                (r is MeshRenderer || r is SkinnedMeshRenderer) && r.GetComponentInParent<Part>() == source.Part &&
                (included.Count == 0 || included.Contains(r.name)) && !excluded.Contains(r.name));
        }
        static void ScopeWeldColorChanger(ConfigNode definition, List<WeldEngineModuleGroup> group,
            List<WeldSource> sources, HashSet<string> used)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in group)
            {
                WeldSource source = entry.Source;
                int index = sources.IndexOf(source);
                foreach (Renderer renderer in WeldColorRenderers(source, entry.Module))
                {
                    string name = renderer.name;
                    // Leave uniquely named renderers intact (other modules can refer
                    // to these names). Reserve source-specific names only for collisions.
                    if (!source.TransformNames.ContainsKey(name) && sources.Any(other => other != source &&
                        other.Model.GetComponentsInChildren<Transform>(false).Any(t =>
                            t.GetComponentInParent<Part>() == other.Part && t.name == name)))
                        ReserveWeldAnimationTransformName(source, name, index, used);
                    string exportedName = WeldExportTransformName(source, renderer.transform);
                    names.Add(exportedName);
                    // Extra skinned visuals on the same transform are emitted as
                    // independent identity children by the MU writer.
                    var mesh = renderer.transform.GetComponent<MeshRenderer>();
                    int skins = renderer.transform.GetComponents<SkinnedMeshRenderer>().Count(r => r.enabled && r.gameObject.activeInHierarchy);
                    int extras = Math.Max(0, skins - (mesh != null && mesh.enabled ? 0 : 1));
                    for (int i = 1; i <= extras; ++i) names.Add(exportedName + "_skin_" + i);
                }
            }
            // Existing engine transform remaps can intentionally share a name. Do
            // not permit a renderer whitelist to reach a source outside this group.
            var groupSources = new HashSet<WeldSource>(group.Select(g => g.Source));
            foreach (WeldSource other in sources.Where(s => !groupSources.Contains(s)))
                if (other.Model.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled &&
                    r.GetComponentInParent<Part>() == other.Part && names.Contains(WeldExportTransformName(other, r.transform))))
                    throw new InvalidOperationException("Cannot isolate welded color changer renderer names on " + other.Part.partInfo.title);
            // Empty include lists are wildcard searches in the stock controller.
            // Never allow an unresolved source binding to become a global search.
            if (names.Count == 0)
            {
                string absent = "weld_missing_color_renderer";
                while (!used.Add(absent)) absent += "_";
                names.Add(absent);
            }
            while (definition.HasValue("includedRenderer")) definition.RemoveValue("includedRenderer");
            while (definition.HasValue("excludedRenderer")) definition.RemoveValue("excludedRenderer");
            foreach (string name in names.OrderBy(n => n, StringComparer.Ordinal))
                definition.AddValue("includedRenderer", name);
            Log.Info("[weld-light] scoped ModuleColorChanger; moduleID=" + definition.GetValue("moduleID") +
                "; renderers=" + string.Join(", ", names.OrderBy(n => n, StringComparer.Ordinal).ToArray()));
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
        // ModuleAnimateGeneric controls one Animation component. Put all the
        // retained clips on the welded MU root, but retain an independent
        // controller and clip for each source module, even for identical bays.
        internal sealed class WeldAnimationGroup
        {
            internal WeldSource Source;
            internal ConfigNode Module;
            internal string Name, OriginalName;
            internal string ConfigField = "animationName";
            internal float Duration;
            internal WrapMode Wrap;
            internal readonly List<WeldAnimationBinding> Bindings = new List<WeldAnimationBinding>();
        }
        internal sealed class WeldAnimationBinding
        {
            internal WeldSource Source;
            internal Animation Animation;
            internal AnimationClip Clip;
        }
        static bool IsWeldAnimationModule(ConfigNode module)
        { return module.GetValue("name") == "ModuleAnimateGeneric"; }
        internal static bool IsWeldLightModule(ConfigNode module)
        { return module.GetValue("name") == "ModuleLight"; }
        internal static bool IsWeldAnimationGroup(ConfigNode module)
        { return module.GetValue("name") == "ModuleAnimationGroup"; }
        // A drill is identified by a configured impact-based mining controller,
        // not by its localized title or model name.
        internal static bool HasWeldDrillImpact(WeldSource source)
        {
            ConfigNode config = source.Part.partInfo == null ? null : source.Part.partInfo.partConfig;
            return config != null && WeldConfigModules(config).Any(m =>
                (m.GetValue("name") == "ModuleResourceHarvester" ||
                 m.GetValue("name") == "ModuleAsteroidDrill" ||
                 m.GetValue("name") == "ModuleCometDrill") &&
                !string.IsNullOrEmpty(m.GetValue("ImpactTransform")));
        }
        static readonly string[] WeldGroupAnimationFields = { "deployAnimationName", "activeAnimationName" };
        internal static IEnumerable<string> WeldConfiguredAnimationNames(ConfigNode module)
        {
            if (HasWeldAnimationName(module)) yield return module.GetValue("animationName");
            if (IsWeldAnimationGroup(module))
                foreach (string field in WeldGroupAnimationFields)
                {
                    string name = module.GetValue(field);
                    if (!string.IsNullOrEmpty(name)) yield return name;
                }
        }
        // The FX controller owns a clip but does not own a thruster group.
        static bool IsRcsAnimationDriver(string type)
        { return type == "FXModuleAnimateRCS" || type == "FXModuleAdnimateRCS"; }
        internal static bool IsAnimatedWeldRcs(ConfigNode module)
        { return (IsWeldRcs(module) || IsRcsAnimationDriver(module.GetValue("name"))) &&
                !string.IsNullOrWhiteSpace(module.GetValue("animationName")); }
        static bool IsWeldAnimationController(ConfigNode module)
        { return IsAnimatedWeldRcs(module) || IsWeldAnimationModule(module) || IsWeldLightModule(module) ||
            (IsWeldNonTrackingSolar(module) && !string.IsNullOrEmpty(module.GetValue("animationName"))); }
        internal static bool HasWeldAnimationName(ConfigNode module)
        { return IsAnimatedWeldRcs(module) || IsWeldAnimationModule(module) || ((IsWeldLightModule(module) || IsWeldNonTrackingSolar(module)) && !string.IsNullOrEmpty(module.GetValue("animationName"))); }
        static bool IsWeldCargoBay(ConfigNode module)
        { return module.GetValue("name") == "ModuleCargoBay"; }
        internal static string WeldWrapperName(WeldSource source, int index)
        { return "welded_part_" + source.Part.partInfo.name + "_" + index.ToString(CultureInfo.InvariantCulture); }
        internal static string WeldExportTransformName(WeldSource source, Transform transform)
        {
            string renamed;
            return source.TransformNames.TryGetValue(transform.name, out renamed) ? renamed : transform.name;
        }
        static string WeldAnimationToken(string name)
        { return Regex.Replace(name ?? "animation", "[^A-Za-z0-9_.-]+", "_"); }
        // Animation paths use / as a separator. KSP can name a model clone by
        // its full GameData URL, so such literal names need a safe exported name.
        // Make named cargo containers unique too, since lookup is by name.
        // Fixed panels need a raycast position/orientation, not an animated mesh
        // binding. Preserve the exact reference as an empty, uniquely named MU
        // transform when the original name cannot be safely renamed globally.
        static bool TryWeldFixedSolarRaycast(WeldSource source, ModuleDeployableSolarPanel panel,
            string target, int index, HashSet<string> used, out string name)
        {
            name = null;
            var all = source.Model.GetComponentsInChildren<Transform>(true)
                .Where(t => t.GetComponentInParent<Part>() == source.Part).ToArray();
            var candidates = all.Where(t => t.name == target).ToArray();
            // Prefer the controller's cached runtime reference, if available.
            Transform binding = null;
            for (Type type = panel.GetType(); type != null && binding == null; type = type.BaseType)
            {
                var field = type.GetField("raycastTransform", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.DeclaredOnly);
                if (field != null && typeof(Transform).IsAssignableFrom(field.FieldType))
                    binding = field.GetValue(panel) as Transform;
            }
            if (binding == null || !all.Contains(binding))
                binding = source.Part.FindModelTransform(target);
            if (binding == null || !all.Contains(binding))
            {
                var active = candidates.Where(t => t.gameObject.activeInHierarchy).ToArray();
                binding = active.Length == 1 ? active[0] : candidates.Length == 1 ? candidates[0] : null;
            }
            // Replacement models (e.g. ReStock) may use suncatcher instead
            // of the original configured name. Only accept an unambiguous
            // active reference on this source part, never a sibling panel.
            if (binding == null && candidates.Length == 0)
            {
                var catchers = all.Where(t => t.gameObject.activeInHierarchy &&
                    string.Equals(t.name, "suncatcher", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (catchers.Length == 1)
                {
                    binding = catchers[0];
                    if (MorphedPartExportWindow.logSolar) Log.Info("[weld-solar] replacement raycast: " + target + " -> " + binding.name +
                        "; source=" + index + "; part=" + source.Part.partInfo.name);
                }
            }
            if (binding == null)
            {
                if (MorphedPartExportWindow.logSolar) Log.Info("[weld-solar] unresolved fixed raycast=" + target + "; candidates=" + candidates.Length +
                    "; model transforms=" + string.Join(", ", all.Select(t => t.name + (t.gameObject.activeInHierarchy ? " (active)" : " (inactive)")).ToArray()));
                return false;
            }
            Transform parent = binding;
            while (parent != null && !parent.gameObject.activeInHierarchy) parent = parent.parent;
            if (parent == null || !all.Contains(parent)) return false;
            string stem = "weld_solar_raycast_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(target);
            name = stem;
            int suffix = 0;
            while (!used.Add(name)) name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            source.LegacyTransforms.Add(new WeldLegacyTransform { Name = name, Parent = parent,
                Position = parent.InverseTransformPoint(binding.position),
                Rotation = Quaternion.Inverse(parent.rotation) * binding.rotation, Scale = Vector3.one });
            if (MorphedPartExportWindow.logSolar) Log.Info("[weld-solar] fixed raycast alias: " + target + " -> " + name +
                "; selected=" + binding.name + "; active=" + binding.gameObject.activeInHierarchy +
                "; candidates=" + candidates.Length + "; parent=" + parent.name);
            return true;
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
        internal const string WeldControlSurfaceError = "Only one control surface module is allowed per weld. Deselect parts with additional ModuleControlSurface or ModuleWeldedControlSurface modules.";
        static bool IsWeldControlSurfaceName(string name)
        { return name == "ModuleControlSurface" || name == "ModuleWeldedControlSurface"; }
        static bool IsWeldControlSurface(ConfigNode module)
        { return module.GetValues("name").Any(IsWeldControlSurfaceName); }
        static int CountWeldControlSurfaceConfig(ConfigNode config)
        { return config == null ? 0 : WeldConfigModules(config).Count(IsWeldControlSurface); }
        internal static int CountWeldControlSurfaces(Part p, WeldInstanceIgnores ignores = null)
        {
            if (p == null || HasWeldCompound(p)) return 0;
            int live = p.Modules == null ? 0 : WeldInstanceLiveModules(p, ignores).Count(m =>
                m != null && (m is ModuleControlSurface || IsWeldControlSurfaceName(m.moduleName)));
            int configured = ActiveWeldModules(p, p.partInfo == null ? null : p.partInfo.partConfig, ignores).Count(IsWeldControlSurface);
            // Live and loaded definitions describe the same modules; do not count twice.
            return Math.Max(live, configured);
        }
        internal static string WeldControlSurfaceSelectionError(IEnumerable<Part> parts, WeldInstanceIgnores ignores = null)
        {
            int total = 0;
            foreach (Part p in parts)
            {
                total += CountWeldControlSurfaces(p, ignores);
                if (total > 1) return WeldControlSurfaceError;
            }
            return null;
        }
        static void ValidateWeldControlSurfaceConfig(ConfigNode config)
        {
            if (CountWeldControlSurfaceConfig(config) > 1)
                throw new InvalidOperationException(WeldControlSurfaceError);
        }
        static void ValidateWeldControlSurfaceConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ValidateWeldControlSurfaceConfig(root.name == "PART" ? root : root.GetNode("PART"));
        }
        // Stock control surfaces resolve one transform by name, unlike engine thrust groups.
        // Each source gets a separate binding, including mirrored copies of the same winglet.
        static bool IsWeldKerbalSeat(ConfigNode module)
        { return module.GetValues("name").Contains("KerbalSeat"); }

        // Each external command seat needs its own actual model pivot, even when
        // identical source parts have identical seatPivotName values.
        static void PlanWeldKerbalSeats(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values))
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((s, i) => WeldWrapperName(s, i))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                if (HasWeldSeparator(source.Part) || PartSculptorWhiteBlacklist.IgnoreModule("KerbalSeat")) continue;
                var modules = WeldConfigModules(source.Config).Where(m => IsWeldKerbalSeat(m) && RetainWeldConfigModule(source, m)).ToArray();
                var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).Where(m => m.moduleName == "KerbalSeat").ToArray();
                if (modules.Length == 0 && live.Length == 0) continue;
                if (modules.Length != live.Length)
                    throw new InvalidOperationException("Cannot match KerbalSeat configuration on " + source.Part.partInfo.title + ". Use the loaded config.");
                var bound = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < modules.Length; ++i)
                {
                    // Prefer the live binding (e.g. after a model replacement).
                    // Read the field through the existing reflection helper, so no
                    // dependency on the visibility of the stock field is needed.
                    var member = ExponentBinding.FindMember(live[i].GetType(), "seatPivotName");
                    string target = member == null ? null : ExponentBinding.Read(member, live[i]) as string;
                    if (string.IsNullOrEmpty(target)) target = modules[i].GetValue("seatPivotName");
                    if (modules.Length > 1 && modules[i].GetValue("seatPivotName") != target)
                        throw new InvalidOperationException("Cannot match multiple KerbalSeat bindings on " + source.Part.partInfo.title + ". Use the loaded config.");
                    if (string.IsNullOrEmpty(target) || modules[i].GetValues("seatPivotName").Length > 1)
                        throw new InvalidOperationException("Missing or ambiguous seatPivotName on " + source.Part.partInfo.title);
                    var matches = source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.name == target && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                    if (matches.Length != 1 || !bound.Add(target))
                        throw new InvalidOperationException("Cannot weld KerbalSeat: missing, ambiguous or shared seat pivot '" + target + "' on " + source.Part.partInfo.title);
                    string renamed;
                    if (source.TransformNames.TryGetValue(target, out renamed))
                    {
                        // Preserve an existing independent mapping, but never a
                        // grouped engine binding shared with another source.
                        if (sources.Any(other => other != source && other.TransformNames.Values.Contains(renamed)))
                            throw new InvalidOperationException("KerbalSeat shares a grouped transform on " + source.Part.partInfo.title);
                    }
                    else
                    {
                        string stem = "weld_seat_" + index.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                        renamed = stem;
                        int suffix = 0;
                        while (!used.Add(renamed)) renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                        source.TransformNames.Add(target, renamed);
                    }
                    ConfigNode definition = Copy(modules[i]);
                    definition.SetValue("seatPivotName", target, true);
                    source.MergedDefinitions.Add(modules[i], definition);
                    Log.Info("[weld-seat] " + source.Part.partInfo.name + "; source=" + index + "; seat=" + i + "; " + target + " -> " + renamed);
                }
            }
        }

        static void PlanWeldControlSurfaces(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values))
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                var modules = WeldConfigModules(source.Config).Where(IsWeldControlSurface).ToArray();
                if (modules.Length == 0) continue;
                var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleControlSurface>().ToArray();
                if (modules.Length != live.Length)
                    throw new InvalidOperationException("Cannot match control surface configuration on " + source.Part.partInfo.title);
                var bound = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < modules.Length; ++i)
                {
                    string target = live[i].transformName;
                    if (string.IsNullOrEmpty(target)) target = modules[i].GetValue("transformName");
                    if (string.IsNullOrEmpty(target)) target = "obj_ctrlSrf";
                    var matches = source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.name == target && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                    if (matches.Length != 1 || !bound.Add(target))
                        throw new InvalidOperationException("Cannot isolate control surface transform '" + target + "' on " + source.Part.partInfo.title);
                    string previous;
                    if (source.TransformNames.TryGetValue(target, out previous) && sources.Any(other => other != source && other.TransformNames.Values.Contains(previous)))
                        throw new InvalidOperationException("Control surface shares a grouped transform on " + source.Part.partInfo.title);
                    string stem = "weld_ctrlsurface_" + index.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                    string renamed = stem;
                    int suffix = 0;
                    while (!used.Add(renamed)) renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    source.TransformNames[target] = renamed;
                    ConfigNode definition = Copy(modules[i]);
                    definition.SetValue("transformName", target, true);
                    var surface = live[i];
                    Transform originalFrame = ModuleWeldedControlSurface.OriginalFrame(surface);
                    if (originalFrame == null || originalFrame.GetComponentInParent<Part>() != source.Part)
                        throw new InvalidOperationException("Missing original control surface frame on " + source.Part.partInfo.title);
                    Transform root = source.Part.transform;
                    Vector3 lift = source.Part.CoLOffset, pressure = source.Part.CoPOffset;
                    var previouslyWelded = surface as ModuleWeldedControlSurface;
                    if (previouslyWelded != null)
                    {
                        Transform originalLift = source.Part.FindModelTransform(previouslyWelded.weldLiftPointName);
                        Transform originalPressure = source.Part.FindModelTransform(previouslyWelded.weldPressurePointName);
                        if (originalLift == null || originalPressure == null)
                            throw new InvalidOperationException("Missing original welded aerodynamic points on " + source.Part.partInfo.title);
                        lift = root.InverseTransformPoint(originalLift.position);
                        pressure = root.InverseTransformPoint(originalPressure.position);
                    }
                    definition.SetValue("name", "ModuleWeldedControlSurface", true);
                    definition.SetValue("weldFrameName", AddWeldControlMarker(source, used, renamed + "_frame",
                        root.InverseTransformPoint(originalFrame.position), Quaternion.Inverse(root.rotation) * originalFrame.rotation), true);
                    definition.SetValue("weldLiftPointName", AddWeldControlMarker(source, used, renamed + "_lift", lift, Quaternion.identity), true);
                    definition.SetValue("weldPressurePointName", AddWeldControlMarker(source, used, renamed + "_pressure", pressure, Quaternion.identity), true);
                    definition.SetValue("weldDeflectionDirection", Number(ModuleWeldedControlSurface.OriginalDirection(surface)), true);
                    definition.SetValue("ignorePitch", surface.ignorePitch.ToString(), true);
                    definition.SetValue("ignoreRoll", surface.ignoreRoll.ToString(), true);
                    definition.SetValue("ignoreYaw", surface.ignoreYaw.ToString(), true);
                    definition.SetValue("authorityLimiter", Number(surface.authorityLimiter), true);
                    definition.SetValue("ctrlSurfaceRange", Number(surface.ctrlSurfaceRange), true);
                    definition.SetValue("ctrlSurfaceArea", Number(surface.ctrlSurfaceArea), true);
                    definition.SetValue("deflectionLiftCoeff", Number(surface.deflectionLiftCoeff), true);
                    definition.SetValue("deployInvert", surface.deployInvert.ToString(), true);
                    definition.SetValue("partDeployInvert", surface.partDeployInvert.ToString(), true);
                    definition.SetValue("mirrorDeploy", surface.mirrorDeploy.ToString(), true);
                    definition.SetValue("usesMirrorDeploy", surface.usesMirrorDeploy.ToString(), true);
                    source.MergedDefinitions[modules[i]] = definition;
                    Log.Info("[weld-control-surface] " + source.Part.partInfo.name + "; source=" + index + "; " + target + " -> " + renamed);
                }
            }
        }
        static string AddWeldControlMarker(WeldSource source, HashSet<string> used, string stem,
            Vector3 position, Quaternion rotation)
        {
            string name = stem;
            int suffix = 0;
            while (!used.Add(name)) name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            // Null parent writes the marker under the source's rigid MU wrapper.
            source.LegacyTransforms.Add(new WeldLegacyTransform { Name = name, Parent = null,
                Position = position, Rotation = rotation, Scale = Vector3.one });
            return name;
        }
        static void PlanWeldAnimationPathNames(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(false)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                if (modules.Any(IsWeldAnimationController) || modules.Any(IsWeldNonTrackingSolar) || modules.Any(IsWeldAnimationGroup))
                    foreach (string name in source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.GetComponentInParent<Part>() == source.Part && t.name.Contains("/")).Select(t => t.name).Distinct())
                        if (!source.TransformNames.ContainsKey(name) || source.TransformNames[name].Contains("/"))
                            ReserveWeldAnimationTransformName(source, name, index, used);
                foreach (ConfigNode light in modules.Where(IsWeldLightModule))
                {
                    ModuleLight live = FindWeldLiveLightModule(source, light);
                    if (live == null) throw new InvalidOperationException("Cannot match live ModuleLight on " + source.Part.partInfo.title);
                    var definition = Copy(light);
                    // The loaded model is authoritative, including ReStock changes.
                    definition.SetValue("lightName", live.lightName ?? "", true);
                    definition.SetValue("flareRendererName", live.flareRendererName ?? "", true);
                    definition.SetValue("movementTransformName", live.movementTransformName ?? "", true);
                    definition.SetValue("movementPitchTransformName", live.movementPitchTransformName ?? "", true);
                    definition.SetValue("movementRotateTransformName", live.movementRotateTransformName ?? "", true);
                    definition.SetValue("useAnimationDim", live.useAnimationDim.ToString(), true);
                    definition.SetValue("useAutoDim", live.useAutoDim.ToString(), true);
                    definition.SetValue("castLight", live.castLight.ToString(), true);
                    // An explicit color-controller link must be local to this original part.
                    // Do not accidentally link a dome light to the pod's color changer.
                    string colorChanger = live.colorChanger;
                    bool hasLocalColorChanger = !string.IsNullOrEmpty(colorChanger) && modules.Any(m =>
                        m.GetValue("name") == "ModuleColorChanger" && (m.GetValue("moduleID") ?? "colorChanger") == colorChanger);
                    if (hasLocalColorChanger && sources.Any(other => other != source && WeldConfigModules(other.Config).Any(m =>
                        m.GetValue("name") == "ModuleColorChanger" && (m.GetValue("moduleID") ?? "colorChanger") == colorChanger)))
                        throw new InvalidOperationException("Cannot weld light with ambiguous linked colorChanger ID '" + colorChanger + "'. Use distinct source controller IDs.");
                    definition.SetValue("colorChanger", hasLocalColorChanger ? colorChanger : "", true);
                    var renderers = source.Model.GetComponentsInChildren<MeshRenderer>(false)
                        .Where(r => r.enabled && r.GetComponentInParent<Part>() == source.Part).ToArray();
                    string renderer = live.lightMeshRendererName;
                    if (!renderers.Any(r => r.name == renderer)) renderer = renderers.FirstOrDefault()?.name;
                    if (!string.IsNullOrEmpty(renderer)) definition.SetValue("lightMeshRendererName", renderer, true);
                    // Use unique names across source parts, including nested LIGHT definitions.
                    foreach (ConfigNode node in new[] { definition }.Concat(definition.GetNodes("LIGHT")))
                        foreach (string field in new[] { "lightName", "lightMeshRendererName", "flareRendererName", "movementTransformName", "movementPitchTransformName", "movementRotateTransformName" })
                        {
                            string target = node.GetValue(field);
                            if (string.IsNullOrEmpty(target)) continue;
                            var matches = source.Model.GetComponentsInChildren<Transform>(false)
                                .Where(t => t.name == target && t.GetComponentInParent<Part>() == source.Part).ToArray();
                            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous light transform '" + target + "' on " + source.Part.partInfo.title);
                            if (matches.Length == 1 && !source.TransformNames.ContainsKey(target))
                                ReserveWeldAnimationTransformName(source, target, index, used);
                            else if (matches.Length == 0)
                            {
                                // Avoid accidentally binding an identically named transform on a different part.
                                string absent = "weld_missing_light_" + index + "_" + WeldAnimationToken(target);
                                while (!used.Add(absent)) absent += "_";
                                node.SetValue(field, absent, true);
                                Log.Info("[weld-light] source target not found: " + field + "=" + target + "; part=" + source.Part.partInfo.name);
                            }
                        }
                    // Explicit module IDs prevent independent light controls from sharing identity.
                    definition.SetValue("moduleID", "weld_light_" + index.ToString(CultureInfo.InvariantCulture) + "_" + Array.IndexOf(modules, light).ToString(CultureInfo.InvariantCulture), true);
                    source.MergedDefinitions.Add(light, definition);
                }
                foreach (ConfigNode bay in modules.Where(IsWeldCargoBay))
                {
                    if (!WeldBool(bay, "useBayContainer", false)) continue;
                    string name = bay.GetValue("bayContainerName");
                    var matches = source.Model.GetComponentsInChildren<Collider>(false).Where(c => c.enabled &&
                        c.GetComponentInParent<Part>() == source.Part && c.transform.name == name).ToArray();
                    if (matches.Length != 1 || matches[0].transform.GetComponents<Collider>().Length != 1 ||
                        source.Model.GetComponentsInChildren<Transform>(false).Count(t => t.name == name && t.GetComponentInParent<Part>() == source.Part) != 1)
                        throw new InvalidOperationException("Cannot weld cargo bay: missing or ambiguous active bayContainerName '" + name + "' on " + source.Part.partInfo.title);
                    source.WeldCargoContainers.Add(matches[0]);
                    ReserveWeldAnimationTransformName(source, name, index, used);
                }
            }
        }
        static void ReserveWeldAnimationTransformName(WeldSource source, string name, int index, HashSet<string> used)
        {
            // Caller reserves only path-unsafe names and named bay containers.
            string stem = "weld_anim_path_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(name);
            string renamed = stem;
            int suffix = 0;
            while (!used.Add(renamed)) renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            source.TransformNames[name] = renamed;
        }
        // Match the selected config module to the actual live controller. A model
        // replacement can rename the clip without changing the module's identity.
        // Never guess between multiple controllers or choose an arbitrary clip.
        static ModuleAnimateGeneric FindWeldLiveAnimationModule(WeldSource source, ConfigNode module)
        {
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleAnimateGeneric>().ToArray();
            var configs = WeldConfigModules(source.Config).Where(IsWeldAnimationModule).ToArray();
            string name = module.GetValue("animationName");
            string id = module.GetValue("moduleID") ?? "genericAnim";
            var exact = live.Where(m => m.animationName == name && m.moduleID == id).ToArray();
            if (exact.Length == 1) return exact[0];
            if (exact.Length > 1) return null;
            var byId = live.Where(m => m.moduleID == id).ToArray();
            if (byId.Length == 1 && configs.Count(m => (m.GetValue("moduleID") ?? "genericAnim") == id) == 1)
                return byId[0];
            if (live.Length == 1 && configs.Length == 1) return live[0];
            return null;
        }
        static ModuleLight FindWeldLiveLightModule(WeldSource source, ConfigNode module)
        {
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleLight>().ToArray();
            var configs = WeldConfigModules(source.Config).Where(IsWeldLightModule).ToArray();
            string name = module.GetValue("lightName") ?? "toggleableLight";
            string id = module.GetValue("moduleID") ?? "lightModule";
            var exact = live.Where(m => m.lightName == name && m.moduleID == id).ToArray();
            if (exact.Length == 1 && configs.Count(m => (m.GetValue("lightName") ?? "toggleableLight") == name && (m.GetValue("moduleID") ?? "lightModule") == id) == 1) return exact[0];
            var byId = live.Where(m => m.moduleID == id).ToArray();
            if (byId.Length == 1 && configs.Count(m => (m.GetValue("moduleID") ?? "lightModule") == id) == 1) return byId[0];
            return live.Length == 1 && configs.Length == 1 ? live[0] : null;
        }
        static bool WeldAnimationRootIsUsable(WeldSource source, Animation animation)
        {
            if (animation == null || !animation.gameObject.activeInHierarchy ||
                animation.GetComponentInParent<Part>() != source.Part) return false;
            Transform root = animation.transform;
            return root == source.Model || root.IsChildOf(source.Model) || source.Model.IsChildOf(root);
        }
        static bool WeldClipUsable(AnimationClip clip)
        {
            // These clips are already registered on a legacy Animation component.
            // SampleAnimation is also usable for imported clips with legacy=false;
            // the exported MU contains newly reconstructed legacy transform curves.
            return clip != null && clip.length > 0 && !float.IsNaN(clip.length) && !float.IsInfinity(clip.length);
        }
        static AnimationClip FindWeldRegisteredClip(Animation animation, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            AnimationClip clip = animation.GetClip(name);
            if (WeldClipUsable(clip)) return clip;
            var aliases = new List<AnimationClip>();
            foreach (AnimationState state in animation)
                if (state != null && WeldClipUsable(state.clip) && (state.name == name || state.clip.name == name) && !aliases.Contains(state.clip))
                    aliases.Add(state.clip);
            return aliases.Count == 1 ? aliases[0] : null;
        }
        static List<WeldAnimationBinding> ResolveWeldAnimationBindings(WeldSource source, ConfigNode module, out string actualName, string field = "animationName")
        {
            string requested = module.GetValue(field);
            actualName = requested;
            var bindings = new List<WeldAnimationBinding>();
            ModuleAnimateGeneric live = IsWeldAnimationModule(module) ? FindWeldLiveAnimationModule(source, module) : null;
            ModuleLight light = IsWeldLightModule(module) ? FindWeldLiveLightModule(source, module) : null;
            if (light != null) actualName = light.animationName;
            Animation controller = null;
            AnimationClip controllerClip = null;
            if (live != null)
            {
                if (!string.IsNullOrEmpty(live.animationName)) actualName = live.animationName;
                try
                {
                    controller = live.GetAnimation();
                    AnimationState state = live.GetState();
                    if (WeldAnimationRootIsUsable(source, controller) && state != null && WeldClipUsable(state.clip))
                    {
                        controllerClip = state.clip;
                        // AnimationState.name is the registered playback key, which
                        // can differ from both the config name and clip asset name.
                        if (!string.IsNullOrEmpty(state.name)) actualName = state.name;
                    }
                }
                catch (Exception ex)
                {
                    Log.Info("[weld-animation] live controller lookup failed: " + ex.Message);
                }
            }
            // Stock lookup plus the owned hierarchy: a controller can be on the
            // part root rather than below model. Inspect inactive objects for
            // diagnostics, but never export inactive variant geometry.
            var candidates = new List<Animation>();
            if (controller != null) candidates.Add(controller);
            try
            {
                Animation[] stock = source.Part.FindModelAnimators(actualName);
                if (stock != null) candidates.AddRange(stock);
            }
            catch (Exception ex) { Log.Info("[weld-animation] stock lookup failed: " + ex.Message); }
            candidates.AddRange(source.Part.GetComponentsInChildren<Animation>(true));
            foreach (Animation animation in candidates.Where(a => a != null).Distinct())
            {
                Transform owner = animation.transform;
                while (owner != null && owner.GetComponent<Part>() == null) owner = owner.parent;
                if (owner != source.Part.transform) continue;
                AnimationClip clip = animation == controller && controllerClip != null ? controllerClip : FindWeldRegisteredClip(animation, actualName);
                bool usableRoot = WeldAnimationRootIsUsable(source, animation);
                if (usableRoot && WeldClipUsable(clip))
                    bindings.Add(new WeldAnimationBinding { Source = source, Animation = animation, Clip = clip });
                else if (bindings.Count == 0)
                {
                    var names = new List<string>();
                    foreach (AnimationState state in animation)
                        if (state != null) names.Add(state.name + " -> " + (state.clip == null ? "<null>" : state.clip.name));
                    if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] inspected part=" + source.Part.partInfo.name + "; root=" + animation.transform.name +
                        "; active=" + animation.gameObject.activeInHierarchy + "; usableRoot=" + usableRoot + "; states=" + string.Join(", ", names.ToArray()));
                }
            }
            if (light != null && bindings.Count != 0)
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in bindings)
                {
                    var registered = new List<string>();
                    foreach (AnimationState state in binding.Animation)
                        if (state != null && state.clip == binding.Clip) registered.Add(state.name);
                    if (registered.Contains(actualName)) keys.Add(actualName);
                    else if (registered.Count == 1) keys.Add(registered[0]);
                    else throw new InvalidOperationException("Ambiguous registered light animation on " + source.Part.partInfo.title);
                }
                if (keys.Count != 1) throw new InvalidOperationException("Conflicting registered light animation names on " + source.Part.partInfo.title);
                actualName = keys.First();
            }
            if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] resolve part=" + source.Part.partInfo.name + "; configured=" + requested +
                "; live=" + (light != null ? light.animationName : (live == null ? "<unmatched>" : live.animationName)) + "; resolved=" + actualName + "; bindings=" + bindings.Count);
            foreach (var binding in bindings)
                if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] resolved clip=" + binding.Clip.name + "; root=" + binding.Animation.transform.name +
                    "; legacy=" + binding.Clip.legacy + "; duration=" + binding.Clip.length);
            return bindings;
        }
        // Never invent an emissive target from an arbitrary renderer. Only a named
        // source lens with one supported material and no source color controller
        // may receive the missing-animation fallback.
        static void PlanWeldLightEmissionFallback(WeldSource source, ConfigNode module, ConfigNode definition)
        {
            if (!WeldBool(definition, "castLight", true) || !string.IsNullOrEmpty(definition.GetValue("colorChanger"))) return;
            ModuleLight live = FindWeldLiveLightModule(source, module);
            string target = live == null ? null : live.lightMeshRendererName;
            if (string.IsNullOrEmpty(target) || target != definition.GetValue("lightMeshRendererName")) return;
            var matches = source.Model.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled &&
                r.name == target && r.GetComponentInParent<Part>() == source.Part).ToArray();
            if (matches.Length != 1) return;
            Material[] slots = matches[0].sharedMaterials;
            if (slots.Length != 1 || slots[0] == null || !slots[0].HasProperty("_EmissiveColor")) return;
            if (WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleColorChanger" &&
                WeldColorRenderers(source, m).Any(r => r == matches[0]))) return;
            string id = definition.GetValue("moduleID");
            if (string.IsNullOrEmpty(id)) return;
            source.LightEmissionFallbackIds.Add(id);
            Log.Info("[weld-light] planned missing-animation emissive fallback; moduleID=" + id + "; lens=" + target);
        }
        static bool SetWeldLightEmissionFallback(ConfigNode cfg, ConfigNode marker, List<WeldSource> sources, bool removeFunctionality)
        {
            var planned = new HashSet<string>(sources.SelectMany(s => s.LightEmissionFallbackIds), StringComparer.Ordinal);
            string value = removeFunctionality ? "" : string.Join(",", WeldConfigModules(cfg).Where(m => IsWeldLightModule(m) &&
                planned.Contains(m.GetValue("moduleID")) && string.IsNullOrEmpty(m.GetValue("animationName")) &&
                string.IsNullOrEmpty(m.GetValue("colorChanger")) && WeldBool(m, "useAutoDim", false) &&
                !WeldBool(m, "useAnimationDim", false) && WeldBool(m, "castLight", true))
                .Select(m => m.GetValue("moduleID")).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray());
            string[] prior = marker.GetValues("lightEmissionFallback");
            if (value.Length == 0 && prior.Length == 0 || prior.Length == 1 && prior[0] == value) return false;
            while (marker.HasValue("lightEmissionFallback")) marker.RemoveValue("lightEmissionFallback");
            if (value.Length != 0) marker.AddValue("lightEmissionFallback", value);
            return true;
        }
        // ModuleAnimationGroup (e.g. stock drills) controls two independent clips.
        // Keep one controller definition per source module, but plan each clip
        // separately in the same global namespace as every other welded clip.
        static void PlanWeldGroupAnimations(WeldSource source, ConfigNode module,
            List<WeldAnimationGroup> groups, HashSet<string> localNames, HashSet<string> resolvedNames)
        {
            var loaded = WeldConfigModules(source.Part.partInfo.partConfig).Where(IsWeldAnimationGroup).ToArray();
            var configured = WeldConfigModules(source.Config).Where(IsWeldAnimationGroup).ToArray();
            var matching = loaded.Where(m => WeldGroupAnimationFields.All(field =>
                (m.GetValue(field) ?? "") == (module.GetValue(field) ?? ""))).ToArray();
            ConfigNode effective = matching.Length == 1 ? matching[0] :
                loaded.Length == 1 && configured.Length == 1 ? loaded[0] : null;
            if (effective == null)
                throw new InvalidOperationException("Cannot match ModuleAnimationGroup on " + source.Part.partInfo.title +
                    ". Try After ModuleManager patches.");
            ConfigNode definition = Copy(module);
            foreach (string field in WeldGroupAnimationFields)
            {
                string originalName = effective.GetValue(field) ?? "";
                if (effective.GetValues(field).Length > 1)
                    throw new InvalidOperationException("Duplicate " + field + " on " + source.Part.partInfo.title);
                while (definition.HasValue(field)) definition.RemoveValue(field);
                definition.AddValue(field, originalName);
                if (string.IsNullOrEmpty(originalName)) continue; // optional clip
                if (!localNames.Add(originalName))
                    throw new InvalidOperationException("Duplicate controller animation '" + originalName + "' on " + source.Part.partInfo.title);
                string actualName;
                var bindings = ResolveWeldAnimationBindings(source, effective, out actualName, field);
                if (bindings.Count == 0 || !resolvedNames.Add(actualName))
                    throw new InvalidOperationException("Cannot weld " + field + " '" + originalName + "' on " + source.Part.partInfo.title +
                        ": missing or ambiguous live animation. See [weld-animation] in KSP.log.");
                float duration = bindings.Max(b => b.Clip.length);
                WrapMode wrap = bindings[0].Clip.wrapMode;
                if (bindings.Any(b => Mathf.Abs(b.Clip.length - duration) > 0.0001f || b.Clip.wrapMode != wrap))
                    throw new InvalidOperationException("Incompatible animation durations or wrap modes for '" + originalName + "' on " + source.Part.partInfo.title);
                var group = new WeldAnimationGroup { Source = source, Module = module, Name = actualName,
                    OriginalName = originalName, ConfigField = field, Duration = duration, Wrap = wrap };
                group.Bindings.AddRange(bindings);
                groups.Add(group);
                source.OwnedAnimationGroups.Add(group);
            }
            source.MergedDefinitions.Add(module, definition);
            source.GeneralModuleCopies.Add(module, 1);
        }
        static void PlanWeldSkinnedMeshes(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var owned = sources.ToDictionary(source => source, source => source.Model.GetComponentsInChildren<Transform>(false)
                .Where(t => t.GetComponentInParent<Part>() == source.Part).ToArray());
            var used = new HashSet<string>(owned.Values.SelectMany(ts => ts).Select(t => t.name)
                .Concat(sources.SelectMany(source => source.TransformNames.Values))
                .Concat(sources.SelectMany(source => source.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((source, index) => WeldWrapperName(source, index))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                if (source.OwnedAnimationGroups.Count == 0) continue;
                foreach (SkinnedMeshRenderer skin in source.Model.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (!skin.enabled || skin.GetComponentInParent<Part>() != source.Part) continue;
                    Mesh mesh = skin.sharedMesh;
                    Transform[] bones = skin.bones;
                    if (mesh == null || !mesh.isReadable || bones.Length == 0 || mesh.blendShapeCount != 0 ||
                        mesh.bindposes.Length != bones.Length || mesh.boneWeights.Length != mesh.vertexCount)
                        throw new InvalidOperationException("Cannot preserve skinned animation: invalid or unsupported skin data on " + source.Part.partInfo.title + "/" + skin.name);
                    foreach (Transform bone in bones)
                    {
                        if (bone == null || !owned[source].Contains(bone))
                            throw new InvalidOperationException("Cannot preserve skinned animation: missing, inactive or foreign bone on " + source.Part.partInfo.title);
                        if (owned[source].Count(t => t.name == bone.name) != 1)
                            throw new InvalidOperationException("Cannot preserve skinned animation: ambiguous bone name '" + bone.name + "' on " + source.Part.partInfo.title);
                        string mapped;
                        if (!source.TransformNames.TryGetValue(bone.name, out mapped))
                        {
                            string stem = "weld_bone_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(bone.name);
                            mapped = stem;
                            int suffix = 0;
                            while (!used.Add(mapped)) mapped = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                            source.TransformNames.Add(bone.name, mapped);
                        }
                        if (owned.Sum(pair => pair.Value.Count(t => WeldExportTransformName(pair.Key, t) == mapped)) != 1)
                            throw new InvalidOperationException("Cannot preserve skinned animation: nonunique exported bone '" + mapped + "'.");
                    }
                    source.PreservedWeldSkins.Add(skin);
                }
            }
        }
        static void PlanWeldAnimations(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var groups = new List<WeldAnimationGroup>();
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                var localNames = new HashSet<string>(StringComparer.Ordinal);
                var resolvedNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(m => IsWeldAnimationController(m) || IsWeldNonTrackingSolar(m) || IsWeldAnimationGroup(m)))
                {
                    if (IsWeldAnimationGroup(module))
                    {
                        if (RetainWeldConfigModule(source, module))
                            PlanWeldGroupAnimations(source, module, groups, localNames, resolvedNames);
                        continue;
                    }
                    if (!RetainWeldConfigModule(source, module)) continue;
                    // Each RCS controller gets a separate exported clip even when
                    // multiple controllers on this part reference the same source clip.
                    bool isRcs = IsAnimatedWeldRcs(module);
                    bool isLight = IsWeldLightModule(module);
                    bool isSolar = IsWeldNonTrackingSolar(module);
                    ConfigNode animationConfig = isSolar ? source.MergedDefinitions[module] : module;
                    string originalName = animationConfig.GetValue("animationName");
                    if (isSolar && string.IsNullOrEmpty(originalName)) continue;
                    if (!isRcs && !isLight && (string.IsNullOrEmpty(originalName) || !localNames.Add(originalName)))
                        throw new InvalidOperationException("Missing or duplicate controller animationName on " + source.Part.partInfo.title);
                    string actualName;
                    var bindings = ResolveWeldAnimationBindings(source, animationConfig, out actualName);
                    ConfigNode definition = isLight || isSolar ? source.MergedDefinitions[module] : Copy(module);
                    if (isLight && bindings.Count == 0)
                    {
                        // ModuleLight can retain a legacy animation name and dim flag
                        // even when its loaded model has no such Animation clip.
                        // Keep the light controller and use stock automatic dimming
                        // instead of inventing a clip or rejecting the entire weld.
                        bool animationDim = WeldBool(definition, "useAnimationDim", false);
                        bool autoDim = animationDim || WeldBool(definition, "useAutoDim", false);
                        while (definition.HasValue("animationName")) definition.RemoveValue("animationName");
                        definition.AddValue("animationName", "");
                        while (definition.HasValue("useAnimationDim")) definition.RemoveValue("useAnimationDim");
                        definition.AddValue("useAnimationDim", "False");
                        while (definition.HasValue("useAutoDim")) definition.RemoveValue("useAutoDim");
                        definition.AddValue("useAutoDim", autoDim.ToString());
                        if (animationDim && autoDim) PlanWeldLightEmissionFallback(source, module, definition);
                        Log.Info("[weld-light] no usable animation; using non-animation light control: part=" +
                            source.Part.partInfo.name + "; configured=" + originalName + "; resolved=" + actualName +
                            "; previousAnimationDim=" + animationDim + "; useAnimationDim=False; useAutoDim=" + autoDim);
                        continue;
                    }
                    if (bindings.Count == 0)
                        throw new InvalidOperationException("Cannot weld animation '" + originalName + "' on " + source.Part.partInfo.title +
                            ": no usable live legacy Animation clip (resolved name '" + actualName + "'). See [weld-animation] in KSP.log; check the config source or choose a static weld.");
                    if (!isRcs && !resolvedNames.Add(actualName))
                        throw new InvalidOperationException("Multiple animation modules resolve to '" + actualName + "' on " + source.Part.partInfo.title);
                    float duration = bindings.Max(b => b.Clip.length);
                    WrapMode wrap = bindings[0].Clip.wrapMode;
                    if (bindings.Any(b => Mathf.Abs(b.Clip.length - duration) > 0.0001f || b.Clip.wrapMode != wrap))
                        throw new InvalidOperationException("Animation '" + originalName + "' has incompatible durations or wrap modes on " + source.Part.partInfo.title);
                    while (definition.HasValue("animationName")) definition.RemoveValue("animationName");
                    definition.AddValue("animationName", actualName);
                    // A crew-changing airlock cannot distinguish occupants of another
                    // source cabin once both are one Part. Keep the PART capacity fixed.
                    if (IsWeldAnimationModule(module) && ConfigNumber(module, "CrewCapacity", 0) > 0 &&
                        sources.Any(other => other != source && !HasWeldSeparator(other.Part) && other.Part.CrewCapacity > 0))
                    {
                        while (definition.HasValue("CrewCapacity")) definition.RemoveValue("CrewCapacity");
                        definition.AddValue("CrewCapacity", "0");
                        source.FixedAirlockCrewModules.Add(module);
                        Log.Info("[weld-airlock] disabled dynamic crew capacity on " + source.Part.partInfo.name);
                    }
                    // Preserve remaining controller restrictions.
                    string restricted = module.GetValue("restrictedNode");
                    if (!string.IsNullOrEmpty(restricted))
                    {
                        string mapped = RemapWeldNodeName(restricted, source.AttachmentNodeNames);
                        if (mapped == restricted) mapped = ""; // original node was consumed
                        definition.SetValue("restrictedNode", mapped, true);
                    }
                    // Do not merge controllers from different source parts, even
                    // when their clip names, durations and settings are identical.
                    var group = new WeldAnimationGroup { Source = source, Module = module, Name = actualName,
                        OriginalName = originalName, Duration = duration, Wrap = wrap };
                    groups.Add(group);
                    if (!isRcs && !isLight && !isSolar) definition.SetValue("layer", groups.Count.ToString(CultureInfo.InvariantCulture), true);
                    if (!isLight && !isSolar) source.MergedDefinitions.Add(module, definition);
                    if (!isRcs) source.GeneralModuleCopies.Add(module, 1);
                    source.OwnedAnimationGroups.Add(group);
                    if (!isRcs) source.AnimationProviders.Add(module, group);
                    group.Bindings.AddRange(bindings);
                }
            }
            // Number every occurrence of a duplicate registered name, including
            // the first. Reserve all original names to avoid stealing e.g. Doors_1
            // from an independent clip. Allocation follows source/module order.
            var nameCounts = groups.GroupBy(g => g.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var reservedNames = new HashSet<string>(nameCounts.Keys, StringComparer.Ordinal);
            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            var nextSuffix = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (WeldAnimationGroup group in groups)
            {
                string name = group.Name;
                bool duplicate = nameCounts[name] > 1;
                int duplicateNumber = 0;
                bool safe = !string.IsNullOrWhiteSpace(name) && name == name.Trim() &&
                    name.IndexOfAny(new[] { '\r', '\n', '{', '}', '#' }) < 0 && !name.Contains("//");
                if (safe && nameCounts[name] == 1)
                {
                    usedNames.Add(name);
                }
                else
                {
                    string stem = safe ? name : WeldAnimationToken(name);
                    if (string.IsNullOrEmpty(stem)) stem = "animation";
                    int suffix;
                    nextSuffix.TryGetValue(stem, out suffix);
                    do
                    {
                        name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    }
                    while (reservedNames.Contains(name) || !usedNames.Add(name));
                    nextSuffix[stem] = suffix;
                    if (duplicate) duplicateNumber = suffix;
                }
                group.Name = name;
                ConfigNode definition = group.Source.MergedDefinitions[group.Module];
                // Remove duplicate values, including from original config files.
                if (IsWeldAnimationGroup(group.Module))
                {
                    while (definition.HasValue(group.ConfigField)) definition.RemoveValue(group.ConfigField);
                    definition.AddValue(group.ConfigField, group.Name);
                }
                else
                {
                    while (definition.HasValue("animationName")) definition.RemoveValue("animationName");
                    definition.AddValue("animationName", group.Name);
                }
                if (duplicateNumber > 0)
                    NumberWeldAnimationActions(group, definition, duplicateNumber);
                if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] final binding: configured=" + group.OriginalName +
                    "; exported=" + group.Name + "; " + group.ConfigField + "=" + definition.GetValue(group.ConfigField));
            }
            // Retain the first scalar ID for compatibility; disambiguate later
            // controllers sharing that ID (including the stock implicit default).
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var reserved = new HashSet<string>(groups.Select(g => g.Module.GetValue("moduleID") ?? "genericAnim"), StringComparer.Ordinal);
            foreach (WeldAnimationGroup group in groups)
            {
                if (IsAnimatedWeldRcs(group.Module)) continue;
                if (IsWeldLightModule(group.Module) || IsWeldNonTrackingSolar(group.Module) || IsWeldAnimationGroup(group.Module)) continue;
                string id = group.Module.GetValue("moduleID") ?? "genericAnim";
                if (ids.Add(id)) continue;
                string unique = group.Name;
                while (reserved.Contains(unique) || !ids.Add(unique)) unique += "_";
                group.Source.MergedDefinitions[group.Module].SetValue("moduleID", unique, true);
            }
        }
        // Use the same number as the MU clip suffix for PAW events and action groups.
        // Resolve localization before appending the suffix; a modified #autoLOC key
        // would not be recognized by the stock module.
        static void NumberWeldAnimationActions(WeldAnimationGroup group, ConfigNode definition, int number)
        {
            if (!IsWeldAnimationModule(group.Module)) return;
            ModuleAnimateGeneric live = FindWeldLiveAnimationModule(group.Source, group.Module);
            string suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
            foreach (string field in new[] { "startEventGUIName", "endEventGUIName", "actionGUIName" })
            {
                string label = definition.GetValue(field);
                if (label == null && live != null)
                    label = field == "startEventGUIName" ? live.startEventGUIName :
                        field == "endEventGUIName" ? live.endEventGUIName : live.actionGUIName;
                // Stock ModuleAnimateGeneric defaults all three fields to this key.
                if (string.IsNullOrWhiteSpace(label)) label = "#autoLOC_6001354";
                label = ResolveDisplayText(label);
                if (string.IsNullOrWhiteSpace(label) || label == "#autoLOC_6001354") label = "Toggle";
                while (definition.HasValue(field)) definition.RemoveValue(field);
                definition.AddValue(field, LocalizationValue(label + suffix));
            }
        }
        // A cargo bay has a spatial shielding volume. Keep one MODULE per bay
        // and point it to the independently retained source animation controller.
        static void PlanWeldCargoBays(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var finalIndices = new Dictionary<WeldAnimationGroup, int>();
            int index = 0;
            foreach (WeldSource source in sources)
                foreach (ConfigNode module in WeldConfigModules(source.Config))
                {
                    if (!RetainWeldConfigModule(source, module)) continue;
                    WeldAnimationGroup group;
                    if (source.AnimationProviders.TryGetValue(module, out group)) finalIndices.Add(group, index);
                    ++index;
                }
            foreach (WeldSource source in sources)
            {
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                foreach (ConfigNode bay in modules.Where(IsWeldCargoBay))
                {
                    int localIndex, finalIndex;
                    WeldAnimationGroup group;
                    if (!int.TryParse(bay.GetValue("DeployModuleIndex") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out localIndex) ||
                        localIndex < 0 || localIndex >= modules.Length ||
                        !source.AnimationProviders.TryGetValue(modules[localIndex], out group) || !finalIndices.TryGetValue(group, out finalIndex))
                        throw new InvalidOperationException("Cannot weld cargo bay on " + source.Part.partInfo.title +
                            ": DeployModuleIndex does not reference a retained ModuleAnimateGeneric. Check the config source or choose a static weld.");
                    ConfigNode definition = Copy(bay);
                    definition.SetValue("DeployModuleIndex", finalIndex.ToString(CultureInfo.InvariantCulture), true);
                    Vector3 center = Vector3.zero;
                    if (bay.HasValue("lookupCenter") && !B9PartSwitchSupport.TryReadNodeVector(bay.GetValue("lookupCenter"), out center))
                        throw new InvalidOperationException("Invalid cargo bay lookupCenter on " + source.Part.partInfo.title);
                    // Source coordinates are part-local; move and rotate the
                    // center into the welded reference part's coordinate frame.
                    definition.SetValue("lookupCenter", Vector(WeldPoint(source, center)), true);
                    foreach (string field in new[] { "nodeInnerAftID", "nodeInnerForeID", "nodeOuterAftID", "nodeOuterForeID" })
                    {
                        string old = bay.GetValue(field);
                        if (string.IsNullOrEmpty(old)) continue;
                        string mapped = RemapWeldNodeName(old, source.AttachmentNodeNames);
                        definition.SetValue(field, mapped == old ? "" : mapped, true);
                    }
                    string container;
                    if (bay.HasValue("bayContainerName") && source.TransformNames.TryGetValue(bay.GetValue("bayContainerName"), out container))
                        definition.SetValue("bayContainerName", container, true);
                    source.MergedDefinitions.Add(bay, definition);
                    source.CargoAnimationProviders.Add(bay, group);
                }
            }
        }
        static bool IsWeldDockingNode(ConfigNode module)
        { return module.GetValue("name") == "ModuleDockingNode"; }

        // Resolve source-local absolute indices against the unfiltered selected config,
        // then carry the canonical exported animation name rather than a stale index.
        static void PlanWeldDockingAnimations(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            foreach (WeldSource source in sources)
            {
                var original = source.OriginalModuleSlots;
                var originalDocks = original.Where(IsWeldDockingNode).ToArray();
                var docks = WeldConfigModules(source.Config).Where(IsWeldDockingNode).ToArray();
                var animations = WeldConfigModules(source.Config).Where(IsWeldAnimationModule).ToArray();
                for (int i = 0; i < docks.Length; ++i)
                {
                    ConfigNode dock = docks[i];
                    if (!RetainWeldConfigModule(source, dock) || !dock.HasValue("deployAnimationController")) continue;
                    int local;
                    if (docks.Length != originalDocks.Length || dock.GetValues("deployAnimationController").Length != 1 ||
                        !int.TryParse(originalDocks[i].GetValue("deployAnimationController"), NumberStyles.Integer, CultureInfo.InvariantCulture, out local))
                        throw new InvalidOperationException("Cannot resolve docking deployAnimationController on " + source.Part.partInfo.title + ". Check the config source.");
                    if (local == -1) continue; // stock no-controller sentinel
                    if (local < 0 || local >= original.Length || !IsWeldAnimationModule(original[local]))
                        throw new InvalidOperationException("Docking deployAnimationController on " + source.Part.partInfo.title +
                            " does not reference a source ModuleAnimateGeneric. Check the config source.");
                    int ordinal = original.Take(local).Count(IsWeldAnimationModule);
                    WeldAnimationGroup group;
                    if (animations.Length != original.Count(IsWeldAnimationModule) || ordinal >= animations.Length ||
                        !RetainWeldConfigModule(source, animations[ordinal]) ||
                        !source.AnimationProviders.TryGetValue(animations[ordinal], out group))
                        throw new InvalidOperationException("Cannot retain docking deployment animation on " + source.Part.partInfo.title + ". Check the config source.");
                    source.DockingAnimationProviders.Add(dock, group.Name);
                }
            }
        }

        // Use final MODULE order, after all consolidation, omission and saved fuel edits.
        // In an edited preview validate rather than silently changing the user's binding.
        static void ResolveWeldDockingIndices(ConfigNode cfg, List<WeldSource> sources, bool validateOnly)
        {
            var modules = WeldConfigModules(cfg).ToArray();
            var docks = modules.Where(IsWeldDockingNode).ToArray();
            var planned = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldDockingNode(m) && RetainWeldConfigModule(source, m))
                .Select(m => new { Source = source, Module = m })).ToArray();
            if (docks.Length != planned.Length)
                throw new InvalidOperationException("Weld docking definitions were added or removed. Reset to generated docking bindings.");
            for (int i = 0; i < docks.Length; ++i)
            {
                string clip;
                if (!planned[i].Source.DockingAnimationProviders.TryGetValue(planned[i].Module, out clip))
                {
                    // Preserve absent and explicit -1 values; do not create a controller.
                    if (validateOnly && !docks[i].GetValues("deployAnimationController").SequenceEqual(planned[i].Module.GetValues("deployAnimationController")))
                        throw new InvalidOperationException("Docking deployAnimationController was changed in the config preview. Reset to generated docking bindings.");
                    continue;
                }
                var matches = Enumerable.Range(0, modules.Length).Where(j => IsWeldAnimationModule(modules[j]) &&
                    modules[j].GetValue("animationName") == clip).ToArray();
                if (matches.Length != 1)
                    throw new InvalidOperationException("Cannot uniquely resolve welded docking animation '" + clip + "'.");
                string index = matches[0].ToString(CultureInfo.InvariantCulture);
                if (validateOnly)
                {
                    if (docks[i].GetValues("deployAnimationController").Length != 1 || docks[i].GetValue("deployAnimationController") != index)
                        throw new InvalidOperationException("Docking deployAnimationController no longer points to '" + clip + "'. Reset to generated module order or correct the index.");
                }
                else
                {
                    while (docks[i].HasValue("deployAnimationController")) docks[i].RemoveValue("deployAnimationController");
                    docks[i].AddValue("deployAnimationController", index);
                    Log.Info("[weld-docking] animation=" + clip + "; deployAnimationController=" + index);
                }
            }
        }

        static void ValidateWeldAnimationConfig(string text, List<WeldSource> sources, bool removeFunctionality = false)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ConfigNode[] modules = WeldConfigModules(cfg).ToArray();
            var expected = new HashSet<string>(sources.SelectMany(s => s.OwnedAnimationGroups).Select(g => g.Name), StringComparer.Ordinal);
            var controllers = modules.Where(HasWeldAnimationName).ToArray();
            var actual = modules.SelectMany(WeldConfiguredAnimationNames).ToArray();
            if (controllers.Any(m => m.GetValues("animationName").Length != 1) ||
                actual.Length != expected.Count || !expected.SetEquals(actual))
                throw new InvalidOperationException("Weld animation names were changed or removed in the config preview. Reset to generated animation bindings.");
            // Check each pair, not just the global name set: swapping the running
            // and deploy clips or binding one drill to another must be rejected.
            if (!removeFunctionality) ResolveWeldDockingIndices(cfg, sources, true);
            foreach (WeldSource source in sources)
                foreach (ConfigNode airlock in source.FixedAirlockCrewModules)
                {
                    string clip = source.AnimationProviders[airlock].Name;
                    var matches = modules.Where(m => IsWeldAnimationModule(m) && m.GetValue("animationName") == clip).ToArray();
                    if (matches.Length != 1 || matches[0].GetValues("CrewCapacity").Length != 1 ||
                        matches[0].GetValue("CrewCapacity") != "0")
                        throw new InvalidOperationException("Weld airlock dynamic crew capacity must remain zero for '" + clip + "'. Reset to generated airlock bindings.");
                }
            var animationGroups = modules.Where(IsWeldAnimationGroup).ToArray();
            var expectedGroups = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldAnimationGroup(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => source.MergedDefinitions[m])).ToArray();
            if (animationGroups.Length != expectedGroups.Length || animationGroups.Where((m, i) =>
                WeldGroupAnimationFields.Any(field => m.GetValues(field).Length > 1 ||
                    (m.GetValue(field) ?? "") != (expectedGroups[i].GetValue(field) ?? ""))).Any())
                throw new InvalidOperationException("Weld animation group bindings were changed in the config preview. Reset to generated deployment and running animations.");
            var solar = modules.Where(IsWeldNonTrackingSolar).ToArray();
            var expectedSolar = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldNonTrackingSolar(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => CopyWeldEngineModule(source, m))).ToArray();
            if (solar.Length != expectedSolar.Length || solar.Where((m, i) =>
                new[] { "animationName", "pivotName", "raycastTransformName", "secondaryTransformName" }.Any(field =>
                    m.GetValues(field).Length > 1 || (m.GetValue(field) ?? "") != (expectedSolar[i].GetValue(field) ?? ""))).Any())
                throw new InvalidOperationException("Weld solar panel bindings were changed in the config preview. Reset to generated solar panel bindings.");
            var controlSurfaces = modules.Where(IsWeldControlSurface).ToArray();
            var expectedControlSurfaces = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldControlSurface(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => CopyWeldEngineModule(source, m))).ToArray();
            if (controlSurfaces.Length != expectedControlSurfaces.Length || controlSurfaces.Where((m, i) =>
                new[] { "name", "transformName", "weldFrameName", "weldLiftPointName", "weldPressurePointName" }.Any(field =>
                    m.GetValues(field).Length != 1 || m.GetValue(field) != expectedControlSurfaces[i].GetValue(field))).Any())
                throw new InvalidOperationException("Weld control surface bindings were changed in the config preview. Reset to generated control surface bindings.");
            var seats = modules.Where(IsWeldKerbalSeat).ToArray();
            var expectedSeats = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldKerbalSeat(m) && source.MergedDefinitions.ContainsKey(m))
                .Select(m => CopyWeldEngineModule(source, m).GetValue("seatPivotName"))).ToArray();
            var seatNames = new HashSet<string>(seats.Select(m => m.GetValue("seatPivotName")), StringComparer.Ordinal);
            if (seats.Length != expectedSeats.Length || seatNames.Count != seats.Length ||
                seats.Any(m => m.GetValues("name").Length != 1 || m.GetValues("seatPivotName").Length != 1 || string.IsNullOrEmpty(m.GetValue("seatPivotName"))) ||
                !seatNames.SetEquals(expectedSeats))
                throw new InvalidOperationException("Weld KerbalSeat bindings were changed in the config preview. Reset to generated seat pivots.");
            var bays = modules.Where(IsWeldCargoBay).ToArray();
            var providers = sources.SelectMany(s => WeldConfigModules(s.Config).Where(m => s.CargoAnimationProviders.ContainsKey(m))
                .Select(m => s.CargoAnimationProviders[m].Name)).ToArray();
            if (bays.Length != providers.Length)
                throw new InvalidOperationException("Weld cargo bay definitions were added or removed in the config preview. Reset to generated cargo bay bindings.");
            for (int i = 0; i < bays.Length; ++i)
            {
                int provider;
                if (!int.TryParse(bays[i].GetValue("DeployModuleIndex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out provider) ||
                    provider < 0 || provider >= modules.Length || !IsWeldAnimationModule(modules[provider]) ||
                    modules[provider].GetValue("animationName") != providers[i])
                    throw new InvalidOperationException("Cargo bay DeployModuleIndex no longer refers to its welded animation. Reset to generated module order or correct the index.");
            }
        }
        // Check the native loader's registered state keys, not just the clip asset
        // names or the strings that were written into the MU file. Inactive model
        // prefabs are expected at this stage; ownership still matters on vessels.
        internal static bool CheckWeldLoadedAnimationNames(GameObject root, IEnumerable<string> expected,
            string phase, Part owner = null)
        {
            var names = expected.Distinct(StringComparer.Ordinal).ToArray();
            if (names.Length == 0) return true;
            if (root == null) return false;
            var states = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
            {
                if (owner != null)
                {
                    Transform t = animation.transform;
                    while (t != null && t.GetComponent<Part>() == null) t = t.parent;
                    if (t != owner.transform) continue;
                }
                foreach (AnimationState state in animation)
                {
                    if (state == null || state.clip == null || string.IsNullOrEmpty(state.name)) continue;
                    states.Add(animation.transform.name + ":" + state.name + " -> " + state.clip.name);
                    int count;
                    counts.TryGetValue(state.name, out count);
                    counts[state.name] = count + 1;
                }
            }
            bool valid = true;
            foreach (string name in names)
            {
                int count = 0;
                if (!string.IsNullOrEmpty(name)) counts.TryGetValue(name, out count);
                if (count != 1) valid = false;
                ScaleDebug.RestoreWarning("[weld-animation] " + phase + "; animationName=" + name +
                    "; registeredStates=" + count + "; available=" + string.Join(", ", states.ToArray()));
            }
            return valid;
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
        static Vector3 WeldPoint(WeldSource source, Vector3 point) { return source.Position + source.Rotation * point; }
        static bool InternalNode(AttachNode node, HashSet<Part> selected)
        { return node != null && node.attachedPart != null && selected.Contains(node.attachedPart); }
        static string WeldStackNodeId(int sourceIndex, int nodeIndex, AttachNode node)
        {
            // KSP parses node_stack_<id> at underscores; p0_0_bottom loads as p0.
            // Keep the entire generated ID in a single token, even for source IDs with underscores.
            string id = Regex.Replace(node.id ?? "node", "[^A-Za-z0-9]+", "");
            return "p" + sourceIndex.ToString(CultureInfo.InvariantCulture) + "n" +
                nodeIndex.ToString(CultureInfo.InvariantCulture) + "x" + id;
        }
        static void PlanWeldAttachmentNodes(List<WeldSource> sources)
        {
            var selected = new HashSet<Part>(sources.Select(s => s.Part));
            for (int i = 0; i < sources.Count; ++i)
            {
                WeldSource source = sources[i];
                int ordinal = 0;
                if (source.CompoundVisualOnly) continue;
                foreach (AttachNode node in source.Part.attachNodes)
                {
                    if (node == null || node == source.Part.srfAttachNode || InternalNode(node, selected)) continue;
                    string renamed = WeldStackNodeId(i, ordinal++, node);
                    // Ambiguous duplicate IDs use the first exported node, matching normal lookup order.
                    if (node.id != null && !source.AttachmentNodeNames.ContainsKey(node.id))
                        source.AttachmentNodeNames.Add(node.id, renamed);
                }
            }
        }
        static bool IsWeldNodeReference(string field)
        {
            return field == "bodyLiftOnlyAttachName" || field == "attachNodeName";
        }
        static string RemapWeldNodeName(string value, Dictionary<string, string> names)
        {
            string renamed;
            if (value != null && names.TryGetValue(value, out renamed)) return renamed;
            // Also accept the full node_stack_* spelling if supplied by a module.
            const string prefix = "node_stack_";
            if (value != null && value.StartsWith(prefix, StringComparison.Ordinal) &&
                names.TryGetValue(value.Substring(prefix.Length), out renamed)) return prefix + renamed;
            return value;
        }
        static void RemapWeldNodeReferences(ConfigNode node, Dictionary<string, string> names)
        {
            foreach (ConfigNode.Value field in node.values)
                if (IsWeldNodeReference(field.name)) field.value = RemapWeldNodeName(field.value, names);
            foreach (ConfigNode child in node.nodes) RemapWeldNodeReferences(child, names);
        }
        static void AddWeldedNode(ConfigNode cfg, WeldSource source, string key, string oldKey, AttachNode node)
        {
            string text = Vector(WeldPoint(source, node.position)) + ", " + Vector(source.Rotation * node.orientation) + ", " + node.size.ToString(CultureInfo.InvariantCulture);
            string original = source.Config.GetValue(oldKey);
            if (original != null)
            {
                string[] fields = original.Split(',');
                for (int i = 7; i < fields.Length; ++i) text += ", " + fields[i].Trim();
            }
            cfg.AddValue(key, text);
        }
        static double ConfigNumber(ConfigNode cfg, string key, double fallback)
        {
            double value;
            return double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? value : fallback;
        }
        // Preserve part-level config fields from every source, without copying baked geometry.
        // Numeric fields use the minimum explicitly supplied value. Non-numeric/repeated
        // fields retain the first supplying part's values (reference part comes first).
        static bool SkipWeldValue(string key)
        {
            return SkipValue(key) || key.StartsWith("node_", StringComparison.Ordinal) ||
                key == "attachRules" || key == "description" || key == "module" || key == "author" ||
                key == "crashTolerance" || key == "maxTemp" || key == "breakingForce" ||
                key == "breakingTorque" || key == "entryCost" || key == "MODEL" || key == "modVersion" ||
                string.Equals(key, "PhysicsSignificance", StringComparison.OrdinalIgnoreCase);
        }
        // Keep native legacy effects as PART values, without synthesizing EFFECTS
        // or changing the engine module type. Static snapshots omit engine effects.
        static bool IsNativeEngineEffect(ConfigNode.Value field)
        {
            if (!field.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase) &&
                !field.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase)) return false;
            string[] fields = field.value.Split(',');
            switch (fields[fields.Length - 1].Trim().ToLowerInvariant())
            {
                case "running": case "power": case "engage": case "disengage": case "flameout": return true;
                default: return false;
            }
        }
        static string[] WeldNativeValues(WeldSource source, string key, bool removeFunctionality)
        {
            if (!removeFunctionality || !WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleEngines"))
                return source.Config.GetValues(key);
            return source.Config.values.Cast<ConfigNode.Value>().Where(v => v.name == key && !IsNativeEngineEffect(v))
                .Select(v => v.value).ToArray();
        }
        static void CopyWeldValues(ConfigNode cfg, List<WeldSource> sources, bool removeFunctionality)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                foreach (ConfigNode.Value field in source.Config.values)
                {
                    string key = field.name;
                    if ((HasWeldSeparator(source.Part) && (key == "stageOffset" || key == "childStageOffset" || key == "stagingIcon" || key == "stageable")) ||
                        SkipWeldValue(key)) continue;
                    string[] first = WeldNativeValues(source, key, removeFunctionality);
                    if (first.Length == 0 || !seen.Add(key)) continue;
                    double minimum = double.PositiveInfinity;
                    bool numeric = first.Length == 1 && !IsWeldNodeReference(key);
                    foreach (WeldSource candidate in sources)
                    {
                        if (HasWeldSeparator(candidate.Part) && (key == "stageOffset" || key == "childStageOffset" || key == "stagingIcon" || key == "stageable")) continue;
                        string[] values = WeldNativeValues(candidate, key, removeFunctionality);
                        if (values.Length == 0) continue;
                        double value;
                        if (values.Length != 1 || !double.TryParse(values[0], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
                        { numeric = false; break; }
                        minimum = Math.Min(minimum, value);
                    }
                    if (numeric) cfg.AddValue(key, Number(minimum));
                    else foreach (string value in first) cfg.AddValue(key, IsWeldNodeReference(key) ? RemapWeldNodeName(value, source.AttachmentNodeNames) : value);
                }
            }
        }
        static void WeldDefault(ConfigNode cfg, string key, string value)
        {
            if (cfg.GetValue(key) == null) cfg.AddValue(key, value);
        }
        // Use the literal issue URL and literal \n for paragraphs.
        internal const string WeldIssueUrl = "https://github.com/linuxgurugamer/PartSculptor/issues/new";
        const string WeldDescriptionNotice = "This part was welded with GURU tools. Use at your own risk. The supervisor did his best to combine all the parts just right and is trained to stop engineers from welding any parts that don't play well. This is a moving target so if you made something broken please head to\\n" +
            WeldIssueUrl + "\\n" +
            "and send us a bug report!\\n\\n" +
            "If you messed this part up you may find it under \\GameData\\PartSculptor\\ExportedPart\\VAB or \\GameData\\PartSculptor\\ExportedPart\\SPH (legacy: \\GameData\\PartSculptor\\Exports) and delete it";
        static string WeldDescription(string original)
        {
            string text = (original ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
            if (text.Contains(WeldDescriptionNotice)) return text;
            // A previous notice may have been truncated by CFG comment parsing. Replace it rather than append twice.
            int previous = text.IndexOf("This part was welded with GURU tools. Use at your own risk.", StringComparison.Ordinal);
            if (previous >= 0) text = text.Substring(0, previous).TrimEnd();
            return (text.Length == 0 ? "" : text + "\\n\\n") + WeldDescriptionNotice;
        }
        internal static string RestoreWeldDescription(string description)
        {
            // Some CFG readers interpret a literal URL's // as a comment. Only repair
            // a truncated English notice, not an independently translated description.
            if (string.IsNullOrEmpty(description) || !description.Contains("This part was welded with GURU tools. Use at your own risk."))
                return description;
            string normalized = LocalizationValue(description);
            return normalized.Contains(WeldDescriptionNotice) ? description : WeldDescription(description).Replace("\\n", "\n");
        }
        // Reinsert the required notice after preview edits, without touching other
        // lines or source comments in the ordinary, line-oriented CFG format.
        static string EnsureWeldDescription(string text)
        {
            string description = ReadPartDisplayField(text, "description") ?? "";
            string updated = WeldDescription(ResolveDisplayText(description));
            return description == updated ? text : SetPartDisplayField(text, "description", updated);
        }
        // Titles are display text, not internal identifiers. Keep ordinary titles readable
        // in the CFG; store exact text separately if it contains CFG syntax or edge whitespace.
        internal static string WeldTitleError(string title)
        {
            return string.IsNullOrWhiteSpace(title) ? "Part title must not be empty." : null;
        }
        internal const string WeldTitleEncodedKey = "encodedPartTitle";
        static string WeldTitleConfigValue(string title, string name, out string encoded)
        {
            string error = WeldTitleError(title);
            if (error != null) throw new ArgumentException(error);
            string safe = Regex.Replace(title, @"[\x00-\x1F\x7F{}=#\\<>]", " ").Replace("//", "/ /").Trim();
            // A run of three or more slashes can leave a second comment delimiter.
            while (safe.Contains("//")) safe = safe.Replace("//", "/ /");
            if (string.IsNullOrWhiteSpace(safe)) safe = name;
            encoded = safe == title ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(title)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return safe;
        }
        internal static string DecodeWeldTitle(string fallback, string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return fallback;
            try
            {
                string padded = encoded.Replace('-', '+').Replace('_', '/').PadRight(encoded.Length + (4 - encoded.Length % 4) % 4, '=');
                string title = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(padded));
                return WeldTitleError(title) == null ? title : fallback;
            }
            catch (FormatException) { return fallback; }
            catch (DecoderFallbackException) { return fallback; }
        }
        internal static void ValidateWeldTitleConfig(string text, string name, string title)
        {
            string encoded;
            string expected = WeldTitleConfigValue(title, name, out encoded);
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"));
            if (cfg == null || cfg.GetValues("title").Length != 1 || cfg.GetValue("title") != expected)
                throw new InvalidOperationException("Change the part title in the welding window, not in the config preview.");
            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            if ((encoded != null && (markers.Length != 1 || markers[0].GetValues(WeldTitleEncodedKey).Length != 1 ||
                markers[0].GetValue(WeldTitleEncodedKey) != encoded)) ||
                (encoded == null && markers.Any(m => m.GetValues(WeldTitleEncodedKey).Length != 0)))
                throw new InvalidOperationException("Keep the generated Welded title metadata. Change the title in the welding window instead.");
        }
        internal static void ValidateWeldDestination(string text, bool subassemblyOnly)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"));
            if (cfg == null) throw new InvalidOperationException("Cannot parse the weld destination.");
            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            if (markers.Length != 1)
            {
                // Ordinary weld previews historically allow report generation to
                // normalize missing or duplicate markers. Subassembly mode does not.
                if (subassemblyOnly || markers.Any(m => m.GetValues("subassemblyOnly").Length != 0))
                    throw new InvalidOperationException("Keep the generated Welded marker.");
                return;
            }
            string[] values = markers[0].GetValues("subassemblyOnly");
            bool value = false;
            if (values.Length > 1 || (values.Length == 1 && !bool.TryParse(values[0], out value)) ||
                value != subassemblyOnly ||
                (subassemblyOnly && (cfg.GetValues("category").Length != 1 ||
                    !string.Equals(cfg.GetValue("category"), "none", StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Change the weld destination in the welding window, not in the config preview.");
        }
        // Record the exporter assembly version, not the source part's metadata.
        static string CurrentWeldModVersion()
        {
            return typeof(MorphedPartExporter).Assembly.GetName().Version.ToString(4);
        }
        internal static IEnumerable<ModuleInventoryPart> WeldInventories(IEnumerable<Part> parts, WeldInstanceIgnores ignoredInstances = null)
        {
            return parts.Where(p => p != null && !HasWeldSeparator(p) && !HasWeldCompound(p)).SelectMany(p => WeldInstanceLiveModules(p, ignoredInstances))
                .OfType<ModuleInventoryPart>().Where(m => m.moduleName == "ModuleInventoryPart" && !PartSculptorWhiteBlacklist.IgnoreModule(m.moduleName));
        }
        static ConfigNode CreateWeldInventory(IEnumerable<Part> parts, bool sum, WeldInstanceIgnores ignoredInstances = null)
        {
            var inventories = WeldInventories(parts, ignoredInstances).ToArray();
            if (inventories.Length == 0) return null;
            // Use live capacities (including scaling and MM changes), never saved cargo state.
            // KSP's stock CFG and field use the capitalized InventorySlots name.
            var largest = inventories.OrderByDescending(m => !m.HasPackedVolumeLimit)
                .ThenByDescending(m => m.packedVolumeLimit).First();
            long slots = sum ? inventories.Sum(m => (long)m.InventorySlots) : largest.InventorySlots;
            double volume = sum ? (inventories.Any(m => !m.HasPackedVolumeLimit) ?
                inventories.First(m => !m.HasPackedVolumeLimit).packedVolumeLimit :
                inventories.Sum(m => (double)m.packedVolumeLimit)) : largest.packedVolumeLimit;
            if (slots < 0 || slots > int.MaxValue || Math.Abs(volume) > float.MaxValue)
                throw new InvalidOperationException("Welded inventory capacity is outside the supported range.");
            var inventory = new ConfigNode("MODULE");
            inventory.AddValue("name", "ModuleInventoryPart");
            inventory.AddValue("InventorySlots", slots.ToString(CultureInfo.InvariantCulture));
            inventory.AddValue("packedVolumeLimit", Number(volume));
            // Keep the largest inventory's other limits rather than silently increasing mass capacity.
            inventory.AddValue("massLimit", Number(largest.massLimit));
            // EVA inventory interaction distance is governed by GameSettings.EVA_INVENTORY_RANGE.
            return inventory;
        }
        internal static string RestoreWeldInventory(string text, IEnumerable<Part> parts, bool sum, WeldInstanceIgnores ignoredInstances = null)
        {
            ConfigNode inventory = CreateWeldInventory(parts, sum, ignoredInstances);
            if (inventory == null) return text;
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            RemoveExcludedExportModules(cfg);
            cfg.AddNode(inventory);
            var result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        static ConfigNode BuildWeldedConfig(List<WeldSource> sources, string name, string title, bool removeFunctionality, bool subassemblyOnly = false, bool sumInventories = false)
        {
            var cfg = new ConfigNode("PART");
            ConfigNode first = sources[0].Config;
            CopyWeldValues(cfg, sources, removeFunctionality);
            // A weld is one physical body, not a physicsless attachment of any one source.
            cfg.AddValue("PhysicsSignificance", "0");
            cfg.AddValue("modVersion", CurrentWeldModVersion());
            cfg.AddValue("name", name); cfg.AddValue("module", "Part");
            string encodedTitle;
            cfg.AddValue("title", WeldTitleConfigValue(title, name, out encodedTitle));
            cfg.AddValue("description", WeldDescription(ResolveDisplayText(first.GetValue("description"))));
            cfg.AddValue("author", "PartSculptorWelder");
            WeldDefault(cfg, "manufacturer", "PartSculptor");
            WeldDefault(cfg, "category", "Structural");
            if (subassemblyOnly) cfg.SetValue("category", "none", true);
            else if (string.Equals(cfg.GetValue("category"), "none", StringComparison.OrdinalIgnoreCase) &&
                WeldedRuntimeLoader.IsSubassemblyOnly(sources[0].Part.partInfo))
                cfg.SetValue("category", "Structural", true);
            WeldDefault(cfg, "subcategory", "0");
            WeldDefault(cfg, "TechRequired", "start");
            cfg.AddValue("scale", "1"); cfg.AddValue("rescaleFactor", "1");
            int crewCapacity = 0;
            ConfigNode retainedIVA = null;
            cfg.AddNode("MODEL").AddValue("model", WeldExportDirectory + "/" + name + "/model");
            var selected = new HashSet<Part>();
            foreach (WeldSource source in sources) selected.Add(source.Part);
            var resources = new SortedDictionary<string, WeldedResource>(StringComparer.Ordinal);
            double mass = 0, cost = 0, entryCost = double.PositiveInfinity, crash = double.MaxValue, maxTemp = double.MaxValue;
            double force = double.MaxValue, torque = double.MaxValue;
            Vector3 center = Vector3.zero;
            bool stack = false;
            WeldSource surfaceSource = null;
            int externalSurfaceCount = 0;
            for (int i = 0; i < sources.Count; ++i)
            {
                WeldSource source = sources[i]; Part p = source.Part;
                mass += source.Mass; cost += source.DryCost;
                center += (float)source.Mass * WeldPoint(source, p.CoMOffset);
                ConfigNode original = source.Config;
                if (!removeFunctionality && !HasWeldSeparator(p))
                {
                    foreach (ConfigNode module in WeldConfigModules(original))
                        if (RetainWeldConfigModule(source, module))
                            cfg.AddNode(CopyWeldEngineModule(source, module));
                }
                if ((!removeFunctionality || source.KeepIVAAndCrew) && !HasWeldSeparator(p))
                {
                    crewCapacity += p.CrewCapacity;
                    // KSP PART supports one INTERNAL. Anchor comes first, then stable selection order.
                    if (retainedIVA == null && !MorphedPartExportWindow.omitInterior)
                    {
                        Part chosen = MorphedPartExportWindow.interiorSource;
                        if (chosen == null || p == chosen)
                        {
                            var node = original.GetNodes("INTERNAL").ElementAtOrDefault(chosen == null ? 0 : MorphedPartExportWindow.interiorIndex);
                            if (node != null) retainedIVA = Copy(node);
                        }
                    }
                }
                entryCost = Math.Min(entryCost, ConfigNumber(original, "entryCost", double.PositiveInfinity));
                crash = Math.Min(crash, ConfigNumber(original, "crashTolerance", 6));
                maxTemp = Math.Min(maxTemp, ConfigNumber(original, "maxTemp", 2000));
                force = Math.Min(force, ConfigNumber(original, "breakingForce", 50));
                torque = Math.Min(torque, ConfigNumber(original, "breakingTorque", 50));
                int nodeIndex = 0;
                foreach (AttachNode node in p.attachNodes)
                {
                    if (source.CompoundVisualOnly || node == null || node == p.srfAttachNode || InternalNode(node, selected)) continue;
                    // Prefix all external IDs and include an ordinal for duplicate/sanitized names.
                    AddWeldedNode(cfg, source, "node_stack_" + WeldStackNodeId(i, nodeIndex++, node), "node_stack_" + node.id, node);
                    stack = true;
                }
                AttachNode surface = p.srfAttachNode;
                if (!source.CompoundVisualOnly && surface != null && !InternalNode(surface, selected))
                {
                    if (surface.attachedPart != null)
                    {
                        ++externalSurfaceCount; surfaceSource = source;
                    }
                    else if (surfaceSource == null) surfaceSource = source;
                }
                foreach (PartResource r in p.Resources)
                {
                    if (r == null || r.info == null) continue;
                    WeldedResource welded;
                    if (!resources.TryGetValue(r.resourceName, out welded)) resources.Add(r.resourceName, welded = new WeldedResource());
                    if (welded.Template == null)
                        foreach (ConfigNode resourceConfig in original.GetNodes("RESOURCE"))
                            if (resourceConfig.GetValue("name") == r.resourceName)
                            { welded.Template = Copy(resourceConfig); break; }
                    welded.Amount += r.amount; welded.Capacity += r.maxAmount;
                    welded.Cost += r.amount * r.info.unitCost;
                    welded.Flow &= r.flowState;
                }
            }
            if (!removeFunctionality) CopyWeldEffects(cfg, sources);
            cfg.AddValue("CrewCapacity", crewCapacity.ToString(CultureInfo.InvariantCulture));
            if (retainedIVA == null && MorphedPartExportWindow.interiorSource != null && !MorphedPartExportWindow.omitInterior &&
                (!removeFunctionality || sources[0].KeepIVAAndCrew)) throw new InvalidOperationException("Selected IVA unavailable. Review Crew, IVA and hatches.");
            if (retainedIVA != null) cfg.AddNode(retainedIVA);
            if (externalSurfaceCount > 1) throw new InvalidOperationException("A welded part can have only one external surface-attachment node.");
            if (surfaceSource != null) AddWeldedNode(cfg, surfaceSource, "node_attach", "node_attach", surfaceSource.Part.srfAttachNode);
            cfg.AddValue("attachRules", (stack ? "1" : "0") + "," + (surfaceSource != null ? "1" : "0") + ",1,1,0");
            foreach (var item in resources)
            {
                var r = item.Value; ConfigNode resource = r.Template ?? new ConfigNode("RESOURCE");
                resource.SetValue("name", item.Key, true); resource.SetValue("amount", Number(r.Amount), true);
                resource.SetValue("maxAmount", Number(r.Capacity), true); resource.SetValue("flowState", r.Flow.ToString(), true);
                cfg.AddNode(resource);
                cost += r.Cost;
            }
            cfg.AddValue("mass", Number(mass)); cfg.AddValue("cost", Number(Math.Max(0, cost)));
            cfg.AddValue("entryCost", Number(double.IsPositiveInfinity(entryCost) ? 0 : Math.Max(0, entryCost)));
            cfg.AddValue("CoMOffset", Vector(center / (float)mass));
            cfg.AddValue("crashTolerance", Number(crash)); cfg.AddValue("maxTemp", Number(maxTemp));
            cfg.AddValue("breakingForce", Number(force)); cfg.AddValue("breakingTorque", Number(torque));
            WeldDefault(cfg, "dragModelType", "default"); WeldDefault(cfg, "maximum_drag", "0.2");
            WeldDefault(cfg, "minimum_drag", "0.2"); WeldDefault(cfg, "angularDrag", "2");
            var weldedMarker = cfg.AddNode("MODULE");
            weldedMarker.AddValue("name", "Welded");
            weldedMarker.AddValue("version", CurrentWeldModVersion());
            if (MorphedPartExportWindow.logRcs) weldedMarker.AddValue("rcsDiagnostics", "True");
            if (subassemblyOnly) weldedMarker.AddValue("subassemblyOnly", "True");
            if (encodedTitle != null) weldedMarker.AddValue(WeldTitleEncodedKey, encodedTitle);
            SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality);
            RemoveExcludedExportModules(cfg);
            if (!removeFunctionality)
            {
                ConfigNode inventory = CreateWeldInventory(sources.Select(source => source.Part), sumInventories, sources[0].InstanceIgnores);
                if (inventory != null) cfg.AddNode(inventory);
            }
            RemoveWeldPartInfoModules(cfg);
            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }
        // Comments are emitted as text, not ConfigNode values: KSP discards comments when parsing.
        const string WeldCommentBegin = "// PartSculptor weld report begin";
        const string WeldCommentEnd = "// PartSculptor weld report end";
        static string WeldCommentSafe(string value)
        {
            return (value ?? "(unknown)").Replace('\r', ' ').Replace('\n', ' ');
        }
        static bool IsWeldRisk(string type)
        {
            return !string.IsNullOrEmpty(type) && type != "Welded" && !Baked.Contains(type) && !IsWeldPartInfo(type) && !IsWeldCompoundModule(type) && !PartSculptorWhiteBlacklist.IgnoreModule(type);
        }
        static bool IsWeldJettison(ConfigNode module)
        {
            return (module.name == "MODULE" || module.name.StartsWith("MODULE:", StringComparison.Ordinal)) &&
                module.GetValues("name").Any(n => n == "ModuleJettison");
        }
        const string WeldJettisonBegin = "// PartSculptor commented ModuleJettison begin";
        const string WeldJettisonEnd = "// PartSculptor commented ModuleJettison end";
        static string WeldJettisonDefinition(ConfigNode module)
        {
            var text = new StringBuilder();
            WriteConfigNode(text, module, 0);
            return text.ToString();
        }
        // The complete definitions are comments at PART scope, not children of the marker.
        // Regenerate the source definitions rather than depending on ConfigNode preserving comments.
        static string WeldJettisonComments(List<WeldSource> sources, List<ConfigNode> previewModules)
        {
            var text = new StringBuilder();
            Action<ConfigNode> appendModule = module =>
            {
                using (var reader = new StringReader(WeldJettisonDefinition(module)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        text.Append("\t// ").AppendLine(line);
                }
            };
            text.Append("\t").AppendLine(WeldJettisonBegin);
            for (int i = 0; i < sources.Count; ++i)
            {
                WeldSource source = sources[i];
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(IsWeldJettison))
                {
                    text.Append("\t// Source #").Append(i + 1).Append(": ")
                        .AppendLine(WeldCommentSafe(source.Config.GetValue("name") ?? source.Part.partInfo.name));
                    appendModule(module);
                }
            }
            foreach (ConfigNode module in previewModules)
            {
                text.AppendLine("\t// ModuleJettison from edited preview (disabled)");
                appendModule(module);
            }
            text.Append("\t").AppendLine(WeldJettisonEnd);
            return text.ToString();
        }
        // Use the same warning builders as the welding window, but only for
        // the final included parts. Blocking validation errors cannot be exported.
        static void WriteWeldWarningComments(Action<string> comment, List<WeldSource> sources, bool removeFunctionality)
        {
            var parts = sources.Select(source => source.Part).ToArray();
            bool useOriginalConfig = sources[0].UseOriginalConfig;
            var yellow = new List<string>();
            if (useOriginalConfig) yellow.Add("* " + WeldOriginalMeshWarning);
            if (parts.Any(HasWeldCompound))
                yellow.Add("* " + WeldCompoundChoiceWarning + " Choice: Include them for show.");
            if (parts.Any(HasWeldSeparator))
                yellow.Add("* " + WeldSeparatorChoiceWarning + " Choice: Include engine plates, decouplers, seperators, wheels and landing gear without functionality.");
            var unmappedModules = new SortedSet<string>(StringComparer.Ordinal);
            var features = GetWeldFeatures(parts, removeFunctionality: removeFunctionality,
                useOriginalConfig: useOriginalConfig, unmappedModules: unmappedModules, keepIVAAndCrew: sources[0].KeepIVAAndCrew, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores);
            string functional = WeldWarning(features, removeFunctionality, unmappedModules, sources[0].KeepIVAAndCrew);
            if (!string.IsNullOrEmpty(functional)) yellow.Add(functional);
            foreach (WeldSource source in sources)
                foreach (ConfigNode airlock in source.FixedAirlockCrewModules)
                    yellow.Add("* " + source.Part.partInfo.name + ": dynamic airlock crew capacity disabled for " + source.AnimationProviders[airlock].Name + "; welded PART crew capacity is unchanged.");
            string red = GetWeldModuleWarnings(parts, useOriginalConfig, removeFunctionality, experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores);
            comment("Welding warnings (final included parts):");
            if (yellow.Count == 0 && string.IsNullOrEmpty(red))
            {
                comment("  None.");
                return;
            }
            // Emit every line as a separate comment, retaining grouped module reasons.
            Action<string, string> writeLines = (severity, message) =>
            {
                using (var reader = new StringReader(message))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if (!string.IsNullOrWhiteSpace(line)) comment("[" + severity + "] " + line);
                }
            };
            foreach (string message in yellow) writeLines("YELLOW", message);
            if (!string.IsNullOrEmpty(red)) writeLines("RED", red);
        }
        static string WeldReport(List<WeldSource> sources, ConfigNode finalConfig, bool removeFunctionality, int previewJettisonCount, HashSet<string> ignoredModules = null)
        {
            var report = new StringBuilder();
            const string indent = "\t\t";
            Action<string> comment = line => report.Append(indent).Append("// ").AppendLine(WeldCommentSafe(line));
            report.Append(indent).AppendLine(WeldCommentBegin);
            if (MorphedPartExportWindow.reportSources)
            {
                comment("Marker for a welded part; original source parts:");
                foreach (var group in sources.GroupBy(source => new {
                    Name = source.Config.GetValue("name") ?? source.Part.partInfo.name,
                    Title = source.Part.partInfo.title }))
                    comment(group.Count() + " x " + group.Key.Name + " - " + group.Key.Title);
            }
            comment("Config basis: " + (sources[0].UseOriginalConfig ? "Original files before ModuleManager" : "Loaded configs after ModuleManager"));
            if (MorphedPartExportWindow.reportWarnings) WriteWeldWarningComments(comment, sources, removeFunctionality);
            if (ignoredModules != null && ignoredModules.Count != 0)
                comment("User-ignored module types: " + string.Join(", ", ignoredModules.OrderBy(n => n, StringComparer.Ordinal).ToArray()));
            foreach (var item in sources.Select((source, index) => new { source, index }))
                if (item.source.InstanceIgnores != null)
                    foreach (string key in item.source.InstanceIgnores.ForPart(item.source.Part).OrderBy(k => k, StringComparer.Ordinal))
                        comment("User-ignored source #" + (item.index + 1) + " " + item.source.Part.partInfo.name + ": " +
                            WeldInstanceIgnores.Name(key) + " (occurrence " + (int.Parse(key.Substring(key.LastIndexOf('\u001f') + 1), CultureInfo.InvariantCulture) + 1) + ")");
            if (MorphedPartExportWindow.reportComments)
            {
                comment("Original source file comments (including inline comments; grouped by file):");
                foreach (var group in sources.GroupBy(source => source.OriginalPath ?? source.Part.partInfo.name))
                {
                    WeldSource source = group.First();
                    comment("Source file: " + group.Key + " (" + string.Join(", ", group.Select(x => x.Part.partInfo.name).Distinct().ToArray()) + ")");
                    if (source.OriginalText == null)
                    {
                        comment("Original comments unavailable: " + source.OriginalReadError);
                        continue;
                    }
                    using (var reader = new StringReader(source.OriginalText))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            int start = line.IndexOf("//", StringComparison.Ordinal);
                            if (start >= 0) comment("  " + line);
                        }
                    }
                }
            }
            if (MorphedPartExportWindow.reportWarnings)
            {
                bool useOriginalConfig = sources[0].UseOriginalConfig;
                if (useOriginalConfig)
                    comment("Potentially problematic modules (original config definitions):");
                else
                {
                    comment("Potentially problematic modules (selected config and live diagnostics):");
                    comment("Configured counts refer to the selected config basis; live counts refer to the current vessel.");
                    comment("Live-only diagnostics are not config definitions. See final config counts below.");
                }
                bool any = false;
                for (int i = 0; i < sources.Count; ++i)
                {
                    Part part = sources[i].Part;
                    ConfigNode original = sources[i].Config;
                    var configured = WeldConfigModules(original).Select(m => m.GetValue("name"))
                        .Where(IsWeldRisk).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                    // Original-config exports must not report modules introduced only by patches,
                    // including extra live instances of a module that is also in the original file.
                    var runtime = useOriginalConfig ? new Dictionary<string, int>(StringComparer.Ordinal) :
                        part.Modules.Cast<PartModule>().Where(m => m != null && IsWeldRisk(m.moduleName))
                        .GroupBy(m => m.moduleName).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                    foreach (string type in configured.Keys.Union(runtime.Keys).OrderBy(n => n, StringComparer.Ordinal))
                    {
                        any = true;
                        int configCount, runtimeCount;
                        configured.TryGetValue(type, out configCount);
                        runtime.TryGetValue(type, out runtimeCount);
                        string counts = useOriginalConfig ? " (configured: " + configCount + ")" :
                            " (configured: " + configCount + ", live: " + runtimeCount + ")" +
                            (configCount == 0 ? " [live-only diagnostic]" : "");
                        comment("  Source #" + (i + 1) + " " + (original.GetValue("name") ?? part.partInfo.name) +
                            ": " + type + counts);
                        if (configCount > 0)
                        {
                            int duplicates = sources[i].DuplicateEngineModules.Count(m => m.GetValue("name") == type);
                            if (type == "ModuleJettison")
                                comment("    " + configCount + " ModuleJettison definition(s) commented out; not active in the welded part.");
                            else if (IsWeldGlowStrip(type)) comment("    " + WeldGlowStripWarning);
                            else if (removeFunctionality) comment("    Removed by static weld option.");
                            else if (sources[i].RemovedWheelModules.Any(m => m.GetValue("name") == type)) comment("    Removed by wheel-module removal option.");
                            else if (WeldConfigModules(original).Where(m => m.GetValue("name") == type).All(m => IsBakedWeldModule(part, m)))
                                comment("    Baked visual variant switch; not active in the welded part.");
                            else
                            {
                                if (duplicates > 0)
                                    comment("    " + duplicates + " duplicate engine-part module definition(s) removed; matching definition retained from an earlier source.");
                                int mergedCount = sources[i].MergedModules.Count(m => m.GetValue("name") == type);
                                if (mergedCount > 0)
                                    comment("    " + mergedCount + " definition(s) merged/deduplicated into the retained " + type + ".");
                                int baked = WeldConfigModules(original).Count(m => m.GetValue("name") == type && IsBakedWeldModule(part, m));
                                if (baked > 0) comment("    " + baked + " visual variant switch(es) baked and omitted.");
                                if (configCount > duplicates + mergedCount + baked) comment("    Configured instances retained by generated weld.");
                                foreach (ConfigNode retained in WeldConfigModules(original).Where(m => m.GetValue("name") == type))
                                {
                                    int copies;
                                    if (sources[i].GeneralModuleCopies.TryGetValue(retained, out copies))
                                        comment("    Retained " + type + " combines " + copies + " source definitions." +
                                            (type == "ModuleAlternator" ? " Output resource rates summed by resource and condition." :
                                            type == "FXModuleAnimateThrottle" ? " Identical throttle animation definitions retained once." :
                                            type == "ModuleB9PartSwitch" ? " Base volume and additive subtype mass/cost/volume summed." : ""));
                                    if (sources[i].EngineModuleCopies.TryGetValue(retained, out copies) && copies > 1)
                                        comment("    Retained definition represents " + copies + " identical source copies" +
                                            (IsWeldEngine(retained) ? "; configured thrust summed. Heat production summed." : "; other module parameters retained once."));
                                }
                            }
                        }
                    }
                }
                if (!any) comment(useOriginalConfig ? "  None detected in original configs." : "  None detected in source configs or live modules.");
                if (previewJettisonCount > 0)
                    comment(previewJettisonCount + " additional ModuleJettison definition(s) from edited preview commented out.");
                foreach (WeldSource source in sources)
                    foreach (var rename in source.TransformNames.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        comment("Engine/gimbal transform: " + source.Part.partInfo.name + ": " + rename.Key + " -> " + rename.Value);
                foreach (WeldSource source in sources)
                    foreach (var binding in source.RcsThrusterNames.OrderBy(pair => pair.Value, StringComparer.Ordinal))
                        comment("RCS thruster group: " + source.Part.partInfo.name + ": " +
                            (binding.Key.GetValue("thrusterTransformName") ?? "(live default)") + " -> " + binding.Value);
                foreach (WeldSource source in sources)
                    foreach (var rename in source.EffectNames.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        comment("Effect group: " + source.Part.partInfo.name + ": " + rename.Key + " -> " + rename.Value);
                foreach (WeldSource source in sources)
                    foreach (var rename in source.AttachmentNodeNames.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        comment("Attachment node: " + source.Part.partInfo.name + ": " + rename.Key + " -> " + rename.Value);
                foreach (WeldSource source in sources)
                    foreach (string warning in source.ThrustProviderWarnings)
                        comment("Thrust provider warning: " + source.Part.partInfo.name + ": " + warning);
                if (!finalConfig.HasValue("bodyLiftOnlyAttachName") &&
                    sources.Any(source => source.Config.HasValue("bodyLiftOnlyAttachName")))
                    comment("Body lift attachment restriction cleared: the original node is not retained by this weld.");
                if (sources.Any(source => source.ThrustProviderIndices.Count > 0))
                    comment("Thrust provider indices refer to zero-based order of all MODULE definitions in the generated config. Review if conditional patches or preview edits change module order.");
                foreach (WeldSource source in sources)
                {
                    foreach (WeldAnimationGroup group in source.OwnedAnimationGroups)
                        comment("Weld animation: " + group.OriginalName + " -> " + group.Name + "; source clips=" + group.Bindings.Count);
                    foreach (var dock in source.DockingAnimationProviders)
                        comment("Docking node: " + source.Part.partInfo.name + "; animation=" + dock.Value + "; deployAnimationController refers to final MODULE order.");
                    foreach (var bay in source.CargoAnimationProviders)
                        comment("Cargo bay: " + source.Part.partInfo.name + "; animation=" + bay.Value.Name +
                            "; DeployModuleIndex=" + source.MergedDefinitions[bay.Key].GetValue("DeployModuleIndex"));
                }
                comment("Final config functional module counts (after any preview edits):");
                var finalModules = finalConfig.nodes.Cast<ConfigNode>()
                    .Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal))
                    .Select(n => n.GetValue("name")).Where(IsWeldRisk).GroupBy(n => n).OrderBy(g => g.Key, StringComparer.Ordinal);
                bool finalAny = false;
                foreach (var group in finalModules) { finalAny = true; comment("  " + group.Count() + " x " + group.Key); }
                if (!finalAny) comment("  None.");
                if (sources.Any(source => source.MergedModules.Any(m => m.GetValue("name") == "ModuleLiftingSurface")))
                    comment("Merged lifting surfaces use the first lift transform/orientation and summed lift; review aerodynamic center and drag.");
                comment("Retained modules are experimental: verify transforms, animations, effects, node IDs,");
                comment("module dependencies, resource use and mass/cost modifiers before flight.");
            }
            report.Append(indent).AppendLine(WeldCommentEnd);
            return report.ToString();
        }
        // Refuse edited previews that reintroduce IDs KSP would truncate or duplicate.
        // The same check runs for generated and manually edited final configs.
        static void ValidateWeldStackNodeIds(ConfigNode cfg)
        {
            const string prefix = "node_stack_";
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ConfigNode.Value field in cfg.values)
            {
                if (!field.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string id = field.name.Substring(prefix.Length);
                if (!Regex.IsMatch(id, "^[A-Za-z0-9]+$") || !ids.Add(id))
                    throw new InvalidOperationException("Invalid or duplicate welded stack node ID '" + id +
                        "'. Use unique alphanumeric IDs without underscores and update all module references.");
            }
        }
        // Stock Part.CheckBodyLiftAttachment expects an existing stack node ID.
        // The original command pod's bottom node may have been consumed by the weld.
        // Validate the final PART, including edited previews, rather than guessing a
        // replacement node on a different source part.
        static string ValidateWeldBodyLiftAttachment(string text, ConfigNode cfg)
        {
            const string field = "bodyLiftOnlyAttachName";
            const string restriction = "bodyLiftOnlyUnattachedLift";
            const string prefix = "node_stack_";
            string[] references = cfg.GetValues(field);
            string id = references.Length == 1 ? (references[0] ?? "").Trim() : "";
            if (id.StartsWith(prefix, StringComparison.Ordinal)) id = id.Substring(prefix.Length);
            bool valid = id.Length != 0 && cfg.HasValue(prefix + id);
            if (valid)
                return references[0] == id ? text : SetPartDisplayField(text, field, id);
            if (references.Length == 0 && !WeldBool(cfg, restriction, false)) return text;
            // Omit the name entirely, restoring the stock default; clear the flag too.
            // Preserve unrelated preview comments and formatting.
            foreach (Match line in PartDisplayFields(text, field).Reverse())
                text = text.Remove(line.Index, line.Length);
            return SetPartDisplayField(text, restriction, "False");
        }
        static bool NormalizeWeldLiftingSurfaceNodes(ConfigNode cfg)
        {
            bool changed = false;
            const string prefix = "node_stack_";
            foreach (ConfigNode module in WeldConfigModules(cfg))
            {
                if (module.GetValue("name") != "ModuleLiftingSurface" || !WeldBool(module, "nodeEnabled", false)) continue;
                string id = (module.GetValue("attachNodeName") ?? "").Trim();
                if (id.StartsWith(prefix, StringComparison.Ordinal)) id = id.Substring(prefix.Length);
                if (id.Length != 0 && cfg.HasValue(prefix + id))
                {
                    if (module.GetValue("attachNodeName") != id)
                    { module.SetValue("attachNodeName", id, true); changed = true; }
                    continue;
                }
                // The original node was consumed by welding. Do not bind to an unrelated node.
                module.SetValue("nodeEnabled", "False", true);
                changed = true;
            }
            return changed;
        }
        internal static bool NormalizeWeldPhysicsSignificance(ConfigNode cfg)
        {
            var fields = cfg.values.Cast<ConfigNode.Value>().Where(v =>
                string.Equals(v.name, "PhysicsSignificance", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (fields.Length == 1 && fields[0].name == "PhysicsSignificance" && fields[0].value == "0") return false;
            foreach (string key in fields.Select(v => v.name).Distinct(StringComparer.Ordinal))
                while (cfg.HasValue(key)) cfg.RemoveValue(key);
            cfg.AddValue("PhysicsSignificance", "0");
            return true;
        }
        static string AddWeldReport(string text, List<WeldSource> sources, bool removeFunctionality, List<ConfigNode> previewJettison = null, HashSet<string> ignoredModules = null)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            // A preview edit cannot remove, duplicate or falsify the exporter version.
            string modVersion = CurrentWeldModVersion();
            if (cfg.GetValues("modVersion").Length != 1 || cfg.GetValue("modVersion") != modVersion)
            {
                text = SetPartDisplayField(text, "modVersion", modVersion);
                root = ConfigNode.Parse(text);
                cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (cfg.GetValues("modVersion").Length != 1 || cfg.GetValue("modVersion") != modVersion)
                    throw new InvalidOperationException("Cannot stamp the weld version. Use one field per line in the config preview.");
            }
            // Do not let copied or edited physicsless flags turn the entire weld into
            // a limited-physics attachment. Normalize only PART-level values.
            if (NormalizeWeldPhysicsSignificance(cfg))
            {
                var normalizedPhysics = new StringBuilder(); WriteConfigNode(normalizedPhysics, cfg, 0); text = normalizedPhysics.ToString();
            }
            ValidateWeldStackNodeIds(cfg);
            string validatedBodyLift = ValidateWeldBodyLiftAttachment(text, cfg);
            if (validatedBodyLift != text)
            {
                text = validatedBodyLift;
                root = ConfigNode.Parse(text);
                cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (ValidateWeldBodyLiftAttachment(text, cfg) != text)
                    throw new InvalidOperationException("Invalid body-lift attachment reference. Use one field per line in the config preview.");
            }
            if (NormalizeWeldLiftingSurfaceNodes(cfg))
            {
                var normalizedLift = new StringBuilder(); WriteConfigNode(normalizedLift, cfg, 0); text = normalizedLift.ToString();
            }
            // Enforce the weld-only exclusion even for manually edited configs.
            if (RemoveWeldPartInfoModules(cfg))
            {
                var cleanedPartInfo = new StringBuilder(); WriteConfigNode(cleanedPartInfo, cfg, 0); text = cleanedPartInfo.ToString();
            }
            // A manual preview edit can re-enable or add Jettison modules. Disable them too.
            ConfigNode[] activeJettison = WeldConfigModules(cfg).Where(IsWeldJettison).ToArray();
            if (previewJettison == null) previewJettison = new List<ConfigNode>();
            if (activeJettison.Length != 0)
            {
                // Identical re-enabled source definitions are already preserved in the report.
                var originals = sources.SelectMany(source => WeldConfigModules(source.Config))
                    .Where(IsWeldJettison).Select(WeldJettisonDefinition).ToList();
                foreach (ConfigNode module in activeJettison)
                {
                    int index = originals.IndexOf(WeldJettisonDefinition(module));
                    if (index >= 0) originals.RemoveAt(index);
                    else previewJettison.Add(module);
                    cfg.RemoveNode(module);
                }
                var cleaned = new StringBuilder(); WriteConfigNode(cleaned, cfg, 0); text = cleaned.ToString();
            }
            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            bool normalizeMarker = markers.Length != 1;
            ConfigNode weldedMarker;
            if (normalizeMarker)
            {
                foreach (ConfigNode marker in markers) cfg.RemoveNode(marker);
                weldedMarker = cfg.AddNode("MODULE");
                weldedMarker.AddValue("name", "Welded");
            }
            else weldedMarker = markers[0];
            if (MorphedPartExportWindow.logRcs && weldedMarker.GetValue("rcsDiagnostics") != "True")
            {
                weldedMarker.SetValue("rcsDiagnostics", "True", true);
                normalizeMarker = true;
            }
            // Stamp the producing DLL version even after manual preview edits.
            // Keep the existing marker in place so module indices do not shift.
            if (weldedMarker.GetValues("version").Length != 1 || weldedMarker.GetValue("version") != modVersion)
            {
                while (weldedMarker.HasValue("version")) weldedMarker.RemoveValue("version");
                weldedMarker.AddValue("version", modVersion);
                normalizeMarker = true;
            }
            if (SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality)) normalizeMarker = true;
            if (normalizeMarker)
            {
                var normalized = new StringBuilder(); WriteConfigNode(normalized, cfg, 0); text = normalized.ToString();
            }
            // Strip only our previous generated report; preserve other preview comments where possible.
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldCommentBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldCommentEnd) + @"[ \t]*(?:\r?\n|$)", "");
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldJettisonBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldJettisonEnd) + @"[ \t]*(?:\r?\n|$)", "");
            string report = WeldReport(sources, cfg, removeFunctionality, previewJettison.Count, ignoredModules);
            bool hasJettison = previewJettison.Count > 0 || sources.Any(source => WeldConfigModules(source.Config).Any(IsWeldJettison));
            string jettisonComments = hasJettison ? WeldJettisonComments(sources, previewJettison) : "";
            // Identify a direct PART/MODULE name value, not a nested module or a comment.
            int depth = 0;
            string pending = null, topNode = null;
            int pendingStart = -1, topNodeStart = -1;
            foreach (Match match in Regex.Matches(text, @"[^\r\n]+(?:\r?\n|$)"))
            {
                string line = match.Value;
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                string code = (comment < 0 ? line : line.Substring(0, comment)).Trim();
                if (code.Length == 0) continue;
                if (code.IndexOf('=') >= 0)
                {
                    if (depth == 2 && topNode == "MODULE" && Regex.IsMatch(code, @"^name\s*=\s*Welded$"))
                    {
                        int offset = match.Index + match.Length;
                        string reported = text.Insert(offset, (line.EndsWith("\n", StringComparison.Ordinal) ? "" : Environment.NewLine) + report);
                        if (!hasJettison) return reported;
                        if (topNodeStart >= 0 && Regex.IsMatch(text.Substring(topNodeStart, match.Index - topNodeStart),
                            @"\A[ \t]*MODULE[ \t]*(?:\r?\n[ \t]*)?\{"))
                            return reported.Insert(topNodeStart, jettisonComments);
                        break; // Fall back to canonical formatting if the module start is ambiguous.
                    }
                    continue;
                }
                foreach (char ch in code)
                {
                    if (ch == '{')
                    {
                        if (depth == 1) { topNode = (pending ?? "").Trim(); topNodeStart = pendingStart; }
                        ++depth; pending = null; pendingStart = -1;
                    }
                    else if (ch == '}') { --depth; if (depth == 1) { topNode = null; topNodeStart = -1; } pending = null; pendingStart = -1; }
                    else
                    {
                        if (pending == null) pendingStart = match.Index;
                        pending = (pending ?? "") + ch;
                    }
                }
                if (pending != null) pending = pending.Trim();
            }
            // Unusual preview formatting: canonical serialization guarantees a recognizable marker.
            var canonical = new StringBuilder(); WriteConfigNode(canonical, cfg, 0);
            string formatted = canonical.ToString();
            if (formatted == text) throw new InvalidOperationException("Cannot locate the Welded module for its report.");
            return AddWeldReport(formatted, sources, removeFunctionality, previewJettison, ignoredModules);
        }
        // Format the accepted saved blocks once, rather than rebuilding a weld every IMGUI frame.
        internal static string FormatSavedWeldFuelConfig(string fuelBlocks, string name)
        {
            var cfg = new ConfigNode("PART");
            var tanks = FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, fuelBlocks, name);
            var text = new StringBuilder();
            foreach (ConfigNode node in cfg.nodes) WriteConfigNode(text, node, 0);
            foreach (ConfigNode tank in tanks) WriteConfigNode(text, tank, 0);
            return text.Length == 0 ? "No fuel resources or switcher modules in the saved configuration." : text.ToString();
        }
        static ConfigNode[] ApplyWeldFuelBlocks(ConfigNode cfg, string fuelBlocks, string name, bool removeFunctionality, bool subassemblyOnly)
        {
            if (string.IsNullOrEmpty(fuelBlocks)) return new ConfigNode[0];
            if (removeFunctionality) throw new InvalidOperationException("Saved fuel configuration requires a functional weld.");
            var root = ConfigNode.Parse(fuelBlocks);
            var metadata = root == null ? null : root.GetNode("FSC_MANAGED");
            if (metadata == null) throw new InvalidOperationException("Missing saved welded fuel configuration metadata.");
            // Replacing an existing switcher can shift stock module indices. Refuse the
            // replacement rather than break cargo bay or thrust-provider dependencies.
            if (!string.IsNullOrEmpty(metadata.GetValue("module")) && WeldConfigModules(cfg).Any(m => m.HasValue("DeployModuleIndex") || m.HasValue("thrustProviderModuleIndex")))
                throw new InvalidOperationException("Cannot replace a fuel switcher in a weld with index-bound cargo bays or thrust providers.");
            var tanks = FuelSwitchConfigurator.EditorWindow.ApplyIndependentFuelBlocks(cfg, fuelBlocks, name);
            if (subassemblyOnly && tanks.Length != 0)
                throw new InvalidOperationException("New B9 tank definitions require a restart. Export as a regular catalog part instead of a subassembly-only weld.");
            return tanks;
        }
        internal static bool IsUserIgnoredWeldModule(string type, HashSet<string> ignoredModules)
        {
            if (ignoredModules == null || string.IsNullOrEmpty(type) || type == "Welded") return false;
            return ignoredModules.Contains(type) || (IsWeldControlSurfaceName(type) &&
                (ignoredModules.Contains("ModuleControlSurface") || ignoredModules.Contains("ModuleWeldedControlSurface")));
        }
        internal static void ValidateUserIgnoredWeldModules(string text, HashSet<string> ignoredModules)
        {
            if (ignoredModules == null || ignoredModules.Count == 0) return;
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            foreach (ConfigNode module in WeldConfigModules(cfg))
                if (module.GetValues("name").Any(n => IsUserIgnoredWeldModule(n, ignoredModules)))
                    throw new InvalidOperationException("Remove ignored module from preview: " + module.GetValue("name") + ". To retain it, clear Ignore during weld in Modules.");
        }
        internal static void ValidateInstanceIgnoredWeldModules(string text, string baseline, IEnumerable<Part> parts, WeldInstanceIgnores ignoredInstances)
        {
            if (ignoredInstances == null || !ignoredInstances.Any) return;
            var names = new HashSet<string>(parts.SelectMany(p => ignoredInstances.ForPart(p)).Select(WeldInstanceIgnores.Name), StringComparer.Ordinal);
            if (names.Any(IsWeldControlSurfaceName)) { names.Add("ModuleControlSurface"); names.Add("ModuleWeldedControlSurface"); }
            Func<string, IEnumerable<string>> signatures = value =>
            {
                ConfigNode root = ConfigNode.Parse(value);
                ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
                return WeldConfigModules(cfg).Where(m => names.Contains(m.GetValue("name") ?? ""))
                    .OrderBy(m => m.GetValue("name"), StringComparer.Ordinal).Select(WeldSignature);
            };
            if (!signatures(text).SequenceEqual(signatures(baseline)))
                throw new InvalidOperationException("The edited config changes a module type with an individually ignored source. Restore the generated definitions or change the Modules selection.");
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
        // When intentional omissions change the animation/controller inventory, compare
        // retained bindings with the generated, filtered baseline, rather than expecting
        // removed source controllers to still exist. Full unfiltered bindings are checked
        // before filtering. Reject module-order edits when numeric references are present.
        static void ValidateWeldRcsConfig(string text, string baseline)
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
                throw new InvalidOperationException("Weld RCS thruster, running effect or animation bindings changed in the edited config. Reset to generated RCS bindings.");
        }
        static void ValidateWeldFilteredBindings(string text, string baseline)
        {
            Func<string, ConfigNode[]> modules = value =>
            {
                ConfigNode root = ConfigNode.Parse(value);
                return WeldConfigModules(root.name == "PART" ? root : root.GetNode("PART")).ToArray();
            };
            var actual = modules(text);
            var expected = modules(baseline);
            var fields = new[] { "animationName", "deployAnimationName", "activeAnimationName", "pivotName", "raycastTransformName", "secondaryTransformName", "transformName", "weldFrameName", "weldLiftPointName", "weldPressurePointName", "seatPivotName", "CrewCapacity" }.Concat(WeldModuleIndexFields).ToArray();
            Func<ConfigNode, bool> bound = m => HasWeldAnimationName(m) || IsWeldAnimationGroup(m) || IsWeldNonTrackingSolar(m) ||
                IsWeldControlSurface(m) || IsWeldKerbalSeat(m) || IsWeldCargoBay(m) || IsWeldDockingNode(m) || WeldModuleIndexFields.Any(m.HasValue);
            Func<ConfigNode, string> signature = m => m.name + "|" + m.GetValue("name") + "|" +
                string.Join("|", fields.Select(f => string.Join("\u001f", m.GetValues(f))).ToArray());
            if (!actual.Where(bound).Select(signature).SequenceEqual(expected.Where(bound).Select(signature)) ||
                ((actual.Concat(expected).Any(m => WeldModuleIndexFields.Any(m.HasValue))) &&
                 !actual.Select(m => m.name + "|" + m.GetValue("name")).SequenceEqual(expected.Select(m => m.name + "|" + m.GetValue("name")))))
                throw new InvalidOperationException("Weld module bindings changed in the edited config. Reset to generated after changing ignored modules.");
        }
        static string WeldedText(List<WeldSource> sources, string name, string title, bool removeFunctionality, bool subassemblyOnly = false, bool sumInventories = false)
        {
            ConfigNode[] ignored;
            return WeldedTextWithFuel(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories, null, out ignored);
        }
        static string WeldedTextWithFuel(List<WeldSource> sources, string name, string title, bool removeFunctionality, bool subassemblyOnly, bool sumInventories, string fuelBlocks, out ConfigNode[] tanks, HashSet<string> ignoredModules = null)
        {
            var cfg = BuildWeldedConfig(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories);
            tanks = ApplyWeldFuelBlocks(cfg, fuelBlocks, name, removeFunctionality, subassemblyOnly);
            if (!removeFunctionality) ResolveWeldDockingIndices(cfg, sources, false);
            if (ignoredModules != null && ignoredModules.Count != 0)
            {
                var unfiltered = new StringBuilder(); WriteConfigNode(unfiltered, cfg, 0);
                ValidateWeldAnimationConfig(unfiltered.ToString(), sources, removeFunctionality);
                ApplyUserIgnoredWeldModules(cfg, ignoredModules);
            }
            var text = new StringBuilder(); WriteConfigNode(text, cfg, 0);
            return AddWeldReport(text.ToString(), sources, removeFunctionality, ignoredModules: ignoredModules);
        }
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

    internal sealed class StaticMuWriter
    {
        const int Child = 0, EndChild = 1, AnimationRecord = 2, Filter = 7, RendererRecord = 8, Materials = 10,
            SkinnedRendererRecord = 9, BoneWeights = 20, BindPoses = 21,
            Textures = 12, MeshStart = 13, Vertices = 14, UV = 15, UV2 = 16, Normals = 17,
            Tangents = 18, Triangles = 19, MeshEnd = 22, LightRecord = 23, TagLayer = 24, MeshColliderRecord = 25,
            SphereRecord = 26, CapsuleRecord = 27, BoxRecord = 28, VertexColors = 32;
        Part part;
        readonly string gameData, folder;
        readonly bool freezeEffects, removeIVA;
        bool bakeSkinnedMeshes; // Enabled only by SaveWelded, not single-part exports.
        Collider retainedWeldHatch;
        int writtenWeldHatches;
        int writtenWeldLadders;
        Dictionary<string, string> weldTransformNames;
        MorphedPartExporter.WeldSource currentWeldSource;
        List<MorphedPartExporter.WeldLegacyTransform> weldLegacyTransforms;
        // Dedicated export diagnostics stay enabled even with normal debug logging off.
        static readonly KSP_Log.Log WeldVariantLog = new KSP_Log.Log("PartSculptor", KSP_Log.Log.LEVEL.DETAIL);
        FaceMorphSupport morph;
        readonly List<Material> materials = new List<Material>();
        readonly List<Material> weldMaterialSnapshots = new List<Material>();
        int weldSourceIndex;
        bool weldLightSource;
        bool weldColorSource;
        readonly Dictionary<Material, Material> sourceMaterialCopies = new Dictionary<Material, Material>();
        readonly List<TextureRecord> textures = new List<TextureRecord>();
        int renderCount, solidCount;
        // Prepared once per source, only during export (never in the window GUI).
        readonly Dictionary<Collider, bool> exportColliders = new Dictionary<Collider, bool>();
        readonly Dictionary<Transform, List<KeyValuePair<Vector3, float>>> staticLegSpheres = new Dictionary<Transform, List<KeyValuePair<Vector3, float>>>();
        readonly HashSet<Collider> staticLegFeet = new HashSet<Collider>();
        readonly HashSet<Collider> staticLegWheelColliders = new HashSet<Collider>();
        // KSP uses layer 21 (Part Triggers) for EVA hatches and ladders.
        const int EvaTriggerLayer = 21;
        readonly Dictionary<Transform, string> weldEvaTags = new Dictionary<Transform, string>();
        readonly List<Collider> detachedEvaColliders = new List<Collider>();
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
        internal void SaveWelded(List<MorphedPartExporter.WeldSource> sources, string path, string name, Collider retainedHatch)
        {
            bakeSkinnedMeshes = true;
            retainedWeldHatch = retainedHatch;
            writtenWeldHatches = 0;
            writtenWeldLadders = 0;
            // Resolve and sample all clips before geometry/collider export.
            var animationCurves = PrepareWeldAnimationCurves(sources);
            try
            {
                using (var w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
                {
                    w.Write(76543); w.Write(5); w.Write(name);
                    TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    for (int i = 0; i < sources.Count; ++i)
                    {
                        var source = sources[i];
                        part = source.Part; morph = source.Morph; weldTransformNames = source.TransformNames;
                        currentWeldSource = source;
                        weldLegacyTransforms = source.LegacyTransforms;
                        weldSourceIndex = i;
                        if (MorphedPartExportWindow.logRcs)
                        // Compare authored nozzle frames with the loaded part in the
                        // same coordinate system, including mirrored source rotations.
                        foreach (var binding in source.RcsThrusterNames)
                        {
                            string target = source.RcsOriginalTargets[binding.Key];
                            int ordinal = 0;
                            foreach (Transform nozzle in source.Model.GetComponentsInChildren<Transform>(false))
                            {
                                if (nozzle.name != target || !nozzle.gameObject.activeInHierarchy ||
                                    nozzle.GetComponentInParent<Part>() != source.Part) continue;
                                Transform frame = sources[0].Part.transform;
                                WeldVariantLog.Info("[weld-rcs] source group=" + binding.Value + "; nozzle=" + ordinal++ +
                                    "; partPosition=" + frame.InverseTransformPoint(nozzle.position).ToString("F4") +
                                    "; partUp=" + frame.InverseTransformDirection(nozzle.up).ToString("F4") +
                                    "; partForward=" + frame.InverseTransformDirection(nozzle.forward).ToString("F4"));
                            }
                        }
                        weldLightSource = !removeIVA && source.MergedDefinitions.Keys.Any(MorphedPartExporter.IsWeldLightModule);
                        weldColorSource = !removeIVA && MorphedPartExporter.HasWeldColorChanger(source);
                        sourceMaterialCopies.Clear();
                        if (!source.Model.gameObject.activeInHierarchy)
                            throw new InvalidOperationException("Inactive source model: " + part.name);
                        if (MorphedPartExportWindow.logDetails) WeldVariantLog.Info("[weld-variant] " + name + "/" + i + " " + part.partInfo.name +
                            "; exporting live active GameObjects only");
                        if (MorphedPartExportWindow.logDetails) Welded.LogGeometryInventory(part, source.Model, "weld-source", name + "/" + i);
                        int beforeRender = renderCount, beforeSolid = solidCount;
                        staticLegSpheres.Clear();
                        staticLegFeet.Clear();
                        staticLegWheelColliders.Clear();
                        if (!source.CompoundVisualOnly) PrepareStaticLandingLegs(source.Model);
                        if (source.CompoundVisualOnly)
                        {
                            // Decorative links have no independent physics or EVA triggers.
                            exportColliders.Clear();
                            weldEvaTags.Clear();
                            detachedEvaColliders.Clear();
                            colliderDiagnostics.Clear();
                        }
                        else PrepareExportColliders(source.Model);
                        if (MorphedPartExportWindow.logColliders) WeldVariantLog.Info("[weld-physics] export source=" + part.partInfo.name +
                            "; selectedConfigPhysics=" + (source.Config.GetValue("PhysicsSignificance") ?? "(default)") +
                            "; livePhysics=" + part.PhysicsSignificance + "; liveMass=" + part.mass +
                            "; bakedMass=" + source.Mass + "; outputPhysics=0");
                        // Preserve editor-disabled solid door colliders if the matching
                        // prefab collider is enabled. Never recover inactive variants.
                        foreach (Collider c in source.Model.GetComponentsInChildren<Collider>(false))
                        {
                            if (source.CompoundVisualOnly || c == null || c.enabled || !c.gameObject.activeInHierarchy || c.GetComponentInParent<Part>() != part ||
                                exportColliders.ContainsKey(c) || FaceMorphSupport.IsAuxiliaryCollision(c.transform) ||
                                IsSurfaceAttachHelper(c.transform) || !SupportedCollider(c) ||
                                (morph != null && morph.IsReplacedExportCollider(c)) ||
                                !source.AnimatedWeldTransforms.Any(t => t == c.transform || c.transform.IsChildOf(t)) ||
                                IsMovingWeldDrillCollider(c)) continue;
                            Collider original = FindPrefabCollider(part, c);
                            if (original == null || !original.enabled || original.isTrigger || WeldEvaTag(c, original) != null) continue;
                            exportColliders.Add(c, false);
                            LogExportCollider(c, original, "recovered active animated solid collider");
                        }
                        // Keep every model-local transform (including the sculpted root scale),
                        // under a new wrapper in the reference part's coordinate system.
                        w.Write(Child);
                        TransformRecord(w, MorphedPartExporter.WeldWrapperName(source, i), source.Position, source.Rotation, Vector3.one, "Untagged", 0);
                        w.Write(Child); WriteObject(w, source.Model); w.Write(EndChild);
                        WriteLegacyTransforms(w, null);
                        WriteDetachedEvaColliders(w);
                        w.Write(EndChild);
                        if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true);
                        else if (solidCount == beforeSolid && HasAuthoredTriggerOnlyGeometry(source.Model))
                        {
                            ValidateGeometry(beforeRender, beforeSolid, true);
                            Log.Warning("[weld-collider] " + part.name + ": source has only authored trigger colliders; no solid collider added. " +
                                (removeIVA ? "Interaction triggers omitted in static snapshot." : "Interaction triggers remain non-solid."));
                        }
                        else ValidateGeometry(beforeRender, beforeSolid);
                        if (MorphedPartExportWindow.logColliders) WeldVariantLog.Info("[weld-physics] source=" + part.partInfo.name +
                            "; writtenSolidColliders=" + (solidCount - beforeSolid));
                        foreach (var entry in exportColliders)
                        {
                            Collider c = entry.Key;
                            if (MorphedPartExportWindow.logColliders) WeldVariantLog.Info("[weld-physics] export collider=" + ColliderPath(c.transform) +
                                "; type=" + c.GetType().Name + "; liveTrigger=" + c.isTrigger +
                                "; exportedTrigger=" + entry.Value + "; liveEnabled=" + c.enabled +
                                "; layer=" + c.gameObject.layer + "; scale=" + c.transform.lossyScale.ToString("F4") +
                                "; bounds=" + Welded.GeometryBounds(c.bounds));
                        }
                        foreach (Collider container in source.WeldCargoContainers)
                            if (!exportColliders.ContainsKey(container))
                                throw new InvalidOperationException("Cargo bay container collider was not exported: " + container.name);
                    }
                    if (solidCount == 0) throw new InvalidOperationException("The weld must contain at least one solid collider.");
                    WriteWeldAnimations(w, sources, animationCurves);
                    int expectedHatches = retainedWeldHatch == null ? 0 : 1;
                    if (writtenWeldHatches != expectedHatches)
                        throw new InvalidOperationException("Weld hatch selection changed during export. Expected " + expectedHatches + " hatch, wrote " + writtenWeldHatches + ". Reopen Weld parts.");
                    WeldVariantLog.Info("[weld-eva] total retained airlocks=" + writtenWeldHatches + "; ladders=" + writtenWeldLadders);
                    // One shared material/texture table for the entire MU, not one per part.
                    w.Write(Materials); w.Write(materials.Count);
                    foreach (Material material in materials) WriteMaterial(w, material);
                    w.Write(Textures); w.Write(textures.Count);
                    foreach (TextureRecord texture in textures) { w.Write(texture.FileName); w.Write(texture.Normal ? 1 : 0); }
                }
            }
            finally
            {
                foreach (Material snapshot in weldMaterialSnapshots) UnityEngine.Object.Destroy(snapshot);
                weldMaterialSnapshots.Clear();
                sourceMaterialCopies.Clear();
            }
        }
        // Unity's runtime API exposes clips and sampling, not the UnityEditor
        // curve-binding API. Sample only transforms on an isolated hierarchy;
        // never play an animation on a live craft or mutate its source objects.
        sealed class WeldSampleNode
        {
            internal Transform Source, Sample;
            internal string Path;
            internal bool ActiveSelf, Exported;
            internal Vector3 Position, Scale;
            internal Quaternion Rotation;
            internal float[,] Values;
            internal readonly List<WeldSampleChannel> Extra = new List<WeldSampleChannel>();
            internal Light SampleLight, SourceLight;
            internal MeshRenderer SampleRenderer, SourceRenderer;
            internal Material SampleMaterial;
        }
        sealed class WeldSampleChannel
        {
            internal string Property;
            internal int BindingType;
            internal Func<float> Read;
            internal float Baseline;
            internal float[] Values;
        }
        sealed class WeldSampleCurve
        {
            internal string Path, Property;
            internal int BindingType;
            internal float[] Times, Values;
        }
        static bool WeldAnimationOwns(Part owner, Transform t)
        {
            for (; t != null; t = t.parent)
            {
                Part p = t.GetComponent<Part>();
                if (p != null) return p == owner;
            }
            return false;
        }
        static string WeldAnimationPath(MorphedPartExporter.WeldSource source, Transform target, int sourceIndex)
        {
            var segments = new List<string>();
            for (Transform t = target; t != null; t = t.parent)
            {
                string name = MorphedPartExporter.WeldExportTransformName(source, t);
                if (name.Contains("/")) throw new InvalidOperationException("Invalid welded animation path: " + name);
                if (t != source.Model)
                {
                    int matches = 0;
                    foreach (Transform sibling in t.parent)
                        if (sibling.gameObject.activeInHierarchy && WeldAnimationOwns(source.Part, sibling) &&
                            MorphedPartExporter.WeldExportTransformName(source, sibling) == name) ++matches;
                    if (matches > 1)
                    {
                        // Unity paths cannot select a sibling by ordinal. Keep the shared
                        // nozzle name and introduce an identity parent in the MU only.
                        string wrapper;
                        if (!source.AnimationParents.TryGetValue(t, out wrapper))
                        {
                            int ordinal = source.AnimationParents.Count;
                            do { wrapper = "weld_anim_node_" + (++ordinal).ToString(CultureInfo.InvariantCulture); }
                            while (source.AnimationParents.ContainsValue(wrapper) ||
                                source.LegacyTransforms.Any(x => x.Name == wrapper) ||
                                source.Model.GetComponentsInChildren<Transform>(false).Any(x =>
                                    MorphedPartExporter.WeldExportTransformName(source, x) == wrapper));
                            source.AnimationParents.Add(t, wrapper);
                        }
                        segments.Add(name);
                        segments.Add(wrapper);
                        continue;
                    }
                    if (matches == 0) throw new InvalidOperationException("Missing welded animation target: " + name);
                }
                segments.Add(name);
                if (t == source.Model)
                {
                    segments.Add(MorphedPartExporter.WeldWrapperName(source, sourceIndex));
                    segments.Reverse();
                    return string.Join("/", segments.ToArray());
                }
            }
            throw new InvalidOperationException("Animation target is outside the welded model: " + target.name);
        }
        static void BuildWeldSampleHierarchy(MorphedPartExporter.WeldSource source, Transform live, Transform sample,
            List<WeldSampleNode> nodes)
        {
            sample.localPosition = live.localPosition;
            sample.localRotation = live.localRotation;
            sample.localScale = live.localScale;
            var node = new WeldSampleNode { Source = live, Sample = sample, ActiveSelf = live.gameObject.activeSelf,
                Exported = live.gameObject.activeInHierarchy, Position = live.localPosition, Rotation = live.localRotation, Scale = live.localScale };
            nodes.Add(node);
            foreach (Transform child in live)
            {
                if (!WeldAnimationOwns(source.Part, child)) continue;
                var clone = new GameObject(child.name);
                clone.hideFlags = HideFlags.HideAndDontSave;
                clone.transform.SetParent(sample, false);
                clone.SetActive(child.gameObject.activeSelf);
                BuildWeldSampleHierarchy(source, child, clone.transform, nodes);
            }
        }
        static void AddWeldSampleChannel(WeldSampleNode node, string property, int type, Func<float> read)
        {
            node.Extra.Add(new WeldSampleChannel { Property = property, BindingType = type, Read = read, Baseline = read() });
        }
        static void CopyWeldSampleLight(Light source, Light target)
        {
            target.type = source.type; target.intensity = source.intensity;
            target.range = source.range; target.color = source.color;
            target.spotAngle = source.spotAngle; target.enabled = false;
        }
        static void PrepareWeldLightSamples(List<WeldSampleNode> nodes)
        {
            foreach (WeldSampleNode node in nodes.Where(n => n.Exported))
            {
                node.SourceLight = node.Source.GetComponent<Light>();
                if (node.SourceLight != null)
                {
                    node.SampleLight = node.Sample.gameObject.AddComponent<Light>();
                    CopyWeldSampleLight(node.SourceLight, node.SampleLight);
                    Light l = node.SampleLight;
                    AddWeldSampleChannel(node, "m_Intensity", 2, () => l.intensity);
                    AddWeldSampleChannel(node, "m_Range", 2, () => l.range);
                    AddWeldSampleChannel(node, "m_SpotAngle", 2, () => l.spotAngle);
                    foreach (string component in new[] { "r", "g", "b", "a" })
                    {
                        string c = component;
                        AddWeldSampleChannel(node, "m_Color." + c, 2, () => c == "r" ? l.color.r : c == "g" ? l.color.g : c == "b" ? l.color.b : l.color.a);
                    }
                }
                // Only single-material mesh renderers can be sampled unambiguously.
                node.SourceRenderer = node.Source.GetComponent<MeshRenderer>();
                if (node.SourceRenderer == null || !node.SourceRenderer.enabled || node.SourceRenderer.sharedMaterials.Length != 1 || node.SourceRenderer.sharedMaterial == null) continue;
                MeshFilter originalFilter = node.Source.GetComponent<MeshFilter>();
                if (originalFilter == null || originalFilter.sharedMesh == null) continue;
                node.Sample.gameObject.AddComponent<MeshFilter>().sharedMesh = originalFilter.sharedMesh;
                node.SampleRenderer = node.Sample.gameObject.AddComponent<MeshRenderer>();
                node.SampleRenderer.enabled = false;
                node.SampleMaterial = new Material(node.SourceRenderer.sharedMaterial);
                node.SampleRenderer.sharedMaterial = node.SampleMaterial;
                foreach (string property in new[] { "_EmissiveColor", "_EmissionColor", "_Color", "_TintColor" })
                {
                    string prop = property;
                    if (!node.SampleMaterial.HasProperty(prop)) continue;
                    foreach (string component in new[] { "r", "g", "b", "a" })
                    {
                        string c = component;
                        AddWeldSampleChannel(node, "material." + prop + "." + c, 1, () => {
                            Color v = node.SampleRenderer.sharedMaterial.GetColor(prop);
                            return c == "r" ? v.r : c == "g" ? v.g : c == "b" ? v.b : v.a;
                        });
                    }
                }
            }
        }
        static void ResetWeldSamplePose(List<WeldSampleNode> nodes)
        {
            foreach (WeldSampleNode node in nodes)
            {
                node.Sample.localPosition = node.Position;
                node.Sample.localRotation = node.Rotation;
                node.Sample.localScale = node.Scale;
                node.Sample.gameObject.SetActive(node.ActiveSelf);
                if (node.SampleLight != null) CopyWeldSampleLight(node.SourceLight, node.SampleLight);
                if (node.SampleRenderer != null)
                    node.SampleRenderer.sharedMaterial.CopyPropertiesFromMaterial(node.SourceRenderer.sharedMaterial);
            }
        }
        static float[] WeldPose(Transform t, Quaternion previous)
        {
            Vector3 p = t.localPosition, s = t.localScale;
            Quaternion q = t.localRotation;
            // q and -q are the same rotation; keep continuous quaternion keys.
            if (Quaternion.Dot(previous, q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            return new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, s.x, s.y, s.z };
        }
        static readonly string[] WeldCurveProperties = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
        static List<WeldSampleCurve> SampleWeldAnimation(MorphedPartExporter.WeldAnimationBinding binding, int sourceIndex, float duration, bool sampleLight, bool sampleDrill)
        {
            var curves = new List<WeldSampleCurve>();
            var nodes = new List<WeldSampleNode>();
            GameObject root = new GameObject(binding.Animation.transform.name);
            root.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                BuildWeldSampleHierarchy(binding.Source, binding.Animation.transform, root.transform, nodes);
                if (sampleLight) PrepareWeldLightSamples(nodes);
                // Bone transforms are sampled by the same isolated hierarchy as rigid transforms.
                // Never sample a clip for a skin that will be baked into a rigid mesh.
                if (binding.Animation.GetComponentsInChildren<SkinnedMeshRenderer>(false).Any(r => r.enabled &&
                    WeldAnimationOwns(binding.Source.Part, r.transform) &&
                    (r.transform == binding.Source.Model || r.transform.IsChildOf(binding.Source.Model)) &&
                    !binding.Source.PreservedWeldSkins.Contains(r)))
                    throw new InvalidOperationException("Cannot export animation '" + binding.Clip.name + "': skin was not planned for native export.");
                double requested = Math.Ceiling(duration * Math.Max(60.0, binding.Clip.frameRate));
                if (double.IsNaN(requested) || double.IsInfinity(requested) || requested > 3600 || requested * (nodes.Count + nodes.Sum(n => n.Extra.Count)) > 2000000)
                    throw new InvalidOperationException("Weld animation is too large to sample safely: " + binding.Clip.name);
                int steps = Math.Max(1, (int)requested);
                float[] times = new float[steps + 1];
                foreach (WeldSampleNode node in nodes) if (node.Exported)
                {
                    node.Values = new float[steps + 1, 10];
                    foreach (var channel in node.Extra) channel.Values = new float[steps + 1];
                }
                for (int frame = 0; frame <= steps; ++frame)
                {
                    float fraction = (float)frame / steps;
                    times[frame] = duration * fraction;
                    ResetWeldSamplePose(nodes);
                    binding.Clip.SampleAnimation(root, binding.Clip.length * fraction);
                    foreach (WeldSampleNode node in nodes)
                    {
                        if (node.Sample.gameObject.activeSelf != node.ActiveSelf)
                            throw new InvalidOperationException("Animation '" + binding.Clip.name + "' changes object activation; inactive geometry is not exported.");
                        if (!node.Exported) continue;
                        Quaternion previous = frame == 0 ? node.Rotation : new Quaternion(node.Values[frame - 1, 3], node.Values[frame - 1, 4],
                            node.Values[frame - 1, 5], node.Values[frame - 1, 6]);
                        float[] pose = WeldPose(node.Sample, previous);
                        for (int axis = 0; axis < pose.Length; ++axis) node.Values[frame, axis] = pose[axis];
                        foreach (var channel in node.Extra) channel.Values[frame] = channel.Read();
                    }
                }
                foreach (WeldSampleNode node in nodes.Where(n => n.Exported))
                {
                    // Compare against the current static transform. Unanimated
                    // components stay exactly as in the live sculpted model.
                    float[] baseline = WeldPose(node.Source, node.Rotation);
                    bool[] changed = new bool[10];
                    for (int axis = 0; axis < 10; ++axis)
                        for (int frame = 0; frame <= steps; ++frame)
                            if (Mathf.Abs(node.Values[frame, axis] - baseline[axis]) > 0.000001f) { changed[axis] = true; break; }
                    if (changed.Skip(3).Take(4).Any(v => v)) for (int axis = 3; axis <= 6; ++axis) changed[axis] = true;
                    foreach (var channel in node.Extra)
                        if (channel.Values.Any(v => Mathf.Abs(v - channel.Baseline) > 0.000001f))
                            curves.Add(new WeldSampleCurve { Path = WeldAnimationPath(binding.Source, node.Source, sourceIndex),
                                Property = channel.Property, BindingType = channel.BindingType, Times = times, Values = channel.Values });
                    if (!changed.Any(v => v)) continue;
                    node.Path = WeldAnimationPath(binding.Source, node.Source, sourceIndex);
                    binding.Source.AnimatedWeldTransforms.Add(node.Source);
                    if (sampleDrill && node.Source != binding.Source.Model)
                        binding.Source.DrillAnimatedWeldTransforms.Add(node.Source);
                    for (int axis = 0; axis < 10; ++axis)
                    {
                        if (!changed[axis]) continue;
                        var values = new float[steps + 1];
                        for (int frame = 0; frame <= steps; ++frame) values[frame] = node.Values[frame, axis];
                        curves.Add(new WeldSampleCurve { Path = node.Path, Property = WeldCurveProperties[axis], Times = times, Values = values });
                    }
                }
                if (curves.Count == 0)
                    throw new InvalidOperationException("Animation '" + binding.Clip.name + "' has no exportable active " + (sampleLight ? "light, emissive or transform" : "transform") + " curves. Unsupported animation bindings cannot be welded.");
                return curves;
            }
            finally
            {
                foreach (var node in nodes)
                {
                    Material current = node.SampleRenderer == null ? null : node.SampleRenderer.sharedMaterial;
                    if (current != null && current != node.SampleMaterial && current != node.SourceRenderer.sharedMaterial)
                        UnityEngine.Object.DestroyImmediate(current);
                    if (node.SampleMaterial != null) UnityEngine.Object.DestroyImmediate(node.SampleMaterial);
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        static Dictionary<MorphedPartExporter.WeldAnimationGroup, List<WeldSampleCurve>> PrepareWeldAnimationCurves(List<MorphedPartExporter.WeldSource> sources)
        {
            var result = new Dictionary<MorphedPartExporter.WeldAnimationGroup, List<WeldSampleCurve>>();
            foreach (var group in sources.SelectMany(s => s.OwnedAnimationGroups))
            {
                var curves = new List<WeldSampleCurve>();
                var paths = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in group.Bindings)
                    foreach (WeldSampleCurve curve in SampleWeldAnimation(binding, sources.IndexOf(binding.Source), group.Duration,
                        MorphedPartExporter.IsWeldLightModule(group.Module) || MorphedPartExporter.IsAnimatedWeldRcs(group.Module),
                        MorphedPartExporter.IsWeldAnimationGroup(group.Module) && MorphedPartExporter.HasWeldDrillImpact(group.Source)))
                    {
                        if (!paths.Add(curve.Path + "\n" + curve.Property))
                            throw new InvalidOperationException("Overlapping animation bindings for '" + group.Name + "': " + curve.Path);
                        curves.Add(curve);
                    }
                result.Add(group, curves);
            }
            return result;
        }
        void WriteWeldAnimations(BinaryWriter w, List<MorphedPartExporter.WeldSource> sources,
            Dictionary<MorphedPartExporter.WeldAnimationGroup, List<WeldSampleCurve>> animationCurves)
        {
            var groups = sources.SelectMany(s => s.OwnedAnimationGroups).ToArray();
            if (groups.Length == 0) return;
            // Native MU animation record (2): clips, then default clip and
            // autoplay byte. All paths are relative to this one welded MU root.
            w.Write(AnimationRecord); w.Write(groups.Length);
            foreach (var group in groups)
            {
                var curves = animationCurves[group];
                w.Write(group.Name);
                // Clip bounds are not used for rigid transform curves; retain
                // a finite placeholder (there is no exported skin animation).
                V(w, Vector3.zero); V(w, Vector3.zero);
                w.Write((int)group.Wrap); w.Write(curves.Count);
                foreach (WeldSampleCurve curve in curves)
                {
                    w.Write(curve.Path); w.Write(curve.Property);
                    w.Write(curve.BindingType); // MU transform (0), material (1), light (2) binding
                    w.Write((int)WrapMode.ClampForever); w.Write((int)WrapMode.ClampForever);
                    w.Write(curve.Times.Length);
                    for (int i = 0; i < curve.Times.Length; ++i)
                    {
                        float incoming = i > 0 ? (curve.Values[i] - curve.Values[i - 1]) / (curve.Times[i] - curve.Times[i - 1]) : 0;
                        float outgoing = i + 1 < curve.Times.Length ? (curve.Values[i + 1] - curve.Values[i]) / (curve.Times[i + 1] - curve.Times[i]) : 0;
                        F(w, curve.Times[i]); F(w, curve.Values[i]); F(w, incoming); F(w, outgoing); w.Write(0);
                    }
                }
                if (MorphedPartExportWindow.logAnimations) WeldVariantLog.Info("[weld-animation] clip=" + group.Name + "; original=" + group.OriginalName +
                    "; sources=" + group.Bindings.Count + "; curves=" + curves.Count + "; duration=" + group.Duration);
            }
            w.Write(groups[0].Name); w.Write((byte)0); // stock modules control playback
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

        // The editor can change collider state and layers. Prefer a live EVA
        // tag, then the exact same collider on the loaded part prefab. Never
        // infer an EVA tag merely from a mesh name or layer.
        string WeldEvaTag(Collider live, Collider original)
        { return WeldEvaTag(part, live, original); }
        static string WeldEvaTag(Part owner, Collider live, Collider original)
        {
            // KSP's actual hatch reference is authoritative even when an editor
            // tool has temporarily changed the tag on the live object.
            if (owner.airlock == live.transform) return "Airlock";
            return EvaTag(live.gameObject.tag) ?? (original == null ? null : EvaTag(original.gameObject.tag));
        }

        static bool OwnedEvaCollider(Part owner, Transform t)
        {
            for (; t != null; t = t.parent)
            {
                Part nearest = t.GetComponent<Part>();
                if (nearest != null) return nearest == owner;
            }
            return false;
        }

        bool CanRecoverEva(Collider live, Collider original)
        { return CanRecoverEva(part, live, original); }
        static bool CanRecoverEva(Part owner, Collider live, Collider original)
        {
            // Editor-disabled triggers can have no enabled prefab counterpart
            // (e.g. a runtime-created hatch). An explicit live trigger tag or
            // stock primary hatch is sufficient; don't recover arbitrary solids.
            return live.enabled || owner.airlock == live.transform ||
                (WeldEvaTag(owner, live, original) == "Ladder" && original != null && original.isTrigger) ||
                (EvaTag(live.gameObject.tag) != null && live.isTrigger) ||
                (original != null && original.enabled && original.isTrigger);
        }

        // Use the same tag, ownership, recovery and shape checks as MU export.
        // One candidate per hatch transform; prefer active supported triggers.
        internal static List<Collider> GetWeldHatches(IEnumerable<Part> parts)
        {
            var result = new List<Collider>();
            if (parts == null) return result;
            foreach (Part owner in parts)
            {
                if (owner == null || MorphedPartExporter.HasWeldCompound(owner)) continue;
                var active = new List<Collider>();
                Collider primary = null;
                var seen = new Dictionary<Transform, int>();
                foreach (Collider c in owner.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.transform == owner.transform || !OwnedEvaCollider(owner, c.transform) ||
                        IsSurfaceAttachHelper(c.transform)) continue;
                    Collider original = FindPrefabCollider(owner, c);
                    if (WeldEvaTag(owner, c, original) != "Airlock" || !CanRecoverEva(owner, c, original)) continue;
                    if (c.gameObject.activeInHierarchy)
                    {
                        int index;
                        if (!seen.TryGetValue(c.transform, out index))
                        {
                            seen.Add(c.transform, active.Count);
                            active.Add(c);
                        }
                        else if (!SupportedCollider(active[index]) && SupportedCollider(c)) active[index] = c;
                    }
                    else if (owner.airlock == c.transform && (primary == null || (!SupportedCollider(primary) && SupportedCollider(c)))) primary = c;
                }
                if (active.Count != 0) result.AddRange(active);
                else if (primary != null) result.Add(primary);
            }
            return result;
        }

        internal static string WeldHatchLabel(Collider hatch, List<Part> vesselRows)
        {
            if (hatch == null) return "(Hatch no longer available)";
            Part owner = hatch.GetComponentInParent<Part>();
            // GetComponentInParent can omit an inactive object; find its owning part explicitly.
            if (owner == null)
                for (Transform t = hatch.transform; t != null && owner == null; t = t.parent) owner = t.GetComponent<Part>();
            int row = vesselRows.IndexOf(owner) + 1;
            string title = owner != null && owner.partInfo != null ? owner.partInfo.title : "Unknown part";
            return "Part #" + row + ": " + title + " — " + ColliderPath(hatch.transform) +
                (CanExportWeldHatch(hatch) ? "" : " [Unsupported hatch collider]");
        }

        internal static bool CanExportWeldHatch(Collider hatch)
        { return hatch != null && SupportedCollider(hatch); }

        internal static Collider ReferenceWeldHatch(Part anchor, IEnumerable<Collider> hatches)
        {
            if (anchor == null || hatches == null) return null;
            // Prefer the stock primary airlock when it is among the eligible
            // hatches. Otherwise use a supported hatch on the same part.
            var owned = hatches.Where(c => c != null && OwnedEvaCollider(anchor, c.transform)).ToList();
            return owned.FirstOrDefault(c => c.transform == anchor.airlock && CanExportWeldHatch(c)) ??
                owned.FirstOrDefault(CanExportWeldHatch) ?? owned.FirstOrDefault();
        }

        internal static Collider ResolveWeldHatch(Part anchor, IEnumerable<Part> parts, bool staticOnly, Collider selected)
        {
            if (staticOnly) return null;
            List<Collider> hatches = GetWeldHatches(parts);
            Collider preferred = ReferenceWeldHatch(anchor, hatches);
            if (preferred == null && selected != null && !hatches.Contains(selected))
                throw new InvalidOperationException("The selected hatch is no longer available. Review the hatch selection.");
            if (preferred == null && hatches.Count > 1 && selected == null)
                throw new InvalidOperationException("Multiple hatches found. Select one hatch before welding.");
            Collider retained = preferred != null ? preferred : (selected != null ? selected : hatches.FirstOrDefault());
            if (retained != null && !CanExportWeldHatch(retained))
                throw new InvalidOperationException("Unsupported hatch collider: " + ColliderPath(retained.transform));
            return retained;
        }

        // Recover an editor-hidden ladder on the retained hatch's source part.
        // Do not resurrect ladders belonging to an inactive model variant: every
        // inactive ancestor must be active in the authored prefab, or be the
        // selected hatch itself. Require an explicit ladder tag/trigger match.
        bool CanRecoverInactiveHatchLadder(Collider c, Collider original)
        {
            if (retainedWeldHatch == null || !OwnedEvaCollider(part, retainedWeldHatch.transform) ||
                WeldEvaTag(c, original) != "Ladder") return false;
            if (original == null || !original.isTrigger || EvaTag(original.gameObject.tag) != "Ladder") return false;
            for (Transform t = c.transform; t != null && t != part.transform; t = t.parent)
            {
                if (t.gameObject.activeSelf || t == retainedWeldHatch.transform) continue;
                Transform prefab = FaceMorphSupport.PrefabTransform(part, t);
                if (prefab == null || !prefab.gameObject.activeSelf) return false;
                // Only the ladder object itself or a tagged EVA ancestor may
                // be inactive; a disabled visual branch may be another variant.
                if (t != c.transform && EvaTag(prefab.gameObject.tag) == null) return false;
            }
            return true;
        }

        void PrepareDetachedEvaColliders(Transform model)
        {
            if (!bakeSkinnedMeshes || removeIVA) return;
            bool hasActiveHatch = weldEvaTags.Values.Contains("Airlock");
            foreach (Collider c in part.GetComponentsInChildren<Collider>(true)
                .Where(c => c != null).OrderByDescending(c => c.gameObject.activeInHierarchy))
            {
                if (c.transform == part.transform || !OwnedEvaCollider(part, c.transform) || exportColliders.ContainsKey(c) ||
                    IsSurfaceAttachHelper(c.transform)) continue;
                Collider original = FindPrefabCollider(part, c);
                string tag = WeldEvaTag(c, original);
                if (tag == null) continue;
                if (tag == "Airlock" && c != retainedWeldHatch) continue;
                bool insideModel = c.transform == model || c.transform.IsChildOf(model);
                bool active = c.gameObject.activeInHierarchy;
                // Never resurrect an inactive variant just because it has a
                // hatch. Only recover the stock-selected hatch if no active
                // hatch was captured. Active triggers outside model are valid.
                bool primaryRecovery = tag == "Airlock" && part.airlock == c.transform && !hasActiveHatch;
                WeldVariantLog.Info("[weld-eva] candidate omitted by normal traversal; path=" + ColliderPath(c.transform) +
                    "; tag=" + tag + "; active=" + active + "; insideModel=" + insideModel + "; primary=" + (part.airlock == c.transform));
                bool ladderRecovery = !active && tag == "Ladder" && CanRecoverInactiveHatchLadder(c, original);
                if ((!active && !primaryRecovery && !ladderRecovery) || (insideModel && active)) continue;
                if (!CanRecoverEva(c, original) || !SupportedCollider(c))
                {
                    WeldVariantLog.Info("[weld-eva] cannot recover trigger; path=" + ColliderPath(c.transform) +
                        "; supported=" + SupportedCollider(c) + "; recoverable=" + CanRecoverEva(c, original));
                    continue;
                }
                detachedEvaColliders.Add(c);
                weldEvaTags[c.transform] = tag;
                if (tag == "Airlock") hasActiveHatch = true;
                WeldVariantLog.Info("[weld-eva] recovered separate trigger; path=" + ColliderPath(c.transform) + "; tag=" + tag);
            }
            WeldVariantLog.Info("[weld-eva] source=" + weldSourceIndex + "; part=" + part.partInfo.name +
                "; crew=" + part.CrewCapacity + "; stockAirlock=" + (part.airlock == null ? "null" : ColliderPath(part.airlock)) +
                "; exportedHatches=" + weldEvaTags.Values.Count(t => t == "Airlock") +
                "; exportedLadders=" + weldEvaTags.Values.Count(t => t == "Ladder") + "; detachedTriggers=" + detachedEvaColliders.Count);
        }

        void WriteDetachedEvaColliders(BinaryWriter w)
        {
            int index = 0;
            foreach (Collider c in detachedEvaColliders)
            {
                // Reproduce the full local TRS chain under the welded source
                // wrapper. This avoids lossyScale decomposition and preserves
                // rotations under nonuniform scales. Write ONLY the collider,
                // never meshes, materials, or inactive visual siblings.
                var chain = new List<Transform>();
                for (Transform t = c.transform; t != null && t != part.transform; t = t.parent) chain.Add(t);
                if (chain.Count == 0) continue;
                w.Write(Child);
                TransformRecord(w, "weld_eva_trigger_" + index++, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                for (int i = chain.Count - 1; i >= 0; --i)
                {
                    Transform t = chain[i];
                    w.Write(Child);
                    TransformRecord(w, t.name, t.localPosition, t.localRotation, t.localScale,
                        i == 0 ? weldEvaTags[c.transform] : "Untagged", i == 0 ? EvaTriggerLayer : 0);
                }
                WriteCollider(w, c, true);
                if (weldEvaTags[c.transform] == "Airlock") ++writtenWeldHatches;
                else if (weldEvaTags[c.transform] == "Ladder") ++writtenWeldLadders;
                for (int i = 0; i <= chain.Count; ++i) w.Write(EndChild);
            }
        }

        // Moving drill tips must be able to penetrate terrain. The MU collider
        // record cannot preserve the enabled flag of an editor-disabled collider.
        // Restrict the exception to moving branches of retained drill group clips;
        // the stationary drill body and other parts keep their normal physics.
        bool IsMovingWeldDrillCollider(Collider c)
        {
            return bakeSkinnedMeshes && !removeIVA && currentWeldSource != null &&
                currentWeldSource.DrillAnimatedWeldTransforms.Any(t =>
                    t == c.transform || c.transform.IsChildOf(t));
        }

        // A static weld has no wheel controller. Preserve the authored foot shape
        // even if the controller disabled it in the editor. If no foot shape is
        // available, serialize a solid sphere at the current wheel transform.
        // Never add components to the live craft or its prefab.
        void PrepareStaticLandingLegs(Transform model)
        {
            ConfigNode config = part.partInfo.partConfig;
            if (config == null) return;
            Transform[] owned = model.GetComponentsInChildren<Transform>(false)
                .Where(t => t.GetComponentInParent<Part>() == part).ToArray();
            foreach (ConfigNode module in config.GetNodes("MODULE"))
            {
                if (module.GetValue("name") != "ModuleWheelBase" ||
                    !string.Equals(module.GetValue("wheelType"), "LEG", StringComparison.OrdinalIgnoreCase)) continue;
                string wheelName = module.GetValue("wheelColliderTransformName");
                string footName = module.GetValue("clipObject");
                var wheels = owned.Where(t => t.name == wheelName).ToArray();
                if (wheels.Length != 1)
                    throw new InvalidOperationException("Static landing leg requires one active wheel transform: " + part.name + "/" + wheelName);
                Transform wheel = wheels[0];
                WheelCollider native = wheel.GetComponent<WheelCollider>();
                if (native != null) staticLegWheelColliders.Add(native);
                var feet = owned.Where(t => !string.IsNullOrEmpty(footName) && t.name == footName).ToArray();
                if (feet.Length > 1)
                    throw new InvalidOperationException("Ambiguous static landing foot: " + part.name + "/" + footName);
                if (feet.Length == 1)
                {
                    foreach (Collider c in feet[0].GetComponentsInChildren<Collider>(false))
                        if (c.GetComponentInParent<Part>() == part && SupportedCollider(c) &&
                            !IsSurfaceAttachHelper(c.transform) && WeldEvaTag(c, FindPrefabCollider(part, c)) == null &&
                            (morph == null || !morph.IsReplacedExportCollider(c))) staticLegFeet.Add(c);
                    if (staticLegFeet.Any(c => c.transform == feet[0] || c.transform.IsChildOf(feet[0])))
                    {
                        Log.Info("[weld-leg] preserving authored foot: " + ColliderPath(feet[0]));
                        continue;
                    }
                }
                float radius;
                Vector3 center = Vector3.zero;
                if (native != null) { radius = native.radius; center = native.center; }
                else
                {
                    bool fit;
                    if (bool.TryParse(module.GetValue("FitWheelColliderToMesh"), out fit) && fit)
                        throw new InvalidOperationException("Cannot resolve mesh-fitted static landing foot: " + part.name);
                    if (!float.TryParse(module.GetValue("radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out radius))
                        throw new InvalidOperationException("Missing static landing foot radius: " + part.name);
                    string raw = module.GetValue("center");
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        string[] values = raw.Split(',');
                        float x, y, z;
                        if (values.Length != 3 || !float.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                            !float.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                            !float.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                            throw new InvalidOperationException("Invalid static landing foot center: " + part.name);
                        center = new Vector3(x, y, z);
                    }
                }
                if (!(radius > 0) || float.IsInfinity(radius) || float.IsNaN(center.sqrMagnitude) || float.IsInfinity(center.sqrMagnitude))
                    throw new InvalidOperationException("Invalid static landing foot geometry: " + part.name);
                List<KeyValuePair<Vector3, float>> proxies;
                if (!staticLegSpheres.TryGetValue(wheel, out proxies))
                    staticLegSpheres.Add(wheel, proxies = new List<KeyValuePair<Vector3, float>>());
                proxies.Add(new KeyValuePair<Vector3, float>(center, radius));
                Log.Info("[weld-leg] solid sphere proxy: " + ColliderPath(wheel) + "; radius=" + radius + "; center=" + center);
            }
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

        void WriteLegacyTransforms(BinaryWriter w, Transform parent)
        {
            if (weldLegacyTransforms == null) return;
            foreach (var effect in weldLegacyTransforms)
                if (ReferenceEquals(effect.Parent, parent))
                {
                    w.Write(Child);
                    TransformRecord(w, effect.Name, effect.Position, effect.Rotation, effect.Scale, "Untagged", 0);
                    w.Write(EndChild);
                }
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
        void WriteWeldLight(BinaryWriter w, Light light)
        {
            // MU v5 LIGHT record (23). There is no enabled flag in the format;
            // ModuleLight controls on/off after loading. Keep editor-disabled lights.
            w.Write(LightRecord); w.Write((int)light.type);
            float intensity = light.intensity;
            // The stock controller caches its authored brightness before dimming.
            // Use that value when available, rather than baking a transient off-state.
            foreach (ModuleLight controller in part.Modules.Cast<PartModule>().OfType<ModuleLight>())
            {
                if (controller.lights == null || controller.brightnessLevels == null) continue;
                int slot = controller.lights.IndexOf(light);
                if (slot >= 0 && slot < controller.brightnessLevels.Count && controller.brightnessLevels[slot] > 0)
                { intensity = controller.brightnessLevels[slot]; break; }
            }
            // Some editor controllers dim the light to zero rather than merely disabling it.
            // Recover a positive authored intensity from the matching prefab, if present.
            if (intensity <= 0)
            {
                Transform original = FaceMorphSupport.PrefabTransform(part, light.transform);
                Light authored = original == null ? null : original.GetComponent<Light>();
                if (authored != null && authored.intensity > 0) intensity = authored.intensity;
            }
            F(w, intensity); F(w, light.range);
            Color c = light.color;
            V4(w, new Vector4(c.r, c.g, c.b, c.a));
            w.Write(unchecked((uint)light.cullingMask)); F(w, light.spotAngle);
            WeldVariantLog.Info("[weld-light] exported Light=" + ColliderPath(light.transform) + "; enabled=" + light.enabled + "; liveIntensity=" + light.intensity + "; exportedIntensity=" + intensity +
                "; type=" + light.type + "; range=" + light.range + "; spotAngle=" + light.spotAngle +
                "; color=" + light.color + "; cullingMask=" + light.cullingMask + "; forward=" + light.transform.forward.ToString("F4"));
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
        void WriteNativeWeldSkin(BinaryWriter w, SkinnedMeshRenderer skin)
        {
            WriteVisualMesh(w, skin, skin.sharedMesh, skin);
            WeldVariantLog.Info("[weld-skin] source=" + weldSourceIndex + "; mesh=" + skin.name + "; bones=" + skin.bones.Length);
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
        Material SnapshotWeldMaterial(Renderer renderer, int slot, Material original)
        {
            // Unity's per-material block overrides the renderer-wide block. Read both
            // without instantiating renderer.materials or touching the editor model.
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, slot);
            if (block.isEmpty) renderer.GetPropertyBlock(block);
            if (block.isEmpty || original.shader == null)
            {
                // Do not defer reading a live/shared material until the end of
                // the whole weld, when a different source instance may own it.
                Material liveCopy = CopySourceMaterial(original);
                LogWeldMaterial(renderer, slot, liveCopy, "live material");
                return liveCopy;
            }
            Material snapshot = null;
            Shader shader = original.shader;
            for (int i = 0; i < shader.GetPropertyCount(); ++i)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                string property = shader.GetPropertyName(i);
                Texture texture = block.GetTexture(property);
                Vector4 st = block.GetVector(property + "_ST");
                // Unity 2019 returns null/zero for absent block properties. Do not
                // bake transient editor highlight colors or overwrite unset UVs.
                if (texture == null && st == Vector4.zero) continue;
                if (snapshot == null)
                {
                    snapshot = new Material(original);
                    weldMaterialSnapshots.Add(snapshot);
                }
                if (texture != null) snapshot.SetTexture(property, texture);
                if (st != Vector4.zero)
                {
                    snapshot.SetTextureScale(property, new Vector2(st.x, st.y));
                    snapshot.SetTextureOffset(property, new Vector2(st.z, st.w));
                }
            }
            if (snapshot == null)
            {
                snapshot = CopySourceMaterial(original);
            }
            LogWeldMaterial(renderer, slot, snapshot, "live material/property block");
            return snapshot;
        }
        Material CopySourceMaterial(Material original)
        {
            if (weldLightSource || weldColorSource)
            {
                var independent = new Material(original);
                weldMaterialSnapshots.Add(independent);
                return independent;
            }
            Material copy;
            if (!sourceMaterialCopies.TryGetValue(original, out copy))
            {
                copy = new Material(original);
                sourceMaterialCopies.Add(original, copy);
                weldMaterialSnapshots.Add(copy);
            }
            return copy;
        }
        void LogWeldMaterial(Renderer renderer, int slot, Material material, string basis)
        {
            Texture main = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            if (MorphedPartExportWindow.logDetails) WeldVariantLog.Info("[weld-variant] source=" + weldSourceIndex + "; part=" + part.partInfo.name + "; mesh=" + ColliderPath(renderer.transform) +
                "; slot=" + slot + "; material=" + material.name + "; mainTexture=" + (main == null ? "(none)" : main.name) + "; " + basis);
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
        static void WriteWeldTextureSnapshot(Texture tex, string destination)
        {
            var source = tex as Texture2D;
            if (source == null || source.width <= 0 || source.height <= 0)
                throw new InvalidOperationException("Cannot snapshot welded texture: " + tex.name);
            // Read back the actual texture, not an unrelated file with a matching
            // basename. This supports non-readable imported/embedded textures too.
            // Use the standard color target for PNGs, preserving alpha. The fallback
            // is an 8-bit color snapshot, not a lossless compressed/HDR asset copy.
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            RenderTexture target = null;
            Texture2D snapshot = null;
            try
            {
                target = RenderTexture.GetTemporary(source.width, source.height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear && target.sRGB;
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                snapshot = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                snapshot.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                snapshot.Apply(false, false);
                byte[] png = snapshot.EncodeToPNG();
                if (png == null || png.Length == 0) throw new InvalidOperationException("PNG encoding returned no data.");
                File.WriteAllBytes(destination, png);
                WeldVariantLog.Info("[weld-texture] captured live texture: " + tex.name +
                    "; size=" + source.width + "x" + source.height + "; file=" + Path.GetFileName(destination));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Cannot snapshot welded texture '" + tex.name + "': " + ex.Message, ex);
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (snapshot != null) UnityEngine.Object.Destroy(snapshot);
            }
        }
        static bool MatchesTexture(string file, string prefix, Texture tex, bool normal)
        {
            string relative = file.Substring(prefix.Length).Replace('\\', '/');
            string url = relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
            return GameDatabase.Instance.GetTexture(url, normal) == tex;
        }
    }
}
