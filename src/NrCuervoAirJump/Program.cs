using NrCore;
using SoulsFormats;
using System.Buffers.Binary;

const int BaseId = 202410, TestId = 202499;
const int WallVelocity = 500, CuervoVelocity = 20500;
const int DashId = 202990, DashVelocity = 20501, DashLiftVelocity = 20509, WallBoostVelocity = 20520;
int[] dashAngles = [0, 45, 90, 135, 180, -135, -90, -45];
var wallKicks = new Dictionary<int, int> { [202410] = 202980, [202411] = 202981, [202420] = 202982 };
const float DashSpeed = 7.2f, DashLift = 1.85f;
const float DashDuration = 0.55f;
const int StandardRollId = 27100, DodgeFlag = 8, RaptorMistId = 40000, FeatherFfx = 440705;
const int StationaryWallSource = 202420, StationaryFollowup = 202983, BoostedStationaryFollowup = 202984;
const int JumpFeatherProtection = 710049;
const float JumpTakeoffTime = 1f / 30f;
int[] dashLiftFrames = [3, 5, 7, 9, 11, 13, 15];
const int RequestMarker = 710090, ClipMarker = 710091, ReadyProbe = 710092, CaptureProbe = 710093;
const int DashInputProbe = 710094, DashStartProbe = 710095, DashClipProbe = 710096;
const int WallKickProbe = 710104;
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
    var donorDash = Path.Combine(work, "donor_c0000_a000_md.anibnd.dcx");
    var files = new List<(string Archive, string Entry, string Output)>
    {
        (Path.Combine(work, "donor_c0000.anibnd.dcx"), "skeleton.hkx", "donor-skeleton.hkx"),
        (Path.Combine(work, "donor_c0000_a000_lo.anibnd.dcx"), "a000_lo.compendium", "a000_lo.compendium"),
        (Path.Combine(work, "donor_c0000_a000_lo.anibnd.dcx"), "a000_022001.hkx", "a000_022001.hkx"),
        (donorDash, "a000_md.compendium", "a000_md.compendium"),
        (donorDash, "a000_114000.hkx", "a000_114000.hkx"),
        (anibndPath, "Skeleton.hkx", "nr-skeleton.hkx"),
        (behaviorsPath, "#7000500", "behavior.hkx"),
        (hiPath, "a00_hi.compendium", "a00_hi.compendium"),
        (hiPath, $"a000_{BaseId}.hkx", $"a000_{BaseId}.hkx"),
        (hiPath, "a000_202411.hkx", "a000_202411.hkx"),
        (hiPath, "a000_202420.hkx", "a000_202420.hkx"),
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
var original = Find(hi, $"a000_{BaseId}.hkx");
var clips = new Dictionary<string, byte[]>();
var wallSources = wallKicks.ToDictionary(pair => pair.Value, pair => pair.Key);
wallSources.Add(StationaryFollowup, StationaryWallSource);
wallSources.Add(BoostedStationaryFollowup, StationaryWallSource);
foreach (int id in Enumerable.Range(DashId, dashAngles.Length).Prepend(TestId).Concat(wallSources.Keys).Order())
{
    var name = $"a000_{id}.hkx";
    var isWallKick = wallSources.TryGetValue(id, out var wallSource);
    var sourceId = isWallKick ? wallSource : BaseId;
    var source = isWallKick ? Find(hi, $"a000_{sourceId}.hkx") : original;
    var binderId = checked(source.ID + id - sourceId);
    Require(!hi.Files.Any(x => x.ID == binderId || FileNameIs(x, name)), $"HKX {id} must be unused");
    var bytes = isWallKick ? source.Bytes.ToArray() : File.ReadAllBytes(Path.Combine(work, name));
    clips.Add(name, bytes);
    var innerPath = source.Name.Replace($"a000_{sourceId}", $"a000_{id}", StringComparison.Ordinal);
    Require(innerPath != source.Name, "new HKX path must differ");
    var insertion = hi.Files.FindIndex(f => f.ID > binderId);
    hi.Files.Insert(insertion < 0 ? hi.Files.Count : insertion,
        new BinderFile(source.Flags, binderId, innerPath, bytes));
}

var anims = Load(anibndPath);
var taeFile = Find(anims, "a00.tae");
var tae = TAE.Read(taeFile.Bytes);
var vanillaTae = TAE.Read(taeFile.Bytes);
var duplicate = vanillaTae.Animations.Single(a => a.ID == BaseId);
Require(!tae.Animations.Any(a => a.ID == TestId), "new TAE id must be unused");
Require(duplicate.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false },
    "base TAE must read the HKX at its own id");
