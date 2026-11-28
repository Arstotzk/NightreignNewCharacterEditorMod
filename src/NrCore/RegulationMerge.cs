using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore;

public static class RegulationMerge
{
    public static IReadOnlyList<string> Merge(string vanillaPath, string outputPath, IReadOnlyList<string> modPaths, string defsDir)
    {
        var output = Path.GetFullPath(outputPath);
        if (File.Exists(output) || Directory.Exists(output))
            throw new IOException($"Output already exists: {output}. Choose a new path.");

        // Use the Nightreign decryptor directly. ER inputs are invalid for a Nightreign merge.
        var vanilla = SFUtil.DecryptNightreignRegulation(vanillaPath);
        var mods = modPaths.Select(path => SFUtil.DecryptNightreignRegulation(path)).ToArray();
        var allFiles = new List<Dictionary<string, BinderFile>>();
        foreach (var (mod, path) in mods.Zip(modPaths))
        {
            var files = mod.Files.ToDictionary(file => file.Name, StringComparer.OrdinalIgnoreCase);
            if (mod.Version != vanilla.Version || mod.Format != vanilla.Format ||
                mod.Extended != vanilla.Extended || files.Count != vanilla.Files.Count ||
                vanilla.Files.Any(file => !files.TryGetValue(file.Name, out var candidate) || candidate.ID != file.ID))
            {
                throw new InvalidDataException($"Regulation layout does not match vanilla: {path} " +
                    $"(mod {mod.Version}, vanilla {vanilla.Version}).");
            }
            allFiles.Add(files);
        }

        var conflicts = new List<string>();
        foreach (var file in vanilla.Files)
        {
            var changed = new List<byte[]>();
            var baseline = file.Bytes.ToArray();
            foreach (var files in allFiles)
            {
                var data = files[file.Name].Bytes.ToArray();
                if (!data.AsSpan().SequenceEqual(baseline) &&
                    !changed.Any(existing => data.AsSpan().SequenceEqual(existing)))
                    changed.Add(data);
            }
            if (changed.Count == 0) continue;
            if (changed.Count == 1)
            {
                file.Bytes = changed[0];
                continue;
            }

            var name = Path.GetFileNameWithoutExtension(file.Name);
            var defPath = ParamSet.DefinitionPath(defsDir, name);
            if (!file.Name.EndsWith(".param", StringComparison.OrdinalIgnoreCase) || !File.Exists(defPath))
            {
                conflicts.Add($"{name}: multiple changes, no PARAM definition available");
                continue;
            }

            var conflictCount = conflicts.Count;
            var def = PARAMDEF.XmlDeserialize(defPath, false);
            var original = ReadTable(baseline, def);
            var result = original;
            foreach (var bytes in changed)
                result = MergeTable(name, original, result, ReadTable(bytes, def), conflicts);
            if (conflictCount == conflicts.Count) file.Bytes = result.Write();
        }

        if (conflicts.Count > 0) return conflicts.Distinct().ToArray();

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var pending = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            SFUtil.EncryptNightreignRegulation(pending, vanilla, DCX.Type.DCX_ZSTD);
            File.Move(pending, output);
        }
        finally
        {
            File.Delete(pending);
        }
        return conflicts;
    }

    static PARAM ReadTable(byte[] bytes, PARAMDEF definition)
    {
        var table = PARAM.Read(bytes);
        table.ApplyParamdef(definition);
        return table;
    }

    static PARAM MergeTable(string name, PARAM original, PARAM current, PARAM incoming, List<string> conflicts)
    {
        var originalRows = GroupRows(original);
        var currentRows = GroupRows(current);
        var incomingRows = GroupRows(incoming);
        var merged = new List<PARAM.Row>();
        foreach (var id in originalRows.Keys.Union(currentRows.Keys).Union(incomingRows.Keys).Order())
        {
            var baseline = originalRows.GetValueOrDefault(id, Array.Empty<PARAM.Row>());
            var left = currentRows.GetValueOrDefault(id, Array.Empty<PARAM.Row>());
            var right = incomingRows.GetValueOrDefault(id, Array.Empty<PARAM.Row>());
            if (SameRows(left, baseline))
                merged.AddRange(right);
            else if (SameRows(right, baseline) || SameRows(left, right))
                merged.AddRange(left);
            else if (name == "AttachEffectTableParam" &&
                (TryAppendRelicEffects(baseline, left, right, merged) ||
                 TryAppendRelicEffects(baseline, right, left, merged)))
                continue;
            else if (baseline.Length == 1 && left.Length == 1 && right.Length == 1)
                merged.Add(MergeRow($"{name}[{id}]", baseline[0], left[0], right[0], conflicts));
            else
            {
                // Some loot pools intentionally repeat the same ID. Preserve their
                // ordering and require an explicit decision if both mods edit a pool.
                conflicts.Add($"{name}[{id}]: conflicting additions, removals or repeated rows");
                merged.AddRange(left);
            }
        }
        incoming.Rows.Clear();
        incoming.Rows.AddRange(merged);
        return incoming;
    }

    static Dictionary<int, PARAM.Row[]> GroupRows(PARAM table) =>
        table.Rows.GroupBy(row => row.ID).ToDictionary(group => group.Key, group => group.ToArray());

    static bool TryAppendRelicEffects(PARAM.Row[] baseline, PARAM.Row[] additive,
        PARAM.Row[] other, List<PARAM.Row> merged)
    {
        if (baseline.Length == 0 || other.Length == 0 || additive.Length <= baseline.Length ||
            !SameRows(additive[..baseline.Length], baseline))
            return false;

        // One mod only extends this loot pool. Keep the other mod's pool and
        // append the new effects if their IDs are unused in both versions.
        var knownEffects = baseline.Concat(other)
            .Select(row => (int)ParamSet.Get(row, "attachEffectId")).ToHashSet();
        var additions = additive[baseline.Length..];
        if (additions.Any(row => !knownEffects.Add((int)ParamSet.Get(row, "attachEffectId"))))
            return false;

        merged.AddRange(other);
        merged.AddRange(additions);
        return true;
    }

    static bool SameRows(PARAM.Row[] first, PARAM.Row[] second) =>
        first.Length == second.Length && first.Zip(second).All(pair =>
            pair.First.Name == pair.Second.Name &&
            pair.First.Cells.Count == pair.Second.Cells.Count &&
            pair.First.Cells.Zip(pair.Second.Cells).All(cells => SameValue(cells.First.Value, cells.Second.Value)));

    static bool SameValue(object first, object second) =>
        StructuralComparisons.StructuralEqualityComparer.Equals(first, second);

    static PARAM.Row MergeRow(string address, PARAM.Row baseline, PARAM.Row left, PARAM.Row right, List<string> conflicts)
    {
        var merged = new PARAM.Row(left);
        merged.Name = MergeValue(address + ".Name", baseline.Name, left.Name, right.Name, conflicts);
        for (int i = 0; i < merged.Cells.Count; i++)
        {
            var target = merged.Cells[i];
            target.Value = MergeValue(address + "." + target.Def.InternalName,
                baseline.Cells[i].Value, left.Cells[i].Value, right.Cells[i].Value, conflicts);
        }
        return merged;
    }

    static T MergeValue<T>(string address, T baseline, T left, T right, List<string> conflicts)
    {
        if (SameValue(left, baseline)) return right;
        if (!SameValue(right, baseline) && !SameValue(left, right))
            conflicts.Add($"{address}: different values from both mods");
        return left;
    }
}
