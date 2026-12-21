using UnityEngine;

namespace PartSculptor
{
    internal sealed class WeldLegacyTransform
    {
        internal string Name;
        internal WeldTransformPlan Mapping;
        internal Transform Parent; // null: the source part wrapper
        internal Vector3 Position, Scale;
        internal Quaternion Rotation;
    }
}
