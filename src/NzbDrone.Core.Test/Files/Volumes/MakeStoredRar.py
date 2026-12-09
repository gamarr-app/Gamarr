"""Makes the Rar3.stored.* and Rar3.storedrom.* test fixtures.

There is no RAR compressor we may use, so this writes the volumes of a stored
(method 0x30) RAR 1.5-4 multi-volume set by hand, laid out like the ones in the
Rar2.multi set: marker, archive header, then per volume the file headers and their
data, a file continued in the next volume carrying the split flags. The payload is
generated from a fixed seed, so the files are reproducible.

Each file is written with its size recorded (--known), or with the "large file" flag
and an uncompressed size whose high and low halves are both 0xFFFFFFFF, which is what
the scene ISO sets this exists for look like (the default). The known-size form is
for checking the writer against other extractors, since a size of -1 is not
something they all accept.

usage: python3 -I MakeStoredRar.py <destination folder> [--known]
"""
import hashlib
import os
import random
import struct
import sys
import zlib

MARKER = b'Rar!\x1a\x07\x00'
MAIN_HEADER = bytes.fromhex('f1fb7301000d00000000000000')
FLAG_SPLIT_BEFORE = 0x01
FLAG_SPLIT_AFTER = 0x02
FLAG_LARGE = 0x100
FLAG_HAS_DATA = 0x8000
UNKNOWN = 0xFFFFFFFF
FILE_TIME = 0x54_4E_4C_CA


def file_header(name, pack_size, unpack_size, crc, split_before, split_after, unknown):
    flags = FLAG_HAS_DATA
    flags |= FLAG_SPLIT_BEFORE if split_before else 0
    flags |= FLAG_SPLIT_AFTER if split_after else 0
    flags |= FLAG_LARGE if unknown else 0

    name_bytes = name.encode('ascii')
    body = struct.pack('<BHHI', 0x74, flags, 0, pack_size)
    body += struct.pack('<IBIIBBHI', UNKNOWN if unknown else unpack_size, 2, crc, FILE_TIME, 29, 0x30, len(name_bytes), 0x20)

    if unknown:
        body += struct.pack('<II', 0, UNKNOWN)

    body += name_bytes
    body = bytearray(body)
    struct.pack_into('<H', body, 3, len(body) + 2)

    return struct.pack('<H', zlib.crc32(bytes(body)) & 0xFFFF) + bytes(body)


def write_set(folder, prefix, files, capacity, unknown_names):
    """files: [(name, bytes)]; capacity: file data bytes per volume."""
    volumes = []
    current = []
    room = capacity

    for name, data in files:
        offset = 0

        while True:
            take = min(room, len(data) - offset)
            last = offset + take == len(data)
            # What WinRAR writes: the CRC of the data in this volume for a file that
            # goes on in the next one, the CRC of the whole file in the last part.
            crc = zlib.crc32(data) if last else zlib.crc32(data[offset:offset + take])
            current.append((name, data[offset:offset + take], offset > 0, not last, crc))
            room -= take
            offset += take

            if last:
                break

            volumes.append(current)
            current = []
            room = capacity

        if room == 0:
            volumes.append(current)
            current = []
            room = capacity

    if current:
        volumes.append(current)

    for index, parts in enumerate(volumes):
        out = bytearray(MARKER + MAIN_HEADER)

        for name, chunk, split_before, split_after, crc in parts:
            header = file_header(name, len(chunk), len(dict(files)[name]), crc, split_before, split_after, name in unknown_names)
            out += header + chunk

        if index == 0:
            extension = 'rar'
        else:
            extension = 'r%02d' % (index - 1)

        with open(os.path.join(folder, prefix + extension), 'wb') as f:
            f.write(out)


def payload(seed, size):
    return random.Random(seed).randbytes(size)


if __name__ == '__main__':
    destination = sys.argv[1]
    known = '--known' in sys.argv
    nfo = b'Mass Effect Legendary Edition - FLT\r\nStored, size not recorded.\r\n'
    iso = payload(297, 25000)
    rom = payload(5, 3000)

    # An ISO that runs across four volumes, and a small file beside it that fits in the first.
    write_set(destination, 'Rar3.stored.', [('readme.nfo', nfo), ('flt-test.iso', iso)], 8000, set() if known else {'flt-test.iso'})

    # A console ROM in a set of two volumes, for the single entry path.
    write_set(destination, 'Rar3.storedrom.', [('readme.nfo', nfo), ('Test Game.gba', rom)], 2000, set() if known else {'Test Game.gba'})

    for label, data in (('nfo', nfo), ('iso', iso), ('rom', rom)):
        print(label, len(data), '%08x' % zlib.crc32(data), hashlib.sha256(data).hexdigest())
