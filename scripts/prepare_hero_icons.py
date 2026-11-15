#!/usr/bin/env python3
"""Turn generated icon sheets into game-ready menu sprites.

The generated art is painted on a flat white page, often several icons per
image. This script:

  1. splits a sheet into separate tiles (row-major: left->right, top->bottom),
  2. rebuilds the alpha channel from the white backdrop (soft glow kept,
     white fringe removed by un-premultiplying),
  3. scales every tile so its content fills the same fraction of the canvas as
     the vanilla game sprite of that kind,
  4. writes PNGs with alpha in the game's native sizes.

The tile -> output mapping is the SPEC table below; edit it for other packs.

usage:
  python scripts/prepare_hero_icons.py                 # -> character_art/11_cuervo/icons/prepared
  python scripts/prepare_hero_icons.py --src <dir> --out <dir> --threshold 70
"""
from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_SRC = ROOT / 'character_art' / '11_cuervo' / 'icons'

# heroId 11 -> icon base 45000 (HeroIds.IconBase); 0..5 = portrait, small portrait,
# skill, ultimate, passive, hud - the same allocation build_hero_icons.py packs.
# (source file, tile index, output name, target px, content fill 0..1,
#  vertical shift +down, edge fade (top, right, bottom, left) or 0, brightness,
#  alpha threshold or None for the global default)
SPEC = [
    ('Gemini_Generated_Image*.jpg', 0, 'portrait_45000.png', 514, 0.82, -0.06, (0.0, 0.08, 0.22, 0.08), 1.0, 100.0),
    ('5463427859599794727.jpg', 0, 'portrait_simple_45001_normal.png', 200, 0.99, 0.0, 0, 1.0, None),
    ('5463427859599794727.jpg', 3, 'portrait_simple_tint_blue.png', 200, 0.99, 0.0, 0, 1.0, None),
    ('5463427859599794727.jpg', 1, 'portrait_simple_tint_green.png', 200, 0.99, 0.0, 0, 1.0, None),
    ('5463427859599794727.jpg', 2, 'portrait_simple_tint_red.png', 200, 0.99, 0.0, 0, 1.0, None),
    ('5463427859599794848.jpg', 0, 'icon_skill_45002.png', 160, 0.96, 0.0, 0, 1.0, None),
    ('5463427859599794848.jpg', 1, 'icon_ultimate_45003.png', 210, 0.96, 0.0, 0, 1.0, None),
    ('5463427859599794848.jpg', 2, 'extra/icon_alt.png', 160, 0.96, 0.0, 0, 1.0, None),
    ('5463427859599794827.jpg', 2, 'icon_passive_45004.png', 160, 0.94, 0.0, 0, 1.0, None),
    ('5463427859599794827.jpg', 0, 'emblem_player_45005.png', 148, 0.64, 0.0, (0.1, 0.1, 0.1, 0.1), 1.0, None),
    ('5463427859599794827.jpg', 1, 'emblem_player_dim.png', 148, 0.64, 0.0, (0.1, 0.1, 0.1, 0.1), 0.78, None),
]

SPLIT_THRESHOLD = 0.25   # tile detection only; does not affect the final alpha
SPLIT_GAP = 8            # min empty columns/rows between tiles
NOISE_FLOOR = 4.0        # ignore JPEG noise on the white page


def ink_alpha(rgb: np.ndarray, threshold: float) -> np.ndarray:
    """Alpha from the distance to the white page: white -> 0, ink -> 1."""
    dist = 255.0 - rgb.min(axis=2).astype(np.float32)
    dist = np.clip(dist - NOISE_FLOOR, 0.0, None)
    return np.clip(dist / threshold, 0.0, 1.0)


def unpremultiply(rgb: np.ndarray, alpha: np.ndarray, eps: float = 0.08) -> np.ndarray:
    """Recover the colour the pixel would have over black (kills the white fringe)."""
    a = np.clip(alpha, eps, 1.0)[..., None]
    fg = (rgb.astype(np.float32) - 255.0 * (1.0 - a)) / a
    return np.clip(fg, 0.0, 255.0)


def spans(flags: np.ndarray, min_gap: int, min_len: int) -> list[tuple[int, int]]:
    out: list[tuple[int, int]] = []
    start: int | None = None
    gap = 0
    for i, flag in enumerate(flags):
        if flag:
            if start is None:
                start = i
            gap = 0
        elif start is not None:
            gap += 1
            if gap >= min_gap:
                out.append((start, i - gap + 1))
                start = None
    if start is not None:
        out.append((start, len(flags)))
    return [(a, b) for a, b in out if b - a >= min_len]