duplicate.ID = TestId;
var impulse = duplicate.Events.Single(e => e.Type == 530);
var impulseBytes = impulse.GetParameterBytes(false).ToArray();
Require(BinaryPrimitives.ReadInt32LittleEndian(impulseBytes) == WallVelocity, "expected wall kick velocity");
BinaryPrimitives.WriteInt32LittleEndian(impulseBytes, CuervoVelocity);
MoveTakeoff(duplicate, impulse, JumpTakeoffTime, impulseBytes);
duplicate.AnimFileName = duplicate.AnimFileName.Replace($"a000_{BaseId}", $"a000_{TestId}", StringComparison.Ordinal);
var diagnosticGroup = new TAE.EventGroup(67);
duplicate.EventGroups.Add(diagnosticGroup);
var diagnosticBytes = new byte[8];
System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(diagnosticBytes, ClipMarker);
duplicate.Events.Add(new TAE.Event(JumpTakeoffTime, 0.1f, 67, 0, diagnosticBytes, false) { Group = diagnosticGroup });
AddJumpProtection(duplicate);
tae.Animations.Add(duplicate);
var wallAnim = tae.Animations.Single(a => a.ID == BaseId);
// Keep native jump and landing guards alive through the dash's custom TAE.
var dashJumpGuards = new[] { 145, 98 }.Select(id => wallAnim.Events.Single(e =>
    e.Type == 66 && BinaryPrimitives.ReadInt32LittleEndian(e.GetParameterBytes(false)) == id)).ToArray();
var rollInvincibility = tae.Animations.Single(a => a.ID == StandardRollId).Events.Single(e =>
    e.Type == 0 && e.StartTime == 0f && BinaryPrimitives.ReadInt32LittleEndian(e.GetParameterBytes(false)) == DodgeFlag);
var rollFlagBytes = rollInvincibility.GetParameterBytes(false);
var feathers = TAE.Read(Find(anims, "a757.tae").Bytes).Animations.Single(a => a.ID == RaptorMistId).Events.Single(e =>
    e.Type == 96 && BinaryPrimitives.ReadInt32LittleEndian(e.GetParameterBytes(false)) == FeatherFfx);
