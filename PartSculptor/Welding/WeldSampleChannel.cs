using System;

namespace PartSculptor
{
    internal sealed class WeldSampleChannel
    {
        internal string Property;
        internal int BindingType;
        internal Func<float> Read;
        internal float Baseline;
        internal Func<float> ReadBlock;
        internal float[] BlockValues;
        internal float[] Values;
    }
}
