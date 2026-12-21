using System.Collections.Generic;

using UnityEngine;

namespace PartSculptor
{
    // ModuleAnimateGeneric controls one Animation component. Put all the
    // retained clips on the welded MU root, but retain an independent
    // controller and clip for each source module, even for identical bays.
    internal sealed class WeldAnimationGroup
    {
        internal WeldSource Source;
        internal ConfigNode Module;
        internal string Name, OriginalName;
        internal string ConfigField = "animationName";
        internal float Duration;
        internal WrapMode Wrap;
        internal readonly List<WeldAnimationBinding> Bindings = new List<WeldAnimationBinding>();
    }
}
