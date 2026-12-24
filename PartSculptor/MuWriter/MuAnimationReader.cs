// Read only the authored legacy clips from local KSP MU models. The format
// reference is the same as StaticMuWriter (taniwha/io_object_mu, mu.py).
// No Unity objects are created or animated here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PartSculptor
{
    internal sealed class MuAnimationReader
    {
        internal sealed class Clip
        {
            internal string Name, RootPath;
            internal readonly List<Curve> Curves = new List<Curve>();
        }

        internal sealed class Curve
        {
            internal string Path, Property;
            internal int Type, PreWrap, PostWrap;
            internal float[] Times, Values, InTangents, OutTangents;
            internal int[] TangentModes;
        }

        private readonly BinaryReader Reader;
        private readonly List<Clip> Clips = new List<Clip>();
        private int Version;
        private int KeyBudget = 1000000;

        private MuAnimationReader(BinaryReader Reader)
        {
            this.Reader = Reader;
        }

        internal static List<Clip> Read(string Path)
        {
            using (var stream = File.OpenRead(Path))
            using (var reader = new BinaryReader(stream, new UTF8Encoding(false, true)))
            {
                return new MuAnimationReader(reader).ReadModel();
            }
        }

        // Unity's material binding prefix is optional in authored MU files.
        // Only normalize for comparisons and shader lookups; never change Curve.Property.
        internal static string MaterialBindingProperty(string Property) =>
            Property != null && Property.StartsWith("material.", StringComparison.Ordinal)
                ? Property.Substring("material.".Length) : Property;

        internal static string MaterialPropertyName(string Property)
        {
            string value = MaterialBindingProperty(Property);
            if (string.IsNullOrEmpty(value)) return null;
            int suffix = value.LastIndexOf('.');
            if (suffix < 0) return value;
            if (suffix == 0 || value.Length - suffix != 2 || "rgbaxyzw".IndexOf(value[suffix + 1]) < 0)
                return null;
            return value.Substring(0, suffix);
        }

        private long Remaining => Reader.BaseStream.Length - Reader.BaseStream.Position;
        private void Skip(long Bytes)
        {
            if (Bytes < 0 || Bytes > Remaining)
                throw new InvalidDataException("Truncated MU record.");
            Reader.BaseStream.Seek(Bytes, SeekOrigin.Current);
        }

        private int Count(int Limit = 1000000)
        {
            int count = Reader.ReadInt32();
            if (count < 0 || count > Limit)
                throw new InvalidDataException("Invalid MU record count.");
            return count;
        }

        private string ReadString()
        {
            // BinaryWriter's 7-bit byte length, with a hard limit before allocation.
            int size = 0;
            for (int shift = 0; shift <= 14; shift += 7)
            {
                int b = Reader.ReadByte();
                size |= (b & 127) << shift;
                if ((b & 128) == 0)
                {
                    if (size > 65536 || size > Remaining)
                        throw new InvalidDataException("Invalid MU string length.");
                    return new UTF8Encoding(false, true).GetString(Reader.ReadBytes(size));
                }
            }
            throw new InvalidDataException("Invalid MU string length.");
        }

        private List<Clip> ReadModel()
        {
            if (Reader.ReadInt32() != 76543)
                throw new InvalidDataException("Not a binary MU model.");
            Version = Reader.ReadInt32();
            if (Version < 0 || Version > 5)
                throw new InvalidDataException("Unsupported MU version " + Version);
            ReadString(); // model name
            ReadObject("", 0);
            if (Remaining != 0)
                throw new InvalidDataException("Unexpected data after MU root.");
            return Clips;
        }

        private void ReadObject(string ParentPath, int Depth)
        {
            if (Depth > 128)
                throw new InvalidDataException("MU hierarchy is too deep.");
            string name = ReadString();
            string path = Depth == 0 ? "" : (ParentPath.Length == 0 ? name : ParentPath + "/" + name);
            Skip(40); // native position, quaternion, scale
            while (Remaining != 0)
            {
                int record = Reader.ReadInt32();
                switch (record)
                {
                    case 0: ReadObject(path, Depth + 1); break;
                    case 1: return;
                    case 2: ReadAnimation(path); break;
                    case 3: Skip(1); SkipMesh(); break;
                    case 4: Skip(16); break;
                    case 5: case 6: Skip(24); break;
                    case 7: SkipMesh(); break;
                    case 8:
                        if (Version > 0) Skip(2);
                        Skip(4L * Count()); break;
                    case 9:
                        Skip(4L * Count());
                        Skip(29);
                        int bones = Count();
                        for (int i = 0; i < bones; i++) ReadString();
                        SkipMesh(); break;
                    case 10: SkipMaterials(); break;
                    case 12:
                        int textures = Count();
                        for (int i = 0; i < textures; i++) { ReadString(); Skip(4); }
                        break;
                    case 23: Skip(Version > 1 ? 36 : 32); break;
                    case 24: ReadString(); Skip(4); break;
                    case 25: Skip(2); SkipMesh(); break;
                    case 26: Skip(17); break;
                    case 27: case 28: Skip(25); break;
                    case 29: Skip(76); break;
                    case 30: Skip(41); break;
                    case 31: Skip(290); break;
                    // Reject unknown records rather than scanning arbitrary bytes.
                    default: throw new InvalidDataException("Unsupported MU record " + record);
                }
            }
            if (Depth != 0)
                throw new InvalidDataException("Unterminated MU child.");
        }

        private void SkipMesh()
        {
            if (Reader.ReadInt32() != 13)
                throw new InvalidDataException("Missing MU mesh header.");
            int vertices = Count(20000000);
            Count(); // submesh count
            while (true)
            {
                switch (Reader.ReadInt32())
                {
                    case 14: case 17: Skip(12L * vertices); break;
                    case 15: case 16: Skip(8L * vertices); break;
                    case 18: Skip(16L * vertices); break;
                    case 19: Skip(4L * Count(60000000)); break;
                    case 20: Skip(32L * vertices); break;
                    case 21: Skip(64L * Count()); break;
                    case 22: return;
                    case 32: Skip(4L * vertices); break;
                    default: throw new InvalidDataException("Unsupported MU mesh record.");
                }
            }
        }

        private void SkipMaterials()
        {
            int count = Count(100000);
            for (int i = 0; i < count; i++)
            {
                ReadString(); // material name
                if (Version < 4)
                {
                    // Pre-v4 materials encode a fixed payload by shader ID.
                    switch (Reader.ReadInt32())
                    {
                        case 1: case 10: Skip(20); break;
                        case 2: Skip(40); break;
                        case 3: Skip(40); break;
                        case 4: Skip(60); break;
                        case 5: Skip(56); break;
                        case 6: Skip(76); break;
                        case 7: Skip(96); break;
                        case 8: Skip(24); break;
                        case 9: Skip(44); break;
                        case 11: Skip(44); break;
                        case 12: case 13: Skip(36); break;
                        case 14: case 15: Skip(40); break;
                        default: throw new InvalidDataException("Unsupported legacy MU shader.");
                    }
                    continue;
                }

                ReadString(); // shader
                int properties = Count(100000);
                for (int p = 0; p < properties; p++)
                {
                    ReadString();
                    switch (Reader.ReadInt32())
                    {
                        case 0: case 1: Skip(16); break;
                        case 2: case 3: Skip(4); break;
                        case 4: Skip(20); break;
                        default: throw new InvalidDataException("Unsupported MU material property.");
                    }
                }
            }
        }

        private void ReadAnimation(string Path)
        {
            int count = Count(4096);
            for (int i = 0; i < count; i++)
            {
                if (Clips.Count >= 4096)
                    throw new InvalidDataException("Too many MU clips.");
                var clip = new Clip { Name = ReadString(), RootPath = Path };
                Skip(28); // bounds and clip wrap
                int curves = Count(100000);
                for (int j = 0; j < curves; j++)
                {
                    var curve = new Curve { Path = ReadString(), Property = ReadString() };
                    curve.Type = Reader.ReadInt32();
                    int keys;
                    if (curve.Type == 8)
                    {
                        // Some old PartTools files omit the type and start with
                        // ClampForever. Only infer an unambiguous property family.
                        curve.PreWrap = 8;
                        curve.PostWrap = Reader.ReadInt32();
                        keys = Count();
                        curve.Type = (curve.Property.StartsWith("material.", StringComparison.Ordinal) ||
                            curve.Property.StartsWith("_", StringComparison.Ordinal)) ? 1 :
                            curve.Property.StartsWith("m_Local", StringComparison.Ordinal) ? 0 :
                            curve.Property == "m_Intensity" || curve.Property == "m_Range" ||
                            curve.Property == "m_SpotAngle" || curve.Property.StartsWith("m_Color.", StringComparison.Ordinal) ? 2 : -1;
                    }
                    else
                    {
                        curve.PreWrap = Reader.ReadInt32();
                        curve.PostWrap = Reader.ReadInt32();
                        keys = Count();
                    }
                    KeyBudget -= keys;
                    if (KeyBudget < 0 || 20L * keys > Remaining)
                        throw new InvalidDataException("Invalid MU key count.");
                    curve.Times = new float[keys];
                    curve.Values = new float[keys];
                    curve.InTangents = new float[keys];
                    curve.OutTangents = new float[keys];
                    curve.TangentModes = new int[keys];
                    for (int k = 0; k < keys; k++)
                    {
                        curve.Times[k] = Reader.ReadSingle();
                        curve.Values[k] = Reader.ReadSingle();
                        curve.InTangents[k] = Reader.ReadSingle();
                        curve.OutTangents[k] = Reader.ReadSingle();
                        curve.TangentModes[k] = Reader.ReadInt32();
                    }
                    clip.Curves.Add(curve);
                }
                Clips.Add(clip);
            }
            ReadString(); // default clip
            Skip(1); // autoplay
        }
    }
}
