using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulsFormats;

namespace NrCore
{
    /// <summary>
    /// Read/write Nightreign message binders (msg/&lt;lang&gt;/menu_dlc01.msgbnd.dcx).
    /// The binder itself is BND4 + DCX; the original uses DCX_KRAK.
    /// </summary>
    public static class MsgBinder
    {
        public static BND4 Read(string path) =>
            OodleSupport.RunWithOodle(() => BND4.Read(Path.GetFullPath(path)));

        public static BND4 Read(byte[] bytes) =>
            OodleSupport.RunWithOodle(() => BND4.Read(bytes));

        public static BinderFile FindFile(BND4 bnd, string fileName)
        {
            var file = bnd.Files.FirstOrDefault(f =>
                string.Equals(Path.GetFileName(f.Name), fileName, StringComparison.OrdinalIgnoreCase));
            if (file == null) throw new FileNotFoundException($"'{fileName}' not found in binder");
            return file;
        }

        public static bool TryFindFile(BND4 bnd, string fileName, out BinderFile file)
        {
            file = bnd.Files.FirstOrDefault(f =>
                string.Equals(Path.GetFileName(f.Name), fileName, StringComparison.OrdinalIgnoreCase));
            return file != null;
        }

        public static FMG ReadFmg(BND4 bnd, string fileName) => FMG.Read(FindFile(bnd, fileName).Bytes);

        public static void SetText(BND4 bnd, string fmgName, int id, string text)
        {
            var file = FindFile(bnd, fmgName);
            var fmg = FMG.Read(file.Bytes);
            FmgFile.Set(fmg, id, text);
            file.Bytes = fmg.Write();
        }

        public static bool TrySetText(BND4 bnd, string fmgName, int id, string text)
        {
            if (!TryFindFile(bnd, fmgName, out var file)) return false;
            var fmg = FMG.Read(file.Bytes);
            FmgFile.Set(fmg, id, text);
            file.Bytes = fmg.Write();
            return true;
        }

        public static void Write(BND4 bnd, string path, DCX.Type? compression = null)
        {
            var full = Path.GetFullPath(path);
            var parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            OodleSupport.RunWithOodle(() => bnd.Write(full, compression ?? DCX.Type.DCX_KRAK));
        }

        public static DCX.Type DetectCompression(string path)
        {
            var head = new byte[64];
            using (var fs = File.OpenRead(path))
            {
                int read = fs.Read(head, 0, head.Length);
                if (read < 4 || head[0] != 'D' || head[1] != 'C' || head[2] != 'X' || head[3] != 0)
                    return DCX.Type.None;
            }

            var ascii = Encoding.ASCII.GetString(head);
            if (ascii.Contains("KRAK")) return DCX.Type.DCX_KRAK;
            if (ascii.Contains("ZSTD")) return DCX.Type.DCX_ZSTD;
            if (ascii.Contains("ZLIB")) return DCX.Type.Zlib;
            if (ascii.Contains("DFLT")) return DCX.Type.DCX_DFLT_11000_44_9;
            return DCX.Type.None;
        }

        public static void WritePreservingCompression(BND4 bnd, string sourcePath, string outPath)
        {
            Write(bnd, outPath, DetectCompression(sourcePath));
        }

        /// <summary>
        /// Reads a binder, applies texts to the requested FMG files and writes it back.
        /// </summary>
        public static void UpdateTexts(
            string sourcePath,
            string outPath,
            IReadOnlyDictionary<string, (int Id, string Text)> textsByFmg)
        {
            var source = Path.GetFullPath(sourcePath);
            var destination = Path.GetFullPath(outPath);
            OodleSupport.RunWithOodle(() =>
            {
                var bnd = BND4.Read(source);
                foreach (var pair in textsByFmg)
                    TrySetText(bnd, pair.Key, pair.Value.Id, pair.Value.Text);
                var parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                bnd.Write(destination, DetectCompression(source));
            });
        }
    }
}
