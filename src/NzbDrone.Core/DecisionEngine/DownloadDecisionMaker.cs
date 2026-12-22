using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Download.Aggregation;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine
{
    public interface IMakeDownloadDecision
    {
        List<DownloadDecision> GetRssDecision(List<ReleaseInfo> reports, bool pushedRelease = false);
        List<DownloadDecision> GetSearchDecision(List<ReleaseInfo> reports, SearchCriteriaBase searchCriteriaBase);
    }

    public class DownloadDecisionMaker : IMakeDownloadDecision
    {
        private readonly IEnumerable<IDownloadDecisionEngineSpecification> _specifications;
        private readonly IParsingService _parsingService;
        private readonly ICustomFormatCalculationService _formatCalculator;
        private readonly IRemoteGameAggregationService _aggregationService;
        private readonly IGameComponentService _componentService;
        private readonly IQualityProfileService _qualityProfileService;
        private readonly Logger _logger;

        public DownloadDecisionMaker(IEnumerable<IDownloadDecisionEngineSpecification> specifications,
                                     IParsingService parsingService,
                                     ICustomFormatCalculationService formatCalculator,
                                     IRemoteGameAggregationService aggregationService,
                                     IGameComponentService componentService,
                                     IQualityProfileService qualityProfileService,
                                     Logger logger)
        {
            _specifications = specifications;
            _parsingService = parsingService;
            _formatCalculator = formatCalculator;
            _aggregationService = aggregationService;
            _componentService = componentService;
            _qualityProfileService = qualityProfileService;
            _logger = logger;
        }

        public List<DownloadDecision> GetRssDecision(List<ReleaseInfo> reports, bool pushedRelease = false)
        {
            return GetDecisions(reports, pushedRelease).ToList();
        }

        public List<DownloadDecision> GetSearchDecision(List<ReleaseInfo> reports, SearchCriteriaBase searchCriteriaBase)
        {
            return GetDecisions(reports, false, searchCriteriaBase).ToList();
        }

        private IEnumerable<DownloadDecision> GetDecisions(List<ReleaseInfo> reports, bool pushedRelease = false, SearchCriteriaBase searchCriteria = null)
        {
            if (reports.Any())
            {
                _logger.ProgressInfo("Processing {0} releases", reports.Count);
            }
            else
            {
                _logger.ProgressInfo("No results found");
            }

            var reportNumber = 1;
            var componentCache = new Dictionary<int, List<GameComponent>>();

            foreach (var report in reports)
            {
                // A pending release is judged again on every RSS sync, which reports it as an RSS
                // result unless it is told otherwise. A pushed one was handed over on purpose and
                // has to keep what a push is allowed, or it is rejected the second time round and
                // quietly dropped from pending.
                var isPushed = pushedRelease || report.PendingReleaseSource == ReleaseSourceType.ReleasePush;

                DownloadDecision decision = null;
                ParsedGameInfo parsedGameInfo = null;
                _logger.ProgressTrace("Processing release {0}/{1}", reportNumber, reports.Count);
                _logger.Debug("Processing release '{0}' from '{1}'", report.Title, report.Indexer);

                try
                {
                    parsedGameInfo = Parser.Parser.ParseGameTitle(report.Title);

                    if (parsedGameInfo != null && !parsedGameInfo.PrimaryGameTitle.IsNullOrWhiteSpace())
                    {
                        // Pass Steam App ID as primary, IGDB ID as secondary
                        var remoteGame = _parsingService.Map(parsedGameInfo, report.SteamAppId, report.IgdbId, searchCriteria);
                        remoteGame.Release = report;
                        remoteGame.ReleaseSource = GetReleaseSource(isPushed, searchCriteria);

                        if (remoteGame.Game == null)
                        {
                            decision = new DownloadDecision(remoteGame, new DownloadRejection(DownloadRejectionReason.UnknownGame, isPushed ? "Unknown Game. Unable to match to existing game in Library using release title." : "Unknown Game. Unable to match to correct game using release title."));
                        }
                        else
                        {
                            ApplyComponentQualityProfile(remoteGame, componentCache);

                            _aggregationService.Augment(remoteGame);

                            remoteGame.CustomFormats = _formatCalculator.ParseCustomFormat(remoteGame, remoteGame.Release.Size);
                            remoteGame.CustomFormatScore = remoteGame?.EffectiveQualityProfile?.CalculateCustomFormatScore(remoteGame.CustomFormats) ?? 0;

                            _logger.Trace("Custom Format Score of '{0}' [{1}] calculated for '{2}'", remoteGame.CustomFormatScore, remoteGame.CustomFormats?.ConcatToString(), report.Title);

                            remoteGame.DownloadAllowed = remoteGame.Game != null;
                            decision = GetDecisionForReport(remoteGame, new ReleaseDecisionInformation(isPushed, searchCriteria));
                        }
                    }

                    if (searchCriteria != null)
                    {
                        if (parsedGameInfo == null)
                        {
                            parsedGameInfo = new ParsedGameInfo
                            {
                                Languages = LanguageParser.ParseLanguages(report.Title),
                                Quality = QualityParser.ParseQuality(report.Title)
                            };
                        }

                        if (parsedGameInfo.PrimaryGameTitle.IsNullOrWhiteSpace())
                        {
                            var remoteGame = new RemoteGame
                            {
                                Release = report,
                                ReleaseSource = GetReleaseSource(isPushed, searchCriteria),
                                ParsedGameInfo = parsedGameInfo,
                                Languages = parsedGameInfo.Languages,
                            };

                            decision = new DownloadDecision(remoteGame, new DownloadRejection(DownloadRejectionReason.UnableToParse, "Unable to parse release"));
                        }
                    }
                }
                catch (MultipleGamesFoundException e)
                {
                    // Per-platform duplicates (the same game added once per platform) make a
                    // title-only match ambiguous: a normal library state, not an error. Reject
                    // the release with a reason the user can act on instead of reporting it.
                    _logger.Warn("Release '{0}' matches more than one game in the library: {1}", report.Title, string.Join(", ", e.Games));

                    parsedGameInfo = FallbackParsedGameInfo(parsedGameInfo, report);
                    decision = new DownloadDecision(FallbackRemoteGame(parsedGameInfo, report, isPushed, searchCriteria),
                        new DownloadRejection(DownloadRejectionReason.UnknownGame, "Matches more than one game in the library. Search from the game you want it for instead."));
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Couldn't process release.");

                    parsedGameInfo = FallbackParsedGameInfo(parsedGameInfo, report);
                    decision = new DownloadDecision(FallbackRemoteGame(parsedGameInfo, report, isPushed, searchCriteria),
                        new DownloadRejection(DownloadRejectionReason.Error, "Unexpected error processing release"));
                }

                reportNumber++;

                if (decision != null)
                {
                    if (decision.Rejections.Any())
                    {
                        _logger.Debug("Release '{0}' from '{1}' rejected for the following reasons: {2}", report.Title, report.Indexer, string.Join(", ", decision.Rejections));
                    }
                    else
                    {
                        _logger.Debug("Release '{0}' from '{1}' accepted", report.Title, report.Indexer);
                    }

                    yield return decision;
                }
            }
        }

        // A DLC release matched to a slot with its own quality profile is
        // judged against that profile instead of the game's (#149). Updates
        // aren't slot-stable (a new version has no existing slot), so they
        // keep the game profile.
        private void ApplyComponentQualityProfile(RemoteGame remoteGame, Dictionary<int, List<GameComponent>> cache)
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

        // Without a ParsedGameInfo the interactive search view fails to
        // render the whole result set, so fall back to a title-only parse.
        private static ParsedGameInfo FallbackParsedGameInfo(ParsedGameInfo parsedGameInfo, ReleaseInfo report)
        {
            return parsedGameInfo ?? new ParsedGameInfo
            {
                Languages = LanguageParser.ParseLanguages(report.Title),
                Quality = QualityParser.ParseQuality(report.Title)
            };
        }

        private RemoteGame FallbackRemoteGame(ParsedGameInfo parsedGameInfo, ReleaseInfo report, bool pushedRelease, SearchCriteriaBase searchCriteria)
        {
            return new RemoteGame
            {
                Release = report,
                ReleaseSource = GetReleaseSource(pushedRelease, searchCriteria),
                ParsedGameInfo = parsedGameInfo,
                Languages = parsedGameInfo.Languages,
            };
        }

        private DownloadDecision GetDecisionForReport(RemoteGame remoteGame, ReleaseDecisionInformation information)
        {
            var reasons = Array.Empty<DownloadRejection>();

            foreach (var specifications in _specifications.GroupBy(v => v.Priority).OrderBy(v => v.Key))
            {
                reasons = specifications.Select(c => EvaluateSpec(c, remoteGame, information))
                                        .Where(c => c != null)
                                        .ToArray();

                if (reasons.Any())
                {
                    break;
                }
            }

            return new DownloadDecision(remoteGame, reasons.ToArray());
        }

        private DownloadRejection EvaluateSpec(IDownloadDecisionEngineSpecification spec, RemoteGame remoteGame, ReleaseDecisionInformation information)
        {
            try
            {
                var result = spec.IsSatisfiedBy(remoteGame, information);

                if (!result.Accepted)
                {
                    return new DownloadRejection(result.Reason, result.Message, spec.Type);
                }
            }
            catch (NotImplementedException)
            {
                _logger.Trace("Spec " + spec.GetType().Name + " does not care about games.");
            }
            catch (Exception e)
            {
                e.Data.Add("report", remoteGame.Release.ToJson());
                e.Data.Add("parsed", remoteGame.ParsedGameInfo.ToJson());
                _logger.Error(e, "Couldn't evaluate decision on {0}, with spec: {1}", remoteGame.Release.Title, spec.GetType().Name);
                return new DownloadRejection(DownloadRejectionReason.DecisionError, "Unable to evaluate this release against the decision rules; see the log for details");
            }

            return null;
        }

        private ReleaseSourceType GetReleaseSource(bool pushedRelease, SearchCriteriaBase searchCriteria = null)
        {
            if (searchCriteria == null)
            {
                return pushedRelease ? ReleaseSourceType.ReleasePush : ReleaseSourceType.Rss;
            }

            if (searchCriteria.InteractiveSearch)
            {
                return ReleaseSourceType.InteractiveSearch;
            }
            else if (searchCriteria.UserInvokedSearch)
            {
                return ReleaseSourceType.UserInvokedSearch;
            }
            else
            {
                return ReleaseSourceType.Search;
            }
        }
    }
}
