# Adding a New Hero — Modder Guide

This document describes how to add your own Nightfarer to **Elden Ring: Nightreign** using the Nightreign New Character Framework.

> **Status:** MVP. The framework is under active development. The config-driven builder (`NrHeroBuilder`) is the target workflow; the current manual pipeline is documented at the end.

---

## 1. What this mod is

The mod adds **new character slots** to the character-select screen. It does **not** replace existing Nightfarers.

The project has two layers:

| Layer | Purpose |
|---|---|
| **Framework** | Tools, params, FMG merging, me3 packaging, docs |
| **Hero pack** | Your hero: config + optional assets |

You download the framework, create `heroes/<your_id>/hero.json`, run the builder, and get a ready-to-install me3 package.

---

## 2. Requirements

- A legitimate PC copy of **ELDEN RING NIGHTREIGN**.
- **Mod Engine 3 (me3)** — included with the framework release.
- Optional for online-with-mods: **Seamless Co-op (Nightreign) 1.13** (Nexus mod 3). All players need the same game/mod versions.
- Windows 10/11.
- .NET 8/10 runtime (for the builder).
- Game must be tested **offline only**. Online play with mods risks a ban.

Do **not** redistribute game files (regulation, models, textures, text binders). The builder reads them from your own installation.

---

## 3. Folder layout

```
framework/
  build/            NrHeroBuilder
  runtime/          me3 profile
  docs/             this guide
heroes/
  cuervo/           example hero
    hero.json
    assets/
  your_hero/
    hero.json
    assets/
```

Each hero pack is isolated. You never edit framework code.

You can also use a single file: `heroes/my_hero.hero.json` (assets optional).

### Distribution model

`regulation.bin` is a single shared file. Two independent mods that each ship their own `regulation.bin` will overwrite each other.

The supported model is:
- you share your **hero pack** (`heroes/<id>/`);
- the player/builder merges all desired packs and builds **one** `dist/`;
- the framework's `registry.json` prevents ID conflicts.

Prebuilt packages can be distributed, but they are not stackable with other prebuilt packages without a rebuild.

---

## 4. Quick start

### 4.1 Create a hero pack

Copy `heroes/example/` to `heroes/my_hero/` and edit `hero.json`.

Generate a GUID once (PowerShell):
```powershell
[guid]::NewGuid().ToString()
```

### 4.2 Minimal config

```json
{
  "schemaVersion": 1,
  "guid": "7ba41775-4caf-481a-9d90-b26f0f122ff2",
  "internalName": "My Hero",
  "cloneFrom": "wylder",
  "locales": {
    "en": { "name": "My Hero" },
    "ru": { "name": "Мой герой" }
  }
}
```

This is enough for the MVP: a new slot with a new name, cloned from Wylder.

There is **no `id` or `slot`** in the config. The builder assigns the next free slot automatically and stores it in `registry.json`.

### 4.3 Build

Build all packs into one shared package:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-dist.ps1
```

Or build one pack:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-hero.ps1 `
  -Config heroes\my_hero\hero.json -Out mod\my_hero
```

The builder finds the game through `--game`, `NIGHTREIGN_GAME_DIR`, or the
Steam library. Or build once as the mod author; players install the prebuilt
`dist/` and never run the builder.

### 4.4 Install and test

1. Install the prebuilt `dist/` package into the mod folder used by your loader.
2. Launch (MVP: offline only):
   ```powershell
   me3.exe launch -g nightreign --package dist
   ```
   Online with mods (later stage): `nrsc_launcher.exe` from Seamless Coop; all players need the same mod version.
3. Load a save, open the character-select screen (`M` → `↓` → `F`).
4. Your hero appears after the vanilla 10. The grid scrolls if needed.

---

## 5. Config reference

### Top level

| Field | Type | Required | Description |
|---|---|---|---|
| `schemaVersion` | int | yes | Must be `1` |
| `guid` | string | yes | UUID generated once; stable identity |
| `internalName` | string | no | Debug name |
| `cloneFrom` | string | yes | Base hero id (`wylder`, `guardian`, ...) |
| `replaceHero` | string | no | Overwrite an existing vanilla hero instead of adding a new slot. Workaround for the 11th-slot blocker; see 5.1. |
| `locales` | object | yes | Localized strings |
| `stats` | object | no | Level 1/2/12/15 stat presets |
| `appearance` | object | no | Armor, scale |
| `skills` | object | no | Passive / character skill / ultimate |
| `weapon` | object | no | Starting weapon |
| `assets` | object | no | Portrait and icons |

There is no `id` or `slot`. Slots are assigned by the builder and tracked in `registry.json`.

### `replaceHero` (diagnostic only — not the target feature)

> **This is not the intended mod feature.** The mod must keep all 10 vanilla
> heroes selectable. `replaceHero` overwrites one of them and is kept only as a
> diagnostic workaround for testing stats/skills while the real 11th-slot
> blocker is solved in native code. See `docs/NEW_CHARACTER_RESEARCH.md` §0.2.

The game currently rejects selecting a custom `heroId` above 10. As a workaround,
a pack can overwrite an existing vanilla hero instead of adding a new slot:

```json
{
  "cloneFrom": "wylder",
  "replaceHero": "wylder"
}
```

The builder then rewrites that vanilla hero's rows (`HeroParam`, `HeroMenuParam`,
`CharaInitParam`, `HeroStatusParam`, `HeroOperationExplanationParam`) and writes
the pack's texts into FMG. The game selects the vanilla slot, but the menu and
in-game data are the custom hero's.

Trade-offs:

- the original vanilla hero is no longer available;
- model, weapon, animations and icons still come from `cloneFrom` until Stages
  5–7 are implemented;
- this is **not** an extra slot; it is a playable workaround that unblocks
  in-game testing of stats/skills.

Build a replacement package with a normal single-pack build (do not put it in
`heroes/` if you also want to build the normal 11th-slot package):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-hero.ps1 `
  -Config heroes\cuervo\replace.hero.json -Out dist_replace -NoUi
