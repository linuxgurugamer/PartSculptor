// Selection state, pending edits, user options and session lifetime.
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
        // Session-only acknowledgment; debug.txt is an optional developer bypass.
        static bool weldIntroAcknowledged, weldIntroOpen;
        static bool weldIntroChecked, weldIntroContinue, weldIntroLocked;
        static bool weldIntroReachedBottom;
        static Part weldIntroAnchor;
        static Rect weldIntroWindow;
        static Vector2 weldIntroScroll;
        static string weldIntroText;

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

        static string WeldConfigBasis()
        {
            return weldUseOriginalConfig ? "original files before ModuleManager" : "loaded configs after ModuleManager";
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
    }

    internal static partial class MorphedPartExporter
    {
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
    }
}
