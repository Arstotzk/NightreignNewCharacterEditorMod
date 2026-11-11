"""Grab screen frames at a fixed interval and save one contact sheet.

usage: python scripts/burst.py <out.png> <frames> <interval_ms> [delay_ms]
Start it in the background, then send input (scripts/game-input.ps1).
"""
import sys, time
from PIL import Image, ImageGrab, ImageDraw
out, n, iv = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]) / 1000
time.sleep((int(sys.argv[4]) if len(sys.argv) > 4 else 0) / 1000)
frames, t0 = [], time.time()
for i in range(n):
    frames.append((time.time() - t0, ImageGrab.grab().resize((384, 216))))
    time.sleep(max(0, t0 + (i + 1) * iv - time.time()))
cols = 6
sheet = Image.new('RGB', (384 * cols, 216 * ((n + cols - 1) // cols)))
for i, (t, im) in enumerate(frames):
    ImageDraw.Draw(im).text((4, 4), f'{t:.2f}s', fill=(255, 255, 0))
    sheet.paste(im, ((i % cols) * 384, (i // cols) * 216))
sheet.save(out)
