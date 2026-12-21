using System;
using System.Collections.Generic;
using System.Linq;

namespace PartSculptor
{
    // Module policy for exporting an individual part. Keep the original
    // matching and decisions independent of the configurable weld rules.
    internal static class PartExportPolicy
    {
        private static readonly HashSet<string> Passive = new HashSet<string>(StringComparer.Ordinal)
        {
            "ModuleTestSubject", "ModulePartInfo",
            "ModuleCommand", "ModuleReactionWheel", "ModuleSAS", "ModuleScienceContainer", "ModuleDataTransmitter"
        };
        // Never copy source cargo or inventory definitions verbatim.
        private static readonly HashSet<string> AlwaysOmit = new HashSet<string>(StringComparer.Ordinal)
        { "ModuleCargoPart", "ModuleInventoryPart" };
        // Omitted modules are also excluded from retained-modifier calculations.
        private static readonly HashSet<string> Baked = new HashSet<string>(new[]
        { "ModulePartSculptor", "TweakScale", "ModulePartVariants", "ExcludePartSculptor" }.Concat(AlwaysOmit), StringComparer.Ordinal);

        internal static bool IsPassive(string moduleName)
        {
            return Passive.Contains(moduleName);
        }

        internal static bool IsBaked(string moduleName)
        {
            return Baked.Contains(moduleName);
        }

        internal static bool ShouldOmit(string moduleName)
        {
            return AlwaysOmit.Contains(moduleName);
        }
    }
}
