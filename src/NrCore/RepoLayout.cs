using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace NrCore
{
    /// <summary>
    /// Locates framework files relative to the repository/installation.
    /// No absolute paths are stored in code.
    /// </summary>
    public static class RepoLayout
    {
        public static string FindRoot()
        {
            var configured = Environment.GetEnvironmentVariable("NR_FRAMEWORK_ROOT");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                var root = Path.GetFullPath(configured);
                if (File.Exists(Path.Combine(root, "NrFramework.slnx"))) return root;
                throw new DirectoryNotFoundException("not a Nightreign framework directory: " + root);
            }

            foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            {
                var dir = new DirectoryInfo(start);
                for (int i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
                {
                    if (Directory.Exists(Path.Combine(dir.FullName, "src")) &&
                        File.Exists(Path.Combine(dir.FullName, "NrFramework.slnx")))
                        return dir.FullName;
                }
            }
            return Environment.CurrentDirectory;
        }

        public static string FindParamdefs(string explicitDir = null)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(explicitDir)) candidates.Add(explicitDir);
            var root = FindRoot();
            candidates.Add(Path.Combine(root, "framework", "vendor", "paramdefs"));
            candidates.Add(Path.Combine(root, "tools", "Smithbox", "Assets", "PARAM", "NR", "Defs"));
            candidates.Add(Path.Combine(Environment.CurrentDirectory, "framework", "vendor", "paramdefs"));
            candidates.Add(Path.Combine(Environment.CurrentDirectory, "tools", "Smithbox", "Assets", "PARAM", "NR", "Defs"));

            foreach (var dir in candidates)
            {
                if (!string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, "HeroParam.xml")))
                    return Path.GetFullPath(dir);
            }
            throw new DirectoryNotFoundException(
                "paramdefs not found. Pass --defs <dir> or place them in framework/vendor/paramdefs.");
        }

        /// <param name="gameTag">Smithbox dictionary prefix: NR, ER or SDT.</param>
        public static string FindDictionary(string explicitPath = null, string gameTag = "NR")
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(explicitPath)) candidates.Add(explicitPath);
            var root = FindRoot();
            var file = $"{gameTag}-File-Dictionary.json";
            candidates.Add(Path.Combine(root, "framework", "vendor", file));
            candidates.Add(Path.Combine(root, "tools", "Smithbox", "Assets", "File Dictionaries", file));
            candidates.Add(Path.Combine(Environment.CurrentDirectory, "framework", "vendor", file));
            candidates.Add(Path.Combine(Environment.CurrentDirectory, "tools", "Smithbox", "Assets", "File Dictionaries", file));

            foreach (var path in candidates)
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    return Path.GetFullPath(path);
            }
            throw new FileNotFoundException(
                $"{gameTag} file dictionary not found. Pass --dictionary <path> or place it in framework/vendor/.");
        }

        public static string FindOodleDll(string explicitPath = null)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(explicitPath)) candidates.Add(explicitPath);
            candidates.Add(Path.Combine(AppContext.BaseDirectory, "oo2core_9_win64.dll"));
            var root = FindRoot();
            candidates.Add(Path.Combine(root, "tools", "Smithbox", "oo2core_9_win64.dll"));
            candidates.Add(Path.Combine(root, "framework", "vendor", "oo2core_9_win64.dll"));

            return candidates.FirstOrDefault(File.Exists);
        }

        public static string FindVanillaRegulation(string explicitPath = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
                return Path.GetFullPath(explicitPath);
            var root = FindRoot();
            var candidate = Path.Combine(root, "research", "vanilla", "regulation.bin");
            if (File.Exists(candidate)) return candidate;
            return null;
        }
    }

    /// <summary>
    /// Finds the Nightreign installation without hardcoding a machine-specific path.
    /// </summary>
    public static class GameLocator
    {
        public const string RelativeGamePath = @"steamapps\common\ELDEN RING NIGHTREIGN\Game";

        public static string Find(string explicitPath = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                var full = Path.GetFullPath(explicitPath);
                if (IsGameDir(full)) return full;
                throw new DirectoryNotFoundException("not a Nightreign Game directory: " + full);
            }

            var env = Environment.GetEnvironmentVariable("NIGHTREIGN_GAME_DIR");
            if (!string.IsNullOrWhiteSpace(env) && IsGameDir(env)) return Path.GetFullPath(env);

            foreach (var library in SteamLibraries())
            {
                var candidate = Path.Combine(library, RelativeGamePath);
                if (IsGameDir(candidate)) return candidate;
            }

            return null;
        }

        public static bool IsGameDir(string path) =>
            !string.IsNullOrWhiteSpace(path) &&
            File.Exists(Path.Combine(path, "nightreign.exe")) &&
            File.Exists(Path.Combine(path, "regulation.bin"));

        static IEnumerable<string> SteamLibraries()
        {
            if (!OperatingSystem.IsWindows()) yield break;
            var libraries = new List<string>();
            try
            {
                var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (string.IsNullOrWhiteSpace(steam))
                    steam = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
                if (string.IsNullOrWhiteSpace(steam)) yield break;

                libraries.Add(steam.Replace('/', '\\'));
                var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) yield break;

                foreach (var line in File.ReadAllLines(vdf))
                {
                    var trimmed = line.Trim();
                    if (!trimmed.StartsWith("\"path\"")) continue;
                    var parts = trimmed.Split('"');
                    if (parts.Length >= 4 && !string.IsNullOrWhiteSpace(parts[3]))
                        libraries.Add(parts[3].Replace("\\\\", "\\").Replace('/', '\\'));
                }
            }
            finally
            {
                // nothing to dispose
            }

            foreach (var library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
                yield return library;
        }
    }
}
