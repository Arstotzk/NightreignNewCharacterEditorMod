using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SoulsFormats;

namespace NrCore
{
    public sealed class BuildOptions
    {
        /// <summary>Single-pack mode: path to hero.json or a pack directory.</summary>
        public string ConfigPath { get; set; }

        /// <summary>Multi-pack mode: directory that contains hero packs (default: repo/heroes).</summary>
        public string HeroesDir { get; set; }

        /// <summary>Registry path (default: repo/build/registry.json).</summary>
        public string RegistryPath { get; set; }

        public string GameDir { get; set; }
        public string VanillaRegulation { get; set; }
        public string OutDir { get; set; } = "dist";
        public string ParamdefsDir { get; set; }
        public string DictionaryPath { get; set; }
        /// <summary>Mod folder whose chr/c0000.anibnd.dcx replaces the game one as the base (MoreWeapons).</summary>
        public string AnimBase { get; set; }
        public string MotionGraphDonor { get; set; }
        /// <summary>Mod files used as the base for regulation, message and material edits.</summary>
        public string ModBase { get; set; }

        /// <summary>Legacy single-pack override. When set, registry is bypassed.</summary>
        public int? Slot { get; set; }

        /// <summary>Legacy single-pack name-id override. When set, only the name is written.</summary>
        public int? NameId { get; set; }

        public bool IncludeMessages { get; set; } = true;
        public bool CleanOut { get; set; } = true;

        /// <summary>Apply stats.levels to HeroStatusParam, CharaInitParam and HeroMenuParam grades.</summary>
        public bool ApplyStats { get; set; } = true;

        public bool StrictStats { get; set; }
        public bool GenerateRuntimeFiles { get; set; } = true;

        /// <summary>Languages to build. Null means all 15 game languages.</summary>
        public IReadOnlyList<string> Languages { get; set; }

        public string ReportPath { get; set; }
    }

    public sealed class HeroBuildInfo
    {
        public string Pack { get; set; }
        public string Config { get; set; }
        public string Guid { get; set; }
        public int Slot { get; set; }
        public string CloneFrom { get; set; }

        /// <summary>Vanilla hero id overwritten by this pack (replaceHero mode), or null.</summary>
        public int? ReplacesHero { get; set; }

        public string TextMode { get; set; }
        public Dictionary<string, int> Ids { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>();
        public List<string> Warnings { get; } = new List<string>();
    }

