using System;

namespace PartSculptor
{
    [Flags]
    internal enum WeldFeatures
    {
        None = 0, ConfigModules = 1, RuntimeModules = 2, IVA = 4, Crew = 8, GlowStrip = 16
    }
}
