#!/usr/bin/env python3
"""Pack hero-select art and large Visual Codex weapon images into the solo archives.

The big picture on the right of the character select screen is
`CharaInitParam.heroSelectionBackgroundId` -> `menu/MENU_Character_<id>.tpf.dcx`,
and those files live inside the split menu archives (BXF4):
`menu/00_solo_h.tpfbhd` (base heroes) and `menu/20_solo_dlc01_h.tpfbhd` (DLC).
This script builds new TPFs from the pack's `assets.garb` PNG and adds them to
the DLC archives (small, 13 MB / 6 MB), then writes the patched archives into
the package:

    <out>/menu/20_solo_dlc01_h.tpfbhd(.tpfbdt)
    <out>/menu/20_solo_dlc01_l.tpfbhd(.tpfbdt)

Ids added: `appearance.selectionBackground` + 0/10/20/30/50/60 (the six
"change garb" slots); the same art is used for all six until separate ones
exist.

Weapons configured with `weapon.codexIconId` use the matching item icon from
the weapon-base atlas to build `MENU_Knowledge_<iconId>.tpf.dcx`. The grid icon
is already provided by that atlas; the large Codex image is a separate texture.

usage:
  python scripts/build_hero_garb.py --report build/report.json --out dist_plugin --weapon-base other_mods/MoreWeapons
"""
from __future__ import annotations

import argparse
import json
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path, PureWindowsPath

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
WITCHY = ROOT / 'tools' / 'WitchyBND' / 'WitchyBND.exe'
ARCHIVE_TOOL = ROOT / 'src' / 'NrArchiveTool' / 'bin' / 'Release' / 'net10.0' / 'NrArchiveTool.exe'
MENU = ROOT / 'research' / 'menu_arch' / 'menu'
ARCHIVES = ('20_solo_dlc01_h', '20_solo_dlc01_l')
GARB_SUFFIXES = (0, 10, 20, 30, 50, 60)
SIDE = 1000
TPF_FORMAT_DXT5 = 5


