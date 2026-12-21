using System.Collections.Generic;

using UnityEngine;

namespace PartSculptor
{
    internal sealed class WeldTransformPlan
    {
        internal WeldPartPlan Owner;
        // Generated source wrappers, animation parents and aliases have no live node.
        internal Transform Source;
        internal string OriginalName;
        internal string OutputName;
        internal string OriginalPath;
        internal WeldTransformPlan Parent;
        // Sampling can insert identity parents. Descendants must follow the final hierarchy.
        internal string OutputPath => !Include ? null : Parent == null ? OutputName : Parent.OutputPath + "/" + OutputName;
        internal string TransformGroup;
        // Local pose relative to Parent, including the anchor-relative source wrapper.
        internal Vector3 Position;
        internal Vector3 Scale;
        internal Quaternion Rotation;
        internal bool Include;
        internal readonly List<WeldModulePlan> Consumers = new List<WeldModulePlan>();
    }
}
