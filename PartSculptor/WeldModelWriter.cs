// Prepare live morph and skinned mesh data for the welded model.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using UnityEngine;
using UnityEngine.Rendering;

using ClickThroughFix;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    public partial class ModulePartSculptor
    {
        internal FaceMorphSupport GetWeldMorph(Transform liveModel, bool syncColliders)
        {
            if (!initialized || model != liveModel || IgnoreKerbalOrFlag)
            {
                throw new InvalidOperationException("PartSculptor model is not ready for welding: " + part.name);
            }

            if (syncColliders && faceMorph != null)
            {
                faceMorph.SyncRingColliderStates();
            }

            return faceMorph;
        }
    }

    internal static partial class WeldedPartExporter
    {
        private static void PlanWeldSkinnedMeshes(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            Dictionary<WeldSource, Transform[]> owned = sources.ToDictionary(source => source, source => source.Model.GetComponentsInChildren<Transform>(false)
                .Where(t => t.GetComponentInParent<Part>() == source.Part).ToArray());
            HashSet<string> used = new HashSet<string>(owned.Values.SelectMany(ts => ts).Select(t => t.name)
                .Concat(sources.SelectMany(source => source.TransformNames.Values))
                .Concat(sources.SelectMany(source => source.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((source, index) => WeldWrapperName(source, index))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                if (source.OwnedAnimationGroups.Count == 0)
                {
                    continue;
                }

                foreach (SkinnedMeshRenderer skin in source.Model.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (!skin.enabled || skin.GetComponentInParent<Part>() != source.Part)
                    {
                        continue;
                    }

                    Mesh mesh = skin.sharedMesh;
                    Transform[] bones = skin.bones;
                    if (mesh == null || !mesh.isReadable || bones.Length == 0 || mesh.blendShapeCount != 0 ||
                        mesh.bindposes.Length != bones.Length || mesh.boneWeights.Length != mesh.vertexCount)
                    {
                        throw new InvalidOperationException("Cannot preserve skinned animation: invalid or unsupported skin data on " + source.Part.partInfo.title + "/" + skin.name);
                    }

                    foreach (Transform bone in bones)
                    {
                        if (bone == null || !owned[source].Contains(bone))
                        {
                            throw new InvalidOperationException("Cannot preserve skinned animation: missing, inactive or foreign bone on " + source.Part.partInfo.title);
                        }

                        if (owned[source].Count(t => t.name == bone.name) != 1)
                        {
                            throw new InvalidOperationException("Cannot preserve skinned animation: ambiguous bone name '" + bone.name + "' on " + source.Part.partInfo.title);
                        }

                        string mapped;
                        if (!source.TransformNames.TryGetValue(bone.name, out mapped))
                        {
                            string stem = "weld_bone_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(bone.name);
                            mapped = stem;
                            int suffix = 0;
                            while (!used.Add(mapped))
                            {
                                mapped = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                            }

                            source.TransformNames.Add(bone.name, mapped);
                        }
                        if (owned.Sum(pair => pair.Value.Count(t => WeldExportTransformName(pair.Key, t) == mapped)) != 1)
                        {
                            throw new InvalidOperationException("Cannot preserve skinned animation: nonunique exported bone '" + mapped + "'.");
                        }
                    }
                    source.PreservedWeldSkins.Add(skin);
                }
            }
        }
    }
}
