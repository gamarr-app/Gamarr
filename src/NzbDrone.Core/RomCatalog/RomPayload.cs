using System;
using System.IO;
using System.Linq;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.RomCatalog
{
    /// <summary>A library file that holds no single ROM that can be read.</summary>
    public class RomPayloadException : NzbDroneException
    {
        public RomPayloadException(NoIntroVerificationReason reason, string message)
            : base(message)
        {
            Reason = reason;
        }

        public RomPayloadException(NoIntroVerificationReason reason, string message, Exception innerException)
            : base(message, innerException)
        {
            Reason = reason;
        }

        public NoIntroVerificationReason Reason { get; }
    }

    /// <summary>
    /// The ROM a library file holds, which is what the catalogs list: the file
    /// itself, or the one file inside a zip. Read in place, nothing is extracted
    /// to disk.
    /// </summary>
    public sealed class RomPayload : IDisposable
    {
        private readonly IDiskProvider _diskProvider;
        private readonly string _path;
        private readonly ZipFile _zipFile;
        private readonly ZipEntry _member;

        private RomPayload(IDiskProvider diskProvider, string path, ZipFile zipFile, ZipEntry member)
        {
            _diskProvider = diskProvider;
            _path = path;
            _zipFile = zipFile;
            _member = member;
        }

        public string FileName => Path.GetFileName(_member == null ? _path : _member.Name);

        public static bool IsZip(string path)
        {
            return ".zip".Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase);
        }

        public static RomPayload Open(IDiskProvider diskProvider, string path)
        {
            if (!IsZip(path))
            {
                return new RomPayload(diskProvider, path, null, null);
            }

            var stream = diskProvider.OpenReadStream(path);
            ZipFile zipFile = null;

            try
            {
                zipFile = new ZipFile(stream);
                var members = zipFile.Cast<ZipEntry>().Where(x => x.IsFile).ToList();

                if (members.Count > 1)
                {
                    throw new RomPayloadException(NoIntroVerificationReason.MultipleFiles, "The zip holds more than one file");
                }

                if (members.Count == 0)
                {
                    throw new RomPayloadException(NoIntroVerificationReason.BadArchive, "The zip is empty");
                }

                return new RomPayload(diskProvider, path, zipFile, members[0]);
            }
            catch (Exception ex)
            {
                zipFile?.Close();
                stream.Dispose();

                if (ex is SharpZipBaseException or EndOfStreamException)
                {
                    throw new RomPayloadException(NoIntroVerificationReason.BadArchive, "The zip cannot be read", ex);
                }

                throw;
            }
        }

        public NoIntroHashTriplet ComputeHashes()
        {
            if (_member == null)
            {
                using var file = _diskProvider.OpenReadStream(_path);

                return NoIntroRomHasher.Compute(file);
            }

            try
            {
                using var stream = _zipFile.GetInputStream(_member);
                var hashes = NoIntroRomHasher.Compute(stream);

                // Reading a member does not check it, and a damaged one must not
                // come out as an unknown dump.
                if (!hashes.Crc32.Equals(_member.Crc.ToString("X8"), StringComparison.OrdinalIgnoreCase))
                {
                    throw new RomPayloadException(NoIntroVerificationReason.BadArchive, "The file in the zip does not match its checksum");
                }

                return hashes;
            }
            catch (Exception ex) when (ex is SharpZipBaseException or EndOfStreamException)
            {
                throw new RomPayloadException(NoIntroVerificationReason.BadArchive, "The zip cannot be read", ex);
            }
        }

        public void Dispose()
        {
            _zipFile?.Close();
        }
    }
}
