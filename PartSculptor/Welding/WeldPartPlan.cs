using System.Collections.Generic;

namespace PartSculptor
{
    internal enum WeldPartAction
    {
        Undetermined,
        Include,
        VisualOnly,
        Exclude,
        Blocked,
        PendingDecision
    }

    internal sealed class WeldPartPlan
    {
        internal int SourceId
        {
            get; set;
        }
        internal Part Part
        {
            get; set;
        }
        internal bool Selected
        {
            get; set;
        }
        internal bool IsReferencePart
        {
            get; set;
        }
        internal WeldPartAction Action
        {
            get; set;
        }
        internal string Reason
        {
            get; set;
        }
        internal WeldSource Source
        {
            get; set;
        }
        internal List<WeldModulePlan> Modules { get; } = new List<WeldModulePlan>();
        internal List<WeldDiagnostic> Diagnostics { get; } = new List<WeldDiagnostic>();

        internal ConfigNode ConfigBasis;
        internal int NativeCrewCapacity, AppliedCrewCapacity, CrewContribution;
        internal int CrewCapacityAdjustment => AppliedCrewCapacity - NativeCrewCapacity;
        internal readonly List<ConfigNode> RemovedInternals = new List<ConfigNode>();

        internal bool Included => Action == WeldPartAction.Include || Action == WeldPartAction.VisualOnly;
        internal bool IncludeFunctionality => Action == WeldPartAction.Include;
    }
}
