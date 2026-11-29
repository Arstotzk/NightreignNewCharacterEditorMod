using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NrCore;

static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) { Usage(); return 1; }
            return args[0] switch
            {
                "build" => Build(args),
                "verify" => Verify(args),
                "stats" => Stats(args),
                "version" => Version(),
                "list-packs" => ListPacks(args),
                _ => UsageAndFail(),
            };
        }
        catch (HeroBuildException ex)
        {
            Console.Error.WriteLine("BUILD FAILED: " + ex.Message);
            foreach (var error in ex.Errors) Console.Error.WriteLine("  - " + error);
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR: " + ex);
            return 2;
        }
    }

    static int Build(string[] args)
    {
        var config = GetArg(args, "--config");
        if (!string.IsNullOrWhiteSpace(config) && Directory.Exists(config))
            config = Path.Combine(config, "hero.json");

        var options = new BuildOptions
        {
            ConfigPath = config,
            HeroesDir = GetArg(args, "--heroes"),
            RegistryPath = GetArg(args, "--registry"),
            GameDir = GetArg(args, "--game"),
            VanillaRegulation = GetArg(args, "--vanilla-regulation"),
            OutDir = GetArg(args, "--out") ?? "dist",
            ParamdefsDir = GetArg(args, "--defs"),
            DictionaryPath = GetArg(args, "--dictionary"),
            AnimBase = GetArg(args, "--anim-base"),
            MotionGraphDonor = GetArg(args, "--motion-graph-donor"),
            ModBase = GetArg(args, "--mod-base"),
            Slot = GetNullableIntArg(args, "--slot", null),
            NameId = GetNullableIntArg(args, "--name-id", null),
            IncludeMessages = !HasFlag(args, "--no-msg"),
            CleanOut = !HasFlag(args, "--keep-out"),
            ApplyStats = !HasFlag(args, "--no-stats"),
            StrictStats = HasFlag(args, "--strict-stats"),
            GenerateRuntimeFiles = !HasFlag(args, "--no-runtime"),
            Languages = GetListArg(args, "--langs"),
            ReportPath = GetArg(args, "--report"),
        };

        var report = HeroBuildPipeline.Build(options);

        Console.WriteLine($"built {report.Heroes.Count} hero(es) -> {report.OutDir}");
        Console.WriteLine($"  regulation: {report.Regulation}");
        foreach (var hero in report.Heroes.OrderBy(h => h.Slot))
        {
            var label = hero.ReplacesHero.HasValue ? $"replaces vanilla {hero.Slot}" : $"slot {hero.Slot}";
            Console.WriteLine($"  {label}: {hero.Pack} ({hero.Guid}) textMode={hero.TextMode}");
            foreach (var pair in hero.Ids)
                Console.WriteLine($"    {pair.Key} = {pair.Value}");
            foreach (var warning in hero.Warnings) Console.WriteLine($"    warning: {warning}");
        }
        if (report.MessageBinders.Count > 0)
            Console.WriteLine($"  message binders: {report.MessageBinders.Count} ({string.Join(", ", report.Languages)})");
        foreach (var warning in report.Warnings) Console.WriteLine("  warning: " + warning);

        return report.Success ? 0 : 2;
    }

    static int Verify(string[] args)
    {
        var config = GetArg(args, "--config");
        var package = GetArg(args, "--package") ?? GetArg(args, "--out");
        if (string.IsNullOrWhiteSpace(package))
        {
            Console.Error.WriteLine("verify requires --package <dir> (and optionally --config <hero.json>)");
            return 1;
        }
        if (!string.IsNullOrWhiteSpace(config) && Directory.Exists(config))
            config = Path.Combine(config, "hero.json");

        var report = PackageVerifier.Verify(new VerifyOptions
        {
            ConfigPath = config,
            HeroesDir = GetArg(args, "--heroes"),
            RegistryPath = GetArg(args, "--registry"),
            PackageDir = package,
            Slot = GetNullableIntArg(args, "--slot", null),
            NameId = GetNullableIntArg(args, "--name-id", null),
            Languages = GetListArg(args, "--langs"),
            ApplyStats = !HasFlag(args, "--no-stats"),
        });

        foreach (var check in report.Checks) Console.WriteLine(check);
        foreach (var warning in report.Warnings) Console.WriteLine("WARN " + warning);
        foreach (var error in report.Errors) Console.WriteLine(error);
        Console.WriteLine(report.Success ? "VERIFY OK" : $"VERIFY FAILED ({report.Errors.Count} errors)");
        return report.Success ? 0 : 2;
    }

    static int Stats(string[] args)
    {
        var config = GetArg(args, "--config");
        if (!string.IsNullOrWhiteSpace(config) && Directory.Exists(config))
            config = Path.Combine(config, "hero.json");

        var report = StatAnalysis.Analyze(new StatAnalysisOptions
        {
            GameDir = GetArg(args, "--game"),
            VanillaRegulation = GetArg(args, "--vanilla-regulation"),
            ParamdefsDir = GetArg(args, "--defs"),
            ConfigPath = config,
            JsonPath = GetArg(args, "--json"),
        });

        Console.Write(report.ToText());
        if (!string.IsNullOrWhiteSpace(report.ConfigPath) &&
            report.Checks.Any(c => !c.TotalWithinBudget))
        {
            Console.Error.WriteLine("stat budget exceeded");
            return 2;
        }
        return 0;
    }

    static int Version()
    {
        var versions = FrameworkVersions.Load();
        Console.WriteLine($"supported game versions: {string.Join(", ", versions.SupportedGameVersions)}");
        Console.WriteLine($"calibration: {versions.CalibrationVersion}");
        Console.WriteLine($"paramdef game: {versions.ParamdefGame}");

        var gameDir = GameLocator.Find();
        if (gameDir == null)
        {
            Console.WriteLine("game: not found (pass --game or set NIGHTREIGN_GAME_DIR)");
            return 0;
        }
        var check = GameVersion.Check(gameDir, versions);
        Console.WriteLine($"game: {gameDir}");
        Console.WriteLine($"detected: {check.Detected} ({(check.IsSupported ? "supported" : "NOT supported")})");
        if (!string.IsNullOrWhiteSpace(check.Warning)) Console.WriteLine("warning: " + check.Warning);
        return 0;
    }

    static int ListPacks(string[] args)
    {
        var root = GetArg(args, "--heroes") ?? Path.Combine(RepoLayout.FindRoot(), "heroes");
        foreach (var path in HeroPacks.Find(root))
        {
            var config = HeroConfig.Load(path);
            Console.WriteLine($"{path}  guid={config.Guid}  cloneFrom={config.CloneFrom}");
        }
        return 0;
    }

    static int UsageAndFail()
    {
        Usage();
        return 1;
    }

    static void Usage()
    {
        Console.WriteLine("NrHeroBuilder — Nightreign New Character Framework");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  NrHeroBuilder build [--config <hero.json|dir>] [options]");
        Console.WriteLine("  NrHeroBuilder verify --package <dir> [--config <hero.json|dir>] [options]");
        Console.WriteLine("  NrHeroBuilder stats [--config <hero.json|dir>] [--json <file>] [options]");
        Console.WriteLine("  NrHeroBuilder version");
        Console.WriteLine("  NrHeroBuilder list-packs [--heroes <dir>]");
        Console.WriteLine();
        Console.WriteLine("Build options:");
        Console.WriteLine("  --config <path>             build one pack (default: scan --heroes)");
        Console.WriteLine("  --heroes <dir>              hero packs directory (default: repo/heroes)");
        Console.WriteLine("  --registry <file>           slot registry (default: repo/build/registry.json)");
        Console.WriteLine("  --game <dir>                Nightreign Game directory (or NIGHTREIGN_GAME_DIR)");
        Console.WriteLine("  --vanilla-regulation <bin>  use a specific vanilla regulation.bin");
        Console.WriteLine("  --out <dir>                 output package directory (default: dist)");
        Console.WriteLine("  --slot <n>                  legacy single-pack slot override (bypasses registry)");
        Console.WriteLine("  --name-id <n>               legacy single-pack name id (writes name only)");
        Console.WriteLine("  --langs <a,b>               languages to build (default: all 15)");
        Console.WriteLine("  --defs <dir>                paramdefs directory");
        Console.WriteLine("  --dictionary <file>         NR file dictionary");
        Console.WriteLine("  --anim-base <dir>           mod folder whose chr/c0000.anibnd.dcx is the base for animImport");
        Console.WriteLine("  --motion-graph-donor <file>  behavior binder supplying weapon clip selectors missing from the mod base");
        Console.WriteLine("  --mod-base <dir>            use a compatible mod's regulation, messages and material binder");
        Console.WriteLine("  --report <file>             build report path (default: repo/build/report.json)");
        Console.WriteLine("  --no-msg                    do not build message binders");
        Console.WriteLine("  --no-runtime                do not write profile.me3/README.md");
        Console.WriteLine("  --keep-out                  do not delete the output directory first");
        Console.WriteLine("  --no-stats                  do not apply stats.levels (debug/baseline)");
        Console.WriteLine("  --strict-stats              fail the build when stats leave the vanilla budget");
        Console.WriteLine();
        Console.WriteLine("Verify options:");
        Console.WriteLine("  --no-stats                  skip stats/grades checks (matches a --no-stats build)");
        Console.WriteLine();
        Console.WriteLine("Stats options:");
        Console.WriteLine("  --config <path>             hero config to compare against vanilla ranges");
        Console.WriteLine("  --json <file>               write the analysis as JSON");
    }

    static string GetArg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static int GetIntArg(string[] args, string name, int fallback)
    {
        var raw = GetArg(args, name);
        return raw == null ? fallback : int.Parse(raw);
    }

    static int? GetNullableIntArg(string[] args, string name, int? fallback)
    {
        int i = Array.IndexOf(args, name);
        if (i < 0) return fallback;
        if (i + 1 >= args.Length) return null;
        return int.Parse(args[i + 1]);
    }

    static bool HasFlag(string[] args, string name) => Array.IndexOf(args, name) >= 0;

    static IReadOnlyList<string> GetListArg(string[] args, string name)
    {
        var raw = GetArg(args, name);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
