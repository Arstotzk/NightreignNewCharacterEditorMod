# Hero-select me3 plugin

Makes custom heroes (`heroId >= 11`) selectable in the Roundtable Hold
"Character select" menu. All 10 vanilla heroes stay selectable and unchanged.

> **Status:** verified in game 2026-11-11 (Nightreign 1.03.3) on the test save
> `NR0000_hero_test.sl2`. Offline only.

## Root cause

When `F` is pressed, the dialog queues a "change hero" task (`0x7fb130`)
carrying the selected `heroId`. The task maps `heroId` to a
`CharaInitParam` row with a lookup in a `std::map<u8 heroId, i32 charaInitId>`
(`0x1e55c0`). The map only contains the 10 vanilla heroes (the value includes
the hero's selected garb, e.g. Revenant → `50560`). For `heroId 11` the
lookup returns `-1`, and the task silently skips the change. The same lookup
feeds the menu preview, which is why the custom row's 3D preview was empty.

The game does **not** add a new key to that map when the custom hero is
selected, so the hook has to stay active.

## What it does

Character selection uses a detour on `0x1e55c0`. If the original lookup fails and
`11 <= heroId <= 31`, it returns `50000 + 100 * (heroId - 1)`, which is the
player `CharaInitParam` row NrHeroBuilder writes for that slot
(`heroId 11 → 51000`). Vanilla lookups are passed through unchanged.

Before hooking, the plugin checks the first 15 bytes of the function. If the
game was updated and the bytes differ, the hook is **not** installed and the
reason is logged.

No config file. Log: `%TEMP%\nr_hero_select_plugin.log`.

### Change Garb without outfits

For a custom hero with an empty garb list, the `AvatarCustomizeDialog` factory
(`0x949210`) can skip preview initialization. Its first update then indexes two
preview buffers with an uninitialized index (crash at `0x9daa9d`). The plugin
calls the normal preview initializer (`0x9da810`) if the dialog opens on a
custom hero without a selected outfit. It uses that hero's menu pose and the
currently equipped model, leaves the outfit list empty, and does not modify
vanilla heroes, equipment or saves. The hook and native calls are guarded by
version-specific byte signatures.

## Verified behaviour

| Check | Result |
|---|---|
| Custom row preview | model is shown |
| `F` on custom row | hero changes; the "current" marker moves to the custom row |
| Stats in hub | from the custom `CharaInitParam` (Cuervo: HP 220 / FP 65 / Stamina 60) |
| Back to Wylder | vanilla Wylder (HP 180 / FP 65 / Stamina 54, own passive/skills) |
| Restart | custom hero is still current after a restart (even without the plugin) |
| Vanilla `NR0000.sl2` | unchanged (hash compared) |

Notes:

- Press `F` after the preview has loaded (about 2 s after moving the cursor).
  An early press was ignored once in testing.
- Without the plugin a save whose current hero is `heroId 11` still loads,
  but the custom row cannot be selected again.

## Build

Requirements:

- Rust with the **GNU** Windows toolchain:
  `rustup default stable-x86_64-pc-windows-gnu`
- MinGW gcc (needed by `retour`):
  `winget install -e --id BrechtSanders.WinLibs.POSIX.UCRT`

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-hero-plugin.ps1
```

The script copies the DLL to `dist_plugin/natives/hero_select.dll` and makes
sure `dist_plugin/profile.me3` has the native entry and the separate save.

Unit check: `cargo test --release --manifest-path src\NrHeroSelectPlugin\Cargo.toml`.

## Run

```powershell
tools\me3\bin\me3.exe launch -p dist_plugin\profile.me3
```

The profile uses `savefile = "NR0000_hero_test.sl2"`, so vanilla progress in
`NR0000.sl2` is not touched.

## Not solved yet

- Expedition (run) not tested.
- Model, animations and skills are whatever the custom `CharaInitParam` /
  ability weapons point to (currently a Wylder clone).
- Relic Rites: solved 2026-11-15 by aliasing the heroId of the relic-data
  methods to a vanilla donor (`relicsFrom` in hero.json, `hero_relics.txt`,
  see HOOKS_REFERENCE §6.1). History of the crash:
  Relic Rites crashed when the current hero was `heroId 11` (2026-11-14):
  `_purecall` at `0x26953f8` (abort `0x81d7c3`) from `0x1efb80`, called by
  `AntiqueStatusViewParts` (`0x934f80` -> `0x9c5320` -> `[rax+0x10]`) on an
  empty `CS::MenuViewItem`, i.e. the hero has no equipped chalice. The custom hero's
  tab has no slots and its "change chalice" list is empty, even with an
  `AntiqueStandParam` row `heroType 11, unlockFlag 0` (row 11000 is in the
  regulation). Universal chalices are missing from that list too, so the list is
  filtered in code or in per-hero save data, not by `heroType` alone. Needs a hook.

## RVAs (Nightreign 1.03.3)

| Symbol | RVA |
|---|---|
| `HeroCharaInitMap::find(map, heroId) -> i32` (hooked) | `0x1e55c0` |
| change-hero task (reads `heroId` at `task+8`) | `0x7fb130` |
| `ApplyCharaInit(player, charaInitId)` | `0x202aa0` |
| `CharaInitById(out, id)` | `0xe88090` |
