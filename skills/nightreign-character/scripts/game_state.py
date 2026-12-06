#!/usr/bin/env python3
"""Match Nightreign screens against locally captured reference crops."""

import argparse
import time
from pathlib import Path

from PIL import Image, ImageChops, ImageGrab, ImageStat


SIZE = (128, 32)
MIN_SCORE_GAP = 1.0
CROPS = {
    "hub": (1660, 990, 1900, 1050),
    "charselect": (80, 20, 420, 100),
}


def crop_screen(screen, box):
    width, height = screen.size
    left, top, right, bottom = box
    scaled = (
        left * width // 1920,
        top * height // 1080,
        right * width // 1920,
        bottom * height // 1080,
    )
    return screen.crop(scaled).convert("L").resize(SIZE)


def load_refs(directory):
    refs = {}
    for state in CROPS:
        path = directory / f"{state}.png"
        if not path.is_file():
            raise SystemExit(f"Missing reference: {path}")
        with Image.open(path) as image:
            if image.size != SIZE:
                raise SystemExit(f"Invalid reference crop size: {path}")
            refs[state] = image.convert("L")
    return refs


def detect(screen, refs):
    scores = {}
    for state, reference in refs.items():
        diff = ImageChops.difference(reference, crop_screen(screen, CROPS[state]))
        scores[state] = ImageStat.Stat(diff).mean[0]
    return min(scores, key=scores.get), scores


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--refs", type=Path, required=True)
    parser.add_argument("--image", type=Path, help="use a local screenshot as input")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--learn", choices=CROPS)
    mode.add_argument("--wait", choices=CROPS)
    parser.add_argument("--timeout", type=float, default=15)
    parser.add_argument("--threshold", type=float, default=12)
    parser.add_argument("--screenshot", type=Path)
    args = parser.parse_args()
    if args.learn:
        if args.image is None:
            parser.error("--learn requires a screenshot supplied with --image")
        args.refs.mkdir(parents=True, exist_ok=True)
        with Image.open(args.image) as screen:
            crop_screen(screen, CROPS[args.learn]).save(args.refs / f"{args.learn}.png")
        return

    refs = load_refs(args.refs)
    deadline = time.monotonic() + args.timeout
    while True:
        screen = Image.open(args.image) if args.image else ImageGrab.grab()
        with screen:
            best, scores = detect(screen, refs)
            closest_scores = sorted(scores.values())
            score_gap = closest_scores[1] - closest_scores[0]
            if best == args.wait and scores[best] <= args.threshold and score_gap >= MIN_SCORE_GAP:
                if args.screenshot:
                    screen.save(args.screenshot)
                print(f"{best} (score {scores[best]:.2f})")
                return
        if args.image or time.monotonic() >= deadline:
            detail = ", ".join(f"{state}={score:.2f}" for state, score in scores.items())
            hint = "; ambiguous match" if score_gap < MIN_SCORE_GAP else ""
            raise SystemExit(f"Expected {args.wait}; best={best} ({detail}){hint}")
        time.sleep(0.2)


if __name__ == "__main__":
    main()