var featherBytes = feathers.GetParameterBytes(false);
for (int sector = 0; sector < dashAngles.Length; sector++)
{
    var id = DashId + sector;
    Require(!tae.Animations.Any(a => a.ID == id), $"TAE {id} must be unused");
    var dash = new TAE.Animation(id, wallAnim.MiniHeader, $"a000_{id}.hkt");
    var velocityGroup = new TAE.EventGroup(530);
    dash.EventGroups.Add(velocityGroup);
    foreach (var frame in dashLiftFrames.Prepend(1))
    {
        var bytes = impulseBytes.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes, frame == 1 ? DashVelocity + sector : DashLiftVelocity);
        dash.Events.Add(new TAE.Event(frame / 30f, (frame + 1) / 30f, 530, impulse.Unk04, bytes, false) { Group = velocityGroup });
    }
    var marker = new byte[8];
    BinaryPrimitives.WriteInt32LittleEndian(marker, DashClipProbe + sector);
    foreach (var guard in dashJumpGuards)
        AddDashEvent(dash, guard.Type, 0f, DashDuration, guard.Unk04, guard.GetParameterBytes(false));
    AddDashEvent(dash, 0, 0f, rollInvincibility.EndTime, rollInvincibility.Unk04, rollFlagBytes);
    AddDashEvent(dash, 96, 1f / 30f, 7f / 30f, feathers.Unk04, featherBytes);
    AddDashEvent(dash, 67, 1f / 30f, 3f / 30f, 0, marker);
    tae.Animations.Add(dash);
}
var boostedVelocities = new Dictionary<int, int>();
var wallProbe = new byte[8];
BinaryPrimitives.WriteInt32LittleEndian(wallProbe, WallKickProbe);
// Keep wall takeoffs separate from the copy used to synthesize the air jump.
var wallTae = TAE.Read(taeFile.Bytes);
foreach (var (sourceId, id) in wallKicks)
{
    var kick = wallTae.Animations.Single(a => a.ID == sourceId);
    Require(!tae.Animations.Any(a => a.ID == id) &&
        kick.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false }, $"wall kick TAE {id}");
    kick.ID = id;
    kick.AnimFileName = $"a000_{id}.hkt";
    var takeoff = kick.Events.Single(e => e.Type == 530);
    var bytes = takeoff.GetParameterBytes(false).ToArray();
    var oldVelocity = BinaryPrimitives.ReadInt32LittleEndian(bytes);
    if (!boostedVelocities.TryGetValue(oldVelocity, out var boosted))
    {
        boosted = WallBoostVelocity + boostedVelocities.Count;
        boostedVelocities.Add(oldVelocity, boosted);
    }
    BinaryPrimitives.WriteInt32LittleEndian(bytes, boosted);
    float start = Math.Min(takeoff.StartTime, JumpTakeoffTime);
    MoveTakeoff(kick, takeoff, start, bytes);
    AddDashEvent(kick, 67, start, 0.1f + start, 0, wallProbe);
    tae.Animations.Add(kick);
}
foreach (var id in new[] { StationaryFollowup, BoostedStationaryFollowup })
{
    var kick = TAE.Read(taeFile.Bytes).Animations.Single(a => a.ID == StationaryWallSource);
    Require(!tae.Animations.Any(a => a.ID == id) &&
        kick.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false }, $"stationary TAE {id}");
    kick.ID = id;
    kick.AnimFileName = $"a000_{id}.hkt";
    var takeoff = kick.Events.Single(e => e.Type == 530);
    var bytes = takeoff.GetParameterBytes(false).ToArray();
    if (id == BoostedStationaryFollowup)
        BinaryPrimitives.WriteInt32LittleEndian(bytes, boostedVelocities[BinaryPrimitives.ReadInt32LittleEndian(bytes)]);
    MoveTakeoff(kick, takeoff, JumpTakeoffTime, bytes);
    AddDashEvent(kick, 67, JumpTakeoffTime, 0.1f, 0, diagnosticBytes);
    AddJumpProtection(kick);
    tae.Animations.Add(kick);
}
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
foreach (var (name, bytes) in clips)
    Require(Find(roundHi, name).Bytes.Span.SequenceEqual(bytes), $"converted HKX round trip: {name}");
Require(Find(roundHi, $"a000_{BaseId}.hkx").Bytes.Span.SequenceEqual(original.Bytes.Span),
    "vanilla HKX is unchanged");
var roundTae = TAE.Read(Find(Load(newAnims), "a00.tae").Bytes);
var originalTae = roundTae.Animations.Single(a => a.ID == BaseId);
var newTae = roundTae.Animations.Single(a => a.ID == TestId);
Require(newTae.AnimFileName == $"a000_{TestId}.hkt" && newTae.Events.Count == originalTae.Events.Count + 2,
    "new TAE binding");
bool ClipProbe(TAE.Event e) => e.Type == 67 && e.GetParameterBytes(false).AsSpan().StartsWith(diagnosticBytes);
Require(newTae.Events.Count(ClipProbe) == 1, "clip diagnostic marker survived packing");
Require(newTae.Events.Where(e => !ClipProbe(e) && !IsJumpProtection(e)).Zip(originalTae.Events).All(p =>
    p.First.Type == p.Second.Type && (p.Second.Type == 530 ||
        p.First.StartTime == p.Second.StartTime && p.First.EndTime == p.Second.EndTime) &&
    p.First.GetParameterBytes(false).AsSpan().TrimEnd((byte)0).SequenceEqual((p.Second.Type == 530
        ? impulseBytes : p.Second.GetParameterBytes(false)).AsSpan().TrimEnd((byte)0))), "TAE events match");
