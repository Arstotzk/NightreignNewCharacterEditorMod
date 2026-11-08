using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Andre.Core;
using Andre.Core.Util;
using Andre.Formats;
using SoulsFormats;

static class Program
{
    const string Smithbox = @"D:\OtherProjects\NightreignNewCharacterEditorMod\tools\Smithbox";
    const string DictJson = Smithbox + @"\Assets\File Dictionaries\NR-File-Dictionary.json";

    static int Main(string[] args)
    {
        try
        {
            if (args.Length < 3) { Console.WriteLine("usage: list <bhd> <bdt> [filter] | extract <bhd> <bdt> <outDir> [filter]"); return 1; }
            string cmd = args[0];
            string bhd = args[1], bdt = args[2];
            string filter = args.Length > 3 && cmd == "list" ? args[3] : null;
            string outDir = cmd == "extract" && args.Length > 3 ? args[3] : null;
            if (cmd == "extract") filter = args.Length > 4 ? args[4] : null;

            string archiveName = Path.GetFileNameWithoutExtension(bhd).ToLowerInvariant();
            var bhdGame = GameMethods.AsBhdGame(Game.NR) ?? throw new Exception("no BHD game mapping");
            Console.WriteLine($"bhdGame={bhdGame}");

            var map = LoadDictionary(archiveName, bhdGame);
            Console.WriteLine($"dictionary entries for {archiveName}: {map.Count}");

            using var ar = new BinderArchive(bhd, bdt, Game.NR);
            int total = 0, named = 0, matched = 0, extracted = 0;
            foreach (var f in ar.EnumerateFiles())
            {
                total++;
                if (!map.TryGetValue(f.FileNameHash, out var path)) continue;
                named++;
                if (filter != null && !path.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                matched++;
                if (cmd == "list")
                {
                    Console.WriteLine($"{path}  ({f.UnpaddedFileSize} bytes)");
                }
                else
                {
                    var dest = Path.Combine(outDir, path.TrimStart('/').Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.WriteAllBytes(dest, ar.ReadFile(f));
                    extracted++;
                }
            }
            Console.WriteLine($"total={total} named={named} matched={matched}" + (cmd == "extract" ? $" extracted={extracted}" : ""));
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("ERROR: " + ex); return 2; }
    }

    static Dictionary<ulong, string> LoadDictionary(string archive, BHD5.Game bhdGame)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(DictJson));
        var map = new Dictionary<ulong, string>();
        foreach (var e in doc.RootElement.GetProperty("Entries").EnumerateArray())
        {
            var a = e.GetProperty("Archive").GetString();
            if (!string.Equals(a, archive, StringComparison.OrdinalIgnoreCase)) continue;
            var p = e.GetProperty("Path").GetString();
            if (string.IsNullOrEmpty(p)) continue;
            var hash = BhdDictionary.ComputeHash(p, bhdGame);
            map[hash] = p;
        }
        return map;
    }
}
