using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore
{
    public sealed class VerifyOptions
    {
        public string PackageDir { get; set; }
        public string ConfigPath { get; set; }
        public string HeroesDir { get; set; }
        public string RegistryPath { get; set; }
        public int? Slot { get; set; }
        public int? NameId { get; set; }
        public IReadOnlyList<string> Languages { get; set; }
        public bool ApplyStats { get; set; } = true;
    }

    public sealed class VerifyReport
    {
        public List<string> Checks { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public bool Success => Errors.Count == 0;

        public void Check(string description, bool condition)
        {
            if (condition) Checks.Add("OK   " + description);
            else Errors.Add("FAIL " + description);
        }
    }

    /// <summary>
    /// Verifies a built package: param rows for every hero and localized text entries.
    /// </summary>
    public static class PackageVerifier
    {
        static readonly string[] TextKeys =
        {
            "name", "skillTitle", "skillSummary", "ultimateTitle",
            "ultimateSummary", "passiveTitle", "passiveSummary", "background",
            "skillDescription", "ultimateDescription", "passiveDescription",
        };

        public static VerifyReport Verify(VerifyOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var report = new VerifyReport();
            var packageDir = Path.GetFullPath(options.PackageDir);
            var regulationPath = Path.Combine(packageDir, "regulation.bin");
            if (!File.Exists(regulationPath))
            {
                report.Errors.Add("FAIL regulation.bin not found: " + regulationPath);
                return report;
            }

            var packs = LoadPacks(options, report);
            if (packs.Count == 0) return report;

            var temp = Path.Combine(Path.GetTempPath(), "NrHeroVerify", Guid.NewGuid().ToString("N"));
            try
            {
                var paramsDir = Path.Combine(temp, "params");
                Regulation.Extract(regulationPath, paramsDir);
                var defsDir = RepoLayout.FindParamdefs();

                foreach (var pack in packs)
                {
                    var ids = pack.ReplacesHero ? HeroIds.ForVanillaHero(pack.Slot) : new HeroIds(pack.Slot);
                    var nameId = options.NameId ?? ids.TextBase;
                    var useTextBase = !options.NameId.HasValue;

                    CheckHeroParam(paramsDir, defsDir, ids, nameId, useTextBase, pack, report);
                    CheckHeroMenuParam(paramsDir, defsDir, ids, pack, report, options.ApplyStats);
                    CheckCharaInitParam(paramsDir, defsDir, ids, pack, report, options.ApplyStats);
                    CheckHeroStatusParam(paramsDir, defsDir, ids, pack, report, options.ApplyStats);
                    CheckTrainingHints(paramsDir, defsDir, ids, useTextBase, pack, report);
                    if (pack.Config.Weapon?.CodexIconId is int iconId)
                    {
                        var weapons = ParamSet.Load(paramsDir, defsDir, "EquipParamWeapon");
                        report.Check($"{pack.Name}: right-hand weapon uses Codex icon {iconId}",
                            ParamSet.TryFindRow(weapons, pack.Config.Weapon.RightHand, out var weapon)
                            && Convert.ToInt32(ParamSet.Get(weapon, "iconId")) == iconId);
                    }
                    if (pack.Config.Weapon?.Variant is { } variant)
                    {
                        var loadout = pack.Config.Weapon;
                        var weapons = ParamSet.Load(paramsDir, defsDir, "EquipParamWeapon");
                        var arts = ParamSet.Load(paramsDir, defsDir, "SwordArtsParam");
                        var tables = ParamSet.Load(paramsDir, defsDir, "SwordArtsTableParam");
                        var attacks = ParamSet.Load(paramsDir, defsDir, "AtkParam_Pc");
                        var behaviors = ParamSet.Load(paramsDir, defsDir, "BehaviorParam_PC");
                        var characters = ParamSet.Load(paramsDir, defsDir, "CharaInitParam");
                        report.Check($"{pack.Name}: weapon variant {loadout.RightHand} is equipped in both loadouts",
                            new[] { ids.CharaInitPlayer, ids.CharaInitMenu }.All(id =>
                                ParamSet.TryFindRow(characters, id, out var character) &&
                                (int)ParamSet.Get(character, "equip_Wep_Right_1") == loadout.RightHand));
                        report.Check($"{pack.Name}: weapon variant links to art {loadout.Art} and table {variant.SwordArtsTable}",
                            ParamSet.TryFindRow(weapons, loadout.RightHand, out var row) &&
                            (int)ParamSet.Get(row, "behaviorVariationId") == variant.BehaviorVariation &&
                            (int)ParamSet.Get(row, "swordArtsParamId") == loadout.Art &&
                            (int)ParamSet.Get(row, "swordArtsTableId") == variant.SwordArtsTable &&
                            ParamSet.TryFindRow(arts, loadout.Art, out _) &&
                            tables.Rows.Any(r => r.ID == variant.SwordArtsTable &&
                                (int)ParamSet.Get(r, "swordArtsId") == loadout.Art));
                        report.Check($"{pack.Name}: weapon variant uses a neutral starting item ID and links to its own attack",
                            loadout.RightHand % 1000000 == 750000 &&
                            ParamSet.TryFindRow(arts, loadout.Art, out var art) &&
                            (int)ParamSet.Get(art, "textId") == loadout.Art &&
                            ParamSet.TryFindRow(attacks, (int)ParamSet.Get(art, "atkParamId"), out _));
                        int family = variant.BehaviorVariation / 10 * 10;
                        int offset = (variant.BehaviorVariation - family) * 1000;
                        var active = behaviors.Rows.Where(r => (int)ParamSet.Get(r, "variationId") == variant.BehaviorVariation)
                            .Select(r => r.ID).ToHashSet();
                        report.Check($"{pack.Name}: active weapon variation contains inherited attack judges",
                            active.Count > 0 && behaviors.Rows.Where(r => (int)ParamSet.Get(r, "variationId") == family)
                                .All(r => active.Contains(r.ID + offset)));
                    }
                    CheckMessages(packageDir, pack, ids, nameId, useTextBase, options, report);
                }
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { /* best effort */ }
            }

            return report;
        }

        sealed class VerifyPack
        {
            public string Path;
            public string Name;
            public HeroConfig Config;
            public int Slot;
            public bool ReplacesHero;
        }

        static List<VerifyPack> LoadPacks(VerifyOptions options, VerifyReport report)
        {
            var paths = new List<string>();
            if (!string.IsNullOrWhiteSpace(options.ConfigPath))
            {
                var path = Path.GetFullPath(options.ConfigPath);
                if (Directory.Exists(path)) path = Path.Combine(path, "hero.json");
                paths.Add(path);
            }
            else
            {
                var heroesDir = options.HeroesDir ?? Path.Combine(RepoLayout.FindRoot(), "heroes");
                paths.AddRange(HeroPacks.Find(heroesDir));
            }

            if (paths.Count == 0)
            {
                report.Errors.Add("FAIL no hero packs found");
                return new List<VerifyPack>();
            }

            HeroRegistry registry = null;
            var registryLoaded = false;
            var registryPath = options.RegistryPath ?? Path.Combine(RepoLayout.FindRoot(), "build", "registry.json");

            var packs = new List<VerifyPack>();
            foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var config = HeroConfig.Load(path);
                    var (errors, _) = config.Validate();
                    if (errors.Count > 0)
                    {
                        report.Errors.AddRange(errors.Select(e => $"FAIL {path}: {e}"));
                        continue;
                    }

                    int? replaceHeroId = null;
                    if (!string.IsNullOrWhiteSpace(config.ReplaceHero))
                    {
                        replaceHeroId = HeroCatalog.ResolveVanillaId(config.ReplaceHero);
                        if (options.Slot.HasValue)
                        {
                            report.Errors.Add($"FAIL {path}: --slot cannot be combined with replaceHero");
                            continue;
                        }
                    }

                    int slot;
                    if (options.Slot.HasValue)
                    {
                        slot = options.Slot.Value;
                    }
                    else if (replaceHeroId.HasValue)
                    {
                        slot = replaceHeroId.Value;
                    }
                    else
                    {
                        if (!registryLoaded)
                        {
                            registryLoaded = true;
                            if (!File.Exists(registryPath))
                            {
                                report.Errors.Add($"FAIL registry not found: {registryPath}");
                                return new List<VerifyPack>();
                            }
                            registry = HeroRegistry.Load(registryPath);
                        }

                        if (!registry.TryGetSlot(config.Guid, out slot))
                        {
                            report.Errors.Add($"FAIL {path}: GUID {config.Guid} is not in registry");
                            continue;
                        }
                    }

                    packs.Add(new VerifyPack
                    {
                        Path = path,
                        Name = HeroPacks.PackName(path),
                        Config = config,
                        Slot = slot,
                        ReplacesHero = replaceHeroId.HasValue,
                    });
                }
                catch (Exception ex)
                {
                    report.Errors.Add($"FAIL {path}: {ex.Message}");
                }
            }

            if (options.Slot.HasValue && packs.Count > 1)
                report.Errors.Add("FAIL --slot can only be used with a single --config pack");

            return packs;
        }

        static void CheckHeroParam(
            string paramsDir, string defsDir, HeroIds ids, int nameId, bool useTextBase,
            VerifyPack pack, VerifyReport report)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "HeroParam");
            if (!ParamSet.TryFindRow(param, ids.HeroParam, out var row))
            {
                report.Errors.Add($"FAIL {pack.Name}: HeroParam row {ids.HeroParam} missing");
                return;
            }
            report.Checks.Add($"OK   {pack.Name}: HeroParam row {ids.HeroParam}");

            if (useTextBase)
            {
                for (int i = 0; i < TextKeys.Length; i++)
                {
                    var field = HeroParamTextField(i);
                    var expected = ids.TextBase + i;
                    report.Check($"{pack.Name}: HeroParam.{field} = {expected}",
                        Convert.ToInt32(ParamSet.Get(row, field)) == expected);
                }
                foreach (var (field, offset, _) in HeroBuildPipeline.TrainingTexts)
                {
                    if (row[field] != null)
                        report.Check($"{pack.Name}: HeroParam.{field} = {ids.TextBase + offset}",
                            Convert.ToInt32(ParamSet.Get(row, field)) == ids.TextBase + offset);
                }
            }
            else
            {
                report.Check($"{pack.Name}: HeroParam.characterNameId = {nameId}",
                    Convert.ToInt32(ParamSet.Get(row, "characterNameId")) == nameId);
            }

            report.Check($"{pack.Name}: HeroParam.heroStatusParamId = {ids.HeroStatusBase}",
                Convert.ToInt32(ParamSet.Get(row, "heroStatusParamId")) == ids.HeroStatusBase);
        }

        static void CheckHeroMenuParam(string paramsDir, string defsDir, HeroIds ids, VerifyPack pack, VerifyReport report, bool applyStats)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "HeroMenuParam");
            if (!ParamSet.TryFindRow(param, ids.HeroMenuParam, out var row))
            {
                report.Errors.Add($"FAIL {pack.Name}: HeroMenuParam row {ids.HeroMenuParam} missing");
                return;
            }
            report.Checks.Add($"OK   {pack.Name}: HeroMenuParam row {ids.HeroMenuParam}");
            report.Check($"{pack.Name}: HeroMenuParam.charaInitParamId = {ids.CharaInitPlayer}",
                Convert.ToInt32(ParamSet.Get(row, "charaInitParamId")) == ids.CharaInitPlayer);

            var grades = pack.Config.Stats?.Grades;
            if (applyStats && grades != null)
            {
                foreach (var (field, expected) in grades.ParamFields())
                {
                    report.Check($"{pack.Name}: HeroMenuParam.{field} = {expected}",
                        Convert.ToInt32(ParamSet.Get(row, field)) == expected);
                }
            }
        }

        static void CheckCharaInitParam(string paramsDir, string defsDir, HeroIds ids, VerifyPack pack, VerifyReport report, bool applyStats)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "CharaInitParam");
            foreach (var id in new[] { ids.CharaInitPlayer, ids.CharaInitMenu })
            {
                if (!ParamSet.TryFindRow(param, id, out var row))
                {
                    report.Errors.Add($"FAIL {pack.Name}: CharaInitParam row {id} missing");
                    continue;
                }
                report.Checks.Add($"OK   {pack.Name}: CharaInitParam row {id}");
                report.Check($"{pack.Name}: CharaInitParam[{id}].heroId = {ids.Slot}",
                    Convert.ToInt32(ParamSet.Get(row, "heroId")) == ids.Slot);
            }

            var levels = pack.Config.Stats?.Levels;
            if (!applyStats || levels == null || levels.Count != 4) return;
            if (ParamSet.TryFindRow(param, ids.CharaInitPlayer, out var player))
                CheckCharaInitStats(pack, report, "player", player, levels[0]);
            if (ParamSet.TryFindRow(param, ids.CharaInitMenu, out var menu))
                CheckCharaInitStats(pack, report, "menu", menu, levels[3]);
        }

        static void CheckCharaInitStats(
            VerifyPack pack, VerifyReport report, string label, PARAM.Row row, HeroStatLevel level)
        {
            foreach (var (name, value) in level.Values())
            {
                var field = CharaInitField(name);
                report.Check($"{pack.Name}: CharaInitParam[{label}].{field} = {value}",
                    Convert.ToInt32(ParamSet.Get(row, field)) == value);
            }
        }

        static string CharaInitField(string name) => name switch
        {
            "vigor" => "baseVit",
            "mind" => "baseWil",
            "endurance" => "baseEnd",
            "strength" => "baseStr",
            "dexterity" => "baseDex",
            "intelligence" => "baseMag",
            "faith" => "baseFai",
            "arcane" => "baseLuc",
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        static void CheckHeroStatusParam(
            string paramsDir, string defsDir, HeroIds ids, VerifyPack pack, VerifyReport report, bool applyStats)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "HeroStatusParam");
            var levels = pack.Config.Stats?.Levels;
            for (int i = 0; i < 4; i++)
            {
                var id = ids.HeroStatusBase + i;
                if (!ParamSet.TryFindRow(param, id, out var row))
                {
                    report.Errors.Add($"FAIL {pack.Name}: HeroStatusParam row {id} missing");
                    continue;
                }
                report.Checks.Add($"OK   {pack.Name}: HeroStatusParam row {id}");

                if (!applyStats || levels == null || levels.Count != 4) continue;
                var level = levels[i];
                report.Check($"{pack.Name}: HeroStatusParam[{id}].totalLevel = {level.Level}",
                    Convert.ToInt32(ParamSet.Get(row, "totalLevel")) == level.Level);
                foreach (var (name, value) in level.Values())
                {
                    var field = StatAnalysisReport.FieldFor(name);
                    report.Check($"{pack.Name}: HeroStatusParam[{id}].{field} = {value}",
                        Convert.ToInt32(ParamSet.Get(row, field)) == value);
                }
            }
        }

        static void CheckTrainingHints(
            string paramsDir, string defsDir, HeroIds ids, bool useTextBase,
            VerifyPack pack, VerifyReport report)
        {
            const string paramName = "HeroOperationExplanationParam";
            var param = ParamSet.Load(paramsDir, defsDir, paramName);
            for (int i = 0; i < HeroBuildPipeline.TrainingTexts.Length; i++)
            {
                var id = ids.OperationId(i);
                var found = ParamSet.TryFindRow(param, id, out var row);
                report.Check($"{pack.Name}: {paramName} row {id}", found);
                if (found && useTextBase)
                {
                    int expected = ids.TextBase + HeroBuildPipeline.TrainingTexts[i].HintOffset;
                    report.Check($"{pack.Name}: {paramName}[{id}].hintTextId = {expected}",
                        Convert.ToInt32(ParamSet.Get(row, "hintTextId")) == expected);
                    report.Check($"{pack.Name}: {paramName}[{id}].shortcutTextId = -1",
                        Convert.ToInt32(ParamSet.Get(row, "shortcutTextId")) == -1);
                }
            }
        }

        static void CheckMessages(
            string packageDir, VerifyPack pack, HeroIds ids, int nameId, bool useTextBase,
            VerifyOptions options, VerifyReport report)
        {
            OodleSupport.Ensure();
            var languages = options.Languages?.Count > 0
                ? options.Languages.Select(LanguageCodes.ToGameFolder).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : HeroBuildPipeline.AllGameLanguages.ToList();

            foreach (var language in languages)
            {
                var binderPath = Path.Combine(packageDir, "msg", language, "menu_dlc01.msgbnd.dcx");
                if (!File.Exists(binderPath))
                {
                    report.Warnings.Add($"{pack.Name}: msg/{language} binder not found");
                    continue;
                }

                var bnd = MsgBinder.Read(binderPath);
                foreach (var fmgName in new[] { HeroBuildPipeline.MenuTextFmg, HeroBuildPipeline.MenuTextDlcFmg })
                {
                    if (!MsgBinder.TryFindFile(bnd, fmgName, out var file))
                    {
                        report.Warnings.Add($"{pack.Name}: msg/{language}/{fmgName} not found");
                        continue;
                    }

                    var fmg = FMG.Read(file.Bytes);
                    if (useTextBase)
                    {
                        for (int i = 0; i < TextKeys.Length; i++)
                        {
                            var expected = ResolveText(pack.Config, language, TextKeys[i]);
                            var actual = FmgFile.Get(fmg, ids.TextBase + i);
                            report.Check(
                                $"{pack.Name}: msg/{language}/{fmgName}[{ids.TextBase + i}] = \"{expected}\"",
                                actual == expected);
                        }
                    }
                    else
                    {
                        var expected = ResolveText(pack.Config, language, "name");
                        var actual = FmgFile.Get(fmg, nameId);
                        report.Check(
                            $"{pack.Name}: msg/{language}/{fmgName}[{nameId}] = \"{expected}\"",
                            actual == expected);
                    }
                }
            }
        }

        static string HeroParamTextField(int offset) => offset switch
        {
            0 => "characterNameId",
            1 => "characterSkillTitleId",
            2 => "characterSkillSummaryId",
            3 => "ultimateArtTitleId",
            4 => "ultimateArtSummaryId",
            5 => "passiveAbilityTitleId",
            6 => "passiveAbilitySummaryId",
            7 => "backgroundDescriptionId",
            8 => "characterSkillDescriptionId",
            9 => "ultimateArtDescriptionId",
            10 => "passiveAbilityDescriptionId",
            _ => throw new ArgumentOutOfRangeException(nameof(offset)),
        };

        static string ResolveText(HeroConfig config, string language, string key)
        {
            var value = Get(config.Locale(language), key);
            if (!string.IsNullOrWhiteSpace(value)) return value;
            value = Get(config.Locale("en"), key);
            return value ?? string.Empty;
        }

        static string Get(HeroLocale locale, string key) => key switch
        {
            "name" => locale?.Name,
            "skillTitle" => locale?.SkillTitle,
            "skillSummary" => locale?.SkillSummary,
            "ultimateTitle" => locale?.UltimateTitle,
            "ultimateSummary" => locale?.UltimateSummary,
            "passiveTitle" => locale?.PassiveTitle,
            "passiveSummary" => locale?.PassiveSummary,
            "background" => locale?.Background,
            "skillDescription" => locale?.SkillDescription ?? locale?.SkillSummary,
            "ultimateDescription" => locale?.UltimateDescription ?? locale?.UltimateSummary,
            "passiveDescription" => locale?.PassiveDescription ?? locale?.PassiveSummary,
            _ => null,
        };
    }
}
