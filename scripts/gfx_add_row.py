#!/usr/bin/env python3
"""Duplicate a row of Item_* place-objects inside FFDec GFX XML.

Usage:
  python gfx_add_row.py <in.xml> <out.xml> --sprites 80,91 --from-row 0 --to-row 2 --y 4160
"""
import argparse
import copy
import xml.etree.ElementTree as ET


def add_row(root, sprite_ids, from_row, to_row, y):
    changed = []
    for sprite in root.iter("item"):
        if sprite.get("type") != "DefineSpriteTag":
            continue
        if int(sprite.get("spriteId", "-1")) not in sprite_ids:
            continue

        sub = sprite.find("subTags")
        if sub is None:
            continue

        prefix = f"Item_{from_row}_"
        copies = []
        for item in list(sub):
            if item.get("type") != "PlaceObject2Tag":
                continue
            name = item.get("name", "")
            if not name.startswith(prefix):
                continue
            clone = copy.deepcopy(item)
            col = name[len(prefix):]
            clone.set("name", f"Item_{to_row}_{col}")
            clone.set("depth", str(int(item.get("depth", "0")) + 1000))
            matrix = clone.find("matrix")
            if matrix is not None:
                matrix.set("translateY", str(y))
            copies.append(clone)

        if copies:
            show_frame = sub.find("item[@type='ShowFrameTag']")
            index = list(sub).index(show_frame) if show_frame is not None else len(sub)
            for offset, clone in enumerate(copies):
                sub.insert(index + offset, clone)
            changed.append((sprite.get("spriteId"), len(copies)))

    return changed


def move_ready_button(root, dy):
    # The top-level Button is the co-op confirmation, not the per-slot Ready badge.
    buttons = root.findall("./tags/item[@type='PlaceObject2Tag'][@name='Button'][@characterId='77']")
    if len(buttons) != 1 or buttons[0].find("matrix") is None:
        raise ValueError("Co-op ready button placement not found")
    matrix = buttons[0].find("matrix")
    matrix.set("translateY", str(int(matrix.attrib["translateY"]) + dy))


def add_battle_record_row(root):
    page = root.find(".//item[@type='DefineSpriteTag'][@spriteId='50']/subTags")
    if page is None:
        raise ValueError("Battle Record page not found")
    column = page.find("item[@name='H']")
    if column is None:
        raise ValueError("Battle Record hero column not found")
    rows = root.find(f".//item[@spriteId='{column.attrib['characterId']}']/subTags")
    if rows is None:
        raise ValueError("Battle Record hero rows not found")
    last = rows.find("item[@name='I9']")
    before = rows.find("item[@name='I8']")
    frame = rows.find("item[@type='ShowFrameTag']")
    if last is None or before is None or frame is None or rows.find("item[@name='I10']") is not None:
        raise ValueError("Unexpected Battle Record hero row layout")
    clone = copy.deepcopy(last)
    clone.set("name", "I10")
    clone.set("depth", str(1 + max(int(item.get("depth", "0")) for item in rows)))
    matrix = clone.find("matrix")
    y = 2 * int(matrix.attrib["translateY"]) - int(before.find("matrix").attrib["translateY"])
    matrix.set("translateY", str(y))
    matrix.set("nTranslateBits", str(y.bit_length() + 1))
    rows.insert(list(rows).index(frame), clone)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("input")
    parser.add_argument("output")
    parser.add_argument("--sprites", default="80,91")
    parser.add_argument("--from-row", type=int, default=0)
    parser.add_argument("--to-row", type=int, default=2)
    parser.add_argument("--y", type=int, default=4160)
    parser.add_argument("--ready-dy", type=int, default=0)
    parser.add_argument("--battle-record", action="store_true")
    args = parser.parse_args()

    tree = ET.parse(args.input)
    if args.battle_record:
        add_battle_record_row(tree.getroot())
        changed = "Battle Record"
    else:
        sprite_ids = {int(x) for x in args.sprites.split(",") if x.strip()}
        changed = add_row(tree.getroot(), sprite_ids, args.from_row, args.to_row, args.y)
        if args.ready_dy:
            move_ready_button(tree.getroot(), args.ready_dy)
    tree.write(args.output, encoding="UTF-8", xml_declaration=True)
    print("changed:", changed)


if __name__ == "__main__":
    main()
