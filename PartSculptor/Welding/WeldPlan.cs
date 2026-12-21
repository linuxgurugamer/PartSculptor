using System.Collections.Generic;
using System.Linq;

using UnityEngine;

namespace PartSculptor
{
    internal enum WeldPlanState
    {
        Empty,
        Building,
        PendingDecision,
        Invalid,
        Ready,
        Stale,
        Failed
    }

    internal sealed class WeldPlan
    {
        // Identification
        internal WeldConfigCache Configs;
        internal int SessionRevision;
        internal WeldPlanState State;
        internal string PartName;
        internal string PartTitle;
        internal string Description;
        internal WeldPartPlan ReferencePart;
        internal WeldSelection Selection = new WeldSelection();
        internal readonly HashSet<Part> IncludedParts = new HashSet<Part>();
        internal readonly List<Collider> Hatches = new List<Collider>();
        internal Collider ReferenceHatch;
        internal string LargestInventory, CombinedInventory;
        internal bool HasInventory, HasWheels, HasAnimatedSolar;
        internal double ResourceCapacityLiters;
        internal ConfigNode FinalConfig;
        internal bool ReportSources, ReportWarnings, ReportComments;
        internal string FuelBasis, FuelSwitchConfig, ExportDirectory;
        internal bool RemoveFunctionality, SaveAsSubassembly, StripCrew, LogRcs;
        internal bool UseOriginalConfig, KeepIVAAndCrew, OmitInterior, FreezeSolarPanels, SumInventories;
        internal bool? IncludeSeparators, IncludeCompoundParts;
        internal readonly HashSet<string> IgnoredModules = new HashSet<string>(System.StringComparer.Ordinal);
        internal string FuelTankConfigText;
        // Preserve resource templates, flow states and conditional EFFECTS stanzas.
        internal readonly List<ConfigNode> ResourceNodes = new List<ConfigNode>();
        internal double SourceResourceCost;
        internal readonly ConfigNode EffectStanzas = new ConfigNode("PART");
        internal readonly Dictionary<WeldAnimationGroup, List<WeldSampleCurve>>
            AnimationCurves = new Dictionary<WeldAnimationGroup, List<WeldSampleCurve>>();
        internal bool CanConfigureFuel => State != WeldPlanState.Stale && !string.IsNullOrEmpty(FuelBasis);
        internal bool CanPreview => !string.IsNullOrEmpty(GeneratedConfigText) && State != WeldPlanState.Stale;


        // Source parts
        internal readonly List<WeldPartPlan> Parts = new List<WeldPartPlan>();
        internal readonly Dictionary<Part, WeldPartPlan> PartLookup = new Dictionary<Part, WeldPartPlan>();

        // Anchor-first order used by the existing model and config writers.
        internal readonly List<WeldSource> Sources = new List<WeldSource>();
        internal WeldModuleAudit Audit = new WeldModuleAudit();

        // Modules
        internal readonly List<WeldModulePlan> Modules = new List<WeldModulePlan>();

        // Resources
        internal readonly List<WeldResourcePlan> Resources = new List<WeldResourcePlan>();

        internal readonly List<WeldFuelSetup> FuelSetups = new List<WeldFuelSetup>();
        internal readonly Dictionary<string, WeldResourcePlan> SourceResources =
            new Dictionary<string, WeldResourcePlan>(System.StringComparer.Ordinal);

        internal readonly List<WeldPartPlan> FuelContributors = new List<WeldPartPlan>();

        internal ConfigNode InventoryConfig;
        internal WeldModulePlan RetainedInventory;
        internal readonly List<WeldModulePlan> MergedInventories = new List<WeldModulePlan>();
        internal readonly List<WeldModulePlan> RemovedInventories = new List<WeldModulePlan>();

        internal ConfigNode RetainedIVA;
        internal WeldPartPlan IVAOwner;
        internal Collider SelectedHatch;
        internal readonly List<Transform> Ladders = new List<Transform>();
        internal readonly List<WeldTransformPlan> SeatPivots = new List<WeldTransformPlan>();

        // Geometry
        internal readonly List<WeldTransformPlan> Transforms = new List<WeldTransformPlan>();
        internal readonly List<WeldAttachmentPlan> Attachments = new List<WeldAttachmentPlan>();

