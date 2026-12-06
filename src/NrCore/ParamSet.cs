using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using SoulsFormats;

namespace NrCore
{
    /// <summary>
    /// Helpers for reading, editing and writing PARAM files with an applied paramdef.
    /// </summary>
    public static class ParamSet
    {
        public static PARAM Load(string paramPath, string defPath)
        {
            var param = PARAM.Read(paramPath);
            if (defPath != null && File.Exists(defPath))
            {
                var def = PARAMDEF.XmlDeserialize(defPath, false);
                param.ApplyParamdef(def);
            }
            return param;
        }

        public static PARAM Load(string paramsDir, string defsDir, string paramName)
        {
            string paramPath = Path.Combine(paramsDir, paramName + ".param");
            if (!File.Exists(paramPath)) throw new FileNotFoundException("param not found: " + paramPath);
            return Load(paramPath, DefinitionPath(defsDir, paramName));
        }

        internal static string DefinitionPath(string defsDir, string paramName)
        {
            var path = Path.Combine(defsDir, paramName + ".xml");
            if (File.Exists(path)) return path;
            if (paramName is "ItemLotParam_enemy" or "ItemLotParam_map")
                return Path.Combine(defsDir, "ItemLotParam.xml");
            // BehaviorParam_PC and AtkParam_Pc/_Npc share the def of their base param.
            var baseName = System.Text.RegularExpressions.Regex.Replace(paramName, "_(Pc|PC|Npc)$", "");
            return Path.Combine(defsDir, baseName + ".xml");
        }

        public static void Save(PARAM param, string path)
        {
            // Keep entries in their original order within duplicate-ID pools.
            var ordered = param.Rows.OrderBy(row => row.ID).ToArray();
            param.Rows.Clear();
            param.Rows.AddRange(ordered);
            param.Write(path);
        }

        public static void Edit(string paramsDir, string defsDir, string paramName, Action<PARAM> edit)
        {
            var param = Load(paramsDir, defsDir, paramName);
            edit(param);
            Save(param, Path.Combine(paramsDir, paramName + ".param"));
        }

        public static PARAM.Row FindRow(PARAM param, int id)
        {
            var row = param.Rows.FirstOrDefault(r => r.ID == id);
            if (row == null) throw new InvalidOperationException($"row {id} not found in {param.ParamType}");
            return row;
        }

        public static bool TryFindRow(PARAM param, int id, out PARAM.Row row)
        {
            row = param.Rows.FirstOrDefault(r => r.ID == id);
            return row != null;
        }

        public static void AddOrReplace(PARAM param, PARAM.Row row)
        {
            var existing = param.Rows.FirstOrDefault(r => r.ID == row.ID);
            if (existing != null) param.Rows.Remove(existing);
            param.Rows.Add(row);
        }

        public static void Set(PARAM.Row row, string field, object value)
        {
            var cell = row[field];
            if (cell == null) throw new InvalidOperationException($"field '{field}' not found (paramdef mismatch?)");
            cell.Value = value;
        }

        public static object Get(PARAM.Row row, string field)
        {
            var cell = row[field];
            if (cell == null) throw new InvalidOperationException($"field '{field}' not found (paramdef mismatch?)");
            return cell.Value;
        }

        public static object ConvertValue(object current, string raw) => current switch
        {
            byte _ => byte.Parse(raw, CultureInfo.InvariantCulture),
            sbyte _ => sbyte.Parse(raw, CultureInfo.InvariantCulture),
            short _ => short.Parse(raw, CultureInfo.InvariantCulture),
            ushort _ => ushort.Parse(raw, CultureInfo.InvariantCulture),
            int _ => int.Parse(raw, CultureInfo.InvariantCulture),
            uint _ => uint.Parse(raw, CultureInfo.InvariantCulture),
            long _ => long.Parse(raw, CultureInfo.InvariantCulture),
            ulong _ => ulong.Parse(raw, CultureInfo.InvariantCulture),
            float _ => float.Parse(raw, CultureInfo.InvariantCulture),
            double _ => double.Parse(raw, CultureInfo.InvariantCulture),
            bool _ => bool.Parse(raw),
            _ => raw,
        };

        public static List<Dictionary<string, object>> Dump(PARAM param)
        {
            var rows = new List<Dictionary<string, object>>();
            foreach (var row in param.Rows)
            {
                var d = new Dictionary<string, object> { ["ID"] = row.ID, ["Name"] = row.Name };
                if (row.Cells != null)
                {
                    foreach (var cell in row.Cells)
                    {
                        if (cell?.Def == null) continue;
                        d[cell.Def.InternalName] = Simplify(cell.Value);
                    }
                }
                rows.Add(d);
            }
            return rows;
        }

        public static string DumpJson(PARAM param) =>
            JsonSerializer.Serialize(Dump(param), new JsonSerializerOptions { WriteIndented = true });

        public static object Simplify(object v)
        {
            if (v == null) return null;
            if (v is string || v is bool || v is int || v is uint || v is short || v is ushort ||
                v is sbyte || v is byte || v is long || v is ulong || v is float || v is double) return v;
            if (v is IEnumerable e)
            {
                var list = new List<object>();
                foreach (var item in e) list.Add(SimplifyPrimitive(item));
                return list;
            }
            return v.ToString();
        }

        static object SimplifyPrimitive(object v) =>
            v is byte || v is sbyte || v is short || v is ushort || v is int || v is uint ||
            v is long || v is ulong || v is float || v is double || v is bool || v is string
                ? v
                : v?.ToString();
    }
}
