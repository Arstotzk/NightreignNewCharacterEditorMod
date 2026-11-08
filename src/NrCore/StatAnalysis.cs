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
    public sealed class StatAnalysisOptions
    {
        public string GameDir { get; set; }
        public string VanillaRegulation { get; set; }
        public string ParamdefsDir { get; set; }
        public string ConfigPath { get; set; }
        public string JsonPath { get; set; }
    }

    public sealed class StatRange
    {
        public int Min { get; set; }
        public int Max { get; set; }
        public double Avg { get; set; }
    }

    public sealed class StatLevelAnalysis
    {
        public int Level { get; set; }
        public int TotalMin { get; set; }
        public int TotalMax { get; set; }
        public double TotalAvg { get; set; }
        public Dictionary<string, StatRange> Stats { get; set; } = new Dictionary<string, StatRange>();
    }

    public sealed class VanillaStatHero
    {
        public int HeroId { get; set; }
        public string Name { get; set; }
        public List<HeroStatLevel> Levels { get; set; } = new List<HeroStatLevel>();
        public Dictionary<string, string> Grades { get; set; } = new Dictionary<string, string>();
    }

    public sealed class HeroStatDeviation
    {
        public int Value { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public bool WithinVanilla => Value >= Min && Value <= Max;
    }

    public sealed class HeroStatCheck
    {
        public string Pack { get; set; }
        public int Level { get; set; }
        public int Total { get; set; }
        public int TotalMin { get; set; }
        public int TotalMax { get; set; }
        public bool TotalWithinBudget => Total >= TotalMin && Total <= TotalMax;
        public Dictionary<string, HeroStatDeviation> Stats { get; set; } = new Dictionary<string, HeroStatDeviation>();
    }

    public sealed class StatAnalysisReport
    {
        public string VanillaRegulation { get; set; }
        public string ConfigPath { get; set; }
        public List<VanillaStatHero> Heroes { get; set; } = new List<VanillaStatHero>();
        public List<StatLevelAnalysis> Levels { get; set; } = new List<StatLevelAnalysis>();
        public List<HeroStatCheck> Checks { get; set; } = new List<HeroStatCheck>();
        public List<string> Warnings { get; } = new List<string>();

        public static readonly string[] StatNames =
        {
            "vigor", "mind", "endurance", "strength",
            "dexterity", "intelligence", "faith", "arcane",
        };

        public static readonly string[] StatFields =
        {
            "statVigor", "statMind", "statEndurance", "statStrength",
            "statDexterity", "statIntelligence", "statFaith", "statArcane",
        };

        public static string FieldFor(string name)
        {
            var index = Array.IndexOf(StatNames, name);
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(name));
            return StatFields[index];
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Vanilla HeroStatusParam (levels 1/2/12/15)");
            sb.AppendLine("hero        lv  Vig Mind End Str Dex Int Fai Arc   total");
            foreach (var hero in Heroes)
            {
                for (int i = 0; i < hero.Levels.Count; i++)
                {
                    var level = hero.Levels[i];
                    var name = i == 0 ? Capitalize(hero.Name) : "";
                    sb.AppendLine(
                        $"{name,-11} {level.Level,2}  " +
                        string.Join(" ", level.Values().Select(v => v.Value.ToString().PadLeft(3))) +
                        $"   {level.Values().Sum(v => v.Value),5}");
                }
            }

            sb.AppendLine();
            sb.AppendLine("Per-level budget (vanilla heroes 1..10)");
            foreach (var level in Levels)
            {
                sb.AppendLine(
                    $"level {level.Level,2}: total {level.TotalMin}..{level.TotalMax} avg {level.TotalAvg:0.0}");
                sb.AppendLine(
                    "  " + string.Join("  ", level.Stats.Select(p =>
                        $"{p.Key} {p.Value.Min}..{p.Value.Max}")));
            }

            if (Checks.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"Stat check: {ConfigPath}");
                foreach (var check in Checks)
                {
                    var status = check.TotalWithinBudget ? "OK" : "OUT OF BUDGET";
                    sb.AppendLine(
                        $"level {check.Level,2}: total {check.Total} (vanilla {check.TotalMin}..{check.TotalMax}) {status}");
                    foreach (var pair in check.Stats.Where(p => !p.Value.WithinVanilla))
                    {
                        sb.AppendLine(
                            $"  {pair.Key}: {pair.Value.Value} outside vanilla {pair.Value.Min}..{pair.Value.Max}");
                    }
                }
            }

            foreach (var warning in Warnings) sb.AppendLine("WARN " + warning);
            return sb.ToString();
        }

        static string Capitalize(string value) =>
            string.IsNullOrEmpty(value) ? value : char.ToUpperInvariant(value[0]) + value.Substring(1);
    }

    public static class StatAnalysis
    {
        public static StatAnalysisReport Analyze(StatAnalysisOptions options)
        {
            options ??= new StatAnalysisOptions();
            var report = new StatAnalysisReport();
            var gameDir = GameLocator.Find(options.GameDir);
            var vanilla = ResolveVanilla(options, gameDir);
            report.VanillaRegulation = vanilla;

            var defsDir = RepoLayout.FindParamdefs(options.ParamdefsDir);
            var temp = Path.Combine(Path.GetTempPath(), "NrStatAnalysis", Guid.NewGuid().ToString("N"));
            try
            {
                var paramsDir = Path.Combine(temp, "params");
                Regulation.Extract(vanilla, paramsDir);

                var status = ParamSet.Load(paramsDir, defsDir, "HeroStatusParam");
                var menu = ParamSet.Load(paramsDir, defsDir, "HeroMenuParam");

                var levelCount = 4;
                var sums = new (int Min, int Max, double Avg)[levelCount];
                var ranges = new (int Min, int Max, double Avg)[levelCount, StatAnalysisReport.StatNames.Length];

                for (int i = 0; i < levelCount; i++)
                {
                    int minSum = int.MaxValue, maxSum = int.MinValue;
                    long sumTotal = 0;
                    int count = 0;
                    for (int s = 0; s < StatAnalysisReport.StatNames.Length; s++)
                        ranges[i, s] = (int.MaxValue, int.MinValue, 0);

                    for (int heroId = 1; heroId <= 10; heroId++)
                    {
                        if (!ParamSet.TryFindRow(status, heroId * 10000 + i, out var row)) continue;
                        int sum = 0;
                        for (int s = 0; s < StatAnalysisReport.StatNames.Length; s++)
                        {
                            int value = Convert.ToInt32(ParamSet.Get(row, StatAnalysisReport.StatFields[s]));
                            sum += value;
                            var (lo, hi, avg) = ranges[i, s];
                            ranges[i, s] = (Math.Min(lo, value), Math.Max(hi, value), avg + value);
                        }
                        minSum = Math.Min(minSum, sum);
                        maxSum = Math.Max(maxSum, sum);
                        sumTotal += sum;
                        count++;
                    }

                    sums[i] = (minSum, maxSum, count == 0 ? 0 : (double)sumTotal / count);
                    for (int s = 0; s < StatAnalysisReport.StatNames.Length; s++)
                    {
                        var (lo, hi, total) = ranges[i, s];
                        ranges[i, s] = (lo, hi, count == 0 ? 0 : total / count);
                    }
                }

                for (int i = 0; i < levelCount; i++)
                {
                    var level = new StatLevelAnalysis
                    {
                        Level = i switch { 0 => 1, 1 => 2, 2 => 12, _ => 15 },
                        TotalMin = sums[i].Min,
                        TotalMax = sums[i].Max,
                        TotalAvg = sums[i].Avg,
                    };
                    for (int s = 0; s < StatAnalysisReport.StatNames.Length; s++)
                    {
                        var (lo, hi, avg) = ranges[i, s];
                        level.Stats[StatAnalysisReport.StatNames[s]] = new StatRange { Min = lo, Max = hi, Avg = avg };
                    }
                    report.Levels.Add(level);
                }

                for (int heroId = 1; heroId <= 10; heroId++)
                {
                    var hero = new VanillaStatHero
                    {
                        HeroId = heroId,
                        Name = HeroCatalog.VanillaById.TryGetValue(heroId, out var name) ? name : heroId.ToString(),
                    };
                    for (int i = 0; i < levelCount; i++)
                    {
                        if (!ParamSet.TryFindRow(status, heroId * 10000 + i, out var row)) continue;
                        hero.Levels.Add(ReadLevel(row, i));
                    }

                    var menuId = 1000 * ((heroId + 7) / 8) + (heroId - 1);
                    if (ParamSet.TryFindRow(menu, menuId, out var menuRow))
                        hero.Grades = ReadGrades(menuRow);
                    report.Heroes.Add(hero);
                }

                if (!string.IsNullOrWhiteSpace(options.ConfigPath))
                {
                    var config = HeroConfig.Load(options.ConfigPath);
                    report.ConfigPath = config.ConfigPath;
                    BuildChecks(report, config);
                }
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { /* best effort */ }
            }

            if (!string.IsNullOrWhiteSpace(options.JsonPath))
            {
                var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                });
                var parent = Path.GetDirectoryName(Path.GetFullPath(options.JsonPath));
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.WriteAllText(options.JsonPath, json);
            }

            return report;
        }

        static string ResolveVanilla(StatAnalysisOptions options, string gameDir)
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

        static HeroStatLevel ReadLevel(PARAM.Row row, int index)
        {
            return new HeroStatLevel
            {
                Level = Convert.ToInt32(ParamSet.Get(row, "totalLevel")),
                Vigor = Convert.ToInt32(ParamSet.Get(row, "statVigor")),
                Mind = Convert.ToInt32(ParamSet.Get(row, "statMind")),
                Endurance = Convert.ToInt32(ParamSet.Get(row, "statEndurance")),
                Strength = Convert.ToInt32(ParamSet.Get(row, "statStrength")),
                Dexterity = Convert.ToInt32(ParamSet.Get(row, "statDexterity")),
                Intelligence = Convert.ToInt32(ParamSet.Get(row, "statIntelligence")),
                Faith = Convert.ToInt32(ParamSet.Get(row, "statFaith")),
                Arcane = Convert.ToInt32(ParamSet.Get(row, "statArcane")),
            };
        }

        static Dictionary<string, string> ReadGrades(PARAM.Row row)
        {
            var grades = new Dictionary<string, string>();
            foreach (var (name, field) in GradeFields)
                grades[name] = HeroGrades.ToLetter(Convert.ToInt32(ParamSet.Get(row, field)));
            return grades;
        }

        static readonly (string Name, string Field)[] GradeFields =
        {
            ("hp", "hpGrade"),
            ("fp", "fpGrade"),
            ("stamina", "staminaGrade"),
            ("strength", "strengthGrade"),
            ("dexterity", "dexterityGrade"),
            ("intelligence", "intelligenceGrade"),
            ("faith", "faithGrade"),
            ("arcane", "arcaneGrade"),
        };

        static void BuildChecks(StatAnalysisReport report, HeroConfig config)
        {
            var levels = config.Stats?.Levels;
            if (levels == null || levels.Count != 4)
            {
                report.Warnings.Add("config has no complete stats.levels (4 entries)");
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                var level = levels[i];
                var summary = report.Levels[i];
                var check = new HeroStatCheck
                {
                    Pack = config.InternalName ?? Path.GetFileName(config.ConfigPath),
                    Level = level.Level,
                    Total = level.Values().Sum(v => v.Value),
                    TotalMin = summary.TotalMin,
                    TotalMax = summary.TotalMax,
                };

                for (int s = 0; s < StatAnalysisReport.StatNames.Length; s++)
                {
                    var name = StatAnalysisReport.StatNames[s];
                    var range = summary.Stats[name];
                    check.Stats[name] = new HeroStatDeviation
                    {
                        Value = level.Values().ElementAt(s).Value,
                        Min = range.Min,
                        Max = range.Max,
                    };
                }
                report.Checks.Add(check);
            }

            if (config.Stats.Grades != null)
            {
                foreach (var (name, value) in config.Stats.Grades.Values())
                {
                    if (!HeroGrades.TryParse(value, out _))
                        report.Warnings.Add($"stats.grades.{name} is invalid: '{value}'");
                }
            }
            else
            {
                report.Warnings.Add("stats.grades is not set; the hero-select grades will be cloned");
            }
        }
    }
}
