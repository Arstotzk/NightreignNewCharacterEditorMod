using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using SoulsFormats;

static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) { Usage(); return 1; }
            switch (args[0])
            {
                case "dump": return Dump(args);
                case "roundtrip": return Roundtrip(args);
                case "set-field": return SetField(args);
                case "clone-hero": return CloneHero(args);
                default: Usage(); return 1;
            }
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

    static PARAM Load(string paramPath, string defPath)
    {
        var param = PARAM.Read(paramPath);
        if (defPath != null && File.Exists(defPath))
        {
            var def = PARAMDEF.XmlDeserialize(defPath, false);
            param.ApplyParamdef(def);
        }
        return param;
    }

    static void Save(PARAM param, string path)
    {
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        param.Write(path);
    }

    static int Dump(string[] args)
    {
        if (args.Length < 3) { Usage(); return 1; }
        var param = Load(args[1], args[2]);
        var rows = new List<Dictionary<string, object>>();
        foreach (var row in param.Rows)
        {
            var d = new Dictionary<string, object> { ["ID"] = row.ID, ["Name"] = row.Name };
            if (row.Cells != null)
                foreach (var cell in row.Cells)
                {
                    if (cell?.Def == null) continue;
                    d[cell.Def.InternalName] = Simplify(cell.Value);
                }
            rows.Add(d);
        }
        var json = JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true });
        int idx = Array.IndexOf(args, "--json");
        if (idx >= 0 && idx + 1 < args.Length) File.WriteAllText(args[idx + 1], json);
        else Console.WriteLine(json);
        Console.Error.WriteLine($"rows={rows.Count} paramType={param.ParamType} def={param.AppliedParamdef?.ParamType}");
        return 0;
    }

    static int Roundtrip(string[] args)
    {
        if (args.Length < 4) { Usage(); return 1; }
        var p = Load(args[1], args[2]);
        Save(p, args[3]);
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
        var p = Load(paramPath, defPath);
        var row = FindRow(p, rowId);
        var cell = row[field] ?? throw new Exception($"field '{field}' not found");
        cell.Value = ConvertValue(cell.Value, raw);
        Save(p, paramPath);
        Console.WriteLine($"set {field}={cell.Value} in row {rowId} ({paramPath})");
        return 0;
    }

    static object ConvertValue(object current, string raw) => current switch
    {
        byte _ => byte.Parse(raw),
        sbyte _ => sbyte.Parse(raw),
        short _ => short.Parse(raw),
        ushort _ => ushort.Parse(raw),
        int _ => int.Parse(raw),
        uint _ => uint.Parse(raw),
        long _ => long.Parse(raw),
        ulong _ => ulong.Parse(raw),
        float _ => float.Parse(raw, CultureInfo.InvariantCulture),
        double _ => double.Parse(raw, CultureInfo.InvariantCulture),
        bool _ => bool.Parse(raw),
        _ => raw,
    };

    static int CloneHero(string[] args)
    {
        if (args.Length < 3) { Usage(); return 1; }
        string paramsDir = args[1];
        string defsDir = args[2];
        int newHero = GetIntArg(args, "--new-hero-id", 11);
        int fromHero = GetIntArg(args, "--clone-from", 1);
        int? nameId = GetNullableIntArg(args, "--name-id");
        int fromMenuId = 1000 * ((fromHero - 1) / 8 + 1) + (fromHero - 1);
        int newMenuId = 1000 * ((newHero - 1) / 8 + 1) + (newHero - 1);
        int fromCharaId = 50000 + (fromHero - 1) * 100;
        int newCharaId = 50000 + (newHero - 1) * 100;
        int fromMenuCharaId = 30000 + (fromHero - 1) * 100;
        int newMenuCharaId = 30000 + (newHero - 1) * 100;
        int fromStatusId = fromHero * 10000;
        int newStatusId = newHero * 10000;
        int fromExplId = fromHero * 100;
        int newExplId = newHero * 100;

        Console.WriteLine($"clone hero {fromHero} -> {newHero}");
        Console.WriteLine($"  HeroParam ID {fromHero} -> {newHero}");
        Console.WriteLine($"  HeroMenuParam ID {fromMenuId} -> {newMenuId}");
        Console.WriteLine($"  CharaInitParam ID {fromCharaId} -> {newCharaId}; menu variant {fromMenuCharaId} -> {newMenuCharaId}");
        Console.WriteLine($"  HeroStatusParam IDs {fromStatusId}..{fromStatusId + 3} -> {newStatusId}..{newStatusId + 3}");
        Console.WriteLine($"  HeroOperationExplanationParam IDs {fromExplId}..{fromExplId + 2} -> {newExplId}..{newExplId + 2}");
        if (nameId.HasValue) Console.WriteLine($"  characterNameId -> {nameId.Value}");

        EditParam(paramsDir, defsDir, "HeroParam", p =>
        {
            var src = FindRow(p, fromHero);
            var row = new PARAM.Row(src) { ID = newHero };
            Set(row, "unknown_2", newHero);
            Set(row, "heroStatusParamId", newStatusId);
            if (nameId.HasValue) Set(row, "characterNameId", nameId.Value);
            AddOrReplace(p, row);
        });

        EditParam(paramsDir, defsDir, "HeroMenuParam", p =>
        {
            var src = FindRow(p, fromMenuId);
            var row = new PARAM.Row(src) { ID = newMenuId };
            Set(row, "charaInitParamId", newCharaId);
            AddOrReplace(p, row);
        });

        EditParam(paramsDir, defsDir, "CharaInitParam", p =>
        {
            var src = FindRow(p, fromCharaId);
            var row = new PARAM.Row(src) { ID = newCharaId };
            Set(row, "heroId", (byte)newHero);
            AddOrReplace(p, row);

            var src2 = FindRow(p, fromMenuCharaId);
            var row2 = new PARAM.Row(src2) { ID = newMenuCharaId };
            Set(row2, "heroId", (byte)newHero);
            AddOrReplace(p, row2);
        });

        EditParam(paramsDir, defsDir, "HeroStatusParam", p =>
        {
            for (int i = 0; i < 4; i++)
            {
                var src = FindRow(p, fromStatusId + i);
                var row = new PARAM.Row(src) { ID = newStatusId + i };
                AddOrReplace(p, row);
            }
        });

        EditParam(paramsDir, defsDir, "HeroOperationExplanationParam", p =>
        {
            for (int i = 0; i < 3; i++)
            {
                var src = FindRow(p, fromExplId + i);
                var row = new PARAM.Row(src) { ID = newExplId + i };
                Set(row, "heroId", (byte)newHero);
                AddOrReplace(p, row);
            }
        });

        Console.WriteLine("done.");
        return 0;
    }

    static void EditParam(string paramsDir, string defsDir, string name, Action<PARAM> edit)
    {
        string paramPath = Path.Combine(paramsDir, name + ".param");
        string defPath = Path.Combine(defsDir, name + ".xml");
        if (!File.Exists(paramPath)) throw new FileNotFoundException(paramPath);
        var p = Load(paramPath, defPath);
        edit(p);
        Save(p, paramPath);
        Console.WriteLine("  saved " + paramPath);
    }

    static PARAM.Row FindRow(PARAM p, int id)
    {
        var row = p.Rows.FirstOrDefault(r => r.ID == id);
        if (row == null) throw new Exception($"row {id} not found in {p.ParamType}");
        return row;
    }

    static void AddOrReplace(PARAM p, PARAM.Row row)
    {
        var existing = p.Rows.FirstOrDefault(r => r.ID == row.ID);
        if (existing != null) p.Rows.Remove(existing);
        p.Rows.Add(row);
    }

    static void Set(PARAM.Row row, string field, object value)
    {
        if (row[field] == null) throw new Exception($"field '{field}' not found (paramdef mismatch?)");
        row[field].Value = value;
    }

    static int GetIntArg(string[] args, string name, int def)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : def;
    }

    static int? GetNullableIntArg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : (int?)null;
    }

    static object Simplify(object v)
    {
        if (v == null) return null;
        if (v is string || v is bool || v is int || v is uint || v is short || v is ushort || v is sbyte || v is byte || v is long || v is ulong || v is float || v is double) return v;
        if (v is IEnumerable e)
        {
            var list = new List<object>();
            foreach (var item in e) list.Add(SimplifyPrimitive(item));
            return list;
        }
        return v.ToString();
    }

    static object SimplifyPrimitive(object v) => v is byte || v is sbyte || v is short || v is ushort || v is int || v is uint || v is long || v is ulong || v is float || v is double || v is bool || v is string ? v : v?.ToString();
}
