using System;
using System.Collections.Generic;
using System.Linq;

namespace NrCore
{
    /// <summary>
    /// Stable identity of a hero slot and all IDs derived from it.
    /// Vanilla heroes occupy slots 1..10; custom heroes start at 11.
    /// </summary>
    public sealed class HeroIds
    {
        public const int FirstCustomSlot = 11;

        public int Slot { get; }
        public int HeroParam => Slot;
        public int HeroMenuParam => 1000 * ((Slot + 7) / 8) + (Slot - 1);
        public int CharaInitPlayer => 50000 + 100 * (Slot - 1);
        public int CharaInitMenu => 30000 + 100 * (Slot - 1);
        public int HeroStatusBase => Slot * 10000;
        public int HeroOperationBase => Slot * 100;
        public int TextBase => 900000 + Slot * 100;

        // Menu icons (sprite MENU_MenuIcon_<id> in 01_common atlases). Vanilla uses
        // 31xxx and 40000..42999; custom slots get 10 ids each from 45000, laid out
        // like the vanilla blocks: the small portrait owns 4 consecutive ids
        // (silver/blue/green/red - the game asks simplePortraitId + tint).
        // ponytail: 45000 + 10 * (slot - 11) stays below 50000 up to slot 510.
        public const int IconPortrait = 0,
            IconPortraitSmall = 1,          // + 0..3 tint variants
            IconSkill = 5,
            IconUltimate = 6,
            IconPassive = 7,
            IconHud = 8,
            IconEmblem = 9;
        // The game also uses the dimmed HUD crest at smallHudIconId + 10
        // (vanilla: 41130 light -> 41140 dim), e.g. for hero tabs in the relic screen.
        public const int IconHudDim = 18;
        public const int IconTintCount = 4;
        // 20 ids per hero: 0..9 for the main sprites, 10..19 for variants like the dim crest
        // (slot 12 starts at 45020, so the dim crest at +18 never collides).
        public int IconBase => 45000 + 20 * (Slot - FirstCustomSlot);
        public int IconId(int kind) => IconBase + kind;

        // Passive marker. Vanilla hero SpEffects live in 700000 + 1000 * (heroId - 1)
        // (Wylder 700xxx .. Undertaker 709xxx); custom slots continue that block.
        // ponytail: free in 1.03.3 up to slot 30 (729xxx); check CheckParamIdConflicts on updates.
        public int PassiveSpEffect => 700000 + 1000 * (Slot - 1);
        // Timed dodge + feathers of the passive (SpEffectParam and SpEffectVfxParam row).
        public int PassiveDodgeSpEffect => PassiveSpEffect + 1;
        // Own helm row carrying the marker as a resident SpEffect (vanilla armor ends at 5079300).
        public int PassiveHelm => 5100000 + 1000 * (Slot - FirstCustomSlot);
        /// <summary>Own copies of the armor pieces that carry appearance.models (head = PassiveHelm).</summary>
        public int ArmorCopy(int piece) => PassiveHelm + 100 * piece;

        public HeroIds(int slot)
        {
            if (slot < FirstCustomSlot)
                throw new ArgumentOutOfRangeException(nameof(slot), $"custom hero slot must be >= {FirstCustomSlot}");
            Slot = slot;
        }

        HeroIds(int slot, bool vanilla)
        {
            if (!vanilla)
                throw new ArgumentException("use HeroIds(int) for custom slots", nameof(vanilla));
            if (slot < 1 || slot > HeroCatalog.VanillaByName.Count)
                throw new ArgumentOutOfRangeException(nameof(slot), $"vanilla hero id must be 1..{HeroCatalog.VanillaByName.Count}");
            Slot = slot;
        }

        /// <summary>
        /// IDs of an existing vanilla hero. Used by replaceHero mode, where a pack
        /// overwrites a vanilla slot instead of adding a new one.
        /// </summary>
        public static HeroIds ForVanillaHero(int heroId) => new HeroIds(heroId, true);

        public int TextId(int offset) => TextBase + offset;
        public int StatusId(int levelIndex) => HeroStatusBase + levelIndex;
        public int OperationId(int index) => HeroOperationBase + index;
    }

    public static class HeroCatalog
    {
        public static readonly IReadOnlyDictionary<string, int> VanillaByName =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["wylder"] = 1,
                ["guardian"] = 2,
                ["ironeye"] = 3,
                ["duchess"] = 4,
                ["raider"] = 5,
                ["revenant"] = 6,
                ["recluse"] = 7,
                ["executor"] = 8,
                ["scholar"] = 9,
                ["undertaker"] = 10,
            };

        public static readonly IReadOnlyDictionary<int, string> VanillaById =
            VanillaByName.ToDictionary(p => p.Value, p => p.Key);

        public static int ResolveVanillaId(string nameOrId)
        {
            if (int.TryParse(nameOrId, out var id))
            {
                if (!VanillaById.ContainsKey(id))
                    throw new ArgumentException($"vanilla hero id {id} is not 1..10");
                return id;
            }
            if (VanillaByName.TryGetValue(nameOrId, out var mapped)) return mapped;
            throw new ArgumentException($"unknown cloneFrom hero '{nameOrId}'");
        }

        public static IReadOnlyList<string> Names => VanillaByName.Keys.ToList();
    }
}
