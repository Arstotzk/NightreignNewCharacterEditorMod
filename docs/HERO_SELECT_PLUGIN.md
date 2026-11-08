# Hero-select me3 plugin

Runtime workaround for the 11th hero slot. It keeps all 10 vanilla heroes and
makes the custom row selectable by resolving it as a vanilla **carrier**
(Wylder, heroId 1) while swapping the carrier's param rows with the custom
hero's rows.

> **Status: experimental.** Test on a save copy. The plugin is version-specific
> (Nightreign 1.03.3) and patches game memory at runtime.
>
> Current test results, known issues and the improvement plan are in
> [`HERO_SELECT_PLUGIN_PLAN.md`](HERO_SELECT_PLUGIN_PLAN.md).

## What it does

- `HeroMenuParam` 2010 (`charaInitParamId`) is redirected at runtime from
  `51000` to `50000`, so the selection manager sees a valid `heroId = 1`.
- When the custom row is selected, the plugin swaps these rows in memory:
  - `HeroParam` 11 → 1;
  - `CharaInitParam` 51000 → 50000 and 31000 → 30000 (with `heroId = 1`);
  - `HeroStatusParam` 110000..110003 → 10000..10003.
- When the original Wylder row is selected, the original rows are restored.
- Data changes are runtime-only; `regulation.bin` is not modified.

## Build

Requirements:

- Rust with the **GNU** Windows toolchain:
  `rustup default stable-x86_64-pc-windows-gnu`
- MinGW gcc (needed by `retour`):
  `winget install -e --id BrechtSanders.WinLibs.POSIX.UCRT`

Build and deploy:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-hero-plugin.ps1
```

The script copies the DLL to `dist_plugin/natives/hero_select.dll` and ensures
`dist_plugin/profile.me3` contains the native entry.

## Run

```powershell
tools\me3\bin\me3.exe launch -p dist_plugin\profile.me3
```

The profile uses a separate save:

```toml
savefile = "NR0000_hero_test.sl2"
```

On the first launch me3 copies the existing base save to that name. The vanilla
`NR0000.sl2` is then not used by the mod profile, so vanilla progress stays
separate.

Then open **Выбор персонажа**. The custom row resolves as a second Wylder-like
row and should be the second entry (index 1). Hover it: the panel should show
**Куэрво** and the custom passive/skill/ultimate. Press `F`.

The plugin log is written to:

```text
%TEMP%\nr_hero_select_plugin.log
```

## If the custom row is at a different index

The UI sorts the patched row next to Wylder. If the order changes (more custom
packs, different pack order), create:

```text
%TEMP%\nr_hero_select_plugin.cfg
```

with:

```ini
custom_index=2
```

and relaunch the game. `custom_index` is the 0-based position of the custom row
in the character-select grid/list.

## Current limitations

- The custom hero uses Wylder's slot inside the mod save (`NR0000_hero_test.sl2`)
  because the engine keys saves by `heroId`. The vanilla `NR0000.sl2` stays
  separate when the profile's `savefile` is set; still keep a backup.
- Only one custom row is handled: `HeroMenuParam` 2010 / `HeroParam` 11 /
  `CharaInitParam` 50000..51000 / `HeroStatusParam` 110000..110003.
- Model, weapon and icons are still Wylder's (the pack is a Wylder clone).
- Game updates change RVAs; re-check them before use.
- Offline only.

## RVAs used (Nightreign 1.03.3)

| Symbol | RVA |
|---|---|
| `GetParam` | `0xe9e680` |
| `HeroMenuParam` entry accessor | `0xe77ae0` |
| `HeroSelectDialog` update | `0x9d8190` |
| param manager global | `0x3c28880` |
| `CharaInitParam.heroId` getter | `0xe87df0` (reference only) |

Param IDs: `CharaInitParam=0x18`, `HeroStatusParam=0x19`,
`HeroMenuParam=0xd1`, `HeroParam=0xda`.

Row sizes: `HeroParam=0xb0`, `CharaInitParam=0x140`,
`HeroStatusParam=0x1c`. `heroId` offset in `CharaInitParam`: `0xde`.
