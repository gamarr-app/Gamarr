using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Diacritical;
using NLog;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Games.Translations;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.RomCatalog;

namespace NzbDrone.Core.Organizer
{
    public interface IBuildFileNames
    {
        string BuildFileName(Game game, GameFile gameFile, NamingConfig namingConfig = null, List<CustomFormat> customFormats = null);

        // For a file that is only being imported: it has no component link yet,
        // so what it is (update/DLC) comes from the release being imported.
        string BuildImportFileName(Game game, GameFile gameFile, LocalGame localGame, List<CustomFormat> customFormats);

        // Explicit component, for callers that already know what the file is
        // (the naming preview). A null component is the base game.
        string BuildFileName(Game game, GameFile gameFile, NamingConfig namingConfig, List<CustomFormat> customFormats, ComponentNameContext component);
        string BuildFilePath(Game game, string fileName, string extension);
        string GetGameFolder(Game game, NamingConfig namingConfig = null);
    }

    public class FileNameBuilder : IBuildFileNames
    {
        private readonly INamingConfigService _namingConfigService;
        private readonly IQualityDefinitionService _qualityDefinitionService;
        private readonly IGameTranslationService _gameTranslationService;
        private readonly ICustomFormatCalculationService _formatCalculator;
        private readonly IGameComponentRepository _componentRepository;
        private readonly INoIntroCatalogEntryRepository _noIntroEntryRepository;
        private readonly Logger _logger;

