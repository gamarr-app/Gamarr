using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.CustomFormats.Events;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Profiles.Qualities
{
    public interface IQualityProfileService
    {
        QualityProfile Add(QualityProfile profile);
        void Update(QualityProfile profile);
        void Delete(int id);
        List<QualityProfile> All();
        QualityProfile Get(int id);
        bool Exists(int id);
        QualityProfile GetDefaultProfile(string name, Quality cutoff = null, params Quality[] allowed);
        List<Language> GetAcceptableLanguages(int profileId);
    }

    public class QualityProfileService : IQualityProfileService,
        IHandle<ApplicationStartedEvent>,
        IHandle<CustomFormatAddedEvent>,
        IHandle<CustomFormatDeletedEvent>
    {
        private readonly IQualityProfileRepository _profileRepository;
        private readonly ICustomFormatService _formatService;
        private readonly IGameService _gameService;
        private readonly IImportListFactory _importListFactory;
        private readonly IGameCollectionService _collectionService;
        private readonly IGameComponentService _componentService;
        private readonly Logger _logger;

        public QualityProfileService(IQualityProfileRepository profileRepository,
                              ICustomFormatService formatService,
                              IGameService gameService,
                              IImportListFactory importListFactory,
                              IGameCollectionService collectionService,
                              IGameComponentService componentService,
                              Logger logger)
        {
            _profileRepository = profileRepository;
            _formatService = formatService;
            _gameService = gameService;
            _importListFactory = importListFactory;
            _collectionService = collectionService;
            _componentService = componentService;
            _logger = logger;
        }

        public QualityProfile Add(QualityProfile profile)
        {
            return _profileRepository.Insert(profile);
        }

        public void Update(QualityProfile profile)
        {
            _profileRepository.Update(profile);
        }

        public void Delete(int id)
        {
            if (_gameService.GetAllGames().Any(c => c.QualityProfileId == id))
            {
                throw new QualityProfileInUseException(id, "games");
            }

            if (_importListFactory.All().Any(c => c.QualityProfileId == id))
            {
                throw new QualityProfileInUseException(id, "import lists");
            }

            if (_collectionService.GetAllCollections().Any(c => c.QualityProfileId == id))
            {
                throw new QualityProfileInUseException(id, "collections");
            }

            // A DLC/update slot can carry its own profile; deleting it would
            // leave a dangling id on the component.
            if (_componentService.IsQualityProfileInUse(id))
            {
                throw new QualityProfileInUseException(id, "game components (DLC or updates)");
            }

            _profileRepository.Delete(id);
        }

        public List<QualityProfile> All()
        {
            return _profileRepository.All().ToList();
        }

        public QualityProfile Get(int id)
        {
            return _profileRepository.Get(id);
        }

        public bool Exists(int id)
        {
            return _profileRepository.Exists(id);
        }

        public void Handle(CustomFormatAddedEvent message)
        {
            var all = All();
            foreach (var profile in all)
            {
                profile.FormatItems.Insert(0, new ProfileFormatItem
                {
                    Score = 0,
                    Format = message.CustomFormat
                });

                Update(profile);
            }
        }

        public void Handle(CustomFormatDeletedEvent message)
        {
            var all = All();
            foreach (var profile in all)
            {
                profile.FormatItems = profile.FormatItems.Where(c => c.Format.Id != message.CustomFormat.Id).ToList();
                if (!profile.FormatItems.Any())
                {
                    profile.MinFormatScore = 0;
                    profile.CutoffFormatScore = 0;
                    profile.MinUpgradeFormatScore = 1;
                }

                Update(profile);
            }
        }

        public void Handle(ApplicationStartedEvent message)
        {
            if (All().Any())
            {
                return;
            }

            _logger.Info("Setting up default quality profiles");

            // Any - accepts all game quality types, including Unknown so that
            // popular bare-title releases (no quality tag in the name) can
            // compete. The comparator's seeder-first ordering means those
            // releases only win when they have a clear seeder advantage.
            AddDefaultProfile("Any",
                Quality.GOG,
                Quality.Scene,
                Quality.SceneCracked,
                Quality.GOG,
                Quality.Steam,
                Quality.Epic,
                Quality.Origin,
                Quality.Uplay,
                Quality.Repack,
                Quality.RepackAllDLC,
                Quality.ISO,
                Quality.Retail,
                Quality.Portable,
                Quality.MultiLang,
                Quality.Unknown);

            // DRM-Free - prefers GOG and DRM-free releases
            AddDefaultProfile("DRM-Free",
                Quality.GOG,
                Quality.GOG,
                Quality.Portable);

            // Repack - prefers compressed repacks (smaller download size)
            AddDefaultProfile("Repack",
                Quality.RepackAllDLC,
                Quality.Repack,
                Quality.RepackAllDLC);

            // Scene - prefers scene releases
            AddDefaultProfile("Scene",
                Quality.Scene,
                Quality.Scene,
                Quality.SceneCracked);

            // Store Rips - prefers store rips
            AddDefaultProfile("Store Rips",
                Quality.Steam,
                Quality.Steam,
                Quality.Epic,
                Quality.Origin,
                Quality.Uplay,
                Quality.GOG);

            // Complete Edition - prefers releases with all DLC
            AddDefaultProfile("Complete Edition",
                Quality.RepackAllDLC,
                Quality.RepackAllDLC,
                Quality.GOG,
                Quality.Repack,
                Quality.Scene);
        }

        public QualityProfile GetDefaultProfile(string name, Quality cutoff = null, params Quality[] allowed)
        {
            var groupedQualites = Quality.DefaultQualityDefinitions.GroupBy(q => q.Weight);
            var items = new List<QualityProfileQualityItem>();
            var groupId = 1000;
            var profileCutoff = cutoff == null ? Quality.Unknown.Id : cutoff.Id;

            foreach (var group in groupedQualites)
            {
                if (group.Count() == 1)
                {
                    var quality = group.First().Quality;

                    items.Add(new QualityProfileQualityItem { Quality = group.First().Quality, Allowed = allowed.Contains(quality) });
                    continue;
                }

                var groupAllowed = group.Any(g => allowed.Contains(g.Quality));

                items.Add(new QualityProfileQualityItem
                {
                    Id = groupId,
                    Name = group.First().GroupName,
                    Items = group.Select(g => new QualityProfileQualityItem
                    {
                        Quality = g.Quality,
                        Allowed = groupAllowed
                    }).ToList(),
                    Allowed = groupAllowed
                });

                if (group.Any(g => g.Quality.Id == profileCutoff))
                {
                    profileCutoff = groupId;
                }

                groupId++;
            }

            var formatItems = _formatService.All().Select(format => new ProfileFormatItem
            {
                Score = 0,
                Format = format
            }).ToList();

            var qualityProfile = new QualityProfile
            {
                Name = name,
                Cutoff = profileCutoff,
                Items = items,
                Language = Language.Original,
                MinFormatScore = 0,
                CutoffFormatScore = 0,
                MinUpgradeFormatScore = 1,
                FormatItems = formatItems
            };

            return qualityProfile;
        }

        public List<Language> GetAcceptableLanguages(int profileId)
        {
            var profile = Get(profileId);

            var wantedTitleLanguages = profile.FormatItems.Where(i => i.Score > 0).Select(item => item.Format)
                .SelectMany(format => format.Specifications)
                .Where(specification => specification is LanguageSpecification && !specification.Negate)
                .Cast<LanguageSpecification>()
                .Where(specification => specification.Value > 0)
                .Select(specification => (Language)specification.Value)
                .Distinct()
                .ToList();

            wantedTitleLanguages.Add(profile.Language);

            return wantedTitleLanguages;
        }

        private QualityProfile AddDefaultProfile(string name, Quality cutoff, params Quality[] allowed)
        {
            var profile = GetDefaultProfile(name, cutoff, allowed);

            return Add(profile);
        }
    }
}
