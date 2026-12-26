using System.Collections.Generic;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Games;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Parser.Model
{
    public class LocalGame
    {
        public LocalGame()
        {
            CustomFormats = new List<CustomFormat>();
        }

        public string Path { get; set; }
        public long Size { get; set; }
        public ParsedGameInfo FileGameInfo { get; set; }
        public ParsedGameInfo DownloadClientGameInfo { get; set; }
        public DownloadClientItem DownloadItem { get; set; }
        public ParsedGameInfo FolderGameInfo { get; set; }
        public Game Game { get; set; }
        public List<DeletedGameFile> OldFiles { get; set; }
        public QualityModel Quality { get; set; }
        public List<Language> Languages { get; set; }
        public IndexerFlags IndexerFlags { get; set; }
        public MediaInfoModel MediaInfo { get; set; }
        public bool ExistingFile { get; set; }
        public bool SceneSource { get; set; }
        public string ReleaseGroup { get; set; }
        public string Edition { get; set; }
        public string SceneName { get; set; }
        public bool OtherVideoFiles { get; set; }
        public List<CustomFormat> CustomFormats { get; set; }
        public int CustomFormatScore { get; set; }
        public GrabbedReleaseInfo Release { get; set; }

        // The title this file's release was grabbed as, when the grab history
        // names exactly this game. Custom formats are scored on it, and the
        // imported GameFile keeps it, so the import-time upgrade check and every
        // later one compare the same text.
        public string GrabTitle => Release?.GetTitleForGame(Game?.Id ?? 0);
        public bool ScriptImported { get; set; }
        public string FileNameBeforeRename { get; set; }
        public bool ShouldImportExtras { get; set; }
        public List<string> PossibleExtraFiles { get; set; }

        // Transient import routing: when set, the folder import lands in this
        // subfolder of the game folder (update-alongside imports, #149 phase 0)
        // instead of the game folder root.
        public string ImportSubfolder { get; set; }

        // Transient: set by manual import when several loose files are imported
        // for one game in the same run. See ImportSetRole.
        public ImportSetRole SetRole { get; set; }

        // Transient: set by the import decision peek when this release is just
        // an archive — either wrapping a single game file, or
        // (ExtractWholeArchive) holding a payload tree that imports at
        // folder granularity. When it is set, Path points at the archive, Size
        // is the UNCOMPRESSED size, and the mover extracts instead of
        // transferring.
        public GameArchiveInspection ArchiveInspection { get; set; }

        // Transient: set instead of ArchiveInspection when the release IS an
        // archive (typically a multi-volume set) that cannot be imported, with
        // the reason, naming the file: a volume is missing, it is password
        // protected or damaged. NotArchiveSpecification rejects with it.
        public string ArchiveProblem { get; set; }

        // Transient: what the folders of a PlayStation package release say this
        // file is (ConsolePackages). It outranks every reading of a release
        // name: a package under DLC/ is never the base game, and the one beside
        // that folder is.
        public ReleaseContentType? PackageContentType { get; set; }

        // Best parsed release content type across the available sources
        // (same precedence as GameVersion above).
        public ReleaseContentType ContentType
        {
            get
            {
                if (PackageContentType.HasValue)
                {
                    return PackageContentType.Value;
                }

                // The slot the grab was made for outranks every reading of a
                // name: the user asked for that component.
                switch (Release?.ComponentType)
                {
                    case Games.Components.GameComponentType.Dlc:
                        return ReleaseContentType.DlcOnly;
                    case Games.Components.GameComponentType.Update:
                        return ReleaseContentType.UpdateOnly;
                }

                if (FileGameInfo?.ContentType is { } fileType && fileType != ReleaseContentType.Unknown)
                {
                    return fileType;
                }

                if (DownloadClientGameInfo?.ContentType is { } clientType && clientType != ReleaseContentType.Unknown)
                {
                    return clientType;
                }

                if (FolderGameInfo?.ContentType is { } folderType && folderType != ReleaseContentType.Unknown)
                {
                    return folderType;
                }

                // The release this download was grabbed as. A single-file torrent
                // is named after its file ("Game Sunbreak Deluxe Kit [id][0].nsp"),
                // which says nothing about being DLC, while the release title the
                // user chose ("... [DLC]") does. Without this a grabbed DLC
                // imported as the base game and replaced it.
                var grabbedType = GrabbedContentType();

                if (grabbedType != ReleaseContentType.Unknown)
                {
                    return grabbedType;
                }

                return ReleaseContentType.Unknown;
            }
        }

        private string _grabbedTitle;
        private ReleaseContentType _grabbedType;

        private ReleaseContentType GrabbedContentType()
        {
            var title = Release?.Title;

            if (title == null)
            {
                return ReleaseContentType.Unknown;
            }

            if (title != _grabbedTitle)
            {
                _grabbedTitle = title;
                _grabbedType = ContentTypeParser.ParseContentType(title);
            }

            return _grabbedType;
        }

        // A release that fills a component slot (DLC, season pass, update)
        // imports ALONGSIDE the base game instead of replacing it (#149 phase
        // 0). Quality parsing can flag an update release that the content-type
        // parse missed, so both signals count.
        //
        // The import decision (UpgradeSpecification) and the mover
        // (UpgradeMediaFileService) MUST agree on this: the mover imported the
        // release next to the base while the decision compared it against the
        // base file, so a DLC download was rejected forever (#204).
        public bool IsComponentRelease => PackageContentType != ReleaseContentType.BaseGame && ContentType.IsAddOn(Quality);

        // Best parsed game version across the available sources. A parsed info
        // always carries a GameVersion object (never null), so pick the first
        // one that actually parsed a version token (HasValue) instead of
        // null-coalescing, which would stop at a valueless file version.
        public GameVersion GameVersion
        {
            get
            {
                if (FileGameInfo?.GameVersion?.HasValue == true)
                {
                    return FileGameInfo.GameVersion;
                }

                if (DownloadClientGameInfo?.GameVersion?.HasValue == true)
                {
                    return DownloadClientGameInfo.GameVersion;
                }

                if (FolderGameInfo?.GameVersion?.HasValue == true)
                {
                    return FolderGameInfo.GameVersion;
                }

                return null;
            }
        }

        public override string ToString()
        {
            return Path;
        }
    }
}
