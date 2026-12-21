using System.Collections.Generic;

namespace PartSculptor
{
    internal sealed class WeldEffectPlan
    {
        internal WeldPartPlan Owner
        {
            get; set;
        }
        internal string OriginalName
        {
            get; set;
        }
        internal string OutputName
        {
            get; set;
        }
        internal ConfigNode OutputConfig
        {
            get; set;
        }
        internal bool Independent, Running, Legacy;
        internal string Stanza;
        internal readonly List<WeldPartPlan> Contributors = new List<WeldPartPlan>();
        internal bool Shared
        {
            get; set;
        }
        internal List<WeldModulePlan> Consumers { get; } = new List<WeldModulePlan>();
        internal List<WeldTransformPlan> Emitters { get; } = new List<WeldTransformPlan>();
    }
}
