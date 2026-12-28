using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;

namespace NzbDrone.Core.DecisionEngine
{
    public interface IDlcSlotProfileService
    {
        // The cache holds each game's slots for one run over a set of releases.
        void Apply(RemoteGame remoteGame, Dictionary<int, List<GameComponent>> cache);
    }

    public class DlcSlotProfileService : IDlcSlotProfileService
    {
        private readonly IGameComponentService _componentService;
        private readonly IQualityProfileService _qualityProfileService;
        private readonly Logger _logger;

        public DlcSlotProfileService(IGameComponentService componentService,
                                     IQualityProfileService qualityProfileService,
                                     Logger logger)
        {
            _componentService = componentService;
            _qualityProfileService = qualityProfileService;
            _logger = logger;
        }

        // A DLC release matched to a slot with its own quality profile is
        // judged against that profile instead of the game's (#149). Updates
        // aren't slot-stable (a new version has no existing slot), so they
        // keep the game profile.
        public void Apply(RemoteGame remoteGame, Dictionary<int, List<GameComponent>> cache)
        {
            var contentType = remoteGame.ParsedGameInfo?.ContentType ?? ReleaseContentType.Unknown;

            if (!contentType.OccupiesDlcSlot())
            {
                return;
            }

            if (!cache.TryGetValue(remoteGame.Game.Id, out var slots))
            {
                slots = _componentService.GetByGame(remoteGame.Game.Id);
                cache[remoteGame.Game.Id] = slots;
            }

            var slot = slots.FirstOrDefault(c => c.ComponentType == GameComponentType.Dlc &&
                                                 c.QualityProfileId > 0 &&
                                                 GameComponentMatcher.RemoteGameMatchesDlcSlot(remoteGame, c));

            if (slot == null)
            {
                return;
            }

            var profile = _qualityProfileService.Get(slot.QualityProfileId);

            if (profile != null)
            {
                _logger.Debug("Using quality profile '{0}' from DLC slot '{1}' for {2}", profile.Name, slot.Title, CleanseLogMessage.SanitizeLogParam(remoteGame.Release.Title));
                remoteGame.ComponentQualityProfile = profile;
            }
        }
    }
}
