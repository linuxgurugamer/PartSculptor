using System;
using System.IO;

using UnityEngine;
using UnityEngine.Rendering;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private void WriteMaterial(BinaryWriter w, Material m)
        {
            var shader = m.shader;
            if (shader == null || (!shader.name.StartsWith("KSP/", StringComparison.Ordinal) && !string.Equals(shader.name, "DepthMask", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("Unsupported material shader: " + (shader == null ? "(none)" : shader.name));
            }

            w.Write(m.name);
            w.Write(shader.name);
            // Material property table is variable length; collect serialized records first.
            using (MemoryStream buffer = new MemoryStream())
            using (BinaryWriter b = new BinaryWriter(buffer))
            {
                int count = 0;
                for (int i = 0; i < shader.GetPropertyCount(); ++i)
                {
                    string p = shader.GetPropertyName(i);
                    var type = shader.GetPropertyType(i);
                    if (type == ShaderPropertyType.Texture)
                    {
                        var tex = m.GetTexture(p);
                        if (tex == null)
                        {
                            continue;
                        }

                        b.Write(p);
                        b.Write(4);
                        b.Write(TextureIndex(tex, p == "_BumpMap" || p.IndexOf("normal", StringComparison.OrdinalIgnoreCase) >= 0));
                        V2(b, m.GetTextureScale(p));
                        V2(b, m.GetTextureOffset(p));
                    }
                    else if (type == ShaderPropertyType.Color)
                    {
                        b.Write(p);
                        b.Write(0);
                        V4(b, (Vector4)m.GetColor(p));
                    }
                    else if (type == ShaderPropertyType.Vector)
                    {
                        b.Write(p);
                        b.Write(1);
                        V4(b, m.GetVector(p));
                    }
                    else if (type == ShaderPropertyType.Float || type == ShaderPropertyType.Range)
                    {
                        b.Write(p);
                        b.Write(3);
                        F(b, m.GetFloat(p));
                    }
                    else
                    {
                        continue;
                    }

                    ++count;
                }
                b.Flush();
                w.Write(count);
                w.Write(buffer.ToArray());
            }
        }
    }
}
