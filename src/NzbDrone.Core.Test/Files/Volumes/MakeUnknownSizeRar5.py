"""Makes the Rar5.unknownsize.* test fixtures from the Rar5.multi.* ones.

Every file (not directory) header of the RAR 5 volumes gets the "unpacked size
unknown" file flag (0x0008) and its unpacked size field set to 0, then its header
CRC32 is recomputed. That is how RAR marks a file archived from a pipe, whose size
was not known when its header was written. The size field keeps its length (a
zero is written padded to the old width, which any vint reader accepts), so no
offset in the volume moves. The packed data is not touched.

usage: python3 -I MakeUnknownSizeRar5.py <source prefix> <destination folder> <new prefix>
e.g.   python3 -I MakeUnknownSizeRar5.py Volumes/Rar5.multi. Volumes Rar5.unknownsize.
"""
import glob
import os
import sys
import zlib

MARKER = b'Rar!\x1a\x07\x01\x00'
HEADER_FILE = 2
HEADER_END = 5
HEADER_FLAG_EXTRA = 0x1
HEADER_FLAG_DATA = 0x2
FILE_FLAG_DIRECTORY = 0x1
FILE_FLAG_SIZE_UNKNOWN = 0x8


def read_vint(data, pos):
    value = 0
    shift = 0

    while True:
        byte = data[pos]
        pos += 1
        value |= (byte & 0x7F) << shift
        shift += 7

        if not byte & 0x80:
            return value, pos


def patch(data):
    assert data[:8] == MARKER, 'not a RAR 5 volume'
    out = bytearray(data[:8])
    pos = 8

    while pos < len(data):
        size_pos = pos + 4
        header_size, body = read_vint(data, size_pos)
        end = body + header_size
        header_type, cursor = read_vint(data, body)
        flags, cursor = read_vint(data, cursor)
        data_size = 0

        if flags & HEADER_FLAG_EXTRA:
            _, cursor = read_vint(data, cursor)

        if flags & HEADER_FLAG_DATA:
            data_size, cursor = read_vint(data, cursor)

        block = bytearray(data[pos:end])

        if header_type == HEADER_FILE:
            file_flags_pos = cursor
            file_flags, cursor = read_vint(data, cursor)

            if not file_flags & FILE_FLAG_DIRECTORY:
                block[file_flags_pos - pos] |= FILE_FLAG_SIZE_UNKNOWN

                size_pos_in_data = cursor
                _, cursor = read_vint(data, cursor)
                width = cursor - size_pos_in_data
                zero = bytes([0x80] * (width - 1) + [0x00])
                block[size_pos_in_data - pos:size_pos_in_data - pos + width] = zero

                crc = zlib.crc32(bytes(block[4:])) & 0xFFFFFFFF
                block[0:4] = crc.to_bytes(4, 'little')

        out += block + data[end:end + data_size]
        pos = end + data_size

        if header_type == HEADER_END:
            # RAR reads nothing past the end block; whatever follows (the padding
            # that fills a volume up) is kept as it is.
            out += data[pos:]
            break

    return bytes(out)


if __name__ == '__main__':
    source, destination, prefix = sys.argv[1:4]

    for path in sorted(glob.glob(source + '*')):
        name = prefix + os.path.basename(path)[len(os.path.basename(source)):]

        with open(path, 'rb') as f:
            patched = patch(f.read())

        with open(os.path.join(destination, name), 'wb') as f:
            f.write(patched)
