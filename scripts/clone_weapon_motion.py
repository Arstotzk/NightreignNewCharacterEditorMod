"""Register a private special-weapon animation category in a CMSG graph."""

import argparse
from collections import defaultdict
from pathlib import Path

from port_cuervo_airjump import Tag


def selectors(graph):
    for item in range(len(graph.items)):
        if graph.kind(item) == "CustomManualSelectorGenerator" and graph.items[item][2] == 1:
            array = graph.get(item, "generators")
            if array:
                yield item, array


def clip_name(graph, item):
    if item and graph.kind(item) == "hkbClipGenerator":
        return graph.text(graph.get(item, "animationName"))
    return ""


def import_selectors(graph, donor, clips, original, target, names, name_array):
    donor_strings = donor.find("hkbBehaviorGraphStringData")
    donor_names = donor.array(donor.get(donor_strings, "animationNames"))
    base_selectors = defaultdict(list)
    for item, array in selectors(graph):
        base_selectors[graph.text(graph.get(item, "name"))].append(array)

    paths, bindings, variants = [], {}, {}
    additions = defaultdict(dict)
    for item, array in selectors(donor):
        options = [(clip_name(donor, clip), clip) for clip in donor.array(array)]
        wanted = [(name, clip) for name, clip in options if name.startswith(original)]
        if not wanted:
            continue
        label = donor.text(donor.get(item, "name"))
        matches = base_selectors[label]
        if len(matches) != 1:
            raise ValueError(f"Expected one base selector named {label}, found {len(matches)}")
        base_array = matches[0]
        for name, clip in wanted:
            if name not in clips or donor.get(clip, "triggers"):
                raise ValueError(f"Unavailable or unsupported donor clip: {label}/{name}")
            binding_set = donor.get(clip, "variableBindingSet")
            sibling_names = {n for n, other in options if n and donor.get(other, "variableBindingSet") == binding_set}
            template = next((other for other in graph.array(base_array)
                             if clip_name(graph, other) in sibling_names and not graph.get(other, "triggers")
                             and bool(graph.get(other, "variableBindingSet")) == bool(binding_set)), None)
            if template is None:
                raise ValueError(f"No equivalent base clip in {label} for {name}")

            binding = donor.get(clip, "animationInternalId", "<h")
            if binding not in bindings:
                path = donor.text(donor_names[binding])
                if not path.endswith(name + ".hkx"):
                    raise ValueError(f"Invalid donor animation binding for {name}")
                bindings[binding] = len(names) + len(paths)
                path = path.replace(f"\\{original[:-1]}\\", f"\\{target[:-1]}\\").replace(original, target)
                paths.append(graph.replace_text(names[0], path))
            key = (clip, template)
            if key not in variants:
                copied = graph.append_like(template, graph.raw(template), clone_patches=True)
                for field, fmt in (("userData", "<Q"), ("userPartitionMask", "<I"), ("cropStartAmountLocalTime", "<f"),
                                   ("cropEndAmountLocalTime", "<f"), ("startTime", "<f"), ("playbackSpeed", "<f"),
                                   ("enforcedDuration", "<f"), ("userControlledTimeFraction", "<f"),
                                   ("mode", "<B"), ("flags", "<B")):
                    graph.put(copied, field, donor.get(clip, field, fmt), fmt)
                graph.put(copied, "animationName", graph.replace_text(graph.get(template, "animationName"), name.replace(original, target)))
                clip_label = donor.text(donor.get(clip, "name")).replace(original, target)
                graph.put(copied, "name", graph.replace_text(graph.get(template, "name"), clip_label))
                graph.put(copied, "animationInternalId", bindings[binding], "<h")
                variants[key] = copied
            additions[base_array][name] = variants[key]

    if not paths or len(names) + len(paths) >= 32767:
        raise ValueError(f"Cannot register donor animations for {original}")
    graph.put(graph.find("hkbBehaviorGraphStringData"), "animationNames", graph.append_references(name_array, paths))
    arrays = {array: graph.append_references(array, list(entries.values())) for array, entries in additions.items()}
    for item, array in selectors(graph):
        if array in arrays:
            graph.put(item, "generators", arrays[array])
    return variants, arrays


def clone(source, output, clips, original, target, graph_donor=None):
    graph = Tag(source)
    strings = graph.find("hkbBehaviorGraphStringData")
    name_array = graph.get(strings, "animationNames")
    names = graph.array(name_array)
    assert not any(Path(graph.text(name).replace("\\", "/")).stem.startswith(target)
                   for name in names), f"{target} is already in the animation graph"

    if graph_donor:
        variants, arrays = import_selectors(graph, Tag(graph_donor), clips, original, target, names, name_array)
    else:
        variants, arrays = clone_selectors(graph, clips, original, target, names, name_array)
    assert variants, f"No CMSG clips for {original}"
    graph.save(output)

    written = Tag(output)
    written_names = written.array(written.get(strings, "animationNames"))
    for copied in variants.values():
        name = written.text(written.get(copied, "animationName"))
        binding = written.get(copied, "animationInternalId", "<h")
        assert written.text(written_names[binding]).endswith(name + ".hkx")
    for old, new in arrays.items():
        if new != old:
            assert written.array(new)[:len(written.array(old))] == written.array(old)
    print(f"{target}: {len(variants)} clip generators in "
          f"{sum(old != new for old, new in arrays.items())} selector arrays")


def clone_selectors(graph, clips, original, target, names, name_array):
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
    graph.put(graph.find("hkbBehaviorGraphStringData"), "animationNames", graph.append_references(name_array, new_paths))

    variants = {}
    arrays = {}
    for item, array in selectors(graph):
        if array not in arrays:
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
            arrays[array] = graph.append_references(array, options) if options else array
        graph.put(item, "generators", arrays[array])
    return variants, arrays


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("input", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("clips", type=Path)
    parser.add_argument("original")
    parser.add_argument("target")
    parser.add_argument("--graph-donor", type=Path)
    args = parser.parse_args()
    clone(args.input, args.output, set(args.clips.read_text(encoding="utf-8").splitlines()),
          args.original, args.target, args.graph_donor)
