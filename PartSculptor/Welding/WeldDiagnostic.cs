using System.Collections.Generic;

namespace PartSculptor
{
    internal enum WeldSeverity
    {
        Information,
        Advisory,
        Warning,
        Error
    }

    internal sealed class WeldDiagnostic
    {
        // Grouped rows share a toggle and count once, even on several source parts.
        internal readonly List<WeldPartPlan> AffectedParts = new List<WeldPartPlan>();
        internal readonly List<WeldModulePlan> AffectedModules = new List<WeldModulePlan>();
        internal bool ModuleDetail
        {
            get; set;
        }
        internal string ModuleName
        {
            get; set;
        }
        internal WeldSeverity Severity
        {
            get; set;
        }
        internal string Code
        {
            get; set;
        }
        internal string Message
        {
            get; set;
        }
        internal WeldPartPlan Part
        {
            get; set;
        }
        internal WeldModulePlan Module
        {
            get; set;
        }
        internal bool CanDeselectPart
        {
            get; set;
        }
        internal bool CanIgnoreModule
        {
            get; set;
        }
        internal bool Advanced
        {
            get; set;
        }
        internal string SuggestedAction
        {
            get; set;
        }
    }
}
