using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SoulsFormats;

namespace NrCore
{
    public sealed class BuildOptions
    {
        public string ConfigPath { get; set; }
        public string GameDir { get; set; }
        public string VanillaRegulation { get; set; }
        public string OutDir { get; set; } = "dist";
        public string ParamdefsDir { get; set; }
        public string DictionaryPath { get; set; }
        public int Slot { get; set; } = HeroIds.FirstCustomSlot;
        public int? NameId { get; set; } = 288100;
        public bool IncludeMessages { get; set; } = true;
        public bool CleanOut { get; set; } = true;
        public bool ApplyStats { get; set; }
        public IReadOnlyList<string> Languages { get; set; }
        public string ReportPath { get; set; }
    }

    public sealed class BuildReport
    {
        public string Config { get; set; }
        public string OutDir { get; set; }
        public string GameDir { get; set; }
        public string VanillaRegulation { get; set; }
        public string GameVersion { get; set; }
        public bool GameVersionSupported { get; set; }
        public int Slot { get; set; }
        public int NameId { get; set; }
        public Dictionary<string, int> Ids { get; set; } = new Dictionary<string, int>();
        public string Regulation { get; set; }
        public string ReportPath { get; set; }
        public List<string> MessageBinders { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();

        public bool Success => Errors.Count == 0;

        public void Save(string path)
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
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
    /// Stage 0 pipeline: one hero config -> regulation.bin + name FMG binders.
    /// Registry/multi-hero support is added in Stage 1.
    /// </summary>
    public static class HeroBuildPipeline
    {
        public const string MenuBinderPath = "msg/{0}/menu_dlc01.msgbnd.dcx";
        public const string MenuTextFmg = "CL_MenuText.fmg";
        public const string MenuTextDlcFmg = "CL_MenuText_dlc01.fmg";

        public static BuildReport Build(BuildOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(options.ConfigPath))
                throw new ArgumentException("config path is required");

            OodleSupport.Ensure();

            var config = HeroConfig.Load(options.ConfigPath);
            var (configErrors, configWarnings) = config.Validate();
            if (configErrors.Count > 0)
                throw new HeroBuildException("invalid hero config", configErrors);

            options.OutDir = Path.GetFullPath(options.OutDir);
            var report = new BuildReport
            {
                Config = config.ConfigPath,
                OutDir = options.OutDir,
                Slot = options.Slot,
            };
            report.Warnings.AddRange(configWarnings);
            AddIgnoredFieldWarnings(config, report);

            var ids = new HeroIds(options.Slot);
            int nameId = options.NameId ?? ids.TextBase;
            report.NameId = nameId;
            report.Ids = new Dictionary<string, int>
            {
                ["heroParam"] = ids.HeroParam,
                ["heroMenuParam"] = ids.HeroMenuParam,
                ["charaInitPlayer"] = ids.CharaInitPlayer,
                ["charaInitMenu"] = ids.CharaInitMenu,
                ["heroStatusBase"] = ids.HeroStatusBase,
                ["heroOperationBase"] = ids.HeroOperationBase,
                ["textBase"] = ids.TextBase,
            };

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

            var defsDir = RepoLayout.FindParamdefs(options.ParamdefsDir);
            var fromHero = HeroCatalog.ResolveVanillaId(config.CloneFrom);

            var tempRoot = Path.Combine(Path.GetTempPath(), "NrHeroBuilder", config.Guid);
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            Directory.CreateDirectory(tempRoot);

            try
            {
                var paramsDir = Path.Combine(tempRoot, "params");
                Regulation.Extract(vanilla, paramsDir);

                HeroCloner.Clone(paramsDir, defsDir, new CloneHeroOptions
                {
                    NewSlot = options.Slot,
                    FromHero = fromHero,
                    NameId = nameId,
                });

                if (options.ApplyStats && config.Stats?.Levels?.Count == 4)
                    ApplyStats(paramsDir, defsDir, ids, config.Stats);
                else if (config.Stats?.Levels?.Count > 0)
                    report.Warnings.Add("stats.levels is present but not applied in Stage 0; stats are applied in Stage 2.");

                if (options.CleanOut && Directory.Exists(options.OutDir))
                    Directory.Delete(options.OutDir, true);
                Directory.CreateDirectory(options.OutDir);

                var regulationOut = Path.Combine(options.OutDir, "regulation.bin");
                Regulation.Apply(vanilla, paramsDir, regulationOut, DCX.Type.DCX_ZSTD);
                report.Regulation = regulationOut;

                if (options.IncludeMessages)
                    BuildMessages(config, options, nameId, gameDir, tempRoot, report);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { /* best effort */ }
            }

            report.ReportPath = options.ReportPath ??
                Path.GetFullPath(options.OutDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".build-report.json";
            report.Save(report.ReportPath);
            return report;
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

        static void BuildMessages(
            HeroConfig config, BuildOptions options, int nameId,
            string gameDir, string tempRoot, BuildReport report)
        {
            var languages = options.Languages?.Count > 0
                ? options.Languages.ToList()
                : config.Languages.ToList();

            foreach (var language in languages)
            {
                var gameLanguage = LanguageCodes.ToGameFolder(language);
                var locale = config.Locale(language);
                if (locale == null || string.IsNullOrWhiteSpace(locale.Name))
                {
                    report.Warnings.Add($"locales.{language}.name is empty; message binder skipped.");
                    continue;
                }

                string source = null;
                try
                {
                    source = ExtractMenuBinder(gameLanguage, options.DictionaryPath, gameDir, tempRoot);
                }
                catch (Exception ex)
                {
                    report.Warnings.Add($"msg/{gameLanguage}: {ex.Message}");
                    continue;
                }
                if (source == null)
                {
                    report.Warnings.Add($"msg/{gameLanguage}/menu_dlc01.msgbnd.dcx not found; skipped.");
                    continue;
                }

                var outPath = Path.Combine(options.OutDir, "msg", gameLanguage, "menu_dlc01.msgbnd.dcx");
                var texts = new Dictionary<string, (int Id, string Text)>
                {
                    [MenuTextFmg] = (nameId, locale.Name),
                    [MenuTextDlcFmg] = (nameId, locale.Name),
                };
                MsgBinder.UpdateTexts(source, outPath, texts);
                report.MessageBinders.Add(outPath);
            }
        }

        static string ExtractMenuBinder(string language, string dictionaryPath, string gameDir, string tempRoot)
        {
            var relative = string.Format(MenuBinderPath, language);
            if (gameDir != null)
            {
                var bhd = Path.Combine(gameDir, "data0.bhd");
                var bdt = Path.Combine(gameDir, "data0.bdt");
                if (File.Exists(bhd) && File.Exists(bdt))
                {
                    var dict = RepoLayout.FindDictionary(dictionaryPath);
                    var bytes = Archive.ExtractFile(bhd, bdt, dict, "/" + relative);
                    var path = Path.Combine(tempRoot, $"menu_{language}.msgbnd.dcx");
                    File.WriteAllBytes(path, bytes);
                    return path;
                }
            }

            // Offline fallback: already-extracted binder (research/msg_arch is gitignored).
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
                    ParamSet.Set(row, "statVigor", (byte)level.Vigor);
                    ParamSet.Set(row, "statMind", (byte)level.Mind);
                    ParamSet.Set(row, "statEndurance", (byte)level.Endurance);
                    ParamSet.Set(row, "statStrength", (byte)level.Strength);
                    ParamSet.Set(row, "statDexterity", (byte)level.Dexterity);
                    ParamSet.Set(row, "statIntelligence", (byte)level.Intelligence);
                    ParamSet.Set(row, "statFaith", (byte)level.Faith);
                    ParamSet.Set(row, "statArcane", (byte)level.Arcane);
                }
            });
        }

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

        static void AddIgnoredFieldWarnings(HeroConfig config, BuildReport report)
        {
            if (config.Skills != null)
                report.Warnings.Add("skills.* is not applied in Stage 0 (planned for Stage 4).");
            if (config.Weapon != null && config.Weapon.RightHand >= 0)
                report.Warnings.Add("weapon.* is not applied in Stage 0 (planned for Stage 6).");
            if (config.Appearance?.Armor != null)
                report.Warnings.Add("appearance.armor is not applied in Stage 0 (planned for Stage 5).");
            if (config.Assets != null)
            {
                foreach (var (name, path) in config.Assets.Values())
                {
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    var full = Path.Combine(config.PackDirectory, path);
                    if (!File.Exists(full))
                        report.Warnings.Add($"asset '{name}' not found: {path}");
                }
            }
        }

    }
}