VerifyJumpTakeoff(newTae, CuervoVelocity);
Require(BinaryPrimitives.ReadInt32LittleEndian(originalTae.Events.Single(e => e.Type == 530)
    .GetParameterBytes(false)) == WallVelocity, "vanilla wall kick velocity binding unchanged");
Require(Load(newBeh).Files.Single(f => f.ID == 7000500).Bytes.Span.SequenceEqual(graph.Bytes.Span),
    "behavior HKX round trip");
for (int sector = 0; sector < dashAngles.Length; sector++)
{
    var id = DashId + sector;
    var roundDash = roundTae.Animations.Single(a => a.ID == id);
    var dashVelocities = roundDash.Events.Where(e => e.Type == 530).OrderBy(e => e.StartTime).ToArray();
    Require(roundDash.AnimFileName == $"a000_{id}.hkt" &&
        roundDash.Events.Count == dashLiftFrames.Length + dashJumpGuards.Length + 4 &&
        dashVelocities.Select(e => (int)MathF.Round(e.StartTime * 30)).SequenceEqual(dashLiftFrames.Prepend(1)) &&
        dashVelocities.Select(e => BinaryPrimitives.ReadInt32LittleEndian(e.GetParameterBytes(false)))
            .SequenceEqual(Enumerable.Repeat(DashLiftVelocity, dashLiftFrames.Length).Prepend(DashVelocity + sector)),
        $"dash TAE launch and lift impulses {id}");
    var dashIframes = roundDash.Events.Single(e => e.Type == 0);
    Require(roundDash.Events.Where(e => e.Type == 66 && e.StartTime == 0f &&
        MathF.Abs(e.EndTime - DashDuration) < 0.001f)
        .Select(e => BinaryPrimitives.ReadInt32LittleEndian(e.GetParameterBytes(false))).SequenceEqual(new[] { 145, 98 }),
        "native jump and landing guards span the dash");
    Require(dashIframes.StartTime == 0f && dashIframes.EndTime == rollInvincibility.EndTime &&
        dashIframes.GetParameterBytes(false).AsSpan().StartsWith(rollFlagBytes), "dash roll i-frames");
    var dashFeathers = roundDash.Events.Single(e => e.Type == 96);
    Require(MathF.Abs(dashFeathers.StartTime - 1f / 30f) < 0.001f &&
        dashFeathers.GetParameterBytes(false).AsSpan().StartsWith(featherBytes), "dash feather FFX");
    Require(BinaryPrimitives.ReadInt32LittleEndian(roundDash.Events.Single(e => e.Type == 67)
        .GetParameterBytes(false)) == DashClipProbe + sector, "dash TAE marker");
}
foreach (var (sourceId, id) in wallKicks)
{
    var source = roundTae.Animations.Single(a => a.ID == sourceId);
    var boosted = roundTae.Animations.Single(a => a.ID == id);
    var sourceKick = source.Events.Single(e => e.Type == 530);
    var boostedKick = boosted.Events.Single(e => e.Type == 530);
    Require(source.Events.Count + 1 == boosted.Events.Count &&
        MathF.Abs(boostedKick.StartTime - Math.Min(sourceKick.StartTime, JumpTakeoffTime)) < 0.001f &&
        boosted.AnimFileName == $"a000_{id}.hkt" &&
        BinaryPrimitives.ReadInt32LittleEndian(boostedKick.GetParameterBytes(false)) ==
        boostedVelocities[BinaryPrimitives.ReadInt32LittleEndian(sourceKick.GetParameterBytes(false))],
        $"boosted wall kick TAE {id}");
    Require(boosted.Events.Count(e => e.Type == 67 && e.GetParameterBytes(false).AsSpan().StartsWith(wallProbe)) == 1,
        $"boosted wall kick marker {id}");
}
var stationarySource = roundTae.Animations.Single(a => a.ID == StationaryWallSource);
var stationaryVelocity = BinaryPrimitives.ReadInt32LittleEndian(stationarySource.Events.Single(e => e.Type == 530)
    .GetParameterBytes(false));
VerifyJumpTakeoff(roundTae.Animations.Single(a => a.ID == StationaryFollowup), stationaryVelocity);
VerifyJumpTakeoff(roundTae.Animations.Single(a => a.ID == BoostedStationaryFollowup), boostedVelocities[stationaryVelocity]);
Console.WriteLine($"Binder round trips OK: {clips.Count} clips, TAE 530 dash rows and behavior graph");

