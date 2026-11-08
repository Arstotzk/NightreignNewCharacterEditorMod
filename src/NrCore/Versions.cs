using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace NrCore
{
    public sealed class FrameworkVersions
    {
        public List<string> SupportedGameVersions { get; set; } = new List<string>();
        public string CalibrationVersion { get; set; } = "";
        public string ParamdefGame { get; set; } = "NR";
        public VanillaRegulationInfo VanillaRegulation { get; set; }

        public static FrameworkVersions Load(string path = null)
        {
            path ??= Path.Combine(RepoLayout.FindRoot(), "framework", "vendor", "versions.json");
            if (!File.Exists(path))
                return new FrameworkVersions();
            return JsonSerializer.Deserialize<FrameworkVersions>(
                File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new FrameworkVersions();
        }
    }

    public sealed class VanillaRegulationInfo
    {
        public string FileName { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class GameVersionCheck
    {
        public string Detected { get; set; }
        public string Expected { get; set; }
        public bool IsSupported { get; set; }
        public string Warning { get; set; }
    }

    public static class GameVersion
    {
        public static GameVersionCheck Check(string gameDir, FrameworkVersions versions = null)
        {
            versions ??= FrameworkVersions.Load();
            var result = new GameVersionCheck
            {
                Expected = string.Join(", ", versions.SupportedGameVersions),
                IsSupported = versions.SupportedGameVersions.Count == 0,
            };

            var exe = Path.Combine(gameDir ?? "", "nightreign.exe");
            if (!File.Exists(exe))
            {
                result.Warning = "nightreign.exe not found; version check skipped.";
                return result;
            }

            var info = FileVersionInfo.GetVersionInfo(exe);
            result.Detected = info.FileVersion ?? info.ProductVersion;

            if (versions.SupportedGameVersions.Count == 0)
                return result;

            result.IsSupported = versions.SupportedGameVersions.Any(v => SameGameVersion(v, result.Detected));
            if (!result.IsSupported)
                result.Warning = $"game version {result.Detected} is not in supported list ({result.Expected}); paramdefs may be incompatible.";
            return result;
        }

        static bool SameGameVersion(string expected, string detected)
        {
            if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(detected)) return false;
            if (!Version.TryParse(expected, out var e) || !Version.TryParse(detected, out var d)) return false;
            return e.Major == d.Major && e.Minor == d.Minor && e.Build == d.Build;
        }
    }
}
