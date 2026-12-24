namespace PartSculptor
{
    internal sealed class WeldSampleCurve
    {
        internal WeldTransformPlan Target;
        internal string Path, Property;
        internal int BindingType;
        internal float[] Times, Values;
        // Optional exact key metadata from authored MU clips. Sampled curves
        // retain the existing linear-tangent writer behavior.
        internal float[] InTangents, OutTangents;
        internal int[] TangentModes;
        internal int PreWrap, PostWrap;
    }
}