        private static readonly Regex TitleRegex = new Regex(@"(?<tag>\{(?<prefix>[-{ ._\[(]*)(?:edition-))?\{(?<prefix>[-{ ._\[(]*)(?<token>(?:[a-z0-9]+)(?:(?<separator>[- ._]+)(?:[a-z0-9]+))?)(?::(?<customFormat>[ ,a-z0-9|+-]+(?<![- ])))?(?<suffix>[-} ._)\]]*)\}",
                                                             RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static readonly Regex ReleaseYearRegex = new Regex(@"\{[-{ ._\[(]*Release[- ._]Year[-} ._)\]]*\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex GameTitleRegex = new Regex(@"(?<token>\{(?:Game)(?<separator>[- ._])(?:Clean)?(?:OriginalTitle|Title(?:The)?)(?::(?<customFormat>[a-z0-9|-]+))?\})",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex FileNameCleanupRegex = new Regex(@"([- ._])(\1)+", RegexOptions.Compiled);
        private static readonly Regex DashSeparatorRunRegex = new Regex(@"(\s-)(?:\s-)+(?=\s|$)", RegexOptions.Compiled);
        private static readonly Regex TrimSeparatorsRegex = new Regex(@"[- ._]+$", RegexOptions.Compiled);

        private static readonly Regex ScenifyRemoveChars = new Regex(@"(?<=\s)(,|<|>|\/|\\|;|:|'|""|\||`|’|~|!|\?|@|$|%|^|\*|-|_|=){1}(?=\s)|('|`|’|:|\?|,)(?=(?:(?:s|m|t|ve|ll|d|re)\s)|\s|$)|(\(|\)|\[|\]|\{|\})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ScenifyReplaceChars = new Regex(@"[\/]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TitlePrefixRegex = new Regex(@"^(The|An|A) (.*?)((?: *\([^)]+\))*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex ReservedDeviceNamesRegex = new Regex(@"^(?:aux|com[1-9]|con|lpt[1-9]|nul|prn)\.", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // generated from https://www.loc.gov/standards/iso639-2/ISO-639-2_utf-8.txt
        public static readonly ImmutableDictionary<string, string> Iso639BTMap = new Dictionary<string, string>
        {
            { "alb", "sqi" },
            { "arm", "hye" },
            { "baq", "eus" },
            { "bur", "mya" },
            { "chi", "zho" },
            { "cze", "ces" },
            { "dut", "nld" },
            { "fre", "fra" },
            { "geo", "kat" },
            { "ger", "deu" },
            { "gre", "ell" },
            { "gsw", "deu" },
            { "ice", "isl" },
            { "mac", "mkd" },
            { "mao", "mri" },
            { "may", "msa" },
            { "per", "fas" },
            { "rum", "ron" },
            { "slo", "slk" },
            { "tib", "bod" },
            { "wel", "cym" },
            { "khk", "mon" },
            { "mvf", "mon" }
        }.ToImmutableDictionary();

        public static readonly ImmutableArray<string> BadCharacters = ImmutableArray.Create("\\", "/", "<", ">", "?", "*", "|", "\"");
        public static readonly ImmutableArray<string> GoodCharacters = ImmutableArray.Create("+", "+", "", "", "!", "-", "", "");

        public FileNameBuilder(INamingConfigService namingConfigService,
                               IQualityDefinitionService qualityDefinitionService,
                               IGameTranslationService gameTranslationService,
                               ICustomFormatCalculationService formatCalculator,
                               IGameComponentRepository componentRepository,
                               INoIntroCatalogEntryRepository noIntroEntryRepository,
                               Logger logger)
        {
            _namingConfigService = namingConfigService;
            _qualityDefinitionService = qualityDefinitionService;
            _gameTranslationService = gameTranslationService;
            _formatCalculator = formatCalculator;
            _componentRepository = componentRepository;
            _noIntroEntryRepository = noIntroEntryRepository;
            _logger = logger;
        }

        public string BuildFileName(Game game, GameFile gameFile, NamingConfig namingConfig = null, List<CustomFormat> customFormats = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            // Only look the component up when a format could use it.
            var component = namingConfig.RenameGames ? ResolveComponentContext(gameFile) : null;

            return BuildFileName(game, gameFile, namingConfig, customFormats, component);
        }

        public string BuildImportFileName(Game game, GameFile gameFile, LocalGame localGame, List<CustomFormat> customFormats)
        {
            var namingConfig = _namingConfigService.GetConfig();
            var component = namingConfig.RenameGames ? ResolveComponentContext(game, localGame) : null;

            return BuildFileName(game, gameFile, namingConfig, customFormats, component);
        }

        public string BuildFileName(Game game, GameFile gameFile, NamingConfig namingConfig, List<CustomFormat> customFormats, ComponentNameContext component)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            if (!namingConfig.RenameGames)
            {
                return GetOriginalTitle(gameFile, false);
            }

            if (namingConfig.RenameProfile == RenameProfile.SwitchOwnfoil)
            {
                var switchFileName = GetSwitchOwnfoilFileName(game, gameFile);

                if (switchFileName.IsNotNullOrWhiteSpace())
                {
                    return switchFileName;
                }
            }

            var noIntroFileName = GetNoIntroFileName(gameFile, namingConfig.RenameProfile);

            if (noIntroFileName.IsNotNullOrWhiteSpace())
            {
                return noIntroFileName;
            }

            if (namingConfig.StandardGameFormat.IsNullOrWhiteSpace())
            {
                throw new NamingFormatException("Standard game format cannot be empty");
            }

            var standardPattern = namingConfig.StandardGameFormat;
            var componentPattern = GetComponentFormat(namingConfig, component);

            if (componentPattern != null)
            {
                var componentName = RenderComponentFileName(componentPattern, component, BuildTokenHandlers(game, gameFile, customFormats, component, componentPattern), namingConfig);

                if (componentName.IsNotNullOrWhiteSpace())
                {
                    return componentName;
                }

                // Every token in the format was unknown for this file. A file
                // with no name is worse than one named like its siblings.
                _logger.Debug("Component file format '{0}' produced no name for {1}, using the standard game format", componentPattern, gameFile);
            }

            var tokenHandlers = BuildTokenHandlers(game, gameFile, customFormats, component, standardPattern);

            return Path.Combine(RenderPathComponents(standardPattern, tokenHandlers, namingConfig).ToArray());
        }

        // Whichever format applies, the tokens are the same set: the component
        // ones are simply blank for a file that is not that kind of component.
        private Dictionary<string, Func<TokenMatch, string>> BuildTokenHandlers(Game game, GameFile gameFile, List<CustomFormat> customFormats, ComponentNameContext component, string pattern)
        {
            var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);
            var multipleTokens = TitleRegex.Matches(pattern).Count > 1;

            AddGameTokens(tokenHandlers, game);
            AddReleaseDateTokens(tokenHandlers, game.Year);
            AddIdTokens(tokenHandlers, game);
            AddQualityTokens(tokenHandlers, game, gameFile);
            AddGameFileTokens(tokenHandlers, gameFile, multipleTokens);
            AddEditionTagsTokens(tokenHandlers, gameFile);
            AddCustomFormats(tokenHandlers, game, gameFile, customFormats);
            AddComponentTokens(tokenHandlers, component);

            return tokenHandlers;
        }

        private List<string> RenderPathComponents(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, NamingConfig namingConfig, bool removeEmptyBrackets = false)
        {
            var splitPatterns = pattern.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var components = new List<string>();

            foreach (var s in splitPatterns)
            {
                var splitPattern = s;

                var component = ReplaceTokens(splitPattern, tokenHandlers, namingConfig).Trim();

                if (removeEmptyBrackets)
                {
                    component = RemoveEmptyBrackets(component);

                    // "A - [] - B" leaves "A - - B": the dashes are no longer adjacent.
                    component = DashSeparatorRunRegex.Replace(component, "$1");
                }

                component = FileNameCleanupRegex.Replace(component, match => match.Captures[0].Value[0].ToString());
                component = TrimSeparatorsRegex.Replace(component, string.Empty);
                component = component.Replace("{ellipsis}", "...");
                component = ReplaceReservedDeviceNames(component);

                if (component.IsNotNullOrWhiteSpace())
                {
                    components.Add(component);
                }
            }

            return components;
        }

        // The Updates / DLC format names the file inside that unit's folder of
        // the game folder. The folder is not the user's to choose: the library
        // reads a file's unit (and so its component) back from the leading
        // folder, so a file named outside it would turn into a base game file
        // on the next scan. A format that already starts with the folder is
        // taken as written.
        private string RenderComponentFileName(string pattern, ComponentNameContext component, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, NamingConfig namingConfig)
        {
            var unitFolder = component.Type == GameComponentType.Update ? GameFileUnit.UpdatesFolder : GameFileUnit.DlcFolder;
            var components = RenderPathComponents(pattern, tokenHandlers, namingConfig, true);

            if (components.Count > 0 && string.Equals(components[0], unitFolder, StringComparison.OrdinalIgnoreCase))
            {
                components.RemoveAt(0);
            }

            if (components.Count == 0)
            {
                return null;
            }

            components.Insert(0, unitFolder);

            return Path.Combine(components.ToArray());
        }

        private static string GetComponentFormat(NamingConfig namingConfig, ComponentNameContext component)
        {
            var format = component?.Type switch
            {
                GameComponentType.Update => namingConfig.UpdateFileFormat,
                GameComponentType.Dlc => namingConfig.DlcFileFormat,
                _ => null
            };

            return format.IsNullOrWhiteSpace() ? null : format;
        }

        private void AddComponentTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, ComponentNameContext component)
        {
            var dlcTitle = component?.Type == GameComponentType.Dlc ? component.DlcTitle : null;
            var updateVersion = component?.Type == GameComponentType.Update && component.UpdateVersion?.HasValue == true
                ? component.UpdateVersion.ToString()
                : null;

            tokenHandlers["{DLC Title}"] = m => Truncate(dlcTitle, m.CustomFormat);
            tokenHandlers["{DLC CleanTitle}"] = m => Truncate(CleanTitle(dlcTitle ?? string.Empty), m.CustomFormat);
            tokenHandlers["{Update Version}"] = m => updateVersion ?? string.Empty;
        }

        // What a stored file is: its component link when it has one, else the
        // unit folder it sits in (the same rule the component service uses to
        // link it in the first place).
        private ComponentNameContext ResolveComponentContext(GameFile gameFile)
        {
            if (gameFile == null)
            {
                return null;
            }

            GameComponent component = null;

            if (gameFile.ComponentId > 0)
            {
                component = _componentRepository.Find(gameFile.ComponentId);
            }

            var relativePath = gameFile.RelativePath?.Replace('\\', '/');

            if (component?.ComponentType == GameComponentType.Update ||
                (component == null && GameFileUnit.IsUpdate(gameFile)))
            {
                var version = gameFile.GameVersion?.HasValue == true
                    ? gameFile.GameVersion
                    : GameVersion.Parse(component?.Key ?? FirstSegmentAfter(relativePath, GameFileUnit.UpdatesFolder));

                return ComponentNameContext.ForUpdate(version);
            }

            if (component?.ComponentType == GameComponentType.Dlc)
            {
                // A DLC the library only knows from the file (no metadata slot) is
                // titled by its name on disk, extension and all.
                var title = component.Key?.StartsWith("import:") == true && component.Title == Path.GetFileName(relativePath ?? string.Empty)
                    ? Path.GetFileNameWithoutExtension(component.Title)
                    : component.Title;

                return ComponentNameContext.ForDlc(title);
            }

            if (component == null && GameFileUnit.IsDlc(gameFile))
            {
                return ComponentNameContext.ForDlc(Path.GetFileNameWithoutExtension(FirstSegmentAfter(relativePath, GameFileUnit.DlcFolder)));
            }

            return null;
        }

        private static string FirstSegmentAfter(string relativePath, string folder)
        {
            if (relativePath == null || relativePath.Length <= folder.Length + 1)
            {
                return string.Empty;
            }

            return relativePath.Substring(folder.Length + 1).Split('/')[0];
        }

        // A release being imported has no component yet. Its content type says
        // what it will be, and a DLC takes the title of the metadata slot the
        // component service will link it to, so the name chosen now is the one
        // a later rename keeps.
        private ComponentNameContext ResolveComponentContext(Game game, LocalGame localGame)
        {
            if (localGame == null || !localGame.IsComponentRelease)
            {
                return null;
            }

            if (!localGame.ContentType.OccupiesDlcSlot())
            {
                return ComponentNameContext.ForUpdate(localGame.GameVersion);
            }

            var releaseName = Path.GetFileNameWithoutExtension(localGame.Path?.TrimEnd('/', '\\') ?? string.Empty);
            var slot = game?.Id > 0
                ? _componentRepository.GetByGame(game.Id)?
                    .Where(c => c.ComponentType == GameComponentType.Dlc)
                    .FirstOrDefault(c => GameComponentMatcher.ReleaseMatchesDlcTitle(releaseName, c.Title, game.Title))
                : null;

            return ComponentNameContext.ForDlc(slot?.Title ?? releaseName);
        }

        // The Switch layout is built from the name the dumper wrote, since the title
        // id, the nsp version and the region only ever exist there - nothing in the
        // metadata carries them. Names are tried in order of how close they are to
        // the dump itself, and the first one carrying a title id wins.
        private string GetSwitchOwnfoilFileName(Game game, GameFile gameFile)
        {
            if (gameFile == null)
            {
                return null;
            }

            var candidates = new[]
            {
                gameFile.OriginalFilePath,
                gameFile.SceneName,
                gameFile.RelativePath,
                gameFile.Path
            };

            foreach (var candidate in candidates)
            {
                if (candidate.IsNullOrWhiteSpace())
                {
                    continue;
                }

                var sourceName = Path.GetFileName(candidate.Replace('\\', '/'));
                var fileName = SwitchOwnfoilNameBuilder.BuildFileName(sourceName, game?.Title, gameFile.GameVersion);

                if (fileName.IsNotNullOrWhiteSpace())
                {
                    return fileName;
                }
            }

            return null;
        }

        private string GetNoIntroFileName(GameFile gameFile, RenameProfile renameProfile)
        {
            if (gameFile == null)
            {
                return null;
            }

            var actualFileName = GetActualFileName(gameFile);
            var catalogEntry = ResolveNoIntroCatalogEntry(gameFile, actualFileName);

            if (catalogEntry == null)
            {
                return null;
            }

            // Only the No-Intro profiles rename to a No-Intro catalog name. Under any
            // other profile a catalogued file keeps the name it already has.
            if (renameProfile is RenameProfile.Gamarr or RenameProfile.SwitchOwnfoil)
            {
                return Path.GetFileNameWithoutExtension(actualFileName);
            }

            var expectedFileName = NoIntroRenameProfileEvaluator.GetExpectedFileName(catalogEntry, actualFileName, renameProfile);
            return Path.GetFileNameWithoutExtension(expectedFileName);
        }

        private NoIntroCatalogEntry ResolveNoIntroCatalogEntry(GameFile gameFile, string actualFileName)
        {
            if (actualFileName.IsNullOrWhiteSpace())
            {
                return null;
            }

            if (gameFile.ComponentId > 0)
            {
                var component = _componentRepository.Get(gameFile.ComponentId);

                if (component != null)
                {
                    return FindMatchingCatalogEntry(component, actualFileName);
                }
            }

            if (gameFile.GameId <= 0)
            {
                return null;
            }

            return _componentRepository.GetByGame(gameFile.GameId)
                .Where(IsNoIntroComponent)
                .Select(component => FindMatchingCatalogEntry(component, actualFileName))
                .FirstOrDefault(entry => entry != null);
        }

        private NoIntroCatalogEntry FindMatchingCatalogEntry(GameComponent component, string actualFileName)
        {
            if (component == null)
            {
                return null;
            }

            return _noIntroEntryRepository.All()
                .Where(entry => IsComponentCatalogMatch(component, entry) && EntryMatchesActualFileName(entry, actualFileName))
                .OrderBy(entry => entry.SystemKey)
                .ThenBy(entry => entry.CanonicalName)
                .FirstOrDefault();
        }

        private static bool EntryMatchesActualFileName(NoIntroCatalogEntry entry, string actualFileName)
        {
            if (entry == null || actualFileName.IsNullOrWhiteSpace())
            {
                return false;
            }

            return string.Equals(entry.CanonicalFileName, actualFileName, StringComparison.Ordinal) ||
                string.Equals(entry.NumberedCanonicalFileName, actualFileName, StringComparison.Ordinal);
        }

        private static bool IsNoIntroComponent(GameComponent component)
        {
            return component.ComponentType is GameComponentType.NoIntroRetailRom or
                GameComponentType.NoIntroMultiboot or
                GameComponentType.NoIntroVideo or
                GameComponentType.NoIntroBios or
                GameComponentType.NoIntroRomhackOrUnverified;
        }

        private static bool IsComponentCatalogMatch(string componentTitle, NoIntroCatalogEntry entry)
        {
            if (entry == null || entry.CanonicalName.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (!entry.ParentCanonicalName.IsNullOrWhiteSpace() && entry.ParentCanonicalName == componentTitle)
            {
                return true;
            }

            return entry.CanonicalName == componentTitle || entry.CanonicalName.StartsWith($"{componentTitle} (", StringComparison.Ordinal);
        }

        private static bool IsComponentCatalogMatch(GameComponent component, NoIntroCatalogEntry entry)
        {
            if (component == null || entry == null || entry.CanonicalName.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (IsNoIntroComponent(component))
            {
                if (component.Key?.EndsWith($":{Parser.Parser.ToUrlSlug(entry.CanonicalName, true)}", StringComparison.Ordinal) == true)
                {
                    return true;
                }
            }

            return IsComponentCatalogMatch(component.Title, entry);
        }

        private static string GetActualFileName(GameFile gameFile)
        {
            if (gameFile.OriginalFilePath.IsNotNullOrWhiteSpace())
            {
                return Path.GetFileName(gameFile.OriginalFilePath);
            }

            if (gameFile.RelativePath.IsNotNullOrWhiteSpace())
            {
                return Path.GetFileName(gameFile.RelativePath);
            }

            return Path.GetFileName(gameFile.Path);
        }

        public string BuildFilePath(Game game, string fileName, string extension)
        {
            Ensure.That(extension, () => extension).IsNotNullOrWhiteSpace();

            var path = game.Path;

            return Path.Combine(path, fileName + extension);
        }

        public string GetGameFolder(Game game, NamingConfig namingConfig = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);

            AddGameTokens(tokenHandlers, game);
            AddReleaseDateTokens(tokenHandlers, game.Year);
            AddIdTokens(tokenHandlers, game);

            // The Switch layout is one folder per game named for the game and nothing
            // else - no year, no tags - so the folder format is fixed with the file
            // name format rather than left to the user's pattern.
            var pattern = namingConfig.RenameProfile == RenameProfile.SwitchOwnfoil
                ? "{Game Title}"
                : namingConfig.GameFolderFormat;
            var splitPatterns = pattern.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var components = new List<string>();

            foreach (var s in splitPatterns)
            {
                var splitPattern = s;

                var component = ReplaceTokens(splitPattern, tokenHandlers, namingConfig);
                component = CleanFolderName(component);
                component = component.Replace("{ellipsis}", "...");
                component = ReplaceReservedDeviceNames(component);

                if (component.IsNotNullOrWhiteSpace())
                {
                    components.Add(component);
                }
            }

            return Path.Combine(components.ToArray());
        }

        public static string CleanTitle(string title)
        {
            title = title.Replace("&", "and");
            title = ScenifyReplaceChars.Replace(title, " ");
            title = ScenifyRemoveChars.Replace(title, string.Empty);

            return title.RemoveDiacritics();
        }

        public static string TitleThe(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            return TitlePrefixRegex.Replace(title, "$2, $1$3");
        }

        public static string CleanTitleThe(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            if (TitlePrefixRegex.IsMatch(title))
            {
                var splitResult = TitlePrefixRegex.Split(title);
                return $"{CleanTitle(splitResult[2]).Trim()}, {splitResult[1]}{CleanTitle(splitResult[3])}";
            }

            return CleanTitle(title);
        }

        public static string TitleFirstCharacter(string title)
        {
            if (char.IsLetterOrDigit(title[0]))
            {
                return title.Substring(0, 1).ToUpper().RemoveDiacritics()[0].ToString();
            }

            // Try the second character if the first was non alphanumeric
            if (char.IsLetterOrDigit(title[1]))
            {
                return title.Substring(1, 1).ToUpper().RemoveDiacritics()[0].ToString();
            }

            // Default to "_" if no alphanumeric character can be found in the first 2 positions
            return "_";
        }

        public static string CleanFileName(string name)
        {
            return CleanFileName(name, NamingConfig.Default);
        }

        public static string CleanFolderName(string name)
        {
            name = FileNameCleanupRegex.Replace(name, match => match.Captures[0].Value[0].ToString());

            name = RemoveEmptyBrackets(name);

            // Remove tag-style braces with only a label and no value (e.g., {steam-} or {{steamid-}})
            // Also handles cases where closing braces were consumed by regex suffix (e.g., {{steam- or {igdb-)
            name = Regex.Replace(name, @"\s*\{{1,2}[a-z]+-\}{0,2}(?=[\s}]|$)", string.Empty, RegexOptions.IgnoreCase);

            return name.Trim(' ', '.');
        }

        // Empty brackets left behind when a token in them had no value
        // (e.g. a missing year).
        private static string RemoveEmptyBrackets(string name)
        {
            name = Regex.Replace(name, @"\s*\(\s*\)", string.Empty);
            name = Regex.Replace(name, @"\s*\[\s*\]", string.Empty);
            name = Regex.Replace(name, @"\s*\{\s*\}", string.Empty);

            return name;
        }

        private void AddGameTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Game game)
        {
            tokenHandlers["{Game Title}"] = m => Truncate(GetLanguageTitle(game, m.CustomFormat), m.CustomFormat);
            tokenHandlers["{Game CleanTitle}"] = m => Truncate(CleanTitle(GetLanguageTitle(game, m.CustomFormat)), m.CustomFormat);
            tokenHandlers["{Game TitleThe}"] = m => Truncate(TitleThe(game.Title), m.CustomFormat);
            tokenHandlers["{Game CleanTitleThe}"] = m => Truncate(CleanTitleThe(game.Title), m.CustomFormat);
            tokenHandlers["{Game TitleFirstCharacter}"] = m => TitleFirstCharacter(TitleThe(GetLanguageTitle(game, m.CustomFormat)));
            tokenHandlers["{Game OriginalTitle}"] = m => Truncate(game.GameMetadata.Value.OriginalTitle, m.CustomFormat) ?? string.Empty;
            tokenHandlers["{Game CleanOriginalTitle}"] = m => Truncate(CleanTitle(game.GameMetadata.Value.OriginalTitle ?? string.Empty), m.CustomFormat);

            tokenHandlers["{Game Certification}"] = m => game.GameMetadata.Value.Certification ?? string.Empty;
            tokenHandlers["{Game Collection}"] = m => Truncate(game.GameMetadata.Value.CollectionTitle, m.CustomFormat) ?? string.Empty;
            tokenHandlers["{Game CollectionThe}"] = m => Truncate(TitleThe(game.GameMetadata.Value.CollectionTitle), m.CustomFormat) ?? string.Empty;
            tokenHandlers["{Game CleanCollectionThe}"] = m => Truncate(CleanTitleThe(game.GameMetadata.Value.CollectionTitle), m.CustomFormat) ?? string.Empty;
        }

        private string GetLanguageTitle(Game game, string isoCodes)
        {
            if (isoCodes.IsNotNullOrWhiteSpace())
            {
                foreach (var isoCode in isoCodes.Split('|'))
                {
                    var language = IsoLanguages.Find(isoCode.ToLower())?.Language;

                    if (language == null)
                    {
                        continue;
                    }

                    var titles = game.GameMetadata.Value.Translations.Where(t => t.Language == language).ToList();

                    if (!game.GameMetadata.Value.Translations.Any())
                    {
                        titles = _gameTranslationService.GetAllTranslationsForGameMetadata(game.GameMetadataId).Where(t => t.Language == language).ToList();
                    }

                    return titles.FirstOrDefault()?.Title ?? game.Title;
                }
            }

            return game.Title;
        }

        private void AddEditionTagsTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, GameFile gameFile)
        {
            if (gameFile.Edition.IsNotNullOrWhiteSpace())
            {
                tokenHandlers["{Edition Tags}"] = m => Truncate(GetEditionToken(gameFile), m.CustomFormat);
            }
        }

