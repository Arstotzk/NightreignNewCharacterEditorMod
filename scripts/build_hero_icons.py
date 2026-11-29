"""Pack custom menu icons into the game's ScaleForm atlases.

Reads the NrHeroBuilder report (hero slots, icon ids, pack configs), builds
DXT5 atlases with all custom icons and adds them to copies of the game's
01_common_{h,l}.tpf.dcx / .sblytbnd.dcx. Results go to <out>/menu/.

Hero icon names follow the game: MENU_MenuIcon_<id>.png. Icon ids come from
the report (Ids.iconBase + kind), kinds must match NrCore.HeroIds. Codex art
uses the MENU_Ch_Mod_<slot> names linked from gfx_add_codex_heroes.py.

Relic and vessel icons use MENU_ItemIcon_<id>.png in a separate
SB_ItemIcon_Mod_0 atlas. Their ids and PNG paths come from the pack's
root-level "itemIcons" object. The "statusIcons" entries extend the original
SB_StatusIcon_0 atlas for the status HUD.

usage: python scripts/build_hero_icons.py --report build/report.json --out dist_plugin
"""
import argparse
import json
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

from PIL import Image
from gfx_add_codex_heroes import artwork, custom_heroes, sprite_name

ROOT = Path(__file__).resolve().parent.parent
WITCHY = ROOT / 'tools' / 'WitchyBND' / 'WitchyBND.exe'
ARCHIVE_TOOL = ROOT / 'src' / 'NrArchiveTool' / 'bin' / 'Release' / 'net10.0' / 'NrArchiveTool.exe'
MENU_ATLAS = 'SB_MenuIcon_Mod_0'
ITEM_ATLAS = 'SB_ItemIcon_Mod_0'
STATUS_ATLAS = 'SB_StatusIcon_0'
TPF_FORMAT_DXT5 = 5

# (kind offset from NrCore.HeroIds, asset keys to try in order, sprite size in px)
SPRITES = [
    (0, ('portrait',), 514),                                   # properPortraitId
    (1, ('portraitSmall', 'portrait'), 200),                   # simplePortraitId (silver)
    (2, ('portraitTintBlue', 'portraitSmall', 'portrait'), 200),   # +1 tint
    (3, ('portraitTintGreen', 'portraitSmall', 'portrait'), 200),  # +2 tint
    (4, ('portraitTintRed', 'portraitSmall', 'portrait'), 200),    # +3 tint
    (5, ('iconSkill',), 160),                                  # characterSkillIconId
    (6, ('iconUltimate',), 210),                               # ultimateArtIconId
    (7, ('iconPassive',), 160),                                # passiveAbilityIconId
    (8, ('hud', 'portrait'), 148),                             # smallHudIconId
    (9, ('emblem',), 286),                                     # hero emblem (HeroParam has no field yet)
    (18, ('hudDim', 'hud', 'portrait'), 148),                  # smallHudIconId + 10 (dim crest)
]


def collect(report):
    sprites = []
    for hero in report['Heroes']:
        base = hero['Ids'].get('iconBase')
        if base is None:
            continue
        cfg_path = Path(hero['Config'])
        assets = {k.lower(): v for k, v in (json.loads(cfg_path.read_text(encoding='utf-8')).get('assets') or {}).items()}
        for kind, keys, size in SPRITES:
            rel = next((assets[k.lower()] for k in keys
                        if assets.get(k.lower()) and (cfg_path.parent / assets[k.lower()]).is_file()), None)
            if rel:
                img = Image.open(cfg_path.parent / rel).convert('RGBA').resize((size, size), Image.LANCZOS)
                sprites.append((f'MENU_MenuIcon_{base + kind}', img))
    return sprites


