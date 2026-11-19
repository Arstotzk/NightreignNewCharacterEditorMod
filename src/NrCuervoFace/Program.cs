using System.Numerics;
using NrCore;
using SoulsFormats;

if (args.Length != 6)
{
    Console.Error.WriteLine("usage: NrCuervoFace <ER parts> <ER params> <ER paramdefs> <NR Ironeye part> <NR base materials> <generated hero assets>");
    return 1;
}

var p = args.Select(Path.GetFullPath).ToArray();
var (parts, paramDir, defs, nrPart, nrMaterials, output) = (p[0], p[1], p[2], p[3], p[4], p[5]);

var (facePart, weights) = EnshaMorph.ReadPreset(paramDir, defs);
var ironeye = ReadModel(ReadBinder(nrPart));
var nrLibrary = ReadBinder(nrMaterials);
var specs = new[]
{
    (Part: facePart, Tag: "Face", Texture: facePart.ToUpperInvariant(), Template: "face", Count: 3),
    (Part: "fc_m_0000", Tag: "Neck", Texture: "FC_M_0000", Template: "face", Count: 2),
    (Part: "fg_a_1500", Tag: "Eyes", Texture: "FG_A_1500_eye", Template: "eye", Count: 2),
    (Part: "fc_m_0000", Tag: "Arms", Texture: "FC_M_0000", Template: "face", Count: 3)
};
var skinChannels = new Dictionary<string, string> { ["_7_AlbedoMap"] = "_a", ["_0_NormalMap"] = "_n" };
var eyeChannels = new Dictionary<string, string>
{
    ["_8_AlbedoMap"] = "_a", ["_2_NormalMap"] = "_n",
    ["_4_Mask1Map"] = "_1m", ["_6_Mask3Map"] = "_3m"
};
Directory.CreateDirectory(Path.Combine(output, "parts"));
Directory.CreateDirectory(Path.Combine(output, "material"));
foreach (var spec in specs)
{
    var template = nrLibrary.Files.Single(f => BaseName(f.Name) == TemplateName(spec.Template));
    var mat = MATBIN.Read(template.Bytes);
    foreach (var channel in spec.Tag == "Eyes" ? eyeChannels : skinChannels)
        mat.Samplers.Single(s => s.Type.EndsWith(channel.Key, StringComparison.Ordinal)).Path = TextureName(spec.Tag) + channel.Value + ".tif";
    // A muted iris approximates Ensha's cloudy eyes; exact cataract and makeup need the ER runtime.
    if (spec.Tag == "Eyes")
    {
        mat.Params.Single(x => x.Name == "P_ChrCustomize__Eye__snp_0_float3_0").Value = new[] { 0.46f, 0.48f, 0.48f };
        mat.Params.Single(x => x.Name == "P_ChrCustomize__Eye__snp_0_float3_2").Value = new[] { 0.13f, 0.17f, 0.48f };
    }
    string file = Path.Combine(output, "material", MaterialName(spec.Tag) + ".matbin");
    var bytes = mat.Write();
    MATBIN.Read(bytes);
    File.WriteAllBytes(file, bytes);
}