def split_tiles(alpha: np.ndarray, threshold: float) -> list[tuple[int, int, int, int]]:
    """Row-major (left->right, top->bottom) boxes of the separate icons on a sheet."""
    mask = alpha > threshold
    tiles: list[tuple[int, int, int, int]] = []
    for y0, y1 in spans(mask.any(axis=1), SPLIT_GAP, 16):
        band = mask[y0:y1]
        for x0, x1 in spans(band.any(axis=0), SPLIT_GAP, 16):
            tiles.append((x0, y0, x1, y1))
    return tiles


def content_box(alpha: np.ndarray, floor: float = 0.18) -> tuple[int, int, int, int]:
    ys, xs = np.where(alpha >= floor)
    if len(xs) == 0:
        h, w = alpha.shape
        return 0, 0, w, h
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def crop_bounds(tile: tuple[int, int, int, int], tiles: list[tuple[int, int, int, int]],
                shape: tuple[int, int], pad_frac: float = 0.12) -> tuple[int, int, int, int]:
    """Tile box grown by a margin, but never into a neighbouring tile or off the sheet."""
    x0, y0, x1, y1 = tile
    pad = max(2, int(round(max(x1 - x0, y1 - y0) * pad_frac)))
    left, top, right, bottom = x0 - pad, y0 - pad, x1 + pad, y1 + pad
    for ox0, oy0, ox1, oy1 in tiles:
        if (ox0, oy0, ox1, oy1) == tile:
            continue
        if oy1 > y0 and oy0 < y1:            # same row
            if ox0 >= x1:
                right = min(right, (x1 + ox0) // 2)
            elif ox1 <= x0:
                left = max(left, (ox1 + x0) // 2)
        if ox1 > x0 and ox0 < x1:            # same column
            if oy0 >= y1:
                bottom = min(bottom, (y1 + oy0) // 2)
            elif oy1 <= y0:
                top = max(top, (oy1 + y0) // 2)
    height, width = shape
    return max(0, left), max(0, top), min(width, right), min(height, bottom)


def edge_fade(alpha: np.ndarray, edges: tuple[float, float, float, float]) -> np.ndarray:
    """Soft window on chosen edges (top, right, bottom, left) so cut-off art fades out."""
    top, right, bottom, left = edges
    if not any(edges):
        return alpha
    height, width = alpha.shape
    window = np.ones_like(alpha)

    def ramp(size: int, fraction: float) -> np.ndarray:
        length = max(1, int(size * fraction))
        return np.linspace(0.0, 1.0, length, endpoint=False)

    if top > 0:
        r = ramp(height, top)[:, None]
        window[:len(r)] *= r
    if bottom > 0:
        r = ramp(height, bottom)[:, None]
        window[-len(r):] *= r[::-1]
    if left > 0:
        r = ramp(width, left)[None, :]
        window[:, :r.shape[1]] *= r
    if right > 0:
        r = ramp(width, right)[None, :]
        window[:, -r.shape[1]:] *= r[:, ::-1]
    return alpha * window


def render(rgba: np.ndarray, box: tuple[int, int, int, int], crop_box: tuple[int, int, int, int],
           size: int, fill: float, shift: float, fade=0, brightness: float = 1.0) -> Image.Image:
    """Scale the icon so its content box takes `fill` of the canvas."""
    x0, y0, x1, y1 = box
    bw, bh = x1 - x0, y1 - y0
    scale = size * fill / max(bw, bh)
    cx0, cy0, cx1, cy1 = crop_box
    sub = rgba[cy0:cy1, cx0:cx1].copy()
    edges = fade if isinstance(fade, tuple) else ((fade,) * 4 if fade else (0, 0, 0, 0))
    if any(edges):
        soft = edge_fade(sub[..., 3].astype(np.float32) / 255.0, edges)
        sub[..., 3] = (soft * 255).astype(np.uint8)
    if brightness != 1.0:
        sub[..., :3] = np.clip(sub[..., :3].astype(np.float32) * brightness, 0, 255).astype(np.uint8)
    crop = Image.fromarray(sub, 'RGBA')
    width, height = max(1, round(crop.width * scale)), max(1, round(crop.height * scale))
    crop = crop.resize((width, height), Image.LANCZOS)

    # bbox centre relative to the crop, then to the output canvas
    bx = (x0 + x1) / 2 - cx0
    by = (y0 + y1) / 2 - cy0
    left = round(size / 2 - bx * scale)
    top = round(size / 2 - by * scale + shift * size)

    canvas = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    canvas.alpha_composite(crop, (left, top))
    return canvas


def preview(images: list[tuple[str, Image.Image]], out: Path) -> None:
    """Dark + checkerboard contact sheet at 2x so transparency is visible."""
    cell = 260
    cols = 6
    rows = (len(images) + cols - 1) // cols
    for name, bg in (('_preview_dark.png', (12, 12, 16, 255)),
                     ('_preview_checker.png', None)):
        sheet = Image.new('RGBA', (cell * cols, cell * rows), (0, 0, 0, 255))
        for i in range(cols):
            for j in range(rows):
                if bg is None:
                    color = (90, 90, 90, 255) if (i + j) % 2 else (55, 55, 55, 255)
                else:
                    color = bg
                sheet.paste(color, (i * cell, j * cell, (i + 1) * cell, (j + 1) * cell))
        for index, (_, image) in enumerate(images):
            big = image.resize((image.width * 2, image.height * 2), Image.NEAREST)
            big.thumbnail((cell - 16, cell - 16), Image.LANCZOS)
            sheet.alpha_composite(big, ((index % cols) * cell + 8, (index // cols) * cell + 8))
        sheet.save(out / name)


def save_png(image: Image.Image, path: Path, attempts: int = 6) -> None:
    """PNG save with retries: Windows sometimes locks freshly written files for a moment."""
    last: OSError | None = None
    for _ in range(attempts):
        try:
            image.save(path)
            return
        except OSError as error:  # sharing violation / EINVAL from AV or a viewer
            last = error
            time.sleep(0.4)
    raise SystemExit(f'cannot write {path}: {last}')


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument('--src', default=str(DEFAULT_SRC))
    parser.add_argument('--out', help='default: <src>/prepared')
    parser.add_argument('--threshold', type=float, default=70.0,
                        help='distance from white that counts as fully opaque (default 70)')
    parser.add_argument('--list', action='store_true', help='only print detected tiles')
    args = parser.parse_args()

    src = Path(args.src)
    out = Path(args.out) if args.out else src / 'prepared'
    if not src.is_dir():
        sys.exit(f'no such folder: {src}')
    out = out.resolve()

    paths: dict[str, Path] = {}
    for path in sorted(src.rglob('*.jpg')) + sorted(src.rglob('*.png')):
        if out in path.resolve().parents:
            continue
        paths[path.name] = path

    cache: dict[tuple[str, float], tuple[np.ndarray, np.ndarray, list[tuple[int, int, int, int]]]] = {}

    def sheet_data(name: str, threshold: float):
        key = (name, threshold)
        if key not in cache:
            rgb = np.asarray(Image.open(paths[name]).convert('RGB'))
            alpha = ink_alpha(rgb, threshold)
            cache[key] = (rgb, alpha, split_tiles(alpha, SPLIT_THRESHOLD))
        return cache[key]

    for name in paths:
        _, _, tiles = sheet_data(name, args.threshold)
        print(f'{name}: {len(tiles)} tile(s) {tiles}')
    if args.list:
        return

    def resolve(pattern: str) -> str | None:
        if pattern in paths:
            return pattern
        matches = sorted(name for name in paths if Path(name).match(pattern))
        return matches[0] if matches else None

    out.mkdir(parents=True, exist_ok=True)
    made: list[tuple[str, Image.Image]] = []
    for pattern, tile, name, size, fill, shift, fade, brightness, threshold in SPEC:
        sheet = resolve(pattern)
        if sheet is None:
            print(f'  ! {pattern} not found, skipped')
            continue
        rgb, alpha, tiles = sheet_data(sheet, threshold or args.threshold)
        if tile >= len(tiles):
            print(f'  ! {sheet}: tile {tile} missing, skipped')
            continue
        rgba = np.dstack([unpremultiply(rgb, alpha), alpha * 255]).astype(np.uint8)
        box = content_box(alpha)
        x0, y0, x1, y1 = tiles[tile]
        box = (max(box[0], x0), max(box[1], y0), min(box[2], x1), min(box[3], y1))
        crop_box = crop_bounds(tiles[tile], tiles, alpha.shape)
        image = render(rgba, box, crop_box, size, fill, shift, fade, brightness)
        target = out / name
        target.parent.mkdir(parents=True, exist_ok=True)
        save_png(image, target)
        made.append((name, image))
        print(f'  {sheet}[{tile}] -> {name} {image.width}x{image.height}')
    preview(made, out)
    print(f'done -> {out}')


if __name__ == '__main__':
    main()