def collect_codex(report):
    sprites = []
    for hero in custom_heroes(report):
        path = artwork(hero)
        if path is None:
            continue
        with Image.open(path) as source:
            art = source.convert('RGBA')
        width, height = 986, 1414
        if art.size == (width, height):
            sprites.append((sprite_name(hero['Slot']), art))
            continue
        bounds = art.getchannel('A').getbbox()
        if bounds:
            art = art.crop(bounds)
        # Match the vanilla HeroImage frame without stretching the source art.
        scale = min(width / art.width, (height - 40) / art.height)
        art = art.resize((max(1, round(art.width * scale)), max(1, round(art.height * scale))),
                         Image.LANCZOS)
        card = Image.new('RGBA', (width, height))
        card.alpha_composite(art, ((width - art.width) // 2, height - art.height))
        sprites.append((sprite_name(hero['Slot']), card))
    return sprites


def collect_icons(report, config_key, sprite_prefix, size):
    """Read explicitly numbered icons from the hero packs."""
    sprites = []
    seen = set()
    for hero in report['Heroes']:
        cfg_path = Path(hero['Config'])
        config = json.loads(cfg_path.read_text(encoding='utf-8'))
        icons = config.get(config_key) or {}
        for key, rel in icons.items():
            icon_id = int(key)
            if icon_id in seen:
                sys.exit(f'duplicate {config_key} id {icon_id} in {cfg_path}')
            path = cfg_path.parent / rel
            if not path.is_file():
                sys.exit(f'{config_key} id {icon_id} asset missing: {path}')
            with Image.open(path) as source:
                img = source.convert('RGBA')
            if img.size != (size, size):
                img = img.resize((size, size), Image.LANCZOS)
            sprites.append((f'{sprite_prefix}_{icon_id}', img))
            seen.add(icon_id)
    return sprites


def pack(sprites, width=1024, pad=4):
    """Shelf packing, tallest first. Returns atlas image and placements."""
    x = y = shelf = 0
    places = []
    for sid, img in sorted(sprites, key=lambda s: -s[1].height):
        w, h = img.size
        if x + w > width:
            x, y, shelf = 0, y + shelf + pad, 0
        places.append((sid, img, x, y))
        x += w + pad
        shelf = max(shelf, h)
    height = 1 << max(2, (y + shelf - 1).bit_length())
    atlas = Image.new('RGBA', (width, height), (0, 0, 0, 0))
    for _, img, px, py in places:
        atlas.paste(img, (px, py))
    return atlas, places


def layout_xml(places, size, variant, atlas_name):
    folder = 'High' if variant == 'h' else 'Low'
    lines = [f'<TextureAtlas imagePath="W:\\CL\\data\\Target\\INTERROOT_win64\\menu\\ScaleForm\\Tif\\01_Common\\{folder}\\{atlas_name}.tif" width="{size[0]}" height="{size[1]}">']
    for name, img, x, y in sorted(places, key=lambda place: place[0]):
        w, h = img.size
        lines.append(f'\t<SubTexture name="{name}.png" x="{x}" width="{w}" y="{y}" height="{h}" originalWidth="{w}" originalHeight="{h}" half="0"/>')
    lines.append('</TextureAtlas>')
    return '\n'.join(lines) + '\n'


def run(*args):
    r = subprocess.run([str(a) for a in args], capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit(f'failed: {args}\n{r.stdout}\n{r.stderr}')


def encode_status_icon(png, dds):
    """Encode the tile as BC7 DDS using the Smithbox DirectXTex assemblies."""
    pwsh = shutil.which('pwsh.exe')
    if not pwsh:
        sys.exit('PowerShell 7 (pwsh.exe) is required for status icons')
    run(pwsh, '-NoProfile', '-File', ROOT / 'scripts' / 'encode-status-icon.ps1',
        '-Source', png, '-Destination', dds)


def vanilla_file(name, game_dir, work):
    """Extract /menu/<name> from data0 (cached under research/menu_arch)."""
    cached = ROOT / 'research' / 'menu_arch' / 'menu' / name
    if cached.is_file():
        return cached
    if not game_dir:
        sys.exit(f'{name}: game dir unknown and no cache')
    run(ARCHIVE_TOOL, 'extract', Path(game_dir) / 'data0.bhd', Path(game_dir) / 'data0.bdt', work / 'arch', f'/menu/{name}')
    return work / 'arch' / 'menu' / name


def unpack(src, work):
    dst = work / src.name
    shutil.copy2(src, dst)
    run(WITCHY, '--passive', dst)
    return dst, work / src.name.replace('.', '-')


def append_before(xml_path, closing_tag, block):
    text = xml_path.read_text(encoding='utf-8-sig')
    i = text.rindex(closing_tag)
    xml_path.write_text(text[:i] + block + text[i:], encoding='utf-8')


def bc7_payload(data):
    height, width = struct.unpack_from('<II', data, 12)
    if (data[:4] != b'DDS ' or data[84:88] != b'DX10'
            or struct.unpack_from('<I', data, 128)[0] != 98
            or len(data) != 148 + width * height):
        sys.exit('status icons require a single-level BC7 UNORM DDS')
    return width, height, memoryview(data)[148:]


def add_status_icons(tpf_dir, bnd_dir, status_tiles):
    layout = bnd_dir / f'{STATUS_ATLAS}.layout'
    texture = tpf_dir / f'{STATUS_ATLAS}.dds'
    data = bytearray(texture.read_bytes())
    width, height, pixels = bc7_payload(data)
    entries = ET.parse(layout).getroot().findall('SubTexture')
    names = {entry.attrib['name'] for entry in entries}
    occupied = {
        (x, y) for entry in entries
        for x in range(int(entry.attrib['x']) // 4,
                       (int(entry.attrib['x']) + int(entry.attrib['width']) + 3) // 4)
        for y in range(int(entry.attrib['y']) // 4,
                       (int(entry.attrib['y']) + int(entry.attrib['height']) + 3) // 4)
    }
    for name, dds in status_tiles:
        if f'{name}.png' in names:
            sys.exit(f'status icon already exists: {name}')
        tile_width, tile_height, tile = bc7_payload(dds.read_bytes())
        block_width, block_height = tile_width // 4, tile_height // 4
        for y in range(0, height // 4 - block_height + 1, 21):
            for x in range(0, width // 4 - block_width + 1, 21):
                blocks = {(x + dx, y + dy) for dx in range(block_width) for dy in range(block_height)}
                if occupied.isdisjoint(blocks):
                    break
            else:
                continue
            break
        else:
            sys.exit(f'no room in {STATUS_ATLAS} for {name}')
        occupied.update(blocks)
        row_bytes = block_width * 16
        for row in range(block_height):
            dest = ((y + row) * (width // 4) + x) * 16
            source = row * row_bytes
            pixels[dest:dest + row_bytes] = tile[source:source + row_bytes]
        append_before(layout, '</TextureAtlas>',
                      f'\t<SubTexture name="{name}.png" x="{x * 4}" y="{y * 4}" '
                      f'width="{tile_width}" height="{tile_height}" originalWidth="{tile_width}" '
                      f'originalHeight="{tile_height}" half="0"/>\n')
    texture.write_bytes(data)


def build_variant(variant, atlases, game_dir, work, out_menu, mod_base, status_tiles):
    """Add several (atlas name, dds, layout) entries to one h/l archive pair."""
    tpf_name = f'01_common_{variant}.tpf.dcx'
    bnd_name = f'01_common_{variant}.sblytbnd.dcx'
    base_menu = mod_base / 'menu' if mod_base else None
    if base_menu and (base_menu / tpf_name).is_file() and (base_menu / bnd_name).is_file():
        tpf_source, bnd_source = base_menu / tpf_name, base_menu / bnd_name
    else:
        tpf_source = vanilla_file(tpf_name, game_dir, work)
        bnd_source = vanilla_file(bnd_name, game_dir, work)
    tpf, tpf_dir = unpack(tpf_source, work)
    bnd, bnd_dir = unpack(bnd_source, work)
    if status_tiles:
        add_status_icons(tpf_dir, bnd_dir, status_tiles)
    bnd_xml = bnd_dir / '_witchy-bnd4.xml'
    next_id = 1 + max(int(t.split('</id>')[0]) for t in bnd_xml.read_text(encoding='utf-8-sig').split('<id>')[1:])

    for name, dds_path, layout in atlases:
        shutil.copy2(dds_path, tpf_dir / f'{name}.dds')
        append_before(tpf_dir / '_witchy-tpf.xml', '  </textures>',
                      f'    <texture>\n      <name>{name}.dds</name>\n      <format>{TPF_FORMAT_DXT5}</format>\n      <flags1>0x00</flags1>\n    </texture>\n')
        (bnd_dir / f'{name}.layout').write_text(layout(variant), encoding='utf-8')
        append_before(bnd_xml, '  </files>',
                      f'    <file>\n      <flags>Flag1</flags>\n      <id>{next_id}</id>\n      <path>{name}.layout</path>\n    </file>\n')
        next_id += 1

    for folder, packed in ((tpf_dir, tpf), (bnd_dir, bnd)):
        packed.unlink()
        run(WITCHY, '--passive', folder)
        shutil.copy2(packed, out_menu / packed.name)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--report', default=str(ROOT / 'build' / 'report.json'))
    ap.add_argument('--out', required=True)
    ap.add_argument('--mod-base', type=Path, help='base package supplying the common icon atlases')
    args = ap.parse_args()

    report = json.loads(Path(args.report).read_text(encoding='utf-8-sig'))
    codex = collect_codex(report)
    sprites = collect(report) + codex
    item_sprites = collect_icons(report, 'itemIcons', 'MENU_ItemIcon', 160)
    status_sprites = collect_icons(report, 'statusIcons', 'MENU_StatusIcon', 80)
    if not sprites and not item_sprites and not status_sprites:
        print('icons: no custom icon assets, skipped')
        return

    out_menu = Path(args.out) / 'menu'
    out_menu.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='nr_icons_') as tmp:
        work = Path(tmp)
        atlases = []
        if sprites:
            atlas, places = pack(sprites, width=2048 if len(codex) > 1 else 1024)
            dds = work / f'{MENU_ATLAS}.dds'
            atlas.save(dds, pixel_format='DXT5')
            atlas.save(out_menu.parent / 'icons_atlas_preview.png')  # handy for checking, ignored by the game
            atlases.append((MENU_ATLAS, dds, lambda v, p=places, s=atlas.size: layout_xml(p, s, v, MENU_ATLAS)))
        if item_sprites:
            atlas, places = pack(item_sprites)
            dds = work / f'{ITEM_ATLAS}.dds'
            atlas.save(dds, pixel_format='DXT5')
            atlas.save(out_menu.parent / 'item_icons_atlas_preview.png')
            atlases.append((ITEM_ATLAS, dds, lambda v, p=places, s=atlas.size: layout_xml(p, s, v, ITEM_ATLAS)))
        status_tiles = []
        for name, sprite in status_sprites:
            png, dds = work / f'{name}.png', work / f'{name}.dds'
            sprite.save(png)
            encode_status_icon(png, dds)
            status_tiles.append((name, dds))
        for variant in ('h', 'l'):
            build_variant(variant, atlases, report.get('GameDir'), work, out_menu, args.mod_base,
                          status_tiles)
    print(f'icons: {len(sprites)} menu, {len(item_sprites)} item, {len(status_sprites)} status -> {out_menu}')


if __name__ == '__main__':
    main()
