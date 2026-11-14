"""Decrypt Nightreign .sl2 entries (BND4, each entry = 16-byte IV + AES-128-CBC).

Usage: python scripts/sl2_decrypt.py <save.sl2> [<other.sl2>]
  one file : list entries
  two files: diff decrypted entries (offsets inside each USERDATA_n)
"""
import struct, sys
from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes

KEY = bytes.fromhex("18F6326605BD178A5524523AC0A0C609")


def entries(path):
    d = open(path, "rb").read()
    out = []
    for i in range(struct.unpack_from("<I", d, 12)[0]):
        o = 0x40 + i * 0x20
        size = struct.unpack_from("<q", d, o + 8)[0]
        off = struct.unpack_from("<I", d, o + 16)[0]
        e = d[off:off + size]
        c = Cipher(algorithms.AES(KEY), modes.CBC(e[:16])).decryptor()
        out.append(c.update(e[16:]) + c.finalize())
    return out


if __name__ == "__main__":
    a = entries(sys.argv[1])
    if len(sys.argv) == 2:
        for i, e in enumerate(a):
            print(i, len(e))
        sys.exit()
    b = entries(sys.argv[2])
    for i, (x, y) in enumerate(zip(a, b)):
        for k in range(min(len(x), len(y))):
            if x[k] != y[k]:
                print(f"USERDATA_{i} +{k:#x}: {x[k]:02x} -> {y[k]:02x}")
