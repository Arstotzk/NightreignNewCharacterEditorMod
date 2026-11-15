#!/usr/bin/env python3
"""Extract all vanilla Nightfarer images from Elden Ring: Nightreign into a folder tree.

Collected per hero (heroId 1..10):
  * garb/  - six "change garb" illustrations, 1000x1000 (BC7 inside a per-hero TPF)
             MENU_Character_<49000 + 100*(heroId-1)> + 0/10/20/30/50/60
  * icons/ - menu sprites from the 01_common / 21_common_dlc01 atlases:
             proper portrait 514, simple portrait 200 (+ blue/green/red tints),
             emblem 286, player emblem 148, dim player emblem 148,
             character-skill icon 160, ultimate-art icon 210, passive icon 160

Sources (loose menu assets in data0.bhd, unpacked through WitchyBND + NrArchiveTool):
  00_solo_h.tpfbhd        -> MENU_Character_49*.tpf.dcx (heroes 1..8)
  20_solo_dlc01_h.tpfbhd  -> MENU_Character_49*.tpf.dcx (heroes 9..10, DLC)
  01_common_h.tpf.dcx     -> SB_MenuIcon_*.dds atlases (DXT5)
  01_common_h.sblytbnd.dcx-> SB_MenuIcon_*.layout sprite tables
  21_common_dlc01_h.*     -> same for the DLC heroes

usage:
  python scripts/extract_character_art.py
  python scripts/extract_character_art.py --out D:\\nightreign_art --game "C:\\...\\Game"
"""
from __future__ import annotations

import argparse
import datetime
import json
import os
import re
import subprocess
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
WITCHY = ROOT / 'tools' / 'WitchyBND' / 'WitchyBND.exe'
ARCHIVE_TOOL = ROOT / 'src' / 'NrArchiveTool' / 'bin' / 'Release' / 'net10.0' / 'NrArchiveTool.exe'
MENU_CACHE = ROOT / 'research' / 'menu_arch' / 'menu'
DEFAULT_OUT = ROOT / 'character_art'
GAME_VERSION = '1.03.3.0'

HEROES = [
    (1, 'wylder'),
    (2, 'guardian'),
    (3, 'ironeye'),
    (4, 'duchess'),
    (5, 'raider'),
    (6, 'revenant'),
    (7, 'recluse'),
    (8, 'executor'),
    (9, 'scholar'),
    (10, 'undertaker'),
]

# (file stem, sprite id for heroId 1, id step per hero, sub-variants)
SPRITES = [
    ('portrait', 41000, 10, ('',)),
    ('portrait_simple', 41600, 10, ('normal', 'blue', 'green', 'red')),
    ('emblem', 41120, 1, ('',)),
    ('emblem_player', 41130, 1, ('',)),
    ('emblem_player_dim', 41140, 1, ('',)),
    ('icon_skill', 41150, 1, ('',)),
    ('icon_ultimate', 41200, 1, ('',)),
    ('icon_passive', 41850, 1, ('',)),
]

GARB_SUFFIXES = (0, 10, 20, 30, 50, 60)

BASE_FILES = [
    '00_solo_h.tpfbhd',
    '00_solo_h.tpfbdt',
    '01_common_h.tpf.dcx',
    '01_common_h.sblytbnd.dcx',
]
DLC_FILES = [
    '20_solo_dlc01_h.tpfbhd',
    '20_solo_dlc01_h.tpfbdt',
    '21_common_dlc01_h.tpf.dcx',
    '21_common_dlc01_h.sblytbnd.dcx',
]

SUBTEX = re.compile(
    r'name="MENU_MenuIcon_(\d+)\.png"\s+x="(\d+)"\s+width="(\d+)"\s+y="(\d+)"\s+height="(\d+)"')


