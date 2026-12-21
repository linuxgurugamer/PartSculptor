// Mesh/collider deformation for static KSP1 parts. Never edit prefab/shared
// meshes. Rebuild each instance from unmodified vertex snapshots on EVERY edit.
using System;
using System.Collections.Generic;
using System.Text;

using UnityEngine;

namespace PartSculptor
{
    internal sealed class FaceMorphSupport
    {
        private sealed class MeshRecord
        {
            internal MeshFilter filter;
            internal MeshCollider collider;
            internal Transform transform;
            internal Mesh native;
            internal Mesh instance;
            internal Mesh vertexCollider;
            // The native collider carries the first band. Additional bands
            // use separate child objects in its local frame and share its stock collision state.
            internal readonly List<MeshCollider> ringColliders = new List<MeshCollider>();
            // Visual-derived fallback is deliberately not in the native
            // collider collection; it is regenerated only after preflight.
            internal MeshCollider generatedCollider;
            internal Mesh generatedMesh;
            internal Vector3[] vertices;
            internal Vector3[] nativeVertices;
            internal string topologyKey = "";
            internal string vertexMeshKey;
            internal List<ProceduralVertexBinding> vertexBindings = new List<ProceduralVertexBinding>();
            internal Vector3[] currentVertices;
            internal Vector3[] vertexBaselinePart;
            internal string b9VariantTransform;
            // A primitive collider is kept intact and restored when the morph
            // is reset or this part is destroyed. Only the proxy deforms.
            internal Collider primitive;
            internal bool primitiveProxyActive;
            internal bool originalEnabled;
            // A model-body MeshCollider can be a trigger in the editor.
            // Track its geometry without changing the stock trigger state.
            internal bool bodyMeshCollider;
            internal bool ownedNative;
        }

        private struct NodeRecord
        {
            internal Vector3 position, originalPosition, orientation;
            internal int size;
        }

        // Capture the node's *previous* local pose before applying a face
        // deformation. A child must follow the whole node pose (position and
        // normal), not just the offset of its center point.
        private struct AttachedChildMotion
        {
            internal AttachNode node;
            internal Part child;
            internal Vector3 previousPosition, previousOrientation;
        }

        private readonly Part part;
        private readonly Transform model;
        private readonly List<MeshRecord> meshes = new List<MeshRecord>();
        private readonly Dictionary<AttachNode, NodeRecord> nodes =
            new Dictionary<AttachNode, NodeRecord>();
        private Vector3 min, max;
        private readonly List<ProceduralRing> proceduralRings = new List<ProceduralRing>();
        private readonly List<ProceduralVertex> proceduralVertices = new List<ProceduralVertex>();
        // Each B9 mesh alternative may have a different length. Rings must
        // terminate at THAT variant's ends, not the longest inactive variant's.
        private readonly HashSet<string> b9MeshVariants =
            new HashSet<string>(StringComparer.Ordinal);
        private readonly List<List<HashSet<string>>> b9SubtypeSelectors =
            new List<List<HashSet<string>>>();
        private readonly Dictionary<string, Vector2> variantYRanges =
            new Dictionary<string, Vector2>(StringComparer.Ordinal);
        internal Vector2 PreviewRingYRange
        {
            get
            {
                foreach (var r in meshes)
                {
                    Vector2 bounds;
                    if (r.filter != null && r.filter.gameObject.activeInHierarchy &&
                        r.b9VariantTransform != null &&
                        variantYRanges.TryGetValue(r.b9VariantTransform, out bounds))
                    {
                        return bounds;
                    }
                }
                return new Vector2(min.y, max.y);
            }
        }
        internal int ProceduralVertexCount
        {
            get
            {
                int count = 0;
                foreach (var r in meshes)
                {
                    if (r.filter != null)
                    {
                        count += r.vertices.Length - r.nativeVertices.Length;
                    }
                }

                return count;
            }
        }
        internal double VertexVolumeFactor { get; private set; } = 1d;
        private bool valid;
        internal string Error
        {
            get; private set;
        }
        internal bool Valid => valid;
        internal Vector3 Min => min;
        internal Vector3 Max => max;

        // The editor duplicates a part's live GameObjects, including meshes
        // owned by an active FaceMorphSupport. Those meshes are ALREADY bent.
        // Applying the copied KSPField morph a second time bends the cloned
        // face again, while attach nodes (rebuilt from prefab) rotate only
        // once. Always recover the unmodified prefab mesh for a copied morph.
        private const string MorphMeshPrefix = "PartSculptor face morph ";
        private const string GeneratedColliderPrefix = MorphMeshPrefix + "generated vertex collision ";
        private const string RingColliderPrefix = MorphMeshPrefix + "generated ring collision ";
        private const string RingColliderObjectPrefix = "PartSculptor ring section ";

        private static bool IsGeneratedVertexCollider(MeshCollider collider)
        {
            return collider != null && collider.sharedMesh != null &&
                (collider.sharedMesh.name.StartsWith(GeneratedColliderPrefix, StringComparison.Ordinal) ||
                 collider.sharedMesh.name.StartsWith(RingColliderPrefix, StringComparison.Ordinal));
        }

        private void RemoveCopiedGeneratedColliders()
        {
            foreach (var c in part.GetComponentsInChildren<MeshCollider>(true))
            {
                if (c != null && c.GetComponentInParent<Part>() == part && IsGeneratedVertexCollider(c))
                {
                    // A clone may still reference a source part's mesh. Do not
                    // destroy that mesh here; the detached-copy owner handles it.
                    c.enabled = false;
                    c.sharedMesh = null;
                    DestroyRingColliderObject(c);
                }
            }
        }

        // Older copies may have extra components on the native collider object.
        // Only destroy the dedicated object if we actually own it.
        private static void DestroyRingColliderObject(MeshCollider c)
        {
            if (c.gameObject.name.StartsWith(RingColliderObjectPrefix, StringComparison.Ordinal))
            {
                UnityEngine.Object.Destroy(c.gameObject);
            }
            else
            {
                UnityEngine.Object.Destroy(c);
            }
        }

        private static bool IsMorphInstance(Mesh mesh)
        {
            return mesh != null && mesh.name != null &&
                (mesh.name.StartsWith(MorphMeshPrefix, StringComparison.Ordinal));
        }

        // KSP Alt-copy and symmetry construction copy MeshFilter.sharedMesh and
        // MeshCollider.sharedMesh references from the live source GameObject.
        // If the source already has a FaceMorphSupport, its private, MUTABLE
        // meshes are therefore shared with the copy until the latter builds its
        // own morph support. Detach them during PartModule.OnWasCopied, before
        // any later drag on the source can deform the copied part too.
        internal static List<Mesh> DetachCopiedMorphMeshes(Part copy)
        {
            List<Mesh> owned = new List<Mesh>();
            if (copy == null)
            {
                return owned;
            }

            Dictionary<Mesh, Mesh> copies = new Dictionary<Mesh, Mesh>();
            var copyModel = copy.transform.Find("model");
            if (copyModel != null)
            {
                foreach (var filter in copyModel.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter == null || filter.GetComponentInParent<Part>() != copy ||
                        !IsMorphInstance(filter.sharedMesh))
                    {
                        continue;
                    }

                    filter.sharedMesh = IndependentCopy(filter.sharedMesh, copies, owned);
                }
            }
            foreach (var collider in copy.GetComponentsInChildren<MeshCollider>(true))
            {
                if (collider == null || collider.GetComponentInParent<Part>() != copy ||
                    !IsMorphInstance(collider.sharedMesh))
                {
                    continue;
                }

                collider.sharedMesh = IndependentCopy(collider.sharedMesh, copies, owned);
            }
            return owned;
        }

        private static Mesh IndependentCopy(Mesh original,
            Dictionary<Mesh, Mesh> copies, List<Mesh> owned)
        {
            Mesh independent;
            if (!copies.TryGetValue(original, out independent))
            {
                independent = UnityEngine.Object.Instantiate(original);
                // Keep the prefix: EnsureFaceMorph can then restore the clean
                // prefab baseline and reapply the copied part's saved face values.
                independent.name = original.name;
                copies.Add(original, independent);
                owned.Add(independent);
            }
            return independent;
        }

        // Meshes detached during copying are provisional. Once this part has
        // rebuilt its own FaceMorphSupport, release only meshes no longer used
        // by any of its renderers or colliders. Never destroy a shared source.
        internal static void ReleaseDetachedMorphMeshes(Part copy, List<Mesh> owned)
        {
            if (owned == null || owned.Count == 0)
            {
                return;
            }

            for (int i = owned.Count - 1; i >= 0; --i)
            {
                var mesh = owned[i];
                bool referenced = false;
                if (copy != null)
                {
                    foreach (var f in copy.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (f != null && f.GetComponentInParent<Part>() == copy &&
                            f.sharedMesh == mesh)
                        {
                            referenced = true;
                            break;
                        }
                    }

                    if (!referenced)
                    {
                        foreach (var c in copy.GetComponentsInChildren<MeshCollider>(true))
                        {
                            if (c != null && c.GetComponentInParent<Part>() == copy &&
                                c.sharedMesh == mesh)
                            {
                                referenced = true;
                                break;
                            }
                        }
                    }
                }
                if (referenced)
                {
                    continue;
                }

                if (mesh != null)
                {
                    UnityEngine.Object.Destroy(mesh);
                }

                owned.RemoveAt(i);
            }
        }

        // Fallback for copies restored through craft loading/editor paths that
        // do not invoke OnWasCopied before OnStartFinished.
        internal static bool ContainsMorphMeshes(Part copy)
        {
            if (copy == null)
            {
                return false;
            }

            var copyModel = copy.transform.Find("model");
            if (copyModel != null)
            {
                foreach (var f in copyModel.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f != null && IsMorphInstance(f.sharedMesh))
                    {
                        return true;
                    }
                }
            }

            foreach (var c in copy.GetComponentsInChildren<MeshCollider>(true))
            {
                if (c != null && c.GetComponentInParent<Part>() == copy &&
                    IsMorphInstance(c.sharedMesh))
                {
                    return true;
                }
            }