    public sealed class BuildReport
    {
        public int SchemaVersion { get; set; } = 1;
        public string BuiltAt { get; set; }
        public string OutDir { get; set; }
        public string RegistryPath { get; set; }
        public string VanillaRegulation { get; set; }
        public string GameDir { get; set; }
        public string GameVersion { get; set; }
        public bool GameVersionSupported { get; set; }
        public bool BattleRecord { get; set; }
        public string Regulation { get; set; }
        public string ReportPath { get; set; }
        public List<string> Languages { get; } = new List<string>();
        public List<HeroBuildInfo> Heroes { get; } = new List<HeroBuildInfo>();
        public List<string> MessageBinders { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();

        [JsonIgnore]
        public bool Success => Errors.Count == 0;

        public void Save(string path)
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            });
            var parent = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.WriteAllText(path, json);
        }
    }

    public sealed class HeroBuildException : Exception
    {
        public IReadOnlyList<string> Errors { get; }

        public HeroBuildException(string message, IReadOnlyList<string> errors = null) : base(message)
        {
            Errors = errors ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Config-driven builder: hero packs -> one regulation.bin + FMG binders for all languages.
    /// </summary>
    public static class HeroBuildPipeline
    {
        public const string MenuBinderPath = "msg/{0}/menu_dlc01.msgbnd.dcx";
        public const string MenuTextFmg = "CL_MenuText.fmg";
        public const string MenuTextDlcFmg = "CL_MenuText_dlc01.fmg";

        public static readonly IReadOnlyList<string> AllGameLanguages = new[]
        {
            "araae", "deude", "engus", "frafr", "itait", "jpnjp", "korkr",
            "polpl", "porbr", "rusru", "spaar", "spaes", "thath", "zhocn", "zhotw",
        };

        static readonly TextField[] TextFields =
        {
            new TextField("characterNameId", 0, "name", l => l?.Name),
            new TextField("characterSkillTitleId", 1, "skillTitle", l => l?.SkillTitle),
            new TextField("characterSkillSummaryId", 2, "skillSummary", l => l?.SkillSummary),
            new TextField("ultimateArtTitleId", 3, "ultimateTitle", l => l?.UltimateTitle),
            new TextField("ultimateArtSummaryId", 4, "ultimateSummary", l => l?.UltimateSummary),
            new TextField("passiveAbilityTitleId", 5, "passiveTitle", l => l?.PassiveTitle),
            new TextField("passiveAbilitySummaryId", 6, "passiveSummary", l => l?.PassiveSummary),
            new TextField("backgroundDescriptionId", 7, "background", l => l?.Background),
            new TextField("characterSkillDescriptionId", 8, "skillDescription", l => l?.SkillDescription ?? l?.SkillSummary),
            new TextField("ultimateArtDescriptionId", 9, "ultimateDescription", l => l?.UltimateDescription ?? l?.UltimateSummary),
            new TextField("passiveAbilityDescriptionId", 10, "passiveDescription", l => l?.PassiveDescription ?? l?.PassiveSummary),
        };

        // Training HUD uses alternate HeroParam titles and operation hints, not the
        // title fields shown in Character Select and the Visual Codex.
        internal static readonly (string TitleField, int TitleOffset, int HintOffset)[] TrainingTexts =
        {
            ("unknown_39", 5, 6),     // passive
            ("fh_unknown_00", 1, 2),  // character skill
            ("fh_unknown_01", 3, 4),  // ultimate art
        };

        sealed class Pack
        {
            public string Path;
            public string Name;
            public HeroConfig Config;
            public HeroIds Ids;
            public int NameId;
            public bool UseTextBase;
            public int? ReplaceHeroId;
            public List<string> Warnings { get; } = new List<string>();
            /// <summary>Existing vanilla text IDs that the UI reads directly; overwrite for replace packs.</summary>

        }

        public static BuildReport Build(BuildOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            OodleSupport.Ensure();

            var root = RepoLayout.FindRoot();
            options.OutDir = Path.GetFullPath(options.OutDir);
            var report = new BuildReport
            {
                BuiltAt = DateTime.UtcNow.ToString("o"),
                OutDir = options.OutDir,
            };

            var packs = LoadPacks(options, report);
            var registry = ResolveRegistry(options, packs, report);
            if (registry != null) report.RegistryPath = registry.Path;
            ResolveSlots(options, packs, registry, report);

            var gameDir = GameLocator.Find(options.GameDir);
            report.GameDir = gameDir;

            var vanilla = ResolveVanillaRegulation(options, gameDir);
            report.VanillaRegulation = vanilla;

            var versions = FrameworkVersions.Load();
            if (gameDir != null)
            {
                var version = GameVersion.Check(gameDir, versions);
                report.GameVersion = version.Detected;
                report.GameVersionSupported = version.IsSupported;
                if (!string.IsNullOrWhiteSpace(version.Warning)) report.Warnings.Add(version.Warning);
            }
            CheckVanillaRegulation(vanilla, versions, report);
            var regulationBase = options.ModBase == null ? vanilla : Path.Combine(options.ModBase, "regulation.bin");
            if (options.ModBase != null)
            {
                var original = Regulation.Decrypt(vanilla);
                var mod = Regulation.Decrypt(regulationBase);
                if (original.Version != mod.Version || original.Format != mod.Format ||
                    original.Extended != mod.Extended ||
                    !original.Files.Select(f => (f.ID, f.Name)).OrderBy(f => f.ID)
                        .SequenceEqual(mod.Files.Select(f => (f.ID, f.Name)).OrderBy(f => f.ID)))
                    throw new HeroBuildException($"Mod regulation layout does not match vanilla: {regulationBase}");
            }

            var defsDir = RepoLayout.FindParamdefs(options.ParamdefsDir);
            var languages = ResolveLanguages(options, report);
            FillNames(packs, languages, report);

            var tempRoot = Path.Combine(Path.GetTempPath(), "NrHeroBuilder", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var paramsDir = Path.Combine(tempRoot, "params");
                Regulation.Extract(regulationBase, paramsDir);

                CheckParamIdConflicts(paramsDir, defsDir, packs, report);
                if (options.ApplyStats)
                    CheckStatBudgets(paramsDir, defsDir, packs, report, options.StrictStats);

                // Reserve slots before writing output. Slots are never reused, even if a later step fails.
                if (registry != null) registry.SaveAs(registry.Path);

                if (options.CleanOut && Directory.Exists(options.OutDir))
                    Directory.Delete(options.OutDir, true);
                Directory.CreateDirectory(options.OutDir);

                foreach (var pack in packs)
                {
                    if (pack.ReplaceHeroId.HasValue)
                    {
                        HeroCloner.Replace(paramsDir, defsDir, new ReplaceHeroOptions
                        {
                            TargetHero = pack.ReplaceHeroId.Value,
                            FromHero = HeroCatalog.ResolveVanillaId(pack.Config.CloneFrom),
                            NameId = pack.NameId,
                        });
                    }
                    else
                    {
                        HeroCloner.Clone(paramsDir, defsDir, new CloneHeroOptions
                        {
                            NewSlot = pack.Ids.Slot,
                            FromHero = HeroCatalog.ResolveVanillaId(pack.Config.CloneFrom),
                            NameId = pack.NameId,
                            OverwriteExisting = false,
                        });
                    }

                    if (pack.UseTextBase)
                        ApplyTextIds(paramsDir, defsDir, pack.Ids);

                    ApplyParamOverlays(paramsDir, defsDir, pack);
                    ApplyWeaponVariant(paramsDir, defsDir, pack, options.ModBase != null);
                    ApplyParamRows(paramsDir, defsDir, pack);
                    ApplyLoadout(paramsDir, defsDir, pack);
                    ApplyArmorModels(paramsDir, defsDir, pack);
                    if (HasPassive(pack)) ApplyPassiveMarker(paramsDir, defsDir, pack);

                    if (options.ApplyStats && pack.Config.Stats?.Levels?.Count == 4)
                        ApplyStats(paramsDir, defsDir, pack.Ids, pack.Config.Stats);
                }

                foreach (var pack in packs)
                    ApplyRelicRolls(paramsDir, defsDir, pack);

                var invaders = packs.Where(p => p.Config.Invasion != null).ToArray();
                foreach (var pack in invaders)
                    Invasions.ApplyParams(paramsDir, defsDir, pack.Ids, pack.Config);
                var forced = invaders.Where(p => p.Config.Invasion.ForceNightSpawn).ToArray();
                if (forced.Length > 1)
                    throw new HeroBuildException("Only one hero can force night invasion spawns");
                if (forced.Length == 1)
                    Invasions.ForceNightSpawn(paramsDir, defsDir, forced[0].Ids);
                Invasions.WriteEvents(options, gameDir,
                    invaders.Select(p => (p.Ids, p.Config.Invasion, HasPassive(p))).ToArray());

                foreach (var pack in packs.Where(p => p.Config.BattleRecord))
                {
                    if (pack.ReplaceHeroId.HasValue || pack.Ids.Slot != 11)
                        throw new HeroBuildException($"{pack.Name}: battleRecord requires custom slot 11");
                    AddBattleRecordRows(paramsDir, defsDir);
                    report.BattleRecord = true;
                }

                foreach (var pack in packs) CopyParts(pack, options.OutDir);
                AddMaterials(packs, options.ModBase, gameDir, options.DictionaryPath, options.OutDir);
                AddAnimations(packs, gameDir, options.DictionaryPath, options.OutDir);
                var animBase = options.AnimBase ?? options.ModBase;
                if (options.ModBase != null)
                    foreach (var motion in packs.Select(p => p.Config.Weapon?.Variant?.CombinedMotion).OfType<HeroWeaponMotion>())
                        WeaponMotion.Clone(motion, animBase, options.OutDir, tempRoot, options.MotionGraphDonor);
                ImportTaeAnimations(packs, animBase, gameDir, options.DictionaryPath, options.OutDir, options.ModBase != null);

                WriteRelicAliases(packs, options.OutDir);

                var regulationOut = Path.Combine(options.OutDir, "regulation.bin");
                Regulation.Apply(regulationBase, paramsDir, regulationOut, DCX.Type.DCX_ZSTD);
                report.Regulation = regulationOut;

                if (options.IncludeMessages)
                    BuildMessages(packs, languages, options, gameDir, tempRoot, report);

                if (options.GenerateRuntimeFiles)
                    GenerateRuntimeFiles(report, languages, versions);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { /* best effort */ }
            }

            report.ReportPath = options.ReportPath ?? Path.Combine(root, "build", "report.json");
            report.Save(report.ReportPath);
            return report;
        }

        static List<Pack> LoadPacks(BuildOptions options, BuildReport report)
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
                throw new HeroBuildException("no hero packs found",
                    new[] { "Add heroes/<name>/hero.json or heroes/<name>.hero.json, or pass --config." });

            var packs = new List<Pack>();
            var errors = new List<string>();
            foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var config = HeroConfig.Load(path);
                    var (configErrors, configWarnings) = config.Validate();
                    if (configErrors.Count > 0)
                    {
                        errors.AddRange(configErrors.Select(e => $"{path}: {e}"));
                        continue;
                    }
                    var pack = new Pack
                    {
                        Path = path,
                        Name = HeroPacks.PackName(path),
                        Config = config,
                    };
                    pack.Warnings.AddRange(configWarnings);
                    packs.Add(pack);
                }
                catch (Exception ex)
                {
                    errors.Add($"{path}: {ex.Message}");
                }
            }

            if (errors.Count > 0) throw new HeroBuildException("invalid hero config(s)", errors);

            var duplicates = packs
                .GroupBy(p => p.Config.Guid, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .ToList();
            if (duplicates.Count > 0)
            {
                var messages = duplicates
                    .Select(g => $"GUID {g.Key} is used by: {string.Join(", ", g.Select(p => p.Name))}")
                    .ToList();
                throw new HeroBuildException("duplicate hero GUID(s)", messages);
            }

            return packs;
        }

        static HeroRegistry ResolveRegistry(BuildOptions options, List<Pack> packs, BuildReport report)
        {
            if (options.Slot.HasValue)
            {
                if (packs.Count > 1)
                    throw new HeroBuildException("--slot can only be used with a single --config pack");
                return null;
            }

            if (options.NameId.HasValue && packs.Count > 1)
                throw new HeroBuildException("--name-id can only be used with a single --config pack");

            var path = options.RegistryPath ?? Path.Combine(RepoLayout.FindRoot(), "build", "registry.json");
            return HeroRegistry.Load(path);
        }

        static void ResolveSlots(BuildOptions options, List<Pack> packs, HeroRegistry registry, BuildReport report)
        {
            var used = new HashSet<int>();
            foreach (var pack in packs.OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase))
            {
                int? replaceHeroId = null;
                if (!string.IsNullOrWhiteSpace(pack.Config.ReplaceHero))
                {
                    replaceHeroId = HeroCatalog.ResolveVanillaId(pack.Config.ReplaceHero);
                    if (options.Slot.HasValue)
                        throw new HeroBuildException("--slot cannot be combined with replaceHero",
                            new[] { $"{pack.Name}: replaceHero already fixes the target slot to {replaceHeroId}" });
                }

                int slot;
                if (replaceHeroId.HasValue)
                {
                    slot = replaceHeroId.Value;
                }
                else
                {
                    slot = options.Slot ?? registry.GetOrAssignSlot(pack.Config.Guid, pack.Name);
                }

                if (!used.Add(slot))
                    throw new HeroBuildException("slot conflict", new[] { $"slot {slot} is assigned to more than one hero pack" });

                pack.ReplaceHeroId = replaceHeroId;
                pack.Ids = replaceHeroId.HasValue ? HeroIds.ForVanillaHero(slot) : new HeroIds(slot);
                pack.UseTextBase = !options.NameId.HasValue;
                pack.NameId = options.NameId ?? pack.Ids.TextBase;

                var info = new HeroBuildInfo
                {
                    Pack = pack.Name,
                    Config = pack.Config.ConfigPath,
                    Guid = pack.Config.Guid,
                    Slot = slot,
                    CloneFrom = pack.Config.CloneFrom,
                    ReplacesHero = replaceHeroId,
                    TextMode = pack.UseTextBase ? "textBase" : "legacy",
                    Ids = new Dictionary<string, int>
                    {
                        ["heroParam"] = pack.Ids.HeroParam,
                        ["heroMenuParam"] = pack.Ids.HeroMenuParam,
                        ["charaInitPlayer"] = pack.Ids.CharaInitPlayer,
                        ["charaInitMenu"] = pack.Ids.CharaInitMenu,
                        ["heroStatusBase"] = pack.Ids.HeroStatusBase,
                        ["heroOperationBase"] = pack.Ids.HeroOperationBase,
                        ["textBase"] = pack.Ids.TextBase,
                        ["nameId"] = pack.NameId,
                    },
                };
                if (!replaceHeroId.HasValue) info.Ids["iconBase"] = pack.Ids.IconBase;
                info.Warnings.AddRange(pack.Warnings);
                AddStageWarnings(pack, info, options.ApplyStats);
                report.Heroes.Add(info);
            }

            if (registry != null)
            {
                foreach (var info in report.Heroes)
                {
                    if (info.ReplacesHero.HasValue) continue;
                    if (!registry.TryGetSlot(info.Guid, out var registered) || registered != info.Slot)
                        throw new HeroBuildException("registry inconsistency",
                            new[] { $"GUID {info.Guid} was not registered at slot {info.Slot}" });
                }
            }
        }

        static void AddStageWarnings(Pack pack, HeroBuildInfo info, bool applyStats)
        {
            if (info.ReplacesHero.HasValue)
                info.Warnings.Add(
                    $"replaceHero: overwrites vanilla hero {info.ReplacesHero} in place; " +
                    "the original vanilla character is no longer available");

            if (pack.Config.Skills != null && !pack.Config.Skills.Disable)
                info.Warnings.Add("skills.* behavior is not applied (texts/loadout only; Stage 4).");
            if (pack.Config.Skills?.Disable == true)
                info.Warnings.Add("skills.disable: ability weapons/SpEffects are removed, so skill/ultimate do nothing.");
            if (pack.Config.Weapon != null && pack.Config.Weapon.RightHand < -1)
                info.Warnings.Add("weapon.rightHand is invalid; equipment override skipped.");
            if (pack.Config.Stats?.Levels?.Count > 0 && !applyStats)
                info.Warnings.Add("stats.levels is present but stats application is disabled (--no-stats).");
            if (applyStats && pack.Config.Stats?.Levels?.Count == 4 && pack.Config.Stats.Grades == null)
                info.Warnings.Add("stats.grades is missing; hero-select grades will be cloned from " + pack.Config.CloneFrom + ".");

            if (pack.Config.Assets != null)
            {
                foreach (var (name, path) in pack.Config.Assets.Values())
                {
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    var full = Path.Combine(pack.Config.PackDirectory, path);
                    if (!File.Exists(full))
                        info.Warnings.Add($"asset '{name}' not found: {path}");
                }
            }
        }

        static IReadOnlyList<string> ResolveLanguages(BuildOptions options, BuildReport report)
        {
            var languages = options.Languages?.Count > 0
                ? options.Languages.Select(LanguageCodes.ToGameFolder).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : AllGameLanguages.ToList();
            report.Languages.AddRange(languages);
            return languages;
        }

        static void FillNames(List<Pack> packs, IReadOnlyList<string> languages, BuildReport report)
        {
            foreach (var info in report.Heroes)
            {
                var pack = packs.FirstOrDefault(p => string.Equals(p.Name, info.Pack, StringComparison.OrdinalIgnoreCase));
                if (pack == null) continue;
                foreach (var language in languages)
                    info.Names[language] = ResolveText(pack.Config, language, TextFields[0]);
            }
        }

        static string ResolveVanillaRegulation(BuildOptions options, string gameDir)
        {
            if (!string.IsNullOrWhiteSpace(options.VanillaRegulation))
            {
                if (!File.Exists(options.VanillaRegulation))
                    throw new FileNotFoundException("vanilla regulation not found: " + options.VanillaRegulation);
                return Path.GetFullPath(options.VanillaRegulation);
            }

            if (gameDir != null)
            {
                var fromGame = Path.Combine(gameDir, "regulation.bin");
                if (File.Exists(fromGame)) return fromGame;
            }

            var cached = RepoLayout.FindVanillaRegulation();
            if (cached != null) return cached;

            throw new FileNotFoundException(
                "vanilla regulation.bin not found. Pass --game <dir> or --vanilla-regulation <path>.");
        }

        static void CheckParamIdConflicts(string paramsDir, string defsDir, List<Pack> packs, BuildReport report)
        {
            var errors = new List<string>();
            foreach (var pack in packs)
            {
                // replaceHero intentionally reuses vanilla row IDs.
                if (pack.ReplaceHeroId.HasValue) continue;

                CheckFree(paramsDir, defsDir, "HeroParam", pack.Ids.HeroParam, pack, errors);
                CheckFree(paramsDir, defsDir, "HeroMenuParam", pack.Ids.HeroMenuParam, pack, errors);
                CheckFree(paramsDir, defsDir, "CharaInitParam", pack.Ids.CharaInitPlayer, pack, errors);
                CheckFree(paramsDir, defsDir, "CharaInitParam", pack.Ids.CharaInitMenu, pack, errors);
                for (int i = 0; i < 4; i++)
                    CheckFree(paramsDir, defsDir, "HeroStatusParam", pack.Ids.HeroStatusBase + i, pack, errors);
                for (int i = 0; i < 3; i++)
                    CheckFree(paramsDir, defsDir, "HeroOperationExplanationParam", pack.Ids.HeroOperationBase + i, pack, errors);
                if (HasPassive(pack))
                {
                    CheckFree(paramsDir, defsDir, "SpEffectParam", pack.Ids.PassiveSpEffect, pack, errors);
                    CheckFree(paramsDir, defsDir, "EquipParamProtector", pack.Ids.PassiveHelm, pack, errors);
                }
            }

            if (errors.Count > 0) throw new HeroBuildException("param ID conflict(s)", errors);
        }

        static void CheckFree(string paramsDir, string defsDir, string paramName, int id, Pack pack, List<string> errors)
        {
            var param = ParamSet.Load(paramsDir, defsDir, paramName);
            if (ParamSet.TryFindRow(param, id, out _))
                errors.Add($"{pack.Name} (slot {pack.Ids.Slot}): {paramName} row {id} already exists in vanilla");
        }

        static void ApplyTextIds(string paramsDir, string defsDir, HeroIds ids)
        {
            ParamSet.Edit(paramsDir, defsDir, "HeroParam", param =>
            {
                var row = ParamSet.FindRow(param, ids.HeroParam);
                foreach (var field in TextFields)
                    ParamSet.Set(row, field.ParamField, ids.TextBase + field.Offset);
                foreach (var (field, offset, _) in TrainingTexts)
                    if (row[field] != null) ParamSet.Set(row, field, ids.TextBase + offset);
            });
        }

        /// <summary>
        /// Applies the pack's declared loadout to its CharaInit rows: armor,
        /// weapon and (optionally) disabled ability weapons. Also copies the
        /// selected vanilla hero's portraits/icons for the grid entry.
        /// </summary>
        static void ApplyLoadout(string paramsDir, string defsDir, Pack pack)
        {
            var cfg = pack.Config;
            bool armor = cfg.Appearance?.Armor != null;
            bool weapon = cfg.Weapon != null;
            bool disableSkills = cfg.Skills?.Disable == true;
            string bodyFrom = cfg.Appearance?.BodyFrom;
            double? scale = cfg.Appearance?.Scale;
            int? selectionBackground = cfg.Appearance?.SelectionBackground;
            bool body = !string.IsNullOrWhiteSpace(bodyFrom) || scale.HasValue;

            if (selectionBackground.HasValue)
            {
                ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
                {
                    foreach (var id in new[] { pack.Ids.CharaInitPlayer, pack.Ids.CharaInitMenu })
                    {
                        var row = ParamSet.FindRow(param, id);
                        if (row != null) ParamSet.Set(row, "heroSelectionBackgroundId", selectionBackground.Value);
                    }
                });
            }

            if (armor || weapon || disableSkills || body)
            {
                ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
                {
                    foreach (var id in new[] { pack.Ids.CharaInitPlayer, pack.Ids.CharaInitMenu })
                    {
                        var row = ParamSet.FindRow(param, id);
                        if (!string.IsNullOrWhiteSpace(bodyFrom))
                        {
                            // Body type lives in these CharaInit fields (Wylder 10/0/1.0, Guardian 11/5/1.15).
                            int src = id == pack.Ids.CharaInitPlayer ? 50000 : 30000;
                            var from = ParamSet.FindRow(param, src + 100 * (HeroCatalog.ResolveVanillaId(bodyFrom) - 1));
                            foreach (var f in new[] { "tUnknown_1", "tUnknown_16d", "CharacterScale" })
                                ParamSet.Set(row, f, ParamSet.Get(from, f));
                        }
                        if (scale.HasValue) ParamSet.Set(row, "CharacterScale", (float)scale.Value);
                        if (armor)
                        {
                            ParamSet.Set(row, "equip_Helm", cfg.Appearance.Armor.Head);
                            ParamSet.Set(row, "equip_Armer", cfg.Appearance.Armor.Body);
                            ParamSet.Set(row, "equip_Gaunt", cfg.Appearance.Armor.Arms);
                            ParamSet.Set(row, "equip_Leg", cfg.Appearance.Armor.Legs);
                        }
                        if (weapon)
                        {
                            ParamSet.Set(row, "equip_Wep_Right_1", cfg.Weapon.RightHand);
                            ParamSet.Set(row, "equip_Wep_Left_1", cfg.Weapon.LeftHand);
                            ParamSet.Set(row, "equip_Wep_Right_2", -1);
                            ParamSet.Set(row, "equip_Wep_Right_3", -1);
                            ParamSet.Set(row, "equip_Wep_Left_2", -1);
                            ParamSet.Set(row, "equip_Wep_Left_3", -1);
                        }
                        if (disableSkills)
                        {
                            ParamSet.Set(row, "characterSkillWeapon", -1);
                            ParamSet.Set(row, "ultimateArtWeapon", -1);
                        }
                    }
                });
            }

            if (!string.IsNullOrWhiteSpace(cfg.Appearance?.IconHero))
            {
                int iconHero = HeroCatalog.ResolveVanillaId(cfg.Appearance.IconHero);
                ParamSet.Edit(paramsDir, defsDir, "HeroParam", param =>
                {
                    var src = ParamSet.FindRow(param, iconHero);
                    var dst = ParamSet.FindRow(param, pack.Ids.HeroParam);
                    foreach (var field in new[]
                    {
                        "properPortraitId", "simplePortraitId",
                        "characterSkillIconId", "ultimateArtIconId",
                        "passiveAbilityIconId", "smallHudIconId",
                    })
                    {
                        ParamSet.Set(dst, field, ParamSet.Get(src, field));
                    }
                });
            }

            // Custom icon art (packed into the menu atlas by scripts/build_hero_icons.py).
            var icons = CustomIconFields(pack);
            if (icons.Count > 0)
            {
                ParamSet.Edit(paramsDir, defsDir, "HeroParam", param =>
                {
                    var row = ParamSet.FindRow(param, pack.Ids.HeroParam);
                    foreach (var (field, id) in icons) ParamSet.Set(row, field, id);
                });
            }

            // The training overlay takes its body text from each operation hint.
            // Clear inherited secondary hints and optionally disable the ability SpEffects.
            int baseText = pack.Ids.TextBase;
            ParamSet.Edit(paramsDir, defsDir, "HeroOperationExplanationParam", param =>
            {
                for (int i = 0; i < TrainingTexts.Length; i++)
                {
                    var row = ParamSet.FindRow(param, pack.Ids.OperationId(i));
                    if (pack.UseTextBase)
                    {
                        ParamSet.Set(row, "hintTextId", baseText + TrainingTexts[i].HintOffset);
                        ParamSet.Set(row, "shortcutTextId", -1);
                    }
                    if (disableSkills) ParamSet.Set(row, "spEffectId", -1);
                }
            });
        }

        /// <summary>
        /// appearance.models: own copies of the armor pieces with another model
        /// (e.g. ER parts). The game draws a piece only with the right model category
        /// and gender (ER/NR: head 5, body 2, arms 1, legs 6; gender 4 = both).
        /// </summary>
        static void ApplyArmorModels(string paramsDir, string defsDir, Pack pack)
        {
            var models = pack.Config.Appearance?.Models;
            if (models == null) return;
            var ids = pack.Ids;
            string[] fields = { "equip_Helm", "equip_Armer", "equip_Gaunt", "equip_Leg" };
            byte[] categories = { 5, 2, 1, 6 };
            int[] wanted = models.Values().Select(v => v.Value).ToArray();
            var source = new int[4];
            ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
            {
                for (int i = 0; i < 4; i++)
                {
                    if (wanted[i] < 0) continue;
                    source[i] = (int)ParamSet.Get(ParamSet.FindRow(param, ids.CharaInitPlayer), fields[i]);
                    foreach (var id in new[] { ids.CharaInitPlayer, ids.CharaInitMenu })
                        ParamSet.Set(ParamSet.FindRow(param, id), fields[i], ids.ArmorCopy(i));
                }
            });
            ParamSet.Edit(paramsDir, defsDir, "EquipParamProtector", param =>
            {
                for (int i = 0; i < 4; i++)
                {
                    if (wanted[i] < 0) continue;
                    var row = new PARAM.Row(ParamSet.FindRow(param, source[i])) { ID = ids.ArmorCopy(i) };
                    ParamSet.Set(row, "equipModelId", (ushort)wanted[i]);
                    ParamSet.Set(row, "equipModelCategory", categories[i]);
                    ParamSet.Set(row, "equipModelGender", (byte)4);
                    ParamSet.AddOrReplace(param, row);
                }
            });
        }

        /// <summary>Copies a pack's assets/parts/* (model files) to the package's parts/.</summary>
        static void CopyParts(Pack pack, string outDir)
        {
            var src = Path.Combine(Path.GetDirectoryName(pack.Path), "assets", "parts");
            if (!Directory.Exists(src)) return;
            var dst = Path.Combine(outDir, "parts");
            Directory.CreateDirectory(dst);
            foreach (var file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
        }

        const string MaterialBinder = "material/allmaterial_dlc01.matbinbnd.dcx";
        const string MaterialDir = @"W:\CL\data\Target\INTERROOT_win64\material\matbin_DLC01\Parts_DLC01\matxml\";

        /// <summary>
        /// Adds packs' assets/material/*.matbin (materials of imported ER parts, which NR
        /// lacks, e.g. ER DLC armor) to NR's allmaterial_dlc01 binder in the package.
        /// Without them the part loads but is not drawn.
        /// </summary>
        static void AddMaterials(List<Pack> packs, string modBase, string gameDir, string dictionaryPath, string outDir)
        {
            var files = packs
                .Select(p => Path.Combine(Path.GetDirectoryName(p.Path), "assets", "material"))
                .Where(Directory.Exists)
                .SelectMany(d => Directory.GetFiles(d, "*.matbin"))
                .ToList();
            if (files.Count == 0) return;
            var basePath = modBase == null ? null : Path.Combine(modBase, MaterialBinder);
            var bytes = File.Exists(basePath) ? File.ReadAllBytes(basePath) : ExtractGameFile(
                gameDir ?? throw new HeroBuildException("assets/material needs --game or a material binder in --mod-base"),
                dictionaryPath, MaterialBinder);
            var bnd = OodleSupport.RunWithOodle(() => BND4.Read(bytes));
            var byName = bnd.Files.ToLookup(f => Path.GetFileName(f.Name.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase);
            var added = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
            int nextId = bnd.Files.Max(f => f.ID) + 1;
            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                var existing = byName[name].SingleOrDefault(f => string.Equals(f.Name, MaterialDir + name, StringComparison.OrdinalIgnoreCase))
                    ?? (byName[name].Count() == 1 ? byName[name].Single() : added.GetValueOrDefault(name));
                if (existing != null) { existing.Bytes = File.ReadAllBytes(file); continue; }
                var material = new BinderFile(Binder.FileFlags.Flag1, nextId++, MaterialDir + name, File.ReadAllBytes(file));
                bnd.Files.Add(material);
                added.Add(name, material);
            }
            var outPath = Path.Combine(outDir, MaterialBinder);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            OodleSupport.RunWithOodle(() => bnd.Write(outPath));
        }

        /// <summary>
        /// Adds the rows of the pack's assets/params/&lt;ParamName&gt;.param (partial params,
        /// e.g. an ER weapon imported via `NrParamTool keep-rows`) to the regulation.
        /// Only new IDs: a vanilla row is never overwritten.
        /// </summary>
        static readonly HashSet<string> WeaponTemplateParams = new(StringComparer.OrdinalIgnoreCase)
        {
            "EquipParamWeapon", "BehaviorParam_PC", "AtkParam_Pc", "Bullet",
            "SwordArtsParam", "SwordArtsTableParam", "WepAbsorpPosParam",
        };

        static void ApplyParamOverlays(string paramsDir, string defsDir, Pack pack)
        {
            var dir = Path.Combine(Path.GetDirectoryName(pack.Path), "assets", "params");
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir, "*.param"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (pack.Config.Weapon?.Variant != null && WeaponTemplateParams.Contains(name)) continue;
                var overlay = ParamSet.Load(Path.GetDirectoryName(file), defsDir, name);
                ParamSet.Edit(paramsDir, defsDir, name, param =>
                {
                    var taken = overlay.Rows.Where(r => ParamSet.TryFindRow(param, r.ID, out _)).Select(r => r.ID).ToList();
                    if (taken.Count > 0)
                        throw new HeroBuildException($"{pack.Name}: assets/params/{name}.param rows already exist", taken.Select(id => id.ToString()).ToList());
                    foreach (var row in overlay.Rows) param.Rows.Add(new PARAM.Row(row));
                });
            }
        }

        static void ApplyWeaponVariant(string paramsDir, string defsDir, Pack pack, bool hasModBase)
        {
            var weapon = pack.Config.Weapon;
            if (weapon?.Variant is not { } variant) return;

            var templateDir = Path.Combine(Path.GetDirectoryName(pack.Path), "assets", "params");
            PARAM Template(string name) => ParamSet.Load(templateDir, defsDir, name);
            void Add(string table, params PARAM.Row[] rows) =>
                ParamSet.Edit(paramsDir, defsDir, table, param => AddNewWeaponRows(param, rows, pack));
            int Value(PARAM.Row row, string field) => Convert.ToInt32(ParamSet.Get(row, field));
            void SetId(PARAM.Row row, string field, int id) =>
                ParamSet.Set(row, field, ParamSet.ConvertValue(ParamSet.Get(row, field), id.ToString()));

            var sourceWeapon = ParamSet.FindRow(Template("EquipParamWeapon"), variant.From);
            int sourceVariation = Value(sourceWeapon, "behaviorVariationId");
            int sourceFamily = sourceVariation / 10 * 10;
            int variationOffset = variant.BehaviorVariation - sourceVariation;
            if (variationOffset == 0 || variationOffset % 10 != 0 || weapon.RightHand % 1000000 != 750000)
                throw new HeroBuildException($"{pack.Name}: use a separate behavior family and a starting weapon ID ending in 750000");

            var row = new PARAM.Row(sourceWeapon) { ID = weapon.RightHand, Name = pack.Name + " starting weapon" };
            SetId(row, "behaviorVariationId", variant.BehaviorVariation);
            SetId(row, "swordArtsTableId", variant.SwordArtsTable);
            SetId(row, "swordArtsParamId", weapon.Art);
            SetId(row, "absorpParamId", variant.AbsorptionId);
            if (hasModBase && variant.CombinedMotion is { } motion)
            {
                if (motion.From != Value(sourceWeapon, "spAtkcategory"))
                    throw new HeroBuildException($"{pack.Name}: combined motion must clone the source weapon's special category");
                SetId(row, "spAtkcategory", motion.Id);
            }
            foreach (var cell in row.Cells.Where(c => c.Def.InternalName.StartsWith("originEquipWep", StringComparison.Ordinal)))
                cell.Value = weapon.RightHand;
            Add("EquipParamWeapon", row);

            int sourceArt = Value(sourceWeapon, "swordArtsParamId");
            Add("SwordArtsParam", new PARAM.Row(ParamSet.FindRow(Template("SwordArtsParam"), sourceArt)) { ID = weapon.Art });
            Add("WepAbsorpPosParam", new PARAM.Row(ParamSet.FindRow(Template("WepAbsorpPosParam"),
                Value(sourceWeapon, "absorpParamId"))) { ID = variant.AbsorptionId });
            var artsTable = Template("SwordArtsTableParam").Rows
                .Where(r => r.ID == Value(sourceWeapon, "swordArtsTableId"))
                .Select(source =>
                {
                    var entry = new PARAM.Row(source) { ID = variant.SwordArtsTable };
                    if (Value(entry, "swordArtsId") == sourceArt) SetId(entry, "swordArtsId", weapon.Art);
                    return entry;
                }).ToArray();
            if (!artsTable.Any(entry => Value(entry, "swordArtsId") == weapon.Art))
                throw new HeroBuildException($"{pack.Name}: source weapon art is missing from its compatibility table");
            Add("SwordArtsTableParam", artsTable);

            var attacks = Template("AtkParam_Pc").Rows;
            var bullets = Template("Bullet").Rows;
            var attackIds = attacks.Select(r => r.ID).ToHashSet();
            var bulletIds = bullets.Select(r => r.ID).ToHashSet();
            Add("AtkParam_Pc", attacks.Select(a => new PARAM.Row(a) { ID = checked(a.ID + variant.AttackIdOffset) }).ToArray());
            Add("Bullet", bullets.Select(source =>
            {
                var bullet = new PARAM.Row(source) { ID = checked(source.ID + variant.BulletIdOffset) };
                if (attackIds.Contains(Value(bullet, "atkId_Bullet")))
                    SetId(bullet, "atkId_Bullet", checked(Value(bullet, "atkId_Bullet") + variant.AttackIdOffset));
                foreach (string field in new[] { "HitBulletID", "intervalCreateBulletId" })
                    if (bulletIds.Contains(Value(bullet, field)))
                        SetId(bullet, field, checked(Value(bullet, field) + variant.BulletIdOffset));
                return bullet;
            }).ToArray());
            var sourceBehaviors = Template("BehaviorParam_PC").Rows
                .Where(r => Value(r, "variationId") == sourceFamily || Value(r, "variationId") == sourceVariation)
                .ToArray();
            var sourceBehaviorIds = sourceBehaviors.Select(r => r.ID).ToHashSet();
            int overrideOffset = sourceVariation - sourceFamily;
            // The donor resolves missing judges through its original base family.
            // Give the relocated weapon an exact row for inherited hits too.
            var inherited = sourceBehaviors.Where(r => Value(r, "variationId") == sourceFamily &&
                !sourceBehaviorIds.Contains(checked(r.ID + overrideOffset * 1000)));
            var behaviorCopies = sourceBehaviors.Select(r => (Row: r, Offset: variationOffset))
                .Concat(inherited.Select(r => (Row: r, Offset: variationOffset + overrideOffset)));
            Add("BehaviorParam_PC", behaviorCopies.Select(copy =>
                {
                    var behavior = new PARAM.Row(copy.Row) { ID = checked(copy.Row.ID + copy.Offset * 1000) };
                    SetId(behavior, "variationId", Value(behavior, "variationId") + copy.Offset);
                    int id = Value(behavior, "refId");
                    int type = Value(behavior, "refType");
                    if (type == 0 && attackIds.Contains(id))
                        SetId(behavior, "refId", checked(id + variant.AttackIdOffset));
                    else if (type == 1 && bulletIds.Contains(id))
                        SetId(behavior, "refId", checked(id + variant.BulletIdOffset));
                    return behavior;
                }).ToArray());
        }

        static void AddNewWeaponRows(PARAM param, PARAM.Row[] rows, Pack pack)
        {
            if (rows.Length == 0)
                throw new HeroBuildException($"{pack.Name}: no weapon template rows in {param.ParamType}");
            var occupied = param.Rows.Select(r => r.ID).ToHashSet();
            var collisions = rows.Select(r => r.ID).Distinct().Where(occupied.Contains).ToArray();
            if (collisions.Length > 0)
                throw new HeroBuildException($"{pack.Name}: weapon variant IDs in {param.ParamType} are occupied",
                    collisions.Select(id => id.ToString()).ToArray());
            param.Rows.AddRange(rows);
        }

        static void ApplyParamRows(string paramsDir, string defsDir, Pack pack)
        {
            foreach (var entry in pack.Config.Params ?? new List<HeroParamRow>())
            {
                ParamSet.Edit(paramsDir, defsDir, entry.Param, param =>
                {
                    var row = new PARAM.Row(ParamSet.FindRow(param, entry.From)) { ID = entry.Id };
                    foreach (var (field, value) in entry.Set)
                    {
                        if (field.StartsWith("_")) continue;
                        var raw = value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() : value.GetRawText();
                        ParamSet.Set(row, field, ParamSet.ConvertValue(ParamSet.Get(row, field), raw));
                    }
                    if (entry.MatchBy == null)
                    {
                        if (entry.NewOnly && ParamSet.TryFindRow(param, row.ID, out _))
                            throw new HeroBuildException($"{pack.Name}: {entry.Param} row {row.ID} is already occupied");
                        ParamSet.AddOrReplace(param, row);
                    }
                    else
                    {
                        if (!entry.Set.ContainsKey(entry.MatchBy))
                            throw new HeroBuildException($"{entry.Param} {entry.Id}: matchBy field must be set explicitly");
                        var key = ParamSet.Get(row, entry.MatchBy);
                        param.Rows.RemoveAll(r => r.ID == row.ID && Equals(ParamSet.Get(r, entry.MatchBy), key));
                        param.Rows.Add(row);
                    }
                });
            }
        }

        static void AddBattleRecordRows(string paramsDir, string defsDir)
        {
            ParamSet.Edit(paramsDir, defsDir, "MenuPropertySpecParam", param =>
            {
                AddRow(param, 22309, 22320);
                AddRow(param, 22319, 22321);
            });
            ParamSet.Edit(paramsDir, defsDir, "MenuPropertyLayoutParam", param =>
            {
                // Page 2 ends at the first empty layout. Keep it after both new entries.
                var end = ParamSet.FindRow(param, 70052);
                if ((string)ParamSet.Get(end, "LayoutPath") != "")
                    throw new HeroBuildException("Battle Record page has an unexpected layout terminator");
                AddRow(param, 70052, 70054);
                param.Rows.Remove(end);
                var name = AddRow(param, 70029, 70052);
                ParamSet.Set(name, "LayoutPath", "H/I10/Name");
                ParamSet.Set(name, "PropertyID", 22320);
                var count = AddRow(param, 70030, 70053);
                ParamSet.Set(count, "LayoutPath", "H/I10/Value");
                ParamSet.Set(count, "PropertyID", 22321);
            });

            static PARAM.Row AddRow(PARAM param, int from, int id)
            {
                if (ParamSet.TryFindRow(param, id, out _))
                    throw new HeroBuildException($"Battle Record row {param.ParamType}:{id} is already occupied");
                var row = new PARAM.Row(ParamSet.FindRow(param, from)) { ID = id };
                ParamSet.AddOrReplace(param, row);
                return row;
            }
        }

        static void ApplyRelicRolls(string paramsDir, string defsDir, Pack pack)
        {
            var rolls = pack.Config.RelicRolls;
            if (rolls == null || rolls.Count == 0) return;
            int hero = pack.Ids.Slot;
            if (hero < 11 || hero > 16)
                throw new HeroBuildException($"{pack.Name}: relic effects require a hero slot in 11..16");

            // Only multi-row positive-effect pools referenced by relics. Leave fixed tables,
            // curse slots and zero-weight entries alone, and copy DLC weight overrides as-is.
            var relics = ParamSet.Load(paramsDir, defsDir, "EquipParamAntique");
            var tables = relics.Rows.SelectMany(r => new[]
            {
                (int)ParamSet.Get(r, "attachEffectTableId_1"),
                (int)ParamSet.Get(r, "attachEffectTableId_2"),
                (int)ParamSet.Get(r, "attachEffectTableId_3"),
            }).ToHashSet();
            ParamSet.Edit(paramsDir, defsDir, "AttachEffectTableParam", param =>
            {
                var pools = param.Rows.GroupBy(r => r.ID)
                    .Where(g => tables.Contains(g.Key) && g.Count() > 1)
                    .SelectMany(g => g)
                    .ToLookup(r => (int)ParamSet.Get(r, "attachEffectId"));
                foreach (var (id, from) in rolls)
                {
                    var sources = pools[from].Where(r =>
                        (ushort)ParamSet.Get(r, "chanceWeight") > 0 ||
                        (short)ParamSet.Get(r, "chanceWeight_dlc") > 0).ToArray();
                    if (sources.Length == 0 || pools.Contains(id))
                        throw new HeroBuildException($"{pack.Name}: cannot add relic effect {id} using roll template {from}");
                    foreach (var source in sources)
                    {
                        var row = new PARAM.Row(source);
                        ParamSet.Set(row, "attachEffectId", id);
                        param.Rows.Add(row); // Duplicate row IDs are the format for roll pools.
                    }
                }
            });

            int subCategory = 10000 + 10 * (hero - 1);
            ParamSet.Edit(paramsDir, defsDir, "AttachEffectFilterSubCategoryParam", param =>
            {
                if (ParamSet.TryFindRow(param, subCategory, out _))
                    throw new HeroBuildException($"{pack.Name}: relic filter subcategory {subCategory} is occupied");
                var row = new PARAM.Row(ParamSet.FindRow(param, 10000)) { ID = subCategory };
                ParamSet.Set(row, "textId", pack.NameId);
                ParamSet.Set(row, "conditionalValue", hero);
                param.Rows.Add(row);
            });

            var effects = ParamSet.Load(paramsDir, defsDir, "AttachEffectParam");
            ParamSet.Edit(paramsDir, defsDir, "AttachEffectFilterParam", param =>
            {
                int value = subCategory * 1000;
                foreach (int id in rolls.Keys.OrderBy(id => id))
                {
                    if (ParamSet.TryFindRow(param, id, out _))
                        throw new HeroBuildException($"{pack.Name}: relic filter row {id} is occupied");
                    var effect = ParamSet.FindRow(effects, id);
                    var row = new PARAM.Row(ParamSet.FindRow(param, 7031300)) { ID = id };
                    ParamSet.Set(row, "filterTextId", ParamSet.Get(effect, "attachTextId"));
                    ParamSet.Set(row, "attachEffectFilterCategory", subCategory);
                    ParamSet.Set(row, "filterValue", value);
                    ParamSet.Set(effect, "attachFilterParamId", id);
                    ParamSet.Set(effect, "unknown_9c3", 1 << (hero - 11));
                    param.Rows.Add(row);
                    value += 10;
                }
            });
            ParamSet.Save(effects, Path.Combine(paramsDir, "AttachEffectParam.param"));
        }

        const string AnimDir = @"W:\CL\data\Target\INTERROOT_win64\chr\c0000\";

        /// <summary>
        /// Adds packs' assets/anim/ files to the player's anim binders: aNN.tae into
        /// chr/c0000.anibnd, aNNN_XXXXXX.hkx into chr/c0000_a{NNN/10}x.anibnd (NNN &lt; 100).
        /// ER and NR share the compendium of these binders, so ER hkx load as is.
        /// </summary>
        static void AddAnimations(List<Pack> packs, string gameDir, string dictionaryPath, string outDir)
        {
            var files = packs
                .Select(p => Path.Combine(Path.GetDirectoryName(p.Path), "assets", "anim"))
                .Where(Directory.Exists)
                .SelectMany(Directory.GetFiles)
                .ToList();
            if (files.Count == 0) return;
            if (gameDir == null) throw new HeroBuildException("assets/anim needs the game folder (--game)");

            var targets = new Dictionary<string, List<(int Id, string Name, string Path)>>();
            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                var stem = Path.GetFileNameWithoutExtension(file);
                string binder; int id; string inner;
                if (name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
                {
                    int tae = int.Parse(stem.Substring(1));
                    binder = "chr/c0000.anibnd.dcx"; id = 5000000 + tae; inner = AnimDir + @"tae\" + name;
                }
                else if (name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))
                {
                    int group = int.Parse(stem.Substring(1, 3)), anim = int.Parse(stem.Substring(5));
                    if (group >= 100) throw new HeroBuildException($"assets/anim/{name}: only a000..a099 are supported");
                    var bucket = $"a{group / 10}x";
                    binder = $"chr/c0000_{bucket}.anibnd.dcx"; id = 1000000000 + group * 1000000 + anim;
                    inner = AnimDir + $@"hkx\{bucket}_compendium\" + name;
                }
                else continue;
                if (!targets.TryGetValue(binder, out var list)) targets[binder] = list = new();
                list.Add((id, inner, file));
            }

            foreach (var (binder, list) in targets)
            {
                var bytes = ExtractGameFile(gameDir, dictionaryPath, binder);
                var bnd = OodleSupport.RunWithOodle(() => BND4.Read(bytes));
                foreach (var (id, inner, path) in list)
                {
                    bnd.Files.RemoveAll(f => f.ID == id);
                    bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, id, inner, File.ReadAllBytes(path)));
                }
                bnd.Files.Sort((a, b) => a.ID.CompareTo(b.ID));
                var outPath = Path.Combine(outDir, binder);
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                OodleSupport.RunWithOodle(() => bnd.Write(outPath));
            }
        }

        /// <summary>
        /// hero.json animImport {"a251.tae": {"from": "a22.tae", "ids": [31230], "judgeMap": {"160": 960}}}:
        /// copies TAE animations of another motion category into the target TAE (replacing the
        /// same IDs, or the idMap target ID). The copy plays the source hkx
        /// (ImportHKXSourceAnimID = category*1000000+id), gets the extra "events", and its
        /// attack/bullet events get the judge IDs of judgeMap, so they resolve to the
        /// target weapon's own BehaviorParam_PC rows. A key may carry a "#name" suffix
        /// ("a876.tae#raptor") to import into one TAE from several sources.
        /// </summary>
        static void ImportTaeAnimations(List<Pack> packs, string animBase, string gameDir, string dictionaryPath, string outDir, bool hasModBase)
        {
            var edits = packs.SelectMany(pack => (pack.Config.AnimImport ?? new())
                .Select(entry => (entry.Key, entry.Value, Motion: hasModBase ? pack.Config.Weapon?.Variant?.CombinedMotion : null))).ToList();
            if (edits.Count == 0) return;
            const string binder = "chr/c0000.anibnd.dcx";
            var outPath = Path.Combine(outDir, binder);
            var basePath = animBase == null ? null : Path.Combine(animBase, binder);
            var bytes = File.Exists(outPath) ? File.ReadAllBytes(outPath)
                : basePath != null && File.Exists(basePath) ? File.ReadAllBytes(basePath)
                : ExtractGameFile(gameDir ?? throw new HeroBuildException("animImport needs --game or --anim-base"), dictionaryPath, binder);
            var bnd = OodleSupport.RunWithOodle(() => BND4.Read(bytes));
            BinderFile Find(string name) => bnd.Files.FirstOrDefault(f => Path.GetFileName(f.Name).Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new HeroBuildException($"animImport: {name} not in {binder}");
            foreach (var (taeName, import, motion) in edits)
            {
                var targetName = taeName.Split('#')[0];
                if (motion != null && targetName == $"a{motion.From}.tae")
                    targetName = $"a{motion.Id}.tae";
                var file = Find(targetName);
                var tae = TAE.Read(file.Bytes);
                var source = TAE.Read(Find(import.From).Bytes);
                int category = int.Parse(Path.GetFileNameWithoutExtension(import.From).Substring(1));
                foreach (int id in import.Ids)
                {
                    var anim = source.Animations.FirstOrDefault(a => a.ID == id)
                        ?? throw new HeroBuildException($"animImport: {import.From} has no animation {id}");
                    if (anim.MiniHeader is TAE.Animation.AnimMiniHeader.Standard std && !std.ImportsHKX)
                    {
                        std.ImportsHKX = true;
                        std.ImportHKXSourceAnimID = category * 1000000 + id;
                    }
                    foreach (var e in anim.Events.Where(e => e.Type == 1 || e.Type == 2))
                    {
                        // InvokeAttackBehavior / InvokeBulletBehavior: BehaviorJudgeID at offset 8.
                        var p = e.GetParameterBytes(false);
                        if (import.JudgeMap.TryGetValue(BitConverter.ToInt32(p, 8), out int judge))
                        {
                            BitConverter.GetBytes(judge).CopyTo(p, 8);
                            e.SetParameterBytes(false, p, false);
                        }
                    }
                    foreach (var ev in import.Events)
                    {
                        // Own group per event, as vanilla does (group type = event type).
                        var group = new TAE.EventGroup(ev.Type);
                        anim.EventGroups.Add(group);
                        var words = ev.Params.SelectMany(BitConverter.GetBytes).ToArray();
                        anim.Events.Add(new TAE.Event(ev.Start, ev.End, ev.Type, 0, words, false) { Group = group });
                    }
                    if (import.IdMap.TryGetValue(id, out int target)) anim.ID = target;
                    tae.Animations.RemoveAll(a => a.ID == anim.ID);
                    tae.Animations.Add(anim);
                }
                tae.Animations.Sort((x, y) => x.ID.CompareTo(y.ID));
                file.Bytes = tae.Write();
            }
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            OodleSupport.RunWithOodle(() => bnd.Write(outPath));
        }

        static byte[] ExtractGameFile(string gameDir, string dictionaryPath, string relative)
        {
            foreach (var archive in new[] { "data0", "data1", "data2", "data3", "dlc01" })
            {
                var bhd = Path.Combine(gameDir, archive + ".bhd");
                if (!File.Exists(bhd)) continue;
                try { return Archive.ExtractFile(bhd, Path.Combine(gameDir, archive + ".bdt"), RepoLayout.FindDictionary(dictionaryPath), "/" + relative); }
                catch (FileNotFoundException) { }
            }
            throw new HeroBuildException($"'{relative}' not found in the game archives");
        }

        static bool HasPassive(Pack pack) =>
            !pack.ReplaceHeroId.HasValue && !string.IsNullOrWhiteSpace(pack.Config.Skills?.Passive);

        /// <summary>
        /// Gives the hero a passive marker SpEffect (PassiveSpEffect) that HKS addons
        /// check with env(1116, id). Vanilla passives are resident SpEffects of the
        /// hero's armor (Guardian 5001100 -> 701550, Ironeye 5002100 -> 702000), so the
        /// marker goes on an own copy of the hero's helm. It is shown in the status
        /// screen ("Special effect") with the pack's passive title/summary.
        /// </summary>
        static void ApplyPassiveMarker(string paramsDir, string defsDir, Pack pack)
        {
            var ids = pack.Ids;
            ParamSet.Edit(paramsDir, defsDir, "SpEffectParam", param =>
            {
                // 702000 (Ironeye item discovery): permanent, listed in the status screen.
                var row = new PARAM.Row(ParamSet.FindRow(param, 702000)) { ID = ids.PassiveSpEffect };
                ParamSet.Set(row, "stateInfo", (ushort)0);
                ParamSet.Set(row, "itemDropRate", 0f);
                ParamSet.Set(row, "spEffectTextId_1", ids.TextBase + PassiveTextOffset);
                ParamSet.AddOrReplace(param, row);
            });

            int helm = 0;
            ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
            {
                helm = (int)ParamSet.Get(ParamSet.FindRow(param, ids.CharaInitPlayer), "equip_Helm");
                foreach (var id in new[] { ids.CharaInitPlayer, ids.CharaInitMenu })
                    ParamSet.Set(ParamSet.FindRow(param, id), "equip_Helm", ids.PassiveHelm);
            });

            ParamSet.Edit(paramsDir, defsDir, "EquipParamProtector", param =>
            {
                var row = new PARAM.Row(ParamSet.FindRow(param, helm)) { ID = ids.PassiveHelm };
                var slot = new[] { "residentSpEffectId", "residentSpEffectId2", "residentSpEffectId3" }
                    .FirstOrDefault(f => Convert.ToInt32(ParamSet.Get(row, f)) <= 0)
                    ?? throw new HeroBuildException($"{pack.Name}: helm {helm} has no free resident SpEffect slot");
                ParamSet.Set(row, slot, ids.PassiveSpEffect);
                ParamSet.AddOrReplace(param, row);
            });
        }

        const int PassiveTextOffset = 5; // TextFields: passiveTitle

        /// <summary>HeroParam icon fields -> MENU_MenuIcon id, for assets present in a custom pack.</summary>
        static List<(string Field, int Id)> CustomIconFields(Pack pack)
        {
            var result = new List<(string, int)>();
            var assets = pack.Config.Assets;
            if (assets == null || pack.ReplaceHeroId.HasValue) return result;

            bool Has(string rel) =>
                !string.IsNullOrWhiteSpace(rel) && File.Exists(Path.Combine(pack.Config.PackDirectory, rel));

            if (Has(assets.Portrait))
            {
                result.Add(("properPortraitId", pack.Ids.IconId(HeroIds.IconPortrait)));
                result.Add(("simplePortraitId", pack.Ids.IconId(HeroIds.IconPortraitSmall)));
                result.Add(("smallHudIconId", pack.Ids.IconId(HeroIds.IconHud)));
            }
            if (Has(assets.IconSkill)) result.Add(("characterSkillIconId", pack.Ids.IconId(HeroIds.IconSkill)));
            if (Has(assets.IconUltimate)) result.Add(("ultimateArtIconId", pack.Ids.IconId(HeroIds.IconUltimate)));
            if (Has(assets.IconPassive)) result.Add(("passiveAbilityIconId", pack.Ids.IconId(HeroIds.IconPassive)));
            return result;
        }

        static void BuildMessages(
            List<Pack> packs, IReadOnlyList<string> languages, BuildOptions options,
            string gameDir, string tempRoot, BuildReport report)
        {
            foreach (var language in languages)
            {
                string source;
                try
                {
                    source = FindBaseMsg(options.ModBase, language, "menu_dlc01")
                        ?? ExtractMenuBinder(language, options.DictionaryPath, gameDir, tempRoot);
                }
                catch (Exception ex)
                {
                    report.Warnings.Add($"msg/{language}: {ex.Message}");
                    continue;
                }
                if (source == null)
                {
                    report.Warnings.Add($"msg/{language}/menu_dlc01.msgbnd.dcx not found; skipped.");
                    continue;
                }

                var bnd = MsgBinder.Read(source);
                UpdateFmg(bnd, MenuTextFmg, packs, language, report);
                UpdateFmg(bnd, MenuTextDlcFmg, packs, language, report);
                UpdatePassiveFmg(bnd, "SpEffectName.fmg", packs, language, l => l?.PassiveTitle);
                UpdatePassiveFmg(bnd, "SpEffectInfo.fmg", packs, language, l => l?.PassiveSummary);

                ApplyTexts(bnd, "menu_dlc01", packs, language);

                var outPath = Path.Combine(options.OutDir, "msg", language, "menu_dlc01.msgbnd.dcx");
                MsgBinder.WritePreservingCompression(bnd, source, outPath);
                report.MessageBinders.Add(outPath);

                // Other binders (item_dlc01: weapon/skill names) only when a pack has texts for them.
                var binders = packs.SelectMany(p => p.Config.Texts ?? new List<HeroText>())
                    .Select(t => t.Binder).Where(b => b != "menu_dlc01").Distinct();
                var invaders = packs.Where(p => p.Config.Invasion != null).ToArray();
                if (invaders.Length > 0)
                    binders = binders.Append("item_dlc01").Distinct();
                foreach (var binder in binders)
                {
                    var src = FindBaseMsg(options.ModBase, language, binder)
                        ?? ExtractMsgBinder($"msg/{language}/{binder}.msgbnd.dcx", options.DictionaryPath, gameDir, tempRoot);
                    if (src == null) { report.Warnings.Add($"msg/{language}/{binder}.msgbnd.dcx not found; skipped."); continue; }
                    var other = MsgBinder.Read(src);
                    ApplyTexts(other, binder, packs, language);
                    if (binder == "item_dlc01" && invaders.Length > 0)
                    {
                        foreach (var table in new[] { "NpcName.fmg", "NpcName_dlc01.fmg" })
                        {
                            if (!MsgBinder.TryFindFile(other, table, out var file))
                                throw new HeroBuildException($"{table} not found for {language}");
                            var names = FmgFile.Read(file.Bytes.ToArray());
                            foreach (var pack in invaders)
                            {
                                var translations = pack.Config.Invasion.Name;
                                var text = translations.FirstOrDefault(t => LanguageCodes.ToGameFolder(t.Key) == language).Value
                                    ?? translations["en"];
                                FmgFile.AddOrThrow(names, Invasions.NameId(pack.Ids), text);
                            }
                            file.Bytes = FmgFile.WriteBytes(names);
                        }
                    }
                    var path = Path.Combine(options.OutDir, "msg", language, binder + ".msgbnd.dcx");
                    MsgBinder.WritePreservingCompression(other, src, path);
                    report.MessageBinders.Add(path);
                }
            }
        }

        static string FindBaseMsg(string modBase, string language, string binder)
        {
            if (modBase == null) return null;
            var path = Path.Combine(modBase, "msg", language, binder + ".msgbnd.dcx");
            return File.Exists(path) ? path : null;
        }

        static void ApplyTexts(BND4 bnd, string binder, List<Pack> packs, string language)
        {
            foreach (var group in packs.SelectMany(p => p.Config.Texts ?? new List<HeroText>())
                         .Where(t => t.Binder == binder).GroupBy(t => t.Fmg))
            {
                if (!MsgBinder.TryFindFile(bnd, group.Key + ".fmg", out var file))
                    throw new HeroBuildException($"texts: {group.Key}.fmg not found in {binder}");
                var fmg = FMG.Read(file.Bytes);
                foreach (var t in group)
                {
                    var text = t.Resolve(language);
                    if (text != null) FmgFile.Set(fmg, t.Id, text);
                }
                file.Bytes = fmg.Write();
            }
        }

        static void UpdateFmg(BND4 bnd, string fmgName, List<Pack> packs, string language, BuildReport report)
        {
            if (!MsgBinder.TryFindFile(bnd, fmgName, out var file)) return;
            var fmg = FMG.Read(file.Bytes);

            foreach (var pack in packs)
            {
                if (pack.UseTextBase)
                {
                    foreach (var field in TextFields)
                    {
                        var id = pack.Ids.TextBase + field.Offset;
                        var text = ResolveText(pack.Config, language, field);
                        WarnIfOccupied(fmg, id, text, language, fmgName, pack, report);
                        FmgFile.Set(fmg, id, text);
                    }
                }
                else
                {
                    var text = ResolveText(pack.Config, language, TextFields[0]);
                    WarnIfOccupied(fmg, pack.NameId, text, language, fmgName, pack, report);
                    FmgFile.Set(fmg, pack.NameId, text);
                }

            }

            file.Bytes = fmg.Write();
        }

        /// <summary>Status-screen texts of the passive marker SpEffect (spEffectTextId_1).</summary>
        static void UpdatePassiveFmg(
            BND4 bnd, string fmgName, List<Pack> packs, string language, Func<HeroLocale, string> get)
        {
            if (!MsgBinder.TryFindFile(bnd, fmgName, out var file)) return;
            var fmg = FMG.Read(file.Bytes);
            foreach (var pack in packs.Where(HasPassive))
            {
                var text = get(pack.Config.Locale(language));
                if (string.IsNullOrWhiteSpace(text)) text = get(pack.Config.Locale("en")) ?? string.Empty;
                FmgFile.Set(fmg, pack.Ids.TextBase + PassiveTextOffset, text);
            }
            file.Bytes = fmg.Write();
        }

        static void WarnIfOccupied(
            FMG fmg, int id, string text, string language, string fmgName, Pack pack, BuildReport report)
        {
            var existing = FmgFile.Get(fmg, id);
            if (existing != null && existing != text)
                report.Warnings.Add(
                    $"{pack.Name}: FMG {language}/{fmgName} id {id} already exists; overwriting \"{existing}\"");
        }

        static string ResolveText(HeroConfig config, string language, TextField field)
        {
            var value = field.Get(config.Locale(language));
            if (!string.IsNullOrWhiteSpace(value)) return value;

            value = field.Get(config.Locale("en"));
            if (!string.IsNullOrWhiteSpace(value)) return value;

            return string.Empty;
        }

        static string ExtractMenuBinder(string language, string dictionaryPath, string gameDir, string tempRoot) =>
            ExtractMsgBinder(string.Format(MenuBinderPath, language), dictionaryPath, gameDir, tempRoot);

        static string ExtractMsgBinder(string relative, string dictionaryPath, string gameDir, string tempRoot)
        {
            if (gameDir != null)
            {
                var bhd = Path.Combine(gameDir, "data0.bhd");
                var bdt = Path.Combine(gameDir, "data0.bdt");
                if (File.Exists(bhd) && File.Exists(bdt))
                {
                    var dict = RepoLayout.FindDictionary(dictionaryPath);
                    var bytes = Archive.ExtractFile(bhd, bdt, dict, "/" + relative);
                    var path = Path.Combine(tempRoot, relative.Replace('/', '_'));
                    File.WriteAllBytes(path, bytes);
                    return path;
                }
            }

            var cached = Path.Combine(RepoLayout.FindRoot(), "research", "msg_arch", relative);
            return File.Exists(cached) ? cached : null;
        }

        static void ApplyStats(string paramsDir, string defsDir, HeroIds ids, HeroStats stats)
        {
            ParamSet.Edit(paramsDir, defsDir, "HeroStatusParam", param =>
            {
                for (int i = 0; i < 4; i++)
                {
                    var row = ParamSet.FindRow(param, ids.HeroStatusBase + i);
                    var level = stats.Levels[i];
                    ParamSet.Set(row, "totalLevel", (ushort)level.Level);
                    ParamSet.Set(row, "statVigor", (sbyte)level.Vigor);
                    ParamSet.Set(row, "statMind", (sbyte)level.Mind);
                    ParamSet.Set(row, "statEndurance", (sbyte)level.Endurance);
                    ParamSet.Set(row, "statStrength", (sbyte)level.Strength);
                    ParamSet.Set(row, "statDexterity", (sbyte)level.Dexterity);
                    ParamSet.Set(row, "statIntelligence", (sbyte)level.Intelligence);
                    ParamSet.Set(row, "statFaith", (sbyte)level.Faith);
                    ParamSet.Set(row, "statArcane", (sbyte)level.Arcane);
                }
            });

            // CharaInitParam: the player row is the level-1 fallback, the menu row is the
            // max-level (level 15) preset used by the training/preview screens.
            ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
            {
                SetCharaInitStats(ParamSet.FindRow(param, ids.CharaInitPlayer), stats.Levels[0]);
                SetCharaInitStats(ParamSet.FindRow(param, ids.CharaInitMenu), stats.Levels[3]);
            });

            if (stats.Grades != null)
            {
                ParamSet.Edit(paramsDir, defsDir, "HeroMenuParam", param =>
                {
                    var row = ParamSet.FindRow(param, ids.HeroMenuParam);
                    foreach (var (field, value) in stats.Grades.ParamFields())
                        ParamSet.Set(row, field, (sbyte)value);
                });
            }
        }

        static void SetCharaInitStats(PARAM.Row row, HeroStatLevel level)
        {
            ParamSet.Set(row, "baseVit", (byte)level.Vigor);
            ParamSet.Set(row, "baseWil", (byte)level.Mind);
            ParamSet.Set(row, "baseEnd", (byte)level.Endurance);
            ParamSet.Set(row, "baseStr", (byte)level.Strength);
            ParamSet.Set(row, "baseDex", (byte)level.Dexterity);
            ParamSet.Set(row, "baseMag", (byte)level.Intelligence);
            ParamSet.Set(row, "baseFai", (byte)level.Faith);
            ParamSet.Set(row, "baseLuc", (byte)level.Arcane);
        }

        static void CheckStatBudgets(
            string paramsDir, string defsDir, List<Pack> packs, BuildReport report, bool strict)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "HeroStatusParam");
            var levelCount = 4;

            var sums = new (int Min, int Max)[levelCount];
            var stats = new (int Min, int Max)[levelCount, 8];
            for (int i = 0; i < levelCount; i++)
            {
                int minSum = int.MaxValue, maxSum = int.MinValue;
                for (int s = 0; s < 8; s++) { stats[i, s] = (int.MaxValue, int.MinValue); }

                for (int hero = 1; hero <= 10; hero++)
                {
                    if (!ParamSet.TryFindRow(param, hero * 10000 + i, out var row)) continue;
                    int sum = 0;
                    for (int s = 0; s < 8; s++)
                    {
                        int value = Convert.ToInt32(ParamSet.Get(row, HeroStatFields[s]));
                        sum += value;
                        var (lo, hi) = stats[i, s];
                        stats[i, s] = (Math.Min(lo, value), Math.Max(hi, value));
                    }
                    minSum = Math.Min(minSum, sum);
                    maxSum = Math.Max(maxSum, sum);
                }
                sums[i] = (minSum, maxSum);
            }

            var errors = new List<string>();
            foreach (var pack in packs)
            {
                var levels = pack.Config.Stats?.Levels;
                if (levels == null || levels.Count != 4) continue;

                for (int i = 0; i < 4; i++)
                {
                    var level = levels[i];
                    int sum = level.Values().Sum(v => v.Value);
                    var (minSum, maxSum) = sums[i];
                    if (sum > maxSum)
                    {
                        var message = $"{pack.Name}: stats level {level.Level} total {sum} exceeds vanilla max {maxSum}";
                        if (strict) errors.Add(message);
                        else report.Warnings.Add(message + " (budget warning)");
                    }
                    else if (sum < minSum)
                    {
                        report.Warnings.Add(
                            $"{pack.Name}: stats level {level.Level} total {sum} is below vanilla min {minSum}");
                    }

                    for (int s = 0; s < 8; s++)
                    {
                        int value = level.Values().ElementAt(s).Value;
                        var (lo, hi) = stats[i, s];
                        if (value < lo || value > hi)
                        {
                            var message =
                                $"{pack.Name}: stats level {level.Level} {StatNames[s]} {value} outside vanilla {lo}..{hi}";
                            if (strict) errors.Add(message);
                            else report.Warnings.Add(message);
                        }
                    }
                }
            }

            if (errors.Count > 0) throw new HeroBuildException("stat budget exceeded", errors);
        }

        static readonly string[] HeroStatFields =
        {
            "statVigor", "statMind", "statEndurance", "statStrength",
            "statDexterity", "statIntelligence", "statFaith", "statArcane",
        };

        static readonly string[] StatNames =
        {
            "vigor", "mind", "endurance", "strength",
            "dexterity", "intelligence", "faith", "arcane",
        };

        static void CheckVanillaRegulation(string path, FrameworkVersions versions, BuildReport report)
        {
            var expected = versions.VanillaRegulation;
            if (expected == null || string.IsNullOrWhiteSpace(expected.Sha256)) return;

            var info = new FileInfo(path);
            if (expected.Size > 0 && info.Length != expected.Size)
            {
                report.Warnings.Add(
                    $"vanilla regulation size {info.Length} does not match expected {expected.Size}; " +
                    "the game may have been updated.");
                return;
            }

            using var sha = System.Security.Cryptography.SHA256.Create();
            using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(sha.ComputeHash(stream));
            if (!string.Equals(actual, expected.Sha256, StringComparison.OrdinalIgnoreCase))
                report.Warnings.Add(
                    $"vanilla regulation SHA-256 {actual} does not match expected {expected.Sha256}; " +
                    "the game may have been updated or the file is not vanilla.");
        }

        /// <summary>
        /// hero_relics.txt for the plugin: "customHeroId=donorHeroId" per custom hero, and
        /// "chalice id=customHeroId" for each AntiqueStandParam row a pack adds (the hero's own
        /// chalices: shown only to that hero, hidden from the donor).
        /// </summary>
        static void WriteRelicAliases(List<Pack> packs, string outDir)
        {
            var sb = new StringBuilder("# custom heroId = vanilla heroId whose relic data it uses (relicsFrom)\n");
            foreach (var pack in packs.Where(p => !p.ReplaceHeroId.HasValue).OrderBy(p => p.Ids.Slot))
            {
                var donor = HeroCatalog.ResolveVanillaId(pack.Config.RelicsFrom ?? pack.Config.CloneFrom);
                sb.Append(pack.Ids.Slot).Append('=').Append(donor).Append('\n');
                if (pack.Config.BattleRecord)
                    sb.Append("battle-record=11\n");
                foreach (var row in pack.Config.Params ?? new List<HeroParamRow>())
                {
                    if (string.Equals(row.Param, "AntiqueStandParam", StringComparison.OrdinalIgnoreCase))
                        sb.Append("chalice ").Append(row.Id).Append('=').Append(pack.Ids.Slot).Append('\n');
                }
                foreach (var id in pack.Config.RelicHiddenChalices ?? new List<int>())
                {
                    // Hide the universal original only from the custom hero; the donor
                    // keeps its own vanilla list unchanged.
                    sb.Append("hide ").Append(id).Append('=').Append(pack.Ids.Slot).Append('\n');
                }
            }
            File.WriteAllText(Path.Combine(outDir, "hero_relics.txt"), sb.ToString());
        }

        static void GenerateRuntimeFiles(
            BuildReport report, IReadOnlyList<string> languages, FrameworkVersions versions)
        {
            var profilePath = Path.Combine(report.OutDir, "profile.me3");
            File.WriteAllText(profilePath,
                "profileVersion = \"v1\"\n" +
                "start_online = false\n" +
                "savefile = \"NR0000_hero_test.sl2\"\n\n" +
                "[[supports]]\n" +
                "game = \"nightreign\"\n\n" +
                "[[packages]]\n" +
                "id = \"nightreign-new-heroes\"\n" +
                "path = \".\"\n");

            var sb = new StringBuilder();
            sb.AppendLine("# Nightreign New Characters");
            sb.AppendLine();
            sb.AppendLine("Generated by NrHeroBuilder.");
            sb.AppendLine();
            sb.AppendLine("## Heroes");
            sb.AppendLine();
            foreach (var info in report.Heroes.OrderBy(h => h.Slot))
            {
                var name = info.Names.TryGetValue("engus", out var en) ? en : info.Pack;
                if (info.ReplacesHero.HasValue)
                    sb.AppendLine($"- Replaces vanilla slot {info.Slot}: **{name}** (`{info.Pack}`)");
                else
                    sb.AppendLine($"- Slot {info.Slot}: **{name}** (`{info.Pack}`)");
            }
            sb.AppendLine();
            sb.AppendLine("## Run (offline only)");
            sb.AppendLine();
            sb.AppendLine("Add the shared hero_select.dll to the profile, or run scripts/build-hero-plugin.ps1");
            sb.AppendLine("with this package as -Out to build and register the runtime locally.");
            sb.AppendLine();
            sb.AppendLine("```powershell");
            sb.AppendLine("me3.exe launch -p <path-to-this-folder>/profile.me3");
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("## Requirements");
            sb.AppendLine();
            sb.AppendLine($"- Nightreign {string.Join(", ", versions.SupportedGameVersions)}");
            sb.AppendLine($"- Calibration {versions.CalibrationVersion}");
            sb.AppendLine($"- Languages included: {string.Join(", ", languages)}");
            sb.AppendLine();
            sb.AppendLine("Use a separate save. Build custom heroes together into one shared package.");
            File.WriteAllText(Path.Combine(report.OutDir, "README.md"), sb.ToString());
        }

        sealed class TextField
        {
            public string ParamField { get; }
            public int Offset { get; }
            public string Key { get; }
            public Func<HeroLocale, string> Get { get; }

            public TextField(string paramField, int offset, string key, Func<HeroLocale, string> get)
            {
                ParamField = paramField;
                Offset = offset;
                Key = key;
                Get = get;
            }
        }
    }
}
