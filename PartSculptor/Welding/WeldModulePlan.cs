using System.Collections.Generic;

namespace PartSculptor
{
    internal enum WeldModuleAction
    {
        Undetermined,
        Retain,
        Merge,
        Convert,
        Bake,
        Ignore,
        Remove,
        Blocked,
        PendingDecision,
        Exclude,
        VisualOnly
    }

    internal enum WeldModuleRule
    {
        Default, Compatibility, VisualOnly, RemoveFunctionality, Configuration, Group, Instance
    }

    internal sealed class WeldModulePlan
    {
        internal WeldPartPlan Owner
        {
            get; set;
        }
        internal string ModuleName
        {
            get; set;
        }
        // Index in the source configuration before filtering. Negative synthetic indices distinguish additional patched/live instances.
        internal int OriginalModuleIndex
        {
            get; set;
        }
        internal int SourceId => Owner.SourceId;
        internal int Occurrence
        {
            get; set;
        }
        internal bool ParticipatesInValidation => Owner.Included &&
            (Action == WeldModuleAction.Undetermined || ProducesModule || Action == WeldModuleAction.Merge);
        internal bool ProducesModule => Action == WeldModuleAction.Retain || Action == WeldModuleAction.Convert;
        internal ConfigNode PatchedConfig
        {
            get; set;
        }
        internal int? RuntimeModuleIndex
        {
            get; set;
        }
        internal bool UnmappedRuntime => RuntimeModule != null && OriginalModuleIndex < 0;
        internal bool MissingRuntime => OriginalModuleIndex >= 0 && RuntimeModule == null;
        internal PartModule RuntimeModule
        {
            get; set;
        }
        // Preserve the original node. Modify only a private copy in OutputConfig.
        internal ConfigNode OriginalConfig
        {
            get; set;
        }
        internal ConfigNode OutputConfig
        {
            get; set;
        }
        internal WeldModuleAction RecommendedAction
        {
            get; set;
        }
        internal WeldModuleAction Action
        {
            get; set;
        }
        internal string Reason
        {
            get; set;
        }
        internal WeldModuleRule Rule
        {
            get; set;
        }
        internal string InstanceKey => WeldInstanceIgnores.Key(ModuleName, Occurrence);
        internal List<WeldTransformPlan> Transforms { get; } = new List<WeldTransformPlan>();
        internal List<WeldAnimationPlan> Animations { get; } = new List<WeldAnimationPlan>();
        internal List<WeldEffectPlan> Effects { get; } = new List<WeldEffectPlan>();
        internal string HandlerName
        {
            get; set;
        }
        internal bool UserOverride
        {
            get; set;
        }
        internal WeldModulePlan MergeTarget
        {
            get; set;
        }
        internal List<WeldModulePlan> Dependencies { get; } = new List<WeldModulePlan>();
        internal List<WeldDiagnostic> Diagnostics { get; } = new List<WeldDiagnostic>();
    }
}
