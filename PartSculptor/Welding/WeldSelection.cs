using System.Collections.Generic;

namespace PartSculptor
{
    // The editor may supply its cached eligibility set for drawing. Building,
    // preview and export always evaluate current restrictions independently.
    internal sealed class WeldSelection
    {
        internal HashSet<Part> Connected;
        internal readonly Dictionary<Part, string> Excluded = new Dictionary<Part, string>();
        internal readonly HashSet<Part> Compounds = new HashSet<Part>();
        internal readonly HashSet<Part> Separators = new HashSet<Part>();
        internal bool NeedCompound, NeedSeparator;

        internal string PendingReason(Part part)
        {
            if (NeedCompound && Compounds.Contains(part)) return "Choose how to handle compound parts.";
            if (NeedSeparator && Separators.Contains(part)) return "Choose how to handle engine plates, decouplers and separators.";
            return null;
        }
    }
}
