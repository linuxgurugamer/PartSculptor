using System;
using System.IO;

using UnityEngine;
using UnityEngine.Rendering;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private void WriteNativeWeldSkin(BinaryWriter w, SkinnedMeshRenderer skin)
        {
            WriteVisualMesh(w, skin, skin.sharedMesh, skin);
            WeldVariantLog.Info("[weld-skin] source=" + weldSourceIndex + "; mesh=" + skin.name + "; bones=" + skin.bones.Length);
        }

        private Material SnapshotWeldMaterial(Renderer renderer, int slot, Material original)
        {
            // Unity's per-material block overrides the renderer-wide block. Read both
            // without instantiating renderer.materials or touching the editor model.
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, slot);
            if (block.isEmpty)
            {
                renderer.GetPropertyBlock(block);
            }

            if (block.isEmpty || original.shader == null)
            {
                // Do not defer reading a live/shared material until the end of
                // the whole weld, when a different source instance may own it.
                var liveCopy = CopySourceMaterial(original);
                LogWeldMaterial(renderer, slot, liveCopy, "live material");
                return liveCopy;
            }
            Material snapshot = null;
            var shader = original.shader;
            for (int i = 0; i < shader.GetPropertyCount(); ++i)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture)
                {
                    continue;
                }

                string property = shader.GetPropertyName(i);
                var texture = block.GetTexture(property);
                var st = block.GetVector(property + "_ST");
                // Unity 2019 returns null/zero for absent block properties. Do not
                // bake transient editor highlight colors or overwrite unset UVs.
                if (texture == null && st == Vector4.zero)
                {
                    continue;
                }

                if (snapshot == null)
                {
                    snapshot = new Material(original);
                    weldMaterialSnapshots.Add(snapshot);
                }
                if (texture != null)
                {
                    snapshot.SetTexture(property, texture);
                }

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
        private Material CopySourceMaterial(Material original)
        {
            if (weldLightSource || weldColorSource)
            {
                Material independent = new Material(original);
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
        private void LogWeldMaterial(Renderer renderer, int slot, Material material, string basis)
        {
            var main = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            if (WeldedPartExportWindow.session.LogDetails)
            {
                WeldVariantLog.Info("[weld-variant] source=" + weldSourceIndex + "; part=" + part.partInfo.name + "; mesh=" + ColliderPath(renderer.transform) +
                "; slot=" + slot + "; material=" + material.name + "; mainTexture=" + (main == null ? "(none)" : main.name) + "; " + basis);
            }
        }

        private static void WriteWeldTextureSnapshot(Texture tex, string destination)
        {
            Texture2D source = tex as Texture2D;
            if (source == null || source.width <= 0 || source.height <= 0)
            {
                throw new InvalidOperationException("Cannot snapshot welded texture: " + tex.name);
            }
            // Read back the actual texture, not an unrelated file with a matching
            // basename. This supports non-readable imported/embedded textures too.
            // Use the standard color target for PNGs, preserving alpha. The fallback
            // is an 8-bit color snapshot, not a lossless compressed/HDR asset copy.
            var previous = RenderTexture.active;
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
                if (png == null || png.Length == 0)
                {
                    throw new InvalidOperationException("PNG encoding returned no data.");
                }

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
                if (target != null)
                {
                    RenderTexture.ReleaseTemporary(target);
                }

                if (snapshot != null)
                {
                    UnityEngine.Object.Destroy(snapshot);
                }
            }
        }
    }
}