def run(*args) -> None:
    result = subprocess.run([str(a) for a in args], capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit(f'failed: {" ".join(str(a) for a in args)}\n{result.stdout}\n{result.stderr}')


def find_game(explicit: str | None) -> Path:
    candidates = []
    if explicit:
        candidates.append(Path(explicit))
    if os.environ.get('NIGHTREIGN_GAME_DIR'):
        candidates.append(Path(os.environ['NIGHTREIGN_GAME_DIR']))
    candidates.append(Path(r'C:\Program Files (x86)\Steam\steamapps\common\ELDEN RING NIGHTREIGN\Game'))
    for path in candidates:
        if (path / 'data0.bhd').is_file():
            return path
    sys.exit('game folder with data0.bhd not found; pass --game or set NIGHTREIGN_GAME_DIR')


def ensure_menu_file(name: str, game: Path) -> Path:
    """Copy /menu/<name> out of data0 into the shared research/menu_arch cache."""
    dst = MENU_CACHE / name
    if dst.is_file() and dst.stat().st_size > 0:
        return dst
    MENU_CACHE.mkdir(parents=True, exist_ok=True)
    print(f'extract /menu/{name}')
    run(ARCHIVE_TOOL, 'extract', game / 'data0.bhd', game / 'data0.bdt',
        MENU_CACHE.parent, f'/menu/{name}')
    if not dst.is_file() or dst.stat().st_size == 0:
        sys.exit(f'extraction produced no data for /menu/{name}')
    return dst


def unpack(path: Path) -> Path:
    """Unpack one TPF/BND/TPFBHD with WitchyBND; returns the output folder."""
    out = path.parent / path.name.replace('.', '-')
    if out.is_dir():
        return out
    run(WITCHY, '--passive', path)
    if not out.is_dir():
        sys.exit(f'WitchyBND produced no folder for {path}')
    return out


def sprite_table(layout_dir: Path) -> dict[int, tuple[str, int, int, int, int]]:
    """sprite id -> (atlas stem, x, y, width, height)."""
    table: dict[int, tuple[str, int, int, int, int]] = {}
    for layout in sorted(layout_dir.glob('*.layout')):
        text = layout.read_text(encoding='utf-8-sig', errors='ignore')
        for match in SUBTEX.finditer(text):
            sid = int(match.group(1))
            x, w, y, h = (int(match.group(i)) for i in (2, 3, 4, 5))
            table[sid] = (layout.stem, x, y, w, h)
    return table


class AtlasCache:
    def __init__(self, tpf_dir: Path):
        self.tpf_dir = tpf_dir
        self._images: dict[str, Image.Image] = {}

    def crop(self, stem: str, box: tuple[int, int, int, int]) -> Image.Image:
        if stem not in self._images:
            dds = self.tpf_dir / f'{stem}.dds'
            if not dds.is_file():
                sys.exit(f'atlas {dds.name} not found in {self.tpf_dir}')
            self._images[stem] = Image.open(dds).convert('RGBA')
        x, y, w, h = box
        return self._images[stem].crop((x, y, x + w, y + h))


def save_png(image: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    image.save(path)


def overview(hero_folders: list[Path], out: Path) -> None:
    """Small contact sheet: portrait + emblem for every hero."""
    cell = 220
    sheet = Image.new('RGBA', (cell * len(hero_folders), cell * 2), (24, 24, 24, 255))
    for column, folder in enumerate(hero_folders):
        picks = [
            sorted(folder.glob('icons/portrait_[0-9]*.png')),
            sorted(folder.glob('icons/emblem_[0-9]*.png')),
        ]
        for row, files in enumerate(picks):
            if not files:
                continue
            image = Image.open(files[0]).convert('RGBA')
            image.thumbnail((cell - 8, cell - 8), Image.LANCZOS)
            sheet.alpha_composite(image, (column * cell + 4, row * cell + 4))
    sheet.convert('RGB').save(out / '_heroes_overview.png')


def write_readme(out: Path, index: dict) -> None:
    rows = '\n'.join(
        f'| `{file}` | {sid} + {step}·(heroId−1) | {size} | {note} |'
        for name, sid, step, _variants, size, note, file in SPRITES_DOC
    )
    heroes = '\n'.join(
        f'| {hero["id"]} | {hero["name"]} | `{hero["folder"]}/` |' for hero in index['heroes'])
    text = f"""# Картинки персонажей Nightreign

Извлечено из игры **Elden Ring: Nightreign {GAME_VERSION}** скриптом
`scripts/extract_character_art.py`. Все 10 ванильных Nightfarer'ов.

Чтобы пересобрать/обновить: `python scripts/extract_character_art.py`.

## Структура

```
character_art/
  _heroes_overview.png          обзор всех героев (портрет + эмблема)
  index.json                    ID спрайтов и имена файлов
  README.md                     этот файл
  01_wylder/
    garb/
      garb_01_49000.png         6 иллюстраций «смены одежды», 1000x1000
      ...                       (49000/49010/49020/49030/49050/49060)
    icons/
      portrait_41000.png        514x514  портрет в выборе героя / кодексе
      portrait_simple_41600_normal.png   200x200  эмблема-портрет
      portrait_simple_41600_blue.png     200x200  они же в цветах кооп-игроков
      portrait_simple_41600_green.png
      portrait_simple_41600_red.png
      emblem_41120.png          286x286  круглая эмблема героя
      emblem_player_41130.png   148x148  эмблема игрока (smallHudIconId)
      emblem_player_dim_41140.png 148x148 та же, приглушённая
      icon_skill_41150.png      160x160  иконка навыка (characterSkillIconId)
      icon_ultimate_41200.png   210x210  иконка ульты (ultimateArtIconId)
      icon_passive_41850.png    160x160  иконка пассивки (passiveAbilityIconId)
  02_guardian/
  ...
```

| Герой | heroId | Папка |
|---|---|---|
{heroes}

## Виды картинок и ID

| Файл | ID спрайта | Размер | Назначение |
|---|---|---|---|
{rows}
| `garb/garb_NN_<id>.png` | `49000 + 100·(heroId−1) + (0,10,20,30,50,60)` | 1000x1000 | иллюстрации смены одежды (6 на героя) |

Все размеры — как в оригинале; PNG сохранены с альфа-каналом.

## Как это устроено в игре

* **Иконки** — атласы `menu/01_common_h.tpf.dcx` → `SB_MenuIcon_0/1.dds`
  (DXT5) плюс таблица координат `menu/01_common_h.sblytbnd.dcx` →
  `SB_MenuIcon_*.layout`. Имя спрайта — `MENU_MenuIcon_<id>.png`.
  DLC-герои 9/10 лежат в `21_common_dlc01_h` (`SB_MenuIcon_DLC01_0`).
  Для новых героев проект уже добавляет свой атлас `SB_MenuIcon_Mod_0`
  (`scripts/build_hero_icons.py`, ID 45000+10·(slot−11)).
* **Иллюстрации одежды** — по одному TPF на героя:
  `menu/00_solo_h.tpfbhd` → `MENU_Character_<49000+100·(heroId−1)+suffix>.tpf.dcx`
  (для DLC — `20_solo_dlc01_h.tpfbhd`). Внутри один DDS 1000x1000,
  BC7 (DXGI 98), TPF сжат DCX_KRAK. Порядок суффиксов: 00/10/20/30/50/60.
* Те же ассеты в пониженном разрешении лежат в `*_l`-архивах
  (`01_common_l`, `00_solo_l`, `21_common_dlc01_l`); здесь только `_h`.

## Для нового персонажа (слот 11)

* Иконки: свой атлас + ID `45000+` (уже поддержано в `build_hero_icons.py`);
  раскладку и размеры берите из таблицы выше.
* Иллюстрации одежды: по формуле это `MENU_Character_50000..50060`
  (slot 11 → `49000 + 100·10`). Проверено только для ванильных героев;
  для 11-го слота загрузка этих TPF ещё не подтверждена.
"""
    (out / 'README.md').write_text(text, encoding='utf-8')


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument('--out', default=str(DEFAULT_OUT), help='output folder (default: character_art/)')
    parser.add_argument('--game', help='game folder with data0.bhd')
    parser.add_argument('--force', action='store_true', help='overwrite existing output files')
    args = parser.parse_args()

    game = find_game(args.game)
    out = Path(args.out).resolve()
    if out.exists() and any(out.iterdir()) and not args.force:
        sys.exit(f'{out} is not empty; pass --force to overwrite')
    out.mkdir(parents=True, exist_ok=True)

    print('menu sources:')
    for name in BASE_FILES + DLC_FILES:
        ensure_menu_file(name, game)

    base_solo = unpack(MENU_CACHE / '00_solo_h.tpfbhd')
    dlc_solo = unpack(MENU_CACHE / '20_solo_dlc01_h.tpfbhd')
    base_icons = unpack(MENU_CACHE / '01_common_h.tpf.dcx')
    base_layout = unpack(MENU_CACHE / '01_common_h.sblytbnd.dcx')
    dlc_icons = unpack(MENU_CACHE / '21_common_dlc01_h.tpf.dcx')
    dlc_layout = unpack(MENU_CACHE / '21_common_dlc01_h.sblytbnd.dcx')

    sprites = sprite_table(base_layout)
    sprites.update(sprite_table(dlc_layout))
    atlases = {
        'base': AtlasCache(base_icons),
        'dlc': AtlasCache(dlc_icons),
    }

    hero_folders: list[Path] = []
    index_heroes = []
    for hero_id, hero_name in HEROES:
        folder = out / f'{hero_id:02d}_{hero_name}'
        hero_folders.append(folder)
        files: dict[str, str] = {}
        sprite_ids: dict[str, int] = {}

        for name, base, step, variants in SPRITES:
            for variant_index, variant in enumerate(variants):
                sid = base + step * (hero_id - 1) + variant_index
                if sid not in sprites:
                    print(f'  ! {hero_name}: sprite {sid} ({name}) missing')
                    continue
                stem, *box = sprites[sid]
                cache = atlases['dlc' if stem.endswith('DLC01_0') else 'base']
                suffix = f'_{variant}' if variant else ''
                rel = f'icons/{name}_{sid}{suffix}.png'
                save_png(cache.crop(stem, tuple(box)), folder / rel)
                files[rel] = sid
                if variant_index == 0:
                    sprite_ids[name] = sid

        artworks = []
        for slot, suffix in enumerate(GARB_SUFFIXES, start=1):
            sid = 49000 + 100 * (hero_id - 1) + suffix
            source_dir = base_solo if hero_id <= 8 else dlc_solo
            tpf = source_dir / f'MENU_Character_{sid}.tpf.dcx'
            if not tpf.is_file():
                print(f'  ! {hero_name}: {tpf.name} missing')
                continue
            dds_dir = unpack(tpf)
            dds = next(dds_dir.glob('*.dds'), None)
            if dds is None:
                print(f'  ! {hero_name}: no DDS inside {tpf.name}')
                continue
            rel = f'garb/garb_{slot:02d}_{sid}.png'
            save_png(Image.open(dds).convert('RGBA'), folder / rel)
            files[rel] = sid
            artworks.append({'id': sid, 'file': rel})

        index_heroes.append({
            'id': hero_id,
            'name': hero_name,
            'folder': folder.name,
            'spriteIds': sprite_ids,
            'artwork': artworks,
            'files': files,
        })
        print(f'  {hero_name}: {len(artworks)} artwork, {len(sprite_ids)} sprite kinds')

    index = {
        'game': 'ELDEN RING NIGHTREIGN',
        'gameVersion': GAME_VERSION,
        'generated': datetime.datetime.now().isoformat(timespec='seconds'),
        'spriteKinds': [
            {'name': name, 'spriteId': sid, 'step': step, 'variants': variants,
             'size': size, 'note': note, 'file': file}
            for name, sid, step, variants, size, note, file in SPRITES_DOC
        ],
        'heroes': index_heroes,
    }
    (out / 'index.json').write_text(json.dumps(index, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    write_readme(out, index)
    overview(hero_folders, out)
    print(f'done -> {out}')


# Documentation rows for the README (name, sprite id, step, variants, size, note, file pattern).
SPRITES_DOC = [
    ('portrait', 41000, 10, 1, '514x514', 'портрет в выборе героя / кодексе', 'icons/portrait_<id>.png'),
    ('portrait_simple', 41600, 10, 4, '200x200', 'эмблема-портрет (+ blue/green/red тинты)', 'icons/portrait_simple_<id>_<tint>.png'),
    ('emblem', 41120, 1, 1, '286x286', 'круглая эмблема героя', 'icons/emblem_<id>.png'),
    ('emblem_player', 41130, 1, 1, '148x148', 'эмблема игрока (smallHudIconId)', 'icons/emblem_player_<id>.png'),
    ('emblem_player_dim', 41140, 1, 1, '148x148', 'приглушённая эмблема игрока', 'icons/emblem_player_dim_<id>.png'),
    ('icon_skill', 41150, 1, 1, '160x160', 'иконка навыка (characterSkillIconId)', 'icons/icon_skill_<id>.png'),
    ('icon_ultimate', 41200, 1, 1, '210x210', 'иконка ульты (ultimateArtIconId)', 'icons/icon_ultimate_<id>.png'),
    ('icon_passive', 41850, 1, 1, '160x160', 'иконка пассивки (passiveAbilityIconId)', 'icons/icon_passive_<id>.png'),
]

if __name__ == '__main__':
    main()
