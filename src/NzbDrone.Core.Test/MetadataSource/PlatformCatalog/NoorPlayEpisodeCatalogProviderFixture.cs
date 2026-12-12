using System;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture]
    public class NoorPlayEpisodeCatalogProviderFixture : CoreTest<NoorPlayEpisodeCatalogProvider>
    {
        private Func<HttpRequest, HttpResponse> _response;

        [SetUp]
        public void Setup()
        {
            _response = Respond;
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => _response(r));
        }

        private static string Card(string id, string number, string duration = "00:44:01")
        {
            return $"<div class='items'><div class='featur-slide'><a href='https://www.noorplay.com/ar/video/{id}/episode'>" +
                   $"<div class='f_show_img'><img alt='حلقة {number}'><div class='season_wrap'><span class='duration'>{duration}</span></div></div></a></div>" +
                   $"<div class='show_content'><h3>حلقة {number}</h3><p>وصف &amp; الحلقة</p></div></div>";
        }

        private static string Page(int season, string cards, bool more)
        {
            return "<html><head><link rel='canonical' href='https://www.noorplay.com/ar/show/238699/test'></head><body>" +
                   $"<div id='myDropdown'><span>الموسم {season}</span><ul><li data-season-id='239167'>الموسم 2</li><li data-season-id='239110'>الموسم 1</li></ul></div>" +
                   $"<div id='tab-1'><div class='slider video-slider'>{cards}</div>" +
                   (more ? "<a id='loadmore-videos' data-page='2'>تحميل المزيد</a>" : "") + "</div><script>var show_id = 238699;</script></body></html>";
        }

        private static HttpResponse Respond(HttpRequest request)
        {
            request.Url.Host.Should().Be("www.noorplay.com");
            var url = request.Url.FullUri;
            var content = url.Contains("page=2")
                ? JsonConvert.SerializeObject(new { html = Card("12", "١٢١"), has_more = false })
                : url.Contains("239110")
                    ? Page(1, Card("10", "١"), false)
                    : Page(2, Card("11", "١٢٠"), true);
            return new HttpResponse(request, new HttpHeader(), content);
        }

        [Test]
        public void should_collect_every_season_and_page_using_stable_video_ids_and_display_numbers()
        {
            var result = Subject.Fetch("noorplay:238699");

            result.Selection.Should().Be("noorplay:238699");
            result.Episodes.Should().HaveCount(3);
            result.Episodes.Should().Contain(e => e.Id == "10" && e.SeasonNumber == 1 && e.EpisodeNumber == 1);
            result.Episodes.Should().Contain(e => e.Id == "11" && e.SeasonNumber == 2 && e.EpisodeNumber == 120);
            result.Episodes.Should().Contain(e => e.Id == "12" && e.SeasonNumber == 2 && e.EpisodeNumber == 121);
            result.Episodes.Should().OnlyContain(e => e.Runtime == 45 && e.Available && e.AirDateUtc == null);
            result.Episodes.Should().OnlyContain(e => e.Overview == "وصف & الحلقة");
        }

        [TestCase("حلقة 120: انتصرنا يا أبي")]
        [TestCase("الحلقة 120 والأخيرة")]
        public void should_read_an_explicit_episode_number_without_discarding_the_title(string title)
        {
            _response = r => new HttpResponse(r, new HttpHeader(), Respond(r).Content.Replace("<h3>حلقة ١٢٠</h3>", $"<h3>{title}</h3>"));

            var result = Subject.Fetch("noorplay:238699");

            result.Episodes.Should().Contain(e => e.Id == "11" && e.EpisodeNumber == 120 && e.Title == title);
        }

        [Test]
        public void should_reject_an_interrupted_page_without_returning_a_partial_catalogue()
        {
            _response = r => r.Url.FullUri.Contains("page=2")
                ? new HttpResponse(r, new HttpHeader(), "unavailable", HttpStatusCode.ServiceUnavailable)
                : Respond(r);

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [TestCase("{\"html\":\"\",\"has_more\":true}")]
        [TestCase("{\"html\":\"\"}")]
        [TestCase("{\"html\":\"\",\"has_more\":\"false\"}")]
        public void should_reject_missing_or_inconsistent_pagination(string json)
        {
            _response = r => r.Url.FullUri.Contains("page=2") ? new HttpResponse(r, new HttpHeader(), json) : Respond(r);

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_repeated_ids_instead_of_guessing_identity_from_titles()
        {
            _response = r => r.Url.FullUri.Contains("page=2")
                ? new HttpResponse(r, new HttpHeader(), JsonConvert.SerializeObject(new { html = Card("11", "121"), has_more = false }))
                : Respond(r);

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_stop_repeated_pagination_without_fetching_hundreds_of_pages()
        {
            var pages = 0;
            _response = r => r.Url.FullUri.Contains("page=")
                ? ++pages < 3
                    ? new HttpResponse(r, new HttpHeader(), JsonConvert.SerializeObject(new { html = Card("11", "120"), has_more = true }))
                    : throw new Exception("Provider failed to stop repeated pagination")
                : Respond(r);

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [TestCase("/ar/video/11/episode", "https://untrusted.example/ar/video/11/episode")]
        [TestCase("var show_id = 238699;", "var show_id = 999;")]
        [TestCase("class='slider video-slider'", "class='slider promo-slider'")]
        public void should_reject_untrusted_links_wrong_show_and_missing_episode_sections(string original, string replacement)
        {
            _response = r => new HttpResponse(r, new HttpHeader(), Page(2, Card("11", "120"), false)
                .Replace(original == "/ar/video/11/episode" ? "https://www.noorplay.com" + original : original, replacement));

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [TestCase("noorplay:238699", 150, 5)]
        [TestCase("noorplay:239422", 26, 1)]
        [Explicit("Fetches Noor Play's public catalogue; run manually")]
        public void should_fetch_the_live_noor_play_catalogue(string selection, int episodes, int seasons)
        {
            UseRealHttp();

            var catalog = Subject.Fetch(selection);

            catalog.Episodes.Should().HaveCount(episodes);
            catalog.Episodes.Select(e => e.SeasonNumber).Distinct().Should().HaveCount(seasons);
            catalog.Episodes.Select(e => e.Id).Distinct().Should().HaveCount(episodes);
            if (selection == "noorplay:238699")
            {
                catalog.Episodes.Should().Contain(e => e.Id == "29651834" && e.SeasonNumber == 5 && e.EpisodeNumber == 150 && e.Runtime == 128);
            }

            TestContext.Progress.WriteLine($"LIVE NOOR PLAY: {selection}, {episodes} episodes, {seasons} seasons, all pagination collected with stable video IDs.");
        }

        [TestCase("Trailer 2024", "00:44:01")]
        [TestCase("حلقة 120", "00:99:01")]
        [TestCase("حلقة 120", "")]
        public void should_reject_unreliable_numbering_or_runtime(string title, string duration)
        {
            _response = r => new HttpResponse(r, new HttpHeader(),
                Page(2, Card("11", "120", duration).Replace("<h3>حلقة 120</h3>", $"<h3>{title}</h3>"), false));

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_a_season_page_that_returns_the_wrong_season()
        {
            _response = r => new HttpResponse(r, new HttpHeader(), Page(2, Card("11", "120"), false));

            Action act = () => Subject.Fetch("noorplay:238699");
            act.Should().Throw<InvalidOperationException>();
        }

        [TestCase("noorplay:")]
        [TestCase("noorplay:0")]
        [TestCase("noorplay:https://example.com")]
        [TestCase("shahid:238699")]
        public void should_reject_invalid_source_identifiers(string selection)
        {
            Action act = () => Subject.Fetch(selection);
            act.Should().Throw<ArgumentException>();
        }
    }
}
