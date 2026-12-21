using System.Linq;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.HealthCheck.Checks
{
    public class MountCheck : HealthCheckBase
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IGameService _gameService;

        public MountCheck(IDiskProvider diskProvider, IGameService gameService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _diskProvider = diskProvider;
            _gameService = gameService;
        }

        public override HealthCheck Check()
        {
            // Due to possible symlinks and junctions, we get mounts based on game path so internals can handle mount resolution.
            var mounts = _diskProvider.GetMountsForPaths(_gameService.AllGamePaths().Values.ToHashSet())
                .Where(m => m.Value is { MountOptions.IsReadOnly: true })
                .DistinctBy(m => m.Value.RootDirectory)
                .ToList();

            if (mounts.Any())
            {
                return new HealthCheck(GetType(),
                    HealthCheckResult.Error,
                    HealthCheckReason.MountGames,
                    $"{_localizationService.GetLocalizedString("MountGameHealthCheckMessage")}{string.Join(", ", mounts.Select(m => $"{m.Value.Name} ({m.Key})"))}",
                    "#game-mount-ro");
            }

            return new HealthCheck(GetType());
        }
    }
}
