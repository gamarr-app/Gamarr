using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.Pending;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Games;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Download.DownloadApprovedReportsTests
{
    [TestFixture]
    public class DownloadApprovedFixture : CoreTest<ProcessDownloadDecisions>
    {
        [SetUp]
        public void SetUp()
        {
            Mocker.GetMock<IPrioritizeDownloadDecision>()
                .Setup(v => v.PrioritizeDecisionsForGames(It.IsAny<List<DownloadDecision>>()))
                .Returns<List<DownloadDecision>>(v => v);
        }

        private Game GetGame(int id)
        {
            return Builder<Game>.CreateNew()
                            .With(e => e.Id = id)
                                 .With(m => m.Tags = new HashSet<int>())

                            .Build();
        }

        private RemoteGame GetRemoteGame(QualityModel quality, Game game = null, DownloadProtocol downloadProtocol = DownloadProtocol.Usenet)
        {
            if (game == null)
            {
                game = GetGame(1);
            }

            game.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() };

            var remoteGame = new RemoteGame()
            {
                ParsedGameInfo = new ParsedGameInfo()
                {
                    Quality = quality,
                    Year = 1998,
                    GameTitles = new List<string> { "A Game" },
                },
                Game = game,

                Release = new ReleaseInfo()
                {
                    PublishDate = DateTime.UtcNow,
                    Title = "A.Game.1998",
                    Size = 200,
                    DownloadProtocol = downloadProtocol
                }
            };

            return remoteGame;
        }

        [Test]
        public async Task should_download_report_if_game_was_not_already_downloaded()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.IsAny<RemoteGame>(), null), Times.Once());
        }

        [Test]
        public async Task should_only_download_game_once()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));
            decisions.Add(new DownloadDecision(remoteGame));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.IsAny<RemoteGame>(), null), Times.Once());
        }

        [Test]
        public async Task should_not_download_if_any_game_was_already_downloaded()
        {
            var remoteGame1 = GetRemoteGame(
                                                    new QualityModel(Quality.Uplay));

            var remoteGame2 = GetRemoteGame(
                                                    new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame1));
            decisions.Add(new DownloadDecision(remoteGame2));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.IsAny<RemoteGame>(), null), Times.Once());
        }

        [Test]
        public async Task should_return_downloaded_reports()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            var result = await Subject.ProcessDecisions(decisions);

            result.Grabbed.Should().HaveCount(1);
        }

        [Test]
        public async Task should_return_all_downloaded_reports()
        {
            var remoteGame1 = GetRemoteGame(new QualityModel(Quality.Uplay), GetGame(1));

            var remoteGame2 = GetRemoteGame(new QualityModel(Quality.Uplay), GetGame(2));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame1));
            decisions.Add(new DownloadDecision(remoteGame2));

            var result = await Subject.ProcessDecisions(decisions);

            result.Grabbed.Should().HaveCount(2);
        }

        [Test]
        public async Task should_only_return_downloaded_reports()
        {
            var remoteGame1 = GetRemoteGame(
                                                    new QualityModel(Quality.Uplay),
                                                    GetGame(1));

            var remoteGame2 = GetRemoteGame(
                                                    new QualityModel(Quality.Uplay),
                                                    GetGame(2));

            var remoteGame3 = GetRemoteGame(
                                                    new QualityModel(Quality.Uplay),
                                                    GetGame(2));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame1));
            decisions.Add(new DownloadDecision(remoteGame2));
            decisions.Add(new DownloadDecision(remoteGame3));

            var result = await Subject.ProcessDecisions(decisions);

            result.Grabbed.Should().HaveCount(2);
        }

        [Test]
        public async Task should_not_add_to_downloaded_list_when_download_fails()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            Mocker.GetMock<IDownloadService>().Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null)).Throws(new Exception());

            var result = await Subject.ProcessDecisions(decisions);

            result.Grabbed.Should().BeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_return_an_empty_list_when_none_are_appproved()
        {
            var decisions = new List<DownloadDecision>();
            RemoteGame remoteGame = null;
            decisions.Add(new DownloadDecision(remoteGame, new DownloadRejection(DownloadRejectionReason.Unknown, "Failure!")));
            decisions.Add(new DownloadDecision(remoteGame, new DownloadRejection(DownloadRejectionReason.Unknown, "Failure!")));

            Subject.GetQualifiedReports(decisions).Should().BeEmpty();
        }

        [Test]
        public async Task should_not_grab_if_pending()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame, new DownloadRejection(DownloadRejectionReason.Unknown, "Failure!", RejectionType.Temporary)));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.IsAny<RemoteGame>(), null), Times.Never());
        }

        [Test]
        public async Task should_not_add_to_pending_if_game_was_grabbed()
        {
            var removeGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(removeGame));
            decisions.Add(new DownloadDecision(removeGame, new DownloadRejection(DownloadRejectionReason.Unknown, "Failure!", RejectionType.Temporary)));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IPendingReleaseService>().Verify(v => v.AddMany(It.IsAny<List<Tuple<DownloadDecision, PendingReleaseReason>>>()), Times.Never());
        }

        [Test]
        public async Task should_add_to_pending_even_if_already_added_to_pending()
        {
            var remoteEpisode = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteEpisode, new DownloadRejection(DownloadRejectionReason.Unknown, "Failure!", RejectionType.Temporary)));
            decisions.Add(new DownloadDecision(remoteEpisode, new DownloadRejection(DownloadRejectionReason.Unknown, "Failure!", RejectionType.Temporary)));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IPendingReleaseService>().Verify(v => v.AddMany(It.IsAny<List<Tuple<DownloadDecision, PendingReleaseReason>>>()), Times.Once());
        }

        [Test]
        public async Task should_add_to_failed_if_already_failed_for_that_protocol()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));
            decisions.Add(new DownloadDecision(remoteGame));

            Mocker.GetMock<IDownloadService>().Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new DownloadClientUnavailableException("Download client failed"));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.IsAny<RemoteGame>(), null), Times.Once());
        }

        [Test]
        public async Task should_not_add_to_failed_if_failed_for_a_different_protocol()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay), null, DownloadProtocol.Usenet);
            var remoteGame2 = GetRemoteGame(new QualityModel(Quality.Uplay), null, DownloadProtocol.Torrent);

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));
            decisions.Add(new DownloadDecision(remoteGame2));

            Mocker.GetMock<IDownloadService>().Setup(s => s.DownloadReport(It.Is<RemoteGame>(r => r.Release.DownloadProtocol == DownloadProtocol.Usenet), null))
                  .Throws(new DownloadClientUnavailableException("Download client failed"));

            await Subject.ProcessDecisions(decisions);
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.Is<RemoteGame>(r => r.Release.DownloadProtocol == DownloadProtocol.Usenet), null), Times.Once());
            Mocker.GetMock<IDownloadService>().Verify(v => v.DownloadReport(It.Is<RemoteGame>(r => r.Release.DownloadProtocol == DownloadProtocol.Torrent), null), Times.Once());
        }

        [Test]
        public async Task should_add_to_rejected_if_release_unavailable_on_indexer()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new ReleaseUnavailableException(remoteGame.Release, "That 404 Error is not just a Quirk"));

            var result = await Subject.ProcessDecisions(decisions);

            result.Grabbed.Should().BeEmpty();
            result.Rejected.Should().NotBeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_publish_grab_failed_event_when_download_throws()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new Exception("Boom, indexer said no"));

            await Subject.ProcessDecisions(decisions);

            // The push endpoint's grab-outcome response and the history "grab failed" row both
            // hang off this event, so it has to carry the actual failure reason, not just fire.
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<GameGrabFailedEvent>(e => e.Reason == "Boom, indexer said no")), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_treat_a_release_the_client_refused_as_a_failed_grab_and_leave_the_existing_download_alone()
        {
            // #298: the release that was already imported was offered again and the
            // client refused it as a duplicate. That is a failed grab of this
            // release, nothing more: no download is marked failed (so nothing is
            // blocklisted or removed from the client, and no re-search is queued
            // from it), and the next release for the game is still tried.
            var game = GetGame(1);
            var refused = GetRemoteGame(new QualityModel(Quality.Uplay), game, DownloadProtocol.Torrent);
            refused.Release.Title = "Metaphor.ReFantazio-voices38 (2024) [Windows / Multi-Language / P2P Release]";

            var next = GetRemoteGame(new QualityModel(Quality.Uplay), game, DownloadProtocol.Torrent);
            next.Release.Title = "Metaphor: ReFantazio (2024) [Windows / Multi-Language / Home Rip]";

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(refused, null))
                  .Throws(new DownloadClientRejectedReleaseException(refused.Release, "qBittorrent refused the release. It is likely already in the client."));

            var result = await Subject.ProcessDecisions(new List<DownloadDecision>
            {
                new DownloadDecision(refused),
                new DownloadDecision(next)
            });

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<GameGrabFailedEvent>(e => e.Game == refused)), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadFailedEvent>()), Times.Never());

            result.Grabbed.Should().ContainSingle();
            result.Grabbed[0].RemoteGame.Should().BeSameAs(next);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_not_publish_grab_failed_event_when_the_indexer_is_blocked()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new IndexerBlockedException(remoteGame.Release, "Indexer is blocked till later"));

            await Subject.ProcessDecisions(decisions);

            // Nothing was sent. A history row per release per cycle while an indexer is down is
            // the noise this whole change exists to remove, and it would also count towards the
            // repeated-failure cap, blocklisting releases for their indexer's outage.
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameGrabFailedEvent>()), Times.Never());
        }

        [Test]
        public async Task should_not_publish_grab_failed_event_when_download_client_unavailable()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            var decisions = new List<DownloadDecision>();
            decisions.Add(new DownloadDecision(remoteGame));

            Mocker.GetMock<IDownloadService>().Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new DownloadClientUnavailableException("Download client failed"));

            await Subject.ProcessDecisions(decisions);

            // Deliberate pin: this failure is stashed as pending and retried later, so a history
            // row saying the grab failed would be wrong as often as it would be right.
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameGrabFailedEvent>()), Times.Never());
        }

        // ProcessDecision is what the push endpoint grabs through. Its caller answers a request
        // with the outcome, so the reason a grab did not happen has to come back with the verdict.
        [Test]
        public async Task should_report_a_single_grabbed_decision_without_a_message()
        {
            var decision = new DownloadDecision(GetRemoteGame(new QualityModel(Quality.Uplay)));

            var outcome = await Subject.ProcessDecision(decision, null);

            outcome.Result.Should().Be(ProcessedDecisionResult.Grabbed);
            outcome.Message.Should().BeNull();
        }

        [Test]
        public async Task should_report_why_a_single_decision_failed_to_grab()
        {
            var decision = new DownloadDecision(GetRemoteGame(new QualityModel(Quality.Uplay)));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new Exception("Boom, indexer said no"));

            var outcome = await Subject.ProcessDecision(decision, null);

            outcome.Result.Should().Be(ProcessedDecisionResult.Skipped);
            outcome.Message.Should().Be("Boom, indexer said no");

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_report_why_a_single_release_was_unavailable()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new ReleaseUnavailableException(remoteGame.Release, "Downloading torrent failed"));

            var outcome = await Subject.ProcessDecision(new DownloadDecision(remoteGame), null);

            outcome.Result.Should().Be(ProcessedDecisionResult.Rejected);
            outcome.Message.Should().Be("Downloading torrent failed");

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_report_why_a_single_decision_was_skipped_for_a_blocked_indexer()
        {
            var remoteGame = GetRemoteGame(new QualityModel(Quality.Uplay));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new IndexerBlockedException(remoteGame.Release, "Indexer is blocked till later"));

            var outcome = await Subject.ProcessDecision(new DownloadDecision(remoteGame), null);

            outcome.Result.Should().Be(ProcessedDecisionResult.Skipped);
            outcome.Message.Should().Be("Indexer is blocked till later");
        }

        [Test]
        public async Task should_report_why_a_single_decision_was_stored_when_the_download_client_is_unavailable()
        {
            var decision = new DownloadDecision(GetRemoteGame(new QualityModel(Quality.Uplay)));

            Mocker.GetMock<IDownloadService>()
                  .Setup(s => s.DownloadReport(It.IsAny<RemoteGame>(), null))
                  .Throws(new DownloadClientUnavailableException("Download client failed"));

            var outcome = await Subject.ProcessDecision(decision, null);

            outcome.Result.Should().Be(ProcessedDecisionResult.Failed);
            outcome.Message.Should().Be("Download client failed");

            Mocker.GetMock<IPendingReleaseService>()
                  .Verify(v => v.Add(decision, PendingReleaseReason.DownloadClientUnavailable), Times.Once());
        }
    }
}
