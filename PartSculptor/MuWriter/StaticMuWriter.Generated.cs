using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        internal static void SaveGenerated(GeneratedPrimitive primitive,string path,string name)
        {
            // Use an actual KSP diffuse material with an exported neutral texture.
            // No source part, texture database lookup, or live editor collider needed.
            var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                var color=new Color(.74f,.74f,.74f,1);texture.SetPixels(new[]{color,color,color,color});texture.Apply();
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path),"generated.png"),texture.EncodeToPNG());
            }
            finally{UnityEngine.Object.Destroy(texture);}
            using(var w=new BinaryWriter(File.Create(path),new UTF8Encoding(false)))
            {
                w.Write(76543);w.Write(5);w.Write(name);TransformRecord(w,name,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                if(primitive.Leaves.Count>0)
                {
                    int leafIndex=0;
                    foreach(var leaf in primitive.Leaves)
                    {
                        w.Write(Child);TransformRecord(w,"door_leaf_"+leafIndex++,leaf.Pivot,Quaternion.identity,Vector3.one,"Untagged",0);
                        w.Write(Child);TransformRecord(w,"generated_surface",Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                        Mesh leafVisual=leaf.Visual.ToMesh(true);
                        try{w.Write(Filter);WriteMesh(w,leafVisual,true);}finally{UnityEngine.Object.Destroy(leafVisual);}
                        w.Write(RendererRecord);w.Write((byte)1);w.Write((byte)1);w.Write(1);w.Write(0);w.Write(EndChild);
                        int ci=0;foreach(var section in leaf.Colliders)
                        {
                            w.Write(Child);TransformRecord(w,"COL_"+ci++,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                            Mesh leafCollider=section.ToMesh(false);
                            try{w.Write(MeshColliderRecord);w.Write((byte)0);w.Write((byte)1);WriteMesh(w,leafCollider,false);}finally{UnityEngine.Object.Destroy(leafCollider);}
                            w.Write(EndChild);
                        }
                        w.Write(EndChild);
                    }
                }
                else
                {
                w.Write(Child);TransformRecord(w,"generated_surface",Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                Mesh visual=primitive.Visual.ToMesh(true);
                try{w.Write(Filter);WriteMesh(w,visual,true);}finally{UnityEngine.Object.Destroy(visual);}
                w.Write(RendererRecord);w.Write((byte)1);w.Write((byte)1);w.Write(1);w.Write(0);w.Write(EndChild);
                int index=0;
                foreach(var section in primitive.Colliders)
                {
                    w.Write(Child);TransformRecord(w,"COL_"+index++,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                    Mesh collider=section.ToMesh(false);
                    try{w.Write(MeshColliderRecord);w.Write((byte)0);w.Write((byte)1);WriteMesh(w,collider,false);}finally{UnityEngine.Object.Destroy(collider);}
                    w.Write(EndChild);
                }
                }
                w.Write(Materials);w.Write(1);w.Write("Generated diffuse");w.Write("KSP/Diffuse");w.Write(1);
                w.Write("_MainTex");w.Write(4);w.Write(0);V2(w,Vector2.one);V2(w,Vector2.zero);
                w.Write(Textures);w.Write(1);w.Write("generated.png");w.Write(0);
            }
        }
    }
}
