#!/usr/bin/env python3
"""Detect the current Nightreign screen and optionally wait for a state.

Usage:
  python game_state.py
  python game_state.py --image research/screen_stage1_06.png
  python game_state.py --wait hub --timeout 30
"""
import argparse
import time
from pathlib import Path

from PIL import Image, ImageChops, ImageGrab, ImageStat

ROOT = Path(__file__).resolve().parent.parent
REF_DIR = Path(__file__).resolve().parent / "refs"
SIZE = (128, 32)

# Crop boxes in 1920x1080 coordinates. They are scaled for other resolutions.
CROPS = {
    "title": (760, 830, 1160, 880),
    "dialog": (450, 300, 1470, 780),
    "mainmenu": (860, 780, 1060, 960),
    "hub": (1660, 990, 1900, 1050),
    "charselect": (80, 20, 420, 100),
}


def load_refs():
    refs = {}
    for name in CROPS:
        path = REF_DIR / f"{name}.png"
        if path.exists():
            refs[name] = Image.open(path).convert("L")
    return refs


def crop_screen(screen, box):
    width, height = screen.size
    sx, sy = width / 1920.0, height / 1080.0
    x1, y1, x2, y2 = box
    return screen.crop((int(x1 * sx), int(y1 * sy), int(x2 * sx), int(y2 * sy))).convert("L").resize(SIZE)


def score(ref, live):
    diff = ImageChops.difference(ref, live)
    return ImageStat.Stat(diff).mean[0]


def detect(screen, refs):
    scores = {}
    for name, ref in refs.items():
        scores[name] = score(ref, crop_screen(screen, CROPS[name]))
    best = min(scores, key=scores.get)
    return best, scores


def capture():
    return ImageGrab.grab()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--image", help="detect a saved screenshot instead of the live screen")
    parser.add_argument("--wait", help="state to wait for")
    parser.add_argument("--timeout", type=float, default=30.0)
    parser.add_argument("--interval", type=float, default=0.12)
    parser.add_argument("--threshold", type=float, default=12.0)
    parser.add_argument("--quiet", action="store_true")
    args = parser.parse_args()

    refs = load_refs()
    if not refs:
        raise SystemExit("no reference crops found; run scripts/make_game_refs.py")

    if args.image:
        screen = Image.open(args.image)
        best, scores = detect(screen, refs)
        print(best, {k: round(v, 2) for k, v in sorted(scores.items(), key=lambda x: x[1])})
        return

    if args.wait:
        wanted = {s.strip() for s in args.wait.split(",") if s.strip()}
        started = time.time()
        deadline = started + args.timeout
        while time.time() < deadline:
            best, scores = detect(capture(), refs)
            if best in wanted and scores[best] <= args.threshold:
                if not args.quiet:
                    print(f"{best} after {time.time() - started:.2f}s (score {scores[best]:.2f})")
                else:
                    print(best)
                return
            time.sleep(args.interval)
        best, scores = detect(capture(), refs)
        raise SystemExit(
            f"timeout waiting for {args.wait}; best={best} "
            f"{ {k: round(v, 2) for k, v in sorted(scores.items(), key=lambda x: x[1])} }"
        )

    best, scores = detect(capture(), refs)
    print(best, {k: round(v, 2) for k, v in sorted(scores.items(), key=lambda x: x[1])})


if __name__ == "__main__":
    main()
