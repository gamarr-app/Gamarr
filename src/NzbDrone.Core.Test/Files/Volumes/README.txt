Multi-volume archive fixtures for GameArchiveServiceFixture.

Lingo.7z.001-004          7-Zip 17.05 (7z a -t7z -v8k): a 7z cut into raw 8 KiB pieces.
LingoZip.zip.001-004      7-Zip 17.05 (7z a -tzip -v8k): a zip cut into raw 8 KiB pieces.
LingoSplit.z01 + .zip     Info-ZIP 3.0 (zip -s 64k): a spanned zip, the .zip is the last volume.

  All three hold the same PC-shaped payload: Lingo.exe (2048 bytes), data/resource.dat,
  data/sub/strings.bin (600 bytes) and readme.txt (66 bytes), random data, nothing real.
  The 7z and raw-split zip have a 24000 byte resource.dat (26714 bytes in all), the
  Info-ZIP one a 90000 byte one (92714 bytes in all).

Rar5.multi.part01-06.rar, Rar2.multi.rar + .r00-.r05, Rar.multi.solid.part01-06.rar,
Rar.EncryptedParts.part01-06.rar
  Test archives of the SharpCompress project (https://github.com/adamhathcock/sharpcompress,
  tests/TestArchives/Archives), copied unchanged. There is no RAR compressor we may use,
  so these are the RAR volume sets the tests run against. Rar5.multi / Rar2.multi hold
  exe/test.exe (45056 bytes), jpg/test.jpg (40372 bytes) and a 15498 byte text file; the
  solid set the same under Rar.multi.solid/; the EncryptedParts set has encrypted headers.

Rar2.unknownsize.rar + .r00-.r05
  Rar2.multi.* with one change, made by MakeUnknownSizeRar.py: every file header is
  given the RAR "large file" flag and an uncompressed size whose high and low halves
  are both 0xFFFFFFFF (read as -1), then re-checksummed. The packed data is untouched.
  This is the header of a scene ISO set (size not recorded) that the RAR reader cannot
  extract: it reads the entry back empty. unar reports the entries as "-1 B" and fails
  on them too, so the fixture is a faithful stand-in for the archive that was seen.
  Run: python3 -I MakeUnknownSizeRar.py <dir>/Rar2.multi. <dir> Rar2.unknownsize.

Rar4.unknownsize.part01-07.rar, Rar4.nolarge.rar
  The Rar4.multi.part01-07.rar and Rar4.rar test archives of the SharpCompress project
  (RAR 3.x compression, version 29: exe/test.exe, jpg/test.jpg and a 15498 byte text file),
  with the sizes made unknown by MakeUnknownSizeRar.py and nothing else changed. In
  Rar4.unknownsize.* every file header has the large file flag and a size of all ones (read
  as -1), in Rar4.nolarge.rar no large file flag and only the low half all ones (read as the
  largest size). The payload hashes are those of the files of the other sets above.
  Run: python3 -I MakeUnknownSizeRar.py <dir>/Rar4.multi. <dir> Rar4.unknownsize.
       python3 -I MakeUnknownSizeRar.py <dir>/Rar4.rar <dir> Rar4.nolarge.rar --no-large

Rar5.unknownsize.part01-06.rar
  Rar5.multi.* with every file header (not directory) given the RAR 5 "unpacked size
  unknown" flag and a size of 0, then re-checksummed, by MakeUnknownSizeRar5.py. Nothing
  else is changed. NOT checked against an independent RAR 5 extractor (none is available
  to the author): only that every header CRC32 holds again and the packed data is as it was.
  Run: python3 -I MakeUnknownSizeRar5.py <dir>/Rar5.multi. <dir> Rar5.unknownsize.

Rar3.stored.rar + .r00-.r02, Rar3.storedrom.rar + .r00
  Written by MakeStoredRar.py (our own, no RAR compressor needed): stored (method 0x30) RAR 3
  volumes laid out like Rar2.multi. Rar3.stored holds readme.nfo (65 bytes, size recorded) and
  flt-test.iso (25000 bytes) running through four volumes; Rar3.storedrom holds readme.nfo and
  Test Game.gba (3000 bytes) in two. The ISO and the ROM carry the "large file" flag and an
  uncompressed size of 0xFFFFFFFF/0xFFFFFFFF (read as -1), as the scene ISO sets do. Checked
  with 7-Zip 17.05: the same set with the sizes recorded (--known) extracts with every CRC
  matching, and so does the unknown-size one, while unar fails on the ISO ("-1 B") the way
  SharpCompress does. Every part but the last carries the CRC of its own data and the last
  that of the whole file, which is what 7-Zip accepts and what the Rar2.multi headers fit.
  Run: python3 -I MakeStoredRar.py <folder> [--known]

SharpCompress is distributed under the MIT license:

  Copyright (c) 2014  Adam Hathcock

  Permission is hereby granted, free of charge, to any person obtaining a copy of this
  software and associated documentation files (the "Software"), to deal in the Software
  without restriction, including without limitation the rights to use, copy, modify,
  merge, publish, distribute, sublicense, and/or sell copies of the Software, and to
  permit persons to whom the Software is furnished to do so, subject to the following
  conditions:

  The above copyright notice and this permission notice shall be included in all copies
  or substantial portions of the Software.

  THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
  INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A
  PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT
  HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF
  CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE
  OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
