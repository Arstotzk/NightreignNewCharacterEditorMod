using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore
{
    public sealed class VerifyOptions
    {
        public string PackageDir { get; set; }
        public string ConfigPath { get; set; }
        public int Slot { get; set; } = HeroIds.FirstCustomSlot;
        public int? NameId { get; set; } = 288100;
    }

    public sealed class VerifyReport
    {
        public List<string> Checks { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public bool Success => Errors.Count == 0;

        public void Check(string description, bool condition)
        {
            if (condition) Checks.Add("OK   " + description);
            else Errors.Add("FAIL " + description);
        }
    }

    /// <summary>
    /// Verifies a built package: required param rows and name entries in message binders.
    /// </summary>
    public static class PackageVerifier
    {
        public static VerifyReport Verify(VerifyOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var report = new VerifyReport();
            var packageDir = Path.GetFullPath(options.PackageDir);
            var regulationPath = Path.Combine(packageDir, "regulation.bin");
            if (!File.Exists(regulationPath))
            {
                report.Errors.Add("FAIL regulation.bin not found: " + regulationPath);
                return report;
            }

            var config = HeroConfig.Load(options.ConfigPath);
            var ids = new HeroIds(options.Slot);
            int nameId = options.NameId ?? ids.TextBase;

            var temp = Path.Combine(Path.GetTempPath(), "NrHeroVerify", Guid.NewGuid().ToString("N"));
            try
            {
                var paramsDir = Path.Combine(temp, "params");
                Regulation.Extract(regulationPath, paramsDir);
                var defsDir = RepoLayout.FindParamdefs();

                CheckHeroParam(paramsDir, defsDir, ids, nameId, report);
                CheckHeroMenuParam(paramsDir, defsDir, ids, report);
                CheckCharaInitParam(paramsDir, defsDir, ids, report);
                CheckRowRange(paramsDir, defsDir, "HeroStatusParam", ids.HeroStatusBase, 4, report);
                CheckRowRange(paramsDir, defsDir, "HeroOperationExplanationParam", ids.HeroOperationBase, 3, report);
                CheckMessages(packageDir, config, nameId, report);
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { /* best effort */ }
            }

            return report;
        }

        static void CheckHeroParam(string paramsDir, string defsDir, HeroIds ids, int nameId, VerifyReport report)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "HeroParam");
            if (!ParamSet.TryFindRow(param, ids.HeroParam, out var row))
            {
                report.Errors.Add($"FAIL HeroParam row {ids.HeroParam} missing");
                return;
            }
            report.Checks.Add($"OK   HeroParam row {ids.HeroParam}");
            report.Check($"HeroParam.characterNameId = {nameId}", Convert.ToInt32(ParamSet.Get(row, "characterNameId")) == nameId);
            report.Check($"HeroParam.heroStatusParamId = {ids.HeroStatusBase}",
                Convert.ToInt32(ParamSet.Get(row, "heroStatusParamId")) == ids.HeroStatusBase);
        }

        static void CheckHeroMenuParam(string paramsDir, string defsDir, HeroIds ids, VerifyReport report)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "HeroMenuParam");
            if (!ParamSet.TryFindRow(param, ids.HeroMenuParam, out var row))
            {
                report.Errors.Add($"FAIL HeroMenuParam row {ids.HeroMenuParam} missing");
                return;
            }
            report.Checks.Add($"OK   HeroMenuParam row {ids.HeroMenuParam}");
            report.Check($"HeroMenuParam.charaInitParamId = {ids.CharaInitPlayer}",
                Convert.ToInt32(ParamSet.Get(row, "charaInitParamId")) == ids.CharaInitPlayer);
        }

        static void CheckCharaInitParam(string paramsDir, string defsDir, HeroIds ids, VerifyReport report)
        {
            var param = ParamSet.Load(paramsDir, defsDir, "CharaInitParam");
            foreach (var id in new[] { ids.CharaInitPlayer, ids.CharaInitMenu })
            {
                if (!ParamSet.TryFindRow(param, id, out var row))
                {
                    report.Errors.Add($"FAIL CharaInitParam row {id} missing");
                    continue;
                }
                report.Checks.Add($"OK   CharaInitParam row {id}");
                report.Check($"CharaInitParam[{id}].heroId = {ids.Slot}",
                    Convert.ToInt32(ParamSet.Get(row, "heroId")) == ids.Slot);
            }
        }

        static void CheckRowRange(string paramsDir, string defsDir, string paramName, int firstId, int count, VerifyReport report)
        {
            var param = ParamSet.Load(paramsDir, defsDir, paramName);
            for (int i = 0; i < count; i++)
            {
                var id = firstId + i;
                if (ParamSet.TryFindRow(param, id, out _))
                    report.Checks.Add($"OK   {paramName} row {id}");
                else
                    report.Errors.Add($"FAIL {paramName} row {id} missing");
            }
        }

        static void CheckMessages(string packageDir, HeroConfig config, int nameId, VerifyReport report)
        {
            OodleSupport.Ensure();
            foreach (var language in config.Languages)
            {
                var folder = LanguageCodes.ToGameFolder(language);
                var binderPath = Path.Combine(packageDir, "msg", folder, "menu_dlc01.msgbnd.dcx");
                if (!File.Exists(binderPath))
                {
                    report.Warnings.Add($"msg/{folder}: binder not found");
                    continue;
                }

                var locale = config.Locale(language);
                var bnd = MsgBinder.Read(binderPath);
                foreach (var fmgName in new[] { HeroBuildPipeline.MenuTextFmg, HeroBuildPipeline.MenuTextDlcFmg })
                {
                    if (!MsgBinder.TryFindFile(bnd, fmgName, out var file)) continue;
                    var fmg = FMG.Read(file.Bytes);
                    var actual = FmgFile.Get(fmg, nameId);
                    report.Check($"msg/{folder}/{fmgName}[{nameId}] = \"{locale.Name}\"", actual == locale.Name);
                }
            }
        }
    }
}
