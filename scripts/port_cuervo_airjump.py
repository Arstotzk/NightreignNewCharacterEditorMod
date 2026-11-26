"""Offline, version-specific Duskbloods Air Jump -> Nightreign test asset port."""

import argparse
import bisect
import hashlib
import math
from pathlib import Path
import struct


CLIP = "a000_022001"
BASE = "a000_202410"
TEST = "a000_202499"
TEST_ID = 202499
DASH_ID = 202990
DASH_ANGLES = (0, 45, 90, 135, 180, -135, -90, -45)
WALL_VARIANTS = {202410: 202980, 202411: 202981, 202420: 202982}
STATIONARY_FOLLOWUPS = (202983, 202984)
WALL_KICK_FRAMES = 32
FIRST_WALL_KICK_FRAMES = 21
CHAIN_STATE = "WallJumpCancelLate"
CHAIN_EVENT = "W_WallJumpCancelLate"
# The former clip peaked at 3.64 before the legacy x2 movement multiplier.
# Use an authored peak above that, now with the custom HKS multiplier fixed at 1.
DEFAULT_HEIGHT = 16.8
DEFAULT_DISTANCE = 12.0


def extract_nup(path, work):
    wanted = {"c0000.anibnd.dcx", "c0000_a000_lo.anibnd.dcx", "c0000_a000_md.anibnd.dcx"}
    work.mkdir(parents=True, exist_ok=True)
    with path.open("rb") as f:
        header = f.read(128)
        assert header[:4] == b"NUP\x01"
        toc_offset, toc_size = struct.unpack_from("<QQ", header, 8)
        assert toc_size <= 16 * 1024 * 1024
        f.seek(toc_offset)
        toc = f.read(toc_size)
        magic, packs, dirs, count, pool = struct.unpack_from("<IIQQQ", toc)
        assert magic == 0x01434F54
        for i in range(count):
            rec = 0x30 + packs * 0x40 + dirs * 0x18 + i * 0x50
            name_off, name_len, size, offset, stored = struct.unpack_from("<IIQQQ", toc, rec)
            name = toc[pool + name_off:pool + name_off + name_len].decode()
            if name not in wanted:
                continue
            assert toc[rec + 64] == 0 and size == stored <= 16 * 1024 * 1024
            f.seek(offset)
            data = f.read(size)
            assert hashlib.sha256(data).digest() == toc[rec + 32:rec + 64]
            (work / ("donor_" + name)).write_bytes(data)
            wanted.remove(name)
    if wanted:
        raise ValueError(f"Missing NUP entries: {sorted(wanted)}")


def sections(data):
    result = {}
    pos = 0
    while pos < len(data):
        hdr, name = struct.unpack_from(">I4s", data, pos)
        size = hdr & 0x0FFFFFFF
        assert 8 <= size <= len(data) - pos
        result[name] = (hdr & 0xF0000000, data[pos + 8:pos + size])
        pos += size
    return result


def join_sections(parts):
    return b"".join(struct.pack(">I4s", flags | (len(body) + 8), name) + body
                    for name, (flags, body) in parts.items())


def varints(data):
    pos = 0
    while pos < len(data):
        for bits, size, prefix in ((7, 1, 0), (14, 2, 128), (21, 3, 192), (27, 4, 224),
                                   (35, 5, 232), (40, 6, 248), (59, 8, 240), (64, 9, 249)):
            if data[pos] & ~((1 << (bits % 8)) - 1) == prefix:
                yield int.from_bytes(data[pos:pos + size], "big") & ((1 << bits) - 1)
                pos += size
                break
        else:
            raise ValueError(f"Invalid Havok varint at {pos}")


def read_types(blob):
    chunks = sections(blob)
    strings = chunks[b"TSTR"][1].decode("ascii").split("\0")
    field_names = chunks[b"FSTR"][1].decode("ascii").split("\0")
    v = varints(chunks[b"TNA1"][1])
    count = next(v)
    names = ["NULL"]
    for _ in range(1, count):
        names.append(strings[next(v)])
        for _ in range(2 * next(v)):
            next(v)

    v = varints(chunks[b"TBDY"][1])
    body = {0: (0, {}, 0, 1)}
    for _ in range(1, count):
        tid = next(v)
        if tid == 0:
            break
        parent, flags = next(v), next(v)
        for bit in (1, 2, 4):
            if flags & bit:
                next(v)
        size, align = (next(v), next(v)) if flags & 8 else (0, 1)
        if flags & 16:
            next(v)
        fields = {}
        if flags & 32:
            for _ in range(next(v) & 65535):
                name, mode, offset, typ = field_names[next(v)], next(v), next(v), next(v)
                if not mode & 1:
                    fields[name] = (offset, typ)
        if flags & 64:
            for _ in range(2 * next(v)):
                next(v)
        assert not flags & 128
        body[tid] = (parent, fields, size, align)
    return names, body