            return false;
        }

        // Resolve the same transform in the prefab by name and occurrence
        // among same-named siblings. Stock and mod models can repeat names,
        // so Transform.Find(path) alone is not sufficient.
        private Transform PrefabTransform(Transform live)
        {
            return PrefabTransform(part, live);
        }

        internal static Transform PrefabTransform(Part part, Transform live)
        {
            var prefab = part != null && part.partInfo != null ?
                part.partInfo.partPrefab : null;
            if (prefab == null || live == null)
            {
                return null;
            }

            if (live == part.transform)
            {
                return prefab.transform;
            }

            List<KeyValuePair<string, int>> steps = new List<KeyValuePair<string, int>>();
            var child = live;
            while (child != null && child != part.transform)
            {
                var parent = child.parent;
                if (parent == null)
                {
                    return null;
                }

                int occurrence = 0;
                for (int i = 0; i < child.GetSiblingIndex(); ++i)
                {
                    if (parent.GetChild(i).name == child.name)
                    {
                        ++occurrence;
                    }
                }

                steps.Add(new KeyValuePair<string, int>(child.name, occurrence));
                child = parent;
            }
            if (child != part.transform)
            {
                return null;
            }

            var result = prefab.transform;
            for (int i = steps.Count - 1; i >= 0; --i)
            {
                int occurrence = 0;
                Transform next = null;
                for (int j = 0; j < result.childCount; ++j)
                {
                    var candidate = result.GetChild(j);
                    if (candidate.name != steps[i].Key)
                    {
                        continue;
                    }

                    if (occurrence++ == steps[i].Value)
                    {
                        next = candidate;
                        break;
                    }
                }
                if (next == null)
                {
                    return null;
                }

                result = next;
            }
            return result;
        }

        private Mesh PrefabMesh(MeshFilter live)
        {
            var original = PrefabTransform(live.transform);
            var filter = original?.GetComponent<MeshFilter>();
            return filter?.sharedMesh;
        }

        private Mesh PrefabMesh(MeshCollider live)
        {
            var original = PrefabTransform(live.transform);
            if (original == null)
            {
                return null;
            }

            var onLive = live.GetComponents<MeshCollider>();
            var onPrefab = original.GetComponents<MeshCollider>();
            int index = Array.IndexOf(onLive, live);
            return index >= 0 && index < onPrefab.Length && onPrefab[index] != null ?
                onPrefab[index].sharedMesh : null;
        }

        // Exclude interaction volumes and the editor surface-attachment helper
        // from localized physical edits, even when stock temporarily enables them.
        internal static bool IsAuxiliaryCollision(Transform t)
        {
            for (; t != null && t.GetComponent<Part>() == null; t = t.parent)
            {
                string name = t.name.ToLowerInvariant();
                if (name.Contains("airlock") || name.Contains("ladder") ||
                    name.Contains("hatch") || name.Contains("trigger") ||
                    name.Contains("surface attach collider") ||
                    string.Equals(t.tag, "Airlock", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.tag, "Ladder", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        // Export the physical body, not the temporary editor trigger state.
        internal static bool IsConventionalExportBody(MeshCollider c)
        {
            if (c == null || c.sharedMesh == null || !c.convex || IsAuxiliaryCollision(c.transform))
            {
                return false;
            }

            string n = c.transform.name;
            return string.Equals(n, "COL", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Collider", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Collision", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "MeshCollider", StringComparison.OrdinalIgnoreCase);
        }

        internal bool IsExportBodyCollider(MeshCollider c)
        {
            if (c == null || IsAuxiliaryCollision(c.transform))
            {
                return false;
            }

            if (IsBodyMeshCollider(c) || IsGeneratedVertexCollider(c))
            {
                return true;
            }

            foreach (var r in meshes)
            {
                if ((r.collider == c || r.ringColliders.Contains(c)) &&
                    (r.bodyMeshCollider || r.primitive != null && !r.primitive.isTrigger))
                {
                    return true;
                }
            }

            return false;
        }

        // A disabled native primitive is deliberately replaced by its deformed
        // mesh proxy. Do not revive it just because the prefab is solid.
        internal bool IsReplacedExportCollider(Collider c)
        {
            foreach (var r in meshes)
            {
                if (r.primitive == c && r.collider != null &&
                    r.primitiveProxyActive)
                {
                    return true;
                }
            }

            return false;
        }

        internal Collider ExportProxyNative(MeshCollider c)
        {
            foreach (var r in meshes)
            {
                if (r.collider == c && r.primitiveProxyActive)
                {
                    return r.primitive;
                }
            }

            return null;
        }

        internal MeshCollider ExportRingParent(MeshCollider c)
        {
            foreach (var r in meshes)
            {
                if (r.ringColliders.Contains(c))
                {
                    return r.collider;
                }
            }

            return null;
        }

        private bool IsBodyMeshCollider(MeshCollider live)
        {
            if (live == null || live.sharedMesh == null || !live.sharedMesh.isReadable ||
                IsAuxiliaryCollision(live.transform) || IsPrimitiveMorphProxy(live) ||
                IsGeneratedVertexCollider(live))
            {
                return false;
            }

            if (!live.isTrigger)
            {
                return true;
            }
            // Prefer a matching solid prefab collider. Compare component index,
            // not just the first collider on an object with multiple components.
            var original = PrefabTransform(live.transform);
            if (original != null)
            {
                int index = Array.IndexOf(live.GetComponents<MeshCollider>(), live);
                var candidates = original.GetComponents<MeshCollider>();
                if (index >= 0 && index < candidates.Length && candidates[index] != null &&
                    candidates[index].enabled && !candidates[index].isTrigger)
                {
                    return true;
                }
            }
            // KSP may also mark the prefab collider as a trigger. Recognize
            // conventional model-body names, including the Mk1-3 pod's COL.
            // Never generalize this to arbitrary trigger meshes or primitives.
            string name = live.transform.name;
            return live.convex && model != null && live.transform.IsChildOf(model) &&
                (string.Equals(name, "COL", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name, "Collider", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name, "Collision", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name, "MeshCollider", StringComparison.OrdinalIgnoreCase));
        }

        // A previously morphed primitive has a disabled Box/Sphere/Capsule
        // collider plus an enabled private MeshCollider proxy. Both components
        // are copied by the editor. Remove the copied proxy and restore the
        // primitive's prefab enabled state before building a new proxy here.
        private static bool IsPrimitiveMorphProxy(MeshCollider collider)
        {
            if (collider == null || !IsMorphInstance(collider.sharedMesh))
            {
                return false;
            }

            string name = collider.sharedMesh.name;
            return name.StartsWith(MorphMeshPrefix +
                    "PartSculptor box collision baseline", StringComparison.Ordinal) ||
                name.StartsWith(MorphMeshPrefix +
                    "PartSculptor round collision baseline", StringComparison.Ordinal);
        }

        private void RestoreCopiedPrimitiveColliders()
        {
            foreach (var proxy in part.GetComponentsInChildren<MeshCollider>(true))
            {
                if (!IsPrimitiveMorphProxy(proxy) ||
                    proxy.GetComponentInParent<Part>() != part)
                {
                    continue;
                }

                var primitive = (Collider)proxy.GetComponent<BoxCollider>() ??
                    (Collider)proxy.GetComponent<SphereCollider>() ??
                    (Collider)proxy.GetComponent<CapsuleCollider>();
                if (primitive == null)
                {
                    continue;
                }

                var original = PrefabTransform(proxy.transform);
                if (original == null)
                {
                    continue;
                }

                var native = primitive is BoxCollider ?
                    (Collider)original.GetComponent<BoxCollider>() :
                    primitive is SphereCollider ?
                    (Collider)original.GetComponent<SphereCollider>() :
                    original.GetComponent<CapsuleCollider>();
                if (native == null)
                {
                    continue;
                }

                primitive.enabled = native.enabled;
                proxy.enabled = false;
                // Destroy is deferred until the end of the editor frame.
                // The mesh-collection pass below explicitly skips this proxy.
                UnityEngine.Object.Destroy(proxy);
            }
        }

        internal FaceMorphSupport(Part owner, Transform modelTransform)
        {
            part = owner;
            model = modelTransform;
            Error = "Unsupported part geometry";
            // Exact B9 SUBTYPE transform selectors have independent geometry.
            // Do not classify wildcard/regex selectors as literal object names.
            if (part != null && part.partInfo != null &&
                part.partInfo.partConfig != null)
            {
                foreach (var moduleNode in part.partInfo.partConfig.GetNodes("MODULE"))
                {
                    if (string.Equals(moduleNode.GetValue("name"), "ModuleB9PartSwitch",
                        StringComparison.Ordinal))
                    {
                        List<HashSet<string>> moduleSelectors = new List<HashSet<string>>();
                        b9SubtypeSelectors.Add(moduleSelectors);
                        foreach (var subtype in moduleNode.GetNodes("SUBTYPE"))
                        {
                            HashSet<string> selectors = new HashSet<string>(StringComparer.Ordinal);
                            moduleSelectors.Add(selectors);
                            foreach (ConfigNode.Value entry in subtype.values)
                            {
                                if (!string.Equals(entry.name, "transform",
                                    StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                string name = entry.value;
                                if (!string.IsNullOrWhiteSpace(name) &&
                                    name.IndexOfAny(new[] { '*', '?', '[', ']', '(', ')', '^', '$' }) < 0)
                                {
                                    b9MeshVariants.Add(name.Trim());
                                    selectors.Add(name.Trim());
                                }
                            }
                        }
                    }
                }
            }

            if (part == null || model == null)
            {
                return;
            }

            RemoveCopiedGeneratedColliders();
            RestoreCopiedPrimitiveColliders();
            if (model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length != 0)
            {
                Error = "Skinned/animated meshes are not supported";
                return;
            }
            // Some stock tanks use BoxCollider, SphereCollider or
            // CapsuleCollider instead of MeshCollider. They can be represented
            // by a private convex mesh proxy during deformation. Other collider
            // types are not silently ignored: that would produce bad physics.
            foreach (var c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part ||
                    !c.enabled || c.isTrigger)
                {
                    continue;
                }

                if (c is MeshCollider || c is BoxCollider ||
                    c is SphereCollider || c is CapsuleCollider)
                {
                    continue;
                }

                Error = "Unsupported collider: " + c.GetType().Name;
                return;
            }
            // Include *inactive* models. B9 SUBTYPE transform = ... selects
            // between existing GameObjects by toggling their active state. If
            // only the currently visible variant were captured, switching to
            // another subtype after morphing would reveal an unmorphed mesh.
            // Never activate/deactivate these objects ourselves; B9 owns that.
            foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f == null || f.GetComponentInParent<Part>() != part ||
                    f.sharedMesh == null || f.GetComponent<MeshRenderer>() == null)
                {
                    continue;
                }

                var render = f.GetComponent<MeshRenderer>();
                var material = render.sharedMaterial;
                if (material != null && material.shader != null &&
                    material.shader.name.IndexOf("Waterfall", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue; // effect meshes are controlled by Waterfall, not the cage
                }

                var native = IsMorphInstance(f.sharedMesh) ? PrefabMesh(f) : f.sharedMesh;
                if (native == null || !native.isReadable || IsMorphInstance(native))
                {
                    Error = "Readable native visual mesh is unavailable";
                    Dispose();
                    return;
                }
                Add(f, null, native);
            }
            // Inactive B9 alternatives can also own their own collision mesh.
            // Record those too, so a later subtype switch has morphed physics.
            foreach (var c in part.GetComponentsInChildren<MeshCollider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part ||
                    !c.enabled || c.sharedMesh == null ||
                    IsPrimitiveMorphProxy(c))
                {
                    continue;
                }

                if (c.isTrigger && !IsBodyMeshCollider(c))
                {
                    continue;
                }
                // A duplicated MeshCollider can also point to a private
                // already-morphed mesh. Recover the immutable prefab shape.
                var native = IsMorphInstance(c.sharedMesh) ? PrefabMesh(c) : c.sharedMesh;
                if (native == null || !native.isReadable || IsMorphInstance(native))
                {
                    Error = "Readable native collider mesh is unavailable";
                    LogCollisionInventory(Error + ": " + CollisionPath(c.transform));
                    Dispose();
                    return;
                }
                Add(null, c, native);
            }
            // Construct a temporary mesh representation for primitive stock
            // collision shapes. At identity the native colliders stay enabled;
            // the proxies are only activated when a face is actually morphed.
            foreach (var c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part ||
                    !c.enabled || c.isTrigger || c is MeshCollider)
                {
                    continue;
                }

                var proxyMesh = PrimitiveMesh(c);
                if (proxyMesh == null)
                {
                    Error = "Unable to model collider: " + c.GetType().Name;
                    Dispose();
                    return;
                }
                AddPrimitive(c, proxyMesh);
            }
            if (!meshes.Exists(m => m.filter != null) ||
                (!meshes.Exists(m => m.collider != null) && !Settings.GenerateVertexCollisionFallback))
            {
                Error = "Readable visual mesh and supported collider are required";
                LogCollisionInventory("No supported native collider or visual mesh");
                Dispose();
                return;
            }
            // All colliders must be represented by a deformed MeshCollider.
            // Do not accept unsupported meshless collision setups.
            RebaseNodes();
            RecalculateBounds();
            if (max.y - min.y < 0.01f || max.x - min.x < 0.01f ||
                max.z - min.z < 0.01f)
            {
                Error = "Part bounding box is degenerate";
                Dispose();
                return;
            }
            valid = true;
            Error = "";
        }

        private string VertexMeshKey(MeshFilter filter, Mesh native)
        {
            List<string> path = new List<string>();
            for (var t = filter.transform; t != null && t != model; t = t.parent)
            {
                path.Add(t.GetSiblingIndex() + ":" + Uri.EscapeDataString(t.name));
            }

            path.Reverse();
            return string.Join("/", path.ToArray()) + "#" +
                Array.IndexOf(filter.GetComponents<MeshFilter>(), filter) + ":" +
                Uri.EscapeDataString(native.name) + ":" + native.vertexCount;
        }

        private void Add(MeshFilter f, MeshCollider c, Mesh native)
        {
            MeshRecord r = new MeshRecord
            {
                filter = f,
                collider = c,
                transform = f != null ? f.transform : c.transform
            };
            for (var walk = r.transform; walk != null && walk != model;
                 walk = walk.parent)
            {
                if (b9MeshVariants.Contains(walk.name))
                {
                    r.b9VariantTransform = walk.name;
                    break;
                }
            }

            r.native = native;
            r.vertices = native.vertices;
            r.nativeVertices = r.vertices;
            if (f != null)
            {
                r.vertexMeshKey = VertexMeshKey(f, native);
            }

            r.originalEnabled = c != null && c.enabled;
            r.bodyMeshCollider = c != null && IsBodyMeshCollider(c);
            r.instance = UnityEngine.Object.Instantiate(native);
            r.instance.name = "PartSculptor face morph " + native.name;
            if (f != null)
            {
                f.sharedMesh = r.instance;
            }

            if (c != null)
            {
                c.sharedMesh = r.instance;
            }

            meshes.Add(r);
        }

        // Generated proxy meshes have private ownership and are never assigned
        // to the prefab or the original collider. This avoids mutating KSP's
        // shared part assets and restores the original physics on reset.
        private void AddPrimitive(Collider primitive, Mesh native)
        {
            var proxy = primitive.gameObject.AddComponent<MeshCollider>();
            proxy.enabled = false;
            proxy.convex = true;
            proxy.isTrigger = false;
            proxy.sharedMaterial = primitive.sharedMaterial;
            proxy.contactOffset = primitive.contactOffset;
            Add(null, proxy, native);
            var r = meshes[meshes.Count - 1];
            r.primitive = primitive;
            r.originalEnabled = primitive.enabled;
            r.ownedNative = true;
        }

        // Eight corner points and twelve triangles for a BoxCollider.
        private static Mesh MakeBox(Vector3 center, Vector3 size)
        {
            var h = size * 0.5f;
            Vector3[] vertices = new Vector3[8];
            for (int i = 0; i < 8; ++i)
            {
                vertices[i] = center + new Vector3((i & 1) == 0 ? -h.x : h.x,
                    (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            }

            int[] indices = {
                0,2,3, 0,3,1, 4,5,7, 4,7,6,
                0,1,5, 0,5,4, 2,6,7, 2,7,3,
                0,4,6, 0,6,2, 1,3,7, 1,7,5
            };
            Mesh mesh = new Mesh
            {
                name = "PartSculptor box collision baseline",
                vertices = vertices,
                triangles = indices
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Build a low-poly convex envelope matching a sphere/capsule. The
        // profile contains the original spherical caps and the capsule's
        // straight middle section, not just a bounding box.
        private static Mesh MakeRound(Vector3 center, float radius, float height,
            int direction, bool capsule)
        {
            // Stay below the Unity/PhysX 255-triangle convex-collider limit.
            // 12 sides * 9 bands * 2 triangles = 216 maximum.
            const int sides = 12;
            const int halfRings = 4;
            float bodyHalf = capsule ? Mathf.Max(0f, height * 0.5f - radius) : 0f;
            List<Vector2> rings = new List<Vector2>();
            for (int i = 0; i <= halfRings; ++i)
            {
                float angle = -Mathf.PI * 0.5f + Mathf.PI * 0.5f * i / halfRings;
                rings.Add(new Vector2(Mathf.Max(radius * 0.0001f, radius * Mathf.Cos(angle)),
                    -bodyHalf + radius * Mathf.Sin(angle)));
            }
            for (int i = bodyHalf > 0.00001f ? 0 : 1; i <= halfRings; ++i)
            {
                float angle = Mathf.PI * 0.5f * i / halfRings;
                rings.Add(new Vector2(Mathf.Max(radius * 0.0001f, radius * Mathf.Cos(angle)),
                    bodyHalf + radius * Mathf.Sin(angle)));
            }
            Vector3[] vertices = new Vector3[rings.Count * sides];
            List<int> indices = new List<int>();
            for (int ring = 0; ring < rings.Count; ++ring)
            {
                for (int i = 0; i < sides; ++i)
                {
                    float a = 2f * Mathf.PI * i / sides;
                    float axis = rings[ring].y;
                    float u = rings[ring].x * Mathf.Cos(a);
                    float v = rings[ring].x * Mathf.Sin(a);
                    var p = direction == 0 ? new Vector3(axis, u, v) :
                        direction == 2 ? new Vector3(u, v, axis) :
                        new Vector3(u, axis, v);
                    vertices[ring * sides + i] = center + p;
                    if (ring == 0)
                    {
                        continue;
                    }

                    int prev = (i + 1) % sides;
                    int a0 = (ring - 1) * sides + i;
                    int a1 = (ring - 1) * sides + prev;
                    int b0 = ring * sides + i;
                    int b1 = ring * sides + prev;
                    indices.Add(a0);
                    indices.Add(a1);
                    indices.Add(b0);
                    indices.Add(b0);
                    indices.Add(a1);
                    indices.Add(b1);
                }
            }

            Mesh mesh = new Mesh
            {
                name = "PartSculptor round collision baseline",
                vertices = vertices,
                triangles = indices.ToArray()
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh PrimitiveMesh(Collider c)
        {
            BoxCollider box = c as BoxCollider;
            if (box != null)
            {
                return MakeBox(box.center, box.size);
            }

            SphereCollider sphere = c as SphereCollider;
            if (sphere != null)
            {
                return MakeRound(sphere.center, sphere.radius,
                sphere.radius * 2f, 1, false);
            }

            CapsuleCollider capsule = c as CapsuleCollider;
            return capsule != null
                ? MakeRound(capsule.center, capsule.radius,
                Mathf.Max(capsule.height, capsule.radius * 2f),
                capsule.direction, true)
                : null;
        }

        // Construct the relative transform from the hierarchy itself. In flight,
        // converting a local vertex to world space and back can erase small
        // offsets and split coincident ring seams at large world coordinates.
        private Matrix4x4 MeshToPart(Transform meshTransform)
        {
            var relative = Matrix4x4.identity;
            var cursor = meshTransform;
            while (cursor != null && cursor != part.transform)
            {
                relative = Matrix4x4.TRS(cursor.localPosition, cursor.localRotation,
                    cursor.localScale) * relative;
                cursor = cursor.parent;
            }
            return cursor == part.transform ? relative :
                part.transform.worldToLocalMatrix * meshTransform.localToWorldMatrix;
        }

        // A stock module can restore a shared prefab mesh after early launch
        // preparation. Check ownership, not just the model scale or node pose.
        internal bool GeometryNeedsRestore(int ringCount, int vertexCount)
        {
            if (!valid || !string.IsNullOrEmpty(Error) ||
                proceduralRings.Count != ringCount || proceduralVertices.Count != vertexCount)
            {
                return true;
            }

            foreach (var r in meshes)
            {
                if (r.transform == null || r.instance == null)
                {
                    return true;
                }

                if (r.filter != null && (r.currentVertices == null || r.filter.sharedMesh != r.instance))
                {
                    return true;
                }

                if (r.collider != null && r.collider.sharedMesh !=
                    (r.vertexCollider ?? r.instance))
                {
                    return true;
                }

                if (r.generatedMesh != null && (r.generatedCollider == null ||
                    r.generatedCollider.sharedMesh != r.generatedMesh))
                {
                    return true;
                }

                foreach (var c in r.ringColliders)
                {
                    if (c == null || c.sharedMesh == null)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void RecalculateBounds()
        {
            variantYRanges.Clear();
            bool first = true;
            foreach (var r in meshes)
            {
                if (r.filter == null)
                {
                    continue; // use visible geometry as bounds
                }

                var toPart = MeshToPart(r.transform);
                foreach (var vertex in r.nativeVertices)
                {
                    var p = toPart.MultiplyPoint3x4(vertex);
                    if (first)
                    {
                        min = max = p;
                        first = false;
                    }
                    else
                    {
                        min = Vector3.Min(min, p);
                        max = Vector3.Max(max, p);
                    }
                    if (r.b9VariantTransform != null)
                    {
                        Vector2 span;
                        variantYRanges[r.b9VariantTransform] = variantYRanges.TryGetValue(r.b9VariantTransform, out span)
                            ? new Vector2(Mathf.Min(span.x, p.y), Mathf.Max(span.y, p.y))
                            : new Vector2(p.y, p.y);
                    }
                }
            }
        }

        private Vector2 RingYRange(MeshRecord r)
        {
            Vector2 variant;
            return r.b9VariantTransform != null &&
                variantYRanges.TryGetValue(r.b9VariantTransform, out variant) &&
                variant.y - variant.x > 0.01f
                ? variant
                : new Vector2(min.y, max.y);
        }

        private static bool Visible(MeshRecord r)
        {
            if (r.filter == null || !r.filter.gameObject.activeInHierarchy || r.instance == null)
            {
                return false;
            }

            var renderer = r.filter.GetComponent<MeshRenderer>();
            return renderer != null && renderer.enabled;
        }

        // Pick the actual rendered triangle, not a simplified convex collider.
        // Map its barycentric point back to the undeformed mesh-local anchors.
        internal bool TryPickProceduralVertex(Ray worldRay, out ProceduralVertex vertex, out string error,
            Camera camera = null, bool snapEdge = false)
        {
            vertex = default(ProceduralVertex);
            error = "Click a visible surface on the selected part";
            float closest = 5000f;
            var hitWeights = Vector3.zero;
            bool found = false;
            MeshRecord picked = null;
            int[] pickedTriangle = null;
            foreach (var r in meshes)
            {
                if (!Visible(r))
                {
                    continue;
                }

                var origin = r.transform.InverseTransformPoint(worldRay.origin);
                var direction = r.transform.InverseTransformVector(worldRay.direction);
                // Convert local ray distance back to world distance when
                // comparing surfaces with different local scale.
                Ray localRay = new Ray(origin, direction.normalized);
                float localPerWorld = direction.magnitude;
                if (localPerWorld <= 1e-8f)
                {
                    continue;
                }

                var live = r.currentVertices ?? r.instance.vertices;
                for (int sub = 0; sub < r.instance.subMeshCount; ++sub)
                {
                    if (r.instance.GetTopology(sub) != MeshTopology.Triangles)
                    {
                        continue;
                    }

                    int[] triangles = r.instance.GetTriangles(sub);
                    for (int i = 0; i + 2 < triangles.Length; i += 3)
                    {
                        int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                        float distance;
                        Vector3 weights;
                        if (!ProceduralMeshBuilder.RayTriangle(localRay, live[a], live[b], live[c],
                            out distance, out weights))
                        {
                            continue;
                        }

                        distance /= localPerWorld;
                        if (distance >= closest)
                        {
                            continue;
                        }

                        closest = distance;
                        found = true;
                        hitWeights = weights;
                        picked = r;
                        pickedTriangle = new[] { a, b, c };
                        vertex = new ProceduralVertex(r.vertexMeshKey, sub,
                            r.vertices[a] * weights.x + r.vertices[b] * weights.y + r.vertices[c] * weights.z,
                            Vector3.zero);
                    }
                }
            }
            if (!found)
            {
                return false;
            }
            // Do not insert through a different vessel part in the foreground.
            foreach (var hit in Physics.RaycastAll(worldRay, closest))
            {
                var owner = hit.collider?.GetComponentInParent<Part>();
                if (owner != null && owner != part && EditorLogic.fetch != null &&
                    EditorLogic.fetch.ship != null && EditorLogic.fetch.ship.parts.Contains(owner))
                {
                    error = "Another part is in front of the selected surface";
                    return false;
                }
            }
            if (snapEdge || !ProceduralMeshBuilder.Interior(hitWeights))
            {
                // Snap on the frontmost rendered triangle only. Ring-cut edges
                // are real triangle edges, so the same operation covers them.
                var live = picked.currentVertices ?? picked.instance.vertices;
                var worldHit = worldRay.GetPoint(closest);
                int edge = -1;
                float fraction = 0f, best = float.PositiveInfinity;
                for (int k = 0; k < 3; ++k)
                {
                    var a = picked.transform.TransformPoint(live[pickedTriangle[k]]);
                    var b = picked.transform.TransformPoint(live[pickedTriangle[(k + 1) % 3]]);
                    var d = b - a;
                    if (d.sqrMagnitude <= 1e-20f)
                    {
                        continue;
                    }

                    float u = Mathf.Clamp01(Vector3.Dot(worldHit - a, d) / d.sqrMagnitude);
                    var q = a + d * u;
                    float distance = (q - worldHit).sqrMagnitude;
                    if (camera != null)
                    {
                        var screen = camera.WorldToScreenPoint(q) - camera.WorldToScreenPoint(worldHit);
                        distance = screen.x * screen.x + screen.y * screen.y;
                    }
                    if (distance < best)
                    {
                        best = distance;
                        edge = k;
                        fraction = u;
                    }
                }
                if (edge < 0 || (snapEdge && camera != null && best > 14f * 14f))
                {
                    error = "Click within 14 pixels of a visible edge or ring";
                    return false;
                }
                if (fraction <= ProceduralMeshBuilder.InteriorWeight || fraction >= 1f - ProceduralMeshBuilder.InteriorWeight)
                {
                    error = "Click between existing vertices, not on an endpoint";
                    return false;
                }
                vertex.Anchor = Vector3.Lerp(picked.vertices[pickedTriangle[edge]],
                    picked.vertices[pickedTriangle[(edge + 1) % 3]], fraction);
            }
            error = "";
            return true;
        }

        internal bool TryGetProceduralVertexWorld(int editIndex, out Vector3 world, out Transform meshTransform)
        {
            world = Vector3.zero;
            meshTransform = null;
            foreach (var r in meshes)
            {
                if (!Visible(r))
                {
                    continue;
                }

                foreach (var binding in r.vertexBindings)
                {
                    if (binding.EditIndex == editIndex)
                    {
                        var live = r.currentVertices ?? r.instance.vertices;
                        if (binding.Index >= live.Length)
                        {
                            return false;
                        }

                        world = r.transform.TransformPoint(live[binding.Index]);
                        meshTransform = r.transform;
                        return true;
                    }
                }
            }
            return false;
        }

        // Reflect immutable anchors in the active part-local native bounds,
        // not the already displaced visual surface. Only active compatible
        // mesh objects participate; asymmetric geometry is never guessed.
        internal bool TryMirrorVertex(ProceduralVertex source, IList<ProceduralVertex> edits,
            int axis, out int existing, out ProceduralVertex mirror, out string error)
        {
            existing = -1;
            mirror = default(ProceduralVertex);
            error = "No matching surface across the selected mirror plane";
            if (axis < 0 || axis > 2)
            {
                return false;
            }

            MeshRecord owner = null;
            bool first = true;
            Vector3 lo = Vector3.zero, hi = Vector3.zero;
            foreach (var r in meshes)
            {
                if (!Visible(r))
                {
                    continue;
                }

                if (r.vertexMeshKey == source.MeshKey)
                {
                    owner = r;
                }

                var toPart = MeshToPart(r.transform);
                foreach (var v in r.nativeVertices)
                {
                    var p = toPart.MultiplyPoint3x4(v);
                    if (first)
                    {
                        lo = hi = p;
                        first = false;
                    }
                    else
                    {
                        lo = Vector3.Min(lo, p);
                        hi = Vector3.Max(hi, p);
                    }
                }
            }
            if (owner == null || first)
            {
                return false;
            }

            float tolerance = Mathf.Max(1e-6f, (hi - lo).magnitude * 0.00005f);
            var anchor = part.transform.InverseTransformPoint(owner.transform.TransformPoint(source.Anchor));
            var target = anchor;
            target[axis] = lo[axis] + hi[axis] - anchor[axis];
            // Center-plane anchors must bind to themselves, even when a
            // coincident separate mesh has another editable anchor.
            if ((target - anchor).sqrMagnitude <= tolerance * tolerance)
            {
                for (int i = 0; i < edits.Count; ++i)
                {
                    if (edits[i].MeshKey == source.MeshKey && edits[i].Submesh == source.Submesh &&
                        edits[i].Anchor.Equals(source.Anchor))
                    {
                        existing = i;
                        mirror = edits[i];
                        error = "";
                        return true;
                    }
                }
            }
            // Existing counterpart.
            float best = tolerance * tolerance;
            for (int i = 0; i < edits.Count; ++i)
            {
                foreach (var r in meshes)
                {
                    if (!Visible(r) || r.vertexMeshKey != edits[i].MeshKey ||
                        !ActiveFallbackCompatible(owner, r))
                    {
                        continue;
                    }

                    var q = part.transform.InverseTransformPoint(r.transform.TransformPoint(edits[i].Anchor));
                    float distance = (q - target).sqrMagnitude;
                    if (distance > best)
                    {
                        continue;
                    }

                    best = distance;
                    existing = i;
                    mirror = edits[i];
                }
            }

            if (existing >= 0)
            {
                error = "";
                return true;
            }
            // Find a point on a native triangle, even if its triangulation
            // differs from the source side. The usual replay path handles edges.
            MeshRecord match = null;
            int submesh = -1;
            var matchedAnchor = Vector3.zero;
            foreach (var r in meshes)
            {
                if (!Visible(r) || !ActiveFallbackCompatible(owner, r))
                {
                    continue;
                }

                var toPart = MeshToPart(r.transform);
                for (int sub = 0; sub < r.native.subMeshCount; ++sub)
                {
                    if (r.native.GetTopology(sub) != MeshTopology.Triangles)
                    {
                        continue;
                    }

                    int[] tris = r.native.GetTriangles(sub);
                    for (int j = 0; j + 2 < tris.Length; j += 3)
                    {
                        Vector3 a = r.nativeVertices[tris[j]], b = r.nativeVertices[tris[j + 1]], c = r.nativeVertices[tris[j + 2]];
                        Vector3 pa = toPart.MultiplyPoint3x4(a), pb = toPart.MultiplyPoint3x4(b), pc = toPart.MultiplyPoint3x4(c);
                        if (Vector3.Cross(pb - pa, pc - pa).sqrMagnitude <= 1e-20f)
                        {
                            continue;
                        }

                        var w = ProceduralSurfacePhysics.ClosestWeights(target, pa, pb, pc);
                        var q = pa * w.x + pb * w.y + pc * w.z;
                        float distance = (q - target).sqrMagnitude;
                        if (distance > best || (match != null && distance >= best))
                        {
                            continue;
                        }

                        best = distance;
                        match = r;
                        submesh = sub;
                        matchedAnchor = a * w.x + b * w.y + c * w.z;
                    }
                }
            }
            if (match == null)
            {
                return false;
            }

            var offset = part.transform.InverseTransformVector(owner.transform.TransformVector(source.Offset));
            offset[axis] = -offset[axis];
            mirror = new ProceduralVertex(match.vertexMeshKey, submesh, matchedAnchor,
                match.transform.InverseTransformVector(part.transform.TransformVector(offset)), source.InfluenceRadius);
            error = "";
            return true;
        }

        // The deformation is linear in stored offsets. Compute the response of
        // each selected handle to every selected edit, including hard binding
        // inheritance and overlapping soft fields, so the group moves rigidly.
        internal bool TryGetVertexGroupWeights(IList<int> selection, out double[] weights, IList<float> desired = null)
        {
            int n = selection.Count;
            weights = new double[n];
            if (n == 0 || (desired != null && desired.Count != n))
            {
                return false;
            }

            double[,] response = new double[n, n + 1];
            MeshRecord[] owners = new MeshRecord[n];
            int[] indices = new int[n];
            for (int i = 0; i < n; ++i)
            {
                if (selection[i] < 0 || selection[i] >= proceduralVertices.Count)
                {
                    return false;
                }

                foreach (var r in meshes)
                {
                    if (!Visible(r) || r.vertexBaselinePart == null)
                    {
                        continue;
                    }

                    foreach (var b in r.vertexBindings)
                    {
                        if (b.EditIndex == selection[i])
                        {
                            owners[i] = r;
                            indices[i] = b.Index;
                            break;
                        }
                    }

                    if (owners[i] != null)
                    {
                        break;
                    }
                }
                if (owners[i] == null)
                {
                    return false;
                }

                response[i, n] = desired == null ? 1d : desired[i];
            }
            for (int col = 0; col < n; ++col)
            {
                var r = owners[col];
                var edit = proceduralVertices[selection[col]];
                if (edit.InfluenceRadius > 0f)
                {
                    var anchor = r.vertexBaselinePart[indices[col]];
                    for (int row = 0; row < n; ++row)
                    {
                        if (owners[row] == r)
                        {
                            response[row, col] = row == col ? 1d :
                                ProceduralMeshBuilder.InfluenceWeight(
                                    (r.vertexBaselinePart[indices[row]] - anchor).magnitude,
                                    edit.InfluenceRadius);
                        }
                    }
                }
                else
                {
                    double[] inherited = new double[r.vertices.Length];
                    foreach (var b in r.vertexBindings)
                    {
                        inherited[b.Index] = inherited[b.A] * b.Weights.x +
                            inherited[b.B] * b.Weights.y + inherited[b.C] * b.Weights.z +
                            (b.EditIndex == selection[col] ? 1d : 0d);
                    }

                    for (int row = 0; row < n; ++row)
                    {
                        if (owners[row] == r)
                        {
                            response[row, col] = inherited[indices[row]];
                        }
                    }
                }
            }
            return TrySolveVertexGroup(response, weights);
        }

        // Partial-pivot elimination. Reject ambiguous/ill-conditioned groups
        // rather than committing huge compensating offsets to a craft.
        internal static bool TrySolveVertexGroup(double[,] response, double[] weights)
        {
            int n = weights.Length;
            for (int col = 0; col < n; ++col)
            {
                int pivot = col;
                for (int row = col + 1; row < n; ++row)
                {
                    if (Math.Abs(response[row, col]) > Math.Abs(response[pivot, col]))
                    {
                        pivot = row;
                    }
                }

                double divisor = response[pivot, col];
                if (double.IsNaN(divisor) || double.IsInfinity(divisor) || Math.Abs(divisor) < 1e-7d)
                {
                    return false;
                }

                for (int j = col; j <= n; ++j)
                {
                    double temp = response[col, j];
                    response[col, j] = response[pivot, j];
                    response[pivot, j] = temp;
                }
                for (int j = col; j <= n; ++j)
                {
                    response[col, j] /= divisor;
                }

                for (int row = 0; row < n; ++row)
                {
                    if (row == col)
                    {
                        continue;
                    }

                    double factor = response[row, col];
                    for (int j = col; j <= n; ++j)
                    {
                        response[row, j] -= factor * response[col, j];
                    }
                }
            }
            for (int i = 0; i < n; ++i)
            {
                double value = response[i, n];
                if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1000d)
                {
                    return false;
                }

                weights[i] = value;
            }
            return true;
        }

        private bool ValidateVertexTargets(IList<ProceduralVertex> edits, out string error)
        {
            error = "";
            if (edits == null || edits.Count > ProceduralMeshBuilder.MaxIndividualVertices)
            {
                error = "Invalid individual vertex count";
                return false;
            }
            foreach (var edit in edits)
            {
                if (string.IsNullOrEmpty(edit.MeshKey) || !ProceduralMeshBuilder.Finite(edit.Anchor) ||
                    !ProceduralMeshBuilder.Finite(edit.Offset) ||
                    !ProceduralMeshBuilder.ValidInfluenceRadius(edit.InfluenceRadius))
                {
                    error = "Invalid individual vertex data";
                    return false;
                }
                int matches = 0;
                foreach (var r in meshes)
                {
                    if (r.filter != null && r.vertexMeshKey == edit.MeshKey)
                    {
                        ++matches;
                    }
                }

                if (matches != 1)
                {
                    error = "The saved visual mesh is unavailable or ambiguous: " + edit.MeshKey +
                    "; matches=" + matches + "; captured=" + string.Join(", ", meshes.FindAll(r => r.filter != null).ConvertAll(r => r.vertexMeshKey).ToArray());
                    return false;
                }
            }
            return true;
        }

        private static bool HasVertexEdits(MeshRecord r, IList<ProceduralVertex> edits)
        {
            if (r.filter == null)
            {
                return false;
            }

            foreach (var edit in edits)
            {
                if (edit.MeshKey == r.vertexMeshKey)
                {
                    return true;
                }
            }

            return false;
        }

        private static readonly ProceduralRing[] NoRings = new ProceduralRing[0];

        private static bool NeutralRingProfile(IList<ProceduralRing> rings)
        {
            foreach (var ring in rings)
            {
                if (ring.Width != 1f || ring.Depth != 1f || ring.TiltX != 0f || ring.TiltZ != 0f)
                {
                    return false;
                }
            }

            return true;
        }

        // Moving an undeformed ring changes only visual topology. A stock
        // collider does not need a convex cut through a thin end-cap slice.
        // A non-neutral profile or individual vertex edits restores the full
        // collision topology and section-validation path.
        private static IList<ProceduralRing> MeshRings(MeshRecord r,
            IList<ProceduralRing> rings, IList<ProceduralVertex> edits)
        {
            return r.collider != null && edits.Count == 0 && NeutralRingProfile(rings) ? NoRings : rings;
        }

        internal bool CanSetProceduralRings(IList<ProceduralRing> requested, out string error)
        {
            return CanSetProceduralGeometry(requested, proceduralVertices, out error);
        }

        internal bool CanSetProceduralGeometry(IList<ProceduralRing> requested,
            IList<ProceduralVertex> edits, out string error)
        {
            error = "";
            if (!valid || !ProceduralMeshBuilder.Valid(requested))
            {
                error = "Unsupported mesh or cross-section parameters";
                return false;
            }
            if (!ValidateVertexTargets(edits, out error))
            {
                return false;
            }

            RecalculateBounds();
            foreach (var r in meshes)
            {
                if (r.transform == null || r.instance == null)
                {
                    continue;
                }

                var meshRings = MeshRings(r, requested, edits);
                if (meshRings.Count == 0 && !HasVertexEdits(r, edits))
                {
                    continue;
                }

                var toPart = MeshToPart(r.transform);
                var bounds = RingYRange(r);
                string key = TopologyKey(meshRings, toPart, bounds, r, edits);
                if (key == r.topologyKey)
                {
                    continue;
                }

                Mesh test;
                if (!ProceduralMeshBuilder.TryBuild(r.native, toPart, meshRings,
                    bounds.x, bounds.y, RawConvexBudget(r, meshRings),
                    out test, out error, r.vertexMeshKey, edits))
                {
                    return false;
                }

                if (test != null)
                {
                    UnityEngine.Object.Destroy(test);
                }
            }
            return true;
        }

        internal bool SetProceduralRings(IList<ProceduralRing> requested, out string error)
        {
            return SetProceduralGeometry(requested, proceduralVertices, out error);
        }

        // Validate/rebuild all meshes atomically before replacing any of them.
        internal bool SetProceduralGeometry(IList<ProceduralRing> requested,
            IList<ProceduralVertex> edits, out string error)
        {
            error = "";
            if (!valid)
            {
                error = Error;
                return false;
            }
            if (!ProceduralMeshBuilder.Valid(requested))
            {
                error = "Cross-section positions must be ordered, separated, and in range";
                return false;
            }
            if (!ValidateVertexTargets(edits, out error))
            {
                return false;
            }

            List<ProceduralRing> desired = new List<ProceduralRing>(requested);
            List<ProceduralVertex> desiredVertices = new List<ProceduralVertex>(edits);
            RecalculateBounds();
            if (!RebuildTopology(desired, false, out error, desiredVertices))
            {
                return false;
            }

            proceduralRings.Clear();
            proceduralRings.AddRange(desired);
            proceduralVertices.Clear();
            proceduralVertices.AddRange(desiredVertices);
            return true;
        }

        // Offsets and ring dimensions/tilt do not change topology. Include
        // anchor order/index because bindings refer to the complete edit list.
        private string TopologyKey(IList<ProceduralRing> rings, Matrix4x4 localToPart,
            Vector2 bounds, MeshRecord r, IList<ProceduralVertex> edits)
        {
            if (rings.Count == 0 && !HasVertexEdits(r, edits))
            {
                return "";
            }

            StringBuilder key = new System.Text.StringBuilder();
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            key.Append(bounds.x.ToString("R", culture));
            key.Append('|').Append(bounds.y.ToString("R", culture));
            for (int i = 0; i < 16; ++i)
            {
                key.Append('|').Append(localToPart[i].ToString("R", culture));
            }

            foreach (var ring in rings)
            {
                key.Append('|').Append(ring.Height.ToString("R", culture));
            }

            if (r.filter != null)
            {
                for (int i = 0; i < edits.Count; ++i)
                {
                    var e = edits[i];
                    if (e.MeshKey != r.vertexMeshKey)
                    {
                        continue;
                    }

                    key.Append("|V").Append(i).Append(':').Append(e.Submesh).Append(':')
                        .Append(e.Anchor.x.ToString("R", culture)).Append(':')
                        .Append(e.Anchor.y.ToString("R", culture)).Append(':')
                        .Append(e.Anchor.z.ToString("R", culture));
                }
            }

            return key.ToString();
        }

        private bool RebuildTopology(IList<ProceduralRing> rings, bool force,
            out string error, IList<ProceduralVertex> edits)
        {
            error = "";
            List<Mesh> replacements = new List<Mesh>();
            List<string> keys = new List<string>();
            List<List<ProceduralVertexBinding>> allBindings = new List<List<ProceduralVertexBinding>>();
            foreach (var r in meshes)
            {
                List<ProceduralVertexBinding> bindings = new List<ProceduralVertexBinding>();
                allBindings.Add(bindings);
                if (r.transform == null || r.instance == null)
                {
                    replacements.Add(null);
                    keys.Add("");
                    continue;
                }
                var toPart = MeshToPart(r.transform);
                var bounds = RingYRange(r);
                var meshRings = MeshRings(r, rings, edits);
                string key = TopologyKey(meshRings, toPart, bounds, r, edits);
                keys.Add(key);
                if (!force && key == r.topologyKey)
                {
                    replacements.Add(null);
                    continue;
                }
                Mesh prepared;
                if (key.Length != 0)
                {
                    if (!ProceduralMeshBuilder.TryBuild(r.native, toPart, meshRings,
                        bounds.x, bounds.y, RawConvexBudget(r, meshRings),
                        out prepared, out error, r.vertexMeshKey, edits, bindings))
                    {
                        foreach (var mesh in replacements)
                        {
                            if (mesh != null)
                            {
                                UnityEngine.Object.Destroy(mesh);
                            }
                        }

                        return false;
                    }
                }
                else
                {
                    prepared = UnityEngine.Object.Instantiate(r.native);
                }

                prepared.name = "PartSculptor face morph " + r.native.name;
                replacements.Add(prepared);
            }
            for (int i = 0; i < meshes.Count; ++i)
            {
                var replacement = replacements[i];
                if (replacement == null)
                {
                    continue;
                }

                var r = meshes[i];
                var previous = r.instance;
                r.instance = replacement;
                r.vertices = replacement.vertices;
                r.currentVertices = null;
                r.vertexBaselinePart = null;
                r.vertexBindings = allBindings[i];
                r.topologyKey = keys[i];
                if (r.filter != null)
                {
                    r.filter.sharedMesh = replacement;
                }
                // Do not cook undeformed subdivisions: ApplyPreparedSurface
                // installs the validated, deformed collision mesh(s).
                if (r.collider != null && !UseRingSections(r, MeshRings(r, rings, edits)))
                {
                    r.collider.sharedMesh = null;
                    r.collider.sharedMesh = replacement;
                }
                if (previous != null)
                {
                    UnityEngine.Object.Destroy(previous);
                }
            }
            return true;
        }

        // Called after PartSculptor resets native attach-node positions on an
        // ordinary X/Y/Z edit. Never capture already-morphed nodes as baseline.
        internal void RebaseNodes()
        {
            nodes.Clear();
            if (part == null)
            {
                return;
            }

            foreach (var n in part.attachNodes)
            {
                if (n != null)
                {
                    nodes[n] = new NodeRecord
                    {
                        position = n.position,
                        originalPosition = n.originalPosition,
                        orientation = n.orientation,
                        size = n.size
                    };
                }
            }

            if (part.srfAttachNode != null)
            {
                var n = part.srfAttachNode;
                nodes[n] = new NodeRecord
                {
                    position = n.position,
                    originalPosition = n.originalPosition,
                    orientation = n.orientation
                };
            }
        }

        // Use the native (pre-morph) node pose and the undistorted native
        // mesh bounds. Neither the node label nor its CURRENT tilted normal
        // reliably identifies the parent/child end of a morphed part.
        internal bool TryGetEndFace(AttachNode node, out int face)
        {
            face = -1;
            NodeRecord native;
            if (!valid || node == null || !nodes.TryGetValue(node, out native))
            {
                return false;
            }

            float magnitude = native.orientation.magnitude;
            if (magnitude < 0.01f ||
                Mathf.Abs(native.orientation.y) / magnitude < 0.65f)
            {
                return false; // Not an axial/stack end face.
            }

            face = native.orientation.y > 0f ? 1 : 0;
            float endY = face == 0 ? min.y : max.y;
            if (Mathf.Abs(native.position.y - endY) >
                (max.y - min.y) * 0.20f)
            {
                face = -1;
                return false; // Recessed/side/inset connection.
            }
            return true;
        }

        internal bool TryGetNativeNodePosition(AttachNode node,
            out Vector3 nativePosition)
        {
            NodeRecord native;
            if (valid && node != null && nodes.TryGetValue(node, out native))
            {
                nativePosition = native.position;
                return true;
            }
            nativePosition = Vector3.zero;
            return false;
        }

        internal Vector3 Corner(int face, int corner, MorphFace bottom, MorphFace top)
        {
            Vector3 point = new Vector3((corner & 1) == 0 ? min.x : max.x,
                face == 0 ? min.y : max.y,
                (corner & 2) == 0 ? min.z : max.z);
            return FaceMorphMath.Transform(point, min, max, bottom, top);
        }

        private sealed class PreparedSurface
        {
            internal MeshRecord Record;
            internal ProceduralSurfacePhysics Surface;
            internal List<ProceduralVertexBinding> Bindings;
            internal Vector3[] LocalVertices;
            internal ProceduralConvexHull CookedCollision;
            internal List<ProceduralConvexHull> RingSections;
            internal double RingBaselineVolume, RingEditedVolume;
            internal ProceduralConvexHull GeneratedCollision;
            internal double GeneratedBaselineVolume;
            internal bool CollisionBaselineChecked, CollisionBaselineUsable;
        }

        private Vector3 ApplyRingProfile(Vector3 p, ProceduralProfileSample profile)
        {
            float centerX = (min.x + max.x) * 0.5f, centerZ = (min.z + max.z) * 0.5f;
            float centeredX = (p.x - centerX) * profile.Width;
            float centeredZ = (p.z - centerZ) * profile.Depth;
            p.x = centeredX + centerX;
            p.z = centeredZ + centerZ;
            p.y += centeredX * profile.TiltX + centeredZ * profile.TiltZ;
            return p;
        }

        private PreparedSurface PrepareSurface(MeshRecord r, Mesh topology, Vector3[] native,
            IList<ProceduralRing> rings, IList<ProceduralVertex> edits,
            List<ProceduralVertexBinding> bindings, MorphFace bottom, MorphFace top)
        {
            PreparedSurface result = new PreparedSurface
            {
                Record = r,
                Surface = new ProceduralSurfacePhysics(),
                Bindings = bindings,
                LocalVertices = new Vector3[native.Length]
            };
            var transformed = result.LocalVertices;
            Vector3[] baseline = new Vector3[native.Length];
            var bounds = RingYRange(r);
            var toPart = MeshToPart(r.transform);
            var fromPart = toPart.inverse;
            for (int i = 0; i < native.Length; ++i)
            {
                var p = toPart.MultiplyPoint3x4(native[i]);
                result.Surface.NativeY.Add(p.y);
                var profile = ProceduralMeshBuilder.Profile(p.y,
                    bounds.x, bounds.y, rings);
                p = ApplyRingProfile(p, profile);
                var newP = FaceMorphMath.Transform(p, min, max, bottom, top);
                baseline[i] = transformed[i] = fromPart.MultiplyPoint3x4(newP);
            }
            foreach (var binding in bindings)
            {
                var w = binding.Weights;
                baseline[binding.Index] = baseline[binding.A] * w.x +
                    baseline[binding.B] * w.y + baseline[binding.C] * w.z;
                transformed[binding.Index] = transformed[binding.A] * w.x +
                    transformed[binding.B] * w.y + transformed[binding.C] * w.z +
                    (edits[binding.EditIndex].InfluenceRadius <= 0f ?
                        edits[binding.EditIndex].Offset : Vector3.zero);
            }
            // Add each soft edit once, using immutable ring/morph baseline
            // distances. Equal positions receive equal weights at UV seams.
            // Do not also interpolate its offset through later bindings.
            HashSet<int> softEdits = new HashSet<int>();
            foreach (var binding in bindings)
            {
                if (!softEdits.Add(binding.EditIndex))
                {
                    continue;
                }

                var edit = edits[binding.EditIndex];
                if (edit.InfluenceRadius <= 0f || edit.Offset.sqrMagnitude == 0f)
                {
                    continue;
                }

                var anchor = toPart.MultiplyPoint3x4(baseline[binding.Index]);
                for (int i = 0; i < native.Length; ++i)
                {
                    float distance = (toPart.MultiplyPoint3x4(baseline[i]) - anchor).magnitude;
                    float weight = i == binding.Index ? 1f :
                        ProceduralMeshBuilder.InfluenceWeight(distance, edit.InfluenceRadius);
                    transformed[i] += edit.Offset * weight;
                }
            }
            for (int i = 0; i < native.Length; ++i)
            {
                result.Surface.Base.Add(toPart.MultiplyPoint3x4(baseline[i]));
                result.Surface.Edited.Add(toPart.MultiplyPoint3x4(transformed[i]));
            }
            for (int sub = 0; sub < topology.subMeshCount; ++sub)
            {
                result.Surface.Triangles.AddRange(topology.GetTriangles(sub));
            }

            return result;
        }

        // First use the original compatibility rule, but do not transfer
        // edits between active and inactive objects, even for equal names.
        private static bool CompatibleSurfaces(MeshRecord visual, MeshRecord collision)
        {
            return visual.transform.gameObject.activeInHierarchy == collision.transform.gameObject.activeInHierarchy && (visual.b9VariantTransform == null || collision.b9VariantTransform == null ||
                visual.b9VariantTransform == collision.b9VariantTransform);
        }

        // Different literal B9 transform names need not mean different
        // subtypes. Reject pairs which a common switch never selects together.
        // Inactive alternatives may share physics only under the strict rule.
        private bool ActiveFallbackCompatible(MeshRecord visual, MeshRecord collision)
        {
            if (!visual.transform.gameObject.activeInHierarchy ||
                !collision.transform.gameObject.activeInHierarchy)
            {
                return false;
            }

            string a = visual.b9VariantTransform, b = collision.b9VariantTransform;
            if (a == null || b == null || a == b)
            {
                return true;
            }

            foreach (var module in b9SubtypeSelectors)
            {
                bool hasA = false, hasB = false, together = false;
                foreach (var subtype in module)
                {
                    bool sa = subtype.Contains(a), sb = subtype.Contains(b);
                    hasA |= sa;
                    hasB |= sb;
                    together |= sa && sb;
                }
                if (hasA && hasB && !together)
                {
                    return false;
                }
            }
            // Separate independent switches are safe only while both are active.
            return true;
        }

        private static bool EligibleCollider(MeshRecord r)
        {
            // Primitive proxies are disabled at identity; the native primitive
            // is their effective collider. Do not mistake that for a disabled
            // collision surface. Never enable a disabled native collider.
            return r.collider != null && !IsAuxiliaryCollision(r.transform) &&
                (!r.collider.isTrigger || r.bodyMeshCollider) && r.originalEnabled &&
                (r.collider.enabled || (r.primitive != null && r.primitive.enabled));
        }

        private static string CollisionPath(Transform t)
        {
            List<string> names = new List<string>();
            for (; t != null; t = t.parent)
            {
                names.Add(t.name);
            }

            names.Reverse();
            return string.Join("/", names.ToArray());
        }

        private string CollisionLabel(MeshRecord r)
        {
            return CollisionPath(r.transform) + " mesh=" + r.native.name +
                " variant=" + (r.b9VariantTransform ?? "shared") +
                " active=" + r.transform.gameObject.activeInHierarchy +
                (r.collider != null ? " trigger=" + r.collider.isTrigger +
                    " modelBody=" + r.bodyMeshCollider : "");
        }

        // Include unregistered colliders, not just the candidates that made
        // it into meshes. This is essential when the actual problem is a
        // disabled, trigger-only, meshless, or otherwise skipped collider.
        private void LogCollisionInventory(string reason, bool warning = true)
        {
            if (part == null)
            {
                return;
            }

            string summary = "PG collision fallback: " + part.name + ": " + reason;
            if (warning)
            {
                ScaleDebug.RestoreWarning(summary);
            }
            else
            {
                ScaleDebug.Write(summary);
            }

            foreach (var c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part)
                {
                    continue;
                }

                MeshCollider mc = c as MeshCollider;
                bool registered = meshes.Exists(r => r.collider == c || r.primitive == c);
                string state = IsGeneratedVertexCollider(mc) ? "generated fallback (not native candidate)" :
                    registered ? (IsAuxiliaryCollision(c.transform) ? "registered auxiliary (not vertex candidate)" :
                        mc != null && mc.isTrigger ? "registered model-body trigger" : "registered") :
                    c.isTrigger ? "excluded trigger" :
                    !c.enabled ? "excluded disabled" : mc != null && mc.sharedMesh == null ?
                    "excluded missing mesh" : "unregistered/unsupported";
                string entry = "PG collision inventory: " + CollisionPath(c.transform) +
                    " type=" + c.GetType().Name + " active=" + c.gameObject.activeInHierarchy +
                    " enabled=" + c.enabled + " trigger=" + c.isTrigger + " " + state +
                    (mc != null && mc.sharedMesh != null ? " mesh=" + mc.sharedMesh.name : "");
                if (warning)
                {
                    ScaleDebug.RestoreWarning(entry);
                }
                else
                {
                    ScaleDebug.Write(entry);
                }
            }
        }

        private static bool UsableCollisionBaseline(PreparedSurface shape)
        {
            if (!shape.CollisionBaselineChecked)
            {
                shape.CollisionBaselineChecked = true;
                if (!shape.Record.collider.convex)
                {
                    shape.CollisionBaselineUsable = true;
                }
                else
                {
                    ProceduralConvexHull low, high;
                    shape.CollisionBaselineUsable = ProceduralConvexHull.TryPair(
                        shape.Surface.Base, shape.Surface.Base, out low, out high);
                }
            }
            return shape.CollisionBaselineUsable;
        }

        private bool TrySelectCollision(List<PreparedSurface> surfaces, PreparedSurface visual,
            Vector3 anchor, out PreparedSurface nearest, out ProceduralSurfacePhysics.Hit best,
            out string report)
        {
            nearest = null;
            best = new ProceduralSurfacePhysics.Hit { Triangle = -1, DistanceSquared = float.PositiveInfinity };
            List<string> notes = new List<string>();
            // Rank strict compatibility first, then other currently active
            // colliders in compatible B9 groups. Distance breaks ties in each tier.
            for (int tier = 0; tier < 2; ++tier)
            {
                foreach (var collision in surfaces)
                {
                    var r = collision.Record;
                    if (r.collider == null)
                    {
                        continue;
                    }

                    string why;
                    bool strict = CompatibleSurfaces(visual.Record, collision.Record);
                    bool fallback = ActiveFallbackCompatible(visual.Record, collision.Record);
                    ProceduralSurfacePhysics.Hit hit;
                    if (!EligibleCollider(r))
                    {
                        why = "disabled/interaction trigger/auxiliary";
                    }
                    else if (tier == 0 ? !strict : strict || !fallback)
                    {
                        why = !strict && !fallback ? "incompatible B9 variant or activation" : "other tier";
                    }
                    else if (!collision.Surface.TryClosest(anchor, out hit))
                    {
                        why = "no valid triangle";
                    }
                    else if (!UsableCollisionBaseline(collision))
                    {
                        why = "no closed convex baseline";
                    }
                    else
                    {
                        why = "candidate distance=" + Mathf.Sqrt(hit.DistanceSquared).ToString("G5");
                        if (hit.DistanceSquared < best.DistanceSquared)
                        {
                            nearest = collision;
                            best = hit;
                        }
                    }
                    notes.Add("tier " + tier + " " + CollisionLabel(r) + ": " + why);
                }
                if (nearest != null)
                {
                    report = string.Join("; ", notes.ToArray());
                    string message = "visual=" + CollisionLabel(visual.Record) +
                        " selected tier " + tier + " " + CollisionLabel(nearest.Record);
                    if (tier != 0)
                    {
                        LogCollisionInventory(message + "; " + report, false);
                    }
                    else
                    {
                        ScaleDebug.Write("PG collision fallback: " + part.name + ": " + message + "; " + report);
                    }

                    return true;
                }
            }
            report = notes.Count == 0 ? "no registered collision records" : string.Join("; ", notes.ToArray());
            return false;
        }

        private bool ClosestVisual(List<PreparedSurface> surfaces, MeshRecord collider,
            Vector3 point, out ProceduralSurfacePhysics.Hit best)
        {
            best = new ProceduralSurfacePhysics.Hit { Triangle = -1, DistanceSquared = float.PositiveInfinity };
            foreach (var shape in surfaces)
            {
                var r = shape.Record;
                if (r.filter == null || (collider != null ?
                    !(CompatibleSurfaces(r, collider) || ActiveFallbackCompatible(r, collider)) : !Visible(r)))
                {
                    continue;
                }

                ProceduralSurfacePhysics.Hit hit;
                if (shape.Surface.TryClosest(point, out hit) && hit.DistanceSquared < best.DistanceSquared)
                {
                    best = hit;
                }
            }
            return best.Triangle >= 0;
        }

        private bool PrepareVertexPhysics(List<PreparedSurface> surfaces,
            IList<ProceduralVertex> edits, IList<ProceduralRing> rings, out double volume, out string error)
        {
            volume = 1d;
            error = "";
            if (edits.Count == 0)
            {
                return NeutralRingProfile(rings) || PrepareRingCollisions(surfaces, rings, out error);
            }

            bool anyOffset = false;
            foreach (var edit in edits)
            {
                if (edit.Offset.sqrMagnitude > 1e-14f)
                {
                    anyOffset = true;
                    break;
                }
            }

            if (!anyOffset)
            {
                return PrepareRingCollisions(surfaces, rings, out error);
            }

            foreach (var shape in surfaces)
            {
                foreach (var point in shape.Surface.Edited)
                {
                    if (!ProceduralMeshBuilder.Finite(point))
                    {
                        error = "Invalid vertex after deformation";
                        return false;
                    }
                }
            }
            // Move existing collision vertices by interpolating the same
            // displacement field used by the visual surface.
            foreach (var collision in surfaces)
            {
                if (!EligibleCollider(collision.Record))
                {
                    continue;
                }

                for (int i = 0; i < collision.Surface.Base.Count; ++i)
                {
                    ProceduralSurfacePhysics.Hit hit;
                    if (ClosestVisual(surfaces, collision.Record, collision.Surface.Base[i], out hit) &&
                        hit.Delta.sqrMagnitude > 1e-14f && UsableCollisionBaseline(collision))
                    {
                        collision.Surface.Edited[i] += hit.Delta;
                    }
                }
            }
            // Coarse collision meshes may have no vertex inside a local edit.
            // Add a support point to the nearest compatible collider triangle.
            foreach (var visual in surfaces)
            {
                if (visual.Record.filter == null)
                {
                    continue;
                }

                HashSet<int> supportEdits = new HashSet<int>();
                foreach (var binding in visual.Bindings)
                {
                    if (!supportEdits.Add(binding.EditIndex))
                    {
                        continue;
                    }

                    var anchor = visual.Surface.Base[binding.Index];
                    var delta = visual.Surface.Edited[binding.Index] - anchor;
                    if (delta.sqrMagnitude <= 1e-14f)
                    {
                        continue;
                    }

                    PreparedSurface nearest;
                    ProceduralSurfacePhysics.Hit best;
                    string report;
                    if (!TrySelectCollision(surfaces, visual, anchor, out nearest, out best, out report))
                    {
                        // An inactive saved B9 edit must not change an active
                        // alternative's collider. Replay on subtype activation.
                        if (!visual.Record.transform.gameObject.activeInHierarchy)
                        {
                            ScaleDebug.Write("PG collision fallback deferred inactive visual: " + CollisionLabel(visual.Record));
                            continue;
                        }
                        if (!Settings.GenerateVertexCollisionFallback)
                        {
                            error = "No compatible collision surface for individual vertex: " +
                                (report == "no registered collision records" ? report : "all candidates rejected") +
                                "; see PG collision inventory in KSP.log (visual hull fallback disabled)";
                            LogCollisionInventory(CollisionLabel(visual.Record) + "; " + report);
                            return false;
                        }
                        if (visual.GeneratedCollision == null)
                        {
                            ProceduralConvexHull low, high;
                            if (!ProceduralConvexHull.TryPair(visual.Surface.Base, visual.Surface.Edited, out low, out high))
                            {
                                error = "No usable native collider; visual mesh cannot form a closed convex hull";
                                LogCollisionInventory(CollisionLabel(visual.Record) + "; " + report + "; " + error);
                                return false;
                            }
                            visual.GeneratedCollision = high;
                            visual.GeneratedBaselineVolume = low.Volume();
                            LogCollisionInventory("Using opt-in visual-derived convex hull for " +
                                CollisionLabel(visual.Record) + "; " + report);
                        }
                        continue;
                    }
                    if (!nearest.Surface.AddSupport(best, delta, nearest.Record.collider.convex, out error))
                    {
                        return false;
                    }
                }
            }
            if (!PrepareRingCollisions(surfaces, rings, out error))
            {
                return false;
            }

            double before = 0d, after = 0d;
            bool activeDisplacement = false;
            foreach (var shape in surfaces)
            {
                if (shape.GeneratedCollision != null)
                {
                    // Baseline and edited hulls use the same visual point set.
                    // Other native collision shells may overlap this approximation.
                    before += shape.GeneratedBaselineVolume;
                    after += shape.GeneratedCollision.Volume();
                    activeDisplacement = true;
                }
                if (!EligibleCollider(shape.Record))
                {
                    continue;
                }

                bool active = shape.Record.originalEnabled && shape.Record.transform.gameObject.activeInHierarchy;
                bool displaced = HasCollisionDisplacement(shape.Surface);
                if (!active && !displaced)
                {
                    continue;
                }

                foreach (var p in shape.Surface.Edited)
                {
                    if (!ProceduralMeshBuilder.Finite(p))
                    {
                        error = "Invalid collision vertex after deformation";
                        return false;
                    }
                }

                double lowVolume, highVolume;
                if (shape.RingSections != null)
                {
                    lowVolume = shape.RingBaselineVolume;
                    highVolume = shape.RingEditedVolume;
                }
                else if (shape.Record.collider.convex)
                {
                    ProceduralConvexHull low, high;
                    if (!ProceduralConvexHull.TryPair(shape.Surface.Base, shape.Surface.Edited, out low, out high))
                    {
                        // A flat/degenerate untouched auxiliary collider need
                        // not block edits to another solid collider.
                        if (!displaced)
                        {
                            continue;
                        }

                        error = "Cannot build a closed convex collision hull for " + shape.Record.native.name;
                        return false;
                    }
                    lowVolume = low.Volume();
                    highVolume = high.Volume();
                    if (displaced)
                    {
                        shape.CookedCollision = high;
                    }
                }
                else
                {
                    lowVolume = shape.Surface.Volume(false);
                    highVolume = shape.Surface.Volume(true);
                }
                if (!active)
                {
                    continue;
                }

                activeDisplacement |= displaced;
                before += lowVolume;
                after += highVolume;
            }
            if (!activeDisplacement)
            {
                return true;
            }

            if (!(before > 1e-12d) || !(after > before * 1e-6d) ||
                double.IsInfinity(after) || double.IsInfinity(before))
            {
                error = "Cannot calculate a positive enclosed collision volume";
                return false;
            }
            volume = after / before;
            return true;
        }

        private static bool UseRingSections(MeshRecord r, IList<ProceduralRing> rings)
        {
            return rings != null && rings.Count != 0 && r.collider != null &&
                r.collider.convex && r.originalEnabled && !IsAuxiliaryCollision(r.transform);
        }

        private static bool RawConvexBudget(MeshRecord r, IList<ProceduralRing> rings)
        {
            return r.collider != null && r.collider.convex && !UseRingSections(r, rings);
        }

        // The refined topology contains intersections at every native ring
        // plane. Make a closed convex hull for each band, sharing boundary
        // points with the neighboring band. One hull for the whole part would
        // bridge the narrow middle above a widened bottom ring.
        private bool PrepareRingCollisions(List<PreparedSurface> surfaces,
            IList<ProceduralRing> rings, out string error)
        {
            error = "";
            // Only interior rings divide a body collider into bands. Endpoint
            // rings change the existing cap, not the number of solid bands.
            List<ProceduralRing> cuts = new List<ProceduralRing>();
            foreach (var ring in rings)
            {
                if (ring.Height > 0f && ring.Height < 1f)
                {
                    cuts.Add(ring);
                }
            }

            foreach (var shape in surfaces)
            {
                if (!UseRingSections(shape.Record, rings))
                {
                    continue;
                }

                if (shape.Surface.NativeY.Count != shape.Surface.Base.Count ||
                    shape.Surface.Base.Count != shape.Surface.Edited.Count)
                {
                    error = "Incomplete ring collision point mapping";
                    return false;
                }
                var range = RingYRange(shape.Record);
                List<ProceduralConvexHull> sections = new List<ProceduralConvexHull>();
                float epsilon = Mathf.Max(2e-6f, (range.y - range.x) * 1e-6f);
                for (int band = 0; band <= cuts.Count; ++band)
                {
                    // Include any native collider overhang beyond visual bounds.
                    float lo = band == 0 ? float.NegativeInfinity :
                        Mathf.Lerp(range.x, range.y, cuts[band - 1].Height);
                    float hi = band == cuts.Count ? float.PositiveInfinity :
                        Mathf.Lerp(range.x, range.y, cuts[band].Height);
                    List<Vector3> before = new List<Vector3>();
                    List<Vector3> after = new List<Vector3>();
                    float lowY = float.PositiveInfinity, highY = float.NegativeInfinity;
                    for (int i = 0; i < shape.Surface.NativeY.Count; ++i)
                    {
                        float y = shape.Surface.NativeY[i];
                        if (y < lo - epsilon || y > hi + epsilon)
                        {
                            continue;
                        }

                        before.Add(shape.Surface.Base[i]);
                        after.Add(shape.Surface.Edited[i]);
                        lowY = Mathf.Min(lowY, y);
                        highY = Mathf.Max(highY, y);
                    }
                    // A collider can occupy only part of the overall height.
                    // A boundary-only slice has no solid interior of its own.
                    if (highY - lowY <= epsilon || before.Count == 0)
                    {
                        continue;
                    }

                    ProceduralConvexHull original, edited;
                    if (!ProceduralConvexHull.TryPair(before, after, out original, out edited, true))
                    {
                        error = "Cannot build convex ring collision section " + (band + 1) +
                            " for " + CollisionLabel(shape.Record) + "; native Y=" +
                            lowY.ToString("G6") + ".." + highY.ToString("G6") +
                            "; points=" + before.Count;
                        ScaleDebug.RestoreWarning("PG ring collision rejected: " + part.name + ": " + error);
                        return false;
                    }
                    sections.Add(edited);
                    shape.RingBaselineVolume += original.Volume();
                    shape.RingEditedVolume += edited.Volume();
                }
                if (sections.Count == 0)
                {
                    error = "No solid ring collision sections for " + shape.Record.native.name;
                    return false;
                }
                shape.RingSections = sections;
            }
            return true;
        }

        // Dry-run the exact same deformation used at commit, including all
        // prospective collision subdivisions. No live meshes are mutated.
        internal bool TryEvaluateVertexVolume(IList<ProceduralRing> rings,
            IList<ProceduralVertex> edits, MorphFace bottom, MorphFace top,
            out double volume, out string error)
        {
            volume = 1d;
            error = "";
            if (edits.Count == 0 && rings.Count == 0)
            {
                return true;
            }

            if (!valid || !ValidateVertexTargets(edits, out error))
            {
                return false;
            }

            RecalculateBounds();
            List<PreparedSurface> surfaces = new List<PreparedSurface>();
            foreach (var r in meshes)
            {
                if (r.transform == null || r.instance == null)
                {
                    continue;
                }

                Mesh temporary = null;
                var topology = r.native;
                List<ProceduralVertexBinding> bindings = new List<ProceduralVertexBinding>();
                var meshRings = MeshRings(r, rings, edits);
                if (meshRings.Count != 0 || HasVertexEdits(r, edits))
                {
                    var toPart = MeshToPart(r.transform);
                    var bounds = RingYRange(r);
                    if (!ProceduralMeshBuilder.TryBuild(r.native, toPart, meshRings, bounds.x, bounds.y,
                        RawConvexBudget(r, meshRings), out temporary, out error,
                        r.vertexMeshKey, edits, bindings))
                    {
                        return false;
                    }

                    topology = temporary;
                }
                try
                {
                    surfaces.Add(PrepareSurface(r, topology, topology.vertices, rings, edits, bindings, bottom, top));
                }
                finally
                {
                    if (temporary != null)
                    {
                        UnityEngine.Object.Destroy(temporary);
                    }
                }
            }
            return PrepareVertexPhysics(surfaces, edits, rings, out volume, out error);
        }

        private void MoveNodeWithVertices(List<PreparedSurface> surfaces, AttachNode node)
        {
            ProceduralSurfacePhysics.Hit hit;
            if (ClosestVisual(surfaces, null, node.position, out hit))
            {
                node.position += hit.Delta;
                if (hit.BeforeNormal.sqrMagnitude > 1e-12f && hit.AfterNormal.sqrMagnitude > 1e-12f)
                {
                    node.orientation = Quaternion.FromToRotation(hit.BeforeNormal, hit.AfterNormal) * node.orientation;
                }
            }
            if (ClosestVisual(surfaces, null, node.originalPosition, out hit))
            {
                node.originalPosition += hit.Delta;
            }
        }

        private static bool HasCollisionDisplacement(ProceduralSurfacePhysics surface)
        {
            for (int i = 0; i < surface.Base.Count; ++i)
            {
                if ((surface.Edited[i] - surface.Base[i]).sqrMagnitude > 1e-14f)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RemoveGeneratedCollision(MeshRecord r)
        {
            if (r.generatedCollider != null)
            {
                r.generatedCollider.enabled = false;
                r.generatedCollider.sharedMesh = null;
                UnityEngine.Object.Destroy(r.generatedCollider);
                r.generatedCollider = null;
            }
            if (r.generatedMesh != null)
            {
                UnityEngine.Object.Destroy(r.generatedMesh);
            }

            r.generatedMesh = null;
        }

        private void ApplyGeneratedCollision(PreparedSurface shape)
        {
            var r = shape.Record;
            if (shape.GeneratedCollision == null)
            {
                RemoveGeneratedCollision(r);
                return;
            }
            // Only called after all dry-run physics and volume checks passed.
            // Attach to the visual object's existing transform: B9 activation
            // naturally controls it, and no sibling indexes change.
            Mesh mesh = new Mesh { name = GeneratedColliderPrefix + r.native.name };
            var fromPart = MeshToPart(r.transform).inverse;
            List<Vector3> vertices = new List<Vector3>();
            foreach (var p in shape.GeneratedCollision.Vertices)
            {
                vertices.Add(fromPart.MultiplyPoint3x4(p));
            }

            mesh.SetVertices(vertices);
            mesh.SetTriangles(shape.GeneratedCollision.Triangles, 0);
            mesh.RecalculateBounds();
            if (r.generatedCollider == null)
            {
                r.generatedCollider = r.transform.gameObject.AddComponent<MeshCollider>();
                r.generatedCollider.enabled = false;
                r.generatedCollider.sharedMesh = null;
                r.generatedCollider.convex = true;
                r.generatedCollider.isTrigger = false;
            }
            var previous = r.generatedMesh;
            r.generatedCollider.sharedMesh = null;
            r.generatedCollider.sharedMesh = mesh;
            r.generatedMesh = mesh;
            r.generatedCollider.enabled = true;
            if (previous != null)
            {
                UnityEngine.Object.Destroy(previous);
            }
        }

        private static void RemoveRingColliders(MeshRecord r, int keep = 0)
        {
            for (int i = r.ringColliders.Count - 1; i >= keep; --i)
            {
                var c = r.ringColliders[i];
                r.ringColliders.RemoveAt(i);
                if (c == null)
                {
                    continue;
                }

                var old = c.sharedMesh;
                c.enabled = false;
                c.sharedMesh = null;
                DestroyRingColliderObject(c);
                if (old != null)
                {
                    UnityEngine.Object.Destroy(old);
                }
            }
        }

        private Mesh RingCollisionMesh(MeshRecord r, ProceduralConvexHull hull, string name)
        {
            var fromPart = MeshToPart(r.transform).inverse;
            List<Vector3> points = new List<Vector3>(hull.Vertices.Count);
            foreach (var point in hull.Vertices)
            {
                points.Add(fromPart.MultiplyPoint3x4(point));
            }

            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(points);
            mesh.SetTriangles(hull.Triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void ApplyRingColliders(PreparedSurface shape)
        {
            var r = shape.Record;
            var sections = shape.RingSections;
            if (ScaleDebug.Enabled)
            {
                ScaleDebug.Write("PG ring collision: " + part.name + ": " + CollisionLabel(r) +
                    "; rings=" + proceduralRings.Count + "; sections=" + sections.Count);
            }

            if (r.ringColliders.Exists(c => c == null))
            {
                RemoveRingColliders(r);
            }

            RemoveRingColliders(r, sections.Count - 1);
            r.vertexCollider = RingCollisionMesh(r, sections[0],
                MorphMeshPrefix + r.native.name + " ring collision");
            for (int i = 1; i < sections.Count; ++i)
            {
                MeshCollider c;
                if (i - 1 == r.ringColliders.Count)
                {
                    // One collider per GameObject. Stock model/attachment
                    // queries can resolve a collider through its transform.
                    // Keep the native collider as the first band, but do not
                    // hide the remaining bands behind that same component lookup.
                    GameObject sectionObject = new GameObject(RingColliderObjectPrefix + (i + 1));
                    sectionObject.transform.SetParent(r.transform, false);
                    sectionObject.transform.localPosition = Vector3.zero;
                    sectionObject.transform.localRotation = Quaternion.identity;
                    sectionObject.transform.localScale = Vector3.one;
                    sectionObject.layer = r.collider.gameObject.layer;
                    sectionObject.tag = r.collider.gameObject.tag;
                    c = sectionObject.AddComponent<MeshCollider>();
                    c.enabled = false;
                    r.ringColliders.Add(c);
                }
                else
                {
                    c = r.ringColliders[i - 1];
                }

                var previous = c.sharedMesh;
                c.sharedMesh = null;
                c.convex = true;
                c.isTrigger = r.collider.isTrigger;
                c.sharedMaterial = r.collider.sharedMaterial;
                c.contactOffset = r.collider.contactOffset;
                c.sharedMesh = RingCollisionMesh(r, sections[i], RingColliderPrefix + r.native.name);
                // Enabled state is synchronized after the primary is installed.
                if (previous != null)
                {
                    UnityEngine.Object.Destroy(previous);
                }
            }
        }

        // KSP can toggle body colliders (including editor trigger mode) later.
        // Extra components must follow the original, not force their own state.
        internal void SyncRingColliderStates()
        {
            foreach (var r in meshes)
            {
                foreach (var c in r.ringColliders)
                {
                    if (c == null || r.collider == null)
                    {
                        continue;
                    }
                    // KSP changes layers and tags when picking up or placing
                    // parts. The extra children must follow the native collider.
                    if (c.gameObject.layer != r.collider.gameObject.layer)
                    {
                        c.gameObject.layer = r.collider.gameObject.layer;
                    }

                    if (c.gameObject.tag != r.collider.gameObject.tag)
                    {
                        c.gameObject.tag = r.collider.gameObject.tag;
                    }

                    if (c.isTrigger != r.collider.isTrigger)
                    {
                        c.isTrigger = r.collider.isTrigger;
                    }

                    if (c.enabled != r.collider.enabled)
                    {
                        c.enabled = r.collider.enabled;
                    }
                }
            }
        }

        private void LogRingColliderBounds()
        {
            if (!ScaleDebug.Enabled || !meshes.Exists(r => r.ringColliders.Count != 0))
            {
                return;
            }
            // Do not make stock populate its collider cache during flight startup.
            var stock = HighLogic.LoadedSceneIsEditor ? part.GetPartColliders() : null;
            foreach (var r in meshes)
            {
                if (r.ringColliders.Count == 0)
                {
                    continue;
                }

                LogRingColliderBounds(r.collider, stock, 1);
                for (int i = 0; i < r.ringColliders.Count; ++i)
                {
                    LogRingColliderBounds(r.ringColliders[i], stock, i + 2);
                }
            }
        }

        private void LogRingColliderBounds(MeshCollider c, Collider[] stock, int section)
        {
            if (c == null || c.sharedMesh == null)
            {
                return;
            }

            Vector3 lo = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 hi = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            var toPart = MeshToPart(c.transform);
            foreach (var v in c.sharedMesh.vertices)
            {
                var p = toPart.MultiplyPoint3x4(v);
                lo = Vector3.Min(lo, p);
                hi = Vector3.Max(hi, p);
            }
            ScaleDebug.Write("PG ring section bounds: " + part.name + "; section=" + section +
                "; path=" + CollisionPath(c.transform) + "; partMin=" + lo.ToString("F5") +
                "; partMax=" + hi.ToString("F5") + "; physicsBounds=" + c.bounds +
                "; enabled=" + c.enabled + "; active=" + c.gameObject.activeInHierarchy +
                "; trigger=" + c.isTrigger + "; layer=" + c.gameObject.layer +
                "; stockListed=" + (stock == null ? "not queried" :
                    (Array.IndexOf(stock, (Collider)c) >= 0).ToString()));
        }

        private void ApplyPreparedSurface(PreparedSurface shape, bool identity, bool individual)
        {
            var r = shape.Record;
            // Visual geometry keeps the original submeshes and attributes.
            r.currentVertices = r.filter != null ? shape.LocalVertices : null;
            r.vertexBaselinePart = r.filter != null ? shape.Surface.Base.ToArray() : null;
            r.instance.vertices = shape.LocalVertices;
            r.instance.RecalculateNormals();
            r.instance.RecalculateBounds();
            if (r.filter != null)
            {
                // Topology may be unchanged even if stock replaced the mesh.
                if (r.filter.sharedMesh != r.instance)
                {
                    r.filter.sharedMesh = r.instance;
                }

                ApplyGeneratedCollision(shape);
            }
            if (r.collider == null)
            {
                return;
            }

            var previous = r.vertexCollider;
            r.vertexCollider = null;
            if (shape.RingSections != null)
            {
                ApplyRingColliders(shape);
            }
            else
            {
                RemoveRingColliders(r);
            }

            if (shape.RingSections == null && individual && (shape.Surface.Base.Count != shape.LocalVertices.Length ||
                HasCollisionDisplacement(shape.Surface)))
            {
                var fromPart = MeshToPart(r.transform).inverse;
                IList<Vector3> collisionPoints = shape.CookedCollision != null ?
                    shape.CookedCollision.Vertices : shape.Surface.Edited;
                var collisionTriangles = shape.CookedCollision != null ?
                    shape.CookedCollision.Triangles : shape.Surface.Triangles;
                List<Vector3> vertices = new List<Vector3>(collisionPoints.Count);
                foreach (var point in collisionPoints)
                {
                    vertices.Add(fromPart.MultiplyPoint3x4(point));
                }

                Mesh mesh = new Mesh
                {
                    name = MorphMeshPrefix + r.native.name + " vertex collision"
                };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(collisionTriangles, 0);
                mesh.RecalculateBounds();
                r.vertexCollider = mesh;
            }
            identity = identity && r.vertexCollider == null;
            if (r.primitive != null)
            {
                r.collider.enabled = false;
                r.primitive.enabled = identity && r.originalEnabled;
                r.primitiveProxyActive = !identity && r.originalEnabled;
            }
            r.collider.sharedMesh = null;
            r.collider.sharedMesh = r.vertexCollider ?? r.instance;
            if (r.primitive != null)
            {
                r.collider.enabled = !identity && r.originalEnabled;
            }

            if (previous != null)
            {
                UnityEngine.Object.Destroy(previous);
            }
        }

        // A surface attachment has no corresponding parent AttachNode. Map
        // its contact point through the immutable mesh-local coordinates so
        // even a ring insertion/removal or vertex subdivision can change the
        // triangle indices without losing the attachment's location.
        internal sealed class SurfaceAttachmentMotion
        {
            internal Part Child;
            internal MeshFilter Filter;
            internal Vector3 NativePoint, BeforeSurface;
        }

        private bool IsSurfaceChild(Part child)
        {
            if (child == null || child.parent != part || child.srfAttachNode == null ||
                child.srfAttachNode.attachedPart != part)
            {
                return false;
            }
            // Do not also translate a child that is being moved by a stack node.
            foreach (var node in part.attachNodes)
            {
                if (node != null && node.attachedPart == child)
                {
                    return false;
                }
            }

            return true;
        }

        // Capture both sides of the mapping from one consistent topology.
        // The old surface uses the rendered vertices, never the convex hull.
        // The native side is in mesh-local space, independent of model scale.
        private ProceduralSurfacePhysics AttachmentSurface(MeshRecord r, bool before)
        {
            if (!Visible(r) || r.filter.sharedMesh != r.instance || r.vertices == null)
            {
                return null;
            }

            var live = r.instance.vertices;
            if (live.Length != r.vertices.Length)
            {
                return null;
            }

            var toPart = MeshToPart(r.transform);
            ProceduralSurfacePhysics surface = new ProceduralSurfacePhysics();
            for (int i = 0; i < live.Length; ++i)
            {
                var p = toPart.MultiplyPoint3x4(live[i]);
                surface.Base.Add(before ? p : r.vertices[i]);
                surface.Edited.Add(before ? r.vertices[i] : p);
            }
            for (int sub = 0; sub < r.instance.subMeshCount; ++sub)
            {
                surface.Triangles.AddRange(r.instance.GetTriangles(sub));
            }

            return surface;
        }

        internal List<SurfaceAttachmentMotion> CaptureSurfaceAttachments(Part stationaryChild = null)
        {
            List<SurfaceAttachmentMotion> motions = new List<SurfaceAttachmentMotion>();
            if (!valid || !HighLogic.LoadedSceneIsEditor || part.children == null)
            {
                return motions;
            }

            Dictionary<Part, Vector3> anchors = new Dictionary<Part, Vector3>();
            foreach (var child in part.children)
            {
                if (IsSurfaceChild(child) && child != stationaryChild)
                {
                    anchors[child] = part.transform.InverseTransformPoint(
                        child.transform.TransformPoint(child.srfAttachNode.position));
                }
            }

            if (anchors.Count == 0)
            {
                return motions;
            }

            Dictionary<Part, float> distances = new Dictionary<Part, float>();
            Dictionary<Part, SurfaceAttachmentMotion> best = new Dictionary<Part, SurfaceAttachmentMotion>();
            foreach (var r in meshes)
            {
                var surface = AttachmentSurface(r, true);
                if (surface == null)
                {
                    continue;
                }

                foreach (var anchor in anchors)
                {
                    ProceduralSurfacePhysics.Hit hit;
                    float prior;
                    if (!surface.TryClosest(anchor.Value, out hit) ||
                        (distances.TryGetValue(anchor.Key, out prior) && hit.DistanceSquared >= prior))
                    {
                        continue;
                    }

                    distances[anchor.Key] = hit.DistanceSquared;
                    best[anchor.Key] = new SurfaceAttachmentMotion
                    {
                        Child = anchor.Key,
                        Filter = r.filter,
                        NativePoint = hit.Point + hit.Delta,
                        BeforeSurface = hit.Point
                    };
                }
            }
            motions.AddRange(best.Values);
            return motions;
        }

        // Return parent-local deltas. Applying them after any parent-node
        // translation carries the child subtree exactly once and preserves
        // intentional offsets and the child's editor rotation.
        internal Dictionary<Part, Vector3> SurfaceAttachmentDeltas(List<SurfaceAttachmentMotion> motions)
        {
            Dictionary<Part, Vector3> deltas = new Dictionary<Part, Vector3>();
            if (!valid || !HighLogic.LoadedSceneIsEditor || motions == null ||
                motions.Count == 0 || !string.IsNullOrEmpty(Error))
            {
                return deltas;
            }

            foreach (var r in meshes)
            {
                ProceduralSurfacePhysics surface = null;
                foreach (var motion in motions)
                {
                    if (motion.Filter != r.filter || !IsSurfaceChild(motion.Child))
                    {
                        continue;
                    }

                    if (surface == null)
                    {
                        surface = AttachmentSurface(r, false);
                    }

                    if (surface == null)
                    {
                        break;
                    }

                    ProceduralSurfacePhysics.Hit hit;
                    if (!surface.TryClosest(motion.NativePoint, out hit))
                    {
                        continue;
                    }
                    // A missing/replaced native surface is not a reason to
                    // snap the child to some unrelated distant triangle.
                    if (hit.DistanceSquared > 1e-6f)
                    {
                        continue;
                    }

                    var delta = hit.Point + hit.Delta - motion.BeforeSurface;
                    deltas[motion.Child] = delta;
                }
            }
            return deltas;
        }

        internal void Apply(MorphFace bottom, MorphFace top, bool moveAttachments,
            Part stationaryConnectedChild = null, bool geometryOnly = false,
            List<SurfaceAttachmentMotion> surfaceMotions = null)
        {
            if (!valid)
            {
                return;
            }

            if (moveAttachments && !geometryOnly && surfaceMotions == null)
            {
                surfaceMotions = CaptureSurfaceAttachments(stationaryConnectedChild);
            }
            // Base geometry reflects current regular PartSculptor dimensions.
            RecalculateBounds();
            if (proceduralRings.Count != 0 || proceduralVertices.Count != 0)
            {
                string topologyError;
                if (!RebuildTopology(proceduralRings, false, out topologyError, proceduralVertices))
                {
                    Error = topologyError;
                    return; // preserve the last valid mesh and node state
                }
            }
            bool individual = proceduralVertices.Count != 0;
            bool identity = FaceMorphMath.IsIdentity(bottom) &&
                FaceMorphMath.IsIdentity(top) && NeutralRingProfile(proceduralRings);
            List<PreparedSurface> surfaces = new List<PreparedSurface>();
            foreach (var r in meshes)
            {
                if (r.transform == null || r.instance == null)
                {
                    continue;
                }

                surfaces.Add(PrepareSurface(r, r.instance, r.vertices, proceduralRings,
                    proceduralVertices, r.vertexBindings, bottom, top));
            }
            double volume;
            string physicsError;
            if (!PrepareVertexPhysics(surfaces, proceduralVertices, proceduralRings, out volume, out physicsError))
            {
                Error = physicsError;
                ScaleDebug.RestoreWarning("Cannot apply procedural collision physics on " + part.name + ": " + physicsError);
                return;
            }
            VertexVolumeFactor = volume;
            Error = "";
            foreach (var shape in surfaces)
            {
                ApplyPreparedSurface(shape, identity, individual);
            }

            SyncRingColliderStates();
            if (proceduralRings.Count != 0)
            {
                Physics.SyncTransforms();
                LogRingColliderBounds();
            }
            // Early flight placement needs final mesh/collider bounds only.
            if (geometryOnly)
            {
                return;
            }
            // Calculate the new node poses first, then move the connected
            // subtrees. This ensures a part attached through our parent node
            // can translate the owner before the child connection pivots are
            // evaluated, independent of dictionary enumeration order.
            var selfMove = Vector3.zero;
            var childMotions = moveAttachments ?
                new List<AttachedChildMotion>() : null;
            foreach (var pair in nodes)
            {
                var node = pair.Key;
                if (node == null)
                {
                    continue;
                }

                var original = pair.Value;
                var was = node.position;
                var previousOrientation = node.orientation;
                node.position = FaceMorphMath.Transform(original.position, min, max, bottom, top);
                node.originalPosition = FaceMorphMath.Transform(original.originalPosition,
                    min, max, bottom, top);
                // Tilt alters the face's surface normal, even when its Y-axis
                // tangent is unchanged. Derive the new normal from the exact
                // deformation instead of transforming a short direction line.
                // Absolute original baselines prevent repeated-drag drift.
                node.orientation = FaceMorphMath.TransformNormal(original.position,
                    original.orientation, min, max, bottom, top);
                ProceduralProfileSample cap = new ProceduralProfileSample(1f, 1f, 0f, 0f);
                int endFace;
                if (proceduralRings.Count != 0 && TryGetEndFace(node, out endFace))
                {
                    cap = ProceduralMeshBuilder.EndProfile(proceduralRings, endFace == 1);
                    if (cap.Width != 1f || cap.Depth != 1f || cap.TiltX != 0f || cap.TiltZ != 0f)
                    {
                        var ringPosition = ApplyRingProfile(original.position, cap);
                        node.position = FaceMorphMath.Transform(ringPosition, min, max, bottom, top);
                        node.originalPosition = FaceMorphMath.Transform(
                            ApplyRingProfile(original.originalPosition, cap), min, max, bottom, top);
                        // Inverse transpose of the cap's scale/shear: an axial
                        // normal tilts with the cap, not with the side taper.
                        var n = original.orientation;
                        var capNormal = new Vector3(n.x / cap.Width - cap.TiltX * n.y,
                            n.y, n.z / cap.Depth - cap.TiltZ * n.y).normalized;
                        node.orientation = FaceMorphMath.TransformNormal(ringPosition,
                            capNormal, min, max, bottom, top);
                    }
                }
                if (individual)
                {
                    MoveNodeWithVertices(surfaces, node);
                }

                float t = Mathf.Clamp01((original.position.y - min.y) /
                    Mathf.Max(0.001f, max.y - min.y));
                float width = Mathf.Lerp(bottom.Width, top.Width, t) * cap.Width;
                float depth = Mathf.Lerp(bottom.Depth, top.Depth, t) * cap.Depth;
                node.size = ScaleMath.NodeSizeTier(original.size,
                    original.orientation.x, original.orientation.y, original.orientation.z,
                    width, 1f, depth);
                if (!moveAttachments || node.attachedPart == null)
                {
                    continue;
                }

                if (node.attachedPart == part.parent)
                {
                    // Keep our connection to the parent at the same world
                    // position. Never rotate/move the editor's parent vessel.
                    selfMove -= node.position - was;
                }
                else if (node.attachedPart.parent == part &&
                    node.attachedPart != stationaryConnectedChild)
                {
                    childMotions.Add(new AttachedChildMotion
                    {
                        node = node,
                        child = node.attachedPart,
                        previousPosition = was,
                        previousOrientation = previousOrientation
                    });
                }
            }
            if (!moveAttachments)
            {
                return;
            }

            var surfaceDeltas = SurfaceAttachmentDeltas(surfaceMotions);
            if (selfMove.sqrMagnitude > 1e-12f)
            {
                part.transform.position += part.transform.TransformVector(selfMove);
            }

            foreach (var motion in childMotions)
            {
                var child = motion.child;
                if (child == null || motion.node == null || child.parent != part)
                {
                    continue;
                }

                // Use the attach node as the pivot, not the child's origin:
                // engines, adapters and offset child parts can have their
                // transforms a long way from their connection point.
                var beforeAnchor = part.transform.TransformPoint(motion.previousPosition);
                var afterAnchor = part.transform.TransformPoint(motion.node.position);
                var oldNormal = part.transform.TransformDirection(motion.previousOrientation);
                var newNormal = part.transform.TransformDirection(motion.node.orientation);
                var turn = Quaternion.identity;
                if (oldNormal.sqrMagnitude > 1e-12f && newNormal.sqrMagnitude > 1e-12f)
                {
                    turn = Quaternion.FromToRotation(oldNormal, newNormal);
                }

                // Assign world rotation and position together. All parts
                // further down this child's hierarchy follow automatically.
                var offsetFromNode = child.transform.position - beforeAnchor;
                var previousRotation = child.transform.rotation;
                child.transform.rotation = turn * previousRotation;
                child.transform.position = afterAnchor + turn * offsetFromNode;
            }
            foreach (var motion in surfaceDeltas)
            {
                if (!IsSurfaceChild(motion.Key) || motion.Key == stationaryConnectedChild ||
                    motion.Value.sqrMagnitude <= 1e-12f)
                {
                    continue;
                }

                motion.Key.transform.position += part.transform.TransformVector(motion.Value);
                ScaleDebug.Info(part, "surface attachment", "moved " + motion.Key.name +
                    "; delta=" + ScaleDebug.Format(motion.Value));
            }
        }

        internal void Dispose()
        {
            valid = false;
            foreach (var r in meshes)
            {
                RemoveGeneratedCollision(r);
                RemoveRingColliders(r);
                if (r.filter != null && r.filter.sharedMesh == r.instance)
                {
                    r.filter.sharedMesh = r.native;
                }

                if (r.primitive != null)
                {
                    r.collider.enabled = false;
                    r.primitive.enabled = r.originalEnabled;
                    if (r.collider != null)
                    {
                        UnityEngine.Object.Destroy(r.collider);
                    }
                }
                else if (r.collider != null && (r.collider.sharedMesh == r.instance ||
                    r.collider.sharedMesh == r.vertexCollider))
                {
                    r.collider.sharedMesh = r.native;
                }

                if (r.vertexCollider != null)
                {
                    UnityEngine.Object.Destroy(r.vertexCollider);
                }

                if (r.instance != null)
                {
                    UnityEngine.Object.Destroy(r.instance);
                }

                if (r.ownedNative && r.native != null)
                {
                    UnityEngine.Object.Destroy(r.native);
                }
            }
            meshes.Clear();
            nodes.Clear();
        }
    }

    // Keep the hull helper in this compilation unit so FaceMorphSupport
    // does not depend on a separate source file being added to older projects.
    internal sealed class ProceduralConvexHull
    {
        internal readonly List<Vector3> Vertices = new List<Vector3>();
        internal readonly List<int> Triangles = new List<int>();
        private struct Face
        {
            internal int A, B, C;
            internal Vector3 Normal;
            internal float Distance(Vector3 p, IList<Vector3> points)
            {
                return Vector3.Dot(Normal, p - points[A]);
            }
        }
        private struct Edge
        {
            internal int A, B, Count;
        }
        private const int FaceLimit = 252; // leave headroom below Unity's 255

        private static bool MakeFace(IList<Vector3> p, int a, int b, int c,
            Vector3 inside, float epsilon, out Face face)
        {
            face = default(Face);
            Vector3 ab = p[b] - p[a], ac = p[c] - p[a];
            Vector3 normal = Vector3.Cross(ab, ac);
            float magnitude = normal.magnitude;
            if (!(magnitude > epsilon * Mathf.Max(ab.magnitude, ac.magnitude)))
            {
                return false;
            }

            normal /= magnitude;
            if (Vector3.Dot(normal, inside - p[a]) > 0f)
            {
                int t = b;
                b = c;
                c = t;
                normal = -normal;
            }
            face = new Face { A = a, B = b, C = c, Normal = normal };
            return true;
        }

        private static void CountEdge(Dictionary<long, Edge> edges, int a, int b)
        {
            long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
            Edge e;
            if (!edges.TryGetValue(key, out e))
            {
                e = new Edge { A = a, B = b };
            }

            ++e.Count;
            edges[key] = e;
        }

        private static bool Seed(IList<Vector3> p, float eps, out int a, out int b,
            out int c, out int d)
        {
            a = 0;
            b = c = d = -1;
            for (int i = 1; i < p.Count; ++i)
            {
                if (p[i].x < p[a].x)
                {
                    a = i;
                }
            }

            float best = eps * eps;
            for (int i = 0; i < p.Count; ++i)
            {
                float q = (p[i] - p[a]).sqrMagnitude;
                if (q > best)
                {
                    best = q;
                    b = i;
                }
            }
            if (b < 0)
            {
                return false;
            }

            var line = (p[b] - p[a]).normalized;
            best = eps * eps;
            for (int i = 0; i < p.Count; ++i)
            {
                float q = Vector3.Cross(line, p[i] - p[a]).sqrMagnitude;
                if (q > best)
                {
                    best = q;
                    c = i;
                }
            }
            if (c < 0)
            {
                return false;
            }

            Vector3 normal = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
            normal /= normal.magnitude;
            best = eps;
            for (int i = 0; i < p.Count; ++i)
            {
                float q = Mathf.Abs(Vector3.Dot(normal, p[i] - p[a]));
                if (q > best)
                {
                    best = q;
                    d = i;
                }
            }
            return d >= 0;
        }

        private static bool Build(IList<Vector3> p, out ProceduralConvexHull hull)
        {
            hull = null;
            if (p.Count < 4)
            {
                return false;
            }

            Vector3 min = p[0], max = p[0];
            foreach (var v in p)
            {
                if (!ProceduralMeshBuilder.Finite(v))
                {
                    return false;
                }

                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
            float eps = Mathf.Max(1e-8f, (max - min).magnitude * 1e-6f);
            int a, b, c, d;
            if (!Seed(p, eps, out a, out b, out c, out d))
            {
                return false;
            }

            var inside = (p[a] + p[b] + p[c] + p[d]) * 0.25f;
            List<Face> faces = new List<Face>();
            int[,] initial = { { a, b, c }, { a, d, b }, { a, c, d }, { b, d, c } };
            for (int i = 0; i < 4; ++i)
            {
                Face f;
                if (!MakeFace(p, initial[i, 0], initial[i, 1], initial[i, 2], inside, eps, out f))
                {
                    return false;
                }

                faces.Add(f);
            }
            // Add one point at a time; the boundary of the visible faces is
            // the horizon. Only boundary edges get new outward triangles.
            for (int i = 0; i < p.Count; ++i)
            {
                if (i == a || i == b || i == c || i == d)
                {
                    continue;
                }

                Dictionary<long, Edge> horizon = null;
                for (int j = faces.Count - 1; j >= 0; --j)
                {
                    var f = faces[j];
                    if (f.Distance(p[i], p) <= eps)
                    {
                        continue;
                    }

                    if (horizon == null)
                    {
                        horizon = new Dictionary<long, Edge>();
                    }

                    CountEdge(horizon, f.A, f.B);
                    CountEdge(horizon, f.B, f.C);
                    CountEdge(horizon, f.C, f.A);
                    faces.RemoveAt(j);
                }
                if (horizon == null)
                {
                    continue;
                }

                foreach (var e in horizon.Values)
                {
                    if (e.Count > 2)
                    {
                        return false;
                    }

                    if (e.Count != 1)
                    {
                        continue;
                    }

                    Face f;
                    if (!MakeFace(p, e.A, e.B, i, inside, eps, out f))
                    {
                        return false;
                    }

                    faces.Add(f);
                }
                // Intermediate hulls can have more faces than the final hull.
                // Allow bounded temporary growth before resorting to sampling.
                if (faces.Count > FaceLimit * 4)
                {
                    return false;
                }
            }
            if (faces.Count > FaceLimit)
            {
                return false;
            }
            // Verify closure and convexity rather than passing a damaged hull
            // to PhysX or using its volume for resource scaling.
            Dictionary<long, Edge> closure = new Dictionary<long, Edge>();
            foreach (var f in faces)
            {
                CountEdge(closure, f.A, f.B);
                CountEdge(closure, f.B, f.C);
                CountEdge(closure, f.C, f.A);
                foreach (var v in p)
                {
                    if (f.Distance(v, p) > eps * 4f)
                    {
                        return false;
                    }
                }
            }
            foreach (var e in closure.Values)
            {
                if (e.Count != 2)
                {
                    return false;
                }
            }

            ProceduralConvexHull result = new ProceduralConvexHull();
            Dictionary<int, int> map = new Dictionary<int, int>();
            foreach (var f in faces)
            {
                foreach (int index in new[] { f.A, f.B, f.C })
                {
                    int mapped;
                    if (!map.TryGetValue(index, out mapped))
                    {
                        mapped = result.Vertices.Count;
                        map.Add(index, mapped);
                        result.Vertices.Add(p[index]);
                    }
                    result.Triangles.Add(mapped);
                }
            }

            if (!(result.Volume() > 0d))
            {
                return false;
            }

            hull = result;
            return true;
        }

        private static void Extreme(IList<Vector3> p, Vector3 direction, HashSet<int> indices)
        {
            int best = 0;
            float score = Vector3.Dot(p[0], direction);
            for (int i = 1; i < p.Count; ++i)
            {
                float value = Vector3.Dot(p[i], direction);
                if (value > score)
                {
                    score = value;
                    best = i;
                }
            }
            indices.Add(best);
        }

        // If a dense hull cannot fit the convex budget, sample the extreme
        // points of BOTH clouds in the same directions. Using common indices
        // avoids inventing a volume change just by changing the sample set.
        private static void Sample(IList<Vector3> p, HashSet<int> indices)
        {
            foreach (var axis in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                Extreme(p, axis, indices);
            }

            const int count = 54;
            const float golden = 2.39996323f;
            for (int i = 0; i < count; ++i)
            {
                float y = 1f - 2f * (i + 0.5f) / count, r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), angle = i * golden;
                Extreme(p, new Vector3(r * Mathf.Cos(angle), y, r * Mathf.Sin(angle)), indices);
            }
        }

        // A very thin end band can contain nearly collinear triangles in
        // metre coordinates. Convexity is invariant under a positive affine
        // scale, so retry in a unit box before discarding extreme points.
        // Return the exact original point for each retained vertex.
        private static bool BuildConditioned(IList<Vector3> points, bool condition,
            out ProceduralConvexHull hull)
        {
            if (Build(points, out hull))
            {
                return true;
            }

            if (!condition || points.Count < 4)
            {
                return false;
            }

            Vector3 lo = points[0], hi = points[0];
            foreach (var p in points)
            {
                if (!ProceduralMeshBuilder.Finite(p))
                {
                    return false;
                }

                lo = Vector3.Min(lo, p);
                hi = Vector3.Max(hi, p);
            }
            var span = hi - lo;
            if (span.x <= 1e-8f || span.y <= 1e-8f || span.z <= 1e-8f)
            {
                return false;
            }

            List<Vector3> normalized = new List<Vector3>(points.Count);
            Dictionary<Vector3, Vector3> originals = new Dictionary<Vector3, Vector3>();
            foreach (var p in points)
            {
                var q = p - lo;
                q = new Vector3(q.x / span.x, q.y / span.y, q.z / span.z);
                normalized.Add(q);
                if (!originals.ContainsKey(q))
                {
                    originals.Add(q, p);
                }
            }
            ProceduralConvexHull candidate;
            if (!Build(normalized, out candidate))
            {
                return false;
            }

            for (int i = 0; i < candidate.Vertices.Count; ++i)
            {
                candidate.Vertices[i] = originals[candidate.Vertices[i]];
            }

            if (!(candidate.Volume() > 0d))
            {
                return false;
            }

            hull = candidate;
            return true;
        }

        internal static bool TryExact(IList<Vector3> points, out ProceduralConvexHull hull)
        {
            return BuildConditioned(points, true, out hull);
        }

        internal static bool TryPair(IList<Vector3> before, IList<Vector3> after,
            out ProceduralConvexHull original, out ProceduralConvexHull edited, bool condition = false)
        {
            original = edited = null;
            if (before.Count != after.Count || before.Count < 4)
            {
                return false;
            }

            if (BuildConditioned(before, condition, out original) &&
                BuildConditioned(after, condition, out edited))
            {
                return true;
            }

            HashSet<int> indices = new HashSet<int>();
            Sample(before, indices);
            Sample(after, indices); // at most 120 points
            List<Vector3> low = new List<Vector3>();
            List<Vector3> high = new List<Vector3>();
            for (int i = 0; i < before.Count; ++i)
            {
                if (indices.Contains(i))
                {
                    low.Add(before[i]);
                    high.Add(after[i]);
                }
            }

            return BuildConditioned(low, condition, out original) &&
                BuildConditioned(high, condition, out edited);
        }

        internal double Volume()
        {
            var origin = Vertices[0];
            double sum = 0d;
            for (int i = 0; i < Triangles.Count; i += 3)
            {
                Vector3 a = Vertices[Triangles[i]] - origin, b = Vertices[Triangles[i + 1]] - origin, c = Vertices[Triangles[i + 2]] - origin;
                sum += (double)a.x * ((double)b.y * c.z - (double)b.z * c.y) +
                    (double)a.y * ((double)b.z * c.x - (double)b.x * c.z) +
                    (double)a.z * ((double)b.x * c.y - (double)b.y * c.x);
            }
            return Math.Abs(sum / 6d);
        }
    }
}
