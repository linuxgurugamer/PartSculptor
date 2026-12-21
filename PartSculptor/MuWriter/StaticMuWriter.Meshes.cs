using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        void WriteBakedSkin(BinaryWriter w, SkinnedMeshRenderer skin)
        {
            if (skin.sharedMesh == null)
                throw new InvalidOperationException("Missing skinned visual mesh: " + part.name + "/" + skin.name);
            var bakedMesh = new Mesh();
            try
            {
                // Unity 2019 can bake the hierarchy scale into the vertex positions.
                // The MU retains that same hierarchy, so remove the baked scale when
                // the live renderer bounds show it has already been applied.
                skin.BakeMesh(bakedMesh);
                NormalizeBakedSkin(skin, bakedMesh);
                WriteVisualMesh(w, skin, bakedMesh);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Unable to bake skinned mesh: " + part.name + "/" + skin.name + ". " + ex.Message, ex);
            }
            finally { UnityEngine.Object.Destroy(bakedMesh); }
        }
        // Compare the two coordinate conventions against the live renderer. Some
        // skins already return unscaled local vertices; do not divide those again.
        // Use complete hierarchy matrices rather than localScale: ReStock often
        // places a factor of ten on a parent, not the renderer itself.
        static void NormalizeBakedSkin(SkinnedMeshRenderer skin, Mesh mesh)
        {
            Transform t = skin.transform;
            Matrix4x4 localToWorld = t.localToWorldMatrix;
            Matrix4x4 poseOnly = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            Matrix4x4 correction = t.worldToLocalMatrix * poseOnly;
            float determinant = correction.determinant;
            if (float.IsNaN(determinant) || float.IsInfinity(determinant) || determinant == 0f)
                throw new InvalidOperationException("Invalid baked skin transform: " + skin.name);
            Vector3[] vertices = mesh.vertices;
            if (vertices.Length == 0)
                throw new InvalidOperationException("Empty baked skin: " + skin.name);
            Bounds live = skin.bounds;
            Bounds rawWorld = SkinWorldBounds(vertices, localToWorld);
            Bounds poseWorld = SkinWorldBounds(vertices, poseOnly);
            float rawError = SkinBoundsError(rawWorld, live);
            float poseError = SkinBoundsError(poseWorld, live);
            // Skin bounds can be conservative. Only correct if there is clear
            // evidence of duplicated scaling rather than a small bounds difference.
            bool correct = rawError > 0.05f && poseError < rawError * 0.8f;
            if (correct)
            {
                for (int i = 0; i < vertices.Length; ++i)
                    vertices[i] = correction.MultiplyVector(vertices[i]);
                mesh.vertices = vertices;
                // For a non-uniform or mirrored hierarchy, normals transform
                // by inverse transpose, tangents by the vertex linear transform.
                Matrix4x4 normalMatrix = correction.inverse.transpose;
                Vector3[] normals = mesh.normals;
                for (int i = 0; i < normals.Length; ++i)
                    normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
                if (normals.Length == vertices.Length) mesh.normals = normals;
                Vector4[] tangents = mesh.tangents;
                for (int i = 0; i < tangents.Length; ++i)
                {
                    Vector4 v = tangents[i];
                    Vector3 direction = correction.MultiplyVector(new Vector3(v.x, v.y, v.z)).normalized;
                    tangents[i] = new Vector4(direction.x, direction.y, direction.z,
                        determinant < 0f ? -v.w : v.w);
                }
                if (tangents.Length == vertices.Length) mesh.tangents = tangents;
                mesh.RecalculateBounds();
            }
            WeldVariantLog.Info("[weld-skin] " + ColliderPath(t) + "; corrected=" + correct +
                "; hierarchyScale=" + t.lossyScale.ToString("F4") +
                "; live=" + Welded.GeometryBounds(live) +
                "; rawWorld=" + Welded.GeometryBounds(rawWorld) +
                "; poseWorld=" + Welded.GeometryBounds(poseWorld) +
                "; exportedLocal=" + Welded.GeometryBounds(mesh.bounds));
        }
        static Bounds SkinWorldBounds(Vector3[] vertices, Matrix4x4 matrix)
        {
            Bounds result = new Bounds(matrix.MultiplyPoint3x4(vertices[0]), Vector3.zero);
            for (int i = 1; i < vertices.Length; ++i)
                result.Encapsulate(matrix.MultiplyPoint3x4(vertices[i]));
            return result;
        }
        static float SkinBoundsError(Bounds candidate, Bounds live)
        {
            float size = Mathf.Max(live.size.magnitude, 0.00001f);
            return ((candidate.size - live.size).magnitude +
                (candidate.center - live.center).magnitude) / size;
        }

        void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh)
        { WriteVisualMesh(w, renderer, mesh, null); }
        void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh, SkinnedMeshRenderer nativeSkin)
        {
            if (!renderer.gameObject.activeInHierarchy || !renderer.enabled)
                throw new InvalidOperationException("Inactive or disabled export renderer: " + renderer.name);
            if (bakeSkinnedMeshes)
                if (WeldedPartExportWindow.session.LogDetails) WeldVariantLog.Info("[weld-variant] source=" + weldSourceIndex + "; part=" + part.partInfo.name +
                    "; exportedMesh=" + ColliderPath(renderer.transform) + "; mesh=" + mesh.name +
                    "; vertices=" + mesh.vertexCount + "; active=" + renderer.gameObject.activeInHierarchy +
                    "; enabled=" + renderer.enabled + "; type=" + renderer.GetType().Name +
                    "; localScale=" + renderer.transform.localScale.ToString("F4") +
                    "; lossyScale=" + renderer.transform.lossyScale.ToString("F4") +
                    "; exportedBounds " + Welded.GeometryBounds(mesh.bounds) +
                    "; liveWorldBounds " + Welded.GeometryBounds(renderer.bounds));
            Material[] slots = renderer.sharedMaterials;
            // Unity permits extra materials on the last submesh as overlay passes.
            // Strip only the known transient selection shader; never substitute it
            // with a permanent material or modify the live mesh/renderer.
            var retainedSlots = new List<int>();
            for (int slot = 0; slot < slots.Length; ++slot)
            {
                Material m = slots[slot];
                if (m == null) throw new InvalidOperationException("Missing material: " + renderer.name);
                if (m.shader != null && string.Equals(m.shader.name, "ConformalDecals/SelectionGlow", StringComparison.Ordinal))
                {
                    WeldVariantLog.Info("[export-selection-glow] skipped; path=" + ColliderPath(renderer.transform) + "; slot=" + slot);
                    continue;
                }
                if (slot >= mesh.subMeshCount)
                    throw new InvalidOperationException("Material/submesh mismatch: " + renderer.name);
                retainedSlots.Add(slot);
            }
            if (slots.Length < mesh.subMeshCount)
                throw new InvalidOperationException("Material/submesh mismatch: " + renderer.name);
            if (retainedSlots.Count == 0) return;
            if (nativeSkin == null)
            {
                w.Write(Filter); WriteMesh(w, mesh, true, retainedSlots);
                w.Write(RendererRecord); w.Write((byte)(renderer.shadowCastingMode != ShadowCastingMode.Off ? 1 : 0));
                w.Write((byte)(renderer.receiveShadows ? 1 : 0));
            }
            else w.Write(SkinnedRendererRecord);
            w.Write(retainedSlots.Count);
            foreach (int slot in retainedSlots)
            {
                Material m = slots[slot];
                if (bakeSkinnedMeshes) m = SnapshotWeldMaterial(renderer, slot, m);
                int index = materials.IndexOf(m);
                if (index < 0) { index = materials.Count; materials.Add(m); }
                w.Write(index);
            }
            if (nativeSkin != null)
            {
                // MU v5 skin record: material indices, local bounds, quality,
                // offscreen flag, ordered bone names, then the weighted mesh.
                Bounds bounds = nativeSkin.localBounds;
                V(w, bounds.center); V(w, bounds.size);
                w.Write((int)nativeSkin.quality);
                w.Write((byte)1); // Recalculate bounds as the bones animate.
                Transform[] bones = nativeSkin.bones;
                w.Write(bones.Length);
                foreach (Transform bone in bones)
                    w.Write(WeldedPartExporter.WeldExportTransformName(currentWeldSource, bone));
                WriteMesh(w, mesh, true, retainedSlots, bones.Length);
            }
            ++renderCount;
        }

        static void WriteMesh(BinaryWriter w, Mesh m, bool visual, List<int> retainedSlots = null, int boneCount = 0)
        {
            if (m == null || !m.isReadable || m.vertexCount == 0 || m.subMeshCount == 0) throw new InvalidOperationException("Missing or unreadable mesh.");
            int count = m.vertexCount;
            int submeshCount = retainedSlots == null ? m.subMeshCount : retainedSlots.Count;
            w.Write(MeshStart); w.Write(count); w.Write(submeshCount);
            w.Write(Vertices); foreach (Vector3 p in m.vertices) V(w, p);
            if (visual)
            {
                Vector2[] uv = m.uv; if (uv.Length == count) { w.Write(UV); foreach (Vector2 v in uv) V2(w, v); }
                Vector2[] uv2 = m.uv2; if (uv2.Length == count) { w.Write(UV2); foreach (Vector2 v in uv2) V2(w, v); }
                Vector3[] normals = m.normals; if (normals.Length == count) { w.Write(Normals); foreach (Vector3 v in normals) V(w, v); }
                Vector4[] tangents = m.tangents; if (tangents.Length == count) { w.Write(Tangents); foreach (Vector4 v in tangents) V4(w, v); }
                Color32[] colors = m.colors32; if (colors.Length == count) { w.Write(VertexColors); foreach (Color32 c in colors) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); } }
            }
            if (boneCount > 0)
            {
                BoneWeight[] weights = m.boneWeights;
                Matrix4x4[] poses = m.bindposes;
                if (weights.Length != count || poses.Length != boneCount)
                    throw new InvalidOperationException("Invalid weighted mesh data.");
                w.Write(BoneWeights);
                foreach (BoneWeight weight in weights)
                {
                    WriteBoneInfluence(w, weight.boneIndex0, weight.weight0, boneCount);
                    WriteBoneInfluence(w, weight.boneIndex1, weight.weight1, boneCount);
                    WriteBoneInfluence(w, weight.boneIndex2, weight.weight2, boneCount);
                    WriteBoneInfluence(w, weight.boneIndex3, weight.weight3, boneCount);
                    if (Mathf.Abs(weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3 - 1f) > 0.01f)
                        throw new InvalidOperationException("Unsupported non-normalized skin weights.");
                }
                w.Write(BindPoses); w.Write(poses.Length);
                foreach (Matrix4x4 pose in poses)
                    for (int row = 0; row < 4; ++row)
                        for (int column = 0; column < 4; ++column)
                            F(w, pose[row, column]);
            }
            for (int exportedSlot = 0; exportedSlot < submeshCount; ++exportedSlot)
            {
                int i = retainedSlots == null ? exportedSlot : retainedSlots[exportedSlot];
                if (m.GetTopology(i) != MeshTopology.Triangles) throw new InvalidOperationException("Only triangle meshes can be exported.");
                int[] indices = m.GetTriangles(i);
                w.Write(Triangles); w.Write(indices.Length);
                foreach (int index in indices) { if (index < 0 || index >= count) throw new InvalidOperationException("Invalid mesh index."); w.Write(index); }
            }
            w.Write(MeshEnd);
        }
        static void WriteBoneInfluence(BinaryWriter w, int index, float weight, int boneCount)
        {
            if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f || weight > 1f ||
                (weight > 0f && (index < 0 || index >= boneCount)))
                throw new InvalidOperationException("Invalid skin bone influence.");
            w.Write(weight == 0f ? 0 : index);
            F(w, weight);
        }
    }
}