        // Animations and effects
        internal readonly List<WeldAnimationPlan> Animations = new List<WeldAnimationPlan>();
        internal readonly List<WeldEffectPlan> Effects = new List<WeldEffectPlan>();

        internal readonly List<WeldEffectPlan> UnusedEffects = new List<WeldEffectPlan>();

        // Diagnostics
        internal readonly List<WeldDiagnostic> Diagnostics = new List<WeldDiagnostic>();

        // Calculated values, filled by the corresponding processing stages
        internal int AttachmentCount;
        internal double ResourceMass, ResourceCost;
        internal double DryMass;
        internal double WetMass;
        internal double DryCost;
        internal double TotalCost;
        internal double InventoryVolume;
        internal int CrewCapacity;
        internal int InventorySlots;

        // Output
        internal ConfigNode GeneratedConfig;
        internal string GeneratedConfigText;
        internal string FinalConfigText;

        internal bool HasErrors => Diagnostics.Any(d => d.Severity == WeldSeverity.Error);
        internal int WarningCount => Diagnostics.Count(d => d.Severity == WeldSeverity.Warning);
        internal int ErrorCount => Diagnostics.Count(d => d.Severity == WeldSeverity.Error);
        internal bool CanExport => State == WeldPlanState.Ready && !HasErrors &&
            !string.IsNullOrEmpty(FinalConfigText);

        // The review tab groups multiple module details under a single visible issue.
        internal int ReviewErrorCount => Diagnostics.Count(d => !d.ModuleDetail && d.Severity == WeldSeverity.Error);

        internal void UpdateState(int currentRevision, bool hasFinalPart)
        {
            if (State == WeldPlanState.Stale || SessionRevision != currentRevision)
            {
                State = WeldPlanState.Stale;
                return;
            }
            if (State == WeldPlanState.Failed)
            {
                return;
            }

            if (Parts.Any(p => p.Action == WeldPartAction.PendingDecision) ||
                Modules.Any(m => m.Action == WeldModuleAction.PendingDecision))
            {
                State = WeldPlanState.PendingDecision;
            }
            else
            {
                State = HasErrors || ReferencePart == null || !ReferencePart.Included ||
                Parts.Count(p => p.Included) < WeldSettings.MinimumParts || Parts.Any(p => p.Action == WeldPartAction.Blocked) ||
                Modules.Any(m => m.Action == WeldModuleAction.Blocked)
                    ? WeldPlanState.Invalid
                    : hasFinalPart && GeneratedConfig != null && !string.IsNullOrEmpty(FinalConfigText)
                    ? WeldPlanState.Ready : WeldPlanState.Building;
            }
        }

        internal readonly List<WeldDiagnostic> BuildDiagnostics = new List<WeldDiagnostic>();

        internal void ClearDiagnostics()
        {
            foreach (var diagnostic in Diagnostics)
            {
                foreach (var part in diagnostic.AffectedParts)
                {
                    part.Diagnostics.Clear();
                }

                foreach (var module in diagnostic.AffectedModules)
                {
                    module.Diagnostics.Clear();
                }
            }
            Diagnostics.Clear();
        }

        internal bool TryModuleError(Part part, string name, out string message)
        {
            var match = Diagnostics.FirstOrDefault(d => d.ModuleDetail && d.ModuleName == name &&
                (part == null ? d.Code == "module:group" : d.Part?.Part == part));
            message = match?.Message;
            return match != null;
        }

        internal void AddDiagnostic(WeldDiagnostic diagnostic)
        {
            if (diagnostic == null)
            {
                throw new System.ArgumentNullException(nameof(diagnostic));
            }

            if (diagnostic.Part == null)
            {
                diagnostic.Part = diagnostic.Module?.Owner;
            }

            if (diagnostic.Part != null && !diagnostic.AffectedParts.Contains(diagnostic.Part))
            {
                diagnostic.AffectedParts.Add(diagnostic.Part);
            }

            if (diagnostic.Module != null && !diagnostic.AffectedModules.Contains(diagnostic.Module))
            {
                diagnostic.AffectedModules.Add(diagnostic.Module);
            }

            Diagnostics.Add(diagnostic);
            foreach (var part in diagnostic.AffectedParts)
            {
                part.Diagnostics.Add(diagnostic);
            }

            foreach (var module in diagnostic.AffectedModules)
            {
                module.Diagnostics.Add(diagnostic);
            }
        }
    }
}
