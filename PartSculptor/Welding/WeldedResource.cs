using System.Collections.Generic;

namespace PartSculptor
{
    internal sealed class WeldedResource
    {
        internal double Amount, Capacity, Cost;
        internal bool Flow = true;
        internal ConfigNode Template;
        internal readonly List<Part> Contributors = new List<Part>();
    }
}