        private void AddReleaseDateTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, int releaseYear)
        {
            if (releaseYear == 0)
            {
                tokenHandlers["{Release Year}"] = m => string.Empty;
                return;
            }

            tokenHandlers["{Release Year}"] = m => string.Format("{0}", releaseYear.ToString()); // Do I need m.CustomFormat?
        }

        private void AddIdTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Game game)
        {
            tokenHandlers["{IgdbId}"] = m => game.GameMetadata.Value.IgdbId > 0 ? game.GameMetadata.Value.IgdbId.ToString() : string.Empty;
            tokenHandlers["{SteamAppId}"] = m => game.GameMetadata.Value.SteamAppId > 0 ? game.GameMetadata.Value.SteamAppId.ToString() : string.Empty;
        }

        private void AddGameFileTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, GameFile gameFile, bool multipleTokens)
        {
            tokenHandlers["{Original Title}"] = m => GetOriginalTitle(gameFile, multipleTokens);
            tokenHandlers["{Original Filename}"] = m => GetOriginalFileName(gameFile, multipleTokens);
            tokenHandlers["{Release Group}"] = m => gameFile.ReleaseGroup.IsNullOrWhiteSpace() ? m.DefaultValue("Gamarr") : Truncate(gameFile.ReleaseGroup, m.CustomFormat);
        }

        private void AddQualityTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Game game, GameFile gameFile)
        {
            if (gameFile?.Quality?.Quality == null)
            {
                tokenHandlers["{Quality Full}"] = m => "";
                tokenHandlers["{Quality Title}"] = m => "";
                tokenHandlers["{Quality Proper}"] = m => "";
                tokenHandlers["{Quality Real}"] = m => "";
                return;
            }

            var qualityTitle = _qualityDefinitionService.Get(gameFile.Quality.Quality).Title;
            var qualityProper = GetQualityProper(game, gameFile.Quality);
            var qualityReal = GetQualityReal(game, gameFile.Quality);

            tokenHandlers["{Quality Full}"] = m => string.Format("{0} {1} {2}", qualityTitle, qualityProper, qualityReal);
            tokenHandlers["{Quality Title}"] = m => qualityTitle;
            tokenHandlers["{Quality Proper}"] = m => qualityProper;
            tokenHandlers["{Quality Real}"] = m => qualityReal;
        }

        private void AddCustomFormats(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Game game, GameFile gameFile, List<CustomFormat> customFormats = null)
        {
            if (customFormats == null)
            {
                gameFile.Game = game;
                customFormats = _formatCalculator.ParseCustomFormat(gameFile, game);
            }

            tokenHandlers["{Custom Formats}"] = m => GetCustomFormatsToken(customFormats, m.CustomFormat);
            tokenHandlers["{Custom Format}"] = m =>
            {
                if (m.CustomFormat.IsNullOrWhiteSpace())
                {
                    return string.Empty;
                }

                return customFormats.FirstOrDefault(x => x.IncludeCustomFormatWhenRenaming && x.Name == m.CustomFormat)?.ToString() ?? string.Empty;
            };
        }

        private string GetCustomFormatsToken(List<CustomFormat> customFormats, string filter)
        {
            var tokens = customFormats.Where(x => x.IncludeCustomFormatWhenRenaming).ToList();

            var filteredTokens = tokens;

            if (filter.IsNotNullOrWhiteSpace())
            {
                if (filter.StartsWith("-"))
                {
                    var splitFilter = filter.Substring(1).Split(',');
                    filteredTokens = tokens.Where(c => !splitFilter.Contains(c.Name)).ToList();
                }
                else
                {
                    var splitFilter = filter.Split(',');
                    filteredTokens = tokens.Where(c => splitFilter.Contains(c.Name)).ToList();
                }
            }

            return string.Join(" ", filteredTokens);
        }

        private string GetLanguagesToken(List<string> mediaInfoLanguages, string filter, bool skipEnglishOnly, bool quoted)
        {
            var tokens = new List<string>();
            foreach (var item in mediaInfoLanguages)
            {
                if (!string.IsNullOrWhiteSpace(item) && item != "und")
                {
                    tokens.Add(item.Trim());
                }
            }

            for (var i = 0; i < tokens.Count; i++)
            {
                try
                {
                    var token = tokens[i].ToLowerInvariant();
                    if (Iso639BTMap.TryGetValue(token, out var mapped))
                    {
                        token = mapped;
                    }

                    var cultureInfo = new CultureInfo(token);
                    tokens[i] = cultureInfo.TwoLetterISOLanguageName.ToUpper();
                }
                catch
                {
                }
            }

            tokens = tokens.Distinct().ToList();

            var filteredTokens = tokens;

            // Exclude or filter
            if (filter.IsNotNullOrWhiteSpace())
            {
                if (filter.StartsWith("-"))
                {
                    filteredTokens = tokens.Except(filter.Split('-')).ToList();
                }
                else
                {
                    filteredTokens = filter.Split('+').Intersect(tokens).ToList();
                }
            }

            // Replace with wildcard (maybe too limited)
            if (filter.IsNotNullOrWhiteSpace() && filter.EndsWith("+") && filteredTokens.Count != tokens.Count)
            {
                filteredTokens.Add("--");
            }

            if (skipEnglishOnly && filteredTokens.Count == 1 && filteredTokens.First() == "EN")
            {
                return string.Empty;
            }

            var response = string.Join("+", filteredTokens);

            if (quoted && response.IsNotNullOrWhiteSpace())
            {
                return $"[{response}]";
            }
            else
            {
                return response;
            }
        }

        private static string GetEditionToken(GameFile gameFile)
        {
            var edition = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(gameFile.Edition.ToLowerInvariant());

            edition = Regex.Replace(edition, @"((?:\b|_)\d{1,3}(?:st|th|rd|nd|mm)(?:\b|_))", match => match.Groups[1].Value.ToLowerInvariant(), RegexOptions.IgnoreCase);
            edition = Regex.Replace(edition, @"((?:\b|_)(?:IMAX|3D|SDR|HDR|DV)(?:\b|_))", match => match.Groups[1].Value.ToUpperInvariant(), RegexOptions.IgnoreCase);

            return edition;
        }

        private string ReplaceTokens(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, NamingConfig namingConfig)
        {
            return TitleRegex.Replace(pattern, match => ReplaceToken(match, tokenHandlers, namingConfig));
        }

        private string ReplaceToken(Match match, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, NamingConfig namingConfig)
        {
            var tokenMatch = new TokenMatch
            {
                RegexMatch = match,
                Tag = match.Groups["tag"].Value,
                Prefix = match.Groups["prefix"].Value,
                Separator = match.Groups["separator"].Value,
                Suffix = match.Groups["suffix"].Value,
                Token = match.Groups["token"].Value,
                CustomFormat = match.Groups["customFormat"].Value
            };

            if (tokenMatch.CustomFormat.IsNullOrWhiteSpace())
            {
                tokenMatch.CustomFormat = null;
            }

            var tokenHandler = tokenHandlers.GetValueOrDefault(tokenMatch.Token, m => string.Empty);

            var replacementText = tokenHandler(tokenMatch).Trim();

            if (tokenMatch.Token.All(t => !char.IsLetter(t) || char.IsLower(t)))
            {
                replacementText = replacementText.ToLower();
            }
            else if (tokenMatch.Token.All(t => !char.IsLetter(t) || char.IsUpper(t)))
            {
                replacementText = replacementText.ToUpper();
            }

            if (!tokenMatch.Separator.IsNullOrWhiteSpace())
            {
                replacementText = replacementText.Replace(" ", tokenMatch.Separator);
            }

            replacementText = CleanFileName(replacementText, namingConfig);

            if (!replacementText.IsNullOrWhiteSpace())
            {
                replacementText = tokenMatch.Tag + tokenMatch.Prefix + replacementText + tokenMatch.Suffix;
            }

            return replacementText;
        }

        private string ReplaceNumberToken(string token, int value)
        {
            var split = token.Trim('{', '}').Split(':');
            if (split.Length == 1)
            {
                return value.ToString("0");
            }

            return value.ToString(split[1]);
        }

        private string GetQualityProper(Game game, QualityModel quality)
        {
            if (quality.Revision.Version > 1)
            {
                return "Proper";
            }

            return string.Empty;
        }

        private string GetQualityReal(Game game, QualityModel quality)
        {
            if (quality.Revision.Real > 0)
            {
                return "REAL";
            }

            return string.Empty;
        }

        private string GetOriginalTitle(GameFile gameFile, bool multipleTokens)
        {
            if (gameFile.SceneName.IsNullOrWhiteSpace())
            {
                return CleanFileName(GetOriginalFileName(gameFile, multipleTokens));
            }

            return CleanFileName(gameFile.SceneName);
        }

        private string GetOriginalFileName(GameFile gameFile, bool multipleTokens)
        {
            if (multipleTokens)
            {
                return string.Empty;
            }

            if (gameFile.RelativePath.IsNullOrWhiteSpace())
            {
                return Path.GetFileNameWithoutExtension(gameFile.Path);
            }

            return Path.GetFileNameWithoutExtension(gameFile.RelativePath);
        }

        private string ReplaceReservedDeviceNames(string input)
        {
            // Replace reserved windows device names with an alternative
            return ReservedDeviceNamesRegex.Replace(input, match => match.Value.Replace(".", "_"));
        }

        private static string CleanFileName(string name, NamingConfig namingConfig)
        {
            var result = name;

            if (namingConfig.ReplaceIllegalCharacters)
            {
                // Smart replaces a colon followed by a space with space dash space for a better appearance
                if (namingConfig.ColonReplacementFormat == ColonReplacementFormat.Smart)
                {
                    result = result.Replace(": ", " - ");
                    result = result.Replace(":", "-");
                }
                else
                {
                    var replacement = string.Empty;

                    switch (namingConfig.ColonReplacementFormat)
                    {
                        case ColonReplacementFormat.Dash:
                            replacement = "-";
                            break;
                        case ColonReplacementFormat.SpaceDash:
                            replacement = " -";
                            break;
                        case ColonReplacementFormat.SpaceDashSpace:
                            replacement = " - ";
                            break;
                    }

                    result = result.Replace(":", replacement);
                }
            }
            else
            {
                result = result.Replace(":", string.Empty);
            }

            for (var i = 0; i < BadCharacters.Length; i++)
            {
                result = result.Replace(BadCharacters[i], namingConfig.ReplaceIllegalCharacters ? GoodCharacters[i] : string.Empty);
            }

            return result.TrimStart(' ', '.').TrimEnd(' ');
        }

        private string Truncate(string input, string formatter)
        {
            if (input.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            var maxLength = GetMaxLengthFromFormatter(formatter);

            if (maxLength == 0 || input.Length <= Math.Abs(maxLength))
            {
                return input;
            }

            if (maxLength < 0)
            {
                return $"{{ellipsis}}{input.Reverse().Truncate(Math.Abs(maxLength) - 3).TrimEnd(' ', '.').Reverse()}";
            }

            return $"{input.Truncate(maxLength - 3).TrimEnd(' ', '.')}{{ellipsis}}";
        }

        private int GetMaxLengthFromFormatter(string formatter)
        {
            int.TryParse(formatter, out var maxCustomLength);

            return maxCustomLength;
        }
    }

    internal sealed class TokenMatch
    {
        public Match RegexMatch { get; set; }
        public string Tag { get; set; }
        public string Prefix { get; set; }
        public string Separator { get; set; }
        public string Suffix { get; set; }
        public string Token { get; set; }
        public string CustomFormat { get; set; }

        public string DefaultValue(string defaultValue)
        {
            if (string.IsNullOrEmpty(Prefix) && string.IsNullOrEmpty(Suffix))
            {
                return defaultValue;
            }
            else
            {
                return string.Empty;
            }
        }
    }

    public enum ColonReplacementFormat
    {
        Delete = 0,
        Dash = 1,
        SpaceDash = 2,
        SpaceDashSpace = 3,
        Smart = 4
    }
}
