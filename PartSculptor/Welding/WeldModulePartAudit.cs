using System;
using System.Collections.Generic;

namespace PartSculptor
{
    internal sealed class WeldModulePartAudit
    {
        internal Part Part;
        internal string Label;
        internal bool Effective;
        internal readonly List<WeldModuleInstanceRow> Modules = new List<WeldModuleInstanceRow>();
        internal readonly Dictionary<string, string> Errors = new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
