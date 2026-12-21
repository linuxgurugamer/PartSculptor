using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using UnityEngine;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private static bool WeldAnimationOwns(Part owner, Transform t)
        {
            for (; t != null; t = t.parent)
            {
                var p = t.GetComponent<Part>();
                if (p != null)
                {
                    return p == owner;
                }
            }
            return false;
        }
        private static WeldTransformPlan WeldCurveTarget(WeldSource source, Transform target)
        {
            WeldTransformPlan mapped;
            return !source.TransformMap.TryGetValue(target, out mapped) || !mapped.Include
                ? throw new InvalidOperationException("Missing or inactive animation target: " + target.name)
                : mapped;
        }

        private static string WeldAnimationPath(WeldSource source, Transform target, int sourceIndex)
        {
            List<string> segments = new List<string>();
            for (var t = target; t != null; t = t.parent)
            {
                string name = WeldedPartExporter.WeldExportTransformName(source, t);
                if (name.Contains("/"))
                {
                    throw new InvalidOperationException("Invalid welded animation path: " + name);
                }

                if (t != source.Model)
                {
                    int matches = 0;
                    foreach (Transform sibling in t.parent)
                    {
                        if (sibling.gameObject.activeInHierarchy && WeldAnimationOwns(source.Part, sibling) &&
                            WeldedPartExporter.WeldExportTransformName(source, sibling) == name)
                        {
                            ++matches;
                        }
                    }

                    if (matches > 1)
                    {
                        // Unity paths cannot select a sibling by ordinal. Keep the shared
                        // nozzle name and introduce an identity parent in the MU only.
                        string wrapper;
                        if (!source.AnimationParents.TryGetValue(t, out wrapper))
                        {
                            int ordinal = source.AnimationParents.Count;
                            do
                            {
                                wrapper = "weld_anim_node_" + (++ordinal).ToString(CultureInfo.InvariantCulture);
                            }
                            while (source.AnimationParents.ContainsValue(wrapper) ||
                                source.LegacyTransforms.Any(x => x.Name == wrapper) ||
                                source.Model.GetComponentsInChildren<Transform>(false).Any(x =>
                                    WeldedPartExporter.WeldExportTransformName(source, x) == wrapper));
                            source.AnimationParents.Add(t, wrapper);
                        }
                        segments.Add(name);
                        segments.Add(wrapper);
                        continue;
                    }
                    if (matches == 0)
                    {
                        throw new InvalidOperationException("Missing welded animation target: " + name);
                    }
                }
                segments.Add(name);
                if (t == source.Model)
                {
                    segments.Add(WeldedPartExporter.WeldWrapperName(source, sourceIndex));
                    segments.Reverse();
                    return string.Join("/", segments.ToArray());
                }
            }
            throw new InvalidOperationException("Animation target is outside the welded model: " + target.name);
        }
        private static void BuildWeldSampleHierarchy(WeldSource source, Transform live, Transform sample,
            List<WeldSampleNode> nodes)
        {
            sample.localPosition = live.localPosition;
            sample.localRotation = live.localRotation;
            sample.localScale = live.localScale;
            WeldSampleNode node = new WeldSampleNode
            {
                Source = live,
                Sample = sample,
                ActiveSelf = live.gameObject.activeSelf,
                Exported = live.gameObject.activeInHierarchy,
                Position = live.localPosition,
                Rotation = live.localRotation,
                Scale = live.localScale
            };
            nodes.Add(node);
            foreach (Transform child in live)
            {
                if (!WeldAnimationOwns(source.Part, child))
                {
                    continue;
                }

                GameObject clone = new GameObject(child.name)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                clone.transform.SetParent(sample, false);
                clone.SetActive(child.gameObject.activeSelf);
                BuildWeldSampleHierarchy(source, child, clone.transform, nodes);
            }
        }
        private static void AddWeldSampleChannel(WeldSampleNode node, string property, int type, Func<float> read)
        {
            node.Extra.Add(new WeldSampleChannel { Property = property, BindingType = type, Read = read, Baseline = read() });
        }
        private static void CopyWeldSampleLight(Light source, Light target)
        {
            target.type = source.type;
            target.intensity = source.intensity;
            target.range = source.range;
            target.color = source.color;
            target.spotAngle = source.spotAngle;
            target.enabled = false;
        }
        private static void PrepareWeldLightSamples(List<WeldSampleNode> nodes)
        {
            foreach (var node in nodes.Where(n => n.Exported))
            {
                node.SourceLight = node.Source.GetComponent<Light>();
                if (node.SourceLight != null)
                {
                    node.SampleLight = node.Sample.gameObject.AddComponent<Light>();
                    CopyWeldSampleLight(node.SourceLight, node.SampleLight);
                    var l = node.SampleLight;
                    AddWeldSampleChannel(node, "m_Intensity", 2, () => l.intensity);
                    AddWeldSampleChannel(node, "m_Range", 2, () => l.range);
                    AddWeldSampleChannel(node, "m_SpotAngle", 2, () => l.spotAngle);
                    foreach (string component in new[] { "r", "g", "b", "a" })
                    {
                        string c = component;
                        AddWeldSampleChannel(node, "m_Color." + c, 2, () => c == "r" ? l.color.r : c == "g" ? l.color.g : c == "b" ? l.color.b : l.color.a);
                    }
                }
                // Only single-material mesh renderers can be sampled unambiguously.
                node.SourceRenderer = node.Source.GetComponent<MeshRenderer>();
                if (node.SourceRenderer == null || !node.SourceRenderer.enabled || node.SourceRenderer.sharedMaterials.Length != 1 || node.SourceRenderer.sharedMaterial == null)
                {
                    continue;
                }

                var originalFilter = node.Source.GetComponent<MeshFilter>();
                if (originalFilter == null || originalFilter.sharedMesh == null)
                {
                    continue;
                }

                node.Sample.gameObject.AddComponent<MeshFilter>().sharedMesh = originalFilter.sharedMesh;
                node.SampleRenderer = node.Sample.gameObject.AddComponent<MeshRenderer>();
                node.SampleRenderer.enabled = false;
                node.SampleMaterial = new Material(node.SourceRenderer.sharedMaterial);
                node.SampleRenderer.sharedMaterial = node.SampleMaterial;
                node.SampleBlock = new MaterialPropertyBlock();
                foreach (string property in new[] { "_EmissiveColor", "_EmissionColor", "_Color", "_TintColor" })
                {
                    string prop = property;
                    if (!node.SampleMaterial.HasProperty(prop))
                    {
                        continue;
                    }

                    foreach (string component in new[] { "r", "g", "b", "a" })
                    {
                        string c = component;
                        AddWeldSampleChannel(node, "material." + prop + "." + c, 1, () =>
                        {
                            var v = node.SampleRenderer.sharedMaterial.GetColor(prop);
                            return c == "r" ? v.r : c == "g" ? v.g : c == "b" ? v.b : v.a;
                        });
                        node.Extra[node.Extra.Count - 1].ReadBlock = () =>
                        {
                            var v = node.SampleBlock.GetVector(prop);
                            return c == "r" ? v.x : c == "g" ? v.y : c == "b" ? v.z : v.w;
                        };
                    }
                }
            }
        }
        private static void ResetWeldSamplePose(List<WeldSampleNode> nodes)
        {
            foreach (var node in nodes)
            {
                node.Sample.localPosition = node.Position;
                node.Sample.localRotation = node.Rotation;
                node.Sample.localScale = node.Scale;
                node.Sample.gameObject.SetActive(node.ActiveSelf);
                if (node.SampleLight != null)
                {
                    CopyWeldSampleLight(node.SourceLight, node.SampleLight);
                }

                if (node.SampleRenderer != null)
                {
                    node.SampleRenderer.SetPropertyBlock(null, 0);
                    node.SampleRenderer.SetPropertyBlock(null);
                    node.SampleRenderer.sharedMaterial.CopyPropertiesFromMaterial(node.SourceRenderer.sharedMaterial);
                }
            }
        }
        private static float[] WeldPose(Transform t, Quaternion previous)
        {
            Vector3 p = t.localPosition, s = t.localScale;
            var q = t.localRotation;
            // q and -q are the same rotation; keep continuous quaternion keys.
            if (Quaternion.Dot(previous, q) < 0)
            {
                q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            }

            return new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, s.x, s.y, s.z };
        }
        private static readonly string[] WeldCurveProperties = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
        private static List<WeldSampleCurve> SampleWeldAnimation(WeldAnimationBinding binding, int sourceIndex, float duration, bool sampleLight, bool sampleDrill, bool rcs)
        {
            List<WeldSampleCurve> curves = new List<WeldSampleCurve>();
            List<WeldSampleNode> nodes = new List<WeldSampleNode>();
            GameObject root = new GameObject(binding.Animation.transform.name)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            try
            {
                BuildWeldSampleHierarchy(binding.Source, binding.Animation.transform, root.transform, nodes);
                if (sampleLight)
                {
                    PrepareWeldLightSamples(nodes);
                }
                // Bone transforms are sampled by the same isolated hierarchy as rigid transforms.
                // Never sample a clip for a skin that will be baked into a rigid mesh.
                if (binding.Animation.GetComponentsInChildren<SkinnedMeshRenderer>(false).Any(r => r.enabled &&
                    WeldAnimationOwns(binding.Source.Part, r.transform) &&
                    (r.transform == binding.Source.Model || r.transform.IsChildOf(binding.Source.Model)) &&
                    !binding.Source.PreservedWeldSkins.Contains(r)))
                {
                    throw new InvalidOperationException("Cannot export animation '" + binding.Clip.name + "': skin was not planned for native export.");
                }

                double requested = Math.Ceiling(duration * Math.Max(60.0, binding.Clip.frameRate));
                if (double.IsNaN(requested) || double.IsInfinity(requested) || requested > 3600 || requested * (nodes.Count + nodes.Sum(n => n.Extra.Count)) > 2000000)
                {
                    throw new InvalidOperationException("Weld animation is too large to sample safely: " + binding.Clip.name);
                }

                int steps = Math.Max(1, (int)requested);
                float[] times = new float[steps + 1];
                foreach (var node in nodes)
                {
                    if (node.Exported)
                    {
                        node.Values = new float[steps + 1, 10];
                        foreach (var channel in node.Extra)
                        {
                            channel.Values = new float[steps + 1];
                            if (channel.ReadBlock != null)
                            {
                                channel.BlockValues = new float[steps + 1];
                            }
                        }
                    }
                }

                for (int frame = 0; frame <= steps; ++frame)
                {
                    float fraction = (float)frame / steps;
                    times[frame] = duration * fraction;
                    ResetWeldSamplePose(nodes);
                    binding.Clip.SampleAnimation(root, binding.Clip.length * fraction);
                    foreach (var node in nodes)
                    {
                        if (node.Sample.gameObject.activeSelf != node.ActiveSelf)
                        {
                            throw new InvalidOperationException("Animation '" + binding.Clip.name + "' changes object activation; inactive geometry is not exported.");
                        }

                        if (!node.Exported)
                        {
                            continue;
                        }

                        var previous = frame == 0 ? node.Rotation : new Quaternion(node.Values[frame - 1, 3], node.Values[frame - 1, 4],
                            node.Values[frame - 1, 5], node.Values[frame - 1, 6]);
                        float[] pose = WeldPose(node.Sample, previous);
                        for (int axis = 0; axis < pose.Length; ++axis)
                        {
                            node.Values[frame, axis] = pose[axis];
                        }

                        if (node.SampleBlock != null)
                        {
                            node.SampleRenderer.GetPropertyBlock(node.SampleBlock, 0);
                            if (node.SampleBlock.isEmpty)
                            {
                                node.SampleRenderer.GetPropertyBlock(node.SampleBlock);
                            }
                        }
                        foreach (var channel in node.Extra)
                        {
                            channel.Values[frame] = channel.Read();
                            if (channel.ReadBlock != null)
                            {
                                channel.BlockValues[frame] = channel.ReadBlock();
                            }
                        }
                    }
                }
                foreach (var node in nodes.Where(n => n.Exported))
                {
                    // Compare against the current static transform. Unanimated
                    // components stay exactly as in the live sculpted model.
                    float[] baseline = WeldPose(node.Source, node.Rotation);
                    bool[] changed = new bool[10];
                    for (int axis = 0; axis < 10; ++axis)
                    {
                        for (int frame = 0; frame <= steps; ++frame)
                        {
                            if (Mathf.Abs(node.Values[frame, axis] - baseline[axis]) > 0.000001f)
                            {
                                changed[axis] = true;
                                break;
                            }
                        }
                    }

                    if (changed.Skip(3).Take(4).Any(v => v))
                    {
                        for (int axis = 3; axis <= 6; ++axis)
                        {
                            changed[axis] = true;
                        }
                    }

                    foreach (var channel in node.Extra)
                    {
                        // Legacy clips may animate a renderer override without changing
                        // sharedMaterial. Unity 2019 also returns zero for absent keys,
                        // so only use an override when it actually varies over time.
                        float[] block = channel.BlockValues;
                        if (block != null && block.Any(v => Mathf.Abs(v - block[0]) > 0.000001f))
                        {
                            channel.Values = block;
                        }

                        if (channel.Values.Any(v => Mathf.Abs(v - channel.Baseline) > 0.000001f))
                        {
                            curves.Add(new WeldSampleCurve
                            {
                                Target = WeldCurveTarget(binding.Source, node.Source),
                                Path = WeldAnimationPath(binding.Source, node.Source, sourceIndex),
                                Property = channel.Property,
                                BindingType = channel.BindingType,
                                Times = times,
                                Values = channel.Values
                            });
                        }
                    }
                    if (!changed.Any(v => v))
                    {
                        continue;
                    }

                    node.Path = WeldAnimationPath(binding.Source, node.Source, sourceIndex);
                    binding.Source.AnimatedWeldTransforms.Add(node.Source);
                    if (sampleDrill && node.Source != binding.Source.Model)
                    {
                        binding.Source.DrillAnimatedWeldTransforms.Add(node.Source);
                    }

                    for (int axis = 0; axis < 10; ++axis)
                    {
                        if (!changed[axis])
                        {
                            continue;
                        }

                        float[] values = new float[steps + 1];
                        for (int frame = 0; frame <= steps; ++frame)
                        {
                            values[frame] = node.Values[frame, axis];
                        }

                        curves.Add(new WeldSampleCurve { Target = WeldCurveTarget(binding.Source, node.Source), Path = node.Path, Property = WeldCurveProperties[axis], Times = times, Values = values });
                    }
                }
                return curves.Count == 0 && !rcs
                    ? throw new InvalidOperationException("Animation '" + binding.Clip.name + "' has no exportable active " + (sampleLight ? "light, emissive or transform" : "transform") + " curves. Unsupported animation bindings cannot be welded.")
                    : curves;
            }
            finally
            {
                foreach (var node in nodes)
                {
                    var current = node.SampleRenderer?.sharedMaterial;
                    if (current != null && current != node.SampleMaterial && current != node.SourceRenderer.sharedMaterial)
                    {
                        UnityEngine.Object.DestroyImmediate(current);
                    }

                    if (node.SampleMaterial != null)
                    {
                        UnityEngine.Object.DestroyImmediate(node.SampleMaterial);
                    }
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        internal static List<WeldSampleCurve> SampleWeldGroup(List<WeldSource> sources,
            WeldAnimationGroup group)
        {
            List<WeldSampleCurve> curves = new List<WeldSampleCurve>();
            HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in group.Bindings)
            {
                foreach (var curve in SampleWeldAnimation(binding, sources.IndexOf(binding.Source), group.Duration,
                    WeldedPartExporter.IsWeldLightModule(group.Module) || WeldedPartExporter.IsAnimatedWeldRcs(group.Module),
                    WeldedPartExporter.IsWeldAnimationGroup(group.Module) && WeldedPartExporter.HasWeldDrillImpact(group.Source),
                    WeldedPartExporter.IsAnimatedWeldRcs(group.Module)))
                {
                    if (!paths.Add(curve.Path + "\n" + curve.Property))
                    {
                        throw new InvalidOperationException("Overlapping animation bindings for '" + group.Name + "': " + curve.Path);
                    }

                    curves.Add(curve);
                }
            }

            return curves;
        }
        private void WriteWeldAnimations(BinaryWriter w, List<WeldSource> sources,
            Dictionary<WeldAnimationGroup, List<WeldSampleCurve>> animationCurves)
        {
            var groups = sources.SelectMany(s => s.OwnedAnimationGroups).ToArray();
            if (groups.Length == 0)
            {
                return;
            }
            // Native MU animation record (2): clips, then default clip and
            // autoplay byte. All paths are relative to this one welded MU root.
            w.Write(AnimationRecord);
            w.Write(groups.Length);
            foreach (var group in groups)
            {
                var curves = animationCurves[group];
                w.Write(group.Name);
                // Clip bounds are not used for rigid transform curves; retain
                // a finite placeholder (there is no exported skin animation).
                V(w, Vector3.zero);
                V(w, Vector3.zero);
                w.Write((int)group.Wrap);
                w.Write(curves.Count);
                foreach (var curve in curves)
                {
                    w.Write(curve.Path);
                    w.Write(curve.Property);
                    w.Write(curve.BindingType); // MU transform (0), material (1), light (2) binding
                    w.Write((int)WrapMode.ClampForever);
                    w.Write((int)WrapMode.ClampForever);
                    w.Write(curve.Times.Length);
                    for (int i = 0; i < curve.Times.Length; ++i)
                    {
                        float incoming = i > 0 ? (curve.Values[i] - curve.Values[i - 1]) / (curve.Times[i] - curve.Times[i - 1]) : 0;
                        float outgoing = i + 1 < curve.Times.Length ? (curve.Values[i + 1] - curve.Values[i]) / (curve.Times[i + 1] - curve.Times[i]) : 0;
                        F(w, curve.Times[i]);
                        F(w, curve.Values[i]);
                        F(w, incoming);
                        F(w, outgoing);
                        w.Write(0);
                    }
                }
                if (WeldedPartExportWindow.session.LogAnimations)
                {
                    WeldVariantLog.Info("[weld-animation] clip=" + group.Name + "; original=" + group.OriginalName +
                    "; sources=" + group.Bindings.Count + "; curves=" + curves.Count + "; duration=" + group.Duration);
                }
            }
            w.Write(groups[0].Name);
            w.Write((byte)0); // stock modules control playback
        }
    }
}
