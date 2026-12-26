using System.IO;
using System.Linq;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    /// <summary>
    /// What the folders around a PlayStation package say it is
    /// (<see cref="ConsolePackages"/>).
    /// </summary>
    public class AggregatePackageRole : IAggregateLocalGame
    {
        // After AggregateGame, whose game says whether this is PlayStation.
        public int Order => 2;

        private readonly IDiskProvider _diskProvider;

        public AggregatePackageRole(IDiskProvider diskProvider)
        {
            _diskProvider = diskProvider;
        }

        public LocalGame Aggregate(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            var path = localGame.Path;

            if (!ConsolePackages.AppliesTo(localGame.Game) || path.IsNullOrWhiteSpace())
            {
                return localGame;
            }

            var isPackage = ConsolePackages.IsPackage(path);

            if (!isPackage && !GameArchiveFiles.IsArchiveFile(path))
            {
                return localGame;
            }

            // Folders above the download belong to the download client, and a
            // download of one file has no folder to say anything.
            var download = downloadClientItem?.OutputPath.FullPath;
            var relativePath = path;

            if (download.IsNotNullOrWhiteSpace())
            {
                if (download.PathEquals(path))
                {
                    return localGame;
                }

                if (download.IsParentPath(path))
                {
                    relativePath = download.GetRelativePath(path);
                }
            }

            if (isPackage)
            {
                var siblings = _diskProvider.GetDirectories(Path.GetDirectoryName(path)).Select(Path.GetFileName);

                localGame.PackageContentType = ConsolePackages.GetRole(relativePath, siblings);
            }
            else
            {
                localGame.PackageContentType = ConsolePackages.GetFolderRole(relativePath);
            }

            return localGame;
        }
    }
}
