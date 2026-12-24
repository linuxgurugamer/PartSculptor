using System.Collections.Generic;
using UnityEngine;

namespace PartSculptor
{
    internal sealed class WeldAnimationBinding
    {
        internal WeldSource Source;
        internal Animation Animation;
        internal AnimationClip Clip;
        internal List<WeldLightAnimationReader.Binding> AuthoredLightCurves;
    }
}
