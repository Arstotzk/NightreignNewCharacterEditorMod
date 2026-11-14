"""Experiment: append a relic-rites hero record (heroId, own chalice, 4 universal
chalices) to USERDATA_0 of a Nightreign save. Test saves only.

Usage: python scripts/sl2_add_hero.py <in.sl2> <out.sl2> [heroId] [chaliceId]

Layout (docs/RELICS_PLAN.md, R1): section "u32 size(0x2c00)" then
u16 3, u16 heroCount, u16 4, u16 chaliceCount, u16 100, u16 0, heroCount x 0x78
hero records, chaliceCount x 0x1c chalice records, presets, zero tail.
The record is inserted after the last hero record; the same number of zero
bytes is dropped from the section tail so everything after it stays put.
"""
import hashlib, struct, sys
from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes
sys.path.insert(0, __file__.rsplit("\\", 1)[0].rsplit("/", 1)[0])
from sl2_decrypt import KEY

HERO_REC = 0x78
UNIVERSAL = (19000, 19001, 19002, 19010)


def main(src, dst, hero=11, chalice=11000):
    d = bytearray(open(src, "rb").read())
    o = 0x40  # entry 0 header
    size = struct.unpack_from("<q", d, o + 8)[0]
    off = struct.unpack_from("<I", d, o + 16)[0]
    enc = bytes(d[off:off + size])
    iv = enc[:16]
    dec = Cipher(algorithms.AES(KEY), modes.CBC(iv)).decryptor()
    x = bytearray(dec.update(enc[16:]) + dec.finalize())

    hdr = x.find(bytes.fromhex("00 2c 00 00 03 00"))
    assert hdr > 0 and x.find(bytes.fromhex("00 2c 00 00 03 00"), hdr + 1) < 0, "section header"
    sec = hdr + 4
    sec_end = sec + 0x2c00
    count = struct.unpack_from("<H", x, sec + 2)[0]
    first = sec + 12
    assert x[first + 1] == 0xFF and x[first] == 1, "first hero record"
    ids = [x[first + i * HERO_REC] for i in range(count)]
    assert hero not in ids, f"hero {hero} already present: {ids}"
    assert x[sec_end - HERO_REC:sec_end] == bytes(HERO_REC), "no free tail in section"

    rec = struct.pack("<BBHI", hero, 0xFF, 0, chalice)
    for u in UNIVERSAL:
        rec += struct.pack("<7I", u, 0, 0, 0, 0, 0, 0)
    assert len(rec) == HERO_REC
    at = first + count * HERO_REC
    x[at:at] = rec
    del x[sec_end:sec_end + HERO_REC]
    struct.pack_into("<H", x, sec + 2, count + 1)

    body_end = 4 + struct.unpack_from("<I", x, 0)[0] - 0x10
    x[body_end:body_end + 16] = hashlib.md5(x[4:body_end]).digest()
    e = Cipher(algorithms.AES(KEY), modes.CBC(iv)).encryptor()
    new = iv + e.update(bytes(x)) + e.finalize()
    assert len(new) == size
    d[off:off + size] = new
    open(dst, "wb").write(d)
    print(f"hero {hero} chalice {chalice}: record at {at:#x}, count {count} -> {count + 1}")


if __name__ == "__main__":
    a = sys.argv[1:]
    main(a[0], a[1], *(int(v) for v in a[2:4]))
