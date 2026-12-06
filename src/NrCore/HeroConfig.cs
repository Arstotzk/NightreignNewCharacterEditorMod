using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NrCore
{
    public sealed class HeroInvasion
    {
        public int NightDonor { get; set; }
        public int LibraDonor { get; set; }
        public int? TwoHandEffect { get; set; }
        public int PassiveEffect { get; set; }
        public int PassiveWeight { get; set; } = 100;
        public bool ForceNightSpawn { get; set; }
        public Dictionary<string, string> Name { get; set; }
    }

    public sealed class HeroConfig
    {
        public int SchemaVersion { get; set; }
        public string Guid { get; set; }
        public string InternalName { get; set; }
        public string CloneFrom { get; set; }

        /// <summary>
        /// Optional vanilla hero name or id (1..10). When set, the pack overwrites that
        /// vanilla slot instead of creating a new custom slot. This is the "Path A"
        /// workaround: the game selects a vanilla hero, but all of its data is replaced.
        /// </summary>
        public string ReplaceHero { get; set; }

        /// <summary>
        /// Optional vanilla hero name or id (1..10) whose chalices and relics this hero
        /// shares in Relic Rites (the plugin aliases the heroId). Defaults to cloneFrom.
        /// </summary>
        public string RelicsFrom { get; set; }

        /// <summary>Custom AttachEffectParam ID -> vanilla effect whose random relic pools and weights to copy.</summary>
        public Dictionary<int, int> RelicRolls { get; set; }
        public HeroInvasion Invasion { get; set; }

        /// <summary>
        /// Vanilla universal chalice IDs hidden from this custom hero. Use when the pack
        /// sells its own copy of the vessel (same slot colors) and the donor's universal
        /// row would otherwise appear twice in Relic Rites.
        /// </summary>
        public List<int> RelicHiddenChalices { get; set; }

        /// <summary>Show the hero's expedition count on the Codex Battle Record page (slot 11).</summary>
        public bool BattleRecord { get; set; }

        public Dictionary<string, HeroLocale> Locales { get; set; } = new Dictionary<string, HeroLocale>();
        public HeroStats Stats { get; set; }
        public HeroAppearance Appearance { get; set; }
        public HeroSkills Skills { get; set; }
        public HeroWeapon Weapon { get; set; }
        public HeroAssets Assets { get; set; }
        /// <summary>Extra param rows: clone row From into Id, then set fields (e.g. ER imports).</summary>
        public List<HeroParamRow> Params { get; set; }
        /// <summary>Extra FMG entries (weapon/skill names etc.) in msg/&lt;lang&gt;/&lt;Binder&gt;.msgbnd.dcx.</summary>
        public List<HeroText> Texts { get; set; }
        /// <summary>Target TAE file name in chr/c0000.anibnd -> animations copied from another motion category.</summary>
        public Dictionary<string, HeroAnimImport> AnimImport { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement> Extra { get; set; } = new Dictionary<string, JsonElement>();

        [JsonIgnore]
        public string ConfigPath { get; private set; }

        [JsonIgnore]
        public string PackDirectory => ConfigPath == null ? null : Path.GetDirectoryName(Path.GetFullPath(ConfigPath));

        public static HeroConfig Load(string path)
        {
            var full = Path.GetFullPath(path);
            if (!File.Exists(full)) throw new FileNotFoundException("hero config not found: " + full);
            var config = JsonSerializer.Deserialize<HeroConfig>(
                File.ReadAllText(full),
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                });
            if (config == null) throw new InvalidDataException("hero config is empty: " + full);
            config.ConfigPath = full;
            return config;
        }

        public HeroLocale Locale(string language)
        {
            if (Locales.TryGetValue(language, out var locale)) return locale;

            var shortCode = LanguageCodes.ToShort(language);
            if (Locales.TryGetValue(shortCode, out var shortLocale)) return shortLocale;

            var gameFolder = LanguageCodes.ToGameFolder(language);
            if (Locales.TryGetValue(gameFolder, out var fullLocale)) return fullLocale;

            if (Locales.TryGetValue("en", out var en)) return en;
            return Locales.Values.FirstOrDefault();
        }

        public IEnumerable<string> Languages => Locales.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase);

        public (List<string> Errors, List<string> Warnings) Validate()
        {
            var errors = new List<string>();
            var warnings = new List<string>();

            if (Extra != null)
            {
                if (Extra.ContainsKey("id") || Extra.ContainsKey("slot"))
                    errors.Add("hero.json must not contain 'id' or 'slot'; the builder assigns slots through registry.json");
            }

            if (SchemaVersion != 1)
                errors.Add($"schemaVersion must be 1 (got {SchemaVersion})");
            if (!System.Guid.TryParse(Guid, out _))
                errors.Add("guid is missing or not a valid UUID");
            if (string.IsNullOrWhiteSpace(CloneFrom))
                errors.Add("cloneFrom is required");
            else
            {
                try { HeroCatalog.ResolveVanillaId(CloneFrom); }
                catch (Exception ex) { errors.Add(ex.Message); }
            }

            if (!string.IsNullOrWhiteSpace(RelicsFrom))
            {
                try { HeroCatalog.ResolveVanillaId(RelicsFrom); }
                catch (Exception ex) { errors.Add("relicsFrom: " + ex.Message); }
            }

            if (RelicRolls?.Count > 0)
            {
                if (!string.IsNullOrWhiteSpace(ReplaceHero))
                    errors.Add("relicRolls requires a separate custom hero slot");
                foreach (var (id, from) in RelicRolls)
                    if (id <= 0 || from <= 0 || RelicRolls.ContainsKey(from) ||
                        Params?.Any(row => row.Param == "AttachEffectParam" && row.Id == id) != true)
                        errors.Add($"relicRolls {id}: expected a pack AttachEffectParam ID and a different vanilla effect ID");
            }

            if (!string.IsNullOrWhiteSpace(ReplaceHero))
            {
                try
                {
                    HeroCatalog.ResolveVanillaId(ReplaceHero);
                    if (string.Equals(ReplaceHero.Trim(), CloneFrom?.Trim(), StringComparison.OrdinalIgnoreCase))
                        warnings.Add($"replaceHero uses '{ReplaceHero}' as both carrier and clone source; " +
                                     "the vanilla hero's own data is reused as the base.");
                }
                catch (Exception ex) { errors.Add("replaceHero: " + ex.Message); }
            }

            if (Locales == null || Locales.Count == 0)
                errors.Add("locales must contain at least one language");
            else
            {
                if (!Locales.ContainsKey("en"))
                    warnings.Add("locales.en is missing; other languages will be used as fallback");
                foreach (var pair in Locales)
                {
                    if (string.IsNullOrWhiteSpace(pair.Value?.Name))
                        errors.Add($"locales.{pair.Key}.name is required");
                }
            }

            if (Stats?.Levels != null)
            {
                if (Stats.Levels.Count != 4)
                    errors.Add("stats.levels must contain exactly 4 entries (levels 1, 2, 12, 15)");
                var expected = new[] { 1, 2, 12, 15 };
                for (int i = 0; i < Stats.Levels.Count && i < expected.Length; i++)
                {
                    if (Stats.Levels[i].Level != expected[i])
                        errors.Add($"stats.levels[{i}].level must be {expected[i]}");
                    foreach (var (name, value) in Stats.Levels[i].Values())
                    {
                        if (value < 1 || value > 99)
                            errors.Add($"stats.levels[{i}].{name} must be 1..99 (got {value})");
                    }
                }
            }

            if (Stats?.Grades != null)
            {
                foreach (var (name, value) in Stats.Grades.Values())
                {
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    if (!HeroGrades.TryParse(value, out _))
                        errors.Add($"stats.grades.{name} must be one of S, A, B, C, D (got '{value}')");
                }
            }

            if (Appearance != null)
            {
                if (Appearance.Scale < 0.5 || Appearance.Scale > 2.0)
                    errors.Add("appearance.scale must be 0.5..2.0");
                if (!string.IsNullOrWhiteSpace(Appearance.BodyFrom))
                {
                    try { HeroCatalog.ResolveVanillaId(Appearance.BodyFrom); }
                    catch (Exception ex) { errors.Add("appearance.bodyFrom: " + ex.Message); }
                }
                if (!string.IsNullOrWhiteSpace(Appearance.IconHero))
                {
                    try { HeroCatalog.ResolveVanillaId(Appearance.IconHero); }
                    catch (Exception ex) { errors.Add("appearance.iconHero: " + ex.Message); }
                }
                if (Appearance.Armor != null)
                {
                    foreach (var (name, id) in Appearance.Armor.Values())
                    {
                        if (id < -1)
                            errors.Add($"appearance.armor.{name} must be >= -1");
                    }
                }
            }

            if (Weapon != null && Weapon.RightHand < -1)
                errors.Add("weapon.rightHand must be >= -1");
            if (Weapon?.CodexIconId is int codexIcon && (codexIcon < 1 || codexIcon > ushort.MaxValue || Weapon.RightHand < 0))
                errors.Add("weapon.codexIconId requires a right-hand weapon and must be in 1..65535");
            if (Invasion != null)
            {
                if (ReplaceHero != null || Weapon == null || Weapon.RightHand <= 0)
                    errors.Add("invasion requires a separate hero slot and a right-hand weapon");
                if (Invasion.NightDonor <= 0 || Invasion.LibraDonor is < 35000 or > 35900 ||
                    Invasion.LibraDonor % 100 != 0)
                    errors.Add("invasion requires existing night and base Libra donor IDs");
                if (Invasion.PassiveEffect <= 0 || Invasion.PassiveWeight is < 1 or > ushort.MaxValue)
                    errors.Add("invasion requires a passive effect and a weight in 1..65535");
                if (Invasion.TwoHandEffect is <= 0)
                    errors.Add("invasion.twoHandEffect must be a positive SpEffectParam ID");
                if (Invasion.Name == null || !Invasion.Name.TryGetValue("en", out var name) ||
                    string.IsNullOrWhiteSpace(name))
                    errors.Add("invasion.name.en is required");
            }

            return (errors, warnings);
        }
    }

    public sealed class HeroLocale
    {
        public string Name { get; set; }
        public string SkillTitle { get; set; }
        public string SkillSummary { get; set; }
        public string UltimateTitle { get; set; }
        public string UltimateSummary { get; set; }
        public string PassiveTitle { get; set; }
        public string PassiveSummary { get; set; }
        public string Background { get; set; }

        /// <summary>Long texts (ability detail view). Fall back to the summary when empty.</summary>
        public string SkillDescription { get; set; }
        public string UltimateDescription { get; set; }
        public string PassiveDescription { get; set; }
    }

    public sealed class HeroStats
    {
        public List<HeroStatLevel> Levels { get; set; } = new List<HeroStatLevel>();
        public HeroGrades Grades { get; set; }
    }

    /// <summary>
    /// Hero-select stat grades. The game stores 0..4 where 0 is S (best) and 4 is D (worst).
    /// </summary>
    public sealed class HeroGrades
    {
        public string Hp { get; set; }
        public string Fp { get; set; }
        public string Stamina { get; set; }
        public string Strength { get; set; }
        public string Dexterity { get; set; }
        public string Intelligence { get; set; }
        public string Faith { get; set; }
        public string Arcane { get; set; }

        public IEnumerable<(string Name, string Value)> Values()
        {
            yield return ("hp", Hp);
            yield return ("fp", Fp);
            yield return ("stamina", Stamina);
            yield return ("strength", Strength);
            yield return ("dexterity", Dexterity);
            yield return ("intelligence", Intelligence);
            yield return ("faith", Faith);
            yield return ("arcane", Arcane);
        }

        public static bool TryParse(string value, out int stored)
        {
            stored = -1;
            if (string.IsNullOrWhiteSpace(value)) return false;
            switch (value.Trim().ToUpperInvariant())
            {
                case "S": stored = 0; return true;
                case "A": stored = 1; return true;
                case "B": stored = 2; return true;
                case "C": stored = 3; return true;
                case "D": stored = 4; return true;
                default:
                    if (int.TryParse(value, out var numeric) && numeric >= 0 && numeric <= 4)
                    {
                        stored = numeric;
                        return true;
                    }
                    return false;
            }
        }

        public static string ToLetter(int stored) => stored switch
        {
            0 => "S",
            1 => "A",
            2 => "B",
            3 => "C",
            4 => "D",
            _ => "?",
        };

        public IEnumerable<(string Field, int Value)> ParamFields()
        {
            foreach (var (name, value) in Values())
            {
                if (TryParse(value, out var stored))
                    yield return (FieldName(name), stored);
            }
        }

        public static string FieldName(string name) => name switch
        {
            "hp" => "hpGrade",
            "fp" => "fpGrade",
            "stamina" => "staminaGrade",
            "strength" => "strengthGrade",
            "dexterity" => "dexterityGrade",
            "intelligence" => "intelligenceGrade",
            "faith" => "faithGrade",
            "arcane" => "arcaneGrade",
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    public sealed class HeroStatLevel
    {
        public int Level { get; set; }
        public int Vigor { get; set; }
        public int Mind { get; set; }
        public int Endurance { get; set; }
        public int Strength { get; set; }
        public int Dexterity { get; set; }
        public int Intelligence { get; set; }
        public int Faith { get; set; }
        public int Arcane { get; set; }

        public IEnumerable<(string Name, int Value)> Values()
        {
            yield return ("vigor", Vigor);
            yield return ("mind", Mind);
            yield return ("endurance", Endurance);
            yield return ("strength", Strength);
            yield return ("dexterity", Dexterity);
            yield return ("intelligence", Intelligence);
            yield return ("faith", Faith);
            yield return ("arcane", Arcane);
        }
    }

    public sealed class HeroAppearance
    {
        /// <summary>CharaInitParam.CharacterScale; null keeps the cloned/bodyFrom value.</summary>
        public double? Scale { get; set; }
        /// <summary>Vanilla hero whose body type (tUnknown_1, tUnknown_16d, CharacterScale) is used.</summary>
        public string BodyFrom { get; set; }
        /// <summary>equipModelId per piece (hd/bd/am/lg_m_XXXX in assets/parts); -1 keeps the armor's model.</summary>
        public HeroArmor Models { get; set; }
        public string BodyType { get; set; }
        public bool HideHelmet { get; set; }
        public Dictionary<string, string> Source { get; set; } = new Dictionary<string, string>();
        public HeroArmor Armor { get; set; }
        /// <summary>Vanilla hero whose portraits/icons are reused (name or id 1..10).</summary>
        public string IconHero { get; set; }

        /// <summary>
        /// CharaInitParam.heroSelectionBackgroundId: art shown on the right of the hero
        /// select screen (MENU_Character_&lt;id&gt;.tpf.dcx). Null keeps the clone's art.
        /// </summary>
        public int? SelectionBackground { get; set; }
    }

    public sealed class HeroArmor
    {
        public int Head { get; set; } = -1;
        public int Body { get; set; } = -1;
        public int Arms { get; set; } = -1;
        public int Legs { get; set; } = -1;

        public IEnumerable<(string Name, int Value)> Values()
        {
            yield return ("head", Head);
            yield return ("body", Body);
            yield return ("arms", Arms);
            yield return ("legs", Legs);
        }
    }

    public sealed class HeroSkills
    {
        public string Passive { get; set; }
        public string Character { get; set; }
        public string Ultimate { get; set; }
        /// <summary>Disable the gameplay ability weapons (empty skill test).</summary>
        public bool Disable { get; set; }
    }

    public sealed class HeroParamRow
    {
        public string Param { get; set; }
        public int Id { get; set; }
        public int From { get; set; }
        /// <summary>For duplicate-ID tables, match the target row by ID and this field instead of ID alone.</summary>
        public string MatchBy { get; set; }
        public bool NewOnly { get; set; }
        /// <summary>Field -> value (JSON number/string/bool), converted to the field's type.</summary>
        public Dictionary<string, System.Text.Json.JsonElement> Set { get; set; } = new();
    }

    public sealed class HeroAnimImport
    {
        /// <summary>Source TAE file name in the same binder, e.g. a22.tae.</summary>
        public string From { get; set; }
        /// <summary>Animation IDs to copy; an animation with the same ID in the target is replaced.</summary>
        public List<int> Ids { get; set; } = new();
        /// <summary>Behavior judge ID remap for attack/bullet events (source judge -> target judge).</summary>
        public Dictionary<int, int> JudgeMap { get; set; } = new();
        /// <summary>Target animation ID per source ID (default: the same ID).</summary>
        public Dictionary<int, int> IdMap { get; set; } = new();
        /// <summary>Events added to every copied animation.</summary>
        public List<HeroTaeEvent> Events { get; set; } = new();
    }

    /// <summary>A TAE event: type, time window (seconds) and raw 32-bit parameter words.</summary>
    public sealed class HeroTaeEvent
    {
        public int Type { get; set; }
        public float Start { get; set; }
        public float End { get; set; }
        /// <summary>Parameter words; a float goes in as its bit pattern (100.0f = 1120403456).</summary>
        public List<int> Params { get; set; } = new();
    }

    public sealed class HeroText
    {
        /// <summary>Binder name without extension: item_dlc01 or menu_dlc01.</summary>
        public string Binder { get; set; }
        public string Fmg { get; set; }
        public int Id { get; set; }
        /// <summary>Language (short code like "ru"/"en" or game folder) -> text; "en" is the fallback.</summary>
        public Dictionary<string, string> Text { get; set; } = new();

        public string Resolve(string language) =>
            Text.TryGetValue(language, out var t) ? t
            : Text.TryGetValue(LanguageCodes.ToShort(language), out t) ? t
            : Text.TryGetValue("en", out t) ? t : null;
    }

    public sealed class HeroWeapon
    {
        public string Source { get; set; }
        public int RightHand { get; set; } = -1;
        public int? CodexIconId { get; set; }
        public int LeftHand { get; set; } = -1;
        public int Art { get; set; }
        public HeroWeaponVariant Variant { get; set; }
    }

    public sealed class HeroWeaponVariant
    {
        public int From { get; set; }
        public int BehaviorVariation { get; set; }
        public int SwordArtsTable { get; set; }
        public int AttackIdOffset { get; set; }
        public int BulletIdOffset { get; set; }
        public int AbsorptionId { get; set; }
        public HeroWeaponMotion CombinedMotion { get; set; }
    }

    public sealed class HeroWeaponMotion
    {
        public int From { get; set; }
        public int Id { get; set; }
    }

    public sealed class HeroAssets
    {
        public string Portrait { get; set; }
        /// <summary>Large Visual Codex illustration; defaults to garb or portrait art.</summary>
        public string Codex { get; set; }
        /// <summary>Small portrait: round "coin" shown in lists (vanilla simplePortraitId).</summary>
        public string PortraitSmall { get; set; }
        /// <summary>Co-op tint variants of the small portrait (silver is PortraitSmall itself).</summary>
        public string PortraitTintBlue { get; set; }
        public string PortraitTintGreen { get; set; }
        public string PortraitTintRed { get; set; }
        /// <summary>Hero emblem (large round plate, no border). Not referenced by HeroParam yet.</summary>
        public string Emblem { get; set; }
        /// <summary>Small HUD crest (vanilla smallHudIconId: glyph, no plate).</summary>
        public string Hud { get; set; }
        /// <summary>Dimmed HUD crest the game also asks for at smallHudIconId + 10.</summary>
        public string HudDim { get; set; }
        public string IconPassive { get; set; }
        public string IconSkill { get; set; }
        public string IconUltimate { get; set; }

        public IEnumerable<(string Name, string Path)> Values()
        {
            yield return ("portrait", Portrait);
            yield return ("codex", Codex);
            yield return ("portraitSmall", PortraitSmall);
            yield return ("portraitTintBlue", PortraitTintBlue);
            yield return ("portraitTintGreen", PortraitTintGreen);
            yield return ("portraitTintRed", PortraitTintRed);
            yield return ("emblem", Emblem);
            yield return ("hud", Hud);
            yield return ("hudDim", HudDim);
            yield return ("iconPassive", IconPassive);
            yield return ("iconSkill", IconSkill);
            yield return ("iconUltimate", IconUltimate);
        }
    }
}
