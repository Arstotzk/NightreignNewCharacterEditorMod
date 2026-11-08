using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NrCore
{
    /// <summary>
    /// Finds hero packs in a heroes/ directory.
    /// Supports both heroes/&lt;name&gt;/hero.json and heroes/&lt;name&gt;.hero.json.
    /// </summary>
    public static class HeroPacks
    {
        public static IEnumerable<string> Find(string heroesDir)
        {
            if (!Directory.Exists(heroesDir)) yield break;

            foreach (var dir in Directory.GetDirectories(heroesDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var path = Path.Combine(dir, "hero.json");
                if (File.Exists(path)) yield return Path.GetFullPath(path);
            }

            foreach (var file in Directory.GetFiles(heroesDir, "*.hero.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                yield return Path.GetFullPath(file);
        }
    }
}