var regulation = Regulation.Decrypt(Path.Combine(Path.GetFullPath(args[2]), "regulation.bin"));
const string velocityParam = "ChrPhysicsVelocityChangeParam";
var velocityFile = Find(regulation, velocityParam + ".param");
var velocityDef = PARAMDEF.XmlDeserialize(Path.Combine(RepoLayout.FindParamdefs(), velocityParam + ".xml"), false);
var velocities = PARAM.Read(velocityFile.Bytes);
velocities.ApplyParamdef(velocityDef);
Require(!ParamSet.TryFindRow(velocities, CuervoVelocity, out _), "Cuervo velocity ID already used");
var wall = ParamSet.FindRow(velocities, WallVelocity);
var launch = new PARAM.Row(wall) { ID = CuervoVelocity };
// Start at the tested double-strength impulse, then target 85% of its height
// and range. At equal landing elevation, both scale with the square of a
// common velocity multiplier.
var launchVelocityScale = MathF.Sqrt(2f * 0.85f);
var axes = new[] { "horizontalVelocityChange", "verticalVelocityChange" };
foreach (var axis in axes)
    ParamSet.Set(launch, axis, (float)ParamSet.Get(wall, axis) * launchVelocityScale);
velocities.Rows.Add(launch);
foreach (var id in Enumerable.Range(DashVelocity, dashAngles.Length).Append(DashLiftVelocity))
{
    Require(!ParamSet.TryFindRow(velocities, id, out _), $"dash velocity row {id} must be unused");
    var dashImpulse = new PARAM.Row(wall) { ID = id };
    var liftOnly = id == DashLiftVelocity;
    ParamSet.Set(dashImpulse, "horizontalVelocityScale", liftOnly ? 1f : 0f);
    ParamSet.Set(dashImpulse, "horizontalVelocityChange", liftOnly ? 0f : DashSpeed);
    ParamSet.Set(dashImpulse, "verticalVelocityScale", 0f);
    ParamSet.Set(dashImpulse, "verticalVelocityChange", DashLift);
    // Lateral and diagonal dashes already face the input before firing TAE.
    ParamSet.Set(dashImpulse, "horizontalVelocityAngle", id == DashVelocity + 4 ? 180f : 0f);
    velocities.Rows.Add(dashImpulse);
}
var wallBoost = (float)ParamSet.Get(launch, "verticalVelocityChange");
foreach (var (sourceId, id) in boostedVelocities)
{
    Require(!ParamSet.TryFindRow(velocities, id, out _), $"wall velocity row {id} must be unused");
    var boosted = new PARAM.Row(ParamSet.FindRow(velocities, sourceId)) { ID = id };
    ParamSet.Set(boosted, "verticalVelocityChange", wallBoost);
    velocities.Rows.Add(boosted);
}
var velocityPath = Path.Combine(work, velocityParam + ".param");
ParamSet.Save(velocities, velocityPath);
velocityFile.Bytes = File.ReadAllBytes(velocityPath);
var effectsFile = Find(regulation, "SpEffectParam.param");
var effects = PARAM.Read(effectsFile.Bytes);
var def = PARAMDEF.XmlDeserialize(Path.Combine(RepoLayout.FindParamdefs(), "SpEffectParam.xml"), false);
effects.ApplyParamdef(def);
var probeIds = new[] { RequestMarker, ClipMarker, ReadyProbe, CaptureProbe, DashInputProbe, DashStartProbe }
    .Concat(Enumerable.Range(DashClipProbe, dashAngles.Length)).Append(WallKickProbe).ToArray();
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
var roundRegulation = Regulation.Decrypt(regulationPath);
var roundVelocity = PARAM.Read(Find(roundRegulation, velocityParam + ".param").Bytes);
roundVelocity.ApplyParamdef(velocityDef);
foreach (var axis in axes)
{
    var originalSpeed = (float)ParamSet.Get(ParamSet.FindRow(roundVelocity, WallVelocity), axis);
    var launchSpeed = (float)ParamSet.Get(ParamSet.FindRow(roundVelocity, CuervoVelocity), axis);
    Require(originalSpeed == (float)ParamSet.Get(wall, axis) && launchSpeed == originalSpeed * launchVelocityScale,
        "velocity round trip: " + axis);
    Console.WriteLine($"{axis}: vanilla {originalSpeed:F2}, Cuervo {launchSpeed:F2}");
}
foreach (var id in Enumerable.Range(DashVelocity, dashAngles.Length).Append(DashLiftVelocity))
{
    var dashImpulse = ParamSet.FindRow(roundVelocity, id);
    var liftOnly = id == DashLiftVelocity;
    Require((float)ParamSet.Get(dashImpulse, "horizontalVelocityScale") == (liftOnly ? 1f : 0f) &&
        (float)ParamSet.Get(dashImpulse, "horizontalVelocityChange") == (liftOnly ? 0f : DashSpeed) &&
        (float)ParamSet.Get(dashImpulse, "verticalVelocityScale") == 0f &&
        (float)ParamSet.Get(dashImpulse, "verticalVelocityChange") == DashLift &&
        (float)ParamSet.Get(dashImpulse, "horizontalVelocityAngle") == (id == DashVelocity + 4 ? 180f : 0f),
        $"dash velocity round trip: {id}");
}
foreach (var (sourceId, id) in boostedVelocities)
{
    var source = ParamSet.FindRow(roundVelocity, sourceId);
    var boosted = ParamSet.FindRow(roundVelocity, id);
    Require((float)ParamSet.Get(boosted, "verticalVelocityChange") == wallBoost &&
        (float)ParamSet.Get(boosted, "horizontalVelocityChange") == (float)ParamSet.Get(source, "horizontalVelocityChange") &&
        (float)ParamSet.Get(boosted, "horizontalVelocityAngle") == (float)ParamSet.Get(source, "horizontalVelocityAngle"),
        $"wall velocity round trip: {id}");
    Console.WriteLine($"Cuervo wall takeoff {sourceId} -> {id}: vertical speed {wallBoost:F2}");
}
var roundEffects = PARAM.Read(Find(roundRegulation, "SpEffectParam.param").Bytes);
roundEffects.ApplyParamdef(def);
foreach (var id in probeIds)
    Require((float)ParamSet.Get(ParamSet.FindRow(roundEffects, id), "effectEndurance") == 0.2f,
        $"diagnostic SpEffect {id} round trip");
