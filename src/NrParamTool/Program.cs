using System;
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
                "dump" => Dump(args),
                "roundtrip" => Roundtrip(args),
                "set-field" => SetField(args),
                "clone-hero" => CloneHero(args),
                _ => UsageAndFail(),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR: " + ex);
            return 2;
        }
    }

    static void Usage()
    {
        Console.WriteLine("NrParamTool commands:");
        Console.WriteLine("  dump <paramPath> <paramdefPath> [--json <out.json>]");
        Console.WriteLine("  roundtrip <paramPath> <paramdefPath> <outPath>");
        Console.WriteLine("  set-field <paramPath> <paramdefPath> <rowId> <field> <value>");
        Console.WriteLine("  clone-hero <paramsDir> <defsDir> --new-hero-id 11 --clone-from 1 [--name-id 288100]");
    }

    static int UsageAndFail() { Usage(); return 1; }

    static int Dump(string[] args)
    {
        if (args.Length < 3) { Usage(); return 1; }
        var param = ParamSet.Load(args[1], args[2]);
        var json = ParamSet.DumpJson(param);
        int idx = Array.IndexOf(args, "--json");
        if (idx >= 0 && idx + 1 < args.Length) File.WriteAllText(args[idx + 1], json);
        else Console.WriteLine(json);
        Console.Error.WriteLine($"rows={param.Rows.Count} paramType={param.ParamType} def={param.AppliedParamdef?.ParamType}");
        return 0;
    }

    static int Roundtrip(string[] args)
    {
        if (args.Length < 4) { Usage(); return 1; }
        var param = ParamSet.Load(args[1], args[2]);
        ParamSet.Save(param, args[3]);
        Console.WriteLine("written " + args[3]);
        return 0;
    }

    static int SetField(string[] args)
    {
        if (args.Length < 6) { Usage(); return 1; }
        string paramPath = args[1], defPath = args[2];
        int rowId = int.Parse(args[3]);
        string field = args[4];
        string raw = args[5];
        var param = ParamSet.Load(paramPath, defPath);
        var row = ParamSet.FindRow(param, rowId);
        var cell = row[field] ?? throw new Exception($"field '{field}' not found");
        cell.Value = ParamSet.ConvertValue(cell.Value, raw);
        ParamSet.Save(param, paramPath);
        Console.WriteLine($"set {field}={cell.Value} in row {rowId} ({paramPath})");
        return 0;
    }

    static int CloneHero(string[] args)
    {
        if (args.Length < 3) { Usage(); return 1; }
        string paramsDir = args[1];
        string defsDir = args[2];
        int newHero = GetIntArg(args, "--new-hero-id", HeroIds.FirstCustomSlot);
        int fromHero = HeroCatalog.ResolveVanillaId(GetArg(args, "--clone-from") ?? "1");
        int? nameId = GetNullableIntArg(args, "--name-id");

        var ids = new HeroIds(newHero);
        Console.WriteLine($"clone hero {fromHero} -> {newHero}");
        Console.WriteLine($"  HeroParam ID {fromHero} -> {ids.HeroParam}");
        Console.WriteLine($"  HeroMenuParam ID {ids.HeroMenuParam}");
        Console.WriteLine($"  CharaInitParam IDs {ids.CharaInitPlayer} / {ids.CharaInitMenu}");
        Console.WriteLine($"  HeroStatusParam IDs {ids.HeroStatusBase}..{ids.HeroStatusBase + 3}");
        Console.WriteLine($"  HeroOperationExplanationParam IDs {ids.HeroOperationBase}..{ids.HeroOperationBase + 2}");
        if (nameId.HasValue) Console.WriteLine($"  characterNameId -> {nameId.Value}");

        HeroCloner.Clone(paramsDir, defsDir, new CloneHeroOptions
        {
            NewSlot = newHero,
            FromHero = fromHero,
            NameId = nameId,
        });

        Console.WriteLine("done.");
        return 0;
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

    static int? GetNullableIntArg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        if (i < 0) return null;
        if (i + 1 >= args.Length) return null;
        return int.Parse(args[i + 1]);
    }
}
