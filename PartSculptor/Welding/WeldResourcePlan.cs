using System.Collections.Generic;

namespace PartSculptor
{
    internal sealed class WeldFuelSetup
    {
        internal string Name;
        internal double UsedLiters, AvailableLiters;
        internal readonly List<WeldResourcePlan> Resources = new List<WeldResourcePlan>();
    }

    internal sealed class WeldResourcePlan
    {
        internal string ResourceName
        {
            get; set;
        }
        internal double Amount
        {
            get; set;
        }
        internal double MaxAmount
        {
            get; set;
        }
        internal bool ManagedByFuelSwitcher
        {
            get; set;
        }
        internal List<WeldPartPlan> Contributors { get; } = new List<WeldPartPlan>();
    }
}
