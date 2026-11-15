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

Per-output options (see SPEC): `fit` ('content' | 'image' | 'crop'), `disc`
(make the coin edge solid and round), `zoom` (inset the art before scaling,
used to drop a painted border), `brightness`, `fade`, `threshold`.

usage:
  python scripts/prepare_hero_icons.py                 # -> character_art/11_cuervo/icons/prepared
  python scripts/prepare_hero_icons.py --src <dir> --out <dir> --threshold 70 --list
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

# heroId 11 -> icon base 45000 (HeroIds.IconBase); kind ids: 0 portrait, 1..4 small
# portrait + 3 tints, 5 skill, 6 ultimate, 7 passive, 8 hud, 9 emblem - the same
# allocation build_hero_icons.py packs.
#
#   src        source sheet (glob relative to --src)
#   tile       tile index on the sheet, row-major
#   out        output file (relative to --out)
#   size       canvas size in px (vanilla size for that slot)
#   fit        'content' (default) - fit the drawn icon;
#              'image' - keep the whole source composition;
#              'crop'  - fit the crop (used together with `zoom`)
#   fill       share of the canvas the fitted box takes (0..1)
#   shift      vertical offset in canvas fractions (+down)
#   fade       edge fade per side (top, right, bottom, left) or 0
#   brightness colour multiplier
#   disc       force a solid round coin edge
#   zoom       inset the art (fraction per side) before scaling
#   threshold  distance from white that counts as fully opaque (default: --threshold)
SPEC = [
    dict(src='Gemini_Generated_Image*.jpg', tile=0, out='portrait_45000.png', size=514,
         fit='image', fill=1.0, fade=(0.0, 0.02, 0.05, 0.02), threshold=100.0),
    dict(src='5463427859599794727.jpg', tile=0, out='portrait_simple_45001_normal.png',
         size=200, fill=0.99, disc=True),
    dict(src='5463427859599794727.jpg', tile=3, out='portrait_simple_tint_blue.png',
         size=200, fill=0.99, disc=True),
    dict(src='5463427859599794727.jpg', tile=1, out='portrait_simple_tint_green.png',
         size=200, fill=0.99, disc=True),
    dict(src='5463427859599794727.jpg', tile=2, out='portrait_simple_tint_red.png',
         size=200, fill=0.99, disc=True),
    dict(src='5463427859599794727.jpg', tile=0, out='emblem_45009.png', size=286,
         fit='crop', pad=0.0, zoom=0.05, fill=1.0, disc=True),
    dict(src='5463427859599794848.jpg', tile=0, out='icon_skill_45005.png', size=160, fill=1.0, solid=True, soft=True),
    dict(src='5463427859599794848.jpg', tile=1, out='icon_ultimate_45006.png', size=210, fill=1.0, solid=True, soft=True),
    dict(src='5463427859599794848.jpg', tile=2, out='extra/icon_alt.png', size=160, fill=0.96, solid=True),
    dict(src='5463427859599794827.jpg', tile=2, out='icon_passive_45007.png', size=160, fill=1.0, solid=True, soft=True),
    dict(src='5463427859599794827.jpg', tile=1, out='emblem_player_45008.png', size=148,
         fill=0.64, fade=(0.1, 0.1, 0.1, 0.1), tint=(0.97, 1.00, 1.23),
         tint_gradient=(0.92, 0.97, 1.05), alpha_scale=0.77,
         style=dict(sharpen=3.0, contrast=2.4, gamma=0.6, white=0.40, glow=0.90)),
    dict(src='5463427859599794827.jpg', tile=1, out='emblem_player_dim.png', size=148,
         fill=0.64, fade=(0.1, 0.1, 0.1, 0.1), tint=(0.97, 1.00, 1.23),
         tint_gradient=(0.92, 0.97, 1.05), alpha_scale=0.42,
         style=dict(sharpen=3.0, contrast=2.4, gamma=0.75, white=0.25, shadow=0.0)),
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


def inset(box: tuple[int, int, int, int], fraction: float) -> tuple[int, int, int, int]:
    x0, y0, x1, y1 = box
    dx = int(round((x1 - x0) * fraction))
    dy = int(round((y1 - y0) * fraction))
    return x0 + dx, y0 + dy, x1 - dx, y1 - dy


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


def disc_alpha(size: int, radius: float, feather: float = 1.2) -> np.ndarray:
    yy, xx = np.mgrid[0:size, 0:size]
    dist = np.hypot(xx + 0.5 - size / 2, yy + 0.5 - size / 2)
    return np.clip((radius - dist) / feather + 0.5, 0.0, 1.0)


def icon_frame(size: int) -> tuple[float, float, float]:
    """Vanilla-like frame of a round skill icon: (outer radius, rim width, glow width)."""
    outer = size * 0.465  # vanilla: dark plate to 72.5/80, rim 2 px (ends at ~74.5/80)
    rim = 2.0             # vanilla keeps this rim 2 px at both 160 and 210
    glow = max(3.0, size * 0.031)   # ~5 px at 160
    return outer, rim, glow


def plate_radii(alpha: np.ndarray, size: int) -> tuple[float, float]:
    """(solid plate radius, outer rim radius) of a circular icon, in px."""
    yy, xx = np.mgrid[0:size, 0:size]
    dist = np.hypot(xx + 0.5 - size / 2, yy + 0.5 - size / 2)

    def ring_mean(radius: int) -> float:
        ring = (dist >= radius - 1.0) & (dist < radius)
        return float(alpha[ring].mean()) if ring.any() else 0.0

    plate = size / 2 - 0.5
    for radius in range(size // 2, 0, -1):
        if ring_mean(radius) >= 0.85:
            plate = float(radius)
            break
    outer = plate
    for radius in range(int(plate) + 1, size // 2):
        if ring_mean(radius) >= 0.2:
            outer = float(radius)
        else:
            break
    return plate, outer


def median3(rgb: np.ndarray) -> np.ndarray:
    padded = np.pad(rgb, ((1, 1), (1, 1), (0, 0)), mode='edge')
    height, width = rgb.shape[:2]
    stack = [padded[dy:dy + height, dx:dx + width] for dy in (0, 1, 2) for dx in (0, 1, 2)]
    return np.median(np.stack(stack), axis=0)


def despeckle(rgb: np.ndarray, threshold: float = 40.0) -> np.ndarray:
    """Replace isolated JPEG ringing / specks with the local median, keep real detail."""
    med = median3(rgb)
    outliers = np.abs(rgb - med).max(axis=2) > threshold
    if not outliers.any():
        return rgb
    out = rgb.copy()
    out[outliers] = med[outliers]
    return out


def resize_premultiplied(sub: np.ndarray, width: int, height: int) -> Image.Image:
    """Area-average resize in premultiplied space (float, no 8-bit loss at low alpha)."""
    pixels = sub.astype(np.float32)
    alpha = pixels[..., 3] / 255.0
    premultiplied = pixels[..., :3] * alpha[..., None]

    def channel(data: np.ndarray) -> np.ndarray:
        image = Image.fromarray(data.astype(np.float32), 'F').resize((width, height), Image.BOX)
        return np.asarray(image, dtype=np.float32)

    out_rgb = np.dstack([channel(premultiplied[..., c]) for c in range(3)])
    out_alpha = channel(pixels[..., 3])
    out_alpha = np.clip(out_alpha, 0.0, 255.0)
    scale = np.maximum(out_alpha / 255.0, 1e-4)[..., None]
    out_rgb = np.clip(out_rgb / scale, 0.0, 255.0)
    return Image.fromarray(np.dstack([out_rgb, out_alpha]).astype(np.uint8), 'RGBA')


def bleed_color(pixels: np.ndarray, min_alpha: int = 25, iterations: int = 8) -> np.ndarray:
    """Spread colour into (nearly) transparent pixels so a forced-opaque edge is never black."""
    rgb = pixels[..., :3].astype(np.float32).copy()
    alpha = pixels[..., 3]
    known = alpha >= min_alpha
    if known.all():
        return pixels
    shifts = ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1))
    for _ in range(iterations):
        if known.all():
            break
        acc = np.zeros_like(rgb)
        count = np.zeros(alpha.shape, np.float32)
        for dy, dx in shifts:
            neigh = np.roll(np.roll(known, dy, 0), dx, 1)
            acc += np.roll(np.roll(rgb, dy, 0), dx, 1) * neigh[..., None]
            count += neigh
        grow = (~known) & (count > 0)
        if not grow.any():
            break
        rgb[grow] = acc[grow] / count[grow][..., None]
        known |= grow
    out = pixels.copy()
    out[..., :3] = np.clip(rgb, 0, 255).astype(np.uint8)
    return out


def style_glyph(image: Image.Image, sharpen: float = 0.0, contrast: float = 1.0,
                gamma: float = 1.0, white: float = 0.0, glow: float = 0.0,
                glow_color=(200, 220, 255), blur: float = 0.035,
                sharpen_radius: float = 0.012, darken: float = 1.0,
                shadow: float = 0.0) -> Image.Image:
    """Vanilla glyph look: crisper line work, brighter core and a soft halo.

    `shadow` adds a black halo instead of the glow (the unselected/disabled state).
    """
    from PIL import ImageFilter

    px = np.asarray(image).astype(np.float32)
    visible = px[..., 3] > 20
    if sharpen:
        soft = np.asarray(Image.fromarray(px[..., :3].astype(np.uint8), 'RGB')
                          .filter(ImageFilter.GaussianBlur(max(1.0, image.width * sharpen_radius)))
                          ).astype(np.float32)
        px[..., :3] = np.clip(px[..., :3] + (px[..., :3] - soft) * sharpen, 0, 255)
    if contrast != 1.0 and visible.any():
        mean = px[visible][:, :3].mean()
        px[..., :3] = np.clip((px[..., :3] - mean) * contrast + mean, 0, 255)
    if gamma != 1.0:
        px[..., :3] = np.clip(255.0 * (px[..., :3] / 255.0) ** gamma, 0, 255)
    if white > 0:
        px[..., :3] = np.clip(px[..., :3] * (1 - white) + 255.0 * white, 0, 255)
    if darken != 1.0:
        px[..., :3] = np.clip(px[..., :3] * darken, 0, 255)

    if glow > 0 or shadow > 0:
        alpha = Image.fromarray(px[..., 3].astype(np.uint8), 'L').filter(
            ImageFilter.GaussianBlur(max(1.2, image.width * blur)))
        halo = np.asarray(alpha).astype(np.float32) / 255.0
        base = np.zeros_like(px)
        base[..., :3] = glow_color if glow > 0 else 0.0
        base[..., 3] = halo * 255.0 * (glow if glow > 0 else shadow)
        g = px[..., 3:4] / 255.0
        rgb = px[..., :3] * g + base[..., :3] * (1 - g)
        al = g[..., 0] + base[..., 3] / 255.0 * (1 - g[..., 0])
        px = np.dstack([rgb, al[..., None] * 255])
    return Image.fromarray(np.clip(px, 0, 255).astype(np.uint8), 'RGBA')


def render(rgba: np.ndarray, box: tuple[int, int, int, int], crop_box: tuple[int, int, int, int],
           size: int, fill: float, shift: float = 0.0, fade=0, brightness: float = 1.0,
           disc: bool = False, solid: bool = False, raw: np.ndarray | None = None,
           soft: bool = False, tint=None, tint_gradient=None, alpha_scale: float = 1.0) -> Image.Image:
    """Scale the icon so its box takes `fill` of the canvas and composite it centred.

    `raw` is the untouched sheet colour (RGB). Solid ability plates use it directly:
    un-premultiplying white highlights against the white page only corrupts them
    (they are opaque art, not background).
    """
    x0, y0, x1, y1 = box
    scale = size * fill / max(x1 - x0, y1 - y0)
    cx0, cy0, cx1, cy1 = crop_box
    sub = rgba[cy0:cy1, cx0:cx1].copy()
    edges = fade if isinstance(fade, tuple) else ((fade,) * 4 if fade else (0, 0, 0, 0))
    if any(edges):
        soft = edge_fade(sub[..., 3].astype(np.float32) / 255.0, edges)
        sub[..., 3] = (soft * 255).astype(np.uint8)
    if brightness != 1.0:
        sub[..., :3] = np.clip(sub[..., :3].astype(np.float32) * brightness, 0, 255).astype(np.uint8)
    if tint is not None:
        sub[..., :3] = np.clip(sub[..., :3].astype(np.float32) * np.array(tint, np.float32), 0, 255).astype(np.uint8)
    if tint_gradient is not None:
        # extra multiplier that grows towards the bottom (vanilla glyphs get bluer at the bottom)
        height = sub.shape[0]
        ty = np.linspace(0.0, 1.0, height, endpoint=False)[:, None, None]
        factor = 1.0 + (np.array(tint_gradient, np.float32) - 1.0) * ty
        sub[..., :3] = np.clip(sub[..., :3].astype(np.float32) * factor, 0, 255).astype(np.uint8)
    if alpha_scale != 1.0:
        sub[..., 3] = np.clip(sub[..., 3].astype(np.float32) * alpha_scale, 0, 255).astype(np.uint8)

    width = max(1, round(sub.shape[1] * scale))
    height = max(1, round(sub.shape[0] * scale))
    crop = resize_premultiplied(sub, width, height)

    # box centre relative to the crop, then to the output canvas
    bx = (x0 + x1) / 2 - cx0
    by = (y0 + y1) / 2 - cy0
    left = round(size / 2 - bx * scale)
    top = round(size / 2 - by * scale + shift * size)

    canvas = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    canvas.alpha_composite(crop, (left, top))

    if disc:
        pixels = np.asarray(canvas)
        pixels = bleed_color(pixels)
        # clean coin: opaque inside the circle, hard antialiased edge, no outer haze
        pixels = pixels.astype(np.float32)
        pixels[..., 3:4] = disc_alpha(size, size / 2 - 0.5)[..., None] * 255.0
        canvas = Image.fromarray(pixels.astype(np.uint8), 'RGBA')
    elif solid:
        yy, xx = np.mgrid[0:size, 0:size]
        dist = np.hypot(xx + 0.5 - size / 2, yy + 0.5 - size / 2)
        outer, rim, glow = icon_frame(size)
        plate = outer - rim

        # the plate is opaque art: take the sheet colour as is (white highlights!) and
        # only fall back to the un-premultiplied canvas outside the plate
        if raw is not None:
            raw_crop = Image.fromarray(raw[cy0:cy1, cx0:cx1].astype(np.uint8), 'RGB')
            if brightness != 1.0:
                arr = np.clip(np.asarray(raw_crop, np.float32) * brightness, 0, 255).astype(np.uint8)
                raw_crop = Image.fromarray(arr, 'RGB')
            raw_crop = raw_crop.resize((width, height), Image.BOX)
            art = Image.new('RGB', (size, size), (0, 0, 0))
            art.paste(raw_crop, (left, top))
            art_rgb = np.asarray(art, np.float32)
        else:
            art_rgb = bleed_color(np.asarray(canvas))[..., :3].astype(np.float32)

        # layers, bottom to top: blue halo -> art (opaque plate) -> hairline light rim
        t = np.clip((dist - outer) / glow, 0.0, 1.0)
        glow_a = np.where(dist > outer, np.clip(60.0 * (1.0 - t) ** 1.2, 0.0, 60.0) / 255.0, 0.0)

        art_cov = np.clip((plate - dist) / 0.7 + 0.5, 0.0, 1.0)
        rim_cov = (np.clip((dist - (plate - 0.35)) / 0.7, 0.0, 1.0) *
                   np.clip((outer + 0.35 - dist) / 0.7, 0.0, 1.0))

        # vanilla icons are not fully opaque: dark plate ~85 %, bright art ~100 %
        plate_a = np.clip((215.0 + 0.16 * art_rgb.mean(axis=2)) / 255.0, 0.0, 1.0) if soft else 1.0
        art_rgb = art_rgb.copy()
        if soft:
            # vertical vignette: vanilla plates get darker and slightly more transparent
            # towards the bottom (measured 255 -> ~200 alpha, luma x0.5); the rim is untouched
            ty = np.clip((yy - (size / 2 - outer)) / (2 * outer), 0.0, 1.0)
            art_rgb *= (1.0 - 0.26 * ty[..., None] ** 1.3)
            plate_a = plate_a * (1.0 - 0.15 * ty)

        out_rgb = np.zeros((size, size, 3), np.float32)
        out_rgb[:] = (45.0, 80.0, 195.0)
        out_a = glow_a.copy()

        for layer_rgb, layer_a in (
            (art_rgb, art_cov * plate_a),
            (np.broadcast_to(np.array([232.0, 236.0, 246.0], np.float32), (size, size, 3)), rim_cov),
        ):
            out_rgb = layer_rgb * layer_a[..., None] + out_rgb * (1.0 - layer_a[..., None])
            out_a = layer_a + out_a * (1.0 - layer_a)

        pixels = np.dstack([out_rgb, out_a * 255.0])
        canvas = Image.fromarray(np.clip(pixels, 0, 255).astype(np.uint8), 'RGBA')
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
    parser.add_argument('--only', help='comma-separated output names to rebuild (skips previews)')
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
            rgb = np.asarray(Image.open(paths[name]).convert('RGB')).astype(np.float32)
            rgb = despeckle(rgb)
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
    only = {s.strip() for s in args.only.split(',')} if args.only else None
    made: list[tuple[str, Image.Image]] = []
    for spec in SPEC:
        if only is not None and spec['out'] not in only:
            continue
        sheet = resolve(spec['src'])
        if sheet is None:
            print(f"  ! {spec['src']} not found, skipped")
            continue
        rgb, alpha, tiles = sheet_data(sheet, spec.get('threshold') or args.threshold)
        tile = spec.get('tile', 0)
        if tile >= len(tiles):
            print(f"  ! {sheet}: tile {tile} missing, skipped")
            continue

        height, width = alpha.shape
        tile_box = tiles[tile]
        crop_box = crop_bounds(tile_box, tiles, alpha.shape, spec.get('pad', 0.12))
        zoom = spec.get('zoom', 0.0)
        if zoom:
            crop_box = inset(crop_box, zoom)

        fit = spec.get('fit', 'content')
        if fit == 'image':
            box = (0, 0, width, height)
            crop_box = box
        elif fit == 'crop':
            box = crop_box
        else:
            box = content_box(alpha)
            box = (max(box[0], tile_box[0]), max(box[1], tile_box[1]),
                   min(box[2], tile_box[2]), min(box[3], tile_box[3]))

        rgba = np.dstack([unpremultiply(rgb, alpha), alpha * 255]).astype(np.uint8)
        image = render(rgba, box, crop_box, spec['size'], spec.get('fill', 1.0),
                       spec.get('shift', 0.0), spec.get('fade', 0), spec.get('brightness', 1.0),
                       spec.get('disc', False), spec.get('solid', False), raw=rgb,
                       soft=spec.get('soft', False), tint=spec.get('tint'),
                       tint_gradient=spec.get('tint_gradient'),
                       alpha_scale=spec.get('alpha_scale', 1.0))
        target = out / spec['out']
        target.parent.mkdir(parents=True, exist_ok=True)
        if spec.get('style'):
            image = style_glyph(image, **spec['style'])
        save_png(image, target)
        made.append((target.name, image))
        print(f"  {sheet}[{tile}] -> {target.name} {image.width}x{image.height}")
    if only is None:
        preview(made, out)
    print(f'done -> {out}')


if __name__ == '__main__':
    main()
