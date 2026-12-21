using System.Collections.Generic;

using UnityEngine;

namespace PartSculptor
{
    // Unity's runtime API exposes clips and sampling, not the UnityEditor
    // curve-binding API. Sample only transforms on an isolated hierarchy;
    // never play an animation on a live craft or mutate its source objects.
    internal sealed class WeldSampleNode
    {
        internal Transform Source, Sample;
        internal string Path;
        internal bool ActiveSelf, Exported;
        internal Vector3 Position, Scale;
        internal Quaternion Rotation;
        internal float[,] Values;
        internal readonly List<WeldSampleChannel> Extra = new List<WeldSampleChannel>();
        internal Light SampleLight, SourceLight;
        internal MeshRenderer SampleRenderer, SourceRenderer;
        internal Material SampleMaterial;
        internal MaterialPropertyBlock SampleBlock;
    }
}
