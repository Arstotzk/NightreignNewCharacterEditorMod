using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore
{
    internal static class Invasions
    {
        // Vanilla SpEffect 4450 supplies the Condemned VFX (SpEffectVfxParam 150000).
        const int CondemnedOverlayEffect = 4450;

        internal static int NameId(HeroIds hero) => hero.TextId(30);
        static int NightInit(HeroIds hero) => 39000 + (hero.Slot - 11) * 10;
        static int LibraNpc(HeroIds hero) => 700090000 + hero.Slot;

        internal static void ApplyParams(string dir, string defs, HeroIds hero, HeroConfig config)
        {
            var invasion = config.Invasion;
            int nightNpc = 600090000 + hero.Slot;
            int lot = 18000000 + hero.Slot * 10;
            int passivePool = 619900000 + hero.Slot;
            int nightInit = NightInit(hero);
            var night = ParamSet.FindRow(ParamSet.Load(dir, defs, "SmallbaseInvationNpcParam"), invasion.NightDonor);
            int ai = Read(night, "npcThinkId");
            int weaponId = config.Weapon.RightHand;
            int weaponDrop = checked(100000002 + weaponId);
            int cursedWeaponDrop = checked(weaponDrop + 5000);
            var weapon = ParamSet.FindRow(ParamSet.Load(dir, defs, "EquipParamWeapon"), weaponId);
            int weaponArt = Read(weapon, "swordArtsTableId");

            ApplyCombat(dir, defs, hero, config, night, nightNpc, lot);
            ParamSet.Edit(dir, defs, "AttachEffectTableParam", param =>
            {
                var rows = param.Rows.Where(r => r.ID == 601000400).ToArray();
                if (param.Rows.Any(r => r.ID == passivePool) ||
                    rows.All(r => Read(r, "attachEffectId") != 8320302))
                    throw new HeroBuildException($"Cannot create invasion passive pool {passivePool}");
                ParamSet.FindRow(ParamSet.Load(dir, defs, "AttachEffectParam"), invasion.PassiveEffect);
                foreach (var template in rows)
                {
                    var row = new PARAM.Row(template) { ID = passivePool };
                    if (Read(row, "attachEffectId") == 8320302)
                    {
                        Set(row, "attachEffectId", invasion.PassiveEffect);
                        Set(row, "chanceWeight", invasion.PassiveWeight);
                        if (Read(row, "chanceWeight_dlc") >= 0)
                            Set(row, "chanceWeight_dlc", Math.Min(invasion.PassiveWeight, short.MaxValue));
                    }
                    param.Rows.Add(row);
                }
            });
            ParamSet.Edit(dir, defs, "EquipParamCustomWeapon", param =>
            {
                for (int cursed = 0; cursed <= 1; cursed++)
                {
                    var row = cursed == 0 ? Add(param, 103750002, weaponDrop)
                        : Add(param, 103755002, cursedWeaponDrop);
                    Set(row, "targetWeaponId", weaponId);
                    Set(row, "swordArtsTableId", weaponArt);
                    Set(row, "attachEffectTableId_1", passivePool);
                    Set(row, "attachEffectTableId_4", passivePool);
                }
            });
            ParamSet.Edit(dir, defs, "ItemLotParam_enemy", param =>
            {
                var blades = Add(param, 13000000, lot);
                Set(blades, "lotItemId01", weaponDrop);
                Set(blades, "lotItemId02", weaponDrop);
                Set(blades, "lotItemId03", cursedWeaponDrop);
                Add(param, 13000001, lot + 1);
            });
            ParamSet.Edit(dir, defs, "SmallbaseInvationNpcParam", param =>
            {
                var row = Add(param, invasion.NightDonor, NightEntry(hero));
                Set(row, "npcParamId", nightNpc);
                Set(row, "npcThinkId", ai);
                Set(row, "charaInitParamId", nightInit);
            });
        }

        static void ApplyCombat(string dir, string defs, HeroIds hero, HeroConfig config, PARAM.Row night,
            int nightNpc, int lot)
        {
            var invasion = config.Invasion;
            var effects = ParamSet.Load(dir, defs, "SpEffectParam");
            ParamSet.FindRow(effects, CondemnedOverlayEffect);
            if (invasion.TwoHandEffect is int gripEffect)
                ParamSet.FindRow(effects, gripEffect);

            ParamSet.Edit(dir, defs, "CharaInitParam", param =>
            {
                var player = ParamSet.FindRow(param, hero.CharaInitPlayer);
                var maxLevel = ParamSet.FindRow(param, hero.CharaInitMenu);
                for (int variant = 0; variant < 4; variant++)
                {
                    int donor = variant == 0
                        ? Read(night, "charaInitParamId")
                        : invasion.LibraDonor + (variant - 1) * 10;
                    var row = Add(param, donor, NightInit(hero) + variant);
                    foreach (var field in new[] { "equip_Helm", "equip_Armer", "equip_Gaunt", "equip_Leg",
                        "tUnknown_1", "CharacterScale", "heroId", "equip_Wep_Right_1", "equip_Wep_Left_1" })
                        ParamSet.Set(row, field, ParamSet.Get(player, field));
                    foreach (var field in new[] { "baseVit", "baseWil", "baseEnd", "baseStr",
                        "baseDex", "baseMag", "baseFai", "baseLuc" })
                        ParamSet.Set(row, field, ParamSet.Get(maxLevel, field));
                    Set(row, "characterSkillWeapon", -1);
                    Set(row, "ultimateArtWeapon", -1);
                    Set(row, "extraHelperWeapon", -1);
                    if (invasion.TwoHandEffect.HasValue)
                        Set(row, "equip_Wep_Left_1", -1);
                    foreach (var field in new[] { "equip_Wep_Right_2", "equip_Wep_Right_3",
                        "equip_Wep_Left_2", "equip_Wep_Left_3" })
                        Set(row, field, -1);
                }
            });
            ParamSet.Edit(dir, defs, "NpcParam", param =>
            {
                var invader = Add(param, Read(night, "npcParamId"), nightNpc);
                Set(invader, "nameId", NameId(hero));
                Set(invader, "rewardItemLot_1", lot);
                Set(invader, "rewardItemLot_2", lot);

                var summon = Add(param, 700000000 + invasion.LibraDonor, LibraNpc(hero));
                // Attach the overlay to the generated NPC so it is present after every summon.
                if (Read(summon, "spEffectID27") > 0)
                    throw new HeroBuildException($"Libra summon {summon.ID} has no free overlay slot");
                Set(summon, "spEffectID27", CondemnedOverlayEffect);

                if (invasion.TwoHandEffect is int marker)
                {
                    foreach (var row in new[] { invader, summon })
                    {
                        if (Read(row, "spEffectID26") > 0)
                            throw new HeroBuildException($"Invasion NPC {row.ID} has no free grip marker slot");
                        Set(row, "spEffectID26", marker);
                    }
                }
            });
        }

        static int NightEntry(HeroIds hero) => 1200 + (hero.Slot - 11) * 100;

        internal static void ForceNightSpawn(string dir, string defs, HeroIds hero)
        {
            ParamSet.Edit(dir, defs, "SmallbaseInvationNpcParam", param =>
            {
                var target = ParamSet.FindRow(param, NightEntry(hero));
                // Keep the original roll settings, including MMV variants and the empty result.
                // Route every result that spawns an invader to this hero during testing.
                foreach (var entry in param.Rows.Where(r => Read(r, "npcParamId") > 0))
                    foreach (var field in new[] { "npcParamId", "npcThinkId", "charaInitParamId" })
                        ParamSet.Set(entry, field, ParamSet.Get(target, field));
            });
        }

        static PARAM.Row Add(PARAM param, int donor, int id)
        {
            if (ParamSet.TryFindRow(param, id, out _))
                throw new HeroBuildException($"Invasion row {param.ParamType}:{id} already exists");
            var row = new PARAM.Row(ParamSet.FindRow(param, donor)) { ID = id };
            param.Rows.Add(row);
            return row;
        }

        static int Read(PARAM.Row row, string field) => Convert.ToInt32(ParamSet.Get(row, field));
        static void Set(PARAM.Row row, string field, int value) =>
            ParamSet.Set(row, field, ParamSet.ConvertValue(ParamSet.Get(row, field), value.ToString()));

        internal static void WriteEvents(BuildOptions options, string gameDir,
            (HeroIds Ids, HeroInvasion Config, bool HasPassiveMarker)[] heroes)
        {
            if (heroes.Length == 0) return;
            var common = Load("common");
            var functions = Load("common_func");
            var init = common.Events.Single(e => e.ID == 0);
            var vanillaSelect = functions.Events.Single(e => e.ID == 99075460);
            var vanillaGarb = functions.Events.Single(e => e.ID == 99075461);
            var vanillaSpawn = functions.Events.Single(e => e.ID == 99075465);
            RequireInstruction(vanillaSelect, 24, 4, 37);
            RequireInstruction(vanillaSelect, 26, 2003, 69);
            RequireInstruction(vanillaGarb, 24, 4, 5);
            RequireInstruction(vanillaSpawn, 5, 3, 1);
            RequireInstruction(vanillaSpawn, 7, 3, 1);
            RequireInstruction(vanillaSpawn, 8, 0, 0);
            for (int role = 0; role < 3; role++)
            {
                RequireInstruction(vanillaSpawn, 11 + role * 2, 1003, 1);
                RequireInstruction(vanillaSpawn, 12 + role * 2, 2003, 129);
            }
            var selectCalls = Calls(vanillaSelect.ID, 52);
            var spawnCalls = Calls(vanillaSpawn.ID, 100);
            foreach (var (hero, config, hasPassiveMarker) in heroes)
            {
                int firstFlag = 70900 + (hero.Slot - 11) * 3;
                int firstEvent = 99076900 + (hero.Slot - 11) * 2;
                var select = AddEvent(vanillaSelect, firstEvent);
                for (int i = 0; i < 24; i++)
                    Copy(vanillaSelect, select, i);
                if (hasPassiveMarker)
                {
                    // The game's IsHero dispatch only names vanilla heroes. Identify this pack
                    // by its resident player effect, as the vanilla garb selector does.
                    Copy(vanillaGarb, select, 24);
                    WriteInt(select.Instructions[^1], 8, hero.PassiveSpEffect);
                }
                else
                {
                    Copy(vanillaSelect, select, 24);
                    WriteInt(select.Instructions[^1], 1, hero.Slot, 1);
                }
                Copy(vanillaSelect, select, 25);
                Copy(vanillaSelect, select, 26);

                var spawn = AddEvent(vanillaSpawn, firstEvent + 1);
                // Keep the wait for a weapon role. A hero flag can be set first, in which
                // case all three role branches would otherwise be skipped before they are ready.
                foreach (int index in new[] { 0, 1, 2, 3, 4, 5, 7, 8 })
                    Copy(vanillaSpawn, spawn, index);
                for (int variant = 0; variant < 3; variant++)
                {
                    Copy(vanillaSpawn, spawn, 11 + variant * 2);
                    Copy(vanillaSpawn, spawn, 12 + variant * 2);
                    var instruction = spawn.Instructions[^1];
                    WriteInt(instruction, 16, LibraNpc(hero));
                    // Reuse the original game's humanoid combat AI for this NPC.
                    WriteInt(instruction, 20, 30000 + (config.LibraDonor - 35000) / 10);
                    WriteInt(instruction, 24, NightInit(hero) + 1 + variant);
                }
                for (int player = 0; player < 3; player++)
                {
                    int flag = firstFlag + player;
                    var selectCall = Initialize(selectCalls[player], firstEvent, player);
                    WriteInt(selectCall, 12, flag);
                    WriteInt(selectCall, 48, flag);
                    var spawnCall = Initialize(spawnCalls[player], firstEvent + 1, player);
                    WriteInt(spawnCall, 24, flag);
                    WriteInt(spawnCall, 60, flag);
                }
            }
            Save(common, "common");
            Save(functions, "common_func");

            EMEVD Load(string name)
            {
                var relative = $"event/{name}.emevd.dcx";
                var mod = options.ModBase == null ? null : Path.Combine(options.ModBase, relative);
                if (File.Exists(mod))
                {
                    byte[] source = File.ReadAllBytes(mod);
                    return OodleSupport.RunWithOodle(() => EMEVD.Read(source));
                }
                if (gameDir == null) throw new HeroBuildException($"Game archive required for {relative}");
                byte[] bytes = Archive.ExtractFile(Path.Combine(gameDir, "data0.bhd"),
                    Path.Combine(gameDir, "data0.bdt"), RepoLayout.FindDictionary(options.DictionaryPath), "/" + relative);
                return OodleSupport.RunWithOodle(() => EMEVD.Read(bytes));
            }

            void Save(EMEVD emevd, string name)
            {
                var output = Path.Combine(options.OutDir, "event", name + ".emevd.dcx");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                OodleSupport.RunWithOodle(() => emevd.Write(output));
            }

            EMEVD.Event AddEvent(EMEVD.Event template, int id)
            {
                if (functions.Events.Any(e => e.ID == id))
                    throw new HeroBuildException($"Libra event {id} already exists");
                var entry = new EMEVD.Event(id, template.RestBehavior);
                functions.Events.Add(entry);
                return entry;
            }

            EMEVD.Instruction[] Calls(long id, int length)
            {
                var calls = init.Instructions.Where(i => i.Bank == 2000 && i.ID == 6 && i.ArgData.Length >= 8 &&
                    BinaryPrimitives.ReadInt32LittleEndian(i.ArgData.AsSpan(4)) == id).ToArray();
                if (calls.Length != 3 || calls.Any(i => i.ArgData.Length != length))
                    throw new HeroBuildException($"Unexpected Libra event initializer {id}");
                return calls;
            }

            EMEVD.Instruction Initialize(EMEVD.Instruction source, int id, int player)
            {
                var instruction = Clone(source);
                WriteInt(instruction, 0, player);
                WriteInt(instruction, 4, id);
                int index = init.Instructions.IndexOf(source) + 1;
                foreach (var parameter in init.Parameters.Where(p => p.InstructionIndex >= index))
                    parameter.InstructionIndex++;
                init.Instructions.Insert(index, instruction);
                return instruction;
            }
        }

        static void Copy(EMEVD.Event source, EMEVD.Event target, int index)
        {
            int destination = target.Instructions.Count;
            target.Instructions.Add(Clone(source.Instructions[index]));
            foreach (var p in source.Parameters.Where(p => p.InstructionIndex == index))
                target.Parameters.Add(new EMEVD.Parameter(destination, p.TargetStartByte, p.SourceStartByte, p.ByteCount)
                    { UnkID = p.UnkID });
        }

        static void RequireInstruction(EMEVD.Event entry, int index, int bank, int id)
        {
            if (index >= entry.Instructions.Count || entry.Instructions[index].Bank != bank ||
                entry.Instructions[index].ID != id)
                throw new HeroBuildException($"Unsupported layout in Libra event {entry.ID}, instruction {index}");
        }

        static EMEVD.Instruction Clone(EMEVD.Instruction source) =>
            new EMEVD.Instruction(source.Bank, source.ID, (byte[])source.ArgData.Clone()) { Layer = source.Layer };

        static void WriteInt(EMEVD.Instruction instruction, int offset, int value, int size = 4)
        {
            if (size == 1) instruction.ArgData[offset] = checked((byte)value);
            else BinaryPrimitives.WriteInt32LittleEndian(instruction.ArgData.AsSpan(offset), value);
        }
    }
}
