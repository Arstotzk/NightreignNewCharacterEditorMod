using System.Numerics;
using System.Text;
using NrCore;
using SoulsFormats;

static class EnshaMorph
{
    public const int FaceId = 23390;

    public static (string FacePart, float[] Weights) ReadPreset(string paramDir, string defs)
    {
        var face = ParamSet.FindRow(ParamSet.Load(paramDir, defs, "FaceParam"), FaceId);
        var range = ParamSet.Load(paramDir, defs, "FaceRangeParam");
        var low = ParamSet.FindRow(range, 1);
        var high = ParamSet.FindRow(range, 2);
        int part = Convert.ToInt32(face["face_partsId"].Value);
        var weights = Enumerable.Range(0, 61).Select(i =>
        {
            string key = $"faceGeoData{i:00}";
            float span = Convert.ToSingle(high[key].Value) - Convert.ToSingle(low[key].Value);
            return (Convert.ToInt32(face[key].Value) - 128) * span / 255f;
        }).ToArray();
        return ($"fg_a_{100 + part:0000}", weights);
    }

    public static void Bake(FLVER2 flver, BND4 highPart, float[] weights)
    {
        using var egm = Open(highPart, ".egm");
        if (Encoding.ASCII.GetString(egm.ReadBytes(8)) != "FREGM002")
            throw new InvalidDataException("Expected FaceGen EGM 002.");
        int count = egm.ReadInt32();
        int modes = egm.ReadInt32() + egm.ReadInt32();
        if (count <= 0 || modes < weights.Length || 64L + modes * (4L + count * 6L) != egm.BaseStream.Length)
            throw new InvalidDataException("Invalid EGM dimensions.");
        var deltas = new Vector3[count];
        egm.BaseStream.Position = 64;
        foreach (var weight in weights)
        {
            float strength = weight * egm.ReadSingle();
            for (int i = 0; i < count; i++)
                deltas[i] += strength * new Vector3(egm.ReadInt16(), egm.ReadInt16(), -egm.ReadInt16());
        }

        using var map = Open(highPart, ".flver2tri");
        if (Encoding.ASCII.GetString(map.ReadBytes(4)) != "F2TR" ||
            map.ReadUInt16() != 0 || map.ReadUInt16() != 4)
            throw new InvalidDataException("Expected little-endian F2TR v4.");
        map.BaseStream.Position = 10;
        int headerSize = map.ReadUInt16();
        int meshCount = map.ReadUInt16();
        int entrySize = map.ReadUInt16();
        if (headerSize != 24 || entrySize != 40 || meshCount != flver.Meshes.Count)
            throw new InvalidDataException("F2TR mesh table does not match FLVER.");

        for (int i = 0; i < meshCount; i++)
        {
            var mesh = flver.Meshes[i];
            long entry = headerSize + i * entrySize;
            map.BaseStream.Position = entry + 8;
            long offset = map.ReadInt64();
            map.BaseStream.Position = entry + 32;
            int vertices = map.ReadInt32();
            if (vertices != mesh.Vertices.Count || offset < 0 || offset > map.BaseStream.Length - 2L * vertices)
                throw new InvalidDataException($"Bad FaceGen map for mesh {i}.");
            map.BaseStream.Position = offset;
            foreach (var v in mesh.Vertices)
            {
                int index = map.ReadUInt16();
                if (index >= deltas.Length)
                    throw new InvalidDataException("FaceGen vertex index outside EGM.");
                v.Position += deltas[index];
            }
        }
        Console.WriteLine($"Ensha {FaceId}: applied {weights.Count(w => w != 0)} geometry coefficients, max delta {deltas.Max(v => v.Length()):0.0000}.");
    }

    static BinaryReader Open(BND4 binder, string extension) => new(new MemoryStream(
        binder.Files.Single(f => f.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).Bytes.ToArray()));
}
