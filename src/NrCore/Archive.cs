using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Andre.Core;
using Andre.Core.Util;
using Andre.Formats;
using SoulsFormats;

namespace NrCore
{
    /// <summary>
    /// Reads Nightreign BHD/BHDT archives using a Smithbox file dictionary.
    /// The dictionary path is always supplied by the caller (CLI/config), never hardcoded.
    /// </summary>
    public static class Archive
    {
        public static Dictionary<ulong, string> LoadDictionary(string dictionaryPath, string archiveName, BHD5.Game bhdGame)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(dictionaryPath));
            var map = new Dictionary<ulong, string>();
            foreach (var entry in doc.RootElement.GetProperty("Entries").EnumerateArray())
            {
                var archive = entry.GetProperty("Archive").GetString();
                // SDT dictionary has no archive names: every entry may live in any archive.
                if (!string.IsNullOrEmpty(archive) &&
                    !string.Equals(archive, archiveName, StringComparison.OrdinalIgnoreCase)) continue;
                var path = entry.GetProperty("Path").GetString();
                if (string.IsNullOrEmpty(path)) continue;
                map[BhdDictionary.ComputeHash(path, bhdGame)] = path;
            }
            return map;
        }

        public static (BinderArchive Archive, Dictionary<ulong, string> Map) Open(
            string bhdPath, string bdtPath, string dictionaryPath, string game = "nr")
        {
            string archiveName = Path.GetFileNameWithoutExtension(bhdPath).ToLowerInvariant();
            var g = ParseGame(game);
            var bhdGame = GameMethods.AsBhdGame(g) ?? throw new InvalidOperationException($"no BHD game mapping for {g}");
            var map = LoadDictionary(dictionaryPath, archiveName, bhdGame);
            return (new BinderArchive(bhdPath, bdtPath, g), map);
        }

        /// <summary>Smithbox dictionary prefix for a game name (nr, er, sdt).</summary>
        public static string DictionaryTag(string game) => ParseGame(game).ToString();

        static Game ParseGame(string game) => game.ToLowerInvariant() switch
        {
            "nr" => Game.NR,
            "er" => Game.ER,
            "sdt" => Game.SDT,
            _ => throw new ArgumentException($"unknown game '{game}' (nr, er, sdt)")
        };

        public static IEnumerable<(string Path, long Size)> List(
            string bhdPath, string bdtPath, string dictionaryPath, string filter = null, string game = "nr")
        {
            var (archive, map) = Open(bhdPath, bdtPath, dictionaryPath, game);
            using (archive)
            {
                foreach (var file in archive.EnumerateFiles())
                {
                    if (!map.TryGetValue(file.FileNameHash, out var path)) continue;
                    if (filter != null && !path.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                    yield return (path, file.UnpaddedFileSize);
                }
            }
        }

        public static byte[] ExtractFile(
            string bhdPath, string bdtPath, string dictionaryPath, string internalPath)
        {
            var (archive, map) = Open(bhdPath, bdtPath, dictionaryPath);
            using (archive)
            {
                var wanted = internalPath.Replace('\\', '/');
                foreach (var file in archive.EnumerateFiles())
                {
                    if (!map.TryGetValue(file.FileNameHash, out var path)) continue;
                    if (string.Equals(path, wanted, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(path.TrimStart('/'), wanted.TrimStart('/'), StringComparison.OrdinalIgnoreCase))
                        return archive.ReadFile(file);
                }
            }
            throw new FileNotFoundException($"'{internalPath}' not found in {Path.GetFileName(bhdPath)}");
        }

        public static int ExtractAll(
            string bhdPath, string bdtPath, string dictionaryPath, string outDir, string filter = null, string game = "nr")
        {
            var (archive, map) = Open(bhdPath, bdtPath, dictionaryPath, game);
            int extracted = 0;
            using (archive)
            {
                foreach (var file in archive.EnumerateFiles())
                {
                    if (!map.TryGetValue(file.FileNameHash, out var path)) continue;
                    if (filter != null && !path.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                    var dest = Path.Combine(outDir, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.WriteAllBytes(dest, archive.ReadFile(file));
                    extracted++;
                }
            }
            return extracted;
        }
    }
}
