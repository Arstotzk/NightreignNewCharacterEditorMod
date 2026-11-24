#!/usr/bin/env python3
"""Prepare Cuervo's custom relic and urn icons for the menu item atlas.

Source art lives in character_art/11_cuervo:
  * relics/*.png  - one generated square illustration per relic;
  * urns/<sheet>.png - a 3x2 sheet with six urn variants.

Output is 160x160 (the size the game uses for MENU_ItemIcon sprites), with a
transparent background and the same safe margin as the vanilla relic icons.
The same files are copied into heroes/cuervo/assets/item_icons so the builder
can pack them into SB_ItemIcon_Mod_0.

usage: python scripts/prepare_cuervo_item_icons.py
"""
from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / 'character_art' / '11_cuervo'
MOD_ASSETS = ROOT / 'heroes' / 'cuervo' / 'assets' / 'item_icons'
SIDE = 160
MARGIN = 10

# One source relic per output file; the id in the name is EquipParamAntique id.
RELICS = {
    'relic_1991_second_wind.png': 'Второе дыхание.png',
    'relic_1992_ravens_leap.png': 'Прыжок ворона.png',
    'relic_1993_full_breath.png': 'Полное дыхание.png',
    'relic_1995_mist_verdict.png': 'Туманный приговор.png',
    'relic_1996_frost_whirlwind.png': 'Морозный вихрь.png',
    'relic_1997_storm_wing.png': 'Крыло бури.png',
}

# Cropped cells from the 3x2 urn sheet.  The user chose cells 1, 4, 5 and 6;
# related vessel types reuse the same art:
#   1 -> basic urn / sealed urn
#   4 -> basic goblet / decrepit goblet
#   5 -> chalice / crimson goblet
#   6 -> soot-covered urn / forgotten goblet
URN_SHEET = 'Готические урны с вороньими мотивами.png'
URNS = {
    'urn_2007_cuervo_urn.png': 1,
    'urn_20000_cuervo_goblet.png': 4,
    'urn_20001_cuervo_chalice.png': 5,
    'urn_20002_cuervo_soot_covered_urn.png': 6,
    'urn_20003_cuervo_sealed_urn.png': 1,
    'urn_20004_cuervo_decrepit_goblet.png': 4,
    'urn_20005_cuervo_forgotten_goblet.png': 6,
    'urn_20006_cuervo_crimson_goblet.png': 5,
}


def fit_icon(image: Image.Image, margin: int = MARGIN, threshold: int = 0,
             pad: int = 0) -> Image.Image:
    """Crop transparent padding and center the visible artwork in a 160x160 icon.

    The urn sheet has faint alpha haze at the cell edges.  Ignoring alpha below
    ``threshold`` finds the actual vessel instead of that haze; ``pad`` pixels
    of the soft edge are then kept around the bounding box.
    """
    image = image.convert('RGBA')
    alpha = image.getchannel('A')
    mask = alpha.point(lambda value: 255 if value >= threshold else 0)
    bounds = mask.getbbox() if threshold else alpha.getbbox()
    if bounds is None:
        raise ValueError('source image is fully transparent')
    if pad:
        x0, y0, x1, y1 = bounds
        bounds = (max(0, x0 - pad), max(0, y0 - pad),
                  min(image.width, x1 + pad), min(image.height, y1 + pad))
    art = image.crop(bounds)
    limit = SIDE - 2 * margin
    scale = min(limit / art.width, limit / art.height)
    size = (max(1, round(art.width * scale)), max(1, round(art.height * scale)))
    art = art.resize(size, Image.LANCZOS)
    icon = Image.new('RGBA', (SIDE, SIDE), (0, 0, 0, 0))
    icon.alpha_composite(art, ((SIDE - art.width) // 2, (SIDE - art.height) // 2))
    return icon


def save(icon: Image.Image, rel: Path) -> None:
    for root in (SOURCE, MOD_ASSETS):
        target = root / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        icon.save(target)
    print(f'  {rel} -> {SIDE}x{SIDE}')


def main() -> None:
    relic_dir = SOURCE / 'relics'
    urn_dir = SOURCE / 'urns'
    if not relic_dir.is_dir() or not urn_dir.is_dir():
        sys.exit(f'source folders not found under {SOURCE}')

    for output, source in RELICS.items():
        path = relic_dir / source
        if not path.is_file():
            sys.exit(f'relic source missing: {path}')
        with Image.open(path) as image:
            save(fit_icon(image), Path('relics') / output)

    sheet_path = urn_dir / URN_SHEET
    if not sheet_path.is_file():
        sys.exit(f'urn sheet missing: {sheet_path}')
    with Image.open(sheet_path) as sheet:
        sheet = sheet.convert('RGBA')
        cell_w, cell_h = sheet.width // 3, sheet.height // 2
        for output, cell in URNS.items():
            row, col = divmod(cell - 1, 3)
            crop = sheet.crop((col * cell_w, row * cell_h, (col + 1) * cell_w, (row + 1) * cell_h))
            save(fit_icon(crop, threshold=32, pad=8), Path('urns') / output)

    print(f'done -> {SOURCE} and {MOD_ASSETS}')


if __name__ == '__main__':
    main()
