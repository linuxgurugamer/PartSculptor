using System.IO;
using System.Text;

using UnityEngine;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        internal void Save(Transform model, string path, string name)
        {
            bakeSkinnedMeshes = false;
            using (BinaryWriter w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
            {
                w.Write(76543);
                w.Write(5);
                w.Write(name);
                TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                PrepareExportColliders(model);
                w.Write(Child);
                WriteObject(w, model);
                w.Write(EndChild);
                ValidateGeometry(0, 0);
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
    }
}
