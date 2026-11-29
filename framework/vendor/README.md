# Local build dependencies

Use a supported Windows Steam installation of Nightreign and the .NET 10 SDK.
[versions.json](versions.json) records the compatible game and calibration
versions and the SHA-256 of the vanilla regulation.

| Tool | Set-up |
| --- | --- |
| [Smithbox](https://github.com/vawser/Smithbox/releases) | Extract the distribution into `tools/Smithbox`. Keep `Andre.SoulsFormats.dll`, `Andre.Core.dll`, `Andre.Formats.dll`, the native libraries (including `oo2core_9_win64.dll`, `libzstd.dll` and `bhd5_decrypt_rust.dll`), and the `Assets` folder. The build uses the Nightreign paramdefs and archive dictionary from that folder. |
| [JPEXS FFDec](https://github.com/jindrapetrik/jpexs-decompiler/releases) | Extract so `tools/FFDec/ffdec.jar` exists. Put Java on PATH, set `JAVA_HOME`, or place a portable JRE under `tools/jre`. |
| [WitchyBND](https://github.com/ividyon/WitchyBND/releases) | Extract into `tools/WitchyBND` for artwork and UI archives. |
| [Python](https://www.python.org/downloads/) | Put a working `python` on PATH and run `python -m pip install Pillow`. Install `lupa` as well if building HKS scripts. |
| [DSLuaDecompiler](https://github.com/ElaDiDu/DSLuaDecompiler/releases) | For HKS based on vanilla scripts, place `DSLuaDecompiler.exe` in `tools/DSLuaDecompiler`. |
| [Rust](https://rustup.rs/) and [MinGW](https://www.mingw-w64.org/) | For the native plugin build, install the `x86_64-pc-windows-gnu` Rust target and MinGW with `gcc` and `windres`. |
| [Mod Engine 3 v0.13.0](https://github.com/garyttierney/me3/releases/tag/v0.13.0) | Install separately to launch the game and test your package. |

The tools and extracted game data stay in your local workspace. Players
installing finished packages need ME3 and the runtime.
