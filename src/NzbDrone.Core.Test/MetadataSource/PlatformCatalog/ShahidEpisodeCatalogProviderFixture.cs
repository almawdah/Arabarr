using System;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture]
    public class ShahidEpisodeCatalogProviderFixture : CoreTest<ShahidEpisodeCatalogProvider>
    {
        private bool _truncate;
        private bool _repeatIdentity;
        private bool _changeCount;
        private bool _freeEpisodeSubset;
        private bool _onlyFreeEpisodes;
        private bool _ambiguousEpisodePlaylists;

        [SetUp]
        public void Setup()
        {
            _truncate = false;
            _repeatIdentity = false;
            _changeCount = false;
            _freeEpisodeSubset = false;
            _onlyFreeEpisodes = false;
            _ambiguousEpisodePlaylists = false;
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(Respond);
        }

        private HttpResponse Respond(HttpRequest request)
        {
            if (request.Url.Host == "shahid.mbc.net")
            {
                var state = new
                {
                    props = new
                    {
                        pageProps = new
                        {
                            response = new
                            {
                                success = true,
                                country = "BHR",
                                productModel = new
                                {
                                    show = new
                                    {
                                        id = 891580,
                                        title = "The Pit",
                                        totalNumberOfEpisodes = 2,
                                        seasons = new[] { new { id = 891582, seasonNumber = "1" } },
                                        season = new
                                        {
                                            id = 891582,
                                            seasonNumber = "1",
                                            playlists = new[] { new { id = "891582000038172", productSubType = "EPISODE", count = 2 } }
                                        }
                                    }
                                }
                            }
                        }
                    }
                };
                var json = JObject.FromObject(state);
                var playlists = (JArray)json.SelectToken("props.pageProps.response.productModel.show.season.playlists");
                if (_onlyFreeEpisodes)
                {
                    playlists.Clear();
                }

                if (_freeEpisodeSubset || _onlyFreeEpisodes)
                {
                    playlists.Add(new JObject
                    {
                        ["id"] = "891582000038172", ["productSubType"] = "EPISODE",
                        ["playlistType"] = "FREE_EPISODES", ["title"] = "Free Episodes", ["count"] = 1
                    });
                }

                if (_ambiguousEpisodePlaylists)
                {
                    playlists.Add(new JObject { ["id"] = "different-playlist", ["productSubType"] = "EPISODE", ["count"] = 2 });
                }

                return new HttpResponse(request, new HttpHeader(), "<script id=\"__NEXT_DATA__\" type=\"application/json\">" + json.ToString(Formatting.None) + "</script>");
            }

            var query = Uri.UnescapeDataString(request.Url.FullUri.Split("request=")[1]);
            var parameters = JObject.Parse(query);
            var page = parameters.Value<int>("pageNumber");
            parameters.Value<string>("playListId").Should().Be("891582000038172");

            if (_truncate && page == 1)
            {
                return new HttpResponse(request, new HttpHeader(), "{}", HttpStatusCode.ServiceUnavailable);
            }

            var product = new
            {
                id = page == 0 || _repeatIdentity ? 893478 : 893129,
                title = "",
                number = page + 1,
                duration = 2647,
                productSubType = "EPISODE",
                available = true,
                releaseDate = (string)null,
                createdDate = "2021-07-15T00:00:00+0000"
            };
            return new HttpResponse(request, new HttpHeader(), JsonConvert.SerializeObject(new
            {
                success = true,
                country = "BHR",
                productList = new
                {
                    count = _changeCount && page == 1 ? 3 : 2,
                    pageNumber = page,
                    hasMore = page == 0,
                    products = new[] { product }
                }
            }));
        }

        [Test]
        public void should_collect_all_pages_and_use_the_platform_episode_ids()
        {
            var result = Subject.Fetch("shahid:891580");

            result.Episodes.Should().HaveCount(2);
            result.Episodes.Select(e => e.Id).Should().Equal("893478", "893129");
            result.Episodes.Select(e => e.EpisodeNumber).Should().Equal(1, 2);
            result.Episodes.Should().OnlyContain(e => e.SeasonNumber == 1 && e.Runtime == 45);
            result.Episodes.Should().OnlyContain(e => e.AirDateUtc == null);
            result.Country.Should().Be("BHR");
        }

        [Test]
        public void should_use_the_complete_episode_playlist_when_a_free_subset_repeats_its_id()
        {
            _freeEpisodeSubset = true;

            var result = Subject.Fetch("shahid:891580");

            result.Episodes.Select(e => e.Id).Should().Equal("893478", "893129");
        }

        [Test]
        public void should_not_treat_a_free_episode_subset_as_a_complete_catalogue()
        {
            _onlyFreeEpisodes = true;

            Action act = () => Subject.Fetch("shahid:891580");

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_keep_rejecting_multiple_canonical_episode_playlists()
        {
            _ambiguousEpisodePlaylists = true;

            Action act = () => Subject.Fetch("shahid:891580");

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_a_failed_page_instead_of_returning_half_a_season()
        {
            _truncate = true;

            Action act = () => Subject.Fetch("shahid:891580");

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_repeated_episode_ids_across_pages()
        {
            _repeatIdentity = true;

            Action act = () => Subject.Fetch("shahid:891580");

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_catalogues_that_change_size_during_pagination()
        {
            _changeCount = true;

            Action act = () => Subject.Fetch("shahid:891580");

            act.Should().Throw<InvalidOperationException>();
        }

        [TestCase("shahid:")]
        [TestCase("shahid:https://example.com")]
        [TestCase("shahid:0")]
        [TestCase("noorplay:891580")]
        public void should_reject_invalid_or_unsupported_catalogue_identifiers(string selection)
        {
            Action act = () => Subject.Fetch(selection);

            act.Should().Throw<ArgumentException>();
        }
    }
}
