"""Pack custom hero icons and Visual Codex illustrations into the menu atlases.

Reads the NrHeroBuilder report (hero slots, icon ids, pack configs), builds one
DXT5 atlas with all custom icons and adds it to copies of the game's
01_common_{h,l}.tpf.dcx / .sblytbnd.dcx. Results go to <out>/menu/.

Icon names follow the game: MENU_MenuIcon_<id>.png. Icon ids come from the
report (Ids.iconBase + kind), kinds must match NrCore.HeroIds. Codex art uses
the MENU_Ch_Mod_<slot> names linked from gfx_add_codex_heroes.py.

usage: python scripts/build_hero_icons.py --report build/report.json --out dist_plugin
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image
from gfx_add_codex_heroes import artwork, custom_heroes, sprite_name

ROOT = Path(__file__).resolve().parent.parent
WITCHY = ROOT / 'tools' / 'WitchyBND' / 'WitchyBND.exe'
ARCHIVE_TOOL = ROOT / 'src' / 'NrArchiveTool' / 'bin' / 'Release' / 'net10.0' / 'NrArchiveTool.exe'
ATLAS = 'SB_MenuIcon_Mod_0'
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


def layout_xml(places, size, variant):
    folder = 'High' if variant == 'h' else 'Low'
    lines = [f'<TextureAtlas imagePath="W:\\CL\\data\\Target\\INTERROOT_win64\\menu\\ScaleForm\\Tif\\01_Common\\{folder}\\{ATLAS}.tif" width="{size[0]}" height="{size[1]}">']
    for name, img, x, y in sorted(places, key=lambda place: place[0]):
        w, h = img.size
        lines.append(f'\t<SubTexture name="{name}.png" x="{x}" width="{w}" y="{y}" height="{h}" originalWidth="{w}" originalHeight="{h}" half="0"/>')
    lines.append('</TextureAtlas>')
    return '\n'.join(lines) + '\n'


def run(*args):
    r = subprocess.run([str(a) for a in args], capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit(f'failed: {args}\n{r.stdout}\n{r.stderr}')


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


def build_variant(variant, dds_path, layout, game_dir, work, out_menu):
    # texture
    tpf, tpf_dir = unpack(vanilla_file(f'01_common_{variant}.tpf.dcx', game_dir, work), work)
    shutil.copy2(dds_path, tpf_dir / f'{ATLAS}.dds')
    append_before(tpf_dir / '_witchy-tpf.xml', '  </textures>',
                  f'    <texture>\n      <name>{ATLAS}.dds</name>\n      <format>{TPF_FORMAT_DXT5}</format>\n      <flags1>0x00</flags1>\n    </texture>\n')
    # layout
    bnd, bnd_dir = unpack(vanilla_file(f'01_common_{variant}.sblytbnd.dcx', game_dir, work), work)
    (bnd_dir / f'{ATLAS}.layout').write_text(layout(variant), encoding='utf-8')
    bnd_xml = bnd_dir / '_witchy-bnd4.xml'
    next_id = 1 + max(int(t.split('</id>')[0]) for t in bnd_xml.read_text(encoding='utf-8-sig').split('<id>')[1:])
    append_before(bnd_xml, '  </files>',
                  f'    <file>\n      <flags>Flag1</flags>\n      <id>{next_id}</id>\n      <path>{ATLAS}.layout</path>\n    </file>\n')
    for folder, packed in ((tpf_dir, tpf), (bnd_dir, bnd)):
        packed.unlink()
        run(WITCHY, '--passive', folder)
        shutil.copy2(packed, out_menu / packed.name)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--report', default=str(ROOT / 'build' / 'report.json'))
    ap.add_argument('--out', required=True)
    args = ap.parse_args()

    report = json.loads(Path(args.report).read_text(encoding='utf-8-sig'))
    codex = collect_codex(report)
    sprites = collect(report) + codex
    if not sprites:
        print('icons: no custom icon assets, skipped')
        return

    out_menu = Path(args.out) / 'menu'
    out_menu.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='nr_icons_') as tmp:
        work = Path(tmp)
        atlas, places = pack(sprites, width=2048 if len(codex) > 1 else 1024)
        dds = work / f'{ATLAS}.dds'
        atlas.save(dds, pixel_format='DXT5')
        atlas.save(out_menu.parent / 'icons_atlas_preview.png')  # handy for checking, ignored by the game
        for variant in ('h', 'l'):
            build_variant(variant, dds, lambda v: layout_xml(places, atlas.size, v), report.get('GameDir'), work, out_menu)
    print(f'icons: {len(places)} sprite(s) -> {out_menu}')


if __name__ == '__main__':
    main()
