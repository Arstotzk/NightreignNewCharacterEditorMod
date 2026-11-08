using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
                case "list": return List(args[1]);
                case "extract": return Extract(args[1], args[2]);
                case "apply": return Apply(args[1], args[2], args[3], args.Length > 4 ? args[4] : "zstd");
                case "roundtrip": return Roundtrip(args[1], args[2], args.Length > 3 ? args[3] : "zstd");
                default: Usage(); return 1;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine("ERROR: " + ex); return 2; }
    }

    static void Usage()
    {
        Console.WriteLine("NrRegTool commands:");
        Console.WriteLine("  list <regulation>");
        Console.WriteLine("  extract <regulation> <outParamsDir>");
        Console.WriteLine("  apply <regulation> <paramsDir> <outRegulation> [zstd|none|zlib]");
        Console.WriteLine("  roundtrip <regulation> <outRegulation> [zstd|none|zlib]");
    }

    static DCX.Type Compression(string s) => s.ToLowerInvariant() switch
    {
        "none" => DCX.Type.None,
        "zlib" => DCX.Type.Zlib,
        _ => DCX.Type.DCX_ZSTD,
    };

    static int List(string path)
    {
        var bnd = SFUtil.DecryptNightreignRegulation(path);
        Console.WriteLine($"files={bnd.Files.Count} version={bnd.Version} format={bnd.Format} extended=0x{bnd.Extended:X2}");
        foreach (var f in bnd.Files.Take(5))
            Console.WriteLine($"  id={f.ID} flags={f.Flags} comp={f.CompressionType} name={Path.GetFileName(f.Name)} bytes={f.Bytes.Length}");
        var hero = bnd.Files.FirstOrDefault(f => f.Name.EndsWith("HeroParam.param", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine("HeroParam: " + (hero == null ? "NOT FOUND" : $"{hero.Bytes.Length} bytes"));
        return 0;
    }

    static int Extract(string inp, string outDir)
    {
        var bnd = SFUtil.DecryptNightreignRegulation(inp);
        Directory.CreateDirectory(outDir);
        int n = 0;
        foreach (var f in bnd.Files)
        {
            var name = Path.GetFileName(f.Name);
            File.WriteAllBytes(Path.Combine(outDir, name), f.Bytes.ToArray());
            n++;
        }
        Console.WriteLine($"extracted {n} params to {outDir}");
        return 0;
    }

    static int Apply(string inp, string paramsDir, string outp, string comp)
    {
        var bnd = SFUtil.DecryptNightreignRegulation(inp);
        var files = Directory.GetFiles(paramsDir)
            .GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        int replaced = 0, missing = 0;
        foreach (var bf in bnd.Files)
        {
            var name = Path.GetFileName(bf.Name);
            if (files.TryGetValue(name, out var path))
            {
                bf.Bytes = File.ReadAllBytes(path);
                replaced++;
            }
            else missing++;
        }
        SFUtil.EncryptNightreignRegulation(outp, bnd, Compression(comp));
        Console.WriteLine($"replaced={replaced} untouched={missing} -> {outp} ({new FileInfo(outp).Length} bytes)");
        return 0;
    }

    static int Roundtrip(string inp, string outp, string comp)
    {
        var bnd = SFUtil.DecryptNightreignRegulation(inp);
        SFUtil.EncryptNightreignRegulation(outp, bnd, Compression(comp));
        Console.WriteLine($"wrote {outp} {new FileInfo(outp).Length} bytes (compression={comp})");
        return 0;
    }
}
