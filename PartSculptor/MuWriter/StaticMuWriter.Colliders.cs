using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        // A trigger-only source can contribute visuals and interaction volumes to a
        // weld without contributing physical collision. Require positive prefab
        // evidence rather than treating any failed collider export as acceptable.
        // Check owned active objects outside the model too: an omitted physical
        // collider there must not be mistaken for an intentionally trigger-only part.
        private bool HasAuthoredTriggerOnlyGeometry(Transform model)
        {
            bool hasAuthoredTrigger = false;
            foreach (var c in part.GetComponentsInChildren<Collider>(false))
            {
                if (c == null || !c.gameObject.activeInHierarchy || c.GetComponentInParent<Part>() != part ||
                    IsSurfaceAttachHelper(c.transform))
                {
                    continue;
                }

                var original = FindPrefabCollider(part, c);
                if (!c.isTrigger || original == null || !original.isTrigger)
                {
                    return false;
                }

                MeshCollider mc = c as MeshCollider;
                if (mc != null && !FaceMorphSupport.IsAuxiliaryCollision(c.transform) &&
                    ((morph != null && morph.IsExportBodyCollider(mc)) || FaceMorphSupport.IsConventionalExportBody(mc)))
                {
                    return false;
                }

                if (!c.enabled || !original.enabled || !SupportedCollider(c) ||
                    (c.transform != model && !c.transform.IsChildOf(model)))
                {
                    continue;
                }

                bool exportedTrigger;
                if (removeIVA || (exportColliders.TryGetValue(c, out exportedTrigger) && exportedTrigger))
                {
                    hasAuthoredTrigger = true;
                }
            }
            return hasAuthoredTrigger;
        }

        private void ValidateGeometry(int beforeRender, int beforeSolid, bool visualOnly = false)
        {
            string label = part.partInfo != null ? part.partInfo.title + " (" + part.name + ")" : part.name;
            if (renderCount == beforeRender || (!visualOnly && solidCount == beforeSolid))
            {
                DumpColliderDiagnostics();
            }

            if (renderCount == beforeRender)
            {
                throw new InvalidOperationException("Selected part has no exportable visible geometry: " + label);
            }

            if (!visualOnly && solidCount == beforeSolid)
            {
                throw new InvalidOperationException("Selected part has no exportable solid collider: " + label +
                    ". See KSP.log for Export collider: entries.");
            }
        }

        // Match by part-relative transform path (including repeated sibling names)
        // and ordinal among components of the exact same collider type.
        private static Collider FindPrefabCollider(Part owner, Collider live)
        {
            var original = FaceMorphSupport.PrefabTransform(owner, live.transform);
            if (original == null)
            {
                return null;
            }

            var type = live.GetType();
            var candidates = live.transform.GetComponents(type);
            int index = Array.IndexOf(candidates, (Component)live);
            var native = original.GetComponents(type);
            return index >= 0 && index < native.Length ? native[index] as Collider : null;
        }

        private static string ColliderPath(Transform t)
        {
            string path = t.name;
            while (t.parent != null && t.GetComponent<Part>() == null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        private void LogExportCollider(Collider c, Collider original, string reason)
        {
            string message = "Export collider: " + part.name + "; path=" + ColliderPath(c.transform) +
                "; type=" + c.GetType().Name + "; active=" + c.gameObject.activeInHierarchy +
                "; enabled=" + c.enabled + "; trigger=" + c.isTrigger +
                "; prefab=" + (original == null ? "no match" : "enabled=" + original.enabled + ", trigger=" + original.isTrigger) +
                "; " + reason;
            colliderDiagnostics.Add(message);
            if (Settings.DebugLogChanges)
            {
                Log.Info(message);
            }
        }

        // The shared logger defaults to ERROR. Dump the complete inventory on
        // failure even with debugLogChanges off; normal exports stay quiet.
        private void DumpColliderDiagnostics()
        {
            if (colliderDiagnostics.Count == 0)
            {
                Log.Error("Export collider: " + part.name + "; no owned colliders found.");
            }
            else
            {
                foreach (string message in colliderDiagnostics)
                {
                    Log.Error(message);
                }
            }
        }

        private static bool IsSurfaceAttachHelper(Transform t)
        {
            for (; t != null && t.GetComponent<Part>() == null; t = t.parent)
            {
                if (t.name.IndexOf("Surface Attach Collider", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool SupportedCollider(Collider c)
        {
            MeshCollider mc = c as MeshCollider;
            return mc != null
                ? mc.convex && mc.sharedMesh != null && mc.sharedMesh.isReadable &&
                    mc.sharedMesh.vertexCount > 0 && mc.sharedMesh.subMeshCount > 0
                : c is BoxCollider || c is SphereCollider || c is CapsuleCollider;
        }

        private static string EvaTag(string tag)
        {
            return string.Equals(tag, "Airlock", StringComparison.OrdinalIgnoreCase)
                ? "Airlock"
                : string.Equals(tag, "Ladder", StringComparison.OrdinalIgnoreCase) ? "Ladder" : null;
        }

        private void PrepareExportColliders(Transform model)
        {
            exportColliders.Clear();
            weldEvaTags.Clear();
            detachedEvaColliders.Clear();
            colliderDiagnostics.Clear();
            List<Collider> recovery = new List<Collider>();
            List<MeshCollider> disabledRings = new List<MeshCollider>();
            bool hasSolid = false;
            foreach (var c in bakeSkinnedMeshes ? model.GetComponentsInChildren<Collider>(false) : part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part)
                {
                    continue;
                }

                var original = FindPrefabCollider(part, c);
                if (!c.transform.IsChildOf(model) && c.transform != model)
                {
                    LogExportCollider(c, original, "skipped: outside exported model hierarchy");
                    continue;
                }
                if (!c.gameObject.activeInHierarchy)
                {
                    LogExportCollider(c, original, "skipped: inactive model object");
                    continue;
                }
                if (IsSurfaceAttachHelper(c.transform))
                {
                    LogExportCollider(c, original, "skipped: surface attachment helper");
                    continue;
                }
                if (bakeSkinnedMeshes && staticLegWheelColliders.Contains(c))
                {
                    LogExportCollider(c, original, "[weld-leg] wheel controller collider replaced by static contact");
                    continue;
                }
                if (bakeSkinnedMeshes && staticLegFeet.Contains(c))
                {
                    exportColliders.Add(c, false);
                    hasSolid = true;
                    LogExportCollider(c, original, "[weld-leg] authored foot exported as solid");
                    continue;
                }
                // EVA volumes may be disabled on an otherwise active editor
                // object. Recover only with explicit trigger evidence, using
                // the live shape and transform, never prefab geometry.
                // Do this before generic auxiliary/solid recovery so the EVA
                // collider cannot be mistaken for a physical body collider.
                string evaTag = bakeSkinnedMeshes ? WeldEvaTag(c, original) : null;
                if (evaTag != null)
                {
                    if (removeIVA || omitWeldSourceInteractions)
                    {
                        LogExportCollider(c, original, "skipped: EVA interaction (static weld)");
                        continue;
                    }
                    if (evaTag == "Airlock" && c != retainedWeldHatch)
                    {
                        LogExportCollider(c, original, "skipped: unselected airlock");
                        continue;
                    }
                    if (!CanRecoverEva(c, original))
                    {
                        LogExportCollider(c, original, "skipped: disabled EVA collider without reliable trigger evidence");
                        WeldVariantLog.Info("[weld-eva] skipped disabled " + evaTag + "; path=" + ColliderPath(c.transform));
                        continue;
                    }
                    if (!SupportedCollider(c))
                    {
                        DumpColliderDiagnostics();
                        throw new InvalidOperationException("Unsupported EVA trigger collider: " + part.name + "/" + c.name);
                    }
                    exportColliders.Add(c, true);
                    weldEvaTags[c.transform] = evaTag;
                    LogExportCollider(c, original, "exported EVA trigger: " + evaTag);
                    WeldVariantLog.Info("[weld-eva] source=" + weldSourceIndex + "; path=" + ColliderPath(c.transform) +
                        "; tag=" + evaTag + "; layer=" + EvaTriggerLayer + "; trigger=True; liveTag=" + c.gameObject.tag +
                        "; liveLayer=" + c.gameObject.layer + "; liveEnabled=" + c.enabled +
                        "; prefabTag=" + (original == null ? "no match" : original.gameObject.tag));
                    continue;
                }
                if (IsMovingWeldDrillCollider(c))
                {
                    if (!c.enabled)
                    {
                        LogExportCollider(c, original, "[weld-drill-collider] skipped disabled moving drill collider");
                        continue;
                    }
                    if (!SupportedCollider(c))
                    {
                        DumpColliderDiagnostics();
                        throw new InvalidOperationException("Unsupported moving drill collider: " + part.name + "/" + c.name);
                    }
                    exportColliders.Add(c, true);
                    LogExportCollider(c, original, "[weld-drill-collider] moving drill collider exported as trigger");
                    Log.Info("[weld-drill-collider] " + ColliderPath(c.transform) + "; liveTrigger=" + c.isTrigger + "; exportedTrigger=True");
                    continue;
                }
                MeshCollider mc = c as MeshCollider;
                var nativePrimitive = mc != null && morph != null ? morph.ExportProxyNative(mc) : null;
                if (nativePrimitive != null)
                {
                    original = FindPrefabCollider(part, nativePrimitive);
                }

                bool prefabSolid = original != null && original.enabled && !original.isTrigger;
                // A model or ancestor name is only a heuristic. A matched,
                // enabled solid prefab collider is stronger evidence of a body
                // collider (e.g. InflatableAirlock/Top). Explicit EVA tags and
                // the drill-specific policy above still take precedence.
                bool auxiliaryByNameOrTag = FaceMorphSupport.IsAuxiliaryCollision(c.transform);
                bool auxiliary = auxiliaryByNameOrTag && (!prefabSolid || WeldEvaTag(c, original) != null);
                if (auxiliaryByNameOrTag && !auxiliary)
                {
                    LogExportCollider(c, original, "solid prefab overrides auxiliary name heuristic");
                }

                bool knownBody = !auxiliary && mc != null &&
                    ((morph != null && morph.IsExportBodyCollider(mc)) || FaceMorphSupport.IsConventionalExportBody(mc));
                // Auxiliary volumes may be retained as triggers with IVA, but
                // must never become solid simply because editor state changed.
                bool trigger = auxiliary || (c.isTrigger && !prefabSolid && !knownBody);
                if (!c.enabled)
                {
                    if (auxiliary || (morph != null && morph.IsReplacedExportCollider(c)))
                    {
                        LogExportCollider(c, original, "skipped: disabled auxiliary or replaced native collider");
                        continue;
                    }
                    if (prefabSolid && SupportedCollider(c))
                    {
                        recovery.Add(c);
                    }
                    else if (mc != null && morph != null && morph.ExportRingParent(mc) != null && SupportedCollider(c))
                    {
                        disabledRings.Add(mc);
                    }
                    else
                    {
                        LogExportCollider(c, original, "skipped: disabled without supported solid prefab match");
                    }

                    continue;
                }
                if (trigger && (removeIVA || omitWeldSourceInteractions))
                {
                    LogExportCollider(c, original, "skipped: interaction/trigger volume (IVA removed)");
                    continue;
                }
                if (!SupportedCollider(c))
                {
                    LogExportCollider(c, original, "rejected: unsupported collider or missing/unreadable/non-convex mesh");
                    // Do not silently omit active collision geometry. Keep the
                    // writer's validation/error behavior for unsupported shapes.
                    DumpColliderDiagnostics();
                    throw new InvalidOperationException("Unsupported or unreadable export collider: " + part.name + "/" + c.name + ". See KSP.log.");
                }
                exportColliders.Add(c, trigger);
                if (!trigger)
                {
                    hasSolid = true;
                }

                LogExportCollider(c, original, trigger ? "exported as trigger (not a solid)" :
                    c.isTrigger ? "exported as solid: editor trigger restored" : "exported as solid");
            }
            // Only recover temporarily disabled native body colliders when the
            // source otherwise has no solid. Never enable a GameObject or edit
            // a live/prefab collider. Use the current live shape, not prefab mesh.
            foreach (var c in recovery)
            {
                if (!hasSolid)
                {
                    exportColliders.Add(c, false);
                }

                LogExportCollider(c, FindPrefabCollider(part, c), hasSolid ?
                    "skipped: disabled, another active solid exists" : "exported as solid: disabled body recovered from prefab");
            }
            foreach (var c in disabledRings)
            {
                bool parentTrigger;
                var parent = morph.ExportRingParent(c);
                if (parent != null && exportColliders.TryGetValue(parent, out parentTrigger) && !parentTrigger && !hasSolid)
                {
                    exportColliders.Add(c, false);
                    LogExportCollider(c, null, "exported as solid: recovered ring section");
                }
                else
                {
                    LogExportCollider(c, null, "skipped: disabled ring section");
                }
            }
            PrepareDetachedEvaColliders(model);
        }

        private static void WriteCollider(BinaryWriter w, Collider c, bool trigger)
        {
            byte flag = (byte)(trigger ? 1 : 0);
            MeshCollider mc = c as MeshCollider;
            if (mc != null)
            {
                if (!mc.convex)
                {
                    throw new InvalidOperationException("Non-convex moving-part collider: " + c.name);
                }

                w.Write(MeshColliderRecord);
                w.Write(flag);
                w.Write((byte)1);
                WriteMesh(w, mc.sharedMesh, false);
                return;
            }
            BoxCollider box = c as BoxCollider;
            if (box != null)
            {
                w.Write(BoxRecord);
                w.Write(flag);
                V(w, box.size);
                V(w, box.center);
                return;
            }
            SphereCollider sphere = c as SphereCollider;
            if (sphere != null)
            {
                w.Write(SphereRecord);
                w.Write(flag);
                F(w, sphere.radius);
                V(w, sphere.center);
                return;
            }
            CapsuleCollider capsule = c as CapsuleCollider;
            if (capsule != null)
            {
                w.Write(CapsuleRecord);
                w.Write(flag);
                F(w, capsule.radius);
                F(w, capsule.height);
                w.Write(capsule.direction);
                V(w, capsule.center);
                return;
            }
            throw new InvalidOperationException("Unsupported collider: " + c.GetType().Name);
        }
    }
}
