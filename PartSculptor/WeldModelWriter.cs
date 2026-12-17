// Welded model hierarchy, geometry, colliders, hatches and materials.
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
                throw new InvalidOperationException("PartSculptor model is not ready for welding: " + part.name);
            if (syncColliders && faceMorph != null) faceMorph.SyncRingColliderStates();
            return faceMorph;
        }
    }

    internal static partial class MorphedPartExporter
    {
        static void PlanWeldSkinnedMeshes(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var owned = sources.ToDictionary(source => source, source => source.Model.GetComponentsInChildren<Transform>(false)
                .Where(t => t.GetComponentInParent<Part>() == source.Part).ToArray());
            var used = new HashSet<string>(owned.Values.SelectMany(ts => ts).Select(t => t.name)
                .Concat(sources.SelectMany(source => source.TransformNames.Values))
                .Concat(sources.SelectMany(source => source.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((source, index) => WeldWrapperName(source, index))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                if (source.OwnedAnimationGroups.Count == 0) continue;
                foreach (SkinnedMeshRenderer skin in source.Model.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (!skin.enabled || skin.GetComponentInParent<Part>() != source.Part) continue;
                    Mesh mesh = skin.sharedMesh;
                    Transform[] bones = skin.bones;
                    if (mesh == null || !mesh.isReadable || bones.Length == 0 || mesh.blendShapeCount != 0 ||
                        mesh.bindposes.Length != bones.Length || mesh.boneWeights.Length != mesh.vertexCount)
                        throw new InvalidOperationException("Cannot preserve skinned animation: invalid or unsupported skin data on " + source.Part.partInfo.title + "/" + skin.name);
                    foreach (Transform bone in bones)
                    {
                        if (bone == null || !owned[source].Contains(bone))
                            throw new InvalidOperationException("Cannot preserve skinned animation: missing, inactive or foreign bone on " + source.Part.partInfo.title);
                        if (owned[source].Count(t => t.name == bone.name) != 1)
                            throw new InvalidOperationException("Cannot preserve skinned animation: ambiguous bone name '" + bone.name + "' on " + source.Part.partInfo.title);
                        string mapped;
                        if (!source.TransformNames.TryGetValue(bone.name, out mapped))
                        {
                            string stem = "weld_bone_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(bone.name);
                            mapped = stem;
                            int suffix = 0;
                            while (!used.Add(mapped)) mapped = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                            source.TransformNames.Add(bone.name, mapped);
                        }
                        if (owned.Sum(pair => pair.Value.Count(t => WeldExportTransformName(pair.Key, t) == mapped)) != 1)
                            throw new InvalidOperationException("Cannot preserve skinned animation: nonunique exported bone '" + mapped + "'.");
                    }
                    source.PreservedWeldSkins.Add(skin);
                }
            }
        }
    }

    internal sealed partial class StaticMuWriter
    {
        bool bakeSkinnedMeshes; // Enabled only by SaveWelded, not single-part exports.
        Collider retainedWeldHatch;
        int writtenWeldHatches;
        int writtenWeldLadders;
        Dictionary<string, string> weldTransformNames;
        MorphedPartExporter.WeldSource currentWeldSource;
        List<MorphedPartExporter.WeldLegacyTransform> weldLegacyTransforms;
        // Dedicated export diagnostics stay enabled even with normal debug logging off.
        static readonly KSP_Log.Log WeldVariantLog = new KSP_Log.Log("PartSculptor", KSP_Log.Log.LEVEL.DETAIL);

        readonly List<Material> weldMaterialSnapshots = new List<Material>();
        int weldSourceIndex;
        bool weldLightSource;
        bool weldColorSource;
        readonly Dictionary<Material, Material> sourceMaterialCopies = new Dictionary<Material, Material>();

        readonly Dictionary<Transform, List<KeyValuePair<Vector3, float>>> staticLegSpheres = new Dictionary<Transform, List<KeyValuePair<Vector3, float>>>();
        readonly HashSet<Collider> staticLegFeet = new HashSet<Collider>();
        readonly HashSet<Collider> staticLegWheelColliders = new HashSet<Collider>();
        // KSP uses layer 21 (Part Triggers) for EVA hatches and ladders.
        const int EvaTriggerLayer = 21;
        readonly Dictionary<Transform, string> weldEvaTags = new Dictionary<Transform, string>();
        readonly List<Collider> detachedEvaColliders = new List<Collider>();

        internal void SaveWelded(List<MorphedPartExporter.WeldSource> sources, string path, string name, Collider retainedHatch)
        {
            bakeSkinnedMeshes = true;
            retainedWeldHatch = retainedHatch;
            writtenWeldHatches = 0;
            writtenWeldLadders = 0;
            // Resolve and sample all clips before geometry/collider export.
            var animationCurves = PrepareWeldAnimationCurves(sources);
            try
            {
                using (var w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
                {
                    w.Write(76543); w.Write(5); w.Write(name);
                    TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                    for (int i = 0; i < sources.Count; ++i)
                    {
                        var source = sources[i];
                        part = source.Part; morph = source.Morph; weldTransformNames = source.TransformNames;
                        currentWeldSource = source;
                        weldLegacyTransforms = source.LegacyTransforms;
                        weldSourceIndex = i;
                        if (MorphedPartExportWindow.logRcs)
                        // Compare authored nozzle frames with the loaded part in the
                        // same coordinate system, including mirrored source rotations.
                        foreach (var binding in source.RcsThrusterNames)
                        {
                            string target = source.RcsOriginalTargets[binding.Key];
                            int ordinal = 0;
                            foreach (Transform nozzle in source.Model.GetComponentsInChildren<Transform>(false))
                            {
                                if (nozzle.name != target || !nozzle.gameObject.activeInHierarchy ||
                                    nozzle.GetComponentInParent<Part>() != source.Part) continue;
                                Transform frame = sources[0].Part.transform;
                                WeldVariantLog.Info("[weld-rcs] source group=" + binding.Value + "; nozzle=" + ordinal++ +
                                    "; partPosition=" + frame.InverseTransformPoint(nozzle.position).ToString("F4") +
                                    "; partUp=" + frame.InverseTransformDirection(nozzle.up).ToString("F4") +
                                    "; partForward=" + frame.InverseTransformDirection(nozzle.forward).ToString("F4"));
                            }
                        }
                        weldLightSource = !removeIVA && source.MergedDefinitions.Keys.Any(MorphedPartExporter.IsWeldLightModule);
                        weldColorSource = !removeIVA && MorphedPartExporter.HasWeldColorChanger(source);
                        sourceMaterialCopies.Clear();
                        if (!source.Model.gameObject.activeInHierarchy)
                            throw new InvalidOperationException("Inactive source model: " + part.name);
                        if (MorphedPartExportWindow.logDetails) WeldVariantLog.Info("[weld-variant] " + name + "/" + i + " " + part.partInfo.name +
                            "; exporting live active GameObjects only");
                        if (MorphedPartExportWindow.logDetails) Welded.LogGeometryInventory(part, source.Model, "weld-source", name + "/" + i);
                        int beforeRender = renderCount, beforeSolid = solidCount;
                        staticLegSpheres.Clear();
                        staticLegFeet.Clear();
                        staticLegWheelColliders.Clear();
                        if (!source.CompoundVisualOnly) PrepareStaticLandingLegs(source.Model);
                        if (source.CompoundVisualOnly)
                        {
                            // Decorative links have no independent physics or EVA triggers.
                            exportColliders.Clear();
                            weldEvaTags.Clear();
                            detachedEvaColliders.Clear();
                            colliderDiagnostics.Clear();
                        }
                        else PrepareExportColliders(source.Model);
                        if (MorphedPartExportWindow.logColliders) WeldVariantLog.Info("[weld-physics] export source=" + part.partInfo.name +
                            "; selectedConfigPhysics=" + (source.Config.GetValue("PhysicsSignificance") ?? "(default)") +
                            "; livePhysics=" + part.PhysicsSignificance + "; liveMass=" + part.mass +
                            "; bakedMass=" + source.Mass + "; outputPhysics=0");
                        // Preserve editor-disabled solid door colliders if the matching
                        // prefab collider is enabled. Never recover inactive variants.
                        foreach (Collider c in source.Model.GetComponentsInChildren<Collider>(false))
                        {
                            if (source.CompoundVisualOnly || c == null || c.enabled || !c.gameObject.activeInHierarchy || c.GetComponentInParent<Part>() != part ||
                                exportColliders.ContainsKey(c) || FaceMorphSupport.IsAuxiliaryCollision(c.transform) ||
                                IsSurfaceAttachHelper(c.transform) || !SupportedCollider(c) ||
                                (morph != null && morph.IsReplacedExportCollider(c)) ||
                                !source.AnimatedWeldTransforms.Any(t => t == c.transform || c.transform.IsChildOf(t)) ||
                                IsMovingWeldDrillCollider(c)) continue;
                            Collider original = FindPrefabCollider(part, c);
                            if (original == null || !original.enabled || original.isTrigger || WeldEvaTag(c, original) != null) continue;
                            exportColliders.Add(c, false);
                            LogExportCollider(c, original, "recovered active animated solid collider");
                        }
                        // Keep every model-local transform (including the sculpted root scale),
                        // under a new wrapper in the reference part's coordinate system.
                        w.Write(Child);
                        TransformRecord(w, MorphedPartExporter.WeldWrapperName(source, i), source.Position, source.Rotation, Vector3.one, "Untagged", 0);
                        w.Write(Child); WriteObject(w, source.Model); w.Write(EndChild);
                        WriteLegacyTransforms(w, null);
                        WriteDetachedEvaColliders(w);
                        w.Write(EndChild);
                        if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true);
                        else if (solidCount == beforeSolid && HasAuthoredTriggerOnlyGeometry(source.Model))
                        {
                            ValidateGeometry(beforeRender, beforeSolid, true);
                            Log.Warning("[weld-collider] " + part.name + ": source has only authored trigger colliders; no solid collider added. " +
                                (removeIVA ? "Interaction triggers omitted in static snapshot." : "Interaction triggers remain non-solid."));
                        }
                        else ValidateGeometry(beforeRender, beforeSolid);
                        if (MorphedPartExportWindow.logColliders) WeldVariantLog.Info("[weld-physics] source=" + part.partInfo.name +
                            "; writtenSolidColliders=" + (solidCount - beforeSolid));
                        foreach (var entry in exportColliders)
                        {
                            Collider c = entry.Key;
                            if (MorphedPartExportWindow.logColliders) WeldVariantLog.Info("[weld-physics] export collider=" + ColliderPath(c.transform) +
                                "; type=" + c.GetType().Name + "; liveTrigger=" + c.isTrigger +
                                "; exportedTrigger=" + entry.Value + "; liveEnabled=" + c.enabled +
                                "; layer=" + c.gameObject.layer + "; scale=" + c.transform.lossyScale.ToString("F4") +
                                "; bounds=" + Welded.GeometryBounds(c.bounds));
                        }
                        foreach (Collider container in source.WeldCargoContainers)
                            if (!exportColliders.ContainsKey(container))
                                throw new InvalidOperationException("Cargo bay container collider was not exported: " + container.name);
                    }
                    if (solidCount == 0) throw new InvalidOperationException("The weld must contain at least one solid collider.");
                    WriteWeldAnimations(w, sources, animationCurves);
                    int expectedHatches = retainedWeldHatch == null ? 0 : 1;
                    if (writtenWeldHatches != expectedHatches)
                        throw new InvalidOperationException("Weld hatch selection changed during export. Expected " + expectedHatches + " hatch, wrote " + writtenWeldHatches + ". Reopen Weld parts.");
                    WeldVariantLog.Info("[weld-eva] total retained airlocks=" + writtenWeldHatches + "; ladders=" + writtenWeldLadders);
                    // One shared material/texture table for the entire MU, not one per part.
                    w.Write(Materials); w.Write(materials.Count);
                    foreach (Material material in materials) WriteMaterial(w, material);
                    w.Write(Textures); w.Write(textures.Count);
                    foreach (TextureRecord texture in textures) { w.Write(texture.FileName); w.Write(texture.Normal ? 1 : 0); }
                }
            }
            finally
            {
                foreach (Material snapshot in weldMaterialSnapshots) UnityEngine.Object.Destroy(snapshot);
                weldMaterialSnapshots.Clear();
                sourceMaterialCopies.Clear();
            }
        }

        // The editor can change collider state and layers. Prefer a live EVA
        // tag, then the exact same collider on the loaded part prefab. Never
        // infer an EVA tag merely from a mesh name or layer.
        string WeldEvaTag(Collider live, Collider original)
        { return WeldEvaTag(part, live, original); }
        static string WeldEvaTag(Part owner, Collider live, Collider original)
        {
            // KSP's actual hatch reference is authoritative even when an editor
            // tool has temporarily changed the tag on the live object.
            if (owner.airlock == live.transform) return "Airlock";
            return EvaTag(live.gameObject.tag) ?? (original == null ? null : EvaTag(original.gameObject.tag));
        }

        static bool OwnedEvaCollider(Part owner, Transform t)
        {
            for (; t != null; t = t.parent)
            {
                Part nearest = t.GetComponent<Part>();
                if (nearest != null) return nearest == owner;
            }
            return false;
        }

        bool CanRecoverEva(Collider live, Collider original)
        { return CanRecoverEva(part, live, original); }
        static bool CanRecoverEva(Part owner, Collider live, Collider original)
        {
            // Editor-disabled triggers can have no enabled prefab counterpart
            // (e.g. a runtime-created hatch). An explicit live trigger tag or
            // stock primary hatch is sufficient; don't recover arbitrary solids.
            return live.enabled || owner.airlock == live.transform ||
                (WeldEvaTag(owner, live, original) == "Ladder" && original != null && original.isTrigger) ||
                (EvaTag(live.gameObject.tag) != null && live.isTrigger) ||
                (original != null && original.enabled && original.isTrigger);
        }

        // Use the same tag, ownership, recovery and shape checks as MU export.
        // One candidate per hatch transform; prefer active supported triggers.
        internal static List<Collider> GetWeldHatches(IEnumerable<Part> parts)
        {
            var result = new List<Collider>();
            if (parts == null) return result;
            foreach (Part owner in parts)
            {
                if (owner == null || MorphedPartExporter.HasWeldCompound(owner)) continue;
                var active = new List<Collider>();
                Collider primary = null;
                var seen = new Dictionary<Transform, int>();
                foreach (Collider c in owner.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.transform == owner.transform || !OwnedEvaCollider(owner, c.transform) ||
                        IsSurfaceAttachHelper(c.transform)) continue;
                    Collider original = FindPrefabCollider(owner, c);
                    if (WeldEvaTag(owner, c, original) != "Airlock" || !CanRecoverEva(owner, c, original)) continue;
                    if (c.gameObject.activeInHierarchy)
                    {
                        int index;
                        if (!seen.TryGetValue(c.transform, out index))
                        {
                            seen.Add(c.transform, active.Count);
                            active.Add(c);
                        }
                        else if (!SupportedCollider(active[index]) && SupportedCollider(c)) active[index] = c;
                    }
                    else if (owner.airlock == c.transform && (primary == null || (!SupportedCollider(primary) && SupportedCollider(c)))) primary = c;
                }
                if (active.Count != 0) result.AddRange(active);
                else if (primary != null) result.Add(primary);
            }
            return result;
        }

        internal static string WeldHatchLabel(Collider hatch, List<Part> vesselRows)
        {
            if (hatch == null) return "(Hatch no longer available)";
            Part owner = hatch.GetComponentInParent<Part>();
            // GetComponentInParent can omit an inactive object; find its owning part explicitly.
            if (owner == null)
                for (Transform t = hatch.transform; t != null && owner == null; t = t.parent) owner = t.GetComponent<Part>();
            int row = vesselRows.IndexOf(owner) + 1;
            string title = owner != null && owner.partInfo != null ? owner.partInfo.title : "Unknown part";
            return "Part #" + row + ": " + title + " — " + ColliderPath(hatch.transform) +
                (CanExportWeldHatch(hatch) ? "" : " [Unsupported hatch collider]");
        }

        internal static bool CanExportWeldHatch(Collider hatch)
        { return hatch != null && SupportedCollider(hatch); }

        internal static Collider ReferenceWeldHatch(Part anchor, IEnumerable<Collider> hatches)
        {
            if (anchor == null || hatches == null) return null;
            // Prefer the stock primary airlock when it is among the eligible
            // hatches. Otherwise use a supported hatch on the same part.
            var owned = hatches.Where(c => c != null && OwnedEvaCollider(anchor, c.transform)).ToList();
            return owned.FirstOrDefault(c => c.transform == anchor.airlock && CanExportWeldHatch(c)) ??
                owned.FirstOrDefault(CanExportWeldHatch) ?? owned.FirstOrDefault();
        }

        internal static Collider ResolveWeldHatch(Part anchor, IEnumerable<Part> parts, bool staticOnly, Collider selected)
        {
            if (staticOnly) return null;
            List<Collider> hatches = GetWeldHatches(parts);
            Collider preferred = ReferenceWeldHatch(anchor, hatches);
            if (preferred == null && selected != null && !hatches.Contains(selected))
                throw new InvalidOperationException("The selected hatch is no longer available. Review the hatch selection.");
            if (preferred == null && hatches.Count > 1 && selected == null)
                throw new InvalidOperationException("Multiple hatches found. Select one hatch before welding.");
            Collider retained = preferred != null ? preferred : (selected != null ? selected : hatches.FirstOrDefault());
            if (retained != null && !CanExportWeldHatch(retained))
                throw new InvalidOperationException("Unsupported hatch collider: " + ColliderPath(retained.transform));
            return retained;
        }

        // Recover an editor-hidden ladder on the retained hatch's source part.
        // Do not resurrect ladders belonging to an inactive model variant: every
        // inactive ancestor must be active in the authored prefab, or be the
        // selected hatch itself. Require an explicit ladder tag/trigger match.
        bool CanRecoverInactiveHatchLadder(Collider c, Collider original)
        {
            if (retainedWeldHatch == null || !OwnedEvaCollider(part, retainedWeldHatch.transform) ||
                WeldEvaTag(c, original) != "Ladder") return false;
            if (original == null || !original.isTrigger || EvaTag(original.gameObject.tag) != "Ladder") return false;
            for (Transform t = c.transform; t != null && t != part.transform; t = t.parent)
            {
                if (t.gameObject.activeSelf || t == retainedWeldHatch.transform) continue;
                Transform prefab = FaceMorphSupport.PrefabTransform(part, t);
                if (prefab == null || !prefab.gameObject.activeSelf) return false;
                // Only the ladder object itself or a tagged EVA ancestor may
                // be inactive; a disabled visual branch may be another variant.
                if (t != c.transform && EvaTag(prefab.gameObject.tag) == null) return false;
            }
            return true;
        }

        void PrepareDetachedEvaColliders(Transform model)
        {
            if (!bakeSkinnedMeshes || removeIVA) return;
            bool hasActiveHatch = weldEvaTags.Values.Contains("Airlock");
            foreach (Collider c in part.GetComponentsInChildren<Collider>(true)
                .Where(c => c != null).OrderByDescending(c => c.gameObject.activeInHierarchy))
            {
                if (c.transform == part.transform || !OwnedEvaCollider(part, c.transform) || exportColliders.ContainsKey(c) ||
                    IsSurfaceAttachHelper(c.transform)) continue;
                Collider original = FindPrefabCollider(part, c);
                string tag = WeldEvaTag(c, original);
                if (tag == null) continue;
                if (tag == "Airlock" && c != retainedWeldHatch) continue;
                bool insideModel = c.transform == model || c.transform.IsChildOf(model);
                bool active = c.gameObject.activeInHierarchy;
                // Never resurrect an inactive variant just because it has a
                // hatch. Only recover the stock-selected hatch if no active
                // hatch was captured. Active triggers outside model are valid.
                bool primaryRecovery = tag == "Airlock" && part.airlock == c.transform && !hasActiveHatch;
                WeldVariantLog.Info("[weld-eva] candidate omitted by normal traversal; path=" + ColliderPath(c.transform) +
                    "; tag=" + tag + "; active=" + active + "; insideModel=" + insideModel + "; primary=" + (part.airlock == c.transform));
                bool ladderRecovery = !active && tag == "Ladder" && CanRecoverInactiveHatchLadder(c, original);
                if ((!active && !primaryRecovery && !ladderRecovery) || (insideModel && active)) continue;
                if (!CanRecoverEva(c, original) || !SupportedCollider(c))
                {
                    WeldVariantLog.Info("[weld-eva] cannot recover trigger; path=" + ColliderPath(c.transform) +
                        "; supported=" + SupportedCollider(c) + "; recoverable=" + CanRecoverEva(c, original));
                    continue;
                }
                detachedEvaColliders.Add(c);
                weldEvaTags[c.transform] = tag;
                if (tag == "Airlock") hasActiveHatch = true;
                WeldVariantLog.Info("[weld-eva] recovered separate trigger; path=" + ColliderPath(c.transform) + "; tag=" + tag);
            }
            WeldVariantLog.Info("[weld-eva] source=" + weldSourceIndex + "; part=" + part.partInfo.name +
                "; crew=" + part.CrewCapacity + "; stockAirlock=" + (part.airlock == null ? "null" : ColliderPath(part.airlock)) +
                "; exportedHatches=" + weldEvaTags.Values.Count(t => t == "Airlock") +
                "; exportedLadders=" + weldEvaTags.Values.Count(t => t == "Ladder") + "; detachedTriggers=" + detachedEvaColliders.Count);
        }

        void WriteDetachedEvaColliders(BinaryWriter w)
        {
            int index = 0;
            foreach (Collider c in detachedEvaColliders)
            {
                // Reproduce the full local TRS chain under the welded source
                // wrapper. This avoids lossyScale decomposition and preserves
                // rotations under nonuniform scales. Write ONLY the collider,
                // never meshes, materials, or inactive visual siblings.
                var chain = new List<Transform>();
                for (Transform t = c.transform; t != null && t != part.transform; t = t.parent) chain.Add(t);
                if (chain.Count == 0) continue;
                w.Write(Child);
                TransformRecord(w, "weld_eva_trigger_" + index++, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                for (int i = chain.Count - 1; i >= 0; --i)
                {
                    Transform t = chain[i];
                    w.Write(Child);
                    TransformRecord(w, t.name, t.localPosition, t.localRotation, t.localScale,
                        i == 0 ? weldEvaTags[c.transform] : "Untagged", i == 0 ? EvaTriggerLayer : 0);
                }
                WriteCollider(w, c, true);
                if (weldEvaTags[c.transform] == "Airlock") ++writtenWeldHatches;
                else if (weldEvaTags[c.transform] == "Ladder") ++writtenWeldLadders;
                for (int i = 0; i <= chain.Count; ++i) w.Write(EndChild);
            }
        }

        // Moving drill tips must be able to penetrate terrain. The MU collider
        // record cannot preserve the enabled flag of an editor-disabled collider.
        // Restrict the exception to moving branches of retained drill group clips;
        // the stationary drill body and other parts keep their normal physics.
        bool IsMovingWeldDrillCollider(Collider c)
        {
            return bakeSkinnedMeshes && !removeIVA && currentWeldSource != null &&
                currentWeldSource.DrillAnimatedWeldTransforms.Any(t =>
                    t == c.transform || c.transform.IsChildOf(t));
        }

        // A static weld has no wheel controller. Preserve the authored foot shape
        // even if the controller disabled it in the editor. If no foot shape is
        // available, serialize a solid sphere at the current wheel transform.
        // Never add components to the live craft or its prefab.
        void PrepareStaticLandingLegs(Transform model)
        {
            ConfigNode config = part.partInfo.partConfig;
            if (config == null) return;
            Transform[] owned = model.GetComponentsInChildren<Transform>(false)
                .Where(t => t.GetComponentInParent<Part>() == part).ToArray();
            foreach (ConfigNode module in config.GetNodes("MODULE"))
            {
                if (module.GetValue("name") != "ModuleWheelBase" ||
                    !string.Equals(module.GetValue("wheelType"), "LEG", StringComparison.OrdinalIgnoreCase)) continue;
                string wheelName = module.GetValue("wheelColliderTransformName");
                string footName = module.GetValue("clipObject");
                var wheels = owned.Where(t => t.name == wheelName).ToArray();
                if (wheels.Length != 1)
                    throw new InvalidOperationException("Static landing leg requires one active wheel transform: " + part.name + "/" + wheelName);
                Transform wheel = wheels[0];
                WheelCollider native = wheel.GetComponent<WheelCollider>();
                if (native != null) staticLegWheelColliders.Add(native);
                var feet = owned.Where(t => !string.IsNullOrEmpty(footName) && t.name == footName).ToArray();
                if (feet.Length > 1)
                    throw new InvalidOperationException("Ambiguous static landing foot: " + part.name + "/" + footName);
                if (feet.Length == 1)
                {
                    foreach (Collider c in feet[0].GetComponentsInChildren<Collider>(false))
                        if (c.GetComponentInParent<Part>() == part && SupportedCollider(c) &&
                            !IsSurfaceAttachHelper(c.transform) && WeldEvaTag(c, FindPrefabCollider(part, c)) == null &&
                            (morph == null || !morph.IsReplacedExportCollider(c))) staticLegFeet.Add(c);
                    if (staticLegFeet.Any(c => c.transform == feet[0] || c.transform.IsChildOf(feet[0])))
                    {
                        Log.Info("[weld-leg] preserving authored foot: " + ColliderPath(feet[0]));
                        continue;
                    }
                }
                float radius;
                Vector3 center = Vector3.zero;
                if (native != null) { radius = native.radius; center = native.center; }
                else
                {
                    bool fit;
                    if (bool.TryParse(module.GetValue("FitWheelColliderToMesh"), out fit) && fit)
                        throw new InvalidOperationException("Cannot resolve mesh-fitted static landing foot: " + part.name);
                    if (!float.TryParse(module.GetValue("radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out radius))
                        throw new InvalidOperationException("Missing static landing foot radius: " + part.name);
                    string raw = module.GetValue("center");
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        string[] values = raw.Split(',');
                        float x, y, z;
                        if (values.Length != 3 || !float.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                            !float.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                            !float.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                            throw new InvalidOperationException("Invalid static landing foot center: " + part.name);
                        center = new Vector3(x, y, z);
                    }
                }
                if (!(radius > 0) || float.IsInfinity(radius) || float.IsNaN(center.sqrMagnitude) || float.IsInfinity(center.sqrMagnitude))
                    throw new InvalidOperationException("Invalid static landing foot geometry: " + part.name);
                List<KeyValuePair<Vector3, float>> proxies;
                if (!staticLegSpheres.TryGetValue(wheel, out proxies))
                    staticLegSpheres.Add(wheel, proxies = new List<KeyValuePair<Vector3, float>>());
                proxies.Add(new KeyValuePair<Vector3, float>(center, radius));
                Log.Info("[weld-leg] solid sphere proxy: " + ColliderPath(wheel) + "; radius=" + radius + "; center=" + center);
            }
        }

        void WriteLegacyTransforms(BinaryWriter w, Transform parent)
        {
            if (weldLegacyTransforms == null) return;
            foreach (var effect in weldLegacyTransforms)
                if (ReferenceEquals(effect.Parent, parent))
                {
                    w.Write(Child);
                    TransformRecord(w, effect.Name, effect.Position, effect.Rotation, effect.Scale, "Untagged", 0);
                    w.Write(EndChild);
                }
        }

        void WriteWeldLight(BinaryWriter w, Light light)
        {
            // MU v5 LIGHT record (23). There is no enabled flag in the format;
            // ModuleLight controls on/off after loading. Keep editor-disabled lights.
            w.Write(LightRecord); w.Write((int)light.type);
            float intensity = light.intensity;
            // The stock controller caches its authored brightness before dimming.
            // Use that value when available, rather than baking a transient off-state.
            foreach (ModuleLight controller in part.Modules.Cast<PartModule>().OfType<ModuleLight>())
            {
                if (controller.lights == null || controller.brightnessLevels == null) continue;
                int slot = controller.lights.IndexOf(light);
                if (slot >= 0 && slot < controller.brightnessLevels.Count && controller.brightnessLevels[slot] > 0)
                { intensity = controller.brightnessLevels[slot]; break; }
            }
            // Some editor controllers dim the light to zero rather than merely disabling it.
            // Recover a positive authored intensity from the matching prefab, if present.
            if (intensity <= 0)
            {
                Transform original = FaceMorphSupport.PrefabTransform(part, light.transform);
                Light authored = original == null ? null : original.GetComponent<Light>();
                if (authored != null && authored.intensity > 0) intensity = authored.intensity;
            }
            F(w, intensity); F(w, light.range);
            Color c = light.color;
            V4(w, new Vector4(c.r, c.g, c.b, c.a));
            w.Write(unchecked((uint)light.cullingMask)); F(w, light.spotAngle);
            WeldVariantLog.Info("[weld-light] exported Light=" + ColliderPath(light.transform) + "; enabled=" + light.enabled + "; liveIntensity=" + light.intensity + "; exportedIntensity=" + intensity +
                "; type=" + light.type + "; range=" + light.range + "; spotAngle=" + light.spotAngle +
                "; color=" + light.color + "; cullingMask=" + light.cullingMask + "; forward=" + light.transform.forward.ToString("F4"));
        }

        void WriteNativeWeldSkin(BinaryWriter w, SkinnedMeshRenderer skin)
        {
            WriteVisualMesh(w, skin, skin.sharedMesh, skin);
            WeldVariantLog.Info("[weld-skin] source=" + weldSourceIndex + "; mesh=" + skin.name + "; bones=" + skin.bones.Length);
        }

        Material SnapshotWeldMaterial(Renderer renderer, int slot, Material original)
        {
            // Unity's per-material block overrides the renderer-wide block. Read both
            // without instantiating renderer.materials or touching the editor model.
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, slot);
            if (block.isEmpty) renderer.GetPropertyBlock(block);
            if (block.isEmpty || original.shader == null)
            {
                // Do not defer reading a live/shared material until the end of
                // the whole weld, when a different source instance may own it.
                Material liveCopy = CopySourceMaterial(original);
                LogWeldMaterial(renderer, slot, liveCopy, "live material");
                return liveCopy;
            }
            Material snapshot = null;
            Shader shader = original.shader;
            for (int i = 0; i < shader.GetPropertyCount(); ++i)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                string property = shader.GetPropertyName(i);
                Texture texture = block.GetTexture(property);
                Vector4 st = block.GetVector(property + "_ST");
                // Unity 2019 returns null/zero for absent block properties. Do not
                // bake transient editor highlight colors or overwrite unset UVs.
                if (texture == null && st == Vector4.zero) continue;
                if (snapshot == null)
                {
                    snapshot = new Material(original);
                    weldMaterialSnapshots.Add(snapshot);
                }
                if (texture != null) snapshot.SetTexture(property, texture);
                if (st != Vector4.zero)
                {
                    snapshot.SetTextureScale(property, new Vector2(st.x, st.y));
                    snapshot.SetTextureOffset(property, new Vector2(st.z, st.w));
                }
            }
            if (snapshot == null)
            {
                snapshot = CopySourceMaterial(original);
            }
            LogWeldMaterial(renderer, slot, snapshot, "live material/property block");
            return snapshot;
        }
        Material CopySourceMaterial(Material original)
        {
            if (weldLightSource || weldColorSource)
            {
                var independent = new Material(original);
                weldMaterialSnapshots.Add(independent);
                return independent;
            }
            Material copy;
            if (!sourceMaterialCopies.TryGetValue(original, out copy))
            {
                copy = new Material(original);
                sourceMaterialCopies.Add(original, copy);
                weldMaterialSnapshots.Add(copy);
            }
            return copy;
        }
        void LogWeldMaterial(Renderer renderer, int slot, Material material, string basis)
        {
            Texture main = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            if (MorphedPartExportWindow.logDetails) WeldVariantLog.Info("[weld-variant] source=" + weldSourceIndex + "; part=" + part.partInfo.name + "; mesh=" + ColliderPath(renderer.transform) +
                "; slot=" + slot + "; material=" + material.name + "; mainTexture=" + (main == null ? "(none)" : main.name) + "; " + basis);
        }

        static void WriteWeldTextureSnapshot(Texture tex, string destination)
        {
            var source = tex as Texture2D;
            if (source == null || source.width <= 0 || source.height <= 0)
                throw new InvalidOperationException("Cannot snapshot welded texture: " + tex.name);
            // Read back the actual texture, not an unrelated file with a matching
            // basename. This supports non-readable imported/embedded textures too.
            // Use the standard color target for PNGs, preserving alpha. The fallback
            // is an 8-bit color snapshot, not a lossless compressed/HDR asset copy.
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            RenderTexture target = null;
            Texture2D snapshot = null;
            try
            {
                target = RenderTexture.GetTemporary(source.width, source.height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear && target.sRGB;
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                snapshot = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                snapshot.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                snapshot.Apply(false, false);
                byte[] png = snapshot.EncodeToPNG();
                if (png == null || png.Length == 0) throw new InvalidOperationException("PNG encoding returned no data.");
                File.WriteAllBytes(destination, png);
                WeldVariantLog.Info("[weld-texture] captured live texture: " + tex.name +
                    "; size=" + source.width + "x" + source.height + "; file=" + Path.GetFileName(destination));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Cannot snapshot welded texture '" + tex.name + "': " + ex.Message, ex);
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (snapshot != null) UnityEngine.Object.Destroy(snapshot);
            }
        }
    }
}
