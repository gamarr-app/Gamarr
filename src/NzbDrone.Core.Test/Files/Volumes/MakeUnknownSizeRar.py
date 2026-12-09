"""Makes the Rar2.unknownsize.* test fixtures from the Rar2.multi.* ones.

Every file header of the RAR 1.5-4 volumes gets the "large file" flag and an
uncompressed size of 0xFFFFFFFF (low) / 0xFFFFFFFF (high), which reads as -1, and
its header CRC16 is recomputed. The packed data is not touched.

usage: python3 -I MakeUnknownSizeRar.py <source prefix> <destination folder> <new prefix>
e.g.   python3 -I MakeUnknownSizeRar.py Volumes/Rar2.multi. Volumes Rar2.unknownsize.
"""
import glob
import os
import struct
import sys
import zlib

MARKER = b'Rar!\x1a\x07\x00'
FILE_HEADER = 0x74
FLAG_LARGE = 0x100
FLAG_HAS_DATA = 0x8000


def patch(data):
    assert data[:7] == MARKER, 'not a RAR 1.5-4 volume'
    out = bytearray(data[:7])
    pos = 7

    while pos < len(data):
        _, block_type, flags, size = struct.unpack_from('<HBHH', data, pos)
        data_size = struct.unpack_from('<I', data, pos + 7)[0] if flags & FLAG_HAS_DATA else 0
        header = bytearray(data[pos:pos + size])

        if block_type == FILE_HEADER:
            assert not flags & FLAG_LARGE
            struct.pack_into('<H', header, 3, flags | FLAG_LARGE)
            struct.pack_into('<I', header, 11, 0xFFFFFFFF)

            # HIGH_PACK_SIZE, HIGH_UNP_SIZE: after the 4 byte attributes
            header[32:32] = struct.pack('<II', 0, 0xFFFFFFFF)
            struct.pack_into('<H', header, 5, len(header))
            struct.pack_into('<H', header, 0, zlib.crc32(bytes(header[2:])) & 0xFFFF)

        out += header + data[pos + size:pos + size + data_size]
        pos += size + data_size

    return bytes(out)


if __name__ == '__main__':
    source, destination, prefix = sys.argv[1:4]

    for path in sorted(glob.glob(source + '*')):
        name = prefix + os.path.basename(path)[len(os.path.basename(source)):]

        with open(path, 'rb') as f:
            patched = patch(f.read())

        with open(os.path.join(destination, name), 'wb') as f:
            f.write(patched)
