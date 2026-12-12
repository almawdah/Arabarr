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
    public class PrimeVideoEpisodeCatalogProviderFixture : CoreTest<PrimeVideoEpisodeCatalogProvider>
    {
        private const string First = "0S1FYJ3LY9KTL9C7WFFAGA9F6F";
        private const string Second = "0FVU5GW8977QYZ5QYQ3ONWAMZ6";
        private Func<HttpRequest, HttpResponse> _respond;

        [SetUp]
        public void Setup()
        {
            _respond = Respond;
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>())).Returns<HttpRequest>(r => _respond(r));
        }

        private static HttpResponse Respond(HttpRequest request)
        {
            request.Url.Host.Should().Be("www.primevideo.com");
            var url = request.Url.FullUri;
            if (!url.Contains("getDetailWidgets"))
            {
                var second = url.Contains(Second);
                var id = second ? "season-two" : "season-one";
                var state = JObject.FromObject(new
                {
                    pageTitleId = id,
                    self = new JObject { [id] = JObject.FromObject(new { compactGTI = second ? Second : First, titleType = "season", sequenceNumber = second ? 2 : 1 }) },
                    seasons = new JObject { [id] = JArray.FromObject(new[]
                    {
                        new { seasonId = "season-one", sequenceNumber = 1, seasonLink = "/detail/" + First },
                        new { seasonId = "season-two", sequenceNumber = 2, seasonLink = "/detail/" + Second }
                    }) },
                    episodeList = new { totalCardSize = second ? 1 : 2, actions = new { episodePages = second
                        ? new[] { new { token = "season-two-page-one" } }
                        : new[] { new { token = "season-one-page-one" }, new { token = "season-one-page-two" } } } }
                });
                var html = JsonConvert.SerializeObject(new { init = new { preparations = new { body = new
                {
                    atf = new { homeRegion = "EU", state }, btf = new { homeRegion = "EU", state }
                } } } });
                return new HttpResponse(request, new HttpHeader(), "<script id='dv-web-page-hydration-data' type='application/json'>" + html + "</script>");
            }

            var query = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
            var token = JArray.Parse(query["widgets"])[0].Value<string>("widgetToken");
            var secondSeason = token == "season-two-page-one";
            var number = token == "season-one-page-two" ? 2 : 1;
            var identity = secondSeason ? "episode-three" : "episode-" + number;
            var detail = new { catalogId = identity, titleType = "episode", episodeNumber = number, duration = 2647, title = "Episode " + number, synopsis = "Platform synopsis", releaseDate = "Jul 26, 2019" };
            var payload = new { widgets = new { episodeList = new
            {
                episodeCount = secondSeason ? 1 : 2,
                episodes = new[] { new { titleID = identity, detail, self = new { gti = identity, titleType = "episode", sequenceNumber = number, isLaunched = true } } }
            } } };
            return new HttpResponse(request, new HttpHeader(), JsonConvert.SerializeObject(payload));
        }

        [Test]
        public void should_read_all_seasons_and_pages_with_stable_episode_identity()
        {
            var catalog = Subject.Fetch("primevideo:" + First);

            catalog.Episodes.Should().HaveCount(3);
            catalog.Episodes.Select(e => e.Id).Should().Equal("episode-1", "episode-2", "episode-three");
            catalog.Episodes.Should().Contain(e => e.SeasonNumber == 2 && e.EpisodeNumber == 1);
            catalog.Episodes.Should().OnlyContain(e => e.Runtime == 45 && e.Available);
            catalog.Country.Should().Be("EU");
        }

        private static HttpResponse WithoutSeasonSelector(HttpRequest request, string variant = "empty")
        {
            var response = Respond(request);
            if (request.Url.FullUri.Contains("getDetailWidgets"))
            {
                return response;
            }

            var start = response.Content.IndexOf('>') + 1;
            var data = JObject.Parse(response.Content.Substring(start, response.Content.LastIndexOf("</script>", StringComparison.Ordinal) - start));
            foreach (var part in new[] { "atf", "btf" })
            {
                var state = (JObject)data.SelectToken($"init.preparations.body.{part}.state");
                state["seasons"] = new JObject();
                if (variant == "missing")
                {
                    state.Remove("seasons");
                }
                else if (variant == "null")
                {
                    state["seasons"] = JValue.CreateNull();
                }
                else if (variant == "invalid")
                {
                    state["seasons"] = new JArray();
                }
                else if (variant == "unrelated")
                {
                    state["seasons"] = new JObject { ["different-season"] = new JArray() };
                }
                else if (variant == "no-episodes")
                {
                    state["episodeList"] = new JObject();
                }
            }

            return new HttpResponse(request, new HttpHeader(), "<script id='dv-web-page-hydration-data'>" + data + "</script>");
        }

        [Test]
        public void should_read_the_verified_single_season_when_prime_omits_the_selector()
        {
            _respond = r => WithoutSeasonSelector(r);

            var catalog = Subject.Fetch("primevideo:" + First);

            catalog.Episodes.Should().HaveCount(2);
            catalog.Episodes.Select(e => e.Id).Should().Equal("episode-1", "episode-2");
            catalog.Episodes.Should().OnlyContain(e => e.SeasonNumber == 1);
        }

        [TestCase("missing")]
        [TestCase("null")]
        [TestCase("invalid")]
        [TestCase("unrelated")]
        [TestCase("no-episodes")]
        public void should_not_treat_malformed_or_unavailable_seasons_as_a_single_season(string variant)
        {
            _respond = r => WithoutSeasonSelector(r, variant);

            Action act = () => Subject.Fetch("primevideo:" + First);

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        [Explicit("Reads the user's single-season public Prime example")]
        public void should_read_the_live_qesma_single_season_catalogue()
        {
            UseRealHttp();

            var catalog = Subject.Fetch("primevideo:0NAJ5WNIAEBUOWQMADFY2E28R1");

            catalog.Episodes.Should().HaveCountGreaterThanOrEqualTo(93);
            catalog.Episodes.Should().OnlyContain(e => e.SeasonNumber == 1 && e.Id.StartsWith("amzn1.dv.gti."));
            catalog.Episodes.Select(e => e.Id).Distinct().Count().Should().Be(catalog.Episodes.Count);
            TestContext.Progress.WriteLine($"LIVE QESMA: {catalog.Episodes.Count} episodes, one season, stable GTIs.");
        }

        [Test]
        public void should_use_the_public_arabic_catalogue_route_for_the_selected_edition()
        {
            _respond = r => r.Url.FullUri.Contains("/-/en/")
                ? new HttpResponse(r, new HttpHeader(), "", HttpStatusCode.ServiceUnavailable) : Respond(r);

            Subject.Fetch("primevideo:" + First).Episodes.Should().HaveCount(3);
        }

        [TestCase("\"episodeCount\":2", "\"episodeCount\":3")]
        [TestCase("episode-2", "episode-1")]
        [TestCase("\"episodes\":[{", "\"episodes\":[{")]
        public void should_reject_incomplete_or_repeated_episode_pages(string from, string to)
        {
            _respond = r =>
            {
                var response = Respond(r);
                if (!r.Url.FullUri.Contains("getDetailWidgets"))
                {
                    return response;
                }

                var content = response.Content.Replace(from, to);
                if (from == to)
                {
                    var data = JObject.Parse(content);
                    data["widgets"]["episodeList"]["episodes"] = new JArray();
                    content = data.ToString();
                }

                return new HttpResponse(r, new HttpHeader(), content);
            };

            Action act = () => Subject.Fetch("primevideo:" + First);
            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_a_region_change_between_seasons()
        {
            _respond = r => new HttpResponse(r, new HttpHeader(), r.Url.FullUri.Contains(Second) ? Respond(r).Content.Replace("EU", "NA") : Respond(r).Content);

            Action act = () => Subject.Fetch("primevideo:" + First);
            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_http_failure_without_returning_partial_episodes()
        {
            _respond = r => r.Url.FullUri.Contains("getDetailWidgets") ? new HttpResponse(r, new HttpHeader(), "", HttpStatusCode.TooManyRequests) : Respond(r);

            Action act = () => Subject.Fetch("primevideo:" + First);
            act.Should().Throw<InvalidOperationException>();
        }

        [TestCase("primevideo:")]
        [TestCase("primevideo:https://untrusted.example")]
        [TestCase("primevideo:../../x")]
        [TestCase("noorplay:238699")]
        public void should_reject_invalid_selection(string selection)
        {
            Action act = () => Subject.Fetch(selection);
            act.Should().Throw<ArgumentException>();
        }

        [Test]
        [Explicit("Reads public Prime Video metadata; no account or playback access")]
        public void should_read_the_live_prime_catalogue()
        {
            UseRealHttp();
            var catalog = Subject.Fetch("primevideo:" + First);
            catalog.Episodes.Should().HaveCount(40);
            catalog.Episodes.Select(e => e.SeasonNumber).Distinct().Should().HaveCount(5);
            catalog.Episodes.Should().OnlyContain(e => e.Id.StartsWith("amzn1.dv.gti."));
            TestContext.Progress.WriteLine($"LIVE PRIME: {catalog.Episodes.Count} episodes, region {catalog.Country}.");
        }

        [Test]
        [Explicit("Reads the user's public Arabic Prime Video example; no account or playback access")]
        public void should_read_the_live_arabic_eshref_catalogue()
        {
            UseRealHttp();
            var catalog = Subject.Fetch("primevideo:0TCNXRHCBYDPA4KMPAVPR16ZEM");
            catalog.Episodes.Count(e => e.SeasonNumber == 1).Should().Be(39);
            catalog.Episodes.Select(e => e.SeasonNumber).Distinct().Should().HaveCount(2);
            catalog.Episodes.Should().OnlyContain(e => e.Id.StartsWith("amzn1.dv.gti."));
            TestContext.Progress.WriteLine($"LIVE ARABIC PRIME: {catalog.Episodes.Count} episodes, region {catalog.Country}, seasons: " + string.Join(",", catalog.Episodes.GroupBy(e => e.SeasonNumber).Select(g => $"{g.Key}={g.Count()}")));
        }
    }
}
