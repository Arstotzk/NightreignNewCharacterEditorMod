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
                "list" => List(args[1]),
                "extract" => Extract(args[1], args[2]),
                "apply" => Apply(args[1], args[2], args[3], args.Length > 4 ? args[4] : "zstd"),
                "roundtrip" => Roundtrip(args[1], args[2], args.Length > 3 ? args[3] : "zstd"),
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
}
