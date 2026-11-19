"""Extend the Visual Codex HeroImage timeline to cover custom hero IDs."""
import argparse
import copy
import json
import xml.etree.ElementTree as ET
from pathlib import Path


def sprite_name(slot):
    return f'MENU_Ch_Mod_{slot:02d}'


def custom_heroes(report):
    return sorted((hero for hero in report['Heroes'] if hero['Slot'] > 10),
                  key=lambda hero: hero['Slot'])


def artwork(hero):
    config = Path(hero['Config'])
    assets = {key.lower(): value for key, value in
              (json.loads(config.read_text(encoding='utf-8-sig')).get('assets') or {}).items()}
    for key in ('codex', 'garb', 'portrait'):
        if assets.get(key):
            path = config.parent / assets[key]
            if path.is_file():
                return path
    return None


def add_frames(root, heroes):
    if not heroes:
        return 0
    tags = root.find('tags')
    instance = tags.find(".//item[@name='HeroImage']")
    sprite = tags.find(f"item[@spriteId='{instance.get('characterId')}']")
    timeline = sprite.find('subTags')
    template = tags.find("item[@exportName='MENU_Ch_10']")
    last_image = list(timeline)[-2]
    if (sprite.get('frameCount') != '10'
            or last_image.get('characterId') != template.get('characterID')
            or timeline[-1].get('type') != 'ShowFrameTag'):
        raise ValueError('Unexpected vanilla Codex HeroImage timeline')

    # Allocate IDs above existing definitions and imported characters.
    fields = ('characterID', 'characterId', 'spriteId', 'shapeId', 'imageID', 'fontID', 'tagId')
    next_id = 1 + max(int(tag.attrib[field]) for tag in tags.iter('item')
                      for field in fields if field in tag.attrib)
    insert_at = list(tags).index(template)
    by_slot = {hero['Slot']: hero for hero in heroes}
    has_image = True
    last_slot = max(by_slot)
    for slot in range(11, last_slot + 1):
        if has_image:
            ET.SubElement(timeline, 'item', type='RemoveObject2Tag', depth=last_image.get('depth'),
                          forceWriteAsLong='false')
        hero = by_slot.get(slot)
        has_image = hero is not None and artwork(hero) is not None
        if has_image:
            image = copy.deepcopy(template)
            name = sprite_name(slot)
            image.attrib.update(characterID=str(next_id), imageID=str(next_id),
                                exportName=name, fileName=f'{name}.tga')
            tags.insert(insert_at, image)
            insert_at += 1
            placement = copy.deepcopy(last_image)
            placement.set('characterId', str(next_id))
            timeline.append(placement)
            next_id += 1
        ET.SubElement(timeline, 'item', type='ShowFrameTag', forceWriteAsLong='false')
    sprite.set('frameCount', str(last_slot))
    return last_slot - 10


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('input', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--report', type=Path, required=True)
    args = parser.parse_args()
    tree = ET.parse(args.input)
    report = json.loads(args.report.read_text(encoding='utf-8-sig'))
    frames = add_frames(tree.getroot(), custom_heroes(report))
    tree.write(args.output, encoding='UTF-8', xml_declaration=True)
    print(f'Codex: {frames} custom hero frame(s)')


if __name__ == '__main__':
    main()
