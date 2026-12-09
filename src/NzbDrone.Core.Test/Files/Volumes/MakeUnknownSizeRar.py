"""Makes the *.unknownsize.* test fixtures from the *.multi.* ones.

Every file header of the RAR 1.5-4 volumes is changed so that it records no
uncompressed size, and its header CRC16 is recomputed. The packed data is not
touched. Two forms of "no size" exist and both are made:

  default      the "large file" flag with a size whose high and low halves are both
               0xFFFFFFFF, which reads as -1 (what scene sets of one big ISO carry)
  --no-large   no "large file" flag, only a low half of 0xFFFFFFFF

usage: python3 -I MakeUnknownSizeRar.py <source prefix> <destination folder> <new prefix> [--no-large]
e.g.   python3 -I MakeUnknownSizeRar.py Volumes/Rar2.multi. Volumes Rar2.unknownsize.
       python3 -I MakeUnknownSizeRar.py Volumes/Rar4.single. Volumes Rar4.nolarge. --no-large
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


def patch(data, no_large):
    assert data[:7] == MARKER, 'not a RAR 1.5-4 volume'
    out = bytearray(data[:7])
    pos = 7

    while pos < len(data):
        _, block_type, flags, size = struct.unpack_from('<HBHH', data, pos)
        data_size = struct.unpack_from('<I', data, pos + 7)[0] if flags & FLAG_HAS_DATA else 0
        header = bytearray(data[pos:pos + size])

        if block_type == FILE_HEADER:
            assert not flags & FLAG_LARGE

            if no_large:
                struct.pack_into('<I', header, 11, 0xFFFFFFFF)
            else:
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
    no_large = '--no-large' in sys.argv[4:]

    for path in sorted(glob.glob(source + '*')):
        name = prefix + os.path.basename(path)[len(os.path.basename(source)):]

        with open(path, 'rb') as f:
            patched = patch(f.read(), no_large)

        with open(os.path.join(destination, name), 'wb') as f:
            f.write(patched)
