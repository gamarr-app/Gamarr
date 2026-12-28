using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NLog;
using FileIdentity = System.ValueTuple<ulong, ulong, ulong>;

namespace NzbDrone.Windows.Disk
{
    /// <summary>
    /// Tells whether two paths reach one file or folder on a Windows disk.
    /// </summary>
    public static class WindowsFileIdentity
    {
        private const uint FILE_SHARE_READ = 0x1;
        private const uint FILE_SHARE_WRITE = 0x2;
        private const uint FILE_SHARE_DELETE = 0x4;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        private const int FILE_ID_INFO_CLASS = 18;

        public static bool IsSameFile(string first, string second, Logger logger)
        {
            if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
            {
                return false;
            }

            var firstIdentity = GetFileIdentity(first, logger);

            if (firstIdentity == null)
            {
                return false;
            }

            var secondIdentity = GetFileIdentity(second, logger);

            if (secondIdentity == null)
            {
                return false;
            }

            // Compare like with like: the extended id carries the full 64-bit
            // volume serial and a 128-bit file id, the legacy one 32 and 64
            // bits. A share may answer only one of the queries, or answer the
            // extended one in a different shape than the local volume does, so
            // a match on either form counts. A false "same" only skips a
            // transfer; a false "different" is what deletes the only copy.
            var (firstExtended, firstLegacy) = firstIdentity.Value;
            var (secondExtended, secondLegacy) = secondIdentity.Value;

            return (firstExtended.HasValue && firstExtended.Equals(secondExtended)) ||
                   (firstLegacy.HasValue && firstLegacy.Equals(secondLegacy));
        }

        // Volume serial + file id, read from a handle, is the file's identity
        // regardless of the path used to reach it (UNC share vs mapped drive,
        // junction, symlink). Null when the path can't be opened or neither
        // query answers: identity unknown, never "same".
        private static (FileIdentity? Extended, FileIdentity? Legacy)? GetFileIdentity(string path, Logger logger)
        {
            try
            {
                if (path.Length > 256 && !path.StartsWith(@"\\?\"))
                {
                    path = path.StartsWith(@"\\") ? string.Concat(@"\\?\UNC\", path.AsSpan(2)) : @"\\?\" + path;
                }

                // Zero desired access: only metadata is read, so the open neither
                // needs read rights nor conflicts with a handle holding the file
                // exclusively. Backup semantics lets directories open too.
                using var handle = CreateFile(path,
                    0,
                    FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_FLAG_BACKUP_SEMANTICS,
                    IntPtr.Zero);

                if (handle.IsInvalid)
                {
                    return null;
                }

                FileIdentity? extended = null;
                FileIdentity? legacy = null;

                if (GetFileInformationByHandleEx(handle, FILE_ID_INFO_CLASS, out var idInfo, (uint)Marshal.SizeOf<FILE_ID_INFO>()) &&
                    (idInfo.FileIdLow != 0 || idInfo.FileIdHigh != 0))
                {
                    extended = (idInfo.VolumeSerialNumber, idInfo.FileIdLow, idInfo.FileIdHigh);
                }

                if (GetFileInformationByHandle(handle, out var info) &&
                    (info.FileIndexHigh != 0 || info.FileIndexLow != 0))
                {
                    legacy = (info.VolumeSerialNumber, ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow, 0);
                }

                if (extended == null && legacy == null)
                {
                    return null;
                }

                return (extended, legacy);
            }
            catch (Exception ex)
            {
                logger.Debug(ex, "Unable to read file identity of '{0}'", path);
                return null;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out BY_HANDLE_FILE_INFORMATION lpFileInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandleEx(SafeFileHandle hFile, int fileInformationClass, out FILE_ID_INFO lpFileInformation, uint dwBufferSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct BY_HANDLE_FILE_INFORMATION
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILE_ID_INFO
        {
            public ulong VolumeSerialNumber;
            public ulong FileIdLow;
            public ulong FileIdHigh;
        }
    }
}