```

### `locales`

Keys may be short codes (`en, ru, de, fr, it, ja, ko, pl, pt, es, th, zh, ar`)
or game folder codes (`engus, rusru, deude, frafr, itait, jpnjp, korkr, polpl,
porbr, spaar, spaes, thath, zhocn, zhotw`). The builder maps short codes to the
game folders automatically.

Available strings:

| Key | Used for |
|---|---|
| `name` | Character name |
| `skillTitle` / `skillSummary` | Character skill |
| `ultimateTitle` / `ultimateSummary` | Ultimate art |
| `passiveTitle` / `passiveSummary` | Passive ability |
| `background` | Background description |
| `skillDescription` / `ultimateDescription` / `passiveDescription` | Long ability texts (Visual Codex, view `1`); fall back to the summary |

Missing translations fall back to `en`.

### `stats.levels`

Four entries with `level` = `1`, `2`, `12`, `15`:

```json
"stats": {
  "levels": [
    { "level": 1,  "vigor": 8,  "mind": 6,  "endurance": 12, "strength": 7,  "dexterity": 14, "intelligence": 4, "faith": 4, "arcane": 4 },
    { "level": 2,  "vigor": 10, "mind": 8,  "endurance": 16, "strength": 8,  "dexterity": 18, "intelligence": 5, "faith": 5, "arcane": 5 },
    { "level": 12, "vigor": 24, "mind": 16, "endurance": 34, "strength": 14, "dexterity": 34, "intelligence": 8, "faith": 8, "arcane": 8 },
    { "level": 15, "vigor": 30, "mind": 20, "endurance": 42, "strength": 18, "dexterity": 42, "intelligence": 10, "faith": 10, "arcane": 10 }
  ],
  "grades": {
    "hp": "B", "fp": "C", "stamina": "A",
    "strength": "D", "dexterity": "A", "intelligence": "D",
    "faith": "D", "arcane": "B"
  }
}
```

`stats.levels` is applied to `HeroStatusParam`, `CharaInitParam` and the
hero-select grades. The builder checks the total stat budget against the ten
vanilla heroes and reports per-stat deviations. See `docs/STATS.md` for the
vanilla table, the budget, and the grade mapping (`S` is best, `D` is worst).
`--no-stats` disables stat application (used by the Stage 0 baseline).

### `appearance`

```json
"appearance": {
  "scale": 1.0,
  "armor": { "head": 5000000, "body": 5000100, "arms": 5000200, "legs": 5000300 },
  "iconHero": "guardian",
  "selectionBackground": 50000
}
```

`appearance.armor` is written to both `CharaInitParam` rows (player + menu).
`appearance.iconHero` copies the vanilla hero's portraits and skill/passive
icons to your hero's `HeroParam` (name or id 1..10). Use `-1` for empty armor.

`appearance.selectionBackground` sets `CharaInitParam.heroSelectionBackgroundId`
— the art on the right of the character select screen. The game loads
`menu/MENU_Character_<id>.tpf.dcx`; `scripts/build_hero_garb.py` builds that TPF
from `assets.garb` and adds it (plus ids +10/+20/+30/+50/+60 for the six
"change garb" slots) to the DLC menu archive `menu/20_solo_dlc01_{h,l}` inside
the package. Custom slots use `49000 + 100 * (slot - 11)`, i.e. `50000` for slot
11. Without this field the clone's art stays.

### `skills`

```json
"skills": {
  "passive": "lightfoot",
  "character": "skyward_leap",
  "ultimate": "meteor_drop",
  "disable": true
}
```

`passive` (any non-empty value) gives the hero a marker SpEffect with the
passive title/summary, see section 6. The behavior itself is an HKS addon in
`framework/hks/` (Cuervo: `cuervo_double_jump.lua`). Other skill
**behaviors** are still Stage 4. `skills.disable: true` sets
`characterSkillWeapon` and `ultimateArtWeapon` to `-1` and removes the
`HeroOperationExplanationParam` SpEffects, so skill/ultimate do nothing. The
panel texts come from `hero.json` (`skillTitle`, `skillSummary`, etc.).

### `weapon`

```json
"weapon": {
  "rightHand": 3750000,
  "leftHand": -1,
  "art": 0
}
```

Use `EquipParamWeapon` IDs. `rightHand`/`leftHand` are written to both
`CharaInitParam` rows; all other weapon slots are set to `-1`. `art` is a
`SwordArtsParam` ID or a custom skill id.
For a ported weapon, `weapon.codexIconId` can point to its `EquipParamWeapon.iconId`
in the `-WeaponBase` DLC item atlas. The build reuses that sprite to make the
larger `MENU_Knowledge` illustration. Add the localized description under
`texts` in the `WeaponCaption` / `WeaponCaption_dlc01` tables using the weapon ID.

### `assets`

```json
"assets": {
  "portrait": "assets/portrait.png",
  "codex": "assets/codex.png",
  "garb": "assets/garb_01.png",
  "portraitSmall": "assets/portrait_small.png",
  "portraitTintBlue": "assets/portrait_small_blue.png",
  "portraitTintGreen": "assets/portrait_small_green.png",
  "portraitTintRed": "assets/portrait_small_red.png",
  "emblem": "assets/emblem.png",
  "hud": "assets/hud.png",
  "hudDim": "assets/hud_dim.png",
  "iconPassive": "assets/icon_passive.png",
  "iconSkill": "assets/icon_skill.png",
  "iconUltimate": "assets/icon_ultimate.png"
}
```

PNG files, any size (they are resized). `portrait` is the grid/codex portrait
(514 px). `garb` is the big art shown on the hero select screen (1000 px) —
see `appearance.selectionBackground`. `codex` is the large Visual Codex
illustration (986 × 1414); it falls back to `garb`, then `portrait`. Custom
heroes without art get an empty Codex frame instead of a different hero's
illustration. `portraitSmall` is the round "coin"
portrait (200 px) and also feeds
the three co-op tint variants at `simplePortraitId + 1..3`; `portraitTint*` set
them explicitly (they fall back to `portraitSmall`). `hud` is the small HUD
crest (148 px, glyph without plate) and `emblem` the large round emblem
(286 px, no border). The last three are the ability icons.

`scripts/build-dist.ps1` packs them into one DXT5 atlas and adds it to copies of
`menu/01_common_{h,l}.tpf.dcx` and `.sblytbnd.dcx` (sprites `MENU_MenuIcon_<id>`,
ids `45000 + 10 * (slot - 11) + kind`). Missing files keep the `cloneFrom`
(or `iconHero`) icons. Needs Python with Pillow and WitchyBND in `tools/`.

Custom relic and vessel icons use the root-level `itemIcons` object instead:

```json
"itemIcons": {
  "45900": "assets/item_icons/relic.png",
  "45920": "assets/item_icons/urn.png"
}
```

The ids must be free in the vanilla item-icon space (vanilla goes up to 21897;
`45xxx` is free). The files must be 160x160 PNGs. `build_hero_icons.py` packs
them into `SB_ItemIcon_Mod_0` (`MENU_ItemIcon_<id>`) in the same archives; the
`EquipParamAntique` / `AntiqueStandParam` rows must point `iconId` at those ids.

Custom icon ids follow the vanilla block layout, so the small portrait owns
four consecutive ids (the game asks `simplePortraitId + tint`) and the dim HUD
crest sits at `smallHudIconId + 10` (vanilla: 41130 -> 41140). Each custom hero
therefore owns 20 ids from `45000 + 20 * (slot - 11)`:

| kind | id offset | size | vanilla field |
|---|---|---|---|
| portrait | 0 | 514 | `properPortraitId` |
| small portrait (+ tints) | 1..4 | 200 | `simplePortraitId` |
| skill | 5 | 160 | `characterSkillIconId` |
| ultimate | 6 | 210 | `ultimateArtIconId` |
| passive | 7 | 160 | `passiveAbilityIconId` |
| hud crest | 8 | 148 | `smallHudIconId` |
| emblem | 9 | 286 | — (not referenced yet) |
| dim hud crest | 18 | 148 | derived: `smallHudIconId + 10` (relic screen hero tabs) |

---

## 6. Slots and IDs

Vanilla slots `1–10` are reserved:

| Slot | Hero |
|---|---|
| 1 | Wylder |
| 2 | Guardian |
| 3 | Ironeye |
| 4 | Duchess |
| 5 | Raider |
| 6 | Revenant |
| 7 | Recluse |
| 8 | Executor |
| 9 | Scholar |
| 10 | Undertaker |

Vanilla slots `1–10` are reserved; custom heroes start at `11`.

You do **not** choose a slot. The builder:
1. looks up your `guid` in `registry.json`;
2. reuses the assigned slot if it exists;
3. otherwise assigns the next free slot and writes it to the registry.

All internal param/text IDs are derived from that slot. Never hardcode them in your pack.

Text IDs use `textBase = 900000 + slot * 100`:

| Offset | Text |
|---|---|
| +0 | character name |
| +1 / +2 | character skill title / summary |
| +3 / +4 | ultimate art title / summary |
| +5 / +6 | passive ability title / summary |
| +7 | background description |
| +8 / +9 / +10 | skill / ultimate / passive long description |

For slot 11 the range is `901100..901110`; for slot 12 it is `901200..901210`.

Param rows added when `skills.passive` is set:

| Param | ID | Slot 11 |
|---|---|---|
| `SpEffectParam` (passive marker, shown in the status screen) | `700000 + 1000 * (slot - 1)` | `710000` |
| `EquipParamProtector` (copy of the hero's helm carrying the marker) | `5100000 + 1000 * (slot - 11)` | `5100000` |

HKS addons in `framework/hks/*.lua` check the marker with `env(1116, id)`.

If two packs somehow map to the same slot, the build fails before writing anything.

---

## 7. Testing checklist

- [ ] Game boots offline with the package.
- [ ] Character-select screen shows the new slot.
- [ ] Name and descriptions are correct.
- [ ] Stats match the config.
- [ ] Selecting the hero loads the hub.
- [ ] Starting an expedition works.
- [ ] Save/restart keeps the hero.
- [ ] Removing the mod does not corrupt the save (test on a copy).

Use a separate save file:

```powershell
me3.exe launch -g nightreign --package dist --savefile NR0000_test.sl2
```

---

## 8. Troubleshooting

| Symptom | Likely cause |
|---|---|
| Game crashes on boot | Invalid `regulation.bin`; rebuild with the framework |
| Hero not visible | Slot beyond the 15 visible slots; rebuild with the UI override or check `slot` |
| Name shows as numbers/empty | Missing FMG entry or wrong `characterNameId` |
| Wrong portrait | Portrait IDs ignored or asset missing |
| Stats unchanged | `stats.levels` not applied or invalid |
| Save won't load after removing mod | Custom hero was selected; restore backup |

Always keep a save backup before testing.

---

## 9. Current workflow (Stage 1)

Build **all** hero packs into one shared package:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-dist.ps1
```

This scans `heroes/`, reads `build/registry.json`, assigns slots (starting at
11), and writes `dist/regulation.bin` plus FMG binders for all 15 languages.
It also generates `dist/profile.me3`, `dist/README.md`, and the **5×3 character
select UI override** in `dist/menu/` (requires FFDec, a JRE, and Python; the
build warns and skips the UI override if they are missing).

Build a single pack (still registry-based):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-hero.ps1 `
  -Config heroes\cuervo\hero.json -Out mod\cuervo
```

Verify a package:

```powershell
src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe verify `
  --package dist --heroes heroes --registry build\registry.json
```

Slots are stable: a GUID keeps its slot in `registry.json`; removing one pack
does not shift the others, and a removed slot is not reused.

Stage 1 limitations:

- only the character name, skill/ultimate/passive titles and summaries, and
  background are written to FMG;
- stats are now applied to `HeroStatusParam`, `CharaInitParam` and the hero-select
  grades (Stage 2); skills, armor, weapons and assets are still validated but not
  applied yet (Stages 4, 5, 6);
- portraits and ability icons come from `assets` when present, otherwise from `cloneFrom`.

The old manual `NrRegTool`/`NrParamTool`/`FmgTool` pipeline still works and is
kept for debugging. The Stage 0 baseline (`--slot 11 --name-id 288100`) remains
reproducible with `scripts\build-baseline.ps1`.

---

## 10. Legal and safety

- Own the game and any DLC you port assets from.
- Do not distribute extracted game files.
- Use offline mode only.
- Keep save backups.
- Follow the Nexus/modding community rules for asset reuse.
