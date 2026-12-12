using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NUnit.Framework;
using NzbDrone.Common.Cloud;
using NzbDrone.Common.Http;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.MetadataSource.SkyHook.Resource;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture("shahid:891580")]
    [TestFixture("noorplay:238699")]
    [TestFixture("primevideo:0S1FYJ3LY9KTL9C7WFFAGA9F6F")]
    public class PlatformSkyHookBridgeFixture : CoreTest<SkyHookProxy>
    {
        private PlatformEpisodeCatalog _catalog;
        private Series _stored;
        private readonly string _selection;

        public PlatformSkyHookBridgeFixture(string selection)
        {
            _selection = selection;
        }

        [SetUp]
        public void Setup()
        {
            _catalog = new PlatformEpisodeCatalog
            {
                Selection = _selection,
                Country = "BHR",
                FetchedAt = DateTime.UtcNow,
                Episodes = new List<PlatformEpisode>
                {
                    new PlatformEpisode { Id = "1", SeasonNumber = 1, EpisodeNumber = 1, Runtime = 45, Available = true },
                    new PlatformEpisode { Id = "2", SeasonNumber = 1, EpisodeNumber = 2, Runtime = 45, Available = true },
                    new PlatformEpisode { Id = "3", SeasonNumber = 1, EpisodeNumber = 3, Runtime = 45, Available = true }
                }
            };
            _stored = new Series();
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByTvdbId(335574)).Returns(() => _stored);
            Mocker.SetConstant<ISonarrCloudRequestBuilder>(new SonarrCloudRequestBuilder());
            Mocker.GetMock<IShahidEpisodeCatalogProvider>().Setup(p => p.Fetch("shahid:891580")).Returns(() => _catalog);
            Mocker.GetMock<INoorPlayEpisodeCatalogProvider>().Setup(p => p.Fetch("noorplay:238699")).Returns(() => _catalog);
            Mocker.GetMock<IPrimeVideoEpisodeCatalogProvider>().Setup(p => p.Fetch("primevideo:0S1FYJ3LY9KTL9C7WFFAGA9F6F")).Returns(() => _catalog);
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get<ShowResource>(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(request =>
                {
                    request.Url.FullUri.Should().Contain("/335574/official");
                    var show = new ShowResource
                    {
                        TvdbId = 335574,
                        Title = "The Pit",
                        Overview = "TVDB overview",
                        Slug = "the-pit",
                        Status = "ended",
                        OriginalLanguage = "tur",
                        AlternativeTitles =
                        [
                            new AlternativeTitleResource { Title = "Çukur: The Pit" },
                            new AlternativeTitleResource { Title = "Cukur The Pit" },
                            new AlternativeTitleResource { Title = " " }
                        ],
                        Seasons = new List<SeasonResource> { new SeasonResource { SeasonNumber = 1 }, new SeasonResource { SeasonNumber = 2 } },
                        Episodes = new List<EpisodeResource> { new EpisodeResource { TvdbId = 123, SeasonNumber = 1, EpisodeNumber = 1 } }
                    };
                    return new HttpResponse<ShowResource>(new HttpResponse(request, new HttpHeader(), JsonConvert.SerializeObject(show)));
                });
        }

        [Test]
        public void should_keep_tvdb_series_metadata_and_replace_only_the_episode_catalogue()
        {
            var result = Subject.GetSeriesInfo(335574, Language.English, _selection);

            result.Item1.Title.Should().Be("The Pit");
            result.Item1.Overview.Should().Be("TVDB overview");
            result.Item1.TvdbId.Should().Be(335574);
            result.Item1.MetadataAliases.Should().ContainSingle().Which.Value.Should().Be("Çukur: The Pit");
            result.Item1.Seasons.Select(s => s.SeasonNumber).Should().Equal(1);
            result.Item2.Should().HaveCount(3);
            result.Item2.Should().OnlyContain(e => e.TvdbId == 0 && e.ExternalEpisodeId != null);
        }

        [Test]
        public void should_leave_tvdb_episode_metadata_unchanged_for_the_default_order()
        {
            var result = Subject.GetSeriesInfo(335574, Language.English, SeasonType.Official);

            result.Item2.Should().ContainSingle(e => e.TvdbId == 123 && e.ExternalEpisodeId == null);
            result.Item1.ExternalEpisodeCatalog.Should().BeNull();
            result.Item1.MetadataAliases.Should().ContainSingle().Which.Value.Should().Be("Çukur: The Pit");
        }

        [Test]
        public void should_keep_the_persisted_catalogue_when_the_platform_fails()
        {
            _stored.ExternalEpisodeCatalog = PlatformEpisodeCatalogReconciler.Resolve(_catalog, null);
            Mocker.GetMock<IShahidEpisodeCatalogProvider>().Setup(p => p.Fetch("shahid:891580")).Throws(new InvalidOperationException("offline"));
            Mocker.GetMock<INoorPlayEpisodeCatalogProvider>().Setup(p => p.Fetch("noorplay:238699")).Throws(new InvalidOperationException("offline"));
            Mocker.GetMock<IPrimeVideoEpisodeCatalogProvider>().Setup(p => p.Fetch("primevideo:0S1FYJ3LY9KTL9C7WFFAGA9F6F")).Throws(new InvalidOperationException("offline"));

            var result = Subject.GetSeriesInfo(335574, Language.English, _selection);

            result.Item2.Should().HaveCount(3);
            result.Item1.ExternalEpisodeCatalog.IsStale.Should().BeTrue();
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_stop_refresh_when_the_first_platform_fetch_fails()
        {
            Mocker.GetMock<IShahidEpisodeCatalogProvider>().Setup(p => p.Fetch("shahid:891580")).Throws(new InvalidOperationException("offline"));
            Mocker.GetMock<INoorPlayEpisodeCatalogProvider>().Setup(p => p.Fetch("noorplay:238699")).Throws(new InvalidOperationException("offline"));
            Mocker.GetMock<IPrimeVideoEpisodeCatalogProvider>().Setup(p => p.Fetch("primevideo:0S1FYJ3LY9KTL9C7WFFAGA9F6F")).Throws(new InvalidOperationException("offline"));

            Action act = () => Subject.GetSeriesInfo(335574, Language.English, _selection);

            act.Should().Throw<InvalidOperationException>();
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