def align_up(n, align):
    return (n + align - 1) // align * align


class Tag:
    def __init__(self, path, compendium=None):
        self.top = sections(path.read_bytes())
        self.chunks = sections(self.top[b"TAG0"][1])
        assert self.chunks[b"SDKV"][1] == b"20180100"
        if compendium:
            comp = sections(sections(compendium.read_bytes())[b"TCM0"][1])
            cid = self.chunks[b"TCRF"][1][:8]
            assert any(cid == x[0] for x in struct.iter_unpack("<8s", comp[b"TCID"][1]))
            type_blob = comp[b"TYPE"][1]
        else:
            type_blob = self.chunks[b"TYPE"][1]
        self.names, self.types = read_types(type_blob)
        self.fields = {}
        self.data = bytearray(self.chunks[b"DATA"][1])
        self.index = sections(self.chunks[b"INDX"][1])
        self.items = list(struct.iter_unpack("<III", self.index[b"ITEM"][1]))
        self.patch = {}
        self.patch_at = {}
        raw = self.index[b"PTCH"][1]
        pos = 0
        while pos < len(raw):
            tid, size = struct.unpack_from("<II", raw, pos)
            pos += 8
            entries = list(struct.unpack_from(f"<{size}I", raw, pos))
            assert tid not in self.patch
            self.patch[tid] = entries
            for offset in entries:
                assert offset not in self.patch_at and offset + 8 <= len(self.data)
                self.patch_at[offset] = tid
            pos += size * 4
        assert pos == len(raw)
        self.sorted_patches = sorted(self.patch_at)

    def type_id(self, item):
        return self.items[item][0] & 0x00FFFFFF

    def kind(self, item):
        return self.names[self.type_id(item)]

    def field_map(self, tid):
        if tid not in self.fields:
            parent, fields, _, _ = self.types[tid]
            self.fields[tid] = (self.field_map(parent) if parent else {}) | fields
        return self.fields[tid]

    def field_offset(self, item, name):
        return self.items[item][1] + self.field_map(self.type_id(item))[name][0]

    def get(self, item, name, fmt="<I"):
        return struct.unpack_from(fmt, self.data, self.field_offset(item, name))[0]

    def put(self, item, name, val, fmt="<I"):
        struct.pack_into(fmt, self.data, self.field_offset(item, name), val)

    def find(self, kind, name=None):
        found = [i for i in range(1, len(self.items)) if self.kind(i) == kind
                 and (name is None or self.text(self.get(i, "name")) == name)]
        if len(found) != 1:
            raise ValueError(f"Expected one {kind} {name or ''}, got {len(found)}")
        return found[0]

    def stride(self, item):
        return self.layout(self.type_id(item))[0]

    def layout(self, tid):
        parent, _, size, alignment = self.types[tid]
        return self.layout(parent) if parent and not size else (size, alignment)

    def raw(self, item):
        _, pos, count = self.items[item]
        return bytes(self.data[pos:pos + self.stride(item) * count])

    def text(self, item):
        return self.raw(item).rstrip(b"\0").decode("ascii") if item else ""

    def array(self, item):
        assert self.stride(item) == 8
        return [x[0] for x in struct.iter_unpack("<Q", self.raw(item))]

    def append_like(self, item, raw, *, clone_patches=False):
        flags, old, old_count = self.items[item]
        stride = self.stride(item)
        assert stride > 0 and len(raw) % stride == 0
        new = align_up(len(self.data), max(16, self.layout(self.type_id(item))[1]))
        self.data.extend(bytes(new - len(self.data)))
        self.data.extend(raw)
        if clone_patches:
            start = bisect.bisect_left(self.sorted_patches, old)
            end = bisect.bisect_left(self.sorted_patches, old + old_count * stride)
            assert len(raw) >= old_count * stride
            for offset in self.sorted_patches[start:end]:
                self.patch[self.patch_at[offset]].append(new + offset - old)
        self.items.append((flags, new, len(raw) // stride))
        return len(self.items) - 1

    def append_references(self, item, refs):
        new = self.append_like(item, self.raw(item) + struct.pack(f"<{len(refs)}Q", *refs), clone_patches=True)
        _, old, count = self.items[item]
        patch_tid = self.patch_at[old]  # all entries are non-null pointer slots
        self.patch[patch_tid].extend(self.items[new][1] + 8 * (count + i) for i in range(len(refs)))
        return new

    def replace_leaf(self, item, raw):
        # Numeric arrays have no pointer patches in their own payload.
        old = self.items[item][1]
        assert bisect.bisect_left(self.sorted_patches, old) == bisect.bisect_left(
            self.sorted_patches, old + len(self.raw(item)))
        new = self.append_like(item, raw)
        assert new == len(self.items) - 1
        self.items[item] = self.items.pop()

    def replace_text(self, item, text):
        return self.append_like(item, text.encode("ascii") + b"\0")

    def save(self, path):
        self.data.extend(bytes(align_up(len(self.data), 16) - len(self.data)))
        self.chunks[b"DATA"] = (self.chunks[b"DATA"][0], bytes(self.data))
        self.index[b"ITEM"] = (self.index[b"ITEM"][0],
                               b"".join(struct.pack("<III", *x) for x in self.items))
        patches = b"".join(struct.pack(f"<II{len(entries)}I", tid, len(entries), *sorted(entries))
                           for tid, entries in self.patch.items())
        self.index[b"PTCH"] = (self.index[b"PTCH"][0], patches)
        self.chunks[b"INDX"] = (self.chunks[b"INDX"][0], join_sections(self.index))
        self.top[b"TAG0"] = (self.top[b"TAG0"][0], join_sections(self.chunks))
        path.write_bytes(join_sections(self.top))


def bones(tag):
    skeleton = tag.find("hkaSkeleton")
    array = tag.get(skeleton, "bones")
    _, _, count = tag.items[array]
    start = tag.field_offset(array, "name")
    return [tag.text(struct.unpack_from("<I", tag.data, start + i * tag.stride(array))[0])
            for i in range(count)]


def bind_rotation(tag, bone):
    skeleton = tag.find("hkaSkeleton")
    pose = tag.get(skeleton, "referencePose")
    assert tag.stride(pose) == 48
    return struct.unpack_from("<4f", tag.raw(pose), bone * 48 + 16)


def split_spline(raw, num_tracks, float_offset):
    """Split the one little-endian block of the confirmed donor clip.

    Mask/layout reference: SoulsAssetPipeline, SplineCompressedAnimation.cs
    (d11caf9). Preserve each quantized track without decoding/re-encoding it.
    """
    masks = [raw[i:i + 4] for i in range(0, num_tracks * 4, 4)]
    cursor = num_tracks * 4
    tracks = []

    def spline_header():
        nonlocal cursor
        n, degree = struct.unpack_from("<HB", raw, cursor)
        cursor += 3 + n + degree + 2
        assert degree <= 4 and n < 256
        return n + 1

    def vector(mask, quant):
        nonlocal cursor
        dynamic = (mask >> 4) & 7
        static = (mask & 7) & ~dynamic
        if dynamic:
            assert quant in (0, 1)
            n = spline_header()
            cursor = align_up(cursor, 4) + 8 * dynamic.bit_count() + 4 * static.bit_count()
            cursor += n * (1 + quant) * dynamic.bit_count()
        else:
            cursor += 4 * static.bit_count()
        cursor = align_up(cursor, 4)

    for mask in masks:
        start = cursor
        quant, position, rotation, scale = mask
        vector(position, quant & 3)
        rot = (quant >> 2) & 15
        if rotation:
            n = spline_header() if rotation & 0xF0 else 1
            cursor = align_up(cursor, (4, 1, 2, 1, 2, 4)[rot])
            cursor += n * (4, 5, 6, 3, 2, 16)[rot]
        cursor = align_up(cursor, 4)
        vector(scale, quant >> 6)
        assert cursor <= float_offset
        tracks.append((mask, raw[start:cursor]))
    assert cursor == float_offset
    assert align_up(cursor, 16) == len(raw)
    return tracks


def arc_samples(count, height, distance, end_height):
    def ease(t):
        return t * t * (3 - 2 * t)

    apex = 0.5
    for i in range(count):
        t = i / (count - 1)
        if t <= apex:
            y = height * ease(t / apex)
        else:
            y = height + (end_height - height) * ease((t - apex) / (1 - apex))
        # Nightreign's forward jump a000_202020 travels along negative Z.
        yield (0.0, y, -distance * ease(t), 0.0)


def port_clip(work, height, distance, pose_probe=False, *, dash_sector=None):
    dash = dash_sector is not None
    donor_name, donor_compendium, output_name = CLIP, "a000_lo.compendium", TEST
    if dash:
        donor_name, donor_compendium, output_name = "a000_114000", "a000_md.compendium", f"a000_{DASH_ID + dash_sector}"
    donor = Tag(work / f"{donor_name}.hkx", work / donor_compendium)
    nr_compendium = work / "a00_hi.compendium"
    result = Tag(work / f"{BASE}.hkx", nr_compendium)
    src = donor.find("hkaSplineCompressedAnimation")
    dst = result.find("hkaSplineCompressedAnimation")
    src_bind = donor.find("hkaAnimationBinding")
    dst_bind = result.find("hkaAnimationBinding")
    src_rig = Tag(work / "donor-skeleton.hkx")
    dst_rig = Tag(work / "nr-skeleton.hkx")
    src_bones, dst_bones = bones(src_rig), bones(dst_rig)
    assert len(src_bones) == 195 and len(dst_bones) == 150
    dst_by_name = {name: i for i, name in enumerate(dst_bones)}
    indexes = [i[0] for i in struct.iter_unpack(
        "<h", donor.raw(donor.get(src_bind, "transformTrackToBoneIndices")))]
    assert len(indexes) == donor.get(src, "numberOfTransformTracks") == 81
    for tag, anim in ((donor, src), (result, dst)):
        assert tag.get(anim, "numBlocks") == 1 and tag.get(anim, "endian") == 0
        assert tag.get(anim, "numberOfFloatTracks") == 0
        assert tag.raw(tag.get(anim, "blockOffsets")) == bytes(4)
        assert all(tag.get(anim, field) == 0 for field in
                   ("annotationTracks", "transformOffsets", "floatOffsets"))
    assert donor.get(src, "extractedMotion") == 0
    root_item = result.get(dst, "extractedMotion")
    root_samples_item = result.get(root_item, "referenceFrameSamples")
    baseline_samples = list(struct.iter_unpack("<4f", result.raw(root_samples_item)))
    assert len(baseline_samples) == 33
    duration = result.get(dst, "duration", "<f")
    if dash:
        # Play the opening dash pose at its authored rate. HKS blends out
        # after 0.55 s instead of squeezing the entire recovery into that span.
        duration = donor.get(src, "duration", "<f")
        result.put(dst, "duration", duration, "<f")
        result.put(root_item, "duration", duration, "<f")
    src_float_offset = struct.unpack("<I", donor.raw(donor.get(src, "floatBlockOffsets")))[0]
    tracks = split_spline(donor.raw(donor.get(src, "data")), len(indexes), src_float_offset)
    # Do not drive Nightreign's foot IK with targets authored under Duskbloods'
    # different Master space. The visual thigh, calf, foot and toe tracks stay.
    # Vanilla a000_202410 doesn't animate the six IK targets either.
    excluded = {"Master", "L_Shield", "R_Shield"}
    excluded.update(name for name in src_bones if name.startswith(("L_Foot_Target", "R_Foot_Target")))
    mapped = []
    for i, (mask, data) in zip(indexes, tracks):
        name = src_bones[i]
        if name in excluded:
            continue
        target = dst_by_name[name]
        if name == "RootPos":
            # Both rigs have horizontal-zero RootPos translation, but NR's
            # Master is +90 and its RootPos compensates with -90 degrees.
            # Preserve the donor's animated Y and encode target yaw explicitly.
            assert mask == b"\x45\x20\x00\x00"
            assert abs(bind_rotation(src_rig, i)[1]) < 0.001
            q = bind_rotation(dst_rig, target)
            assert -0.708 < q[1] < -0.706 and 0.706 < q[3] < 0.708
            if dash and DASH_ANGLES[dash_sector] == 180:
                # Keep the tested backstep pose. Sideways input turns the
                # character before the neutral pose starts, as in the double jump.
                turn = math.atan2(q[1], q[3]) - math.pi / 2
                q = (0.0, math.sin(turn), 0.0, math.cos(turn))
            if pose_probe:
                # Local half-turn around Z: q * (0, 0, 1, 0). Only the
                # visible pose flips; extracted motion is a separate item.
                x, y, z, w = q
                q = (y, -x, w, -z)
            mask = bytes(((mask[0] & 0xC3) | (5 << 2), mask[1], 0x0F, 0))
            data += struct.pack("<4f", *q)
        mapped.append((target, mask, data))
    # Use the target's neutral Master explicitly; the trajectory is supplied
    # independently by hkaDefaultAnimatedReferenceFrame.
    master = dst_by_name["Master"]
    q = bind_rotation(dst_rig, master)
    assert 0.706 < q[1] < 0.708 and 0.706 < q[3] < 0.708
    mapped.append((master, b"\x55\x00\x0f\x00", struct.pack("<4f", *q)))
    mapped.sort()
    assert len(mapped) == 73 and len({i for i, _, _ in mapped}) == len(mapped)
    animated = {dst_bones[i] for i, _, _ in mapped}
    assert not animated & excluded.difference({"Master"})
    assert all(f"{side}_{part}" in animated for side in "LR" for part in ("Thigh", "Calf", "Foot", "Toe0"))
    packed = b"".join(m for _, m, _ in mapped) + b"".join(p for _, _, p in mapped)
    float_offset = len(packed)
    packed += bytes(align_up(len(packed), 16) - len(packed))
    assert split_spline(packed, len(mapped), float_offset) == [(m, d) for _, m, d in mapped]
    for field in ("numFrames", "maxFramesPerBlock"):
        result.put(dst, field, donor.get(src, field))
    scale = duration / donor.get(src, "duration", "<f")
    for field, multiplier in (("frameDuration", scale), ("blockDuration", scale),
                              ("blockInverseDuration", 1 / scale)):
        value = donor.get(src, field, "<f") * multiplier
        assert math.isfinite(value) and value > 0
        result.put(dst, field, value, "<f")
    result.put(dst, "maskAndQuantizationSize", 4 * len(mapped))
    result.put(dst, "numberOfTransformTracks", len(mapped))
    result.replace_leaf(result.get(dst, "data"), packed)
    result.replace_leaf(result.get(dst, "floatBlockOffsets"), struct.pack("<I", float_offset))
    result.replace_leaf(result.get(dst_bind, "transformTrackToBoneIndices"),
                        struct.pack(f"<{len(mapped)}h", *(i for i, _, _ in mapped)))
    sample_count = 2 * len(baseline_samples) - 1
    if height == distance == 0:
        # A/B control: only zero the extracted motion, including the final
        # falling offset. Keep the frame count, pose, graph, and TAE identical.
        samples = [(0.0, 0.0, 0.0, 0.0)] * sample_count
    else:
        samples = list(arc_samples(sample_count, height, distance, baseline_samples[-1][1]))
        peak = sample_count // 2
        assert all(v[1] < w[1] for v, w in zip(samples[:peak], samples[1:peak + 1]))
        assert all(v[1] > w[1] for v, w in zip(samples[peak:], samples[peak + 1:]))
        assert all(v[2] > w[2] for v, w in zip(samples, samples[1:]))
    assert all(v[3] == 0.0 for v in samples)
    root_motion = b"".join(struct.pack("<4f", *sample) for sample in samples)
    result.replace_leaf(root_samples_item, root_motion)
    output = work / f"{output_name}.hkx"
    result.save(output)
    verified = Tag(output, nr_compendium)
    anim = verified.find("hkaSplineCompressedAnimation")
    assert verified.raw(verified.get(root_item, "referenceFrameSamples")) == root_motion
    assert verified.get(anim, "duration", "<f") == duration
    assert verified.raw(verified.get(anim, "data")) == packed
    assert verified.get(anim, "numberOfTransformTracks") == len(mapped)
    peak_step = max(math.dist(a[:3], b[:3]) for a, b in zip(samples, samples[1:]))
    print(f"HKX {donor_name} -> {output_name}: {len(mapped)} tracks, {verified.get(anim, 'numFrames')} pose samples, "
          f"root yaw corrected, visual leg tracks retained, no donor foot IK")
    if pose_probe:
        print("HKX playback probe: upside-down RootPos on directed second jump")
    print(f"Root motion: {len(samples)} samples / {duration:.6f}s, "
          f"height {height:.2f} at {duration / 2:.3f}s, forward {distance:.2f}, "
          f"first/peak sample delta {math.dist(samples[0][:3], samples[1][:3]):.3f}/{peak_step:.3f}")


def port_behavior(work):
    compendium = work / "a00_hi.compendium"
    for anim_id in WALL_VARIANTS:
        anim = Tag(work / f"a000_{anim_id}.hkx", compendium)
        duration = anim.get(anim.find("hkaSplineCompressedAnimation"), "duration", "<f")
        assert math.isclose(duration, WALL_KICK_FRAMES / 30, abs_tol=1e-6)
    tag = Tag(work / "behavior.hkx")
    branch = tag.find("hkbManualSelectorGenerator", "WallJumpStart_B Selector_InputDir")
    branch_array = tag.get(branch, "generators")
    old_branches = tag.array(branch_array)
    assert len(old_branches) == 5
    old_cmsg = old_branches[1]
    assert tag.text(tag.get(old_cmsg, "name")) == "WallJumpStart_B_F_CMSG"
    assert tag.get(old_cmsg, "animId") == 202410
    old_clip_array = tag.get(old_cmsg, "generators")
    old_clip, = tag.array(old_clip_array)
    assert tag.text(tag.get(old_clip, "animationName")) == BASE
    strings = tag.find("hkbBehaviorGraphStringData")
    names_array = tag.get(strings, "animationNames")
    names = tag.array(names_array)
    custom_ids = (TEST_ID, *range(DASH_ID, DASH_ID + len(DASH_ANGLES)), *WALL_VARIANTS.values(), *STATIONARY_FOLLOWUPS)
    custom_names = [f"a000_{i}" for i in custom_ids]
    assert len(names) + len(custom_ids) < 32767
    assert not any(any(name in tag.text(x) for name in custom_names) for x in names)
    paths, variants = [], []
    registered = {}

    def make_variant(template, anim_id, label, clip_suffix="", playback_scale=1.0):
        clip_array = tag.get(template, "generators")
        template_clip, = tag.array(clip_array)
        old_name = tag.text(tag.get(template_clip, "animationName"))
        name = f"a000_{anim_id}"
        old_path = names[tag.get(template_clip, "animationInternalId", "<h")]
        assert tag.text(old_path).endswith(old_name + ".hkx")
        binding_id = tag.get(template_clip, "animationInternalId", "<h")
        if name != old_name:
            if anim_id not in registered:
                registered[anim_id] = len(names) + len(paths)
                paths.append(tag.replace_text(old_path, tag.text(old_path).replace(old_name, name)))
            binding_id = registered[anim_id]
        clip = tag.append_like(template_clip, tag.raw(template_clip), clone_patches=True)
        old_clip_name = tag.get(template_clip, "name")
        tag.put(clip, "name", tag.replace_text(old_clip_name,
                tag.text(old_clip_name).replace(old_name, name) + clip_suffix))
        old_anim_name = tag.get(template_clip, "animationName")
        tag.put(clip, "animationName", tag.replace_text(old_anim_name, name))
        tag.put(clip, "animationInternalId", binding_id, "<h")
        speed = tag.get(template_clip, "playbackSpeed", "<f") * playback_scale
        tag.put(clip, "playbackSpeed", speed, "<f")
        generator = tag.append_like(template, tag.raw(template), clone_patches=True)
        tag.put(generator, "name", tag.replace_text(tag.get(template, "name"), label))
        tag.put(generator, "animId", anim_id)
        tag.put(generator, "generators", tag.append_like(
            clip_array, struct.pack("<Q", clip), clone_patches=True))
        variants.append((anim_id, name, generator, clip, speed))
        return generator

    generators = [make_variant(old_cmsg, TEST_ID, "WallJumpStart_B_CuervoAirJump_CMSG")]
    generators.extend(make_variant(old_cmsg, DASH_ID + sector, f"CuervoAirDash_{sector}_CMSG")
                      for sector in range(len(DASH_ANGLES)))

    # Select at the state boundary. Adding the clip below WallDir left the
    # ordinary Jump_F generator active even with its layer's useMotion off.
    state = tag.find("hkbStateMachine::StateInfo", "WallJumpStart")
    layers = tag.find("hkbLayerGenerator", "WallJumpStart LayerGenerator")
    assert tag.get(state, "generator") == layers
    base_layer, wall_layer = tag.array(tag.get(layers, "layers"))
    assert tag.text(tag.get(tag.get(base_layer, "generator"), "name")) == "Jump_F HandCondition Selector"
    wall_dirs = tag.get(wall_layer, "generator")
    wall_dirs_array = tag.get(wall_dirs, "generators")
    contacts = tag.array(wall_dirs_array)
    assert len(contacts) == 4 and branch in contacts
    binding = tag.get(tag.get(branch, "variableBindingSet"), "bindings")
    variables = tag.array(tag.get(strings, "variableNames"))
    assert tag.items[binding][2] == 1 and tag.text(tag.get(binding, "memberPath")) == "selectedGeneratorIndex"
    assert tag.text(variables[tag.get(binding, "variableIndex")]) == "Selector_WallJumpType"

    def layer_wall_kick(generator):
        wall_layer_clone = tag.append_like(wall_layer, tag.raw(wall_layer), clone_patches=True)
        tag.put(wall_layer_clone, "generator", generator)
        layers_clone = tag.append_like(layers, tag.raw(layers), clone_patches=True)
        tag.put(layers_clone, "layers", tag.append_like(tag.get(layers, "layers"),
                struct.pack("<2Q", base_layer, wall_layer_clone), clone_patches=True))
        return layers_clone

    wall_routes = []

    def wall_kick_layer(first_slot, animation_ids, label, speed):
        new_contacts = []
        for contact in contacts:
            inputs = tag.get(contact, "generators")
            original_inputs = tag.array(inputs)
            assert len(original_inputs) == 5
            new_inputs = [make_variant(cmsg, animation_ids[tag.get(cmsg, "animId")],
                                      tag.text(tag.get(cmsg, "name")) + label, label, speed)
                          for cmsg in original_inputs]
            input_clone = tag.append_like(contact, tag.raw(contact), clone_patches=True)
            tag.put(input_clone, "generators", tag.append_references(
                inputs, [original_inputs[0]] * (first_slot - len(original_inputs)) + new_inputs))
            tag.put(input_clone, "selectedIndexCanChangeAfterActivate", 0, "<B")
            new_contacts.append(input_clone)
            wall_routes.append((input_clone, first_slot, new_inputs))
        dirs_clone = tag.append_like(wall_dirs, tag.raw(wall_dirs), clone_patches=True)
        tag.put(dirs_clone, "generators", tag.append_references(wall_dirs_array, new_contacts))
        return layer_wall_kick(dirs_clone)

    wall_kick_slot = 5 + len(generators)
    assert wall_kick_slot == 14
    boosted = wall_kick_layer(wall_kick_slot, WALL_VARIANTS, "_CuervoBoosted", 1.0)
    # Shorten only Cuervo's first kick pose. Its native HKX and takeoff TAE still
    # use exactly the stock velocity, including the variants without stick input.
    first_wall_slot = 32
    first_wall = wall_kick_layer(first_wall_slot, {id: id for id in WALL_VARIANTS},
                                 "_CuervoFirstWall", WALL_KICK_FRAMES / FIRST_WALL_KICK_FRAMES)
    stationary = [layer_wall_kick(make_variant(old_branches[0], id, f"CuervoFollowup_{id}_CMSG"))
                  for id in STATIONARY_FOLLOWUPS]
    route = tag.append_like(branch, tag.raw(branch), clone_patches=True)
    tag.put(route, "name", tag.replace_text(tag.get(branch, "name"), "WallJumpStart Cuervo Motion Selector"))
    regular_routes = generators + [boosted] * 5 + stationary
    default_routes = [layers] * (first_wall_slot - 5 - len(regular_routes))
    route_choices = [layers] * 5 + regular_routes + default_routes + [first_wall] * 5
    routes = tag.append_references(branch_array, route_choices[5:])
    struct.pack_into("<5Q", tag.data, tag.items[routes][1], *([layers] * 5))
    tag.put(route, "generators", routes)
    tag.put(route, "selectedIndexCanChangeAfterActivate", 0, "<B")
    tag.put(state, "generator", route)

    # Use a state and event already registered by Nightreign. Both have a
    # separate selector and clip generators from WallJumpStart. Havok visits
    # both states during the blend, so neither can own the other's clip/TAE.
    chain = tag.find("hkbStateMachine::StateInfo", CHAIN_STATE)
    chain_original = tag.get(chain, "generator")
    chain_jump = make_variant(old_cmsg, TEST_ID, "CuervoChainJump_CMSG", "_CuervoChain")
    chain_stationary = [
        layer_wall_kick(make_variant(old_branches[0], id, f"CuervoChainFollowup_{id}_CMSG", "_CuervoChain"))
        for id in STATIONARY_FOLLOWUPS
    ]
    chain_dashes = [make_variant(old_cmsg, DASH_ID + sector, f"CuervoChainDash_{sector}_CMSG", "_CuervoChain")
                    for sector in range(len(DASH_ANGLES))]
    chain_choices = [chain_original] * 21 + [chain_jump, *chain_stationary, *chain_dashes]
    tag.put(strings, "animationNames", tag.append_references(names_array, paths))
    chain_route = tag.append_like(branch, tag.raw(branch), clone_patches=True)
    tag.put(chain_route, "name", tag.replace_text(tag.get(branch, "name"), "Cuervo Chain Motion Selector"))
    chain_routes = tag.append_references(branch_array, chain_choices[5:])
    struct.pack_into("<5Q", tag.data, tag.items[chain_routes][1], *chain_choices[:5])
    tag.put(chain_route, "generators", chain_routes)
    tag.put(chain_route, "selectedIndexCanChangeAfterActivate", 0, "<B")
    tag.put(chain, "generator", chain_route)

    # The stock HKS never sends the late-cancel event and the graph has one
    # transition for it. Leave the normal jump, wall and dash blends intact.
    machine = tag.find("hkbStateMachine", "NewJump StateMachine")
    wildcard = tag.get(machine, "wildcardTransitions")
    transitions = tag.get(wildcard, "transitions")
    event_names = [tag.text(item) for item in tag.array(tag.get(strings, "eventNames"))]
    event_id = event_names.index(CHAIN_EVENT)
    raw = tag.raw(transitions)
    stride = tag.stride(transitions)
    fields = tag.field_map(tag.type_id(transitions))
    event_offset, target_offset = fields["eventId"][0], fields["toStateId"][0]
    effect_offset = fields["transition"][0]
    pos, = (offset for offset in range(0, len(raw), stride)
            if struct.unpack_from("<i", raw, offset + event_offset)[0] == event_id)
    assert struct.unpack_from("<i", raw, pos + target_offset)[0] == tag.get(chain, "stateId")
    old_effect = struct.unpack_from("<Q", raw, pos + effect_offset)[0]
    effect = tag.append_like(old_effect, tag.raw(old_effect), clone_patches=True)
    tag.put(effect, "duration", 1 / 30, "<f")
    struct.pack_into("<Q", tag.data, tag.items[transitions][1] + pos + effect_offset, effect)

    output = work / "behavior-patched.hkx"
    tag.save(output)

    verified = Tag(output)
    assert verified.get(state, "generator") == route
    assert verified.array(verified.get(route, "generators")) == route_choices
    assert verified.array(verified.get(branch, "generators")) == old_branches
    assert verified.get(old_cmsg, "animId") == 202410
    reg = verified.array(verified.get(strings, "animationNames"))
    assert reg == names + paths
    assert verified.get(chain, "generator") == chain_route and chain_route != route
    assert verified.array(verified.get(chain_route, "generators")) == chain_choices
    assert set(chain_choices[21:]).isdisjoint(verified.array(verified.get(route, "generators")))
    updated_transitions = bytearray(raw)
    struct.pack_into("<Q", updated_transitions, pos + effect_offset, effect)
    assert verified.raw(transitions) == updated_transitions
    assert abs(verified.get(effect, "duration", "<f") - 1 / 30) < 1e-6
    for contact, slot, branches in wall_routes:
        assert verified.array(verified.get(contact, "generators"))[slot:] == branches
    for anim_id, name, cmsg, clip, speed in variants:
        assert verified.get(cmsg, "animId") == anim_id
        assert verified.array(verified.get(cmsg, "generators")) == [clip]
        assert verified.text(reg[verified.get(clip, "animationInternalId", "<h")]).endswith(name + ".hkx")
        assert math.isclose(verified.get(clip, "playbackSpeed", "<f"), speed, abs_tol=1e-6)
    print(f"Behavior: WallJumpStart slots 0-4 -> vanilla layers; slot 5 -> {TEST} alone (TAE {TEST_ID})")
    print(f"Behavior: WallJumpStart slots 6–13 -> directional AirStep (TAE {DASH_ID}–{DASH_ID + len(DASH_ANGLES) - 1})")
    print("Behavior: slots 14–18 preserve the wall contact and play the boosted Cuervo wall takeoff")
    print("Behavior: slots 32–36 play the first Cuervo wall kick in 21 frames at stock takeoff velocity")
    print(f"Behavior: {CHAIN_EVENT} -> independent native selector, 33 ms chain transition")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("work", type=Path)
    parser.add_argument("--extract", type=Path)
    parser.add_argument("--height", type=float, default=DEFAULT_HEIGHT)
    parser.add_argument("--distance", type=float, default=DEFAULT_DISTANCE)
    parser.add_argument("--zero-root-motion", action="store_true")
    parser.add_argument("--pose-probe", action="store_true")
    args = parser.parse_args()
    if args.extract:
        extract_nup(args.extract, args.work)
    else:
        if args.zero_root_motion:
            args.height = args.distance = 0.0
        elif not (0 < args.height <= 20 and 0 < args.distance <= 15):
            parser.error("height and distance must be positive and at most 20 and 15")
        port_clip(args.work, args.height, args.distance, args.pose_probe)
        for sector in range(len(DASH_ANGLES)):
            port_clip(args.work, 0.0, 0.0, dash_sector=sector)
        port_behavior(args.work)


if __name__ == "__main__":
    main()
