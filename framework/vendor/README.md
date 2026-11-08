# framework/vendor

Version and data files used by the builder.

## Tracked here

- `versions.json` — supported game/calibration versions and the SHA-256 of the
  vanilla `regulation.bin` this framework was validated against.

## Optional local copies (not tracked)

The builder looks for these in `framework/vendor/` first, then falls back to
`tools/Smithbox/`:

- `paramdefs/` — Smithbox `Assets/PARAM/NR/Defs/*.xml`.
- `NR-File-Dictionary.json` — Smithbox `Assets/File Dictionaries/NR-File-Dictionary.json`.
- `oo2core_9_win64.dll` — required to read/write `DCX_KRAK` message binders.
  The builder copies it next to its executable automatically when found.

Populate them for a standalone framework release:

```powershell
New-Item -ItemType Directory -Force framework\vendor\paramdefs | Out-Null
Copy-Item tools\Smithbox\Assets\PARAM\NR\Defs\*.xml framework\vendor\paramdefs\
Copy-Item 'tools\Smithbox\Assets\File Dictionaries\NR-File-Dictionary.json' framework\vendor\
Copy-Item tools\Smithbox\oo2core_9_win64.dll framework\vendor\
```

Do not commit extracted game data. `paramdefs` and the dictionary are tool data;
`oo2core` is a third-party runtime and is only copied locally.
