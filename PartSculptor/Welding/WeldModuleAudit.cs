using System.Collections.Generic;

namespace PartSculptor
{
    internal sealed class WeldModuleAudit
    {
        internal readonly List<WeldModulePartAudit> Parts = new List<WeldModulePartAudit>();
        internal readonly List<WeldModuleAuditRow> Rows = new List<WeldModuleAuditRow>();
        internal readonly List<string> Notes = new List<string>();
        internal bool HasFinal;
    }
}
