using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private bool bakeSkinnedMeshes; // Enabled only by SaveWelded, not single-part exports.
        private Collider retainedWeldHatch;
        private int writtenWeldHatches;
        private int writtenWeldLadders;
        private bool omitWeldSourceInteractions;
        private WeldSource currentWeldSource;
        private List<WeldLegacyTransform> weldLegacyTransforms;
        // Dedicated export diagnostics stay enabled even with normal debug logging off.
        private static readonly KSP_Log.Log WeldVariantLog = new KSP_Log.Log("PartSculptor", KSP_Log.Log.LEVEL.DETAIL);

        private readonly List<Material> weldMaterialSnapshots = new List<Material>();
        private int weldSourceIndex;
        private bool weldLightSource;
        private bool weldColorSource;
        private readonly Dictionary<Material, Material> sourceMaterialCopies = new Dictionary<Material, Material>();

        private readonly Dictionary<Transform, List<KeyValuePair<Vector3, float>>> staticLegSpheres = new Dictionary<Transform, List<KeyValuePair<Vector3, float>>>();
        private readonly HashSet<Collider> staticLegFeet = new HashSet<Collider>();
        private readonly HashSet<Collider> staticLegWheelColliders = new HashSet<Collider>();
        // KSP uses layer 21 (Part Triggers) for EVA hatches and ladders.
        private const int EvaTriggerLayer = 21;
        private readonly Dictionary<Transform, string> weldEvaTags = new Dictionary<Transform, string>();
        private readonly List<Collider> detachedEvaColliders = new List<Collider>();

        internal void SaveWelded(WeldPlan plan, string path)
        {
            var sources = plan.Sources;
            string name = plan.PartName;
            var retainedHatch = plan.SelectedHatch;
            bakeSkinnedMeshes = true;
            retainedWeldHatch = retainedHatch;
            writtenWeldHatches = 0;
            writtenWeldLadders = 0;
            // Transform maps and sampled keyframes belong to the validated sources.
            foreach (var source in sources)
            {
                if (source.Part == null || source.Model == null)
                {
                    throw new InvalidOperationException("Weld model no longer available.");
                }

                source.Morph?.SyncRingColliderStates();
            }
            try
            {
                using (BinaryWriter w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
                {
                    w.Write(76543);
                    w.Write(5);
                    w.Write(name);
                    TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    for (int i = 0; i < sources.Count; ++i)
                    {
                        var source = sources[i];
                        part = source.Part;
                        morph = source.Morph;
                        currentWeldSource = source;
                        omitWeldSourceInteractions = WeldedPartExporter.HasWeldVisualOnlyPart(source.Part);
                        weldLegacyTransforms = source.LegacyTransforms;
                        weldSourceIndex = i;
                        if (WeldedPartExportWindow.session.LogRcs)
                        {
                            // Compare authored nozzle frames with the loaded part in the
                            // same coordinate system, including mirrored source rotations.
                            foreach (var binding in source.RcsThrusterNames)
                            {
                                string target = source.RcsOriginalTargets[binding.Key];
                                int ordinal = 0;
                                foreach (var nozzle in source.Model.GetComponentsInChildren<Transform>(false))
                                {
                                    if (nozzle.name != target || !nozzle.gameObject.activeInHierarchy ||
                                        nozzle.GetComponentInParent<Part>() != source.Part)
                                    {
                                        continue;
                                    }

                                    var frame = sources[0].Part.transform;
                                    WeldVariantLog.Info("[weld-rcs] source group=" + binding.Value + "; nozzle=" + ordinal++ +
                                        "; partPosition=" + frame.InverseTransformPoint(nozzle.position).ToString("F4") +
                                        "; partUp=" + frame.InverseTransformDirection(nozzle.up).ToString("F4") +
                                        "; partForward=" + frame.InverseTransformDirection(nozzle.forward).ToString("F4"));
                                }
                            }
                        }

                        weldLightSource = !removeIVA && source.MergedDefinitions.Keys.Any(WeldedPartExporter.IsWeldLightModule);
                        weldColorSource = !removeIVA && WeldedPartExporter.HasWeldColorChanger(source);
                        sourceMaterialCopies.Clear();
                        if (!source.Model.gameObject.activeInHierarchy)
                        {
                            throw new InvalidOperationException("Inactive source model: " + part.name);
                        }

                        if (WeldedPartExportWindow.session.LogDetails)
                        {
                            WeldVariantLog.Info("[weld-variant] " + name + "/" + i + " " + part.partInfo.name +
                            "; exporting live active GameObjects only");
                        }

                        if (WeldedPartExportWindow.session.LogDetails)
                        {
                            Welded.LogGeometryInventory(part, source.Model, "weld-source", name + "/" + i);
                        }

                        int beforeRender = renderCount, beforeSolid = solidCount;
                        staticLegSpheres.Clear();
                        staticLegFeet.Clear();
                        staticLegWheelColliders.Clear();
                        if (!source.CompoundVisualOnly)
                        {
                            PrepareStaticLandingLegs(source.Model);
                        }

                        if (source.CompoundVisualOnly)
                        {
                            // Decorative links have no independent physics or EVA triggers.
                            exportColliders.Clear();
                            weldEvaTags.Clear();
                            detachedEvaColliders.Clear();
                            colliderDiagnostics.Clear();
                        }
                        else
                        {
                            PrepareExportColliders(source.Model);
                        }

                        if (WeldedPartExportWindow.session.LogColliders)
                        {
                            WeldVariantLog.Info("[weld-physics] export source=" + part.partInfo.name +
                            "; selectedConfigPhysics=" + (source.Config.GetValue("PhysicsSignificance") ?? "(default)") +
                            "; livePhysics=" + part.PhysicsSignificance + "; liveMass=" + part.mass +
                            "; bakedMass=" + source.Mass + "; outputPhysics=0");
                        }
                        // Preserve editor-disabled solid door colliders if the matching
                        // prefab collider is enabled. Never recover inactive variants.
                        foreach (var c in source.Model.GetComponentsInChildren<Collider>(false))
                        {
                            if (source.CompoundVisualOnly || c == null || c.enabled || !c.gameObject.activeInHierarchy || c.GetComponentInParent<Part>() != part ||
                                exportColliders.ContainsKey(c) || FaceMorphSupport.IsAuxiliaryCollision(c.transform) ||
                                IsSurfaceAttachHelper(c.transform) || !SupportedCollider(c) ||
                                (morph != null && morph.IsReplacedExportCollider(c)) ||
                                !source.AnimatedWeldTransforms.Any(t => t == c.transform || c.transform.IsChildOf(t)) ||
                                IsMovingWeldDrillCollider(c))
                            {
                                continue;
                            }

                            var original = FindPrefabCollider(part, c);
                            if (original == null || !original.enabled || original.isTrigger || WeldEvaTag(c, original) != null)
                            {
                                continue;
                            }

                            exportColliders.Add(c, false);
                            LogExportCollider(c, original, "recovered active animated solid collider");
                        }
                        // Keep every model-local transform (including the sculpted root scale),
                        // under a new wrapper in the reference part's coordinate system.
                        w.Write(Child);
                        TransformRecord(w, source.Wrapper.OutputName, source.Wrapper.Position, source.Wrapper.Rotation, source.Wrapper.Scale, "Untagged", 0);
                        w.Write(Child);
                        WriteObject(w, source.Model);
                        w.Write(EndChild);
                        WriteLegacyTransforms(w, null);
                        WriteDetachedEvaColliders(w);
                        w.Write(EndChild);
                        if (source.CompoundVisualOnly)
                        {
                            ValidateGeometry(beforeRender, beforeSolid, true);
                        }
                        else if (solidCount == beforeSolid && HasAuthoredTriggerOnlyGeometry(source.Model))
                        {
                            ValidateGeometry(beforeRender, beforeSolid, true);
                            Log.Warning("[weld-collider] " + part.name + ": source has only authored trigger colliders; no solid collider added. " +
                                (removeIVA ? "Interaction triggers omitted in static snapshot." : "Interaction triggers remain non-solid."));
                        }
                        else
                        {
                            ValidateGeometry(beforeRender, beforeSolid);
                        }

                        if (WeldedPartExportWindow.session.LogColliders)
                        {
                            WeldVariantLog.Info("[weld-physics] source=" + part.partInfo.name +
                            "; writtenSolidColliders=" + (solidCount - beforeSolid));
                        }

                        foreach (var entry in exportColliders)
                        {
                            var c = entry.Key;
                            if (WeldedPartExportWindow.session.LogColliders)
                            {
                                WeldVariantLog.Info("[weld-physics] export collider=" + ColliderPath(c.transform) +
                                "; type=" + c.GetType().Name + "; liveTrigger=" + c.isTrigger +
                                "; exportedTrigger=" + entry.Value + "; liveEnabled=" + c.enabled +
                                "; layer=" + c.gameObject.layer + "; scale=" + c.transform.lossyScale.ToString("F4") +
                                "; bounds=" + Welded.GeometryBounds(c.bounds));
                            }
                        }
                        foreach (var container in source.WeldCargoContainers)
                        {
                            if (!exportColliders.ContainsKey(container))
                            {
                                throw new InvalidOperationException("Cargo bay container collider was not exported: " + container.name);
                            }
                        }
                    }
                    if (solidCount == 0)
                    {
                        throw new InvalidOperationException("The weld must contain at least one solid collider.");
                    }

                    WriteWeldAnimations(w, sources, plan.AnimationCurves);
                    int expectedHatches = retainedWeldHatch == null ? 0 : 1;
                    if (writtenWeldHatches != expectedHatches)
                    {
                        throw new InvalidOperationException("Weld hatch selection changed during export. Expected " + expectedHatches + " hatch, wrote " + writtenWeldHatches + ". Reopen Weld parts.");
                    }

                    WeldVariantLog.Info("[weld-eva] total retained airlocks=" + writtenWeldHatches + "; ladders=" + writtenWeldLadders);
                    // One shared material/texture table for the entire MU, not one per part.
                    w.Write(Materials);
                    w.Write(materials.Count);
                    foreach (var material in materials)
                    {
                        WriteMaterial(w, material);
                    }

                    w.Write(Textures);
                    w.Write(textures.Count);
                    foreach (var texture in textures)
                    {
                        w.Write(texture.FileName);
                        w.Write(texture.Normal ? 1 : 0);
                    }
                }
            }
            finally
            {
                foreach (var snapshot in weldMaterialSnapshots)
                {
                    UnityEngine.Object.Destroy(snapshot);
                }

                weldMaterialSnapshots.Clear();
                sourceMaterialCopies.Clear();
            }
        }

        private void WriteLegacyTransforms(BinaryWriter w, Transform parent)
        {
            if (weldLegacyTransforms == null)
            {
                return;
            }

            foreach (var effect in weldLegacyTransforms)
            {
                if (ReferenceEquals(effect.Parent, parent))
                {
                    w.Write(Child);
                    TransformRecord(w, effect.Mapping.OutputName, effect.Mapping.Position, effect.Mapping.Rotation, effect.Mapping.Scale, "Untagged", 0);
                    w.Write(EndChild);
                }
            }
        }

        private void WriteWeldLight(BinaryWriter w, Light light)
        {
            // MU v5 LIGHT record (23). There is no enabled flag in the format;
            // ModuleLight controls on/off after loading. Keep editor-disabled lights.
            w.Write(LightRecord);
            w.Write((int)light.type);
            float intensity = light.intensity;
            // The stock controller caches its authored brightness before dimming.
            // Use that value when available, rather than baking a transient off-state.
            foreach (var controller in part.Modules.Cast<PartModule>().OfType<ModuleLight>())
            {
                if (controller.lights == null || controller.brightnessLevels == null)
                {
                    continue;
                }

                int slot = controller.lights.IndexOf(light);
                if (slot >= 0 && slot < controller.brightnessLevels.Count && controller.brightnessLevels[slot] > 0)
                {
                    intensity = controller.brightnessLevels[slot];
                    break;
                }
            }
            // Some editor controllers dim the light to zero rather than merely disabling it.
            // Recover a positive authored intensity from the matching prefab, if present.
            if (intensity <= 0)
            {
                var original = FaceMorphSupport.PrefabTransform(part, light.transform);
                var authored = original?.GetComponent<Light>();
                if (authored != null && authored.intensity > 0)
                {
                    intensity = authored.intensity;
                }
            }
            F(w, intensity);
            F(w, light.range);
            var c = light.color;
            V4(w, new Vector4(c.r, c.g, c.b, c.a));
            w.Write(unchecked((uint)light.cullingMask));
            F(w, light.spotAngle);
            WeldVariantLog.Info("[weld-light] exported Light=" + ColliderPath(light.transform) + "; enabled=" + light.enabled + "; liveIntensity=" + light.intensity + "; exportedIntensity=" + intensity +
                "; type=" + light.type + "; range=" + light.range + "; spotAngle=" + light.spotAngle +
                "; color=" + light.color + "; cullingMask=" + light.cullingMask + "; forward=" + light.transform.forward.ToString("F4"));
        }
    }
}
