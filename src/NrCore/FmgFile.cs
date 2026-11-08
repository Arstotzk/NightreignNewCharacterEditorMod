using System;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore
{
    /// <summary>
    /// Small wrapper around a single FMG text file.
    /// </summary>
    public static class FmgFile
    {
        public static FMG Read(string path) => FMG.Read(path);

        public static FMG Read(byte[] bytes) => FMG.Read(bytes);

        public static void Write(FMG fmg, string path)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            fmg.Write(path);
        }

        public static byte[] WriteBytes(FMG fmg) => fmg.Write();

        public static string Get(FMG fmg, int id) =>
            fmg.Entries.FirstOrDefault(e => e.ID == id)?.Text;

        public static bool Has(FMG fmg, int id) =>
            fmg.Entries.Any(e => e.ID == id);

        public static void Set(FMG fmg, int id, string text)
        {
            var entry = fmg.Entries.FirstOrDefault(e => e.ID == id);
            if (entry == null)
                fmg.Entries.Add(new FMG.Entry(fmg, id, text));
            else
                entry.Text = text;
            fmg.Entries.Sort((a, b) => a.ID.CompareTo(b.ID));
        }

        public static void AddOrThrow(FMG fmg, int id, string text)
        {
            if (Has(fmg, id)) throw new InvalidOperationException($"FMG entry {id} already exists");
            Set(fmg, id, text);
        }
    }
}
