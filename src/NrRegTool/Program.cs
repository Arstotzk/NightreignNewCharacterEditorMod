using System;
using System.IO;
using System.Linq;
using NrCore;
using SoulsFormats;

static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) { Usage(); return 1; }
            return args[0] switch
            {
                "list" => List(args[1]),
                "extract" => Extract(args[1], args[2]),
                "apply" => Apply(args[1], args[2], args[3], args.Length > 4 ? args[4] : "zstd"),
                "roundtrip" => Roundtrip(args[1], args[2], args.Length > 3 ? args[3] : "zstd"),
                "added-id-conflicts" when args.Length == 4 => AddedIdConflicts(args[1], args[2], args[3]),
                "merge-params" when args.Length >= 4 => MergeParams(args[1], args[2], args[3..]),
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
        Console.WriteLine("NrRegTool commands:");
        Console.WriteLine("  list <regulation>");
        Console.WriteLine("  extract <regulation> <outParamsDir>");
        Console.WriteLine("  apply <regulation> <paramsDir> <outRegulation> [zstd|none|zlib]");
        Console.WriteLine("  roundtrip <regulation> <outRegulation> [zstd|none|zlib]");
        Console.WriteLine("  added-id-conflicts <vanillaRegulation> <candidateRegulation> <otherRegulation>");
        Console.WriteLine("  merge-params <vanillaRegulation> <newOutputFile> <modRegulation> [moreModRegulations...]");
    }

    static int UsageAndFail() { Usage(); return 1; }

    static int List(string path)
    {
        var bnd = Regulation.Decrypt(path);
        Console.WriteLine($"files={bnd.Files.Count} version={bnd.Version} format={bnd.Format} extended=0x{bnd.Extended:X2}");
        foreach (var file in bnd.Files.Take(5))
            Console.WriteLine($"  id={file.ID} flags={file.Flags} comp={file.CompressionType} name={Path.GetFileName(file.Name)} bytes={file.Bytes.Length}");
        var hero = bnd.Files.FirstOrDefault(f => f.Name.EndsWith("HeroParam.param", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine("HeroParam: " + (hero == null ? "NOT FOUND" : $"{hero.Bytes.Length} bytes"));
        return 0;
    }

    static int Extract(string input, string outDir)
    {
        Regulation.Extract(input, outDir);
        Console.WriteLine($"extracted params to {outDir}");
        return 0;
    }

    static int Apply(string input, string paramsDir, string output, string compression)
    {
        var type = Regulation.ParseCompression(compression);
        Regulation.Apply(input, paramsDir, output, type);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length} bytes, compression={compression})");
        return 0;
    }

    static int Roundtrip(string input, string output, string compression)
    {
        var type = Regulation.ParseCompression(compression);
        Regulation.Roundtrip(input, output, type);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length} bytes, compression={compression})");
        return 0;
    }

    static int MergeParams(string vanilla, string output, string[] mods)
    {
        var conflicts = RegulationMerge.Merge(vanilla, output, mods, RepoLayout.FindParamdefs());
        if (conflicts.Count == 0)
        {
            Console.WriteLine($"Wrote merged regulation: {Path.GetFullPath(output)}");
            return 0;
        }

        Console.Error.WriteLine($"No output written. Resolve {conflicts.Count} conflict(s):");
        foreach (var conflict in conflicts) Console.Error.WriteLine(conflict);
        return 3;
    }

    // Compare IDs in their own PARAM tables. Shared vanilla rows and field-level
    // edits have to be checked separately by the merge pipeline.
    static int AddedIdConflicts(string vanilla, string candidate, string other)
    {
        var vanillaParams = ReadParams(vanilla);
        var candidateParams = ReadParams(candidate);
        var otherParams = ReadParams(other);
        int count = 0;
        foreach (var (table, candidateParam) in candidateParams.OrderBy(pair => pair.Key))
        {
            if (!otherParams.TryGetValue(table, out var otherParam)) continue;
            if (vanillaParams.TryGetValue(table, out var vanillaParam) &&
                (candidateParam.AsSpan().SequenceEqual(vanillaParam) ||
                 otherParam.AsSpan().SequenceEqual(vanillaParam))) continue;

            var vanillaIds = vanillaParam == null
                ? Enumerable.Empty<int>()
                : PARAM.Read(vanillaParam).Rows.Select(row => row.ID);
            var otherIds = PARAM.Read(otherParam).Rows.Select(row => row.ID);
            var conflicts = PARAM.Read(candidateParam).Rows.Select(row => row.ID)
                .Intersect(otherIds).Except(vanillaIds).Order();
            foreach (var id in conflicts)
            {
                Console.WriteLine($"{table}\t{id}");
                count++;
            }
        }
        Console.WriteLine($"Shared IDs absent from vanilla: {count}");
        return count == 0 ? 0 : 3;
    }

    static System.Collections.Generic.Dictionary<string, byte[]> ReadParams(string path)
    {
        return Regulation.Decrypt(path).Files
            .Where(file => file.Name.EndsWith(".param", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(file => Path.GetFileNameWithoutExtension(file.Name),
                file => file.Bytes.ToArray(), StringComparer.OrdinalIgnoreCase);
    }
}
