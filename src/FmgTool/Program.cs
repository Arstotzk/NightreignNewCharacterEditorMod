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
            if (args.Length < 2)
            {
                Usage();
                return 1;
            }

            string command = args[0];
            string path = args[1];
            var fmg = FmgFile.Read(path);

            switch (command)
            {
                case "find":
                {
                    var text = FmgFile.Get(fmg, int.Parse(args[2]));
                    Console.WriteLine(text == null ? "NOT FOUND" : $"{int.Parse(args[2])}: {text}");
                    return 0;
                }
                case "range":
                {
                    int from = int.Parse(args[2]), to = int.Parse(args[3]);
                    foreach (var entry in fmg.Entries.Where(x => x.ID >= from && x.ID <= to).OrderBy(x => x.ID))
                        Console.WriteLine($"{entry.ID}: {entry.Text}");
                    return 0;
                }
                case "dump":
                    foreach (var entry in fmg.Entries.OrderBy(x => x.ID))
                        Console.WriteLine($"{entry.ID}: {entry.Text}");
                    return 0;
                case "set":
                {
                    FmgFile.Set(fmg, int.Parse(args[2]), args[3]);
                    FmgFile.Write(fmg, path);
                    Console.WriteLine($"written {path}");
                    return 0;
                }
                case "set-file":
                {
                    var text = File.ReadAllText(args[3]).Trim();
                    FmgFile.Set(fmg, int.Parse(args[2]), text);
                    FmgFile.Write(fmg, path);
                    Console.WriteLine($"written {path}");
                    return 0;
                }
                case "add":
                {
                    int id = int.Parse(args[2]);
                    if (FmgFile.Has(fmg, id)) { Console.WriteLine("already exists"); return 1; }
                    FmgFile.Set(fmg, id, args[3]);
                    FmgFile.Write(fmg, path);
                    Console.WriteLine($"written {path}");
                    return 0;
                }
                case "add-file":
                {
                    int id = int.Parse(args[2]);
                    if (FmgFile.Has(fmg, id)) { Console.WriteLine("already exists"); return 1; }
                    FmgFile.Set(fmg, id, File.ReadAllText(args[3]).Trim());
                    FmgFile.Write(fmg, path);
                    Console.WriteLine($"written {path}");
                    return 0;
                }
                default:
                    Usage();
                    return 1;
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
        Console.WriteLine("usage: find <fmg> <id> | range <fmg> <from> <to> | set <fmg> <id> <text> | set-file <fmg> <id> <utf8file> | add <fmg> <id> <text> | add-file <fmg> <id> <utf8file> | dump <fmg>");
    }
}
