using NrCore;
using SoulsFormats;

const int BaseId = 202410, TestId = 202499;
const int RequestMarker = 710090, ClipMarker = 710091, ReadyProbe = 710092, CaptureProbe = 710093;
const string HiName = "c0000_a00_hi.anibnd.dcx";
const string AnimName = "c0000.anibnd.dcx";
const string BehName = "c0000.behbnd.dcx";

if (args.Length != 4 || (args[0] != "unpack" && args[0] != "pack"))
    throw new ArgumentException("Usage: NrCuervoAirJump unpack|pack <work> <package> <vanilla-hi-binder>");

var work = Path.GetFullPath(args[1]);
var chr = Path.Combine(Path.GetFullPath(args[2]), "chr");
var hiPath = Path.GetFullPath(args[3]);
var behaviorsPath = Path.Combine(chr, BehName);
var anibndPath = Path.Combine(chr, AnimName);
var workBeh = Path.Combine(work, "behavior.hkx");

if (args[0] == "unpack")
{
    var files = new (string Archive, string Entry, string Output)[]
    {
        (Path.Combine(work, "donor_c0000.anibnd.dcx"), "skeleton.hkx", "donor-skeleton.hkx"),
        (Path.Combine(work, "donor_c0000_a000_lo.anibnd.dcx"), "a000_lo.compendium", "a000_lo.compendium"),
        (Path.Combine(work, "donor_c0000_a000_lo.anibnd.dcx"), "a000_022001.hkx", "a000_022001.hkx"),
        (anibndPath, "Skeleton.hkx", "nr-skeleton.hkx"),
        (behaviorsPath, "#7000500", "behavior.hkx"),
        (hiPath, "a00_hi.compendium", "a00_hi.compendium"),
        (hiPath, $"a000_{BaseId}.hkx", $"a000_{BaseId}.hkx"),
    };
    foreach (var group in files.GroupBy(x => x.Archive))
    {
        var binder = Load(group.Key);
        foreach (var item in group)
        {
            var entry = item.Entry[0] == '#' ? binder.Files.Single(f => f.ID == 7000500) : Find(binder, item.Entry);
            File.WriteAllBytes(Path.Combine(work, item.Output), entry.Bytes.ToArray());
        }
    }
    Console.WriteLine("Unpacked donor pose, target skeleton, wall jump, behavior and HKX compendia");
    return;
}

var hi = Load(hiPath);
var testHkx = $"a000_{TestId}.hkx";
var original = Find(hi, $"a000_{BaseId}.hkx");
var newBinderId = checked(original.ID + TestId - BaseId);
Require(!hi.Files.Any(x => x.ID == newBinderId || FileNameIs(x, testHkx)), "new HKX id must be unused");
var converted = File.ReadAllBytes(Path.Combine(work, testHkx));
var newInnerPath = original.Name.Replace($"a000_{BaseId}", $"a000_{TestId}", StringComparison.Ordinal);
Require(newInnerPath != original.Name, "new HKX path must differ");
var insertion = hi.Files.FindIndex(f => f.ID > newBinderId);
hi.Files.Insert(insertion < 0 ? hi.Files.Count : insertion,
    new BinderFile(original.Flags, newBinderId, newInnerPath, converted));

var anims = Load(anibndPath);
var taeFile = Find(anims, "a00.tae");
var tae = TAE.Read(taeFile.Bytes);
var duplicate = TAE.Read(taeFile.Bytes).Animations.Single(a => a.ID == BaseId);
Require(!tae.Animations.Any(a => a.ID == TestId), "new TAE id must be unused");
Require(duplicate.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false },
    "base TAE must read the HKX at its own id");
duplicate.ID = TestId;
duplicate.AnimFileName = duplicate.AnimFileName.Replace($"a000_{BaseId}", $"a000_{TestId}", StringComparison.Ordinal);
var diagnosticGroup = new TAE.EventGroup(67);
duplicate.EventGroups.Add(diagnosticGroup);
var diagnosticBytes = new byte[8];
System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(diagnosticBytes, ClipMarker);
duplicate.Events.Add(new TAE.Event(0.03333333f, 0.1f, 67, 0, diagnosticBytes, false) { Group = diagnosticGroup });
tae.Animations.Add(duplicate);
tae.Animations.Sort((a, b) => a.ID.CompareTo(b.ID));
taeFile.Bytes = tae.Write();

var behaviors = Load(behaviorsPath);
var graph = behaviors.Files.Single(f => f.ID == 7000500);
Require(graph.Bytes.Span.SequenceEqual(File.ReadAllBytes(workBeh)), "base behavior changed after unpack");
graph.Bytes = File.ReadAllBytes(Path.Combine(work, "behavior-patched.hkx"));

