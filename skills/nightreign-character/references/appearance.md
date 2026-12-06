# Appearance options

## Vanilla Nightreign appearance

Choose a vanilla donor. Keep a working package after verifying the separate slot in-game. Record which parts and body type produce the silhouette and which armor rows determine damage negation and status resistance. Check the portrait, Visual Codex artwork, and in-game model on their respective screens.

## Elden Ring armor

Confirm the set, individual pieces, body variant, and access to a lawful local copy of the game or DLC. For a new port, test one piece before assembling the rest. Follow the package's current conventions or check the builder source. `appearance.armor` selects `EquipParamProtector` rows, `appearance.models` assigns model IDs per piece, `assets/parts/` supplies the files, and `appearance.bodyFrom` selects the body donor. Check for file name and ID collisions. Keep extracted game files local.

Cuervo combines a Wylder body with Raptor and Thiollier pieces and separately selected base armor rows. See its `hero.json` and, for faces and seams, `scripts/import-cuervo-face.ps1`. The import procedure depends on the asset. Changing armor rows changes resistances even when the geometry looks the same. Check `docs/RESISTANCES.md` in the framework.

Inspect each piece up close and in motion. Check the face and eyes, neck, back of the hood, hands and cuffs, missing body parts, and clipping. Check materials under different lighting, then verify the character in selection, at the Roundtable Hold, and in combat. If hands or legs disappear, examine the mesh, body-part visibility masks, bone weights, and materials individually.

## Custom model

Integrate a prepared model from an agreed source. Use the developer's own work, commissioned work, or a model whose creator has granted permission to use it in the mod. Gather the geometry, textures, materials, and rig, or plan time for skeletal adaptation and skin weights. Confirm the source format, parts, and expected fidelity. Achieving the game's level of detail takes dedicated art work. Check deformation during walking, jumping, and attacks, along with equipment seams, visibility, and materials. While the model source is pending, keep that stage open and continue work on the playable appearance.
