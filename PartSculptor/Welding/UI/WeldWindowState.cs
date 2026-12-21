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
        internal static WeldSession session { get; private set; } = new WeldSession();
        static string status = "";
        const string WeldReStockInstalledStatus = "ReStock installed: Using After ModuleManager patches for all welded parts.";
        static bool failed;
        const int PreviewWindowId = 0x514348;
        static Rect previewWindow = new Rect(150, 100, 760, 600);
        static bool previewOpen;
        static bool? requestedPreview;
        static Vector2 previewScroll;
        static string previewText, previewBaseline, previewStatus;
        static bool confirmWeldWarning;
        static bool weldRequiresPatchedConfig;
        static bool RemoveWeldIVAAndCrew { get { return session.RemoveFunctionality && !session.KeepIVAAndCrew; } }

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
        static bool HasWeldModWarnings { get { return (weldReStockInstalled && WeldSettings.WarnReStock) || (weldFreeIVAInstalled && WeldSettings.WarnFreeIVA); } }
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
        static bool weldModulesDirty = true, forceWeldRefresh;
        static WeldPlan reviewedPlan;
        static string reviewedFailure, reviewedNameError;

        static void RequestWeldRefresh()
        {
            // Explicit refresh rechecks the same inputs without discarding manual edits.
            session.Configs.Clear();
            forceWeldRefresh = weldModulesDirty = weldCacheDirty = true;
            nextWeldDirtyRefresh = 0f;
        }
        // Apply changes on Layout so IMGUI row counts remain stable for Repaint.
        static string weldModuleFilterInput = "", weldModuleFilter = "";
        static int weldModulesRevision;
        static WeldModuleAudit weldModules => session.Plan?.Audit;
        static string weldModulesError;
        static bool weldShowPartModules, weldShowPartModulesInput, weldHasIgnoredModules;
        // View-only state. Commit requested expansion changes on Layout to keep
        // the immediate-mode control tree identical during input and Repaint.
        static readonly HashSet<Part> weldCollapsedModuleParts = new HashSet<Part>();
        static readonly HashSet<Part> requestedCollapsedModuleParts = new HashSet<Part>();
        static readonly Dictionary<string, string> weldModuleErrors = new Dictionary<string, string>(StringComparer.Ordinal);
        static bool showAdvancedWeldWarnings;
        static bool? requestedAdvancedWeldWarnings;
        static readonly Vector2[] weldTabScroll = new Vector2[WeldTabLabels.Length];
        static bool weldCompleted, weldCompletionPending, confirmRestart;
        static Dictionary<Part, string> weldOmissions;
        static int weldConfirmationRevision;
        static bool weldConfirmationOpen;
        static bool? requestedWeldConfirmation;
        static Vector2 weldConfirmationScroll;

        static string restartError, weldLiveStartError;
        static WeldReportPreview reportPreview;
        static Vector2 weldLiveErrorScroll;
        // ClearWeldCache replaces the editing session before the completion window opens.
        // Keep only the successful export's identity, without retaining any live parts.
        sealed class CompletedWeld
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

        static CompletedWeld completedWeld;
        static WeldedRuntimeLoader.Operation weldLiveLoad;
        static string checkedWeldName, checkedWeldNameError;
        static float nextWeldNameCheck;
        static int previewWeldRevision;
        static string weldFuelSnapshot, weldFuelDisplay;
        // Stable source IDs survive candidate reordering and visibility changes. IMGUI
        // runs multiple times per frame; expensive eligibility checks are not UI work.
        static readonly List<string> weldRowLabels = new List<string>();
        static HashSet<Part> weldEligible = new HashSet<Part>();
        static readonly HashSet<Part> weldFrontier = new HashSet<Part>();
        static readonly Dictionary<Part, string> weldEngineIdentities = new Dictionary<Part, string>();
        static readonly HashSet<Part> weldIncompatibleEngines = new HashSet<Part>();
        static bool weldCacheDirty;
        static List<Collider> weldHatches = new List<Collider>();
        static Collider referenceWeldHatch;
        static WeldFeatures weldFeatures;
        static string weldRetainWarning, weldRemoveWarning, weldRemoveLabel, weldEngineError;
        static readonly SortedSet<string> weldUnmappedModules = new SortedSet<string>(StringComparer.Ordinal);
        static string weldModuleWarnings, weldExperimentalModuleWarnings;
        static readonly SortedDictionary<string, List<Part>> weldExperimentalWarningGroups = new SortedDictionary<string, List<Part>>(StringComparer.Ordinal);
        static readonly HashSet<Part> weldRedWarningParts = new HashSet<Part>();
        static readonly HashSet<Part> weldYellowWarningParts = new HashSet<Part>();
        static readonly SortedDictionary<string, List<Part>> weldRedWarningGroups = new SortedDictionary<string, List<Part>>(StringComparer.Ordinal);
        static readonly Dictionary<WeldFeatures, HashSet<Part>> weldYellowWarningGroups = new Dictionary<WeldFeatures, HashSet<Part>>();
        // Missing entries default to checked. Stable keys preserve user choices across cache refreshes.
        static readonly HashSet<string> uncheckedWeldWarnings = new HashSet<string>(StringComparer.Ordinal);
        static HashSet<Part> requestedWarningDeselection;
        static float nextWeldRefresh, nextWeldDirtyRefresh, nextWeldFullCheck;
        static float weldTextDeadline;
        static int weldTextRevision = -1;
        const float WeldFullCheckInterval = 10f;

        static void DeferWeldTextBuild()
        {
            weldTextRevision = session.Revision;
            weldTextDeadline = Time.realtimeSinceStartup + WeldDirtyRefreshInterval;
        }

        static bool WeldBuildDue()
        {
            if (forceWeldRefresh || session.Plan == null) return true;
            // Wait for the coalesced vessel scan before building against its candidates.
            if (weldCacheDirty) return false;
            return weldTextRevision != session.Revision || Time.realtimeSinceStartup >= weldTextDeadline;
        }

        const float WeldRefreshInterval = 1f, WeldDirtyRefreshInterval = 0.2f;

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
        static void ClearWeldCache()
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

        static void RefreshWeldConfigRequirement()
        {
            bool required = WeldSettings.RequirePatchedConfigForReStock && (weldReStockInstalled || EffectiveWeldSelection().Any(WeldedPartExporter.UsesReStockWeldModel));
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
        static void WeldRemovalOptionsChanged()
        {
            weldCacheDirty = weldModulesDirty = true;
            nextWeldDirtyRefresh = 0f;
            if (session.RemoveFunctionality) weldEngineError = null;
            session.Invalidate();
            ClearPreview();
            confirmWeldWarning = false;
            RefreshWeldModuleWarnings();
        }

        static string WeldConfigBasis()
        {
            return session.UseOriginalConfig ? "original files before ModuleManager" : "loaded configs after ModuleManager";
        }

        static WeldInstanceIgnores WeldExclusions => session.Exclusions;
        static void WeldModuleIgnoreChanged()
        {
            session.Invalidate();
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
        static string fuelSummary, fuelContents, outputStats, geometryNotes;
        static readonly List<string> solarRows = new List<string>(), specialRows = new List<string>();
        static readonly List<KeyValuePair<Part, ConfigNode>> interiors = new List<KeyValuePair<Part, ConfigNode>>();
        static int crewTotal, solarWarnings;
        static bool hiddenAnimatedSolar;
        static void ResetAdvanced()
        {
            WeldSettings.ApplyAdvancedDefaults(session);
        }
        static void ResetSettingsView()
        {
            nextExpanded.Clear();
            nextExpanded.Add(Section.General);
            expanded.Clear();
            focusSection = null;
            needCompound = needWheel = needHatch = resetPending = resetConfirm = false;
            session.InteriorSource = null;
            session.InteriorIndex = 0;
            interiors.Clear();
            solarRows.Clear();
            specialRows.Clear();
        }
        static void ResetSettings()
        {
            ResetSettingsView();
            session.ApplyDefaults(weldRequiresPatchedConfig);
            session.IgnoredModules.Clear();
            session.IgnoredInstances.Clear();
            weldModuleFilterInput = weldModuleFilter = "";
            weldShowPartModulesInput = weldShowPartModules = false;
            requestedCollapsedModuleParts.Clear();
            session.FuelSwitchConfig = weldFuelSnapshot = session.FuelBasis = weldFuelDisplay = null;
            session.SelectedHatch = referenceWeldHatch != null ? referenceWeldHatch : (weldHatches.Count == 1 ? weldHatches[0] : null);
            ClearPreview();
            WeldModuleIgnoreChanged();
            RefreshWeldCache();
            weldTabScroll[(int)WeldTab.Settings] = Vector2.zero;
        }
    }

}
