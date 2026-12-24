// Standalone fixture tests for the production MU reader, without KSP or Unity.
// dotnet run --project Tests/MuAnimationReaderTests
using System;
using System.IO;
using PartSculptor;

internal static class Program
{
    private static void Check(bool Condition, string Description)
    {
        if (!Condition) throw new Exception(Description);
    }

    private static void Transform(BinaryWriter Writer, string Name)
    {
        Writer.Write(Name);
        Writer.Write(new byte[40]);
        Writer.Write(24);
        Writer.Write("Untagged");
        Writer.Write(0);
    }

    private static void Curve(BinaryWriter Writer, string Path, string Property, int Type, bool OmittedType = false)
    {
        Writer.Write(Path);
        Writer.Write(Property);
        if (!OmittedType) Writer.Write(Type);
        Writer.Write(8); // pre wrap
        Writer.Write(2); // post wrap
        Writer.Write(2); // keys
        Writer.Write(0f); Writer.Write(0f); Writer.Write(0f); Writer.Write(float.PositiveInfinity); Writer.Write(3);
        Writer.Write(1f); Writer.Write(2f); Writer.Write(1.25f); Writer.Write(0.5f); Writer.Write(0);
    }

    private static void Fixture(string Path, int Version, bool OmittedType = false, bool RootEnd = false)
    {
        using var w = new BinaryWriter(File.Create(Path));
        w.Write(76543);
        w.Write(Version);
        w.Write("fixture");
        Transform(w, "root");
        w.Write(0);
        Transform(w, "lamp");
        w.Write(23); w.Write(new byte[Version > 1 ? 36 : 32]); // light
        w.Write(7); w.Write(13); w.Write(3); w.Write(1); // mesh with one triangle
        w.Write(14); w.Write(new byte[36]);
        w.Write(32); w.Write(new byte[12]);
        w.Write(19); w.Write(3); w.Write(new byte[12]); w.Write(22);
        w.Write(8); if (Version > 0) { w.Write((byte)1); w.Write((byte)1); }
        w.Write(1); w.Write(0); // renderer
        w.Write(2); w.Write(1); w.Write("LightAnimation");
        w.Write(new byte[24]); w.Write(8); w.Write(4);
        Curve(w, "", "m_Intensity", 2, OmittedType);
        Curve(w, "", "material._EmissiveColor.g", 1);
        Curve(w, "", "_EmissiveColor.r", 1, OmittedType);
        Curve(w, "", "m_LocalPosition.x", 0);
        w.Write("LightAnimation"); w.Write((byte)0);
        w.Write(1); // child end
        w.Write(10); w.Write(1); w.Write("lens");
        if (Version >= 4)
        {
            w.Write("KSP/Emissive/Diffuse"); w.Write(2);
            w.Write("_EmissiveColor"); w.Write(0); w.Write(new byte[16]);
            w.Write("_MainTex"); w.Write(4); w.Write(new byte[20]);
        }
        else
        {
            w.Write(5); w.Write(new byte[56]);
        }
        w.Write(12); w.Write(1); w.Write("texture"); w.Write(0);
        if (RootEnd) w.Write(1);
    }

    private static void Invalid(string Path)
    {
        try
        {
            MuAnimationReader.Read(Path);
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException) { return; }
        throw new Exception("Malformed fixture was accepted");
    }

    private static void Main()
    {
        string path = Path.GetTempFileName();
        try
        {
            foreach (int version in new[] { 0, 1, 3, 4, 5 })
            {
                Fixture(path, version, OmittedType: version == 3, RootEnd: version == 5);
                var clips = MuAnimationReader.Read(path);
                Check(clips.Count == 1 && clips[0].Name == "LightAnimation", "clip name");
                Check(clips[0].RootPath == "lamp", "nested animation root");
                Check(clips[0].Curves.Count == 4, "curve count");
                var curve = clips[0].Curves[0];
                Check(curve.Type == 2 && curve.Property == "m_Intensity", "light binding type");
                Check(curve.PreWrap == 8 && curve.PostWrap == 2, "curve wrapping");
                Check(curve.Times[1] == 1f && curve.Values[1] == 2f, "authored time/value");
                Check(float.IsPositiveInfinity(curve.OutTangents[0]) && curve.InTangents[1] == 1.25f &&
                    curve.OutTangents[1] == 0.5f && curve.TangentModes[0] == 3, "authored tangents");
                Check(clips[0].Curves[1].Type == 1 && clips[0].Curves[2].Type == 1 && clips[0].Curves[3].Type == 0, "material/transform bindings");
                Check(clips[0].Curves[1].Property == "material._EmissiveColor.g", "prefixed material property retained verbatim");
                Check(clips[0].Curves[2].Property == "_EmissiveColor.r", "stock bare material property retained verbatim");
                Check(MuAnimationReader.MaterialPropertyName(clips[0].Curves[1].Property) == "_EmissiveColor" &&
                    MuAnimationReader.MaterialPropertyName(clips[0].Curves[2].Property) == "_EmissiveColor", "both spellings resolve to the same shader property");
                Check(MuAnimationReader.MaterialBindingProperty("material._EmissiveColor.r") ==
                    MuAnimationReader.MaterialBindingProperty("_EmissiveColor.r"), "both spellings identify the same component");
                Check(MuAnimationReader.MaterialPropertyName("_EmissiveColor.bad") == null &&
                    MuAnimationReader.MaterialPropertyName("material.") == null, "invalid property suffix rejected");
            }
            Fixture(path, 5);
            using (var stream = File.OpenWrite(path)) stream.SetLength(stream.Length - 1);
            Invalid(path);
            Fixture(path, 5);
            using (var w = new BinaryWriter(File.Open(path, FileMode.Append))) w.Write(999);
            Invalid(path);
            File.WriteAllBytes(path, new byte[] { 0, 0, 0, 0 });
            Invalid(path);
            Console.WriteLine("PASS: MU authored light animation fixtures");
        }
        finally { File.Delete(path); }
    }
}
