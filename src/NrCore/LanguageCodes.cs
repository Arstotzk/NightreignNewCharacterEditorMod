using System;
using System.Collections.Generic;

namespace NrCore
{
    /// <summary>
    /// Maps short locale codes used in hero packs (en, ru, ...) to the
    /// language folders used by the game archives (engus, rusru, ...).
    /// </summary>
    public static class LanguageCodes
    {
        static readonly Dictionary<string, string> ToFolder = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "engus", ["engus"] = "engus",
            ["ru"] = "rusru", ["rusru"] = "rusru",
            ["de"] = "deude", ["deude"] = "deude",
            ["fr"] = "frafr", ["frafr"] = "frafr",
            ["it"] = "itait", ["itait"] = "itait",
            ["ja"] = "jpnjp", ["jp"] = "jpnjp", ["jpnjp"] = "jpnjp",
            ["ko"] = "korkr", ["korkr"] = "korkr",
            ["pl"] = "polpl", ["polpl"] = "polpl",
            ["pt"] = "porbr", ["ptbr"] = "porbr", ["porbr"] = "porbr",
            ["es"] = "spaes", ["spaes"] = "spaes", ["spaar"] = "spaar",
            ["th"] = "thath", ["thath"] = "thath",
            ["zh"] = "zhocn", ["zhcn"] = "zhocn", ["zhocn"] = "zhocn", ["zhtw"] = "zhotw", ["zhotw"] = "zhotw",
            ["ar"] = "araae", ["araae"] = "araae",
        };

        static readonly Dictionary<string, string> ToShortCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["engus"] = "en", ["rusru"] = "ru", ["deude"] = "de", ["frafr"] = "fr",
            ["itait"] = "it", ["jpnjp"] = "ja", ["korkr"] = "ko", ["polpl"] = "pl",
            ["porbr"] = "pt", ["spaes"] = "es", ["spaar"] = "es", ["thath"] = "th",
            ["zhocn"] = "zh", ["zhotw"] = "zh", ["araae"] = "ar",
        };

        public static string ToGameFolder(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return code;
            return ToFolder.TryGetValue(code, out var folder) ? folder : code;
        }

        public static string ToShort(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return code;
            return ToShortCode.TryGetValue(code, out var shortCode) ? shortCode : code;
        }
    }
}