Console.WriteLine($"Regulation round trip OK: neutral jump probe markers {string.Join(", ", probeIds)}");

static void AddDashEvent(TAE.Animation dash, int type, float start, float end, int unk04, byte[] bytes)
{
    var group = new TAE.EventGroup(type);
    dash.EventGroups.Add(group);
    dash.Events.Add(new TAE.Event(start, end, type, unk04, bytes.ToArray(), false) { Group = group });
}

static void MoveTakeoff(TAE.Animation animation, TAE.Event source, float start, byte[] bytes)
{
    animation.Events[animation.Events.IndexOf(source)] = new TAE.Event(start,
        start + source.EndTime - source.StartTime, 530, source.Unk04, bytes, false) { Group = source.Group };
}

static void AddJumpProtection(TAE.Animation animation)
{
    var payload = new byte[8];
    BinaryPrimitives.WriteInt32LittleEndian(payload, JumpFeatherProtection);
    AddDashEvent(animation, 67, JumpTakeoffTime, 0.1f, 0, payload);
}

static bool IsJumpProtection(TAE.Event e) => e.Type == 67 &&
    BinaryPrimitives.ReadInt32LittleEndian(e.GetParameterBytes(false)) == JumpFeatherProtection;

static void VerifyJumpTakeoff(TAE.Animation animation, int velocity)
{
    var takeoff = animation.Events.Single(e => e.Type == 530);
    var feathers = animation.Events.Single(IsJumpProtection);
    Require(MathF.Abs(takeoff.StartTime - JumpTakeoffTime) < 0.001f && feathers.StartTime == takeoff.StartTime &&
        BinaryPrimitives.ReadInt32LittleEndian(takeoff.GetParameterBytes(false)) == velocity,
        $"impulse and feathers must start together for TAE {animation.ID}");
}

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
