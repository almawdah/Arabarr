using System;
using System.Collections.Generic;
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
    public class NewPlatformCatalogueFixture : CoreTest
    {
        [TestCase("hilalplay:the-circle", 61, 1)]
        [TestCase("hilalplay:the-shadow-team", 193, 7)]
        [TestCase("starzplay:702417960125", 114, 1)]
        [TestCase("starzplay:679056424109", 24, 3)]
        [Explicit("Reads public catalogue metadata for known platform series")]
        public void should_fetch_complete_live_catalogues(string selection, int minimumEpisodes, int minimumSeasons)
        {
            UseRealHttp();

            var catalog = Fetch(selection);

            catalog.Episodes.Count.Should().BeGreaterThanOrEqualTo(minimumEpisodes);
            catalog.Episodes.Select(e => e.SeasonNumber).Distinct().Count().Should().BeGreaterThanOrEqualTo(minimumSeasons);
            catalog.Episodes.Select(e => e.Id).Should().OnlyHaveUniqueItems();
            catalog.Episodes.Should().OnlyContain(e => e.Available && e.Runtime > 0);
            TestContext.Progress.WriteLine($"{selection}: {catalog.Episodes.Count} episodes across {catalog.Episodes.Select(e => e.SeasonNumber).Distinct().Count()} seasons.");
        }

        [TestCase("hilalplay", "The Circle", "hilalplay:the-circle")]
        [TestCase("starzplay", "Bahar", "starzplay:702417960125")]
        [Explicit("Searches public catalogue metadata")]
        public void should_find_real_series_by_title(string platform, string title, string selection)
        {
            UseRealHttp();
            var matches = Mocker.Resolve<PlatformSeriesSearchProvider>().Search(platform, new List<string> { title });
            matches.Should().Contain(c => c.Selection == selection && c.Title == title);
        }

        [TestCase("hilalplay:the-circle")]
        [TestCase("starzplay:702417960125")]
        public void should_reject_short_final_page(string selection)
        {
            var hilal = selection.StartsWith("hilalplay:", StringComparison.Ordinal);
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r =>
                {
                    r.Url.Host.Should().Be(hilal ? "content.hilalplay.com" : "static-api.aws.playco.com");
                    r.AllowAutoRedirect.Should().BeFalse();
                    var url = r.Url.FullUri;
                    var body = url.Contains("findById") ? """{"data":{"id":169,"code":"the-circle","seasonCount":1}}""" :
                          url.Contains("series/seasons") ? """{"data":[{"id":295,"seriesId":169,"seasonIndex":1}]}""" :
                          url.EndsWith("/seasons", StringComparison.Ordinal) ? """{"titles":[{"tvSeasonNumber":1,"numberEpisodes":51}],"totalEpisodes":51}""" :
                          url.Contains("offset=50") ? """{"data":[],"meta":{"totalCount":51,"hasMore":false}}""" :
                          url.Contains("start=51") ? "[]" :
                          hilal ? JsonConvert.SerializeObject(new
                          {
                              data = Enumerable.Range(1, 50).Select(n => new
                              {
                                  id = 4000 + n, seriesId = 169, seasonId = 295, seasonIndex = 1, videoIndex = n, videoType = "EPISODE", duration = 2701
                              }),
                              meta = new { totalCount = 51, hasMore = true }
                          }) :
                          JsonConvert.SerializeObject(Enumerable.Range(1, 50).Select(n => new
                          {
                              id = 4000 + n, duration = 2701, synopsis = new { @short = "Episode description" },
                              programInfo = new { type = 3, seriesId = "702417960125", seasonNumber = 1, episodeNumber = n, seasonsCount = 1 }
                          }));
                    return new HttpResponse(r, new HttpHeader(), body, HttpStatusCode.OK);
                });

            Action fetch = () => Fetch(selection);
            fetch.Should().Throw<InvalidOperationException>().WithMessage("*incomplete or inconsistent*");
            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.Is<HttpRequest>(r =>
                r.Url.FullUri.Contains(hilal ? "offset=50" : "start=51"))), Times.Once());
        }

        private PlatformEpisodeCatalog Fetch(string selection)
        {
            return selection.StartsWith("hilalplay:", StringComparison.Ordinal)
                ? Mocker.Resolve<HilalPlayEpisodeCatalogProvider>().Fetch(selection)
                : Mocker.Resolve<StarzPlayEpisodeCatalogProvider>().Fetch(selection);
        }
    }
}
