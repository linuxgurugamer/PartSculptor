// Native KSP .mu v5 writer for static snapshots of the live editor model.
// File-format reference: https://github.com/taniwha/io_object_mu/blob/master/mu.py
// Independent implementation: Unity coordinates are already the native MU coordinates.
using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private const int Child = 0, EndChild = 1, AnimationRecord = 2, Filter = 7, RendererRecord = 8, Materials = 10,
            SkinnedRendererRecord = 9, BoneWeights = 20, BindPoses = 21,
            Textures = 12, MeshStart = 13, Vertices = 14, UV = 15, UV2 = 16, Normals = 17,
            Tangents = 18, Triangles = 19, MeshEnd = 22, LightRecord = 23, TagLayer = 24, MeshColliderRecord = 25,
            SphereRecord = 26, CapsuleRecord = 27, BoxRecord = 28, VertexColors = 32;
        private Part part;
        private readonly string gameData, folder;
        private readonly bool freezeEffects, removeIVA;

        private FaceMorphSupport morph;
        private readonly List<Material> materials = new List<Material>();

        private readonly List<TextureRecord> textures = new List<TextureRecord>();
        private int renderCount, solidCount;
        // Prepared once per source, only during export (never in the window GUI).
        private readonly Dictionary<Collider, bool> exportColliders = new Dictionary<Collider, bool>();

        private readonly List<string> colliderDiagnostics = new List<string>();
        private sealed class TextureRecord
        {
            internal Texture Texture; internal bool Normal; internal string FileName;
        }
        internal StaticMuWriter(Part part, string gameData, string folder, bool freezeEffects, bool removeIVA, FaceMorphSupport morph)
        {
            this.part = part;
            this.gameData = gameData;
            this.folder = folder;
            this.freezeEffects = freezeEffects;
            this.removeIVA = removeIVA;
            this.morph = morph;
        }

        private static void F(BinaryWriter w, float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v))
            {
                throw new InvalidOperationException("Mesh contains a non-finite coordinate.");
            }

            w.Write(v);
        }
        private static void V(BinaryWriter w, Vector3 v)
        {
            F(w, v.x);
            F(w, v.y);
            F(w, v.z);
        }
        private static void V2(BinaryWriter w, Vector2 v)
        {
            F(w, v.x);
            F(w, v.y);
        }
        private static void V4(BinaryWriter w, Vector4 v)
        {
            F(w, v.x);
            F(w, v.y);
            F(w, v.z);
            F(w, v.w);
        }
        private static void TransformRecord(BinaryWriter w, string name, Vector3 p, Quaternion q, Vector3 s, string tag, int layer)
        {
            w.Write(name);
            V(w, p);
            V4(w, new Vector4(q.x, q.y, q.z, q.w));
            V(w, s);
            w.Write(TagLayer);
            w.Write(tag);
            w.Write(layer);
        }
    }
}
