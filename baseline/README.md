# Stage 0 baseline

This folder records the known-good MVP result: **hero slot 11 (Cuervo)** with a
unique **EN/RU name**, cloned from Wylder.

The actual built package is not committed (game-derived binaries live in
`mod/`, which is gitignored). Rebuild it with:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-baseline.ps1
```

The script:

1. builds `NrHeroBuilder`;
2. reads `heroes/cuervo/hero.json`;
3. builds `mod/baseline/regulation.bin` and
   `mod/baseline/msg/{engus,rusru}/menu_dlc01.msgbnd.dcx`;
4. verifies all hero rows and the name entries;
5. writes `baseline/manifest.json` with sizes and SHA-256 hashes.

## What "baseline" proves

- `regulation.bin` is built from a clean vanilla copy via `SFUtil`
  (AES + DCX_ZSTD), not WitchyBND.
- The generated param rows are byte-identical to the earlier manually built
  `mod/hero11name` package.
- The name FMG entries are present in both `CL_MenuText.fmg` and
  `CL_MenuText_dlc01.fmg` for `engus` and `rusru`.

## Notes

- `regulation.bin` hashes can differ between builds because SFUtil's encrypted
  container is not guaranteed to be byte-stable; compare extracted params, not
  the container hash. `NrHeroBuilder verify` checks the meaningful content.
- The baseline still uses name ID `288100`. Stage 1 switches to the reserved
  `textBase = 900000 + slot * 100`.
- Stats, skills, armor, weapons and assets are intentionally not applied in
  Stage 0; the config values are validated and reported as warnings.
