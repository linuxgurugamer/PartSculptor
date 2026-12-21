using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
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
                if (owner == null || WeldedPartExporter.HasWeldCompound(owner) || WeldedPartExporter.HasWeldVisualOnlyPart(owner)) continue;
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
            int row = WeldedPartExportWindow.session.SourceId(owner, vesselRows.IndexOf(owner) + 1);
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
        { return CanRecoverInactiveHatchLadder(part, retainedWeldHatch, c, original); }

        static bool CanRecoverInactiveHatchLadder(Part part, Collider retainedWeldHatch, Collider c, Collider original)
        {
            if (retainedWeldHatch == null || !OwnedEvaCollider(part, retainedWeldHatch.transform) ||
                WeldEvaTag(part, c, original) != "Ladder") return false;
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

        internal static IEnumerable<Transform> WeldLadders(IEnumerable<WeldSource> sources, Collider hatch)
        {
            var seen = new HashSet<Transform>();
            foreach (var source in sources)
            {
                if (source.CompoundVisualOnly || WeldedPartExporter.HasWeldVisualOnlyPart(source.Part)) continue;
                var owner = source.Part;
                foreach (var c in owner.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.transform == owner.transform || !OwnedEvaCollider(owner, c.transform) ||
                        IsSurfaceAttachHelper(c.transform)) continue;
                    var original = FindPrefabCollider(owner, c);
                    if (WeldEvaTag(owner, c, original) != "Ladder" || !CanRecoverEva(owner, c, original) || !SupportedCollider(c)) continue;
                    if (!c.gameObject.activeInHierarchy && !CanRecoverInactiveHatchLadder(owner, hatch, c, original)) continue;
                    if (seen.Add(c.transform)) yield return c.transform;
                }
            }
        }

        void PrepareDetachedEvaColliders(Transform model)
        {
            if (!bakeSkinnedMeshes || removeIVA || omitWeldSourceInteractions) return;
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
    }
}
