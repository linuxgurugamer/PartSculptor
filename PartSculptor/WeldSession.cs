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
    internal static partial class WeldedPartExportWindow
    {
        // Session-only acknowledgment; debug.txt is an optional developer bypass.
        private static bool weldIntroAcknowledged, weldIntroOpen;
        private static bool weldIntroChecked, weldIntroContinue, weldIntroLocked;
        private static bool weldIntroReachedBottom;
        private static Part weldIntroAnchor;
        private static Rect weldIntroWindow;
        private static Vector2 weldIntroScroll;
        private static string weldIntroText;

        private const float PreferredWidth = 600f, PreferredHeight = 480f;
        private const float ScreenMargin = 8f, Padding = 12f, TitleHeight = 28f, FooterHeight = 44f;
        private static Rect window = new Rect(180, 160, PreferredWidth, PreferredHeight);
        private const float WeldResizeGrip = 22f, WeldMinWidth = 480f, WeldMinHeight = 320f;
        private static Vector2 weldWindowSize = new Vector2(PreferredWidth, PreferredHeight);
        private static Vector2 weldResizeMouse, weldResizeStart, weldResizeRequested;
        private static int weldResizeControl;
        private static bool weldResizePending;
        internal static WeldSession session { get; private set; } = new WeldSession();
        private static string status = "";
        private const string WeldReStockInstalledStatus = "ReStock installed: Using After ModuleManager patches for all welded parts.";
        private static bool failed;
        private const int PreviewWindowId = 0x514348;
        private static Rect previewWindow = new Rect(150, 100, 760, 600);
        private static bool previewOpen;
        private static bool? requestedPreview;
        private static Vector2 previewScroll;
        private static string previewText, previewBaseline, previewStatus;
        private static bool confirmWeldWarning;
        private static bool weldRequiresPatchedConfig;
        private static bool RemoveWeldIVAAndCrew => session.RemoveFunctionality && !session.KeepIVAAndCrew;

        private enum WeldTab
        {
            PartSelection, ModWarnings, Instructions, Settings, Warnings, Errors, Weld
        }
        private static readonly string[] WeldTabLabels = { "Part Selection", "Mod Warnings", "Instructions", "Weld Settings", "Warnings", "Errors", "Weld" };
        private static bool showWeldHelpButton;
        private static WeldTab weldReturnTab;
        private static WeldTab[] weldVisibleTabs;
        private static string[] weldVisibleTabLabels;
        private static WeldTab[] VisibleWeldTabs(bool hasModWarnings)
        {
            return Enumerable.Range(0, WeldTabLabels.Length).Select(i => (WeldTab)i)
                .Where(tab => tab != WeldTab.Instructions &&
                    (tab != WeldTab.ModWarnings || hasModWarnings)).ToArray();
        }
        private static bool weldReStockInstalled, weldFreeIVAInstalled;
        private static bool HasWeldModWarnings => weldReStockInstalled || weldFreeIVAInstalled;
        private static WeldTab weldTab;
        private static WeldTab? requestedWeldTab;
        private const string WeldingInstructionsFile = "GameData/PartSculptor/PluginData/WeldingInstructions.md";
        private sealed class WeldInstructionLine
        {
            internal int Heading;
            internal string Text;
        }
        private static List<WeldInstructionLine> weldInstructionLines;
        private static string weldInstructionsError;
        private static string weldInstructionsPreferenceError;
        private static bool weldModulesDirty = true, forceWeldRefresh;
        private static WeldPlan reviewedPlan;
        private static string reviewedFailure, reviewedNameError;

        private static void RequestWeldRefresh()
        {
            // Explicit refresh rechecks the same inputs without discarding manual edits.
            session.Configs.Clear();
            forceWeldRefresh = weldModulesDirty = weldCacheDirty = true;
            nextWeldDirtyRefresh = 0f;
        }
        // Apply changes on Layout so IMGUI row counts remain stable for Repaint.
        private static string weldModuleFilterInput = "", weldModuleFilter = "";
        private static int weldModulesRevision;
        private static WeldModuleAudit weldModules => session.Plan?.Audit;
        private static string weldModulesError;
        private static bool weldShowPartModules, weldShowPartModulesInput, weldHasIgnoredModules;
        // View-only state. Commit requested expansion changes on Layout to keep
        // the immediate-mode control tree identical during input and Repaint.
        private static readonly HashSet<Part> weldCollapsedModuleParts = new HashSet<Part>();
        private static readonly HashSet<Part> requestedCollapsedModuleParts = new HashSet<Part>();
        private static readonly Dictionary<string, string> weldModuleErrors = new Dictionary<string, string>(StringComparer.Ordinal);
        private static bool showAdvancedWeldWarnings;
        private static bool? requestedAdvancedWeldWarnings;
        private static readonly Vector2[] weldTabScroll = new Vector2[WeldTabLabels.Length];
        private static bool weldCompleted, weldCompletionPending, confirmRestart;
        private static Dictionary<Part, string> weldOmissions;
        private static int weldConfirmationRevision;
        private static bool weldConfirmationOpen;
        private static bool? requestedWeldConfirmation;
        private static Vector2 weldConfirmationScroll;

        private static string restartError, weldLiveStartError;
        private static WeldReportPreview reportPreview;
        private static Vector2 weldLiveErrorScroll;
        // ClearWeldCache replaces the editing session before the completion window opens.
        // Keep only the successful export's identity, without retaining any live parts.
        private sealed class CompletedWeld
        {
            internal readonly string PartName, Destination;
            internal readonly bool SaveAsSubassembly;

            internal CompletedWeld(WeldPlan plan, string destination)
            {
                PartName = plan.PartName;
                Destination = destination;
                SaveAsSubassembly = plan.SaveAsSubassembly;
            }
        }

        private static CompletedWeld completedWeld;
        private static WeldedRuntimeLoader.Operation weldLiveLoad;
        private static string checkedWeldName, checkedWeldNameError;
        private static float nextWeldNameCheck;
        private static int previewWeldRevision;
        private static string weldFuelSnapshot, weldFuelDisplay;
        // Stable source IDs survive candidate reordering and visibility changes. IMGUI
        // runs multiple times per frame; expensive eligibility checks are not UI work.
        private static readonly List<string> weldRowLabels = new List<string>();
        private static HashSet<Part> weldEligible = new HashSet<Part>();
        private static readonly HashSet<Part> weldFrontier = new HashSet<Part>();
        private static readonly Dictionary<Part, string> weldEngineIdentities = new Dictionary<Part, string>();
        private static readonly HashSet<Part> weldIncompatibleEngines = new HashSet<Part>();
        private static bool weldCacheDirty;
        private static List<Collider> weldHatches = new List<Collider>();
        private static Collider referenceWeldHatch;
        private static WeldFeatures weldFeatures;
        private static string weldRetainWarning, weldRemoveWarning, weldRemoveLabel, weldEngineError;
        private static readonly SortedSet<string> weldUnmappedModules = new SortedSet<string>(StringComparer.Ordinal);
        private static string weldModuleWarnings, weldExperimentalModuleWarnings;
        private static readonly SortedDictionary<string, List<Part>> weldExperimentalWarningGroups = new SortedDictionary<string, List<Part>>(StringComparer.Ordinal);
        private static readonly HashSet<Part> weldRedWarningParts = new HashSet<Part>();
        private static readonly HashSet<Part> weldYellowWarningParts = new HashSet<Part>();
        private static readonly SortedDictionary<string, List<Part>> weldRedWarningGroups = new SortedDictionary<string, List<Part>>(StringComparer.Ordinal);
        private static readonly Dictionary<WeldFeatures, HashSet<Part>> weldYellowWarningGroups = new Dictionary<WeldFeatures, HashSet<Part>>();
        // Missing entries default to checked. Stable keys preserve user choices across cache refreshes.
        private static readonly HashSet<string> uncheckedWeldWarnings = new HashSet<string>(StringComparer.Ordinal);
        private static HashSet<Part> requestedWarningDeselection;
        private static float nextWeldRefresh, nextWeldDirtyRefresh, nextWeldFullCheck;
        private static float weldTextDeadline;
        private static int weldTextRevision = -1;
        private const float WeldFullCheckInterval = 10f;

        private static void DeferWeldTextBuild()
        {
            weldTextRevision = session.Revision;
            weldTextDeadline = Time.realtimeSinceStartup + WeldDirtyRefreshInterval;
        }

        private static bool WeldBuildDue()
        {
            if (forceWeldRefresh || session.Plan == null)
            {
                return true;
            }
            // Wait for the coalesced vessel scan before building against its candidates.
            return !weldCacheDirty && (weldTextRevision != session.Revision || Time.realtimeSinceStartup >= weldTextDeadline);
        }

        private const float WeldRefreshInterval = 1f, WeldDirtyRefreshInterval = 0.2f;

        internal static void MarkWeldDirty()
        {
            if (owner != null && !weldIntroOpen && !weldCompleted && !weldCompletionPending)
            {
                session.Invalidate();
                confirmWeldWarning = false;
                weldCacheDirty = true;
                weldModulesDirty = true;
            }
        }
        private static void ClearWeldCache()
        {
            session = new WeldSession();
            reportPreview = null;
            weldTextRevision = -1;
            reviewedPlan = null;
            reviewedFailure = reviewedNameError = null;
            controlSurfaceError = solarPoseError = null;
            hatchError = parachuteError = wheelError = deployableError = false;
            forceWeldRefresh = false;
            selectionView = null;
            ResetSettingsView();
            FuelSwitchConfigurator.EditorWindow.CloseWeldedFuelEditor();
            session.FuelSwitchConfig = weldFuelSnapshot = session.FuelBasis = weldFuelDisplay = null;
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
            weldModuleFilterInput = weldModuleFilter = "";
            weldShowPartModules = weldShowPartModulesInput = weldHasIgnoredModules = false;
            weldCollapsedModuleParts.Clear();
            requestedCollapsedModuleParts.Clear();
            session.IgnoredInstances.Clear();
            session.IgnoredModules.Clear();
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
            session.ReferencePart = null;
            session.Candidates.Clear();
            session.SelectedParts.Clear();
            weldRowLabels.Clear();
            weldEligible.Clear();
            weldFrontier.Clear();
            weldEngineIdentities.Clear();
            weldIncompatibleEngines.Clear();
            weldHatches.Clear();
            session.SelectedHatch = null;
            referenceWeldHatch = null;
            weldCacheDirty = true;
            weldFeatures = WeldFeatures.None;
            weldRetainWarning = weldRemoveWarning = weldEngineError = weldModuleWarnings = null;
            weldRemoveLabel = "Static snapshot (geometry and resources only)";
            nextWeldRefresh = nextWeldDirtyRefresh = 0f;
        }

        private static void RefreshWeldConfigRequirement()
        {
            bool required = weldReStockInstalled || EffectiveWeldSelection().Any(WeldedPartExporter.UsesReStockWeldModel);
            if (required != weldRequiresPatchedConfig)
            {
                weldRequiresPatchedConfig = required;
                session.Invalidate();
                confirmWeldWarning = false;
            }
            if (required && session.UseOriginalConfig)
            {
                session.UseOriginalConfig = false;
                session.IgnoredInstances.Clear();
                session.Invalidate();
                confirmWeldWarning = false;
                ClearPreview();
                failed = false;
                status = weldReStockInstalled
                    ? WeldReStockInstalledStatus
                    : "ReStock model detected: Using After ModuleManager patches for all welded parts.";
            }
        }
        private static void WeldRemovalOptionsChanged()
        {
            weldCacheDirty = weldModulesDirty = true;
            nextWeldDirtyRefresh = 0f;
            if (session.RemoveFunctionality)
            {
                weldEngineError = null;
            }

            session.Invalidate();
            ClearPreview();
            confirmWeldWarning = false;
            RefreshWeldModuleWarnings();
        }

        private static string WeldConfigBasis()
        {
            return session.UseOriginalConfig ? "original files before ModuleManager" : "loaded configs after ModuleManager";
        }

        private static WeldInstanceIgnores WeldExclusions => session.Exclusions;
        private static void WeldModuleIgnoreChanged()
        {
            session.Invalidate();
            weldModulesDirty = true;
            weldCacheDirty = true;
            nextWeldDirtyRefresh = 0f; // Rebuild errors and warnings on the next Layout.
            confirmWeldWarning = false;
            failed = false;
            status = "";
        }

        private enum Section
        {
            General, Modules, Crew, Inventory, Solar, Special, Fuel, Advanced, ModuleList
        }
        private static readonly HashSet<Section> expanded = new HashSet<Section>();
        private static readonly HashSet<Section> nextExpanded = new HashSet<Section>();
        private static Section? focusSection;
        private static bool needCompound, needWheel, needHatch, resetPending, resetConfirm;
        private static string fuelSummary, fuelContents, outputStats, geometryNotes;
        private static readonly List<string> solarRows = new List<string>(), specialRows = new List<string>();
        private static readonly List<KeyValuePair<Part, ConfigNode>> interiors = new List<KeyValuePair<Part, ConfigNode>>();
        private static int crewTotal, solarWarnings;
        private static bool hiddenAnimatedSolar;
        private static void ResetAdvanced()
        {
            session.ReportSources = session.ReportWarnings = session.ReportComments = true;
            session.LogDetails = session.LogRcs = session.LogAnimations = session.LogSolar = session.LogColliders = false;
        }
        private static void ResetSettingsView()
        {
            nextExpanded.Clear();
            nextExpanded.Add(Section.General);
            expanded.Clear();
            focusSection = null;
            needCompound = needWheel = needHatch = resetPending = resetConfirm = false;
            session.InteriorSource = null;
            session.InteriorIndex = 0;
            session.OmitInterior = false;
            interiors.Clear();
            solarRows.Clear();
            specialRows.Clear();
            ResetAdvanced();
        }
        private static void ResetSettings()
        {
            ResetSettingsView();
            session.RemoveFunctionality = session.KeepIVAAndCrew = session.FreezeSolarPanels = false;
            session.IncludeCompoundParts = null;
            session.IncludeSeparators = null;
            session.SumInventories = WeldRules.MergeInventory;
            session.SaveAsSubassembly = false;
            session.UseOriginalConfig = !weldRequiresPatchedConfig;
            session.IgnoredModules.Clear();
            session.IgnoredInstances.Clear();
            weldModuleFilterInput = weldModuleFilter = "";
            weldShowPartModulesInput = weldShowPartModules = false;
            requestedCollapsedModuleParts.Clear();
            session.FuelSwitchConfig = weldFuelSnapshot = session.FuelBasis = weldFuelDisplay = null;
            session.SelectedHatch = referenceWeldHatch ?? (weldHatches.Count == 1 ? weldHatches[0] : null);
            ClearPreview();
            WeldModuleIgnoreChanged();
            RefreshWeldCache();
            weldTabScroll[(int)WeldTab.Settings] = Vector2.zero;
        }
    }

}
