using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles
{
    public interface IComponentFolderService
    {
        void Organize(Game game, List<GameFile> existingGameFiles);
    }

    /// <summary>
    /// Puts the update and DLC folders of a game folder into the
    /// "Updates/&lt;version&gt;" and "DLC/&lt;name&gt;" layout, and tracks the
    /// ones that have no record.
    /// </summary>
    public class ComponentFolderService : IComponentFolderService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameComponentRepository _componentRepository;
        private readonly Logger _logger;

        public ComponentFolderService(IDiskProvider diskProvider,
                                      IMediaFileService mediaFileService,
                                      IGameComponentRepository componentRepository,
                                      Logger logger)
        {
            _diskProvider = diskProvider;
            _mediaFileService = mediaFileService;
            _componentRepository = componentRepository;
            _logger = logger;
        }

        /// <summary>
        /// Records it adopts are added to <paramref name="existingGameFiles"/>.
        /// </summary>
        public void Organize(Game game, List<GameFile> existingGameFiles)
        {
            NormalizeNestedUpdateFolders(game);
            SplitBundledDlcFolders(game);
            AdoptUntrackedComponentFolders(game, existingGameFiles);
        }

        // Some releases ship the base game with separate update packages
        // inside ("game.iso" + "update_1.7.1/update.iso"). After such a
        // release imports as the base, those folders sit at the game root;
        // move them into the canonical Updates/<version> layout so they become
        // their own components (#149). Only VERSIONED update-style names are
        // touched — a bare "patch"/"DLC" folder is often integral game content
        // and must not be relocated.
        private static readonly Regex NestedUpdateFolderRegex = new (@"^(update|patch|hotfix)e?s?(?=[\s._-]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private void NormalizeNestedUpdateFolders(Game game)
        {
            foreach (var dir in _diskProvider.GetDirectories(game.Path))
            {
                var name = Path.GetFileName(dir);

                if (!NestedUpdateFolderRegex.IsMatch(name))
                {
                    continue;
                }

                // Pad: the version regexes require a leading delimiter, which a bare
                // folder name like "update_1.7.1" lacks.
                var version = QualityParser.ParseGameVersion($" {name} ");

                if (version?.HasValue != true)
                {
                    continue;
                }

                var destination = Path.Combine(game.Path, GameFileUnit.UpdatesFolder, GameFileUnit.VersionFolderName(version));

                if (_diskProvider.FolderExists(destination))
                {
                    continue;
                }

                if (TryMoveIntoUnitFolder(dir, destination))
                {
                    _logger.Info("Moved nested update package '{0}' to '{1}'", name, destination);
                }
            }
        }

        // Bundled DLC splitting (#149): a release can ship the base plus
        // separately-packaged DLC ("game.iso" + "Beach.Pack.DLC/dlc.iso").
        // Splitting is only safe when BOTH hold:
        //  - the folder name matches a metadata-confirmed DLC slot (IGDB or
        //    Steam), so we know it IS that DLC and not game content, and
        //  - the folder contains a packaged payload (disc image / archive)
        //    rather than loose files — GOG-style installers lay integral DLC
        //    data into the game tree, and those folders must stay put.
        private static readonly string[] DlcPayloadExtensions = { ".iso", ".rar", ".zip", ".7z", ".bin", ".nrg", ".mds", ".pkg" };

        private void SplitBundledDlcFolders(Game game)
        {
            var dlcSlots = _componentRepository.GetByGame(game.Id)
                .Where(c => c.ComponentType == GameComponentType.Dlc &&
                            (c.Key.StartsWith("igdb:") || c.Key.StartsWith("steam:")))
                .ToList();

            if (!dlcSlots.Any())
            {
                return;
            }

            foreach (var dir in _diskProvider.GetDirectories(game.Path))
            {
                var name = Path.GetFileName(dir);

                if (GameFileUnit.IsUnitFolderName(name))
                {
                    continue;
                }

                var slot = dlcSlots.FirstOrDefault(s => GameComponentMatcher.ReleaseMatchesDlcTitle(name, s.Title));

                if (slot == null)
                {
                    continue;
                }

                var hasPackagedPayload = _diskProvider.GetFiles(dir, false)
                    .Any(f => DlcPayloadExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));

                if (!hasPackagedPayload)
                {
                    _logger.Debug("Folder '{0}' matches DLC '{1}' but has no packaged payload — leaving in place as game content", name, slot.Title);
                    continue;
                }

                var destination = Path.Combine(game.Path, GameFileUnit.DlcFolder, name);

                if (_diskProvider.FolderExists(destination))
                {
                    continue;
                }

                if (TryMoveIntoUnitFolder(dir, destination))
                {
                    _logger.Info("Split bundled DLC '{0}' (matches '{1}') into '{2}'", name, slot.Title, destination);
                }
            }
        }

        // Canonical component subfolders (Updates/<version>, DLC/<name>) that
        // exist on disk without a GameFile record — from the normalization
        // above or dropped in manually — get adopted as tracked units.
        private void AdoptUntrackedComponentFolders(Game game, List<GameFile> existingGameFiles)
        {
            foreach (var container in new[] { GameFileUnit.UpdatesFolder, GameFileUnit.DlcFolder })
            {
                var containerPath = Path.Combine(game.Path, container);

                if (!_diskProvider.FolderExists(containerPath))
                {
                    continue;
                }

                foreach (var dir in _diskProvider.GetDirectories(containerPath))
                {
                    var relativePath = Path.Combine(container, Path.GetFileName(dir));

                    // PathEquals rejects non-rooted paths, so relative paths
                    // must be compared as normalized strings (Sentry 7620897427:
                    // the throw aborted every rescan of a game with tracked
                    // DLC/ files).
                    var normalized = relativePath.Replace('\\', '/');

                    // A folder whose files already have records of their own
                    // (packages, files named by the DLC format) is tracked: a
                    // folder record on top would list them twice.
                    if (existingGameFiles.Any(f => f.RelativePath.IsNotNullOrWhiteSpace() &&
                                                   (f.RelativePath.Replace('\\', '/').Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
                                                    f.RelativePath.Replace('\\', '/').StartsWith(normalized + "/", StringComparison.OrdinalIgnoreCase))))
                    {
                        continue;
                    }

                    var adopted = new GameFile
                    {
                        GameId = game.Id,
                        RelativePath = relativePath,
                        Size = _diskProvider.GetFolderSize(dir),
                        DateAdded = DateTime.UtcNow,
                        Quality = new QualityModel { Quality = Quality.Unknown },
                        Languages = new List<Language> { Language.Unknown },
                        GameVersion = container == GameFileUnit.UpdatesFolder ? QualityParser.ParseGameVersion($" {Path.GetFileName(dir)} ") : null
                    };

                    _logger.Info("Adopting untracked component folder as {0}", relativePath);
                    _mediaFileService.Add(adopted);
                    existingGameFiles.Add(adopted);
                }
            }
        }

        // A locked or partially-written folder must not abort the whole scan. It
        // stays where it is, and the next scan tries again.
        private bool TryMoveIntoUnitFolder(string source, string destination)
        {
            try
            {
                _diskProvider.CreateFolder(Path.GetDirectoryName(destination));
                _diskProvider.MoveFolder(source, destination);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to move '{0}' to '{1}', leaving it in place", source, destination);
                return false;
            }
        }
    }
}
