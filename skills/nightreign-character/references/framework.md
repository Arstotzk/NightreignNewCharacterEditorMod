# Framework workflow

The reference setup is Nightreign Character Framework 1.0.0, Windows Steam Nightreign 1.03.3, executable 1.3.3.0, calibration 1.03.5, and ME3 0.13.0. Verify the installed combination against the README in your checkout. The skill's stat snapshot uses this game version.

Start with the framework's `README.md`, `heroes/example/hero.json`, `docs/hero.schema.json`, `docs/ADDING_A_HERO.md`, and `framework/install/INSTALL.txt`. `agent.md` and older plans document experiments. Use the build entry points and source for the version you have checked out. Cuervo is an optional companion project with `heroes/cuervo/hero.json` and `scripts/build-play-mod.ps1`. The baseline build can run independently.

## Vanilla baseline

1. Start the pack from `heroes/example/hero.json`. Set a stable `guid` and `internalName`, a vanilla `cloneFrom`, and at least `locales.en`. Remove unused template translations so English fallback works. Leave `replaceHero` unset. Keep the GUID and registry stable so the builder reuses the assigned slot. Check custom parameter rows, text IDs, and assets for collisions.
2. Follow the current README and run `scripts/build-dist.ps1` with the hero pack directory, `-Registry`, `-Report`, the game path, and a dedicated generated `-Out` directory. The builder clears that directory. Use `-NoHks -RequireUi` for the baseline without add-ons. Build only the new hero pack when testing it in isolation.
3. Test with a separate offline ME3 profile that loads the candidate package and shared `hero_select.dll`. Check the character's grid entry, confirm the selection, verify the active character in the Roundtable Hold, and check persistence after restarting. If selection fails, inspect the resolved paths and check that the files are current. With framework 1.0.0, look for a new `hero-select: hook installed` entry in `%TEMP%\nr_hero_select_plugin.log` after launching the intended profile.

## Abilities and compatibility

- Start with working vanilla effects and animations. The `locales` fields control names and descriptions. Parameter rows, HKS, and native code implement behavior. For HKS, use `scripts/build-hks.ps1` and a separate add-ons directory. Keep additional character DLLs in the character project and extend the shared framework when the requirement applies to other characters.
- For each ability, identify the actual game events, activation and exit conditions, state reset, and interaction with the donor. For imported movement, trace HKS, the behavior graph, the animation clip and TAE, then physics or hitbox behavior. Confirm that the engine actually plays the clip. If movement disappears between frames, compare the state, position, and velocity after the transition, and check charge consumption and return of player control.
- For custom relics and garbs, consult the current `docs/RELICS.md` and `docs/ADDING_A_HERO.md`. When cloning an effect, inspect inherited icons, text, stacks, effect category, and shop flags. Verify the effect during its intended game event, in the shop, after changing equipment, and on the original donor where relevant.
- For several hero packs, build them together with one registry. For MMV, MoreWeapons, or other mods, check each overlapping asset, including regulation, FMG, menus, HKS, behavior graphs, and animations. Test the standalone baseline and the merged build separately. For co-op, verify profile versions and package contents, use separate test saves, and test the new character as both host and guest on two clients.