Directory.CreateDirectory(Path.Combine(work, "packed"));
var newHi = Save(hi, HiName);
var newAnims = Save(anims, AnimName);
var newBeh = Save(behaviors, BehName);
var roundHi = Load(newHi);
Require(Find(roundHi, testHkx).Bytes.Span.SequenceEqual(converted), "converted HKX round trip");
Require(Find(roundHi, $"a000_{BaseId}.hkx").Bytes.Span.SequenceEqual(original.Bytes.Span),
    "vanilla HKX is unchanged");
var roundTae = TAE.Read(Find(Load(newAnims), "a00.tae").Bytes);
var originalTae = roundTae.Animations.Single(a => a.ID == BaseId);
var newTae = roundTae.Animations.Single(a => a.ID == TestId);
Require(newTae.AnimFileName == $"a000_{TestId}.hkt" && newTae.Events.Count == originalTae.Events.Count + 1,
    "new TAE binding");
bool ClipProbe(TAE.Event e) => e.Type == 67 && e.GetParameterBytes(false).AsSpan().StartsWith(diagnosticBytes);
Require(newTae.Events.Count(ClipProbe) == 1, "clip diagnostic marker survived packing");
Require(newTae.Events.Where(e => !ClipProbe(e)).Zip(originalTae.Events).All(p =>
    p.First.Type == p.Second.Type && p.First.StartTime == p.Second.StartTime &&
    p.First.EndTime == p.Second.EndTime &&
    p.First.GetParameterBytes(false).AsSpan().TrimEnd((byte)0).SequenceEqual(
        p.Second.GetParameterBytes(false).AsSpan().TrimEnd((byte)0))), "TAE events match");
Require(Load(newBeh).Files.Single(f => f.ID == 7000500).Bytes.Span.SequenceEqual(graph.Bytes.Span),
    "behavior HKX round trip");
Console.WriteLine($"Binder round trips OK: {testHkx} (binder {newBinderId}), {originalTae.Events.Count} unchanged TAE events + diagnostic marker, behavior graph");

var regulation = Regulation.Decrypt(Path.Combine(Path.GetFullPath(args[2]), "regulation.bin"));
var effectsFile = Find(regulation, "SpEffectParam.param");
var effects = PARAM.Read(effectsFile.Bytes);
var def = PARAMDEF.XmlDeserialize(Path.Combine(RepoLayout.FindParamdefs(), "SpEffectParam.xml"), false);
effects.ApplyParamdef(def);
var probeIds = new[] { RequestMarker, ClipMarker, ReadyProbe, CaptureProbe };
foreach (var id in probeIds)
{
    Require(!ParamSet.TryFindRow(effects, id, out _), $"diagnostic SpEffect {id} must be unused");
    // Clone a proven self-applicable row, not the zero-filled PARAMDEF.
    // 710006 has only the jump-attack damage bonus; remove that bonus.
    var row = new PARAM.Row(ParamSet.FindRow(effects, 710006)) { ID = id };
    foreach (var damage in new[] { "physics", "magic", "fire", "thunder", "dark" })
        ParamSet.Set(row, damage + "AttackPowerRate", 1f);
    ParamSet.Set(row, "effectEndurance", 0.2f);
    ParamSet.Set(row, "vfxId", -1);
    effects.Rows.Add(row);
}
var effectsPath = Path.Combine(work, "SpEffectParam.param");
ParamSet.Save(effects, effectsPath);
effectsFile.Bytes = File.ReadAllBytes(effectsPath);
var regulationPath = Path.Combine(work, "packed", "regulation.bin");
SFUtil.EncryptNightreignRegulation(regulationPath, regulation, DCX.Type.DCX_ZSTD);
var roundEffects = PARAM.Read(Find(Regulation.Decrypt(regulationPath), "SpEffectParam.param").Bytes);
roundEffects.ApplyParamdef(def);
foreach (var id in probeIds)
    Require((float)ParamSet.Get(ParamSet.FindRow(roundEffects, id), "effectEndurance") == 0.2f,
        $"diagnostic SpEffect {id} round trip");
Console.WriteLine($"Regulation round trip OK: neutral jump probe markers {string.Join(", ", probeIds)}");

static BND4 Load(string path) => OodleSupport.RunWithOodle(() => BND4.Read(path));
static bool FileNameIs(BinderFile f, string name) =>
    string.Equals(Path.GetFileName(f.Name), name, StringComparison.OrdinalIgnoreCase);
static BinderFile Find(BND4 b, string file) => b.Files.Single(f => FileNameIs(f, file));
static void Require(bool ok, string message)
{
    if (!ok) throw new InvalidDataException(message);
}
string Save(BND4 binder, string name)
{
    var path = Path.Combine(work, "packed", name);
    OodleSupport.RunWithOodle(() => binder.Write(path));
    return path;
}
