using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NUnit.Framework;
using NzbDrone.Core.DataAugmentation.Scene;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Newznab;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.IndexerTests.NewznabTests
{
    public class ReleaseTitleSearchFixture : CoreTest<NewznabRequestGenerator>
    {
        private NewznabCapabilities _capabilities;
        private SingleEpisodeSearchCriteria _episode;

        [SetUp]
        public void SetUp()
        {
            Subject.Definition = new IndexerDefinition { Name = "Test indexer" };
            Subject.Settings = new NewznabSettings
            {
                BaseUrl = "http://localhost:1234",
                Categories = new[] { 5030, 5040 },
                AnimeCategories = new[] { 5070 },
                ApiKey = "test-key"
            };
            _capabilities = new NewznabCapabilities();
            Mocker.GetMock<INewznabCapabilitiesProvider>()
                .Setup(x => x.GetCapabilities(It.IsAny<NewznabSettings>())).Returns(_capabilities);
            _episode = new SingleEpisodeSearchCriteria
            {
                Series = new Series { TvRageId = 10, TvdbId = 20, SeriesType = SeriesTypes.Standard },
                SceneTitles = new List<string> { "Example Series" },
                SeasonNumber = 1,
                EpisodeNumber = 42
            };
        }

        private void Enable()
        {
            // Exercise the persisted/API settings contract as well as request generation.
            JsonConvert.PopulateObject("{\"useReleaseTitleSearch\":true}", Subject.Settings);
        }

        [TestCase(1, 42, "Example Series S01E42")]
        [TestCase(3, 316, "Example Series S03E316")]
        [TestCase(0, 1, "Example Series S00E01")]
        [TestCase(101, 1024, "Example Series S101E1024")]
        public void should_search_selected_numbers_in_release_title(int season, int episode, string expected)
        {
            Enable();
            _episode.SeasonNumber = season;
            _episode.EpisodeNumber = episode;
            var chain = Subject.GetSearchRequests(_episode);
            chain.GetAllTiers().Should().ContainSingle();
            var query = HttpUtility.ParseQueryString(chain.GetAllTiers().Single().First().Url.Query);
            query["t"].Should().Be("search");
            query["q"].Should().Be(expected);
            query.AllKeys.Should().NotContain(new[] { "season", "ep", "tvdbid", "rid", "imdbid", "tvmazeid", "tmdbid" });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_try_tvdb_names_after_regular_episode_search(bool releaseTitleSearch)
        {
            Subject.Settings.UseReleaseTitleSearch = releaseTitleSearch;
            _episode.Series.Title = "Mehmed: Sultan of Conquerors";
            _episode.SceneTitles = new List<string> { "Mehmed Sultan of Conquerors" };
            _episode.SeasonNumber = 2;
            _episode.EpisodeNumber = 1;
            GivenMetadataAliases(_episode.Series);

            var chain = Subject.GetSearchRequests(_episode);
            var fallbackQueries = chain.GetTier(chain.Tiers - 1).Select(p => HttpUtility.ParseQueryString(p.First().Url.Query)).ToList();

            var query = fallbackQueries.Should().ContainSingle().Subject;
            query["t"].Should().Be(releaseTitleSearch ? "search" : "tvsearch");
            query["q"].Should().Be(releaseTitleSearch ? "Fatih Sultan Of Conquests S02E01" : "Fatih Sultan Of Conquests");
            query["season"].Should().Be(releaseTitleSearch ? null : "2");
            query["ep"].Should().Be(releaseTitleSearch ? null : "1");
        }

        [Test]
        public void should_try_tvdb_names_in_a_separate_season_search_tier()
        {
            Enable();
            GivenMetadataAliases(_episode.Series);
            var criteria = new SeasonSearchCriteria
            {
                Series = _episode.Series,
                SceneTitles = new List<string> { "Mehmed Sultan of Conquerors" },
                SeasonNumber = 2
            };

            var chain = Subject.GetSearchRequests(criteria);
            chain.Tiers.Should().Be(2);
            chain.SupplementalTier.Should().Be(1);
            var query = HttpUtility.ParseQueryString(chain.GetTier(1).Single().First().Url.Query);
            query["q"].Should().Be("Fatih Sultan Of Conquests S02");
        }

        private static void GivenMetadataAliases(Series series)
        {
            JsonConvert.PopulateObject("""
                {
                  "metadataAliases": {
                    "fatihsultanconquests": "Fatih: Sultan Of Conquests",
                    "mehmedsultanconquerors": "Mehmed: Sultan of Conquerors"
                  }
                }
                """, series);
        }

        [Test]
        public void should_search_season_in_release_title()
        {
            Enable();
            var criteria = new SeasonSearchCriteria { Series = _episode.Series, SceneTitles = _episode.SceneTitles, SeasonNumber = 2 };
            var query = HttpUtility.ParseQueryString(Subject.GetSearchRequests(criteria).GetAllTiers().Single().First().Url.Query);
            query["q"].Should().Be("Example Series S02");
            query["t"].Should().Be("search");
            query.AllKeys.Should().NotContain(new[] { "season", "ep", "rid" });
        }

        [Test]
        public void should_preserve_categories_credentials_and_pagination()
        {
            Enable();
            Subject.MaxPages = 2;
            Subject.PageSize = 50;
            var pages = Subject.GetSearchRequests(_episode).GetAllTiers().Single().ToList();
            pages.Should().HaveCount(2);
            var queries = pages.Select(p => HttpUtility.ParseQueryString(p.Url.Query)).ToList();
            queries.Select(q => q["q"]).Should().OnlyContain(q => q == "Example Series S01E42");
            queries.Select(q => q["cat"]).Should().OnlyContain(q => q == "5030,5040");
            queries.Select(q => q["apikey"]).Should().OnlyContain(q => q == "test-key");
            queries.Select(q => q["offset"]).Should().Equal("0", "50");
            queries.Select(q => q["limit"]).Should().OnlyContain(q => q == "50");
        }

        [Test]
        public void should_search_all_distinct_native_clean_aliases()
        {
            Enable();
            _episode.SceneTitles = new List<string> { "Eşref Rüya", "Esref Ruya", "حلم أشرف" };
            var queries = Subject.GetSearchRequests(_episode).GetAllTiers()
                .Select(p => HttpUtility.ParseQueryString(p.First().Url.Query)["q"]);
            queries.Should().BeEquivalentTo("Esref Ruya S01E42", "حلم أشرف S01E42");
        }

        [Test]
        public void should_escape_raw_titles_without_injecting_query_parameters()
        {
            Enable();
            _capabilities.TextSearchEngine = "raw";
            _episode.SceneTitles = new List<string> { "A&B #1" };
            var queries = Subject.GetSearchRequests(_episode).GetAllTiers()
                .Select(p => HttpUtility.ParseQueryString(p.First().Url.Query)).ToList();
            queries.Select(q => q["q"]).Should().Contain("A&B #1 S01E42");
            queries.Select(q => q.AllKeys.Length).Should().OnlyContain(c => c == 7);
        }

        [Test]
        public void should_keep_original_structured_search_by_default()
        {
            var queries = Subject.GetSearchRequests(_episode).GetAllTiers()
                .Select(p => HttpUtility.ParseQueryString(p.First().Url.Query)).ToList();
            queries.Should().HaveCount(2);
            queries.Select(q => q["t"]).Should().OnlyContain(t => t == "tvsearch");
            queries.Select(q => q["season"]).Should().OnlyContain(s => s == "1");
            queries.Select(q => q["ep"]).Should().OnlyContain(e => e == "42");
        }

        [Test]
        public void should_respect_explicit_id_only_search()
        {
            _episode.SearchMode = SearchMode.SearchID;
            var original = Urls(Subject.GetSearchRequests(_episode));
            Enable();
            Urls(Subject.GetSearchRequests(_episode)).Should().Equal(original);
        }

        [Test]
        public void should_use_compatibility_for_explicit_title_search()
        {
            Enable();
            _episode.SearchMode = SearchMode.SearchTitle;
            var query = HttpUtility.ParseQueryString(Subject.GetSearchRequests(_episode).GetAllTiers().Single().First().Url.Query);
            query["q"].Should().Be("Example Series S01E42");
            query["t"].Should().Be("search");
        }

        [Test]
        public void should_use_original_requests_when_basic_search_is_unsupported()
        {
            _capabilities.SupportedSearchParameters = null;
            var original = Urls(Subject.GetSearchRequests(_episode));
            Enable();
            Urls(Subject.GetSearchRequests(_episode)).Should().Equal(original);
        }

        [Test]
        public void should_work_when_only_basic_search_is_supported()
        {
            Enable();
            _capabilities.SupportedTvSearchParameters = null;
            var query = HttpUtility.ParseQueryString(Subject.GetSearchRequests(_episode).GetAllTiers().Single().First().Url.Query);
            query["q"].Should().Be("Example Series S01E42");
        }

        [Test]
        public void should_not_send_requests_without_categories()
        {
            Enable();
            Subject.Settings.Categories = Array.Empty<int>();
            Subject.GetSearchRequests(_episode).GetAllTiers().SelectMany(p => p).Should().BeEmpty();
        }

        [Test]
        public void should_leave_rss_daily_and_anime_requests_unchanged()
        {
            var daily = new DailyEpisodeSearchCriteria { Series = _episode.Series, SceneTitles = _episode.SceneTitles, AirDate = new DateTime(2026, 11, 5) };
            var anime = new AnimeEpisodeSearchCriteria { Series = new Series { SeriesType = SeriesTypes.Anime }, SceneTitles = _episode.SceneTitles, AbsoluteEpisodeNumber = 10 };
            var rssBefore = Urls(Subject.GetRecentRequests());
            var dailyBefore = Urls(Subject.GetSearchRequests(daily));
            var animeBefore = Urls(Subject.GetSearchRequests(anime));
            Enable();
            Urls(Subject.GetRecentRequests()).Should().Equal(rssBefore);
            Urls(Subject.GetSearchRequests(daily)).Should().Equal(dailyBefore);
            Urls(Subject.GetSearchRequests(anime)).Should().Equal(animeBefore);
        }

        private static List<string> Urls(IndexerPageableRequestChain chain)
        {
            return chain.GetAllTiers().SelectMany(p => p).Select(p => p.Url.FullUri).ToList();
        }
    }
}