const float faceRecess = 0.020f;
const float cuffCut = 0.320f;
foreach (var armor in new[] { "hd_m_1450", "bd_m_1450" })
foreach (var lod in new[] { "", "_l" })
{
    bool torso = armor == "bd_m_1450";
    var activeSpecs = specs.Where(s => torso == (s.Tag == "Arms")).ToArray();
    string filename = $"{armor}{lod}.partsbnd.dcx";
    var binder = ReadBinder(Path.Combine(parts, filename));
    var entry = ModelEntry(binder);
    var helmet = FLVER2.Read(entry.Bytes);
    var textureEntry = TextureEntry(binder);
    var textures = TPF.Read(textureEntry.Bytes);
    int originalMeshes = helmet.Meshes.Count;
    int head = helmet.Nodes.FindIndex(n => n.Name == "Head");
    int neck = helmet.Nodes.FindIndex(n => n.Name == "Neck");
    int renderNode = torso
        ? helmet.Meshes.First(m => helmet.Nodes[m.NodeIndex].Name == "BD_Inner").NodeIndex
        : helmet.Meshes.First(m => BaseName(helmet.Materials[m.MaterialIndex].MTD) == "P[HD_M_1450]_Other").NodeIndex;
    if (!torso && (head is < 0 or > byte.MaxValue || neck is < 0 or > byte.MaxValue))
        throw new InvalidDataException("Mask must have usable Head and Neck bones.");

    var faceSeam = new Dictionary<Vector3, Vector3>();
    foreach (var spec in activeSpecs)
    {
        var part = ReadBinder(Path.Combine(parts, spec.Part + lod + ".partsbnd.dcx"));
        var donor = ReadModel(part);
        var neutralFace = spec.Tag == "Face"
            ? donor.Meshes.SelectMany(m => m.Vertices).Select(v => v.Position).ToArray() : null;
        if (spec.Tag is "Face" or "Eyes")
            EnshaMorph.Bake(donor, lod == "" ? part : ReadBinder(Path.Combine(parts, spec.Part + ".partsbnd.dcx")), weights);
        if (neutralFace != null)
        {
            int i = 0;
            foreach (var m in donor.Meshes)
            foreach (var v in m.Vertices)
            {
                if (BaseName(donor.Materials[m.MaterialIndex].MTD) == $"P[{spec.Texture}]_Face")
                    faceSeam.TryAdd(neutralFace[i], v.Position);
                i++;
            }
        }
        var partTextures = TPF.Read(TextureEntry(part).Bytes);
        foreach (string suffix in (spec.Tag == "Eyes" ? eyeChannels : skinChannels).Values)
        {
            var texture = partTextures.Textures.Single(t => t.Name.Equals(spec.Texture + suffix + lod, StringComparison.OrdinalIgnoreCase));
            texture.Name = TextureName(spec.Tag) + suffix;
            textures.Textures.Add(texture);
        }

        var template = ironeye.Materials.Single(m => BaseName(m.MTD) == TemplateName(spec.Template));
        var templateMesh = ironeye.Meshes.First(m => ironeye.Materials[m.MaterialIndex] == template);
        var buffers = templateMesh.VertexBuffers.Select(b =>
        {
            int index = helmet.BufferLayouts.Count;
            helmet.BufferLayouts.Add(ironeye.BufferLayouts[b.LayoutIndex]);
            return index;
        }).ToArray();
        int materialIndex = helmet.Materials.Count;
        helmet.Materials.Add(new FLVER2.Material
        {
            Name = MaterialName(spec.Tag),
            MTD = template.MTD.Replace(TemplateName(spec.Template), MaterialName(spec.Tag), StringComparison.Ordinal),
            GXIndex = helmet.GXLists.Count,
            Textures = template.Textures
        });
        helmet.GXLists.Add(ironeye.GXLists[template.GXIndex]);

        var meshes = donor.Meshes.Where(m => spec.Tag switch
        {
            "Face" => BaseName(donor.Materials[m.MaterialIndex].MTD) == $"P[{spec.Texture}]_Face",
            "Neck" => IsBodySkin(donor, m)
                && m.Vertices.Min(v => v.Position.Y) > 1.45f
                && m.Vertices.Max(v => Math.Abs(v.Position.X)) < 0.09f,
            "Arms" => IsBodySkin(donor, m)
                && m.Vertices.Max(v => Math.Abs(v.Position.X)) is > 0.26f and < 0.47f
                && m.Vertices.Min(v => v.Position.Y) > 1.09f
                && m.Vertices.Max(v => v.Position.Y) < 1.47f,
            _ => true
        }).ToArray();
        if (meshes.Length != spec.Count)
            throw new InvalidDataException($"Expected {spec.Count} meshes for {spec.Tag}, found {meshes.Length}.");

        foreach (var mesh in meshes)
        {
            var eyeCenter = spec.Tag == "Eyes"
                ? (mesh.Vertices.Select(v => v.Position).Aggregate(Vector3.Min)
                    + mesh.Vertices.Select(v => v.Position).Aggregate(Vector3.Max)) / 2 : Vector3.Zero;
            mesh.MaterialIndex = materialIndex;
            mesh.NodeIndex = renderNode;
            mesh.VertexBuffers = buffers.Select(index => new FLVER2.VertexBuffer(index)).ToList();
            if (spec.Tag == "Arms")
                TrimInsideCuff(mesh, cuffCut);
            foreach (var v in mesh.Vertices)
            {
                if (spec.Tag == "Arms")
                {
                    v.Position = FitUnderCuff(v.Position, cuffCut);
                    for (int i = 0; i < 4; i++)
                    {
                        if (v.BoneWeights[i] == 0) { v.BoneIndices[i] = 0; continue; }
                        int from = v.BoneIndices[i], mapped = -1;
                        while (from >= 0 && mapped < 0)
                        {
                            string name = donor.Nodes[from].Name;
                            mapped = helmet.Nodes.FindIndex(n => n.Name == name && IsEnabledBone(n));
                            from = donor.Nodes[from].ParentIndex;
                        }
                        if (mapped is < 0 or > byte.MaxValue)
                            throw new InvalidDataException($"No active destination for {donor.Nodes[v.BoneIndices[i]].Name} in {filename}.");
                        v.BoneIndices[i] = mapped;
                    }
                }
                else if (spec.Tag == "Neck")
                {
                    // The stock head and neck share a ring. Use one transform and one weight
                    // function for both, then snap the head's front rim to the morphed face.
                    var pos = v.Position;
                    float headWeight = Smooth((pos.Y - 1.49f) / 0.045f);
                    float rear = Smooth((pos.Z + 0.012f) / 0.043f);
                    pos.X *= 1 - 0.23f * rear;
                    pos.Z = pos.Z * (1 - 0.55f * rear) + faceRecess * headWeight * (1 - rear);
                    pos.Y -= 0.010f * rear * Smooth((pos.Y - 1.59f) / 0.1f);
                    foreach (var (neutral, morphed) in faceSeam)
                    {
                        if (Vector3.DistanceSquared(neutral, v.Position) > 0.0002f * 0.0002f) continue;
                        pos = morphed + new Vector3(0, 0, faceRecess);
                        headWeight = 1;
                        break;
                    }
                    v.Position = pos;
                    v.BoneIndices[0] = head;
                    v.BoneIndices[1] = neck;
                    v.BoneIndices[2] = v.BoneIndices[3] = head;
                    v.BoneWeights[0] = headWeight;
                    v.BoneWeights[1] = 1 - headWeight;
                    v.BoneWeights[2] = v.BoneWeights[3] = 0;
                }
                else
                {
                    if (spec.Tag == "Eyes")
                        v.Position = eyeCenter + 0.90f * (v.Position - eyeCenter) + new Vector3(0, 0, 0.025f);
                    else
                        v.Position.Z += faceRecess;
                    for (int i = 0; i < 4; i++)
                    {
                        v.BoneIndices[i] = head;
                        v.BoneWeights[i] = i == 0 ? 1 : 0;
                    }
                }
            }
            mesh.BoneIndices.Clear();
            if (mesh.BoundingBox != null)
            {
                mesh.BoundingBox.Min = mesh.Vertices.Select(v => v.Position).Aggregate(Vector3.Min);
                mesh.BoundingBox.Max = mesh.Vertices.Select(v => v.Position).Aggregate(Vector3.Max);
            }
            helmet.Meshes.Add(mesh);
        }
    }

    entry.Bytes = helmet.Write();
    textureEntry.Bytes = textures.Write();
    string result = Path.Combine(output, "parts", filename);
    OodleSupport.RunWithOodle(() => binder.Write(result));
    var written = ReadBinder(result);
    var reopened = ReadModel(written);
    if (reopened.Meshes.Count != originalMeshes + activeSpecs.Sum(s => s.Count)
        || !reopened.Meshes.Take(originalMeshes).SelectMany(m => m.Vertices).Select(v => v.Position)
            .SequenceEqual(helmet.Meshes.Take(originalMeshes).SelectMany(m => m.Vertices).Select(v => v.Position))
        || reopened.Meshes.Skip(originalMeshes).Any(m => m.Vertices.Any(v =>
            Enumerable.Range(0, 4).Any(i => v.BoneIndices[i] < 0 || v.BoneIndices[i] >= reopened.Nodes.Count)))
        || torso && reopened.Meshes.Skip(originalMeshes).Any(m => m.Vertices.Any(v =>
            Enumerable.Range(0, 4).Any(i => v.BoneWeights[i] > 0 && !IsEnabledBone(reopened.Nodes[v.BoneIndices[i]]))))
        || TPF.Read(TextureEntry(written).Bytes).Textures.Count != textures.Textures.Count)
        throw new InvalidDataException($"Mesh or texture validation failed after reopening {result}.");
    Console.WriteLine($"{filename}: preserved {originalMeshes} armor meshes; added {activeSpecs.Sum(s => s.Count)} skin meshes.");
}