def run(*args) -> None:
    result = subprocess.run([str(a) for a in args], capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit(f'failed: {" ".join(str(a) for a in args)}\n{result.stdout}\n{result.stderr}')


def find_game(explicit: str | None) -> Path | None:
    for candidate in [explicit, __import__('os').environ.get('NIGHTREIGN_GAME_DIR'),
                      r'C:\Program Files (x86)\Steam\steamapps\common\ELDEN RING NIGHTREIGN\Game']:
        if candidate and (Path(candidate) / 'data0.bhd').is_file():
            return Path(candidate)
    return None


def ensure_archive(name: str, game: Path | None) -> Path:
    """Unpacked archive folder from the research cache (extracted on first use)."""
    unpacked = MENU / f'{name}-tpfbhd'
    if unpacked.is_dir():
        return unpacked
    for ext in ('tpfbhd', 'tpfbdt'):
        if not (MENU / f'{name}.{ext}').is_file():
            if game is None:
                sys.exit(f'{name}.{ext} missing and game folder unknown')
            MENU.mkdir(parents=True, exist_ok=True)
            run(ARCHIVE_TOOL, 'extract', game / 'data0.bhd', game / 'data0.bdt',
                MENU.parent, f'/menu/{name}.{ext}')
    run(WITCHY, '--passive', MENU / f'{name}.tpfbhd')
    return unpacked


def make_tpf(template: Path, image: Image.Image, name: str, work: Path, side: int,
             inset: int = 0) -> Path:
    """Build a named, square DXT5 texture from a vanilla solo TPF template."""
    work.mkdir(parents=True, exist_ok=True)
    shutil.copy2(template, work)
    run(WITCHY, '--passive', work / template.name)
    folder = work / template.name.replace('.', '-')
    dds = next(folder.glob('*.dds'))
    canvas = Image.new('RGBA', (side, side), (0, 0, 0, 0))
    scale = (side - 2 * inset) / max(image.size)
    art = image.resize((round(image.width * scale), round(image.height * scale)), Image.LANCZOS)
    canvas.alpha_composite(art, ((side - art.width) // 2, (side - art.height) // 2))
    canvas.save(dds, pixel_format='DXT5')

    text = (folder / '_witchy-tpf.xml').read_text(encoding='utf-8-sig')
    text = text.replace(dds.name, f'{name}.dds')
    text = text.replace('<format>102</format>', f'<format>{TPF_FORMAT_DXT5}</format>')
    text = text.replace(f'<filename>{template.name}</filename>', f'<filename>{name}.tpf.dcx</filename>')
    (folder / '_witchy-tpf.xml').write_text(text, encoding='utf-8-sig')
    dds.rename(folder / f'{name}.dds')

    run(WITCHY, '--passive', folder)
    built = folder.parent / f'{name}.tpf.dcx'
    if not built.is_file():
        sys.exit(f'TPF was not built: {name}')
    return built


def patch_archive(name: str, tpfs: list[Path], game: Path | None, out: Path, temp: Path) -> None:
    source = ensure_archive(name, game)
    work = temp / f'{name}-tpfbhd'
    shutil.copytree(source, work)

    xml = work / '_witchy-bxf4.xml'
    text = xml.read_text(encoding='utf-8-sig')
    ids = [int(i) for i in re.findall(r'<id>(\d+)</id>', text)]
    next_id = max(ids) + 1
    for tpf in tpfs:
        target = work / tpf.name
        shutil.copy2(tpf, target)
        if tpf.name in text:
            continue
        block = (f'    <file>\n      <flags>Flag1</flags>\n      <id>{next_id}</id>\n'
                 f'      <path>{tpf.name}</path>\n    </file>\n')
        text = text.replace('  </files>', block + '  </files>')
        next_id += 1
    xml.write_text(text, encoding='utf-8-sig')

    run(WITCHY, '--passive', work)
    menu = out / 'menu'
    menu.mkdir(parents=True, exist_ok=True)
    for ext in ('tpfbhd', 'tpfbdt'):
        built = work.parent / f'{name}.{ext}'
        if not built.is_file():
            sys.exit(f'archive was not built: {built}')
        shutil.copy2(built, menu / built.name)
        print(f'  {name}.{ext} -> {menu / built.name} ({built.stat().st_size} bytes)')


def weapon_icons(base: Path, ids: set[int], work: Path) -> dict[int, Image.Image]:
    work.mkdir()
    for ext in ('sblytbnd', 'tpf'):
        packed = work / f'21_common_dlc01_h.{ext}.dcx'
        shutil.copy2(base / 'menu' / packed.name, packed)
        run(WITCHY, '--passive', packed)

    found = {}
    for layout in sorted((work / '21_common_dlc01_h-sblytbnd-dcx').glob('*.layout')):
        root = ET.parse(layout).getroot()
        for sprite in root.iter('SubTexture'):
            match = re.fullmatch(r'MENU_ItemIcon_(\d+)\.(?:png|dds)', sprite.get('name', ''), re.I)
            if not match or (icon_id := int(match[1])) not in ids or icon_id in found:
                continue
            atlas = PureWindowsPath(root.attrib['imagePath']).stem
            x, y, w, h = (int(sprite.attrib[key]) for key in ('x', 'y', 'width', 'height'))
            with Image.open(work / '21_common_dlc01_h-tpf-dcx' / f'{atlas}.dds') as sheet:
                icon = sheet.crop((x, y, x + w, y + h)).convert('RGBA')
            if not (bounds := icon.getchannel('A').getbbox()):
                sys.exit(f'weapon Codex icon {icon_id} is transparent in {layout.name}')
            found[icon_id] = icon.crop(bounds)

    if missing := ids - found.keys():
        sys.exit(f'weapon Codex icons not found in {base}: {sorted(missing)}')
    return found


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument('--report', default=str(ROOT / 'build' / 'report.json'))
    parser.add_argument('--out', required=True)
    parser.add_argument('--archives', default=','.join(ARCHIVES),
                        help='comma-separated archive stems (default: DLC solo h/l; '
                             'use 00_solo_h,00_solo_l to patch the base archives)')
    parser.add_argument('--game', help='game folder (only needed to extract the archive cache)')
    parser.add_argument('--weapon-base', type=Path, help='base package supplying DLC weapon icons')
    args = parser.parse_args()

    report = json.loads(Path(args.report).read_text(encoding='utf-8-sig'))
    wanted: list[tuple[int, Path]] = []
    weapon_ids = set()
    for hero in report['Heroes']:
        cfg_path = Path(hero['Config'])
        config = json.loads(cfg_path.read_text(encoding='utf-8'))
        if icon_id := (config.get('weapon') or {}).get('codexIconId'):
            weapon_ids.add(int(icon_id))
        base_id = (config.get('appearance') or {}).get('selectionBackground')
        garb = (config.get('assets') or {}).get('garb')
        if not base_id or not garb:
            continue
        art = cfg_path.parent / garb
        if not art.is_file():
            print(f'  ! {hero.get("Pack")}: garb asset not found: {garb}')
            continue
        for suffix in GARB_SUFFIXES:
            wanted.append((int(base_id) + suffix, art))
    if weapon_ids and args.weapon_base is None:
        sys.exit('weapon.codexIconId requires --weapon-base')
    if not wanted and not weapon_ids:
        print('solo art: no hero-select or weapon Codex art configured, skipped')
        return

    game = find_game(args.game or report.get('GameDir'))
    out = Path(args.out)
    archives = [name.strip() for name in args.archives.split(',') if name.strip()]
    with tempfile.TemporaryDirectory(prefix='nr_garb_') as tmp:
        work = Path(tmp)
        source = ensure_archive(archives[0], game)
        built = []
        if wanted:
            template = sorted(source.glob('MENU_Character_*.tpf.dcx'))[0]
            for sid, art in sorted(wanted):
                name = f'MENU_Character_{sid}'
                with Image.open(art) as image:
                    built.append(make_tpf(template, image.convert('RGBA'), name, work / name, SIDE))
                print(f'  {art.name} -> {name}.tpf.dcx')
        if weapon_ids:
            template = sorted(source.glob('MENU_Knowledge_*.tpf.dcx'))[0]
            icons = weapon_icons(args.weapon_base, weapon_ids, work / 'weapon_icons')
            for icon_id, icon in sorted(icons.items()):
                name = f'MENU_Knowledge_{icon_id:05d}'
                built.append(make_tpf(template, icon, name, work / name, 1024, inset=48))
                print(f'  Weapon icon {icon_id} -> {name}.tpf.dcx')
        for name in archives:
            patch_archive(name, built, game, out, work / 'archives')
    print(f'solo art: {len(built)} sprite(s) -> {out / "menu"}')


if __name__ == '__main__':
    main()
