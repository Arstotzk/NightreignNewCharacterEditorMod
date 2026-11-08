#!/usr/bin/env python3
"""Build small grayscale reference crops for scripts/game_state.py."""
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
REFS = {
    "title":     ("research/screen_stage1_01.png", (760, 830, 1160, 880)),
    "dialog":    ("research/screen_stage1_03.png", (450, 300, 1470, 780)),
    "mainmenu":  ("research/screen_stage1_05.png", (860, 780, 1060, 960)),
    "hub":       ("research/screen_stage1_06.png", (1660, 990, 1900, 1050)),
    "charselect":("research/screen_3row_02.png",   (80, 20, 420, 100)),
}
SIZE = (128, 32)


def main():
    out = ROOT / "scripts" / "refs"
    out.mkdir(parents=True, exist_ok=True)
    for name, (src, box) in REFS.items():
        path = ROOT / src
        if not path.exists():
            print(f"missing source: {path}")
            continue
        image = Image.open(path)
        scale = image.width / 1920.0
        scaled = tuple(int(v * scale) for v in box)
        image = image.convert("L").crop(scaled).resize(SIZE)
        target = out / f"{name}.png"
        image.save(target)
        print(f"{name}: {target}")


if __name__ == "__main__":
    main()
