using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Xml.Linq;
using DryIoc.ImTools;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Newznab;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.NewznabTests
{
    [TestFixture]
    public class NewznabFixture : CoreTest<Newznab>
    {
        private NewznabCapabilities _caps;

        [SetUp]
        public void Setup()
        {
            Subject.Definition = new IndexerDefinition()
                {
                    Id = 5,
                    Name = "Newznab",
                    Settings = new NewznabSettings()
                        {
                            BaseUrl = "http://indexer.local/",
                            Categories = new int[] { 1 }
                        }
                };

            _caps = new NewznabCapabilities();
            Mocker.GetMock<INewznabCapabilitiesProvider>()
                .Setup(v => v.GetCapabilities(It.IsAny<NewznabSettings>()))
                .Returns(_caps);
        }

        [TestCase(false, false, false, true)]
        [TestCase(true, false, false, true)]
        [TestCase(true, true, true, true)]
        [TestCase(true, false, false, false)]
        [TestCase(true, true, true, false)]
        [TestCase(true, false, true, true)]
        [TestCase(true, false, true, false)]
        public async Task should_include_tvdb_aliases_in_interactive_user_requested_and_scheduled_searches(
            bool hasRegularResult, bool interactive, bool userInvoked, bool releaseTitleSearch)
        {
            const string title = "Mehmed Sultan of Conquerors";
            const string alias = "Fatih: Sultan Of Conquests";
            const string starzRelease = "Fatih.Sultan.of.Conquests.S02E06.1080p.STARZ.WEB-DL.DUAL.AAC2.0.H.264-POWER.mkv";
            const string regularRelease = "Mehmed.Sultan.of.Conquerors.S02E06.1080p.HP.WEB-DL.H.264-POWER.mkv";
            const string emptyFeed = "<rss version=\"2.0\"><channel/></rss>";
            var series = new Series
            {
                Id = 1,
                TvdbId = 446563,
                Title = title,
                CleanTitle = title.CleanSeriesTitle(),
                MetadataAliases = new Dictionary<string, string> { [alias.CleanSeriesTitle()] = alias },
                SeasonType = SeasonType.Official,
                QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() }
            };
            var episode = new Episode { Id = 12, SeriesId = series.Id, SeasonNumber = 2, EpisodeNumber = 6 };
            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = series,
                Episodes = [episode],
                SceneTitles = [title],
                SeasonNumber = 2,
                EpisodeNumber = 6,
                InteractiveSearch = interactive,
                UserInvokedSearch = userInvoked
            };

            ((NewznabSettings)Subject.Definition.Settings).UseReleaseTitleSearch = releaseTitleSearch;
            _caps.SupportedTvSearchParameters = ["q", "season", "ep", "tvdbid"];
            var regularQuery = releaseTitleSearch ? "Mehmed Sultan of Conquerors S02E06" : "tvdbid=446563";
            var aliasQuery = releaseTitleSearch ? "Fatih Sultan Of Conquests S02E06" : "Fatih Sultan Of Conquests";
            var indexerQueries = new List<string>();
            var feed = ReadAllText("Files/Indexers/Newznab/newznab_nzb_su.xml");
            var singleReleaseFeed = XDocument.Parse(feed);
            singleReleaseFeed.Descendants("item").Skip(1).Remove();
            var item = singleReleaseFeed.Descendants("item").Single();

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest request, CancellationToken _) =>
                {
                    var parameters = HttpUtility.ParseQueryString(request.Url.Query);
                    var query = parameters["q"] ?? $"tvdbid={parameters["tvdbid"]}";
                    indexerQueries.Add(query);
                    var isAlias = query == aliasQuery;
                    if (!isAlias && !hasRegularResult)
                    {
                        return new HttpResponse(request, new HttpHeader(), emptyFeed);
                    }

                    item.Element("title").Value = isAlias ? starzRelease : regularRelease;
                    var downloadUrl = isAlias ? "http://indexer.local/starz.nzb" : "http://indexer.local/hp.nzb";
                    item.Element("link").Value = downloadUrl;
                    item.Element("guid").Value = downloadUrl;
                    item.Element("enclosure").SetAttributeValue("url", downloadUrl);
                    return new HttpResponse(request, new HttpHeader(), singleReleaseFeed.ToString());
                });

            var releases = await Subject.Fetch(criteria);
            var expectedTitles = new List<string>();
            if (hasRegularResult)
            {
                expectedTitles.Add(regularRelease);
            }

            expectedTitles.Add(starzRelease);

            releases.Select(release => release.Title).Should().Equal(expectedTitles);
            indexerQueries.Should().Equal(regularQuery, aliasQuery);

            var decisions = new List<DownloadDecision>();
            foreach (var release in releases)
            {
                var parsed = Parser.Parser.ParseTitle(release.Title);
                Mocker.GetMock<ISeriesService>().Setup(s => s.FindByMetadataAlias(parsed.SeriesTitle, 0)).Returns(series);
                var mapped = Mocker.Resolve<ParsingService>().Map(parsed, release.TvdbId, release.TvRageId, release.ImdbId, criteria);
                mapped.Series.Id.Should().Be(series.Id);
                mapped.Episodes.Should().ContainSingle().Which.Id.Should().Be(episode.Id);
                mapped.SeriesMatchType.Should().Be(release.Title == starzRelease ? SeriesMatchType.Alias : SeriesMatchType.Title);
                mapped.Release = release;
                mapped.CustomFormatScore = release.Title == starzRelease ? 75 : 50;
                decisions.Add(new DownloadDecision(mapped));
            }

            if (hasRegularResult)
            {
                var ranked = Mocker.Resolve<DownloadDecisionPriorizationService>().PrioritizeDecisions(decisions);
                ranked.Select(decision => decision.RemoteEpisode.Release.Title).Should().Equal(starzRelease, regularRelease);
            }
        }

        [Test]
        public async Task should_parse_recent_feed_from_newznab_nzb_su()
        {
            var recentFeed = ReadAllText(@"Files/Indexers/Newznab/newznab_nzb_su.xml");

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), recentFeed));

            var releases = await Subject.FetchRecent();

            releases.Should().HaveCount(100);

            var releaseInfo = releases.First();

            releaseInfo.Title.Should().Be("White.Collar.S03E05.720p.HDTV.X264-DIMENSION");
            releaseInfo.DownloadProtocol.Should().Be(DownloadProtocol.Usenet);
            releaseInfo.DownloadUrl.Should().Be("http://nzb.su/getnzb/24967ef4c2e26296c65d3bbfa97aa8fe.nzb&i=37292&r=xxx");
            releaseInfo.InfoUrl.Should().Be("http://nzb.su/details/24967ef4c2e26296c65d3bbfa97aa8fe");
            releaseInfo.CommentUrl.Should().Be("http://nzb.su/details/24967ef4c2e26296c65d3bbfa97aa8fe#comments");
            releaseInfo.IndexerId.Should().Be(Subject.Definition.Id);
            releaseInfo.Indexer.Should().Be(Subject.Definition.Name);
            releaseInfo.PublishDate.Should().Be(DateTime.Parse("2012/02/27 16:09:39"));
            releaseInfo.Size.Should().Be(1183105773);
        }

        [Test]
        public async Task should_parse_recent_feed_from_newznab_animetosho()
        {
            var recentFeed = ReadAllText(@"Files/Indexers/Torznab/torznab_animetosho.xml");

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), recentFeed));

            var releases = await Subject.FetchRecent();

            releases.Should().HaveCount(1);

            releases.First().Should().BeOfType<ReleaseInfo>();
            var releaseInfo = releases.First() as ReleaseInfo;

            releaseInfo.Title.Should().Be("[HorribleSubs] Frame Arms Girl - 07 [720p].mkv");
            releaseInfo.DownloadProtocol.Should().Be(DownloadProtocol.Usenet);
            releaseInfo.DownloadUrl.Should().Be("http://storage.localhost/nzb/123452.nzb");
            releaseInfo.InfoUrl.Should().Be("https://localhost/view/horriblesubs-frame-arms-girl-07-720p-mkv.123452");
            releaseInfo.CommentUrl.Should().Be("https://localhost/view/horriblesubs-frame-arms-girl-07-720p-mkv.123452");
            releaseInfo.Indexer.Should().Be(Subject.Definition.Name);
            releaseInfo.PublishDate.Should().Be(DateTime.Parse("Mon, 15 May 2017 19:15:56 +0000").ToUniversalTime());
            releaseInfo.Size.Should().Be(473987489);
            releaseInfo.TvdbId.Should().Be(0);
            releaseInfo.TvRageId.Should().Be(0);
        }

        [Test]
        public void should_use_best_pagesize_reported_by_caps()
        {
            _caps.MaxPageSize = 30;
            _caps.DefaultPageSize = 25;

            Subject.PageSize.Should().Be(30);
        }

        [Test]
        public void should_not_use_pagesize_over_100_even_if_reported_in_caps()
        {
            _caps.MaxPageSize = 250;
            _caps.DefaultPageSize = 25;

            Subject.PageSize.Should().Be(100);
        }

        [Test]
        public void should_use_pagesize_over_100_if_reported_in_caps()
        {
            _caps.MaxPageSize = 250;
            _caps.DefaultPageSize = 200;

            Subject.PageSize.Should().Be(200);
        }

        [Test]
        public async Task should_record_indexer_failure_if_caps_throw()
        {
            var request = new HttpRequest("http://my.indexer.com");
            var response = new HttpResponse(request, new HttpHeader(), Array.Empty<byte>(), (HttpStatusCode)429);
            response.Headers["Retry-After"] = "300";

            Mocker.GetMock<INewznabCapabilitiesProvider>()
                .Setup(v => v.GetCapabilities(It.IsAny<NewznabSettings>()))
                .Throws(new TooManyRequestsException(request, response));

            _caps.MaxPageSize = 30;
            _caps.DefaultPageSize = 25;

            var releases = await Subject.FetchRecent();

            releases.Should().BeEmpty();

            Mocker.GetMock<IIndexerStatusService>()
                  .Verify(v => v.RecordFailure(It.IsAny<int>(), TimeSpan.FromMinutes(5.0)), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_parse_languages()
        {
            var recentFeed = ReadAllText(@"Files/Indexers/Newznab/newznab_language.xml");

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), recentFeed));

            var releases = await Subject.FetchRecent();

            releases.Should().HaveCount(100);

            releases[0].Languages.Should().BeEquivalentTo(new[] { Language.English, Language.Japanese });
            releases[1].Languages.Should().BeEquivalentTo(new[] { Language.English, Language.Spanish });
            releases[2].Languages.Should().BeEquivalentTo(new[] { Language.French });
        }

        [TestCase("no custom attributes")]
        [TestCase("prematch=1 attribute", IndexerFlags.Scene)]
        [TestCase("haspretime=1 attribute", IndexerFlags.Scene)]
        [TestCase("prematch=0 attribute")]
        [TestCase("haspretime=0 attribute")]
        [TestCase("nuked=1 attribute", IndexerFlags.Nuked)]
        [TestCase("nuked=0 attribute")]
        [TestCase("prematch=1 and nuked=1 attributes", IndexerFlags.Scene, IndexerFlags.Nuked)]
        [TestCase("haspretime=0 and nuked=0 attributes")]
        [TestCase("subs=eng", IndexerFlags.Subtitles)]
        [TestCase("subs=''")]
        public async Task should_parse_indexer_flags(string releaseGuid, params IndexerFlags[] indexerFlags)
        {
            var feed = ReadAllText(@"Files/Indexers/Newznab/newznab_indexerflags.xml");

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), feed));

            var releases = await Subject.FetchRecent();

            var release = releases.Should().ContainSingle(r => r.Guid == releaseGuid).Subject;

            indexerFlags.ForEach(f => release.IndexerFlags.Should().HaveFlag(f));
        }
    }
}
