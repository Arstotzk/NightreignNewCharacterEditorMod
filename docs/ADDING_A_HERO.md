# Custom Nightfarer configuration reference

Follow the [README](../README.md) to install the dependencies, create a hero from the example, build it and launch it through ME3. Use this reference alongside the [JSON schema](hero.schema.json).

## Configuration

### Top level

| Field | Type | Required | Description |
|---|---|---|---|
| `schemaVersion` | int | yes | Must be `1` |
| `guid` | string | yes | UUID generated once; stable identity |
| `internalName` | string | no | Debug name |
| `cloneFrom` | string | yes | Base hero id (`wylder`, `guardian`, ...) |
| `replaceHero` | string | no | Optional replacement mode for a vanilla hero. Leave unset to add a slot. |
| `locales` | object | yes | Localized strings |
| `stats` | object | no | Level 1/2/12/15 stat presets |
| `appearance` | object | no | Armor, scale |
| `skills` | object | no | Passive / character skill / ultimate |
| `weapon` | object | no | Starting weapon |
| `assets` | object | no | Portrait and icons |

There is no `id` or `slot`. Slots are assigned by the builder and tracked in `registry.json`.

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
the package. Choose a base ID whose six variants are free across your packs.
Cuervo uses `50000`. If you omit the field, the hero keeps the donor's art.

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
passive title/summary. Pair the marker with an HKS addon to implement gameplay.
`skills.disable: true` sets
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
IDs derived from the slot, listed below). Missing files keep the `cloneFrom`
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

### Invasions

The optional `invasion` block adds a night invader and a summon for Everdark
Libra. Set `nightDonor` to an existing `SmallbaseInvationNpcParam` row and
`libraDonor` to a default Libra `CharaInitParam` row (35000, 35100, …, 35900).
The NPC inherits the hero's appearance and loadout and uses the donor's combat
AI. Set `passiveEffect` to the weapon passive's `AttachEffectParam` ID.
`passiveWeight` controls its relative weight in the invader's purple weapon
drop. `name` maps locale codes to night invader names, with English as the
fallback. The Libra summon inherits the donor's name and reward settings.

`twoHandEffect` applies a pack-defined SpEffect to both invasion NPCs and
leaves their left weapon slot empty. An HKS addon can use the effect to request
the weapon's two-handed stance.

`forceNightSpawn` routes every nonempty night invasion roll to this NPC.
Only one hero pack can enable it in a build. Remove it after testing.

For More Map Variations, pass its `mod` folder as `--mod-base` so the builder
uses the mod's regulation, message binders and common events. Deploy the generated
`event` folder with the regulation and messages.

## Slots and IDs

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

An HKS addon can check the marker with `env(1116, id)`.

If two packs somehow map to the same slot, the build fails before writing anything.

---

## Testing checklist

- [ ] Game boots offline with the package.
- [ ] Character-select screen shows the new slot.
- [ ] Name and descriptions are correct.
- [ ] Stats match the config.
- [ ] Selecting the hero loads the hub.
- [ ] Starting an expedition works.
- [ ] Save/restart keeps the hero.
- [ ] Removing the mod does not corrupt the save (test on a copy).

Use the offline ME3 profile and dedicated save from the [installation guide](../framework/install/INSTALL.txt).

---

## Troubleshooting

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

## Add HKS behavior

Keep your additions in a separate folder. Run this after the build in the README. Install DSLuaDecompiler and Python's `lupa` package first.

```powershell
.\scripts\build-hks.ps1 -Game $game -Out build/MyHero -Addons build/my-heroes/my-hero/hks
```

Check the new behavior and save/reload in-game. If another mod changes the
player HKS or the same animation binders, merge and test the shared assets together.

## Legal and safety

- Own the game and any DLC you port assets from.
- Do not distribute extracted game files.
- Use offline mode only.
- Keep save backups.
- Follow the Nexus/modding community rules for asset reuse.
