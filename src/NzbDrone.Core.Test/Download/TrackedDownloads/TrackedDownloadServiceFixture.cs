using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.History;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.History;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.TorrentRss;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Download.TrackedDownloads
{
    [TestFixture]
    public class TrackedDownloadServiceFixture : CoreTest<TrackedDownloadService>
    {
        [SetUp]
        public void Setup()
        {
        }

        private void GivenDownloadHistory()
        {
            Mocker.GetMock<IHistoryService>()
                .Setup(s => s.FindByDownloadId(It.Is<string>(sr => sr == "35238")))
                .Returns(new List<GameHistory>()
                {
                    new GameHistory()
                    {
                        DownloadId = "35238",
                        SourceTitle = "TV Series S01",
                        GameId = 3,
                    }
                });
        }

        private void GivenTrackedDownload(int downloadClientId, string downloadId)
        {
            var client = new DownloadClientDefinition
            {
                Id = downloadClientId,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem
            {
                Title = "Unparsable",
                DownloadId = downloadId,
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id
                }
            };

            Subject.TrackDownload(client, item);
        }

        [Test]
        public void should_track_downloads_using_the_source_title_if_it_cannot_be_found_using_the_download_title()
        {
            GivenDownloadHistory();

            var remoteGame = new RemoteGame
            {
                Game = new Game() { Id = 3 },

                ParsedGameInfo = new ParsedGameInfo()
                {
                    GameTitles = new List<string> { "A Game" },
                    Year = 1998
                }
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.Is<ParsedGameInfo>(i => i.PrimaryGameTitle == "A Game"), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(remoteGame);

            var client = new DownloadClientDefinition()
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem()
            {
                Title = "A Game 1998",
                DownloadId = "35238",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id,
                    Name = client.Name
                }
            };

            var trackedDownload = Subject.TrackDownload(client, item);

            trackedDownload.Should().NotBeNull();
            trackedDownload.RemoteGame.Should().NotBeNull();
            trackedDownload.RemoteGame.Game.Should().NotBeNull();
            trackedDownload.RemoteGame.Game.Id.Should().Be(3);
        }

        [Test]
        public void should_set_indexer()
        {
            var episodeHistory = new GameHistory()
            {
                DownloadId = "35238",
                SourceTitle = "TV Series S01",
                GameId = 3,
                EventType = GameHistoryEventType.Grabbed,
            };
            episodeHistory.Data.Add("indexer", "MyIndexer (Prowlarr)");
            Mocker.GetMock<IHistoryService>()
                .Setup(s => s.FindByDownloadId(It.Is<string>(sr => sr == "35238")))
                .Returns(new List<GameHistory>()
                {
                    episodeHistory
                });

            var indexerDefinition = new IndexerDefinition
            {
                Id = 1,
                Name = "MyIndexer (Prowlarr)",
                Settings = new TorrentRssIndexerSettings { MultiLanguages = new List<int> { Language.Original.Id, Language.French.Id } }
            };
            Mocker.GetMock<IIndexerFactory>()
                .Setup(v => v.Get(indexerDefinition.Id))
                .Returns(indexerDefinition);
            Mocker.GetMock<IIndexerFactory>()
                .Setup(v => v.All())
                .Returns(new List<IndexerDefinition>() { indexerDefinition });

            var remoteEpisode = new RemoteGame
            {
                Game = new Game() { Id = 3 },
                ParsedGameInfo = new ParsedGameInfo()
                {
                    GameTitles = new List<string> { "A Game" },
                    Year = 1998
                }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                .Returns(remoteEpisode);

            var client = new DownloadClientDefinition()
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem()
            {
                Title = "A Game 1998",
                DownloadId = "35238",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id,
                    Name = client.Name
                }
            };

            var trackedDownload = Subject.TrackDownload(client, item);

            trackedDownload.Should().NotBeNull();
            trackedDownload.RemoteGame.Should().NotBeNull();
            trackedDownload.RemoteGame.Release.Should().NotBeNull();
            trackedDownload.RemoteGame.Release.Indexer.Should().Be("MyIndexer (Prowlarr)");
        }

        [Test]
        public void should_unmap_tracked_download_if_game_deleted()
        {
            GivenDownloadHistory();

            var remoteGame = new RemoteGame
            {
                Game = new Game() { Id = 3 },

                ParsedGameInfo = new ParsedGameInfo()
                {
                    GameTitles = { "A Game" },
                    Year = 1998
                }
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(remoteGame);

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<GameHistory>());

            var client = new DownloadClientDefinition()
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem()
            {
                Title = "A Game 1998",
                DownloadId = "12345",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Id = 1,
                    Type = "Blackhole",
                    Name = "Blackhole Client",
                    Protocol = DownloadProtocol.Torrent
                }
            };

            Subject.TrackDownload(client, item);
            Subject.GetTrackedDownloads().Should().HaveCount(1);

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(default(RemoteGame));

            Subject.Handle(new GamesDeletedEvent(new List<Game> { remoteGame.Game }, false, false));

            var trackedDownloads = Subject.GetTrackedDownloads();
            trackedDownloads.Should().HaveCount(1);
            trackedDownloads.First().RemoteGame.Should().BeNull();
        }

        [Test]
        public void should_not_throw_when_processing_deleted_game()
        {
            GivenDownloadHistory();

            var remoteGame = new RemoteGame
            {
                Game = new Game() { Id = 3 },

                ParsedGameInfo = new ParsedGameInfo()
                {
                    GameTitles = { "A Game" },
                    Year = 1998
                }
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(default(RemoteGame));

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<GameHistory>());

            var client = new DownloadClientDefinition()
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem()
            {
                Title = "A Game 1998",
                DownloadId = "12345",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Id = 1,
                    Type = "Blackhole",
                    Name = "Blackhole Client",
                    Protocol = DownloadProtocol.Torrent
                }
            };

            Subject.TrackDownload(client, item);
            Subject.GetTrackedDownloads().Should().HaveCount(1);

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(default(RemoteGame));

            Subject.Handle(new GamesDeletedEvent(new List<Game> { remoteGame.Game }, false, false));

            var trackedDownloads = Subject.GetTrackedDownloads();
            trackedDownloads.Should().HaveCount(1);
            trackedDownloads.First().RemoteGame.Should().BeNull();
        }

        [Test]
        public void should_re_resolve_a_download_when_the_same_rawg_only_game_is_added()
        {
            var tracked = new Game { Id = 3, RawgId = 7 };
            var added = new Game { Id = 4, RawgId = 7 };

            var parsedGameInfo = new ParsedGameInfo
            {
                GameTitles = { "A Game" },
                Year = 1998
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(new RemoteGame { Game = tracked, ParsedGameInfo = parsedGameInfo });

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<GameHistory>());

            var client = new DownloadClientDefinition
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem
            {
                Title = "A Game 1998",
                DownloadId = "12345",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Id = 1,
                    Type = "Blackhole",
                    Name = "Blackhole Client",
                    Protocol = DownloadProtocol.Torrent
                }
            };

            Subject.TrackDownload(client, item);

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(new RemoteGame { Game = added, ParsedGameInfo = parsedGameInfo });

            Subject.Handle(new GameAddedEvent(added));

            Subject.GetTrackedDownloads().Single().RemoteGame.Game.Id.Should().Be(4);
        }

        [Test]
        public void should_retrack_as_downloading_when_grabbed_again_after_being_imported()
        {
            Mocker.GetMock<IHistoryService>()
                .Setup(s => s.FindByDownloadId(It.Is<string>(sr => sr == "35238")))
                .Returns(new List<GameHistory>());

            Mocker.GetMock<IDownloadHistoryService>()
                .Setup(s => s.GetLatestDownloadHistoryItem(It.Is<string>(sr => sr == "35238")))
                .Returns(new DownloadHistory
                {
                    GameId = 5,
                    EventType = DownloadHistoryEventType.DownloadImported,
                });

            var remoteGame = new RemoteGame
            {
                Game = new Game { Id = 5 },
                ParsedGameInfo = new ParsedGameInfo
                {
                    GameTitles = { "A Game" },
                    Year = 1998
                },
            };

            Mocker.GetMock<IParsingService>()
                .Setup(s => s.Map(It.Is<ParsedGameInfo>(i => i.Year == 1998 && i.PrimaryGameTitle == "A Game"), It.IsAny<int>()))
                .Returns(remoteGame);

            var client = new DownloadClientDefinition
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem
            {
                Title = "A Game 1998",
                DownloadId = "35238",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id,
                    Name = client.Name
                }
            };

            var imported = Subject.TrackDownload(client, item);
            imported.State.Should().Be(TrackedDownloadState.Imported);

            Subject.Handle(new GameGrabbedEvent(remoteGame) { DownloadId = "35238" });

            Mocker.GetMock<IDownloadHistoryService>()
                .Setup(s => s.GetLatestDownloadHistoryItem(It.Is<string>(sr => sr == "35238")))
                .Returns(new DownloadHistory
                {
                    GameId = 5,
                    EventType = DownloadHistoryEventType.DownloadGrabbed,
                });

            var regrabbed = Subject.TrackDownload(client, item);
            regrabbed.State.Should().Be(TrackedDownloadState.Downloading);
        }

        [Test]
        public void should_track_downloads_using_the_game_id_for_already_imported_downloads()
        {
            Mocker.GetMock<IHistoryService>()
                .Setup(s => s.FindByDownloadId(It.Is<string>(sr => sr == "35238")))
                .Returns(new List<GameHistory>());

            Mocker.GetMock<IDownloadHistoryService>()
                .Setup(s => s.GetLatestDownloadHistoryItem(It.Is<string>(sr => sr == "35238")))
                .Returns(new DownloadHistory
                {
                    GameId = 5,
                    EventType = DownloadHistoryEventType.DownloadImported,
                });

            var remoteGame = new RemoteGame
            {
                Game = new Game { Id = 5 },
                ParsedGameInfo = new ParsedGameInfo
                {
                    GameTitles = { "A Game" },
                    Year = 1998
                },
            };

            Mocker.GetMock<IParsingService>()
                .Setup(s => s.Map(It.Is<ParsedGameInfo>(i => i.Year == 1998 && i.PrimaryGameTitle == "A Game"), It.IsAny<int>()))
                .Returns(remoteGame);

            var client = new DownloadClientDefinition
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem
            {
                Title = "A Game 1998",
                DownloadId = "35238",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id,
                    Name = client.Name
                }
            };

            var trackedDownload = Subject.TrackDownload(client, item);

            trackedDownload.Should().NotBeNull();
            trackedDownload.RemoteGame.Should().NotBeNull();
            trackedDownload.RemoteGame.Game.Should().NotBeNull();
            trackedDownload.RemoteGame.Game.Id.Should().Be(5);
            trackedDownload.RemoteGame.ParsedGameInfo.Year.Should().Be(1998);
        }

        [Test]
        public void should_keep_a_history_only_resolution_when_a_game_is_edited()
        {
            // The download client reports the URL-encoded name; the grab history stores the
            // decoded one. Only the history title resolves, so the edit path must consult it.
            // It used to re-parse title-only and null the game out until the next refresh.
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.Is<string>(sr => sr == "35238")))
                  .Returns(new List<GameHistory>
                  {
                      new GameHistory
                      {
                          DownloadId = "35238",
                          SourceTitle = "Lords of Thunder (E)[SEGA CD]",
                          GameId = 3,
                      }
                  });

            var remoteGame = new RemoteGame
            {
                Game = new Game { Id = 3 },
                ParsedGameInfo = new ParsedGameInfo
                {
                    GameTitles = new List<string> { "Lords of Thunder" }
                }
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), null))
                  .Returns(default(RemoteGame));

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.Is<int>(i => i == 3)))
                  .Returns(remoteGame);

            var client = new DownloadClientDefinition
            {
                Id = 1,
                Protocol = DownloadProtocol.Torrent
            };

            var item = new DownloadClientItem
            {
                Title = "Lords+of+Thunder+(E)[SEGA+CD]",
                DownloadId = "35238",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id,
                    Name = client.Name
                }
            };

            Subject.TrackDownload(client, item);
            Subject.GetTrackedDownloads().First().RemoteGame.Game.Id.Should().Be(3);

            Subject.Handle(new GameEditedEvent(remoteGame.Game, remoteGame.Game));

            var trackedDownload = Subject.GetTrackedDownloads().First();

            trackedDownload.RemoteGame.Should().NotBeNull();
            trackedDownload.RemoteGame.Game.Should().NotBeNull();
            trackedDownload.RemoteGame.Game.Id.Should().Be(3);
        }

        [Test]
        public void should_not_rewind_download_state_when_a_game_is_edited()
        {
            GivenDownloadHistory();

            Mocker.GetMock<IDownloadHistoryService>()
                  .Setup(s => s.GetLatestDownloadHistoryItem(It.IsAny<string>()))
                  .Returns(new DownloadHistory { EventType = DownloadHistoryEventType.DownloadImported, GameId = 3 });

            var remoteGame = new RemoteGame
            {
                Game = new Game { Id = 3 },
                ParsedGameInfo = new ParsedGameInfo { GameTitles = new List<string> { "A Game" } }
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>()))
                  .Returns(remoteGame);

            var client = new DownloadClientDefinition { Id = 1, Protocol = DownloadProtocol.Torrent };

            var item = new DownloadClientItem
            {
                Title = "A Game 1998",
                DownloadId = "35238",
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = client.Protocol,
                    Id = client.Id,
                    Name = client.Name
                }
            };

            var tracked = Subject.TrackDownload(client, item);
            tracked.State.Should().Be(TrackedDownloadState.Imported);

            Subject.Handle(new GameEditedEvent(remoteGame.Game, remoteGame.Game));

            Subject.GetTrackedDownloads().First().State.Should().Be(TrackedDownloadState.Imported);
        }

        [Test]
        public void should_stop_tracking_downloads_missing_from_their_download_client()
        {
            GivenTrackedDownload(1, "present");
            GivenTrackedDownload(1, "missing");
            GivenTrackedDownload(2, "other");

            Subject.StopTrackingMissing(1, new List<string> { "present" });

            Subject.Find("present").Should().NotBeNull();
            Subject.Find("missing").Should().BeNull();
            Subject.Find("other").Should().NotBeNull();
        }
    }
}
