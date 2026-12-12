using System.Collections.Generic;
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
    public class PlatformSeriesSearchProviderFixture : CoreTest<PlatformSeriesSearchProvider>
    {
        [Test]
        public void should_recognize_noor_play_explicit_empty_results()
        {
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), JsonConvert.SerializeObject(new { html = "<div class='search-no-results'><h3>No search result</h3></div>" })));

            Subject.Search("noorplay", new List<string> { "No Such Show" }).Should().BeEmpty();
        }

        [Test]
        public void should_read_only_noor_show_results_and_ignore_episodes_and_external_links()
        {
            var html = "<div id='offers'><a href='https://www.noorplay.com/en/show/238699/name'><img alt='Dirilis Ertugrul'></a>" +
                       "<a href='https://untrusted.example/en/show/999/name'><img alt='Dirilis Ertugrul'></a></div>" +
                       "<div id='episodes_list'><a href='https://www.noorplay.com/en/video/123/name'><img alt='Episode 1'></a></div>";
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.Host == "www.noorplay.com")))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), JsonConvert.SerializeObject(new { html })));

            var results = Subject.Search("noorplay", new List<string> { "Ertugrul" });

            results.Should().ContainSingle(r => r.Selection == "noorplay:238699" && r.Title == "Dirilis Ertugrul");
        }

        [Test]
        public void should_read_prime_tv_results_without_including_films()
        {
            var json = JsonConvert.SerializeObject(new { init = new { preparations = new { body = new { phrase = "The Boys", containers = new[] { new { entities = new[]
            {
                new { entityType = "TV Show", title = "The Boys", releaseYear = "2019", link = new { url = "/detail/0S1FYJ3LY9KTL9C7WFFAGA9F6F" } },
                new { entityType = "Movie", title = "The Boys", releaseYear = "2019", link = new { url = "/detail/0S1FYJ3LY9KTL9C7WFFAGA9F6F" } }
            } } } } } } });
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.Host == "www.primevideo.com")))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), "<script id='dv-web-page-hydration-data'>" + json + "</script>"));

            var results = Subject.Search("primevideo", new List<string> { "The Boys" });

            results.Should().ContainSingle(r => r.Selection == "primevideo:0S1FYJ3LY9KTL9C7WFFAGA9F6F" && r.Year == 2019);
        }
    }
}
