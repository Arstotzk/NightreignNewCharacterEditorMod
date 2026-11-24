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


def extract_nup(path, work):
    wanted = {"c0000.anibnd.dcx", "c0000_a000_lo.anibnd.dcx"}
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

    def append_reference(self, item, ref):
        new = self.append_like(item, self.raw(item) + struct.pack("<Q", ref), clone_patches=True)
        _, old, count = self.items[item]
        patch_tid = self.patch_at[old]  # all entries are non-null pointer slots
        self.patch[patch_tid].append(self.items[new][1] + 8 * count)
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


def port_clip(work):
    donor = Tag(work / f"{CLIP}.hkx", work / "a000_lo.compendium")
    nr_compendium = work / "a00_hi.compendium"
    result = Tag(work / f"{BASE}.hkx", nr_compendium)
    src = donor.find("hkaSplineCompressedAnimation")
    dst = result.find("hkaSplineCompressedAnimation")
    src_bind = donor.find("hkaAnimationBinding")
    dst_bind = result.find("hkaAnimationBinding")
    src_bones = bones(Tag(work / "donor-skeleton.hkx"))
    dst_bones = bones(Tag(work / "nr-skeleton.hkx"))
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
    root_samples = result.raw(result.get(root_item, "referenceFrameSamples"))
    root_pose = result.raw(root_item)
    original_duration = result.get(dst, "duration", "<f")
    src_float_offset = struct.unpack("<I", donor.raw(donor.get(src, "floatBlockOffsets")))[0]
    tracks = split_spline(donor.raw(donor.get(src, "data")), len(indexes), src_float_offset)
    # Leave the donor's baked Master translation and incompatible shield pivots
    # out of the pose. The original Nightreign extracted motion stays intact.
    excluded = {"Master", "L_Shield", "R_Shield"}
    mapped = sorted((dst_by_name[src_bones[i]], mask, data)
                    for i, (mask, data) in zip(indexes, tracks) if src_bones[i] not in excluded)
    assert len(mapped) == 78 and len({i for i, _, _ in mapped}) == len(mapped)
    packed = b"".join(m for _, m, _ in mapped) + b"".join(p for _, _, p in mapped)
    float_offset = len(packed)
    packed += bytes(align_up(len(packed), 16) - len(packed))
    assert split_spline(packed, len(mapped), float_offset) == [(m, d) for _, m, d in mapped]
    for field in ("numFrames", "maxFramesPerBlock"):
        result.put(dst, field, donor.get(src, field))
    scale = original_duration / donor.get(src, "duration", "<f")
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
    output = work / f"{TEST}.hkx"
    result.save(output)
    verified = Tag(output, nr_compendium)
    anim = verified.find("hkaSplineCompressedAnimation")
    assert verified.raw(root_item) == root_pose
    assert verified.raw(verified.get(root_item, "referenceFrameSamples")) == root_samples
    assert verified.get(anim, "duration", "<f") == original_duration
    assert verified.raw(verified.get(anim, "data")) == packed
    assert verified.get(anim, "numberOfTransformTracks") == len(mapped)
    print(f"HKX {TEST}: {len(mapped)} tracks, {verified.get(anim, 'numFrames')} pose samples, "
          f"{original_duration:.6f}s, original {len(root_samples)//16} root-motion samples intact")


def port_behavior(work):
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
    assert len(names) < 32767 and all(TEST not in tag.text(x) for x in names)
    old_path = names[tag.get(old_clip, "animationInternalId", "<h")]
    assert tag.text(old_path).endswith(BASE + ".hkx")
    new_path = tag.replace_text(old_path, tag.text(old_path).replace(BASE, TEST))
    tag.put(strings, "animationNames", tag.append_reference(names_array, new_path))

    new_clip = tag.append_like(old_clip, tag.raw(old_clip), clone_patches=True)
    for field in ("name", "animationName"):
        old_text = tag.get(old_clip, field)
        tag.put(new_clip, field, tag.replace_text(old_text, tag.text(old_text).replace(BASE, TEST)))
    tag.put(new_clip, "animationInternalId", len(names), "<h")

    new_cmsg = tag.append_like(old_cmsg, tag.raw(old_cmsg), clone_patches=True)
    old_name = tag.get(old_cmsg, "name")
    tag.put(new_cmsg, "name", tag.replace_text(old_name, "WallJumpStart_B_CuervoAirJump_CMSG"))
    tag.put(new_cmsg, "animId", TEST_ID)
    tag.put(new_cmsg, "generators", tag.append_like(
        old_clip_array, struct.pack("<Q", new_clip), clone_patches=True))
    tag.put(branch, "generators", tag.append_reference(branch_array, new_cmsg))
    output = work / "behavior-patched.hkx"
    tag.save(output)

    verified = Tag(output)
    chosen = verified.array(verified.get(branch, "generators"))
    assert chosen[:5] == old_branches and chosen[5:] == [new_cmsg]
    assert verified.get(old_cmsg, "animId") == 202410
    assert verified.get(new_cmsg, "animId") == TEST_ID
    reg = verified.array(verified.get(strings, "animationNames"))
    assert reg[:len(names)] == names
    assert verified.text(reg[verified.get(new_clip, "animationInternalId", "<h")]).endswith(TEST + ".hkx")
    assert verified.array(verified.get(new_cmsg, "generators")) == [new_clip]
    print(f"Behavior: original selectors 0-4 intact; Cuervo selector 5 -> {TEST} (TAE {TEST_ID})")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("work", type=Path)
    parser.add_argument("--extract", type=Path)
    args = parser.parse_args()
    if args.extract:
        extract_nup(args.extract, args.work)
    else:
        port_clip(args.work)
        port_behavior(args.work)


if __name__ == "__main__":
    main()
