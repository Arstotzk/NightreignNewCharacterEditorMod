using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore
{
    /// <summary>
    /// Nightreign regulation.bin (BND4 + AES + DCX) read/write helpers.
    /// WitchyBND produces regulation.bin files Nightreign rejects; always use SFUtil.
    /// </summary>
    public static class Regulation
    {
        public static DCX.Type ParseCompression(string value) => (value ?? "zstd").ToLowerInvariant() switch
        {
            "none" => DCX.Type.None,
            "zlib" => DCX.Type.Zlib,
            "dflt" => DCX.Type.DCX_DFLT_11000_44_9,
            _ => DCX.Type.DCX_ZSTD,
        };

        /// <summary>Nightreign regulation; falls back to Elden Ring's key (read-only ER imports).</summary>
        public static BND4 Decrypt(string regulationPath)
        {
            try { return SFUtil.DecryptNightreignRegulation(regulationPath); }
            catch (Exception) { return SFUtil.DecryptERRegulation(regulationPath); }
        }

        public static void Extract(string regulationPath, string outParamsDir)
        {
            var bnd = Decrypt(regulationPath);
            Directory.CreateDirectory(outParamsDir);
            foreach (var file in bnd.Files)
            {
                var name = Path.GetFileName(file.Name);
                File.WriteAllBytes(Path.Combine(outParamsDir, name), file.Bytes.ToArray());
            }
        }

        public static void Apply(string regulationPath, string paramsDir, string outPath, DCX.Type compression)
        {
            var bnd = Decrypt(regulationPath);
            var files = Directory.GetFiles(paramsDir)
                .GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var bndFile in bnd.Files)
            {
                var name = Path.GetFileName(bndFile.Name);
                if (files.TryGetValue(name, out var path))
                    bndFile.Bytes = File.ReadAllBytes(path);
            }

            var parent = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            SFUtil.EncryptNightreignRegulation(outPath, bnd, compression);
        }

        public static void Roundtrip(string regulationPath, string outPath, DCX.Type compression)
        {
            var bnd = Decrypt(regulationPath);
            var parent = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            SFUtil.EncryptNightreignRegulation(outPath, bnd, compression);
        }

        public static int CountFiles(string regulationPath) => Decrypt(regulationPath).Files.Count;

        public static IReadOnlyList<string> ListParamNames(string regulationPath) =>
            Decrypt(regulationPath).Files
                .Select(f => Path.GetFileName(f.Name))
                .Where(n => n.EndsWith(".param", StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
    }
}
