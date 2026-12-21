using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private void WriteObject(BinaryWriter w, Transform t)
        {
            // The live hierarchy is the sole authority. Never serialize an inactive
            // object, even if a variant definition would enable it on the prefab.
            if (!t.gameObject.activeInHierarchy || t.GetComponentInParent<Part>() != part)
            {
                throw new InvalidOperationException("Inactive or foreign export object: " + t.name);
            }
            // KSP applies editor selection layers at runtime. Keep interaction tags
            // but do not bake temporary editor layers into the new asset.
            var mapped = currentWeldSource?.TransformMap[t];
            string exportName = mapped == null ? t.name : mapped.OutputName;
            string evaTag;
            bool eva = weldEvaTags.TryGetValue(t, out evaTag);
            // A static weld has no EVA functionality. Do not leave a dangling
            // Airlock/Ladder tag on a transform whose trigger was omitted.
            string exportTag = eva ? evaTag : (bakeSkinnedMeshes && EvaTag(t.tag) != null ? "Untagged" : t.tag);
            int exportLayer = eva ? EvaTriggerLayer : 0;
            if (mapped == null)
            {
                TransformRecord(w, exportName, t.localPosition, t.localRotation, t.localScale, exportTag, exportLayer);
            }
            else
            {
                TransformRecord(w, exportName, mapped.Position, mapped.Rotation, mapped.Scale, exportTag, exportLayer);
            }

            if (!bakeSkinnedMeshes && t.GetComponent<SkinnedMeshRenderer>() != null)
            {
                throw new InvalidOperationException("Skinned meshes are not supported: " + t.name);
            }

            if (!freezeEffects && (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null || t.GetComponent<Light>() != null || t.GetComponent<ParticleSystem>() != null))
            {
                throw new InvalidOperationException("Animated/effect model: " + t.name + ". Use Static snapshot to freeze visible geometry.");
            }

            if (bakeSkinnedMeshes && weldLightSource)
            {
                var light = t.GetComponent<Light>();
                if (light != null)
                {
                    WriteWeldLight(w, light);
                }
            }
            var renderer = t.GetComponent<MeshRenderer>();
            var filter = t.GetComponent<MeshFilter>();
            bool hasVisual = renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy;
            if (hasVisual)
            {
                if (filter == null || filter.sharedMesh == null)
                {
                    throw new InvalidOperationException("Missing visual mesh: " + t.name);
                }

                WriteVisualMesh(w, renderer, filter.sharedMesh);
            }
            if (bakeSkinnedMeshes)
            {
                int skinIndex = 0;
                foreach (var skin in t.GetComponents<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || !skin.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    // Keep the original transform for the first visual. If a regular
                    // renderer or another skin is present, give it an identity child
                    // instead of writing duplicate mesh/renderer records on one object.
                    if (hasVisual)
                    {
                        w.Write(Child);
                        TransformRecord(w, exportName + "_skin_" + ++skinIndex, Vector3.zero, Quaternion.identity, Vector3.one, eva ? "Untagged" : exportTag, 0);
                    }
                    if (currentWeldSource != null && currentWeldSource.PreservedWeldSkins.Contains(skin))
                    {
                        WriteNativeWeldSkin(w, skin);
                    }
                    else
                    {
                        WriteBakedSkin(w, skin);
                    }

                    if (hasVisual)
                    {
                        w.Write(EndChild);
                    }

                    hasVisual = true;
                }
            }
            // Multiple colliders on a transform need independent MU child records.
            int colliderIndex = 0;
            foreach (var c in t.GetComponents<Collider>().OrderByDescending(c => bakeSkinnedMeshes && c == retainedWeldHatch))
            {
                bool trigger;
                if (!exportColliders.TryGetValue(c, out trigger))
                {
                    continue;
                }

                if (colliderIndex++ == 0)
                {
                    WriteCollider(w, c, trigger);
                }
                else
                {
                    w.Write(Child);
                    if (eva && evaTag == "Airlock")
                    {
                        TransformRecord(w, t.name + "_collision_" + colliderIndex, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    }
                    else
                    {
                        TransformRecord(w, t.name + "_collision_" + colliderIndex, Vector3.zero, Quaternion.identity, Vector3.one, exportTag, exportLayer);
                    }

                    WriteCollider(w, c, trigger);
                    w.Write(EndChild);
                }
                if (bakeSkinnedMeshes && c == retainedWeldHatch)
                {
                    ++writtenWeldHatches;
                }

                if (bakeSkinnedMeshes && trigger && evaTag == "Ladder")
                {
                    ++writtenWeldLadders;
                }

                if (!trigger)
                {
                    ++solidCount;
                }
            }
            List<KeyValuePair<Vector3, float>> legProxies;
            if (bakeSkinnedMeshes && staticLegSpheres.TryGetValue(t, out legProxies))
            {
                int legIndex = 0;
                foreach (var proxy in legProxies)
                {
                    w.Write(Child);
                    TransformRecord(w, exportName + "_static_leg_" + ++legIndex, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    w.Write(SphereRecord);
                    w.Write((byte)0);
                    F(w, proxy.Value);
                    V(w, proxy.Key);
                    w.Write(EndChild);
                    ++solidCount;
                }
            }
            foreach (Transform child in t)
            {
                if (child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part)
                {
                    string wrapper;
                    if (currentWeldSource != null && currentWeldSource.AnimationParents.TryGetValue(child, out wrapper))
                    {
                        w.Write(Child);
                        TransformRecord(w, wrapper, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                        w.Write(Child);
                        WriteObject(w, child);
                        w.Write(EndChild);
                        w.Write(EndChild);
                    }
                    else
                    {
                        w.Write(Child);
                        WriteObject(w, child);
                        w.Write(EndChild);
                    }
                }
            }

            WriteLegacyTransforms(w, t);
        }
    }
}