return 0;

static string TemplateName(string tag) => $"P[BD_M_5020]_{tag}";
static string MaterialName(string tag) => $"P[Cuervo]_Ensha{tag}";
static string TextureName(string tag) => $"Cuervo_Ensha_{tag}";
static bool IsBodySkin(FLVER2 model, FLVER2.Mesh mesh) =>
    BaseName(model.Materials[mesh.MaterialIndex].MTD) == "P[FC_M_0000]_Body";
static bool IsEnabledBone(FLVER.Node node) => (node.Flags & FLVER.Node.NodeFlags.Bone) != 0
    && (node.Flags & FLVER.Node.NodeFlags.Disabled) == 0;
static (Vector3 Shoulder, Vector3 Axis, float Along) ArmCoordinates(Vector3 position)
{
    float side = MathF.CopySign(1, position.X);
    var shoulder = new Vector3(side * 0.172f, 1.391f, 0.034f);
    var axis = Vector3.Normalize(new Vector3(side, -1, 0));
    return (shoulder, axis, Vector3.Dot(position - shoulder, axis));
}
static void TrimInsideCuff(FLVER2.Mesh mesh, float cutoff)
{
    var beyond = mesh.Vertices.Select(v => ArmCoordinates(v.Position).Along >= cutoff).ToArray();
    if (!beyond.Any(x => x)) return;

    // Drop distal polygons in every render pass and LOD. Crossing triangles
    // retain their boundary vertices, which are pulled back to the cut plane.
    // Do not cap the cut: the original cuff covers this open seam.
    foreach (var faceSet in mesh.FaceSets)
    {
        var triangles = faceSet.Triangulate(mesh.Vertices.Count < ushort.MaxValue);
        var kept = new List<int>(triangles.Count);
        for (int i = 0; i < triangles.Count; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (beyond[a] && beyond[b] && beyond[c]) continue;
            kept.Add(a);
            kept.Add(b);
            kept.Add(c);
        }
        if (triangles.Count > 0 && kept.Count == 0)
            throw new InvalidDataException("Cuff cut removed a whole arm faceset.");
        faceSet.TriangleStrip = false;
        faceSet.Indices = kept;
    }
}
static Vector3 FitUnderCuff(Vector3 position, float cutoff)
{
    var (shoulder, axis, along) = ArmCoordinates(position);
    var radial = position - shoulder - axis * along;
    float inset = Smooth((along - 0.19f) / 0.11f);
    return shoulder + axis * Math.Min(along, cutoff) + radial * (1 - 0.36f * inset);
}
static float Smooth(float t)
{
    t = Math.Clamp(t, 0, 1);
    return t * t * (3 - 2 * t);
}
static string BaseName(string path) => Path.GetFileNameWithoutExtension(path);
static BND4 ReadBinder(string file) => OodleSupport.RunWithOodle(() => BND4.Read(file));
static FLVER2 ReadModel(BND4 binder) => FLVER2.Read(ModelEntry(binder).Bytes);
static BinderFile ModelEntry(BND4 binder) => binder.Files.Single(f => f.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase));
static BinderFile TextureEntry(BND4 binder) => binder.Files.Single(f => f.Name.EndsWith(".tpf", StringComparison.OrdinalIgnoreCase));
