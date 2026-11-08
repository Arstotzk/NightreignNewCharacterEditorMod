using System;
using System.IO;
using System.Linq;
using SoulsFormats;

static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length < 3) { Console.WriteLine("usage: find <fmg> <id> | range <fmg> <from> <to> | set <fmg> <id> <text> | add <fmg> <id> <text> | dump <fmg>"); return 1; }
            string cmd = args[0];
            string path = args[1];
            var fmg = FMG.Read(path);
            switch (cmd)
            {
                case "find":
                    {
                        int id = int.Parse(args[2]);
                        var e = fmg.Entries.FirstOrDefault(x => x.ID == id);
                        Console.WriteLine(e == null ? "NOT FOUND" : $"{e.ID}: {e.Text}");
                        return 0;
                    }
                case "range":
                    {
                        int from = int.Parse(args[2]), to = int.Parse(args[3]);
                        foreach (var e in fmg.Entries.Where(x => x.ID >= from && x.ID <= to).OrderBy(x => x.ID))
                            Console.WriteLine($"{e.ID}: {e.Text}");
                        return 0;
                    }
                case "dump":
                    foreach (var e in fmg.Entries.OrderBy(x => x.ID))
                        Console.WriteLine($"{e.ID}: {e.Text}");
                    return 0;
                case "set":
                    {
                        int id = int.Parse(args[2]);
                        var e = fmg.Entries.FirstOrDefault(x => x.ID == id);
                        if (e == null) { e = new FMG.Entry(fmg, id, args[3]); fmg.Entries.Add(e); }
                        else e.Text = args[3];
                        fmg.Write(path);
                        Console.WriteLine($"written {path}");
                        return 0;
                    }
                case "add":
                    {
                        int id = int.Parse(args[2]);
                        if (fmg.Entries.Any(x => x.ID == id)) { Console.WriteLine("already exists"); return 1; }
                        fmg.Entries.Add(new FMG.Entry(fmg, id, args[3]));
                        fmg.Entries.Sort((a, b) => a.ID.CompareTo(b.ID));
                        fmg.Write(path);
                        Console.WriteLine($"written {path}");
                        return 0;
                    }
                default: return 1;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine("ERROR: " + ex); return 2; }
    }
}
