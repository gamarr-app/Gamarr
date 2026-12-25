using System.Collections.Generic;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Notifications.RomM
{
    public class RomM : NotificationBase<RomMSettings>
    {
        private readonly IRomMProxy _proxy;
        private readonly MediaServerUpdateQueue<RomM, bool> _updateQueue;
        private readonly Logger _logger;

        public RomM(IRomMProxy proxy, ICacheManager cacheManager, Logger logger)
        {
            _proxy = proxy;
            _updateQueue = new MediaServerUpdateQueue<RomM, bool>(cacheManager);
            _logger = logger;
        }

        public override string Link => "https://romm.app/";
        public override string Name => "RomM";

        private string QueueKey => HttpRequestBuilder.BuildBaseUrl(Settings.UseSsl, Settings.Host, Settings.Port, Settings.UrlBase);

        public override void OnDownload(DownloadMessage message)
        {
            UpdateIfEnabled(message.Game);
        }

        public override void OnGameRename(Game game, List<RenamedGameFile> renamedFiles)
        {
            UpdateIfEnabled(game);
        }

        public override void OnGameDelete(GameDeleteMessage deleteMessage)
        {
            if (deleteMessage.DeletedFiles)
            {
                UpdateIfEnabled(deleteMessage.Game);
            }
        }

        public override void OnGameFileDelete(GameFileDeleteMessage deleteMessage)
        {
            UpdateIfEnabled(deleteMessage.Game);
        }

        public override void ProcessQueue()
        {
            var deferred = new List<UpdateQueueItem<bool>>();

            _updateQueue.ProcessQueue(QueueKey, items =>
            {
                if (!Settings.UpdateLibrary)
                {
                    return;
                }

                _logger.Debug("Requesting a RomM library scan for {0} games", items.Count);

                // One quick scan covers the whole library, including anything refused earlier
                if (_proxy.StartQuickScan(Settings))
                {
                    deferred.Clear();
                }
                else
                {
                    _logger.Debug("RomM is already scanning, will ask again later");
                    deferred.AddRange(items);
                }
            });

            // The running scan may already be past these changes. Queued again only now, as
            // adding from inside the callback would keep the queue spinning until RomM is free.
            deferred.ForEach(item => _updateQueue.Add(QueueKey, item.Game, true));
        }

        public override ValidationResult Test()
        {
            var failures = new List<ValidationFailure>();

            failures.AddIfNotNull(_proxy.Test(Settings));

            return new ValidationResult(failures);
        }

        private void UpdateIfEnabled(Game game)
        {
            if (Settings.UpdateLibrary)
            {
                _updateQueue.Add(QueueKey, game, true);
            }
        }
    }
}
