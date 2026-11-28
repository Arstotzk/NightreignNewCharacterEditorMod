"""Register a private special-weapon animation category in a CMSG graph."""

import argparse
from pathlib import Path

from port_cuervo_airjump import Tag


def clone(source, output, clips, original, target):
    graph = Tag(source)
    strings = graph.find("hkbBehaviorGraphStringData")
    name_array = graph.get(strings, "animationNames")
    names = graph.array(name_array)
    assert not any(Path(graph.text(name).replace("\\", "/")).stem.startswith(target)
                   for name in names), f"{target} is already in the animation graph"

    bindings = {}
    new_paths = []
    for index, name in enumerate(names):
        path = graph.text(name)
        stem = Path(path.replace("\\", "/")).stem
        if stem in clips:
            bindings[index] = len(names) + len(new_paths)
            category_dir = f"\\{original.rstrip('_')}\\"
            target_dir = f"\\{target.rstrip('_')}\\"
            new_paths.append(graph.replace_text(name, path.replace(category_dir, target_dir).replace(original, target)))
    assert new_paths and len(names) + len(new_paths) < 32767
    graph.put(strings, "animationNames", graph.append_references(name_array, new_paths))

    original_items = range(len(graph.items))
    variants = {}
    selectors = {}
    for item in original_items:
        if graph.kind(item) != "CustomManualSelectorGenerator" or graph.items[item][2] != 1:
            continue
        array = graph.get(item, "generators")
        if not array:
            continue
        if array not in selectors:
            options = []
            for clip in graph.array(array):
                if not clip or graph.kind(clip) != "hkbClipGenerator":
                    continue
                animation = graph.get(clip, "animationName")
                name = graph.text(animation)
                if not name.startswith(original):
                    continue
                assert name in clips, f"Missing HKX for {name}"
                if clip not in variants:
                    binding = graph.get(clip, "animationInternalId", "<h")
                    copied = graph.append_like(clip, graph.raw(clip), clone_patches=True)
                    graph.put(copied, "animationName", graph.replace_text(animation, name.replace(original, target)))
                    label = graph.get(clip, "name")
                    graph.put(copied, "name", graph.replace_text(label, graph.text(label).replace(original, target)))
                    graph.put(copied, "animationInternalId", bindings[binding], "<h")
                    variants[clip] = copied
                options.append(variants[clip])
            selectors[array] = graph.append_references(array, options) if options else array
        graph.put(item, "generators", selectors[array])
    assert variants, f"No CMSG clips for {original}"
    graph.save(output)

    written = Tag(output)
    written_names = written.array(written.get(strings, "animationNames"))
    for copied in variants.values():
        name = written.text(written.get(copied, "animationName"))
        binding = written.get(copied, "animationInternalId", "<h")
        assert written.text(written_names[binding]).endswith(name + ".hkx")
    for old, new in selectors.items():
        if new != old:
            assert written.array(new)[:len(written.array(old))] == written.array(old)
    print(f"{target}: {len(variants)} clip generators in "
          f"{sum(old != new for old, new in selectors.items())} selector arrays")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("input", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("clips", type=Path)
    parser.add_argument("original")
    parser.add_argument("target")
    args = parser.parse_args()
    clone(args.input, args.output, set(args.clips.read_text(encoding="utf-8").splitlines()),
          args.original, args.target)
