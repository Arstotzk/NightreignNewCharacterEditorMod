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
            if (args.Length < 3) { Usage(); return 1; }
            string command = args[0];
            string bhd = args[1], bdt = args[2];
            string dictionary = GetArg(args, "--dictionary");
            string game = GetArg(args, "--game") ?? "nr";
            string tag = Archive.DictionaryTag(game);

            var positional = Positionals(args, "--dictionary", "--game").ToList();
            if (command == "list")
            {
                string filter = positional.FirstOrDefault();
                var dictionaryPath = RepoLayout.FindDictionary(dictionary, tag);
                int total = 0;
                foreach (var (path, size) in Archive.List(bhd, bdt, dictionaryPath, filter, game))
                {
                    Console.WriteLine($"{path}  ({size} bytes)");
                    total++;
                }
                Console.WriteLine($"matched={total} dictionary={dictionaryPath}");
                return 0;
            }

            if (command == "extract")
            {
                if (positional.Count == 0) { Usage(); return 1; }
                string outDir = positional[0];
                string filter = positional.Count > 1 ? positional[1] : null;
                var dictionaryPath = RepoLayout.FindDictionary(dictionary, tag);
                int extracted = Archive.ExtractAll(bhd, bdt, dictionaryPath, outDir, filter, game);
                Console.WriteLine($"extracted={extracted} -> {outDir} dictionary={dictionaryPath}");
                return 0;
            }

            Usage();
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR: " + ex);
            return 2;
        }
    }

    static void Usage()
    {
        Console.WriteLine("usage: list <bhd> <bdt> [filter] [--game nr|er|sdt] [--dictionary <file>]");
        Console.WriteLine("       extract <bhd> <bdt> <outDir> [filter] [--game nr|er|sdt] [--dictionary <file>]");
    }

    static string GetArg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static IEnumerable<string> Positionals(string[] args, params string[] valueFlags)
    {
        for (int i = 3; i < args.Length; i++)
        {
            if (valueFlags.Contains(args[i])) { i++; continue; }
            if (args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            yield return args[i];
        }
    }
}
