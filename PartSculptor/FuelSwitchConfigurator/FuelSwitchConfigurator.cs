using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using static PartSculptor.RegisterToolbar;
using UnityEngine.EventSystems;
using RatioScanner = global::EngineRatioScanner.EngineRatioScanner;


namespace PartSculptor.FuelSwitchConfigurator
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public partial class EditorWindow : MonoBehaviour
    {
        // Components are created lazily per Unity editor instance. They share this editor's
        // live state, not a second copy of it; only EditorWindow receives Unity messages.
        private EditorUi ui;
        private EditorUi Ui => ui ?? (ui = new EditorUi(this));
        private ConfigEmitter emitter;
        private ConfigEmitter Emitter => emitter ?? (emitter = new ConfigEmitter(this));
        private VolumeMath volume;
        private VolumeMath Volume => volume ?? (volume = new VolumeMath(this));
        private PresetManager presetManager;
        private PresetManager Presets => presetManager ?? (presetManager = new PresetManager(this));

        private void OnGUI()
        {
            if (!EditorStretchTool.FuelWidgetVisible)
            {
                CloseForHiddenWidgets();
                return;
            }
            Ui.OnGUI();
        }

        private class Fuel
        {
            public string Name, Capacity, Fill;
            public string CapacityEditText;
            public Fuel(string n, string c, string fill = "100") 
            {
                Name = n;
                Capacity = c;
                Fill = fill;
            }
        }
        private class Setup
        {
            public string Name = "Tank";
            public string ImportedDisplayName;
            public string MassAdjustment = "", CostAdjustment = "";
            public List<Fuel> Fuels = new List<Fuel>();
            public ConfigNode OriginalSubtype, OriginalTank;
            public int OriginalIndex = -1;
            public int MetadataIndex = -1;
            public double B9Volume;
            public double OriginalCapacityLiters;
            public string[] OriginalResourceNames;
            public Setup MemberwiseCloneForEditor()
            {
                return (Setup)MemberwiseClone();
            }

        }
        // History stores editable values, with immutable imported metadata shared between snapshots.
        private class EditState
        {
            public List<Setup> Setups;
            public int Tab;
            public string HistoryAction;
            public bool Stock, B9, FS, IFS, DropIn, Ignore, Replace, DefaultChanged;
            public string PatchName, Fingerprint, ConfigPartName, OriginalConfigText, ImportProblem, VolumeProblem;
            public bool External, VerifiedCosmetic;
            public ConfigNode Imported;
            public string GeneratedPath, GeneratedOriginal;
            public string[] ReplacementProblems, RestrictedProblems, ConversionProblems, OriginalResources;
            public int SourceIndex, OriginalSetupCount;
            public double OriginalMass, OriginalCost, ModelVolume, TankVolume;
            public double Utilization = 0.8, ManualVolume, OriginalVolumeCap;
            public bool LockRatios;
            public VolumeShape Shape;
            public int CylinderWidthAxis;
            public bool GeometryOverride;
            public double GeometryWidth, GeometryHeight, GeometryLength;
            public double BoundsWidth, BoundsHeight, BoundsLength;
        }
        private readonly Stack<EditState> undo = new Stack<EditState>(), redo = new Stack<EditState>();
        private bool historyRestored, defaultChanged, externalImport;
        private string originalConfig = "", importPath = "";
        private enum EditorPane
        {
            Part, Switchers, Preview, Comparison, Generate, Presets
        }
        private EditorPane activePane = EditorPane.Part, requestedPane = EditorPane.Part;
        private static readonly string[] PaneNames = { "Part", "Switchers", "Preview", "Comparison", "Generate", "Presets" };
        private int previewFormat;
        private Vector2 originalScroll;
        private readonly Dictionary<int, string> previewSections = new Dictionary<int, string>();
        private static Setup CloneSetup(Setup x)
        {
            var copy = x.MemberwiseCloneForEditor();
            copy.Fuels = x.Fuels.Select(f => new Fuel(f.Name, f.Capacity, f.Fill)).ToList();
            return copy;
        }
        private EditState CaptureEdit()
        {
            EditState state = new EditState
            {
                Setups = setups.Select(CloneSetup).ToList(),
                Tab = tab,
                Stock = stock,
                B9 = b9,
                FS = fs,
                IFS = ifs,
                DropIn = dropInConfig,
                Ignore = ignoreUnsupported,
                Replace = replaceExisting,
                DefaultChanged = defaultChanged,
                PatchName = patchName,
                GeneratedPath = loadedGeneratedPath,
                GeneratedOriginal = loadedGeneratedOriginal,
                External = externalImport,
                VerifiedCosmetic = verifiedCosmeticB9,
                Imported = imported,
                ConfigPartName = configPartName,
                OriginalConfigText = originalConfig,
                ImportProblem = importProblem,
                VolumeProblem = volumeProblem,
                ReplacementProblems = replacementProblems.ToArray(),
                RestrictedProblems = restrictedProblems.ToArray(),
                ConversionProblems = conversionProblems.ToArray(),
                OriginalResources = originalResources.ToArray(),
                SourceIndex = sourceIndex,
                OriginalSetupCount = originalSetupCount,
                OriginalMass = originalPartMass,
                OriginalCost = originalPartCost,
                ModelVolume = partVolumeLiters,
                TankVolume = tankVolumeLiters,
                Utilization = utilization,
                ManualVolume = manualVolume,
                OriginalVolumeCap = originalVolumeCap,
                Shape = volumeShape,
                GeometryOverride = geometryOverride,
                CylinderWidthAxis = cylinderWidthAxis,
                GeometryWidth = geometryWidth,
                GeometryHeight = geometryHeight,
                GeometryLength = geometryLength,
                BoundsWidth = boundsWidth,
                BoundsHeight = boundsHeight,
                BoundsLength = boundsLength,
                LockRatios = lockRatios
            };
            StringBuilder key = new StringBuilder();
            Action<string> add = v => { v = v ?? ""; key.Append(v.Length).Append(':').Append(v); };
            add(stock + ":" + b9 + ":" + fs + ":" + ifs + ":" + dropInConfig + ":" + ignoreUnsupported + ":" + replaceExisting + ":" + defaultChanged);
            add(Fmt(utilization));
            add(Fmt(manualVolume));
            add(Fmt(originalVolumeCap));
            add(lockRatios.ToString());
            add(cylinderWidthAxis.ToString());
            add(volumeShape.ToString());
            add(geometryOverride.ToString());
            add(Fmt(geometryWidth));
            add(Fmt(geometryHeight));
            add(Fmt(geometryLength));
            add(patchName);
            add(loadedGeneratedPath);
            add(configPartName);
            add(externalImport.ToString());
            add(originalConfig);
            foreach (var x in setups)
            {
                add("setup");
                add(x.Name);
                add(x.OriginalIndex.ToString());
                add(x.MetadataIndex.ToString());
                add(x.MassAdjustment);
                add(x.CostAdjustment);
                foreach (var f in x.Fuels)
                {
                    add("fuel");
                    add(f.Name);
                    add(f.Capacity);
                    add(f.Fill);
                }
            }
            state.Fingerprint = key.ToString();
            return state;
        }
        private void RestoreEdit(EditState state)
        {
            setups.Clear();
            setups.AddRange(state.Setups.Select(CloneSetup));
            tab = Math.Max(0, Math.Min(state.Tab, setups.Count - 1));
            stock = state.Stock;
            b9 = state.B9;
            fs = state.FS;
            ifs = state.IFS;
            dropInConfig = state.DropIn;
            ignoreUnsupported = state.Ignore;
            replaceExisting = state.Replace;
            defaultChanged = state.DefaultChanged;
            patchName = state.PatchName;
            loadedGeneratedPath = state.GeneratedPath;
            loadedGeneratedOriginal = state.GeneratedOriginal;
            externalImport = state.External;
            verifiedCosmeticB9 = state.VerifiedCosmetic;
            imported = state.Imported;
            configPartName = state.ConfigPartName;
            originalConfig = state.OriginalConfigText;
            importProblem = state.ImportProblem;
            volumeProblem = state.VolumeProblem;
            replacementProblems.Clear();
            replacementProblems.AddRange(state.ReplacementProblems);
            restrictedProblems.Clear();
            restrictedProblems.AddRange(state.RestrictedProblems);
            conversionProblems.Clear();
            conversionProblems.AddRange(state.ConversionProblems);
            originalResources.Clear();
            foreach (string resource in state.OriginalResources)
            {
                originalResources.Add(resource);
            }

            sourceIndex = state.SourceIndex;
            originalSetupCount = state.OriginalSetupCount;
            originalPartMass = state.OriginalMass;
            originalPartCost = state.OriginalCost;
            partVolumeLiters = state.ModelVolume;
            tankVolumeLiters = state.TankVolume;
            utilization = state.Utilization;
            manualVolume = state.ManualVolume;
            originalVolumeCap = state.OriginalVolumeCap;
            lockRatios = state.LockRatios;
            volumeShape = state.Shape;
            geometryOverride = state.GeometryOverride;
            cylinderWidthAxis = state.CylinderWidthAxis;
            geometryWidth = state.GeometryWidth;
            geometryHeight = state.GeometryHeight;
            geometryLength = state.GeometryLength;
            boundsWidth = state.BoundsWidth;
            boundsHeight = state.BoundsHeight;
            boundsLength = state.BoundsLength;
            ResetVolumeInputs();
            pickingRatio = pickingResources = false;
            pickerSetup = ratioSetup = null;
            selectedRatio = null;
            resetFocus = true;
            historyRestored = true;
            preview = "";
            previewSections.Clear();
        }
        private void MoveSetup(int destination)
        {
            if (RestrictedEdit || destination < 0 || destination >= setups.Count)
            {
                return;
            }

            var selected = setups[tab];
            setups.RemoveAt(tab);
            setups.Insert(destination, selected);
            tab = destination;
            defaultChanged = true;
        }
        private void DuplicateSetup()
        {
            var x = CloneSetup(setups[tab]);
            string stem = x.Name + " (copy)";
            x.Name = stem;
            int i = 2;
            while (setups.Any(y => string.Equals(y.Name, x.Name, StringComparison.OrdinalIgnoreCase)))
            {
                x.Name = stem + " " + i++;
            }

            x.OriginalIndex = -1;
            setups.Insert(tab + 1, x);
            tab++;
        }
        private readonly List<Setup> setups = new List<Setup>();
        private ConfigNode imported;
        private bool verifiedCosmeticB9;
        private string importProblem = "";
        private readonly List<string> replacementProblems = new List<string>();
        private readonly List<string> restrictedProblems = new List<string>();
        private Vector2 issueScroll;
        private bool dropInConfig;
        private bool ignoreUnsupported;
        private double originalPartMass = double.NaN, originalPartCost = double.NaN;
        private int originalSetupCount;
        private bool HasListMassCost => imported != null && imported.GetValue("name") != "ModuleB9PartSwitch" &&
                (imported.HasValue("tankMass") || imported.HasValue("tankCost") || imported.HasValue("basePartMass"));
        private bool CanConvertListToB9 => HasListMassCost && b9 && !stock && !fs && !ifs &&
                restrictedProblems.Count == 0 && conversionProblems.Count == 0 && replacementProblems.Count == 0 && importProblem.Length == 0;
        private bool RestrictedEdit => !ignoreUnsupported && (restrictedProblems.Count > 0 || conversionProblems.Count > 0 || replacementProblems.Count > 0 || importProblem.Length > 0);
        private bool RestrictedOutput => imported != null && RestrictedEdit && !CanConvertListToB9;
        private void RestrictEditing(string reason)
        {
            if (!restrictedProblems.Contains(reason))
            {
                restrictedProblems.Add(reason);
            }
        }
        private readonly List<string> conversionProblems = new List<string>();
        private bool EditB9 => imported != null && imported.GetValue("name") == "ModuleB9PartSwitch" && b9;
        private void RestrictConversion(string reason)
        {
            if (!conversionProblems.Contains(reason))
            {
                conversionProblems.Add(reason);
            }
        }
        private void RestrictReplacement(string reason)
        {
            if (!replacementProblems.Contains(reason))
            {
                replacementProblems.Add(reason);
            }
        }
        private readonly HashSet<string> originalResources = new HashSet<string>();
        private int sourceIndex;
        private string configPartName;
        private string patchName = "";
        private bool replaceExisting;
        private Part part;
        private bool visible, selectingParts, b9 = true, fs = true, ifs = true;
        private bool sculptedMode, pendingSculptedMode;
        private bool weldedMode, weldedSaveCloseRequested;
        private Action<string, string> saveWeldedFuel;
        private Part pendingPartSelection;
        private int partSelectionDecision;
        private string cleanFingerprint;
        private Rect discardRect;
        private bool DirtyConfiguration => setups.Count > 0 && cleanFingerprint != CaptureEdit().Fingerprint;
        private void MarkConfigurationClean()
        {
            cleanFingerprint = CaptureEdit().Fingerprint;
        }
        internal static bool NeedsPartVolume(Part candidate)
        {
            return candidate != null && instance != null && instance.visible && instance.part == candidate &&
                !instance.weldedMode && !instance.externalImport && instance.loadedGeneratedPath == null && !instance.Volume.UsesWeldedFuelVolume;
        }
        private int tab;
        private bool consumeSelectionClick;
        private int selectionReleaseFrame = -1;
        private const string EditorLockId = "PartSculptor_FuelSwitchConfigurator";
        private enum VolumeShape
        {
            Box, Cylinder, Sphere
        }
        private VolumeShape volumeShape;
        private int cylinderWidthAxis; // Legacy snapshot compatibility.
        private bool geometryOverride;
        private double geometryWidth, geometryHeight, geometryLength;
        private double boundsWidth, boundsHeight, boundsLength;
        private double partVolumeLiters, tankVolumeLiters;
        private string volumeProblem = "";
        private const double DefaultUtilization = 0.8;
        private double utilization = DefaultUtilization, manualVolume, originalVolumeCap;
        private bool lockRatios;
        private bool fillSliders, displayLiters;
        private int copySourceIndex;
        private bool? requestedFillSliders, requestedDisplayLiters;
        private Setup pendingCopySource, pendingCopyTarget;
        private const string FillSlidersPreferenceKey = "FuelSwitchConfigurator.FillSliders";
        private const string DisplayLitersPreferenceKey = "FuelSwitchConfigurator.DisplayLiters";
        private string utilizationText = "80", manualVolumeText = "", multiplierText = "1";

        private void ResetVolumeInputs()
        {
            utilizationText = Fmt(utilization * 100);
            manualVolumeText = manualVolume > 0 ? Fmt(manualVolume) : "";
            multiplierText = "1";
        }

        private void ResetVolumeOptions()
        {
            utilization = DefaultUtilization;
            manualVolume = originalVolumeCap = 0;
            volumeShape = VolumeShape.Box;
            geometryOverride = false;
            cylinderWidthAxis = 0;
            geometryWidth = geometryHeight = geometryLength = 0;
            boundsWidth = boundsHeight = boundsLength = 0;
            lockRatios = false;
            ResetVolumeInputs();
        }

        private bool stock = true, pickingResources;
        private Setup pickerSetup;
        private bool pickingRatio;
        private Setup ratioSetup;
        private string ratioSearch = "";
        private Vector2 ratioScroll;
        private Rect ratioRect = new Rect(220, 140, 620, 520);
        private RatioScanner.TankMixture selectedRatio;
        private readonly HashSet<string> selectedResources = new HashSet<string>();
        private string[] availableResources = new string[0];
        private string resourceSearch = "";
        private Vector2 pickerScroll;
        private Rect pickerRect = new Rect(200, 120, 480, 520);
        private string error = "", preview = "";
        private bool statusIsWarning;
        private Rect rect = new Rect(150, 100, 750, 835);
        private Vector2 scroll, setupScroll, previewScroll;
        private static EditorWindow instance;
        internal static bool IsOpen => instance != null && instance.selectingParts;
        internal static bool HasEditorInteraction => instance != null && (instance.consumeSelectionClick ||
                    instance.selectingParts);
        internal static void OpenFromWidget()
        {
            if (instance == null || !EditorStretchTool.FuelWidgetVisible)
            {
                return;
            }

            if (instance.weldedMode)
            {
                return;
            }

            if (instance.selectingParts)
            {
                if (instance.pendingPartSelection == null && !instance.generatedBrowser && instance.pendingOverwrite == null &&
                    !instance.pickingResources && !instance.pickingRatio)
                {
                    instance.HideWindow();
                }
            }
            else
            {
                if (instance.sculptedMode && IsCraftPart(instance.part))
                {
                    instance.RequestPartMode(instance.part, false);
                    return;
                }
                if (instance.sculptedMode)
                {
                    instance.ClearConfiguration();
                }

                instance.sculptedMode = false;
                instance.selectingParts = true;
                instance.RefreshEditorLock();
                if (instance.HasConfiguration)
                {
                    instance.ShowWindow();
                }
                else
                {
                    ScreenMessages.PostScreenMessage(global::KSP.Localization.Localizer.Format("#PartSculptor_Fuel_Switch_Configurator_"), 4f, ScreenMessageStyle.UPPER_CENTER);
                }
            }
        }

        internal static bool IsEditingWeldFuel => instance != null && instance.weldedMode && instance.visible;

        internal static void CloseWeldedFuelEditor()
        {
            if (instance != null && instance.weldedMode)
            {
                instance.HideWindow();
            }
        }

        // The parent and this window both use IMGUI screen coordinates.
        private static Rect FitWeldFuelWindow(float x, float y)
        {
            float width = Mathf.Min(750f, Screen.width), height = Mathf.Min(835f, Screen.height);
            return new Rect(Mathf.Clamp(x, 0f, Screen.width - width), Mathf.Clamp(y, 0f, Screen.height - height), width, height);
        }

        internal static double WeldResourceCapacity(List<WeldResourcePlan> resources)
        {
            if (resources.Count == 0)
            {
                return 0;
            }

            VolumeMath volume = new VolumeMath(instance);
            volume.LoadResourceVolumes();
            return resources.Sum(r => r.MaxAmount * volume.ResourceVolume(r.ResourceName));
        }

        internal static string DescribeWeldFuel(ConfigNode definition, string snapshot, out string summary)
        {
            var tanks = GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE");
            var switches = definition.nodes.Cast<ConfigNode>().Where(n =>
                (n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal)) && IsResourceSwitcher(n, tanks)).ToArray();
            var state = string.IsNullOrEmpty(snapshot) ? null : SnapshotSerializer.DecodeSnapshot(snapshot);
            List<string> details = new List<string>();
            summary = switches.Length == 0 ? "Stock resources" :
                string.Join(", ", switches.Select(m => m.GetValue("name")).ToArray());
            if (state != null)
            {
                summary = (state.B9 ? "B9PartSwitch" : state.FS ? "Firespitter" : state.IFS ? "Interstellar Fuel Switch" : "Stock") +
                    " • " + state.Setups.Count + " setup(s)";
            }
            foreach (var module in switches)
            {
                if (!AssemblyLoader.loadedAssemblies.Any(a => a.assembly != null && (a.assembly.GetType(module.GetValue("name")) != null ||
                    a.assembly.GetName().Name.Equals(module.GetValue("name") == "ModuleB9PartSwitch" ? "B9PartSwitch" :
                        module.GetValue("name") == "FSfuelSwitch" ? "Firespitter" : "InterstellarFuelSwitch", StringComparison.OrdinalIgnoreCase))))
                {
                    details.Add("Check installed dependency for " + module.GetValue("name") + ".");
                }
            }

            if (state == null)
            {
                string current = ConfigEmitter.OriginalFuelConfig(definition, switches, tanks);
                details.Add(string.IsNullOrWhiteSpace(current) ? "No configured fuel resources." : current);
            }
            return string.Join("\n", details.ToArray());
        }

        // Work from the pending weld definition, never the reference part's individual tank.
        internal static void OpenForWeldedPart(Part anchor, string configText, string snapshot, Action<string, string> save, Rect parentWindow)
        {
            if (instance == null || !EditorStretchTool.FuelWidgetVisible || !IsCraftPart(anchor))
            {
                throw new InvalidOperationException("Fuel Switch Configurator is unavailable.");
            }

            if (instance.pendingPartSelection != null || instance.pendingOverwrite != null || instance.generatedBrowser ||
                instance.openGeneratedBrowser || instance.pickingResources || instance.pickingRatio || instance.DirtyConfiguration)
            {
                throw new InvalidOperationException("Finish or close the current Fuel Switch Configurator session first.");
            }

            ConfigNode root = ConfigNode.Parse(configText);
            var definition = (root == null ? null : root.name == "PART" ? root : root.GetNode("PART")) ?? throw new InvalidOperationException("Cannot read the pending welded part config.");

            var modules = definition.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal)).ToArray();
            var tanks = GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE");
            var candidates = modules.Where(n => IsResourceSwitcher(n, tanks)).ToArray();
            if (candidates.Length > 1)
            {
                throw new InvalidOperationException("Multiple independent fuel switch modules cannot be safely edited together.");
            }

            if (modules.Any(n => n.GetValue("name") == "ModuleFuelTanks"))
            {
                throw new InvalidOperationException("Modular Fuel Tanks is not supported.");
            }

            var editor = instance;
            try
            {
                editor.ClearConfiguration();
                editor.part = anchor; // UI/lifetime only; never measure or edit this part.
                editor.sculptedMode = editor.weldedMode = editor.externalImport = editor.dropInConfig = true;
                editor.saveWeldedFuel = save;
                editor.configPartName = definition.GetValue("name");
                editor.patchName = editor.configPartName + "-weld-fuel";
                editor.originalPartMass = Number(definition, "mass", double.NaN);
                editor.originalPartCost = Number(definition, "cost", double.NaN);
                editor.imported = candidates.FirstOrDefault();
                editor.Volume.LoadResourceVolumes();
                if (editor.imported != null)
                {
                    editor.sourceIndex = Array.IndexOf(modules.Where(n => n.GetValue("name") == editor.imported.GetValue("name")).ToArray(), editor.imported);
                    editor.ImportModule(editor.imported, modules, tanks);
                    if (editor.setups.Count == 0 || editor.replacementProblems.Count > 0)
                    {
                        throw new InvalidOperationException("Cannot safely import welded fuel setup: " + string.Join("; ", editor.replacementProblems.ToArray()));
                    }
                }
                else
                {
                    Setup setup = new Setup { Name = "Original" };
                    foreach (var resource in definition.GetNodes("RESOURCE"))
                    {
                        double cap = Number(resource, "maxAmount", 0), amount = Number(resource, "amount", cap);
                        if (cap > 0)
                        {
                            setup.Fuels.Add(new Fuel(resource.GetValue("name"), Fmt(cap), Fmt(100 * Math.Max(0, Math.Min(cap, amount)) / cap)));
                        }
                    }
                    editor.setups.Add(setup);
                }
                HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < editor.setups.Count; i++)
                {
                    var setup = editor.setups[i];
                    string label = setup.Name;
                    int suffix = 1;
                    while (!SafeSetupName(label) || !names.Add(label))
                    {
                        label = "Tank" + (i + 1) + "_" + suffix++;
                    }

                    setup.Name = setup.ImportedDisplayName = label;
                    setup.OriginalResourceNames = setup.Fuels.Select(f => f.Name).ToArray();
                    setup.OriginalCapacityLiters = editor.Volume.UsedVolume(setup);
                    foreach (var fuel in setup.Fuels)
                    {
                        editor.originalResources.Add(fuel.Name);
                    }
                }
                editor.originalSetupCount = editor.setups.Count;
                if (editor.imported != null)
                {
                    editor.LoadMassCost();
                }

                editor.originalVolumeCap = editor.tankVolumeLiters = editor.setups.Max(x => x.OriginalCapacityLiters);
                editor.volumeProblem = editor.tankVolumeLiters > 0 ? VolumeMath.WeldedCapacityMessage : "No existing welded fuel capacity; enter a manual volume limit.";
                editor.originalConfig = ConfigEmitter.OriginalFuelConfig(definition, candidates, tanks);
                editor.stock = editor.imported == null;
                editor.b9 = editor.imported != null && editor.imported.GetValue("name") == "ModuleB9PartSwitch";
                editor.fs = editor.imported != null && editor.imported.GetValue("name") == "FSfuelSwitch";
                editor.ifs = editor.imported != null && editor.imported.GetValue("name") == "InterstellarFuelSwitch";
                if (!string.IsNullOrEmpty(snapshot))
                {
                    editor.RestoreEdit(SnapshotSerializer.DecodeSnapshot(snapshot));
                }

                editor.activePane = editor.requestedPane = EditorPane.Switchers;
                editor.MarkConfigurationClean();
                editor.Ui.ResetWeldViewport();
                editor.rect = FitWeldFuelWindow(parentWindow.x, parentWindow.y);
                editor.ShowWindow();
            }
            catch { editor.HideWindow(); throw; }
        }

        private void SaveForWeldedPart()
        {
            try
            {
                if (!weldedMode || saveWeldedFuel == null || !IsCraftPart(part))
                {
                    throw new InvalidOperationException("The pending weld is no longer available.");
                }

                string blocks = BuildIndependentFuelBlocks();
                saveWeldedFuel(blocks, SnapshotSerializer.EncodeSnapshot(CaptureEdit()));
                MarkConfigurationClean();
                weldedSaveCloseRequested = true;
            }
            catch (Exception e) { SetStatus("Save failed: " + e.Message, true); }
        }

        internal static void OpenForSculptedPart(ModulePartSculptor owner)
        {
            if (instance == null || instance.weldedMode || owner == null || !EditorStretchTool.FuelWidgetVisible || !IsCraftPart(owner.part))
            {
                return;
            }

            instance.RequestPartMode(owner.part, true);
        }

        private void RequestPartMode(Part target, bool sculpted)
        {
            if (pendingPartSelection != null || pendingOverwrite != null || generatedBrowser || openGeneratedBrowser || pickingResources || pickingRatio)
            {
                return;
            }

            ShowWindow();
            if (part == target && sculptedMode == sculpted && !externalImport && loadedGeneratedPath == null)
            {
                return;
            }

            if (DirtyConfiguration)
            {
                pendingPartSelection = target;
                pendingSculptedMode = sculpted;
                discardRect = new Rect((Screen.width - 480) / 2f, (Screen.height - 160) / 2f, 480, 160);
                return;
            }
            SelectForMode(target, sculpted);
        }

        private void SelectForMode(Part target, bool sculpted)
        {
            sculptedMode = sculpted;
            Select(target);
            if (!sculpted)
            {
                return;
            }

            dropInConfig = true;
            var owner = target.FindModuleImplementing<ModulePartSculptor>();
            if (owner != null && !string.IsNullOrEmpty(owner.sculptedFuelSnapshot))
            {
                try
                {
                    var saved = SnapshotSerializer.DecodeSnapshot(owner.sculptedFuelSnapshot);
                    if (saved.ConfigPartName.Replace('_', '.') != target.partInfo.name.Replace('_', '.'))
                    {
                        throw new IOException("Saved fuel setup belongs to another part definition.");
                    }

                    saved.DropIn = true;
                    saved.PatchName = patchName;
                    RestoreEdit(saved);
                }
                catch (Exception e) { SetStatus("Cannot restore saved sculpted fuel configuration: " + e.Message, true); }
            }
            MarkConfigurationClean();
        }

        // Automatic closure must not leave a modal window or editor lock active.
        // Preserve unfinished edits, just as when switching to another tool.
        internal static void CloseForHiddenWidgets()
        {
            if (instance == null || (!instance.visible && !instance.selectingParts &&
                !instance.consumeSelectionClick))
            {
                return;
            }

            if (instance.weldedMode)
            {
                CloseWeldedFuelEditor();
                return;
            }
            instance.selectingParts = instance.visible = false;
            // A pending part selection could refer to a deleted craft.
            instance.pendingPartSelection = null;
            instance.partSelectionDecision = 0;
            instance.consumeSelectionClick = false;
            instance.selectionReleaseFrame = -1;
            instance.RefreshEditorLock();
        }

        // Other editor tools may take over without discarding unfinished fuel edits.
        internal static bool SuspendForOtherTool()
        {
            if (instance == null)
            {
                return true;
            }

            if (instance.weldedMode)
            {
                return false;
            }

            if (instance.pendingPartSelection != null || instance.pendingOverwrite != null || instance.generatedBrowser ||
                instance.openGeneratedBrowser || instance.pickingResources || instance.pickingRatio || instance.consumeSelectionClick)
            {
                return false;
            }

            instance.selectingParts = instance.visible = false;
            instance.RefreshEditorLock();
            return true;
        }

        private void Awake()
        {
            instance = this;
        }
        private const string SkinPreferenceKey = "FuelSwitchConfigurator.UseStockSkin";
        private bool useStockSkin;
        private bool drawWithStockSkin;

        private void Start()
        {
            useStockSkin = PlayerPrefs.GetInt(SkinPreferenceKey, 1) != 0;
            fillSliders = PlayerPrefs.GetInt(FillSlidersPreferenceKey, 0) != 0;
            displayLiters = PlayerPrefs.GetInt(DisplayLitersPreferenceKey, 0) != 0;
            drawWithStockSkin = useStockSkin;
        }

        private void ShowWindow()
        {
            selectingParts = visible = true;
            RefreshEditorLock();
        }

        private bool clearRequested;
        private bool resetFocus;

        private void ClearConfiguration()
        {
            // Discard the editing session, not saved files or persistent preferences.
            clearRequested = false;
            Presets.CancelPending();
            pendingOverwrite = null;
            overwriteDecision = 0;
            showOverwrite = false;
            ResetGeneratedBrowser();
            loadedGeneratedPath = loadedGeneratedOriginal = null;
            resetFocus = true;
            part = null;
            imported = null;
            externalImport = false;
            configPartName = null;
            patchName = originalConfig = importPath = "";
            setups.Clear();
            tab = 0;
            copySourceIndex = 0;
            pendingCopySource = pendingCopyTarget = null;
            originalResources.Clear();
            replacementProblems.Clear();
            restrictedProblems.Clear();
            conversionProblems.Clear();
            importProblem = volumeProblem = "";
            originalPartMass = originalPartCost = double.NaN;
            originalSetupCount = sourceIndex = 0;
            partVolumeLiters = tankVolumeLiters = 0;
            ResetVolumeOptions();
            stock = b9 = fs = ifs = true;
            dropInConfig = ignoreUnsupported = replaceExisting = defaultChanged = verifiedCosmeticB9 = false;
            pickingResources = pickingRatio = false;
            pendingPartSelection = null;
            partSelectionDecision = 0;
            cleanFingerprint = null;
            pickerSetup = ratioSetup = null;
            selectedRatio = null;
            selectedResources.Clear();
            availableResources = new string[0];
            resourceSearch = ratioSearch = "";
            scroll = setupScroll = previewScroll = originalScroll = issueScroll = pickerScroll = ratioScroll = Vector2.zero;
            preview = "";
            previewSections.Clear();
            previewFormat = 0;
            SetStatus("", false);
            activePane = requestedPane = EditorPane.Part;
            undo.Clear();
            redo.Clear();
            historyRestored = true; // Do not recreate an undo entry for Clear or Close.
            generatedThisEvent = false;
            // Preserve the existing selection-click release guard until the click is safe.
            RefreshEditorLock();
        }

        private void HideWindow()
        {
            selectingParts = visible = false;
            sculptedMode = weldedMode = false;
            weldedSaveCloseRequested = false;
            saveWeldedFuel = null;
            ClearConfiguration();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            InputLockManager.RemoveControlLock(EditorLockId);
        }
        // Keep the editor locked for the entire click, including the release frame.
        // Raw Unity input remains available to the configurator while KSP is locked.
        private void RefreshEditorLock()
        {
            bool lockEditor = consumeSelectionClick ||
                selectingParts;
            if (lockEditor)
            {
                InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK, EditorLockId);
            }
            else
            {
                InputLockManager.RemoveControlLock(EditorLockId);
            }
        }

        private void Update()
        {
            if (weldedMode && (weldedSaveCloseRequested || !IsCraftPart(part)))
            {
                HideWindow();
                return;
            }
            if (!EditorStretchTool.FuelWidgetVisible)
            {
                CloseForHiddenWidgets();
                return;
            }
            if (consumeSelectionClick)
            {
                if (Input.GetMouseButton(0))
                {
                    selectionReleaseFrame = -1;
                }
                else if (selectionReleaseFrame < 0)
                {
                    selectionReleaseFrame = Time.frameCount;
                }
                else if (Time.frameCount > selectionReleaseFrame)
                {
                    consumeSelectionClick = false;
                }
            }
            RefreshEditorLock();
            if (!selectingParts)
            {
                return;
            }

            if (part != null && !IsCraftPart(part))
            {
                // The editor may replace Part instances on undo/redo or craft load.
                // Keep the existing config for inspection, but do not dereference stale geometry.
                part = null;
                volumeProblem = "Original craft part no longer exists; select a new part.";
            }
            Volume.RefreshMeasuredVolume();
            if (partSelectionDecision != 0)
            {
                var target = pendingPartSelection;
                bool discard = partSelectionDecision == 1;
                pendingPartSelection = null;
                partSelectionDecision = 0;
                if (discard && IsCraftPart(target))
                {
                    if (!sculptedMode && !pendingSculptedMode)
                    {
                        Select(target);
                    }
                    else
                    {
                        SelectForMode(target, pendingSculptedMode);
                    }
                }
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
                return;
            }
            // The All Controls entry point edits only its explicitly selected part.
            if (sculptedMode)
            {
                return;
            }

            if (pendingPartSelection != null || pendingOverwrite != null || generatedBrowser || openGeneratedBrowser ||
                pickingResources || pickingRatio || !Input.GetMouseButtonDown(0))
            {
                return;
            }

            Vector2 p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if ((visible && rect.Contains(p)) || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                return;
            }

            var selected = EditorStretchTool.PickPart(Input.mousePosition);
            if (!IsCraftPart(selected) || (selected == part && !externalImport && loadedGeneratedPath == null))
            {
                return;
            }

            consumeSelectionClick = true;
            selectionReleaseFrame = -1;
            if (DirtyConfiguration)
            {
                pendingPartSelection = selected;
                pendingSculptedMode = false;
                discardRect = new Rect((Screen.width - 480) / 2f, (Screen.height - 160) / 2f, 480, 160);
            }
            else
            {
                Select(selected);
            }
        }

        private static bool IsCraftPart(Part candidate)
        {
            return candidate != null && candidate.partInfo != null && EditorLogic.fetch != null &&
                EditorLogic.fetch.ship != null && EditorLogic.fetch.ship.parts != null && EditorLogic.fetch.ship.parts.Contains(candidate);
        }
        private void Select(Part p)
        {
            var previousPane = activePane;
            ShowWindow();
            ClearConfiguration();
            if (previousPane == EditorPane.Switchers)
            {
                activePane = requestedPane = EditorPane.Switchers;
            }

            part = p;
            ResetVolumeOptions();
            loadedGeneratedPath = loadedGeneratedOriginal = null;
            undo.Clear();
            redo.Clear();
            defaultChanged = externalImport = false;
            originalConfig = "";
            previewSections.Clear();
            pickingResources = false;
            pickingRatio = false;
            setups.Clear();
            tab = 0;
            preview = "";
            SetStatus("", false);
            configPartName = p.partInfo.name;
            imported = null;
            ignoreUnsupported = false;
            originalPartMass = p.partInfo.partPrefab != null ? p.partInfo.partPrefab.mass : p.mass;
            originalPartCost = p.partInfo.cost;
            originalSetupCount = 0;
            verifiedCosmeticB9 = false;
            replaceExisting = false;
            originalResources.Clear();
            importProblem = "";
            replacementProblems.Clear();
            restrictedProblems.Clear();
            issueScroll = Vector2.zero;
            conversionProblems.Clear();
            try
            {
                ImportExisting();
            }
            catch (Exception e)
            {
                importProblem = e.Message;
                setups.Clear();
            }
            if (setups.Count == 0)
            {
                Setup s = new Setup
                {
                    Name = "Original"
                };
                foreach (var r in p.Resources)
                {
                    s.Fuels.Add(new Fuel(r.resourceName, Fmt(r.maxAmount), Fmt(r.maxAmount > 0 ? 100 * r.amount / r.maxAmount : 0)));
                }

                foreach (var f in s.Fuels)
                {
                    originalResources.Add(f.Name);
                }

                setups.Add(s);
            }
            patchName = DefaultPatchName(p);
            Volume.LoadResourceVolumes();
            Volume.CalculatePartVolume();
            // Imported capacities are authoritative for existing tank configurations.
            // A mesh estimate must not invalidate a configuration that already exists.
            if (imported != null)
            {
                foreach (var setup in setups)
                {
                    setup.OriginalCapacityLiters = Volume.UsedVolume(setup);
                }

                tankVolumeLiters = Math.Max(tankVolumeLiters, setups.Max(x => x.OriginalCapacityLiters));
            }
            // Existing B9 capacities are authoritative at nominal (unadjusted) volume.
            if (imported != null && imported.GetValue("name") == "ModuleB9PartSwitch")
            {
                foreach (var setup in setups)
                {
                    setup.OriginalCapacityLiters = Volume.UsedVolume(setup);
                }

                double nominalCapacity = setups.Max(x => x.OriginalCapacityLiters);
                if (nominalCapacity > 0)
                {
                    tankVolumeLiters = nominalCapacity;
                }

                if (RestrictedEdit)
                {
                    stock = false;
                }
            }
            if (RestrictedOutput)
            {
                stock = false;
                foreach (var setup in setups)
                {
                    setup.OriginalCapacityLiters = Volume.UsedVolume(setup);
                }
            }
            // Preserve existing stock resource capacities and fill amounts.
            MarkConfigurationClean();
        }
        private string DefaultPatchName(Part selected)
        {
            // The first GameData directory in the part URL identifies its source mod.
            string[] folders = (selected.partInfo.partUrl ?? "").Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            int gameData = Array.FindIndex(folders, x => string.Equals(x, "GameData", StringComparison.OrdinalIgnoreCase));
            int index = gameData >= 0 ? gameData + 1 : 0;
            string modName = index < folders.Length ? folders[index] : "UnknownMod";
            string name = configPartName + "-" + modName + "-fuelSwitchPatch";
            return new string(name.Select(c => char.IsControl(c) || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c).ToArray()); 
        }

        private const int MaxGeneratedBytes = 16 * 1024 * 1024;
        private bool generatedBrowser, openGeneratedBrowser, closeGeneratedBrowser;
        private bool refreshGeneratedRequested, deleteGeneratedRequested, generatedHasSnapshot;
        private bool browseExports, requestedBrowseExports, generatedEditing;
        private string pendingPreviewFile;
        private Rect generatedRect = new Rect(220, 130, 850, 620);
        private Vector2 generatedListScroll, generatedTextScroll;
        private string[] generatedFiles = new string[0];
        private string generatedSelected,
            generatedLoaded,
            generatedOriginal,
            generatedText = "",
            generatedInitialText = "";
        private string generatedMessage = "", pendingVisualLoad, pendingDelete;
        private bool generatedWarning;
        private string loadedGeneratedPath, loadedGeneratedOriginal;
        private bool GeneratedDirty => generatedLoaded != null && generatedText != generatedInitialText;

        private void BrowserStatus(string message, bool warning = false)
        {
            generatedMessage = message;
            generatedWarning = warning;
            if (warning)
            {
                Log.Warning("[FuelSwitchConfigurator] " + message);
            }
        }
        private void ResetGeneratedBrowser()
        {
            generatedBrowser = openGeneratedBrowser = closeGeneratedBrowser = false;
            refreshGeneratedRequested = deleteGeneratedRequested = generatedHasSnapshot = false;
            generatedSelected = generatedLoaded = generatedOriginal = pendingVisualLoad = pendingDelete = null;
            generatedText = generatedInitialText = generatedMessage = "";
            generatedFiles = new string[0];
            generatedWarning = false;
            browseExports = requestedBrowseExports = generatedEditing = false;
            pendingPreviewFile = null;
            generatedListScroll = generatedTextScroll = Vector2.zero;
        }
        private void RefreshGeneratedFiles()
        {
            try
            {
                string dir = BrowserDirectory();
                generatedFiles = Directory.Exists(dir)
                    ? Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly)
                        .Where(p => string.Equals(Path.GetExtension(p), ".cfg", StringComparison.OrdinalIgnoreCase))
                        .Select(p => Path.GetFullPath(p)).OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToArray()
                    : new string[0];
                if (!generatedFiles.Contains(generatedSelected))
                {
                    generatedSelected = null;
                }

                ClearBrowserPreview();
                pendingDelete = null;
                BrowserStatus(generatedFiles.Length + " configuration file(s).");
                if (generatedSelected != null)
                {
                    PreviewGeneratedFile();
                }
            }
            catch (Exception e)
            {
                generatedFiles = new string[0];
                generatedSelected = null;
                ClearBrowserPreview();
                BrowserStatus("Cannot list configurations: " + e.Message, true);
            }
        }
        private string SafeGeneratedFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new IOException("Select a configuration first.");
            }

            string dir = Path.GetFullPath(GeneratedDirectory()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string exports = Path.GetFullPath(ExportsDirectory()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(path);
            string parent = Path.GetDirectoryName(full);
            return (!string.Equals(parent, dir, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(parent, exports, StringComparison.OrdinalIgnoreCase)) ||
                !string.Equals(Path.GetExtension(full), ".cfg", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("Only CFG files directly in Generated or FuelSwitchConfiguratorExports may be edited or deleted.")
                : !File.Exists(full)
                ? throw new IOException("Configuration no longer exists. Refresh the list.")
                : (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0
                ? throw new IOException("Linked configuration files are not supported.")
                : full;
        }
        private string ReadGeneratedFile(string path)
        {
            string full = SafeGeneratedFile(path);
            return new FileInfo(full).Length > MaxGeneratedBytes
                ? throw new IOException("Configuration exceeds the 16 MB editor limit.")
                : File.ReadAllText(full);
        }
        private void ClearBrowserPreview()
        {
            generatedLoaded = generatedOriginal = null;
            generatedText = generatedInitialText = "";
            generatedHasSnapshot = generatedEditing = false;
            generatedTextScroll = Vector2.zero;
        }
        private void PreviewGeneratedFile()
        {
            ClearBrowserPreview();
            LoadGeneratedText();
        }
        private void LoadGeneratedText()
        {
            try
            {
                string full = SafeGeneratedFile(generatedSelected);
                string text = ReadGeneratedFile(full), state;
                string payload = SnapshotSerializer.SavedPayload(text, out state);
                generatedLoaded = full;
                generatedOriginal = text;
                generatedText = generatedInitialText = payload;
                generatedHasSnapshot = state != null && !browseExports;
                generatedTextScroll = Vector2.zero;
                pendingDelete = null;
                BrowserStatus(browseExports ? "Drop-in configuration preview." : state == null ? "Preview ready. Legacy patches have no visual editor snapshot." : "Preview ready. Load for editing or open the fuel setup editor.");
            }
            catch (Exception e) { ClearBrowserPreview(); BrowserStatus("Load failed: " + e.Message, true); }
        }
        private void ReplaceGeneratedFile(string path, string expected, string contents)
        {
            string full = SafeGeneratedFile(path);
            if (ReadGeneratedFile(full) != expected)
            {
                throw new IOException("File changed on disk. Reload it before saving.");
            }
            // Write beside the original, then replace it atomically. Never delete
            // the old CFG if writing the replacement fails.
            string temp = Path.Combine(Path.GetDirectoryName(full), ".fsc-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                if (Encoding.UTF8.GetByteCount(contents) > MaxGeneratedBytes)
                {
                    throw new IOException("Configuration exceeds the 16 MB editor limit.");
                }

                File.WriteAllText(temp, contents, new UTF8Encoding(false));
                if (ReadGeneratedFile(full) != expected)
                {
                    throw new IOException("File changed on disk. Reload it before saving.");
                }

                File.Replace(temp, full, null);
            }
            finally
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
        }
        private Action pendingOverwrite;
        private string overwritePath;
        private int overwriteDecision;
        private bool showOverwrite;
        private Rect overwriteRect;

        private void RequestOverwrite(string path, Action write)
        {
            overwritePath = Path.GetFullPath(path);
            pendingOverwrite = write;
            overwriteDecision = 0;
            overwriteRect = new Rect((Screen.width - 500) / 2f, (Screen.height - 160) / 2f, 500, 160);
            RefreshEditorLock();
        }

        private void ProcessOverwrite()
        {
            if (pendingOverwrite != null && overwriteDecision != 0)
            {
                var write = pendingOverwrite;
                bool confirmed = overwriteDecision == 1;
                pendingOverwrite = null;
                overwriteDecision = 0;
                if (confirmed)
                {
                    try
                    {
                        write();
                    }
                    catch (Exception e)
                    {
                        if (generatedBrowser)
                        {
                            BrowserStatus("Save failed: " + e.Message, true);
                        }
                        else
                        {
                            SetStatus("Save failed: " + e.Message, true);
                        }

                        Log.Warning("[FuelSwitchConfigurator] " + e);
                    }
                }
                else if (generatedBrowser)
                {
                    BrowserStatus("Overwrite cancelled; file unchanged.");
                }
                else
                {
                    SetStatus("Overwrite cancelled; file unchanged.", false);
                }

                GUI.FocusControl(null);
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
            }
            showOverwrite = pendingOverwrite != null;
        }

        private void SaveNewOrConfirm(string path, string contents, Action completed)
        {
            if (File.Exists(path))
            {
                string expected = ReadGeneratedFile(path);
                RequestOverwrite(path, () =>
                {
                    ReplaceGeneratedFile(path, expected, contents);
                    completed();
                });
            }
            else
            {
                // CreateNew refuses to overwrite a file created after the existence check.
                using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(contents);
                }

                completed();
            }
        }

        private void SaveGeneratedText()
        {
            try
            {
                if (!GeneratedDirty)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(generatedText))
                {
                    throw new IOException("The configuration is empty. Use Delete to remove it.");
                }

                string path = generatedLoaded, expected = generatedOriginal, contents = generatedText;
                RequestOverwrite(path, () =>
                {
                    ReplaceGeneratedFile(path, expected, contents);
                    generatedOriginal = generatedInitialText = contents;
                    generatedHasSnapshot = false;
                    BrowserStatus(browseExports ? "Saved drop-in CFG text. Integrate it manually into the part configuration." : "Saved CFG text. Visual editor snapshot removed; restart KSP to apply changes.");
                });
            }
            catch (Exception e) { BrowserStatus("Save failed: " + e.Message, true); }
        }
        private void DeleteGeneratedFile()
        {
            try
            {
                string full = SafeGeneratedFile(pendingDelete);
                if (full != generatedSelected)
                {
                    throw new IOException("Selection changed. Confirm deletion again.");
                }

                if (full == generatedLoaded && ReadGeneratedFile(full) != generatedOriginal)
                {
                    throw new IOException("File changed on disk. Reload it before deleting.");
                }

                File.Delete(full);
                if (full == generatedLoaded)
                {
                    generatedLoaded = generatedOriginal = null;
                    generatedHasSnapshot = false;
                    generatedText = generatedInitialText = "";
                }
                RefreshGeneratedFiles();
                BrowserStatus("Deleted " + Path.GetFileName(full) + (browseExports ? "." : ". Restart KSP to remove its effects."));
            }
            catch (Exception e) { BrowserStatus("Delete failed: " + e.Message, true); }
            finally { pendingDelete = null; }
        }
        private void OpenGeneratedInEditor(string path)
        {
            var old = CaptureEdit();
            var previousPart = part;
            string oldPreview = preview;
            var oldVolumes = Volume.CaptureResourceVolumes();
            Dictionary<int, string> oldSections = new Dictionary<int, string>(previewSections);
            try
            {
                string full = SafeGeneratedFile(path), text = ReadGeneratedFile(full), encoded;
                string payload = SnapshotSerializer.SavedPayload(text, out encoded);
                if (encoded == null || text != generatedOriginal)
                {
                    throw new IOException("Snapshot missing or file changed. Reload it for text editing.");
                }

                var state = SnapshotSerializer.DecodeSnapshot(encoded);
                state.GeneratedPath = full;
                state.GeneratedOriginal = text;
                state.PatchName = Path.GetFileNameWithoutExtension(full);
                part = null;
                RestoreEdit(state);
                Volume.LoadResourceVolumes();
                Validate(false);
                // Reject stale or incompatible metadata instead of silently
                // regenerating a different patch from it.
                string regenerated = Emitter.Generate();
                if (regenerated.Replace("\r\n", "\n") != payload.Replace("\r\n", "\n")) 
                {
                    throw new IOException("Snapshot does not reproduce this patch. Use text editing instead.");
                }

                preview = regenerated;
                undo.Clear();
                redo.Clear();
                activePane = requestedPane = EditorPane.Switchers;
                ResetGeneratedBrowser();
                historyRestored = true;
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
                MarkConfigurationClean();
                SetStatus("Loaded saved configuration. Review changes before saving; restart KSP to apply them.", false);
            }
            catch (Exception e)
            {
                part = previousPart;
                RestoreEdit(old);
                preview = oldPreview;
                Volume.RestoreResourceVolumes(oldVolumes);
                foreach (var entry in oldSections)
                {
                    previewSections[entry.Key] = entry.Value;
                }

                BrowserStatus("Visual load failed: " + e.Message, true);
            }
        }
        private void ProcessGeneratedBrowser()
        {
            if (openGeneratedBrowser)
            {
                openGeneratedBrowser = false;
                generatedBrowser = true;
                RefreshGeneratedFiles();
                GUI.FocusControl(null);
            }
            if (browseExports != requestedBrowseExports && !GeneratedDirty)
            {
                browseExports = requestedBrowseExports;
                generatedSelected = pendingPreviewFile = pendingDelete = null;
                generatedListScroll = Vector2.zero;
                ClearBrowserPreview();
                RefreshGeneratedFiles();
                GUI.FocusControl(null);
            }
            if (pendingPreviewFile != null)
            {
                string path = pendingPreviewFile;
                pendingPreviewFile = null;
                if (!GeneratedDirty && generatedFiles.Contains(path))
                {
                    generatedSelected = path;
                    pendingDelete = null;
                    PreviewGeneratedFile();
                    GUI.FocusControl(null);
                }
            }
            if (refreshGeneratedRequested)
            {
                refreshGeneratedRequested = false;
                RefreshGeneratedFiles();
            }
            if (deleteGeneratedRequested)
            {
                deleteGeneratedRequested = false;
                if (!GeneratedDirty && pendingDelete != null)
                {
                    DeleteGeneratedFile();
                }
            }
            if (pendingVisualLoad != null)
            {
                string path = pendingVisualLoad;
                pendingVisualLoad = null;
                OpenGeneratedInEditor(path);
            }
            if (closeGeneratedBrowser)
            {
                ResetGeneratedBrowser();
                GUI.FocusControl(null);
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
            }
        }

        private string GeneratedDirectory()
        {
            return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor/Exported_Patches");
        }

        private string ExportsDirectory()
        {
            return Path.Combine(KSPUtil.ApplicationRootPath, "FuelSwitchConfiguratorExports");
        }
        private string BrowserDirectory()
        {
            return browseExports ? ExportsDirectory() : GeneratedDirectory();
        }

        private bool ExistingGeneratedPatch()
        {
            string target = "@PART[" + configPartName + "]:";
            foreach (string dir in new[] { GeneratedDirectory(), Path.Combine(KSPUtil.ApplicationRootPath, "GameData/FuelSwitchConfigurator/Generated") })
            {
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                if (File.Exists(Path.Combine(dir, part.partInfo.name + ".cfg")))
                {
                    return true;
                }

                if (Directory.EnumerateFiles(dir, "*.cfg").Any(file =>
                    File.ReadLines(file).Any(line => line.TrimStart().StartsWith(target, StringComparison.Ordinal))))
                {
                    return true;
                }
            }
            return false;
        }

        private string PatchFileName()
        {
            string name = (patchName ?? "").Trim();
            if (name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }

            if (string.IsNullOrWhiteSpace(name) || name.EndsWith(".") || name.EndsWith(" ") ||
                name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".IndexOf(c) >= 0))
            {
                throw new Exception("Enter a valid patch filename without a directory path.");
            }

            string stem = name.Split('.')[0].ToUpperInvariant();
            return new[] { "CON", "PRN", "AUX", "NUL" }.Contains(stem) ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9')
                ? throw new Exception("Reserved patch filename.")
                : name + ".cfg";
        }

        private static bool IsSwitcher(string n)
        {
            return n == "ModuleB9PartSwitch" || n == "FSfuelSwitch" || n == "InterstellarFuelSwitch";
        }
        // Resolve tank types instead of assuming every B9 switcher manages fuel.
        // Unknown tank definitions are treated conservatively as potential fuel switches.
        private static bool IsResourceSwitcher(ConfigNode module, ConfigNode[] tankDefs)
        {
            string name = module.GetValue("name");
            if (name != "ModuleB9PartSwitch")
            {
                return IsSwitcher(name);
            }

            foreach (var subtype in module.GetNodes("SUBTYPE"))
            {
                if (subtype.HasNode("RESOURCE"))
                {
                    return true;
                }

                string tank = subtype.GetValue("tankType");
                if (string.IsNullOrWhiteSpace(tank))
                {
                    continue;
                }

                var definitions = tankDefs.Where(d => d.GetValue("name") == tank).ToArray();
                if (definitions.Length == 0 && tank == "Structural")
                {
                    continue;
                }

                if (definitions.Length != 1 || definitions[0].HasNode("RESOURCE"))
                {
                    return true;
                }
            }
            return false;
        }

        private static double Number(ConfigNode n, string key, double fallback)
        {
            string v = n.GetValue(key);
            if (v == null)
            {
                return fallback;
            }

            double d;
            return !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || double.IsNaN(d) || double.IsInfinity(d)
                ? throw new Exception("Invalid " + key + ": " + v)
                : d;
        }
        private static bool NonZero(ConfigNode n, string key)
        {
            return Number(n, key, 0) != 0;
        }
        private static string[] Split(string s, char c)
        {
            return (s ?? "").Split(c).Select(x => x.Trim()).ToArray();
        }
        private void ImportExisting()
        {
            // Read effective part definitions, not the currently selected fuel load.
            string path = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/ModuleManager.ConfigCache");
            ConfigNode root = null;
            if (File.Exists(path))
            {
                try
                {
                    root = ConfigNode.Load(path);
                }
                catch (Exception e) { Log.Warning("[FuelSwitchConfigurator] Cache read failed: " + e.Message); }
            }
            var all = root == null ? new ConfigNode[0] : root.GetNodes("UrlConfig");
            var partNodes = root == null ? GameDatabase.Instance.GetConfigNodes("PART")
                : all.SelectMany(x => x.GetNodes("PART")).ToArray();
            var tankDefs = root == null ? GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE")
                : all.SelectMany(x => x.GetNodes("B9_TANK_TYPE")).ToArray();
            var parts = partNodes.Where(x => (x.GetValue("name") ?? "").Replace('_', '.') == part.partInfo.name.Replace('_', '.')).ToArray();
            if (parts.Length != 1)
            {
                if (part.Modules.Cast<PartModule>().Any(m => IsSwitcher(m.moduleName)))
                {
                    throw new Exception("Cannot uniquely identify effective part definition.");
                }

                return;
            }
            configPartName = parts[0].GetValue("name");
            originalPartMass = Number(parts[0], "mass", originalPartMass);
            originalPartCost = Number(parts[0], "cost", originalPartCost);
            var modules = parts[0].GetNodes("MODULE");
            if (!sculptedMode && ExistingGeneratedPatch())
            {
                RestrictReplacement("Existing generated patch must be removed before replacement and KSP restarted");
            }

            var candidates = modules.Where(m => IsResourceSwitcher(m, tankDefs)).ToArray();
            originalConfig = ConfigEmitter.OriginalFuelConfig(parts[0], candidates, tankDefs);
            verifiedCosmeticB9 = root != null &&
                modules.Any(m => m.GetValue("name") == "ModuleB9PartSwitch") &&
                !candidates.Any(m => m.GetValue("name") == "ModuleB9PartSwitch");
            if (modules.Any(m => m.GetValue("name") == "ModuleB9PartSwitch" && m.GetValue("moduleID") == "FSCFuel" && !candidates.Contains(m)))
            {
                RestrictReplacement("Existing non-resource B9 module uses reserved FSCFuel moduleID.");
            }

            if (candidates.Length == 0)
            {
                return;
            }

            if (candidates.Length > 1)
            {
                RestrictReplacement("Multiple fuel switch modules; imported setups cannot safely replace independent modules");
            }

            if (root == null)
            {
                RestrictReplacement("ModuleManager cache unavailable; effective replacement cannot be verified");
            }

            if (modules.Any(m => new[] { "FSmeshSwitch", "FStextureSwitch", "FStextureSwitch2", "InterstellarMeshSwitch", "InterstellarTextureSwitch", "InterstellarTextureSwitch2" }.Contains(m.GetValue("name"))))
            {
                if (candidates.Length == 1 && candidates[0].GetValue("name") == "ModuleB9PartSwitch")
                {
                    RestrictConversion("Potential linked mesh or texture switch");
                }
                else
                {
                    RestrictEditing("Potential linked mesh or texture switch");
                }
            }
            b9 = fs = ifs = false;
            foreach (var candidate in candidates)
            {
                string type = candidate.GetValue("name");
                b9 |= type == "ModuleB9PartSwitch";
                fs |= type == "FSfuelSwitch";
                ifs |= type == "InterstellarFuelSwitch";
                try
                {
                    ImportModule(candidate, modules, tankDefs);
                }
                catch (Exception e)
                {
                    RestrictReplacement(type + ": " + e.Message);
                    Log.Warning("[FuelSwitchConfigurator] Import failed: " + type + ": " + e.Message);
                }
            }
            if (setups.Count == 0)
            {
                throw new Exception(replacementProblems.Count == 0 ? "No importable configurations." : string.Join("\n", replacementProblems.ToArray()));
            }

            imported = candidates[0];
            sourceIndex = Array.IndexOf(modules.Where(m => m.GetValue("name") == imported.GetValue("name")).ToArray(), imported);
            foreach (var f in setups.SelectMany(x => x.Fuels))
            {
                originalResources.Add(f.Name);
            }

            for (int i = 0; i < setups.Count; i++)
            {
                string n = setups[i].Name.Trim();
                if (!SafeSetupName(n) || setups.Take(i).Any(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)))
                {
                    int number = i + 1;
                    do
                    {
                        n = "Tank" + number++;
                    }
                    while (setups.Where((x, index) => index != i).Any(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)));
                }
                setups[i].Name = n;
                setups[i].ImportedDisplayName = n;
                setups[i].OriginalResourceNames = setups[i].Fuels.Select(f => f.Name).ToArray();
            }
            originalSetupCount = setups.Count;
            LoadMassCost();
            SetStatus("Imported " + setups.Count + " configurations from " + candidates.Length + " fuel switch module(s).", false);
        }

        private static string ImportLabel(string label, string fallback)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                label = fallback;
            }

            if (label.StartsWith("#"))
            {
                label = KSP.Localization.Localizer.Format(label);
            }

            return label;
        }

        private void ImportModule(ConfigNode imported, ConfigNode[] modules, ConfigNode[] tankDefs)
        {
            string name = imported.GetValue("name");
            if (name == "ModuleB9PartSwitch")
            {
                if (string.Equals(imported.GetValue("switchInFlight"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    RestrictConversion("In-flight B9 switching requires manual conversion.");
                }

                string id = imported.GetValue("moduleID");
                foreach (ConfigNode child in imported.nodes)
                {
                    if (child.name != "SUBTYPE")
                    {
                        RestrictEditing("B9 module " + id + ": unsupported node " + child.name);
                    }
                }

                foreach (ConfigNode.Value value in imported.values)
                {
                    if (!new[] { "name", "moduleID", "baseVolume", "switcherDescription", "switcherDescriptionPlural", "uiGroupName", "uiGroupDisplayName", "switchInFlight", "parentID", "affectDragCubes", "affectFARVoxels", "advancedTweakablesOnly", "currentSubtype" }.Contains(value.name))
                    {
                        RestrictEditing("B9 module " + id + ": unsupported setting " + value.name);
                    }
                }

                if (!string.IsNullOrEmpty(id) && modules.Count(m => m.GetValue("name") == "ModuleB9PartSwitch" && m.GetValue("moduleID") == id) != 1)
                {
                    RestrictReplacement("Duplicate B9 moduleID prevents safe editing.");
                }

                string[] children = modules.Where(m => m.GetValue("name") == "ModuleB9PartSwitch" &&
                    !string.IsNullOrEmpty(id) && m.GetValue("parentID") == id).Select(m => m.GetValue("moduleID") ?? "(unnamed)").ToArray();
                if (children.Length > 0 || imported.HasValue("parentID"))
                {
                    RestrictConversion("B9 fuel switcher " + id + " is linked to " +
                        string.Join(", ", children.Concat(imported.HasValue("parentID") ? new[] { imported.GetValue("parentID") } : new string[0]).ToArray()) +
                        " (linked volume adjustments are preserved in B9-only output).");
                }

                int subtypeIndex = 0;
                foreach (var t in imported.GetNodes("SUBTYPE"))
                {
                    int index = subtypeIndex++;
                    string context = "B9 subtype " + (t.GetValue("name") ?? "(unnamed)") + ": ";
                    try
                    {
                        foreach (ConfigNode child in t.nodes)
                        {
                            RestrictEditing(context + "unsupported node " + child.name);
                        }

                        foreach (ConfigNode.Value value in t.values)
                        {
                            if (!new[] { "name", "title", "tankType", "volumeAdded", "volumeMultiplier", "descriptionSummary", "descriptionDetail", "primaryColor", "secondaryColor", "addedMass", "addedCost", "percentFilled", "resourcesTweakable", "upgradeRequired", "defaultSubtypePriority" }.Contains(value.name))
                            {
                                RestrictEditing(context + "unsupported setting " + value.name);
                            }
                        }

                        foreach (string key in new[] { "addedMass", "addedCost", "upgradeRequired", "resourcesTweakable" })
                        {
                            if (t.HasValue(key) && key != "addedMass" && key != "addedCost")
                            {
                                RestrictConversion(context + key + " cannot be preserved in another switcher.");
                            }
                        }

                        if (t.HasNode("RESOURCE"))
                        {
                            throw new Exception("B9 subtype resource overrides require a dedicated importer.");
                        }

                        string tank = t.GetValue("tankType") ?? "Structural";
                        var defs = tankDefs.Where(x => x.GetValue("name") == tank).ToArray();
                        Setup setup = new Setup
                        {
                            Name = ImportLabel(t.GetValue("title") ?? t.GetValue("name"), "Tank"),
                            OriginalSubtype = t,
                            OriginalIndex = index,
                            MetadataIndex = index,
                            B9Volume = Number(imported, "baseVolume", 0) * Number(t, "volumeMultiplier", 1) + Number(t, "volumeAdded", 0)
                        };
                        if (tank != "Structural")
                        {
                            if (defs.Length != 1)
                            {
                                throw new Exception("Missing or ambiguous B9 tank type: " + tank);
                            }

                            var d = defs[0];
                            setup.OriginalTank = d;
                            foreach (ConfigNode.Value value in d.values)
                            {
                                if (!new[] { "name", "tankMass", "tankCost" }.Contains(value.name))
                                {
                                    RestrictEditing("B9 tank " + tank + ": unsupported setting " + value.name);
                                }
                            }

                            foreach (ConfigNode child in d.nodes)
                            {
                                if (child.name != "RESOURCE")
                                {
                                    RestrictEditing("B9 tank " + tank + ": unsupported node " + child.name);
                                }
                            }
                            // Tank-type mass/cost coefficients are converted at nominal B9 volume.
                            double volume = setup.B9Volume;
                            if (!(volume > 0))
                            {
                                throw new Exception("B9 tank has no positive base volume.");
                            }

                            foreach (var r in d.GetNodes("RESOURCE"))
                            {
                                string resourceName = r.GetValue("name");
                                foreach (ConfigNode.Value value in r.values)
                                {
                                    if (!new[] { "name", "unitsPerVolume", "percentFilled" }.Contains(value.name))
                                    {
                                        RestrictEditing("B9 tank " + tank + " resource " + resourceName + ": unsupported setting " + value.name);
                                    }
                                }

                                foreach (ConfigNode child in r.nodes)
                                {
                                    RestrictEditing("B9 tank " + tank + " resource " + resourceName + ": unsupported node " + child.name);
                                }

                                double capacity = volume * Number(r, "unitsPerVolume", 0);
                                double fill = Number(r, "percentFilled", Number(t, "percentFilled", Number(d, "percentFilled", 100)));
                                if (string.IsNullOrEmpty(resourceName) || capacity <= 0 || double.IsInfinity(capacity) || fill < 0 || fill > 100)
                                {
                                    throw new Exception("Invalid B9 resource definition: " + resourceName);
                                }

                                setup.Fuels.Add(new Fuel(resourceName, Fmt(capacity), Fmt(fill)));
                            }
                        }
                        setups.Add(setup);
                    }
                    catch (Exception e) { RestrictReplacement(context + e.Message); }
                }
            }
            else
            {
                if (string.Equals(imported.GetValue("availableInFlight"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    RestrictEditing(name + ": in-flight switching must be preserved.");
                }

                foreach (ConfigNode child in imported.nodes)
                {
                    RestrictEditing(name + ": unsupported node " + child.name);
                }

                foreach (ConfigNode.Value value in imported.values)
                {
                    if (!new[] { "name", "resourceNames", "resourceAmounts", "tankSwitchNames", "tankGuiNames", "availableInEditor", "availableInFlight", "displayCurrentTankCost", "displayTankCost", "tankMass", "tankCost", "tankResourceMassDivider", "initialResourceAmounts", "basePartMass", "resourceMassDivider", "tankTechReq", "tankTechReqs" }.Contains(value.name))
                    {
                        RestrictEditing(name + ": unsupported setting " + value.name);
                    }
                }

                foreach (string key in new[] { "resourceNames", "resourceAmounts", "initialResourceAmounts", "tankSwitchNames", "tankGuiNames" })
                {
                    if (imported.GetValues(key).Length > 1)
                    {
                        RestrictReplacement(name + ": repeated " + key + " fields cannot safely be patched.");
                    }
                }

                string[] names = Split(imported.GetValue("resourceNames"), ';');
                string[] amounts = Split(imported.GetValue("resourceAmounts"), ';');
                string[] initial = imported.HasValue("initialResourceAmounts") ? Split(imported.GetValue("initialResourceAmounts"), ';') : null;
                if (initial != null && initial.Length != names.Length)
                {
                    RestrictReplacement(name + ": initial resource configuration counts do not match.");
                }

                string[] labels = Split(imported.GetValue("tankSwitchNames") ?? imported.GetValue("tankGuiNames"), ';');
                if (names.Length != amounts.Length)
                {
                    RestrictReplacement(name + ": resource configuration counts do not match.");
                }

                foreach (string key in new[]
                {
                    "tankResourceMassDivider","resourceMassDivider","tankTechReq","tankTechReqs"
                })
                {
                    if (imported.HasValue(key) && Split(imported.GetValue(key), ';').Any(v => v != "0" && v != "0.0" && v != ""))
                    {
                        RestrictEditing(name + ": unsupported fuel switch setting: " + key);
                    }
                }

                for (int i = 0; i < names.Length; i++)
                {
                    try
                    {
                        Setup setup = new Setup
                        {
                            Name = ImportLabel(labels.Length == names.Length ? labels[i] : null, string.Join(" + ", Split(names[i], ','))),
                            OriginalIndex = i,
                            MetadataIndex = i
                        };
                        if (i >= amounts.Length || (initial != null && i >= initial.Length))
                        {
                            throw new Exception("Missing capacity or initial amount list.");
                        }

                        string[] rs = Split(names[i], ',');
                        string[] vs = Split(amounts[i], ',');
                        if (rs.Length != vs.Length)
                        {
                            throw new Exception("Resource and capacity counts do not match.");
                        }

                        for (int j = 0; j < rs.Length; j++)
                        {
                            if (rs[j] == "Structural" || rs[j] == "" && vs[j] == "0")
                            {
                                RestrictReplacement(name + ": structural or empty resource slots cannot safely be edited in place.");
                                continue;
                            }
                            double capacity = Parse(vs[j]);
                            string[] fills = initial == null ? vs : Split(initial[i], ',');
                            if (fills.Length != rs.Length)
                            {
                                throw new Exception("Initial resource counts do not match.");
                            }

                            double amount = Parse(fills[j]);
                            if (capacity <= 0 || amount < 0 || amount > capacity)
                            {
                                throw new Exception("Invalid imported resource amounts.");
                            }

                            setup.Fuels.Add(new Fuel(rs[j], vs[j], Fmt((amount / capacity) * 100)));
                        }
                        setups.Add(setup);
                    }
                    catch (Exception e) { RestrictReplacement(name + " setup " + (i + 1) + ": " + e.Message); }
                }
            }
        }
        private void SetStatus(string message, bool warning)
        {
            error = message;
            statusIsWarning = warning;
        }

        private bool HasConfiguration => part != null || externalImport || loadedGeneratedPath != null;

        private void CopySetupResources(Setup source, Setup target)
        {
            try
            {
                if (source == target)
                {
                    return;
                }
                // Restricted imports may change values, never the resource identities/order.
                if (RestrictedEdit && !target.Fuels.Select(f => f.Name).SequenceEqual(source.Fuels.Select(f => f.Name)))
                {
                    throw new Exception("Restricted editing requires identical resource names and order.");
                }

                Setup proposed = new Setup();
                foreach (var fuel in source.Fuels)
                {
                    double capacity = Parse(fuel.Capacity), fill = Parse(fuel.Fill);
                    if (capacity <= 0 || fill < 0 || fill > 100 || PartResourceLibrary.Instance.GetDefinition(fuel.Name) == null)
                    {
                        throw new Exception("Invalid source resource: " + fuel.Name);
                    }

                    proposed.Fuels.Add(new Fuel(fuel.Name, fuel.Capacity, fuel.Fill));
                }
                double limit = Volume.SetupLimit(target);
                if (proposed.Fuels.Count > 0 && (!(limit > 0) || Volume.UsedVolume(proposed) > limit + Math.Max(1e-9, limit * 1e-10)))
                {
                    throw new Exception("Source resources exceed the destination tank capacity.");
                }
                // Commit atomically; retain the target's name, mass/cost, original tank and subtype metadata.
                target.Fuels = proposed.Fuels;
                GUI.FocusControl(null);
                SetStatus("Resources copied from " + source.Name + ".", false);
            }
            catch (Exception e) { SetStatus(e.Message, true); }
        }

        // Presets are portable resource ratios, not snapshots of part-specific switcher metadata.
        [Serializable]
        private class PresetFuel
        {
            public string name; public double weight, fill;
        }
        [Serializable]
        private class PresetSetup
        {
            public string name; public PresetFuel[] fuels;
        }
        [Serializable]
        private class FuelPreset
        {
            public string name, category; public bool group; public PresetSetup[] setups;
        }
        [Serializable]
        private class PresetDocument
        {
            public int version; public FuelPreset[] presets;
        }
        private static bool PositiveFinite(double x)
        {
            return x > 0 && !double.IsInfinity(x) && !double.IsNaN(x);
        }
        private void ImportExternal(bool clipboard)
        {
            string temp = null;
            try
            {
                string path = importPath.Trim().Trim('"');
                if (clipboard)
                {
                    temp = Path.GetTempFileName();
                    File.WriteAllText(temp, GUIUtility.systemCopyBuffer);
                    path = temp;
                }
                var root = ConfigNode.Load(path) ?? throw new Exception("Cannot read configuration.");

                var parts = root.nodes.Cast<ConfigNode>().Where(n => n.name == "PART" || n.name.StartsWith("PART:NEEDS[", StringComparison.Ordinal)).ToArray();
                if (parts.Length > 1)
                {
                    throw new Exception("Import one PART at a time.");
                }

                var definition = parts.Length == 1 ? parts[0] : root;
                var modules = definition.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:NEEDS[", StringComparison.Ordinal)).ToArray();
                var localTanks = root.nodes.Cast<ConfigNode>().Where(n => n.name == "B9_TANK_TYPE" || n.name.StartsWith("B9_TANK_TYPE:NEEDS[", StringComparison.Ordinal)).ToArray();
                var tanks = localTanks.Concat(GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE").Where(n => !localTanks.Any(t => t.GetValue("name") == n.GetValue("name")))).ToArray();
                var candidates = modules.Where(n => IsResourceSwitcher(n, tanks)).ToArray();
                if (candidates.Length > 1)
                {
                    throw new Exception("Provide a plain CFG with only one resource-switching MODULE.");
                }

                if (root.nodes.Cast<ConfigNode>().Any(n => n.name.StartsWith("@", StringComparison.Ordinal) || n.name.StartsWith("%", StringComparison.Ordinal)))
                {
                    throw new Exception("ModuleManager patch operations are not imported; provide a resolved PART or plain MODULE.");
                }

                if (candidates.Length == 0 && !definition.HasNode("RESOURCE"))
                {
                    throw new Exception("No supported fuel module or stock resources found.");
                }
                // Parse transactionally. External imports are independent of installed parts.
                var old = CaptureEdit();
                try
                {
                    setups.Clear();
                    replacementProblems.Clear();
                    restrictedProblems.Clear();
                    conversionProblems.Clear();
                    importProblem = "";
                    imported = candidates.FirstOrDefault();
                    sourceIndex = imported == null ? -1 : Array.IndexOf(modules.Where(n => n.GetValue("name") == imported.GetValue("name")).ToArray(), imported);
                    configPartName = parts.Length == 1 ? definition.GetValue("name") : (part != null ? part.partInfo.name : "ExternalTank");
                    if (!Safe(configPartName))
                    {
                        throw new Exception("Invalid or missing PART name.");
                    }

                    originalPartMass = Number(definition, "mass", part != null ? old.OriginalMass : double.NaN);
                    originalPartCost = Number(definition, "cost", part != null ? old.OriginalCost : double.NaN);
                    Volume.LoadResourceVolumes();
                    if (imported != null)
                    {
                        ImportModule(imported, modules, tanks);
                    }
                    else
                    {
                        Setup setup = new Setup { Name = "Original" };
                        foreach (var node in definition.GetNodes("RESOURCE"))
                        {
                            string resource = node.GetValue("name");
                            double cap = Number(node, "maxAmount", 0), amount = Number(node, "amount", cap);
                            if (!Safe(resource) || !(cap > 0) || amount < 0 || amount > cap)
                            {
                                throw new Exception("Invalid stock resource: " + resource);
                            }

                            setup.Fuels.Add(new Fuel(resource, Fmt(cap), Fmt(100 * amount / cap)));
                        }
                        setups.Add(setup);
                    }
                    if (setups.Count == 0 || replacementProblems.Count > 0)
                    {
                        throw new Exception(string.Join("; ", replacementProblems.ToArray()) + " No complete import available.");
                    }

                    HashSet<string> usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < setups.Count; i++)
                    {
                        var x = setups[i];
                        string name = x.Name;
                        int suffix = 1;
                        while (!SafeSetupName(name) || !usedNames.Add(name))
                        {
                            name = "Tank" + (i + 1) + "_" + suffix++;
                        }

                        x.Name = x.ImportedDisplayName = name;
                        x.OriginalResourceNames = x.Fuels.Select(f => f.Name).ToArray();
                        x.OriginalCapacityLiters = Volume.UsedVolume(x);
                    }
                    originalSetupCount = setups.Count;
                    LoadMassCost();
                    if (replacementProblems.Count > 0)
                    {
                        throw new Exception(string.Join("; ", replacementProblems.ToArray()));
                    }

                    originalResources.Clear();
                    foreach (var f in setups.SelectMany(x => x.Fuels))
                    {
                        originalResources.Add(f.Name);
                    }

                    ResetVolumeOptions();
                    tankVolumeLiters = setups.Max(x => x.OriginalCapacityLiters);
                    partVolumeLiters = 0;
                    volumeProblem = "External import: capacity inferred from the largest supplied setup (no model measurement).";
                    originalConfig = ConfigEmitter.OriginalFuelConfig(definition, candidates, tanks);
                    loadedGeneratedPath = loadedGeneratedOriginal = null;
                    tab = 0;
                    defaultChanged = false;
                    externalImport = true;
                    dropInConfig = true;
                    ignoreUnsupported = false;
                    verifiedCosmeticB9 = false;
                    stock = imported == null;
                    b9 = imported != null && imported.GetValue("name") == "ModuleB9PartSwitch";
                    fs = imported != null && imported.GetValue("name") == "FSfuelSwitch";
                    ifs = imported != null && imported.GetValue("name") == "InterstellarFuelSwitch";
                    patchName = configPartName + "-external-fuelSwitchPatch";
                    replaceExisting = false;
                    preview = "";
                    previewSections.Clear();
                    SetStatus("Imported " + setups.Count + " setups from external configuration.", false);
                }
                catch { RestoreEdit(old); throw; }
            }
            catch (Exception e) { SetStatus("Import failed: " + e.Message, true); }
            finally
            {
                if (temp != null)
                {
                    try
                    {
                        File.Delete(temp);
                    }
                    catch (IOException) { }
                }
            }
        }
        private void ApplyTankRatio()
        {
            if (RestrictedEdit || selectedRatio == null || !setups.Contains(ratioSetup) || !(Volume.SetupLimit(ratioSetup) > 0))
            {
                return;
            }

            try
            {
                // Replace the entire resource list, regardless of previous allocation.
                ratioSetup.Fuels = Volume.BuildRatioResources(selectedRatio, ratioSetup);
                preview = "";
                pickingRatio = false;
                SetStatus("Applied tank ratio: " + selectedRatio.Label, false);
            }
            catch (Exception e) { SetStatus(e.Message, true); }
        }

        private void OpenResourcePicker(Setup setup)
        {
            if (RestrictedEdit)
            {
                return;
            }

            pickerSetup = setup;
            selectedResources.Clear();
            foreach (var fuel in setup.Fuels)
            {
                selectedResources.Add(fuel.Name);
            }

            availableResources = PartResourceLibrary.Instance.resourceDefinitions
                .Cast<PartResourceDefinition>().Select(x => x.name)
                .Concat(selectedResources).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            resourceSearch = "";
            pickerScroll = Vector2.zero;
            pickingResources = true;
        }

        private static double Parse(string value)
        {
            double result;
            return !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
                double.IsNaN(result) || double.IsInfinity(result)
                ? throw new Exception("Invalid number: " + value)
                : result;
        }

        private static string Fmt(double v)
        {
            return v.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static bool Safe(string s)
        {
            return !string.IsNullOrEmpty(s) && s.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.');
        }
        private static bool SafeSetupName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.All(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.' || c == '/');
        }

        private void Validate(bool save, bool independentPart = false)
        {
            if (externalImport && !dropInConfig)
            {
                throw new Exception("External imports are drop-in only; select the installed part again to generate a replacement patch.");
            }

            if (importProblem != "")
            {
                throw new Exception(importProblem);
            }

            string[] blockingProblems = replacementProblems.Where(x => !independentPart || x != "Existing generated patch must be removed before replacement and KSP restarted").ToArray();
            if (blockingProblems.Length > 0)
            {
                throw new Exception(string.Join("\n", blockingProblems));
            }

            if (RestrictedEdit && imported != null && (setups.Count != originalSetupCount ||
                setups.Where((setup, index) => setup.OriginalIndex != index || setup.OriginalResourceNames == null ||
                    !setup.OriginalResourceNames.SequenceEqual(setup.Fuels.Select(f => f.Name))).Any()))
            {
                throw new Exception("Imported setup structure has changed. Re-select the part or enable Ignore unsupported settings.");
            }

            if (RestrictedOutput)
            {
                string type = imported.GetValue("name");
                if (stock || b9 != (type == "ModuleB9PartSwitch") || fs != (type == "FSfuelSwitch") || ifs != (type == "InterstellarFuelSwitch"))
                {
                    throw new Exception("Restricted editing requires selecting only the original fuel switcher.");
                }
            }
            if (EditB9 && Number(imported, "baseVolume", 0) <= 0 && setups.Any(x => x.OriginalSubtype == null && x.Fuels.Count > 0))
            {
                throw new Exception("Cannot add a subtype to a B9 module with no positive baseVolume.");
            }

            if (save && !dropInConfig && imported != null && !replaceExisting)
            {
                throw new Exception("Confirm replacement of the imported fuel switcher.");
            }

            if (!externalImport && part != null && part.Modules.Cast<PartModule>().Any(m => m.moduleName == "ModuleFuelTanks"))
            {
                throw new Exception("Modular Fuel Tanks is not supported.");
            }

            if (!externalImport && part != null && imported == null && part.Modules.Cast<PartModule>().Any(m => IsSwitcher(m.moduleName) && !(verifiedCosmeticB9 && m.moduleName == "ModuleB9PartSwitch")))
            {
                throw new Exception("Existing switcher could not be safely imported.");
            }

            if (stock && !b9 && !fs && !ifs && (HasAdjustment(true) || HasAdjustment(false)))
            {
                throw new Exception("Stock-only output cannot represent switcher mass/cost adjustments. Clear adjustments or select a switcher.");
            }

            if (!stock && !b9 && !fs && !ifs)
            {
                throw new Exception("Select at least one output format.");
            }

            if ((!externalImport && loadedGeneratedPath == null && (part == null || !Safe(part.partInfo.name))) || !Safe(configPartName))
            {
                throw new Exception("Unsupported part name.");
            }

            if (setups.Count == 0)
            {
                throw new Exception("Add at least one setup.");
            }

            if (part != null && !externalImport && loadedGeneratedPath == null && imported == null && manualVolume <= 0 &&
                volumeProblem == VolumeMath.MeasuringMessage)
            {
                throw new Exception("Wait for the shared model volume calculation to finish.");
            }

            if (!(Volume.EffectiveTankVolume > 0))
            {
                throw new Exception("Cannot determine available part volume: " + volumeProblem);
            }

            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in setups)
            {
                s.Name = s.Name.Trim();
                if (!string.IsNullOrWhiteSpace(s.MassAdjustment))
                {
                    Parse(s.MassAdjustment);
                }

                if (!string.IsNullOrWhiteSpace(s.CostAdjustment))
                {
                    Parse(s.CostAdjustment);
                }

                if (!SafeSetupName(s.Name) || !names.Add(s.Name))
                {
                    throw new Exception("Setup names must be nonempty and unique; use letters, numbers, spaces, underscores, hyphens or periods.");
                }

                if (s.Fuels.Count == 0 && (fs || ifs))
                {
                    throw new Exception("Empty configurations currently supported only by B9.");
                }

                if (Volume.UsedVolume(s) > Volume.SetupLimit(s) + Math.Max(1e-9, Volume.SetupLimit(s) * 1e-10))
                {
                    throw new Exception("Setup " + s.Name + " exceeds available tank volume.");
                }

                HashSet<string> resources = new HashSet<string>();
                foreach (var f in s.Fuels)
                {
                    double v;
                    if (!Safe(f.Name) || PartResourceLibrary.Instance.GetDefinition(f.Name) == null || !resources.Add(f.Name))
                    {
                        throw new Exception("Unknown or repeated resource: " + f.Name);
                    }

                    if (!double.TryParse(f.Capacity, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v) || v <= 0)
                    {
                        throw new Exception("Invalid capacity: " + f.Capacity);
                    }

                    double fill = Parse(f.Fill);
                    if (fill < 0 || fill > 100)
                    {
                        throw new Exception("Fill percentage must be between 0 and 100: " + f.Name);
                    }

                    f.Capacity = Fmt(v);
                    f.Fill = Fmt(fill);
                }
            }
        }
        private const string FuelTemplateName = "PSFuelConfigTemplate";
        private const string FuelTemplatePrefix = "FSC_" + FuelTemplateName + "_";

        // Generate drop-in blocks using an export-name placeholder, so each new PART
        // receives its own B9 tank definitions instead of sharing global tank names.
        private string BuildIndependentFuelBlocks()
        {
            bool previousDropIn = dropInConfig;
            string previousName = configPartName;
            try
            {
                dropInConfig = true;
                Validate(false, true);
                configPartName = FuelTemplateName;
                string text = Emitter.Generate();
                var root = ConfigNode.Parse(text) ?? throw new InvalidOperationException("Cannot parse generated fuel configuration.");

                if (root.nodes.Count == 0 && (!stock || b9 || fs || ifs || setups[0].Fuels.Count != 0))
                {
                    throw new InvalidOperationException("No fuel configuration was generated.");
                }

                var metadata = root.AddNode("FSC_MANAGED");
                // Keep the exact validated alternatives in the private save block.
                // ApplyIndependentFuelBlocks never emits this metadata into PART.
                if (weldedMode)
                {
                    foreach (var setup in setups)
                    {
                        var saved = metadata.AddNode("WELD_SETUP");
                        saved.AddValue("name", setup.Name);
                        saved.AddValue("limit", Volume.SetupLimit(setup).ToString("R", CultureInfo.InvariantCulture));
                        foreach (var fuel in setup.Fuels)
                        {
                            var resource = saved.AddNode("RESOURCE");
                            resource.AddValue("name", fuel.Name);
                            resource.AddValue("maxAmount", fuel.Capacity);
                            resource.AddValue("amount", (Parse(fuel.Capacity) * Parse(fuel.Fill) / 100).ToString("R", CultureInfo.InvariantCulture));
                        }
                    }
                }

                foreach (string name in originalResources.Concat(setups.SelectMany(x => x.Fuels).Select(x => x.Name)).Distinct())
                {
                    metadata.AddValue("resource", name);
                }

                if (imported != null)
                {
                    metadata.AddValue("module", imported.GetValue("name"));
                    metadata.AddValue("index", sourceIndex);
                    if (imported.HasValue("moduleID"))
                    {
                        metadata.AddValue("moduleID", imported.GetValue("moduleID"));
                    }
                }
                return string.Join("\n", root.nodes.Cast<ConfigNode>().Select(ConfigEmitter.NodeText).ToArray());
            }
            finally { dropInConfig = previousDropIn; configPartName = previousName; previewSections.Clear(); }
        }

        private void SaveForSculptedPart()
        {
            try
            {
                if (!sculptedMode || !IsCraftPart(part))
                {
                    throw new InvalidOperationException("Select a sculpted craft part first.");
                }

                var owner = part.FindModuleImplementing<ModulePartSculptor>() ?? throw new InvalidOperationException("The part has no PartSculptor module.");

                string blocks = BuildIndependentFuelBlocks();
                string snapshot = SnapshotSerializer.EncodeSnapshot(CaptureEdit());
                EditorUndoSupport.RecordBeforeChange();
                owner.sculptedFuelSnapshot = snapshot;
                owner.sculptedFuelBlocks = Convert.ToBase64String(Encoding.UTF8.GetBytes(blocks));
                MarkConfigurationClean();
                GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
                SetStatus("Saved for this sculpted part. Fuel settings will be included in its individual morphed-part export.", false);
            }
            catch (Exception e) { SetStatus("Save failed: " + e.Message, true); Log.Warning("[FuelSwitchConfigurator] " + e); }
        }

        private bool HasSavedSculptedFuel
        {
            get
            {
                var owner = part?.FindModuleImplementing<ModulePartSculptor>();
                return owner != null && !string.IsNullOrEmpty(owner.sculptedFuelBlocks);
            }
        }

        private void ClearSavedSculptedFuel()
        {
            if (!sculptedMode || !IsCraftPart(part))
            {
                return;
            }

            var owner = part.FindModuleImplementing<ModulePartSculptor>();
            if (owner == null || !HasSavedSculptedFuel)
            {
                return;
            }

            EditorUndoSupport.RecordBeforeChange();
            owner.sculptedFuelSnapshot = owner.sculptedFuelBlocks = "";
            cleanFingerprint = null;
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            SetStatus("Removed the saved fuel configuration from this craft part. Current edits remain in the window.", false);
        }

        private void ExportCompletePart()
        {
            try
            {
                if (sculptedMode || externalImport || loadedGeneratedPath != null || !IsCraftPart(part))
                {
                    throw new InvalidOperationException("Select an installed craft part to export a complete PART configuration.");
                }

                string blocks = BuildIndependentFuelBlocks();
                string path = MorphedPartExporter.ExportFuelConfiguredPart(part, blocks);
                MarkConfigurationClean();
                SetStatus("Exported complete part configuration: " + path + ". Restart KSP to load the new part.", false);
            }
            catch (Exception e) { SetStatus("Export failed: " + e.Message, true); Log.Warning("[FuelSwitchConfigurator] " + e); }
        }

        internal static List<WeldFuelSetup> ReadWeldSetups(ConfigNode metadata, bool switched)
        {
            VolumeMath volume = new VolumeMath(instance);
            volume.LoadResourceVolumes();
            List<WeldFuelSetup> result = new List<WeldFuelSetup>();
            foreach (var saved in metadata.GetNodes("WELD_SETUP"))
            {
                WeldFuelSetup setup = new WeldFuelSetup
                {
                    Name = saved.GetValue("name"),
                    AvailableLiters = PartExportUtilities.ConfigNumber(saved, "limit", -1)
                };
                foreach (var resource in WeldedPartExporter.ReadWeldResources(saved))
                {
                    if (PartResourceLibrary.Instance.GetDefinition(resource.ResourceName) == null)
                    {
                        throw new InvalidOperationException("Unknown resource in welded setup: " + resource.ResourceName);
                    }

                    resource.ManagedByFuelSwitcher = switched;
                    setup.UsedLiters += resource.MaxAmount * volume.ResourceVolume(resource.ResourceName);
                    setup.Resources.Add(resource);
                }
                if (setup.AvailableLiters <= 0 || setup.UsedLiters > setup.AvailableLiters + Math.Max(1e-9, setup.AvailableLiters * 1e-10))
                {
                    throw new InvalidOperationException("Setup " + setup.Name + " exceeds available welded tank volume.");
                }

                result.Add(setup);
            }
            return result.Count == 0
                ? throw new InvalidOperationException("Reopen Fuel Switch Configurator and save the welded setup to validate its capacity.")
                : result;
        }

        internal static void ValidateWeldFuelEdits(ConfigNode metadata, IEnumerable<WeldResourcePlan> resources)
        {
            // Only the first alternative has a stock fallback. Do not count
            // other resources such as batteries against the edited tank.
            HashSet<string> names = new HashSet<string>(metadata.GetValues("resource"), StringComparer.Ordinal);
            VolumeMath volume = new VolumeMath(instance);
            volume.LoadResourceVolumes();
            double limit = PartExportUtilities.ConfigNumber(metadata.GetNode("WELD_SETUP"), "limit", -1);
            double used = resources.Where(r => names.Contains(r.ResourceName))
                .Sum(r => r.MaxAmount * volume.ResourceVolume(r.ResourceName));
            if (limit <= 0 || used > limit + Math.Max(1e-9, limit * 1e-10))
            {
                throw new InvalidOperationException("Edited resources exceed available welded tank volume.");
            }
        }

        // Only fuel resources and the specific imported resource switcher are
        // replaced. Cosmetic B9 modules and all unrelated modules stay intact.
        internal static ConfigNode[] ApplyIndependentFuelBlocks(ConfigNode cfg, string serialized, string exportName)
        {
            ConfigNode root = ConfigNode.Parse(serialized);
            var metadata = (root?.GetNode("FSC_MANAGED")) ?? throw new InvalidOperationException("Missing saved fuel configuration metadata.");

            HashSet<string> resources = new HashSet<string>(metadata.GetValues("resource"), StringComparer.Ordinal);
            foreach (var node in cfg.nodes.Cast<ConfigNode>().ToArray())
            {
                if ((node.name == "RESOURCE" || node.name.StartsWith("RESOURCE:", StringComparison.Ordinal)) && resources.Contains(node.GetValue("name")))
                {
                    cfg.RemoveNode(node);
                }
            }

            string type = metadata.GetValue("module");
            if (!string.IsNullOrEmpty(type))
            {
                var matching = cfg.nodes.Cast<ConfigNode>().Where(n => (n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal)) && n.GetValue("name") == type).ToArray();
                string id = metadata.GetValue("moduleID");
                if (!string.IsNullOrEmpty(id))
                {
                    matching = matching.Where(n => n.GetValue("moduleID") == id).ToArray();
                }

                if (matching.Length > 1)
                {
                    throw new InvalidOperationException("Ambiguous fuel switch module in exported part: " + type);
                }

                if (matching.Length == 1)
                {
                    cfg.RemoveNode(matching[0]);
                }
            }
            string prefix = "FSC_" + exportName.Replace("_", "_u").Replace("-", "_h").Replace(".", "_d") + "_";
            List<ConfigNode> tanks = new List<ConfigNode>();
            foreach (ConfigNode node in root.nodes)
            {
                if (node.name == "FSC_MANAGED")
                {
                    continue;
                }

                if (node.name == "B9_TANK_TYPE" || node.name.StartsWith("B9_TANK_TYPE:", StringComparison.Ordinal))
                {
                    string tank = node.GetValue("name");
                    if (string.IsNullOrEmpty(tank) || !tank.StartsWith(FuelTemplatePrefix, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("Invalid generated B9 tank name.");
                    }

                    node.SetValue("name", prefix + tank.Substring(FuelTemplatePrefix.Length), true);
                    tanks.Add(node);
                }
                else if (node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal))
                {
                    foreach (var subtype in node.GetNodes("SUBTYPE"))
                    {
                        string tank = subtype.GetValue("tankType");
                        if (!string.IsNullOrEmpty(tank) && tank.StartsWith(FuelTemplatePrefix, StringComparison.Ordinal))
                        {
                            subtype.SetValue("tankType", prefix + tank.Substring(FuelTemplatePrefix.Length), true);
                        }
                    }
                    cfg.AddNode(node);
                }
                else if (node.name == "RESOURCE" || node.name.StartsWith("RESOURCE:", StringComparison.Ordinal))
                {
                    cfg.AddNode(node);
                }
                else
                {
                    throw new InvalidOperationException("Unexpected fuel configuration node: " + node.name);
                }
            }
            return tanks.ToArray();
        }

        private bool generatedThisEvent;
        private void Run(bool save)
        {
            try
            {
                preview = "";
                previewScroll = Vector2.zero;
                Validate(save, sculptedMode);
                preview = Emitter.Generate();
                generatedThisEvent = true;
                if (string.IsNullOrWhiteSpace(preview))
                {
                    throw new Exception("No patch was generated. Check the selected output formats.");
                }

                SetStatus("Preview generated.", false);
                if (save)
                {
                    if (sculptedMode)
                    {
                        throw new InvalidOperationException("Use Save for Sculpted part in this mode.");
                    }

                    string dir = dropInConfig ? ExportsDirectory() : GeneratedDirectory();
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, PatchFileName());
                    if (dropInConfig)
                    {
                        SaveNewOrConfirm(path, preview, () => { MarkConfigurationClean(); SetStatus("Saved drop-in config: " + path, false); });
                        return;
                    }
                    if (loadedGeneratedPath != null)
                    {
                        if (!string.Equals(Path.GetFullPath(path), loadedGeneratedPath, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new IOException("A loaded patch must be saved under its original filename.");
                        }

                        string contents = SnapshotSerializer.BuildSavedPatch(preview, CaptureEdit());
                        RequestOverwrite(path, () =>
                        {
                            ReplaceGeneratedFile(loadedGeneratedPath, loadedGeneratedOriginal, contents);
                            loadedGeneratedOriginal = contents;
                            foreach (var state in undo.Concat(redo))
                            {
                                if (state.GeneratedPath == loadedGeneratedPath)
                                {
                                    state.GeneratedOriginal = contents;
                                }
                            }

                            MarkConfigurationClean();
                            SetStatus("Saved: " + path + ". Restart KSP to apply changes.", false);
                        });
                        return;
                    }
                    if (File.Exists(path) && !File.ReadLines(path).Any(line => line.TrimStart().StartsWith("@PART[" + configPartName + "]:", StringComparison.Ordinal)))
                    {
                        throw new Exception("Patch filename is already used by another configuration.");
                    }

                    if (Directory.EnumerateFiles(dir, "*.cfg").Any(file =>
                        !string.Equals(file, path, StringComparison.OrdinalIgnoreCase) &&
                        File.ReadLines(file).Any(line => line.TrimStart().StartsWith("@PART[" + configPartName + "]:", StringComparison.Ordinal))))
                    {
                        throw new Exception("A patch for this part already exists under another name. Move or remove it before saving.");
                    }

                    SaveNewOrConfirm(path, SnapshotSerializer.BuildSavedPatch(preview, CaptureEdit()), () => { MarkConfigurationClean(); SetStatus("Saved: " + path, false); });
                }
            }
            catch (Exception e)
            {
                if (!save)
                {
                    preview = "";
                }

                SetStatus((save ? "Save failed: " : "Preview failed: ") + e.Message, true);
                Log.Warning("[FuelSwitchConfigurator] " + error + "\n" + e);
            }
        }
        // Imported list fields are indexed by original setup, not by display order/name.
        private double? ImportedListNumber(Setup setup, string field)
        {
            if (!HasListMassCost || setup.OriginalIndex < 0 || !imported.HasValue(field))
            {
                return null;
            }

            if (imported.GetValues(field).Length != 1)
            {
                throw new Exception("Repeated imported " + field + " cannot be converted safely.");
            }

            string[] values = Split(imported.GetValue(field), ';');
            if (values.Length != originalSetupCount && values.Length != 1)
            {
                throw new Exception("Imported " + field + " count does not match the original setups.");
            }

            string value = values[values.Length == 1 ? 0 : setup.OriginalIndex];
            return Parse(value);
        }

        private double ConversionBaseMass()
        {
            double value = imported == null ? originalPartMass : Number(imported, "basePartMass", originalPartMass);
            return double.IsNaN(value) || double.IsInfinity(value) ? throw new Exception("Original part mass is unavailable.") : value;
        }

        private void LoadMassCost()
        {
            foreach (var setup in setups)
            {
                try
                {
                    if (setup.OriginalSubtype != null)
                    {
                        if (setup.OriginalSubtype.HasValue("addedMass"))
                        {
                            setup.MassAdjustment = Fmt(Number(setup.OriginalSubtype, "addedMass", 0));
                        }

                        if (setup.OriginalSubtype.HasValue("addedCost"))
                        {
                            setup.CostAdjustment = Fmt(Number(setup.OriginalSubtype, "addedCost", 0));
                        }
                    }
                    else
                    {
                        double? m = ImportedListNumber(setup, "tankMass"), c = ImportedListNumber(setup, "tankCost");
                        if (m.HasValue)
                        {
                            setup.MassAdjustment = Fmt(m.Value - ConversionBaseMass());
                        }

                        if (c.HasValue)
                        {
                            if (double.IsNaN(originalPartCost))
                            {
                                throw new Exception("Original cost unavailable.");
                            }

                            setup.CostAdjustment = Fmt(c.Value - originalPartCost);
                        }
                    }
                }
                catch (Exception e) { RestrictReplacement("Mass/cost for " + setup.Name + ": " + e.Message); }
            }
        }
        private double ListAdjustment(Setup x, bool mass)
        {
            string v = mass ? x.MassAdjustment : x.CostAdjustment;
            double delta = string.IsNullOrWhiteSpace(v) ? 0 : Parse(v);
            // B9 tank types also contribute per-volume mass/cost.
            if (x.OriginalTank != null)
            {
                delta += Number(x.OriginalTank, mass ? "tankMass" : "tankCost", 0) * x.B9Volume;
            }

            double baseline = mass ? ConversionBaseMass() : originalPartCost;
            return double.IsNaN(baseline) || double.IsInfinity(baseline)
                ? throw new Exception("Original part mass/cost unavailable.")
                : baseline + delta;
        }
        private bool HasAdjustment(bool mass)
        {
            return setups.Any(x => !string.IsNullOrWhiteSpace(mass ? x.MassAdjustment : x.CostAdjustment) ||
                (x.OriginalTank != null && Number(x.OriginalTank, mass ? "tankMass" : "tankCost", 0) != 0));
        }
    }
}
