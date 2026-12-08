# Nightreign Character Framework

Build custom Nightfarers for ELDEN RING NIGHTREIGN. The source repository includes the .NET builder, a sample hero, and the source for the shared ME3 runtime, `hero_select.dll`. The runtime enables additional character slots alongside the ten original Nightfarers and handles custom-hero garb previews and relic rites. Cuervo is a separate mod with its own character package and native plugin.

Version **1.0.2** targets the Windows Steam build **1.03.3** (executable **1.3.3.0**, calibration **1.03.5**) and **Mod Engine 3 v0.13.0**.

## Character creation skill

Copy the entire [`skills/nightreign-character`](skills/nightreign-character) directory into `.agents/skills/` in the character project. In Codex, invoke `$nightreign-character`. In OpenCode, invoke `@nightreign-character` or use the `.opencode/skills/` directory. The skill turns a character idea into a named development plan that can be resumed in later sessions. Share the skill directory as a unit and use it alongside a checkout of this framework.

## Install the runtime

Download `NightreignCharacterMod-1.0.2.zip` from the release page and follow the installation guide in [Russian](framework/install/INSTALL-RU.txt) or [English](framework/install/INSTALL.txt). You also need a built character package. Players installing a prebuilt package only need the game, ME3, the runtime and any requirements listed by the character author.

## Create a Nightfarer

### 1. Set up the build tools

Install the .NET 10 SDK and extract Smithbox into `tools/Smithbox`. Keep the DLLs and asset directories listed in the [build dependency guide](framework/vendor/README.md). For the expanded character menu and artwork, install Python with Pillow, Java, FFDec and WitchyBND. ME3 is a separate download. Rust and MinGW are needed when compiling the shared DLL yourself.

### 2. Create the hero configuration

Run the commands below from the repository root in PowerShell.

```powershell
New-Item -ItemType Directory -Force build/my-heroes/my-hero | Out-Null
Copy-Item heroes/example/hero.json build/my-heroes/my-hero/hero.json
[guid]::NewGuid().ToString()
```

Open the copied `hero.json`, set `guid` to the generated value, choose an `internalName` and a vanilla `cloneFrom` such as `wylder`, and update `locales.en`. Remove sample translations you have yet to replace so those languages fall back to English. Leave `replaceHero` unset to add a slot. Keep the GUID and registry for future builds. Together they keep the slot and generated IDs stable for existing saves.

| What to customize | Where to start |
| --- | --- |
| Name, biography and ability descriptions | `locales.en` and any additional translations |
| Level progression and displayed grades | `stats.levels` at levels 1, 2, 12 and 15, plus `stats.grades`. See the [stat reference](docs/STATS.md). |
| Armor, starting weapon and selection background | `appearance` and `weapon`. Use the appropriate Nightreign parameter row IDs. |
| Portrait, HUD crest, garb and Visual Codex art | `assets`. PNG paths are relative to `hero.json`. See the [field reference](docs/ADDING_A_HERO.md) for art sizes and fallbacks. |
| Relics and vessels | `relicsFrom` chooses a vanilla relic donor and defaults to `cloneFrom`. Define custom rows under `params` and use `itemIcons` for their art. See the [relic reference](docs/RELICS.md). |
| Skills and new behavior | Start with the donor's gameplay. Text fields change what players read. New behavior needs the corresponding parameter rows and, depending on the ability, HKS, animations or native code. |

The [JSON schema](docs/hero.schema.json) describes the full config. Check that custom parameter, text, item and icon IDs are unique across your packs.

### 3. Build and verify

```powershell
$game = 'C:\path\to\ELDEN RING NIGHTREIGN\Game'
.\scripts\build-dist.ps1 -Game $game -Heroes build/my-heroes `
  -Registry build/my-heroes-registry.json -Report build/my-heroes-report.json `
  -Out build/MyHero -NoHks -RequireUi
```

This builds against vanilla game files and runs the package verifier. The output includes `regulation.bin`, `hero_relics.txt` and the generated game asset directories. Use a dedicated output folder because the builder clears it on rebuild. For HKS additions, see the [field reference](docs/ADDING_A_HERO.md).

### 4. Install and test your hero

Install the runtime and copy the built game files into `characters/MyHero` as shown in [INSTALL.txt](framework/install/INSTALL.txt). Use the example profile there so ME3 loads the package and `hero_select.dll` together. Start offline with a separate save, select the hero at Roundtable Hold, and check the preview, equipment, ability behavior and relic rites. Then relaunch and check that the selection persists.

To combine heroes, build their source folders together using one `-Heroes` directory and the existing registry. Use one resulting package in the profile so the heroes share the generated regulation, menu and text files. Merge overlapping changes in scripts, animations or other shared assets before distributing the combined package.

## Build the runtime from source

```powershell
rustup target add x86_64-pc-windows-gnu
.\scripts\build-native.ps1 -Manifest src/NrHeroSelectPlugin/Cargo.toml `
  -Destination build/hero_select.dll
```

The Cargo version is embedded in the DLL's Windows file properties. A [Russian guide](framework/install/ADDING-A-CHARACTER-RU.txt) is also available.

## License

Original project material by Arstotzk is licensed under [Creative Commons Attribution-NonCommercial 4.0 International (CC BY-NC 4.0)](LICENSE). Game assets and other third-party material remain subject to their respective terms.

You can use, adapt, and share the original material in noncommercial mods and modpacks. When sharing, credit Arstotzk, link to this project and the license, and indicate any changes.

If you use the Nightreign Character Framework in a mod or modpack, I'd love to see what you make. Feel free to send me a link on Nexus Mods. Sharing a link is optional.
