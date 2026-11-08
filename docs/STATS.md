# Stats and balance (Stage 2)

This document records the vanilla stat data, the stat budget used by the builder,
and Cuervo's final stats. It is generated from the vanilla `regulation.bin`
(1.03.3) with `NrHeroBuilder stats`.

Regenerate:

```powershell
src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe stats `
  --config heroes\cuervo\hero.json `
  --vanilla-regulation research\vanilla\regulation.bin `
  --json build\stats-report.json
```

## 1. Where the numbers live

| Param | Rows | Meaning |
|---|---|---|
| `HeroStatusParam` | `heroId*10000 + {0,1,2,3}` | In-run stats at levels 1, 2, 12, 15 |
| `CharaInitParam` (player) | `50000 + 100*(heroId-1)` | Level-1 fallback for the hero |
| `CharaInitParam` (menu) | `30000 + 100*(heroId-1)` | Max-level (15) preset used by preview/training screens |
| `HeroMenuParam` | see `HeroIds` | Hero-select letter grades (`0=S`, `4=D`) |

For a custom hero the builder derives all rows from the slot. Stats are applied
automatically when `stats.levels` is present. `--no-stats` restores the Stage 1
behaviour (clone stats from `cloneFrom`).

## 2. Vanilla `HeroStatusParam`

Levels 1 / 2 / 12 / 15; values are absolute in-run stats.

| Hero | Lv | Vig | Mind | End | Str | Dex | Int | Fai | Arc | Total |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Wylder | 1 | 8 | 4 | 3 | 5 | 4 | 2 | 2 | 10 | 38 |
| | 2 | 16 | 6 | 6 | 18 | 15 | 4 | 4 | 10 | 79 |
| | 12 | 46 | 16 | 24 | 44 | 35 | 12 | 12 | 10 | 199 |
| | 15 | 52 | 19 | 27 | 50 | 40 | 15 | 15 | 10 | 228 |
| Guardian | 1 | 10 | 2 | 6 | 4 | 3 | 2 | 3 | 10 | 40 |
| | 2 | 19 | 3 | 12 | 11 | 9 | 3 | 5 | 10 | 72 |
| | 12 | 54 | 11 | 33 | 36 | 26 | 8 | 18 | 10 | 196 |
| | 15 | 60 | 14 | 38 | 41 | 31 | 10 | 21 | 10 | 225 |
| Ironeye | 1 | 6 | 2 | 4 | 4 | 8 | 2 | 2 | 13 | 41 |
| | 2 | 12 | 3 | 7 | 7 | 20 | 3 | 3 | 13 | 68 |
| | 12 | 34 | 11 | 25 | 17 | 51 | 6 | 10 | 13 | 167 |
| | 15 | 37 | 14 | 28 | 19 | 57 | 7 | 13 | 13 | 188 |
| Duchess | 1 | 7 | 6 | 3 | 2 | 5 | 4 | 3 | 11 | 41 |
| | 2 | 13 | 9 | 4 | 4 | 13 | 8 | 6 | 11 | 68 |
| | 12 | 35 | 24 | 14 | 9 | 38 | 36 | 24 | 11 | 191 |
| | 15 | 39 | 27 | 18 | 11 | 45 | 42 | 27 | 11 | 220 |
| Raider | 1 | 9 | 2 | 6 | 9 | 4 | 1 | 2 | 10 | 43 |
| | 2 | 18 | 3 | 12 | 25 | 6 | 2 | 4 | 10 | 80 |
| | 12 | 50 | 8 | 31 | 60 | 16 | 2 | 10 | 10 | 187 |
| | 15 | 56 | 10 | 37 | 68 | 19 | 3 | 12 | 10 | 215 |
| Revenant | 1 | 6 | 7 | 3 | 2 | 2 | 4 | 5 | 12 | 41 |
| | 2 | 11 | 11 | 4 | 6 | 6 | 7 | 15 | 12 | 72 |
| | 12 | 32 | 28 | 18 | 18 | 18 | 27 | 45 | 12 | 198 |
| | 15 | 35 | 31 | 21 | 21 | 21 | 30 | 51 | 12 | 222 |
| Recluse | 1 | 6 | 7 | 3 | 1 | 2 | 5 | 5 | 10 | 39 |
| | 2 | 10 | 11 | 5 | 2 | 4 | 15 | 15 | 10 | 72 |
| | 12 | 30 | 27 | 20 | 9 | 16 | 45 | 45 | 10 | 202 |
| | 15 | 33 | 30 | 23 | 12 | 19 | 51 | 51 | 10 | 229 |
| Executor | 1 | 7 | 2 | 3 | 5 | 8 | 2 | 2 | 28 | 57 |
| | 2 | 14 | 3 | 5 | 9 | 20 | 3 | 3 | 28 | 85 |
| | 12 | 40 | 9 | 24 | 22 | 60 | 7 | 5 | 28 | 195 |
| | 15 | 46 | 11 | 27 | 25 | 63 | 8 | 6 | 28 | 214 |
| Scholar | 1 | 7 | 4 | 3 | 1 | 2 | 4 | 2 | 50 | 73 |
| | 2 | 14 | 6 | 5 | 2 | 4 | 7 | 4 | 50 | 92 |
| | 12 | 36 | 17 | 22 | 12 | 15 | 25 | 12 | 50 | 189 |
| | 15 | 41 | 20 | 25 | 14 | 18 | 28 | 15 | 50 | 211 |
| Undertaker | 1 | 7 | 4 | 3 | 5 | 2 | 2 | 5 | 10 | 38 |
| | 2 | 14 | 6 | 5 | 18 | 4 | 2 | 17 | 10 | 76 |
| | 12 | 42 | 12 | 19 | 44 | 11 | 4 | 37 | 10 | 179 |
| | 15 | 48 | 14 | 22 | 50 | 13 | 5 | 41 | 10 | 203 |

`Arcane` is used as a flavour/special stat by Executor (28) and Scholar (50), so
the vanilla total range is wide. The budget check therefore treats the total as
a guard and reports per-stat deviations separately.

## 3. Budget and allowed deviations

Vanilla ranges across heroes 1..10:

| Level | Total min..max | Vig | Mind | End | Str | Dex | Int | Fai | Arc |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 38..73 | 6..10 | 2..7 | 3..6 | 1..9 | 2..8 | 1..5 | 2..5 | 10..50 |
| 2 | 68..92 | 10..19 | 3..11 | 4..12 | 2..25 | 4..20 | 2..15 | 3..17 | 10..50 |
| 12 | 167..202 | 30..54 | 8..28 | 14..33 | 9..60 | 11..60 | 2..45 | 5..45 | 10..50 |
| 15 | 188..229 | 33..60 | 10..31 | 18..38 | 11..68 | 13..63 | 3..51 | 6..51 | 10..50 |

Rules implemented by the builder:

1. **Total budget** - the sum of the 8 stats at each level must stay within the
   vanilla min..max. Exceeding the maximum fails the build only with
   `--strict-stats`; otherwise it is a prominent warning.
2. **Per-stat deviation** - outside the vanilla min..max is reported as a
   warning. This is intentional: a signature stat may be above the vanilla
   maximum (Cuervo's Endurance is 42 vs. the vanilla maximum of 38).
3. **Below budget** - below the vanilla minimum is a warning (the hero may feel
   weak, but it is not a data error).

## 4. Cuervo

Chosen by the project owner:

| Level | Vig | Mind | End | Str | Dex | Int | Fai | Arc | Total |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 7 | 4 | 6 | 4 | 8 | 2 | 2 | 10 | 43 |
| 2 | 14 | 6 | 13 | 7 | 18 | 4 | 4 | 11 | 77 |
| 12 | 38 | 13 | 34 | 14 | 46 | 7 | 7 | 13 | 172 |
| 15 | 46 | 16 | 42 | 18 | 58 | 8 | 8 | 16 | 212 |

All four totals are inside the vanilla budget. Endurance is 1-4 points above the
vanilla per-stat maximum at levels 2/12/15 - this is the intended signature stat.

### Grades

`HeroMenuParam` stores `0=S, 1=A, 2=B, 3=C, 4=D`. The mapping is confirmed by the
vanilla data: the highest stat for each hero gets the lowest grade (e.g. Guardian
Vig 60 -> `hpGrade=0`, Executor Dex 63 -> `dexterityGrade=0`).

| Grade | HP | FP | Stamina | Str | Dex | Int | Fai | Arc |
|---|---|---|---|---:|---:|---:|---:|---:|
| Letter | B | C | A | D | A | D | D | B |
| Stored | 2 | 3 | 1 | 4 | 4 | 1 | 4 | 2 |

Stamina `A` is the initial choice. If the in-game grade should be `S`, change
`stats.grades.stamina` to `"S"` (stored `0`).

## 5. What the builder writes

For every hero with `stats.levels`:

- `HeroStatusParam`: `totalLevel` and all 8 stats for the 4 rows;
- `CharaInitParam[player]`: base stats = level-1 entry;
- `CharaInitParam[menu]`: base stats = level-15 entry;
- `HeroMenuParam`: `hpGrade`..`arcaneGrade` from `stats.grades` (if present).

`NrHeroBuilder verify` checks every one of those values in the built package.

## 6. Verification status

- `NrHeroBuilder stats` reproduces the vanilla table and Cuervo check above.
- `NrHeroBuilder verify` checks the applied rows; the current `dist/` passes.
- In-game check of an **existing** hub character does not reflect regulation
  changes: the hub/showcase character keeps the stats stored in the save. A
  fresh expedition (or a fresh character) is required to see the new numbers.
  This is why the status page still showed HP 200 / FP 80 / Stamina 54 with an
  extreme diagnostic build.
- **2026-11-08, Path A (`replaceHero: wylder`):** switching to the replaced
  vanilla slot now applies the build. In the hub the character had HP 160 /
  FP 65 / Stamina 60 at level 1 (previously Recluse 200/80/54), and the choice
  survived closing and reopening character select. This unblocks the remaining
  in-game checks (Stages 2–6). **However, Path A replaces a vanilla hero and is
  therefore only a diagnostic workaround, not the target mod feature.** An
  alias with `CharaInitParam.heroId = 1` made the 11th row selectable, but the
  game loaded Wylder's name/skills/stats and used his save slot; see
  `docs/NEW_CHARACTER_RESEARCH.md`.
