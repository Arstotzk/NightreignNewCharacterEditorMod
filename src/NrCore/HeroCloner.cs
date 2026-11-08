using System;
using System.Collections.Generic;
using SoulsFormats;

namespace NrCore
{
    public sealed class CloneHeroOptions
    {
        public int NewSlot { get; set; } = HeroIds.FirstCustomSlot;
        public int FromHero { get; set; } = 1;
        public int? NameId { get; set; }
        public bool OverwriteExisting { get; set; } = true;
    }

    public sealed class CloneHeroReport
    {
        public HeroIds Ids { get; set; }
        public int FromHero { get; set; }
        public int? NameId { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    public sealed class ReplaceHeroOptions
    {
        /// <summary>Vanilla hero id (1..10) whose rows are overwritten.</summary>
        public int TargetHero { get; set; } = 1;

        /// <summary>Vanilla hero id used as the data source.</summary>
        public int FromHero { get; set; } = 1;

        public int? NameId { get; set; }
    }

    public sealed class ReplaceHeroReport
    {
        public HeroIds Ids { get; set; }
        public int TargetHero { get; set; }
        public int FromHero { get; set; }
        public int? NameId { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Clones all param rows that make up a hero into a new custom slot.
    /// </summary>
    public static class HeroCloner
    {
        public static CloneHeroReport Clone(string paramsDir, string defsDir, CloneHeroOptions options)
        {
            options ??= new CloneHeroOptions();
            var ids = new HeroIds(options.NewSlot);
            int from = options.FromHero;
            var report = new CloneHeroReport { Ids = ids, FromHero = from, NameId = options.NameId };

            int fromMenuId = 1000 * ((from + 7) / 8) + (from - 1);
            int fromCharaId = 50000 + (from - 1) * 100;
            int fromMenuCharaId = 30000 + (from - 1) * 100;
            int fromStatusId = from * 10000;
            int fromExplId = from * 100;

            ParamSet.Edit(paramsDir, defsDir, "HeroParam", param =>
            {
                var src = ParamSet.FindRow(param, from);
                var row = new PARAM.Row(src) { ID = ids.HeroParam };
                ParamSet.Set(row, "unknown_2", ids.HeroParam);
                ParamSet.Set(row, "heroStatusParamId", ids.HeroStatusBase);
                if (options.NameId.HasValue) ParamSet.Set(row, "characterNameId", options.NameId.Value);
                Add(param, row, options.OverwriteExisting);
            });

            ParamSet.Edit(paramsDir, defsDir, "HeroMenuParam", param =>
            {
                var src = ParamSet.FindRow(param, fromMenuId);
                var row = new PARAM.Row(src) { ID = ids.HeroMenuParam };
                ParamSet.Set(row, "charaInitParamId", ids.CharaInitPlayer);
                Add(param, row, options.OverwriteExisting);
            });

            ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
            {
                var src = ParamSet.FindRow(param, fromCharaId);
                var row = new PARAM.Row(src) { ID = ids.CharaInitPlayer };
                ParamSet.Set(row, "heroId", (byte)ids.Slot);
                Add(param, row, options.OverwriteExisting);

                var srcMenu = ParamSet.FindRow(param, fromMenuCharaId);
                var rowMenu = new PARAM.Row(srcMenu) { ID = ids.CharaInitMenu };
                ParamSet.Set(rowMenu, "heroId", (byte)ids.Slot);
                Add(param, rowMenu, options.OverwriteExisting);
            });

            ParamSet.Edit(paramsDir, defsDir, "HeroStatusParam", param =>
            {
                for (int i = 0; i < 4; i++)
                {
                    var src = ParamSet.FindRow(param, fromStatusId + i);
                    var row = new PARAM.Row(src) { ID = ids.HeroStatusBase + i };
                    Add(param, row, options.OverwriteExisting);
                }
            });

            ParamSet.Edit(paramsDir, defsDir, "HeroOperationExplanationParam", param =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var src = ParamSet.FindRow(param, fromExplId + i);
                    var row = new PARAM.Row(src) { ID = ids.HeroOperationBase + i };
                    ParamSet.Set(row, "heroId", (byte)ids.Slot);
                    Add(param, row, options.OverwriteExisting);
                }
            });

            return report;
        }

        /// <summary>
        /// Overwrites an existing vanilla hero with data cloned from <see cref="ReplaceHeroOptions.FromHero"/>.
        /// Unlike <see cref="Clone"/>, no new rows are created: the target rows keep their IDs so the
        /// game's character-select and save code can keep treating the hero as that vanilla id.
        /// </summary>
        public static ReplaceHeroReport Replace(string paramsDir, string defsDir, ReplaceHeroOptions options)
        {
            options ??= new ReplaceHeroOptions();
            int target = options.TargetHero;
            int from = options.FromHero;
            var ids = HeroIds.ForVanillaHero(target);
            var report = new ReplaceHeroReport
            {
                Ids = ids,
                TargetHero = target,
                FromHero = from,
                NameId = options.NameId,
            };

            int fromMenuId = 1000 * ((from + 7) / 8) + (from - 1);
            int fromCharaId = 50000 + (from - 1) * 100;
            int fromMenuCharaId = 30000 + (from - 1) * 100;
            int fromStatusId = from * 10000;
            int fromExplId = from * 100;

            ParamSet.Edit(paramsDir, defsDir, "HeroParam", param =>
            {
                var src = ParamSet.FindRow(param, from);
                var row = new PARAM.Row(src) { ID = ids.HeroParam };
                ParamSet.Set(row, "unknown_2", ids.HeroParam);
                ParamSet.Set(row, "heroStatusParamId", ids.HeroStatusBase);
                // A replacement hero should always be available; do not inherit a
                // vanilla unlock flag (Duchess/Revenant/Scholar/Undertaker use one).
                ParamSet.Set(row, "characterUnlockFlag", 0);
                if (options.NameId.HasValue) ParamSet.Set(row, "characterNameId", options.NameId.Value);
                ParamSet.AddOrReplace(param, row);
            });

            ParamSet.Edit(paramsDir, defsDir, "HeroMenuParam", param =>
            {
                var src = ParamSet.FindRow(param, fromMenuId);
                var row = new PARAM.Row(src) { ID = ids.HeroMenuParam };
                ParamSet.Set(row, "charaInitParamId", ids.CharaInitPlayer);
                ParamSet.AddOrReplace(param, row);
            });

            ParamSet.Edit(paramsDir, defsDir, "CharaInitParam", param =>
            {
                var src = ParamSet.FindRow(param, fromCharaId);
                var row = new PARAM.Row(src) { ID = ids.CharaInitPlayer };
                ParamSet.Set(row, "heroId", (byte)ids.Slot);
                ParamSet.AddOrReplace(param, row);

                var srcMenu = ParamSet.FindRow(param, fromMenuCharaId);
                var rowMenu = new PARAM.Row(srcMenu) { ID = ids.CharaInitMenu };
                ParamSet.Set(rowMenu, "heroId", (byte)ids.Slot);
                ParamSet.AddOrReplace(param, rowMenu);
            });

            ParamSet.Edit(paramsDir, defsDir, "HeroStatusParam", param =>
            {
                for (int i = 0; i < 4; i++)
                {
                    var src = ParamSet.FindRow(param, fromStatusId + i);
                    var row = new PARAM.Row(src) { ID = ids.HeroStatusBase + i };
                    ParamSet.AddOrReplace(param, row);
                }
            });

            ParamSet.Edit(paramsDir, defsDir, "HeroOperationExplanationParam", param =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var src = ParamSet.FindRow(param, fromExplId + i);
                    var row = new PARAM.Row(src) { ID = ids.HeroOperationBase + i };
                    ParamSet.Set(row, "heroId", (byte)ids.Slot);
                    ParamSet.AddOrReplace(param, row);
                }
            });

            return report;
        }

        static void Add(PARAM param, PARAM.Row row, bool overwrite)
        {
            if (!overwrite && ParamSet.TryFindRow(param, row.ID, out _))
                throw new InvalidOperationException($"row {row.ID} already exists in {param.ParamType}");
            ParamSet.AddOrReplace(param, row);
        }
    }
}
