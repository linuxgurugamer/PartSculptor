using System.Collections.Generic;

using UnityEngine;

namespace PartSculptor
{
    internal sealed class WeldCurvePlan
    {
        internal WeldTransformPlan Target;
        internal string Path, Property;
        internal int BindingType, KeyCount;
    }

    internal sealed class WeldAnimationPlan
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
        internal AnimationClip SourceClip
        {
            get; set;
        }
        internal string ConfigField;
        internal string ResolvedName;
        internal string OmissionReason;
        internal bool NonAnimationFallback;
        internal float Duration;
        internal WrapMode Wrap;
        internal readonly List<AnimationClip> SourceClips = new List<AnimationClip>();
        internal readonly List<WeldCurvePlan> Curves = new List<WeldCurvePlan>();
        internal bool Include
        {
            get; set;
        }
        internal bool Frozen
        {
            get; set;
        }
        internal List<WeldModulePlan> Consumers { get; } = new List<WeldModulePlan>();
        internal List<WeldTransformPlan> Targets { get; } = new List<WeldTransformPlan>();
    }
}
