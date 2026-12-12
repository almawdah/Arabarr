using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture("shahid:891580")]
    [TestFixture("noorplay:238699")]
    [TestFixture("primevideo:0S1FYJ3LY9KTL9C7WFFAGA9F6F")]
    public class PlatformEpisodePersistenceFixture : DbTest
    {
        private Series _series;
        private IEpisodeService _episodes;
        private readonly string _selection;

        public PlatformEpisodePersistenceFixture(string selection)
        {
            _selection = selection;
        }

        [SetUp]
        public void Setup()
        {
            _series = Builder<Series>.CreateNew()
                .With(s => s.SeasonType = _selection)
                .With(s => s.Monitored = true)
                .With(s => s.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } })
                .With(s => s.AddOptions = new AddSeriesOptions())
                .BuildNew();
            Db.Insert(_series);
            Mocker.SetConstant<IEpisodeRepository>(Mocker.Resolve<EpisodeRepository>());
            _episodes = Mocker.Resolve<EpisodeService>();
            Mocker.SetConstant(_episodes);
        }

        private PlatformEpisodeCatalog Catalog(int number = 2)
        {
            return new PlatformEpisodeCatalog
            {
                Selection = _selection,
                Country = "BHR",
                FetchedAt = DateTime.UtcNow.AddDays(-1),
                Episodes = new List<PlatformEpisode>
                {
                    new PlatformEpisode { Id = "893478", SeasonNumber = 1, EpisodeNumber = 1, Runtime = 45, Available = true },
                    new PlatformEpisode { Id = "893129", SeasonNumber = 1, EpisodeNumber = number, Runtime = 45, Available = true }
                }
            };
        }

        private void Refresh(PlatformEpisodeCatalog catalog)
        {
            Mocker.Resolve<RefreshEpisodeService>().RefreshEpisodeInfo(_series, catalog.ToEpisodes());
        }

        [Test]
        public void should_preserve_native_episode_identity_monitoring_and_file_links_when_renumbered()
        {
            Refresh(PlatformEpisodeCatalogReconciler.Resolve(Catalog(), null));
            var original = _episodes.GetEpisodeBySeries(_series.Id).Single(e => e.EpisodeNumber == 2);
            var file = Db.Insert(new EpisodeFile { SeriesId = _series.Id, RelativePath = "The.Pit.S01E02.mkv", Quality = new QualityModel(Quality.WEBDL1080p), Languages = new List<Language> { Language.Arabic } });
            original.EpisodeFileId = file.Id;
            var history = Db.Insert(new EpisodeHistory { EpisodeId = original.Id, SeriesId = _series.Id, EventType = EpisodeHistoryEventType.Grabbed, SourceTitle = "The.Pit.S01E02", Date = DateTime.UtcNow, Quality = new QualityModel(Quality.WEBDL1080p), Languages = new List<Language> { Language.Arabic } });
            original.LastSearchTime = DateTime.UtcNow.AddHours(-2);
            _episodes.UpdateEpisode(original);
            _episodes.SetEpisodeMonitored(original.Id, false);

            Refresh(PlatformEpisodeCatalogReconciler.Resolve(Catalog(3), Catalog()));

            var updated = _episodes.GetEpisode(original.Id);
            updated.EpisodeNumber.Should().Be(3);
            updated.ExternalEpisodeId.Should().Be(_selection + ":893129");
            updated.Monitored.Should().BeFalse();
            updated.EpisodeFileId.Should().Be(file.Id);
            Mocker.Resolve<HistoryRepository>().Get(history.Id).EpisodeId.Should().Be(original.Id);
            updated.LastSearchTime.Should().BeCloseTo(original.LastSearchTime.Value, TimeSpan.FromSeconds(1));
            _episodes.GetEpisodeBySeries(_series.Id).Should().HaveCount(2);
            _episodes.FindEpisode(_series.Id, 1, 3).Id.Should().Be(original.Id);
        }

        [Test]
        public void should_keep_episode_rows_when_remote_data_disappears()
        {
            var cached = PlatformEpisodeCatalogReconciler.Resolve(Catalog(), null);
            Refresh(cached);
            var before = _episodes.GetEpisodeBySeries(_series.Id);
            var remote = Catalog();
            remote.Episodes.RemoveAt(1);

            Refresh(PlatformEpisodeCatalogReconciler.Resolve(remote, cached));
            Refresh(PlatformEpisodeCatalogReconciler.Resolve(null, cached));

            _episodes.GetEpisodeBySeries(_series.Id).Select(e => e.Id).Should().BeEquivalentTo(before.Select(e => e.Id));
        }

        [Test]
        public void should_persist_the_catalogue_across_database_reads()
        {
            _series.ExternalEpisodeCatalog = PlatformEpisodeCatalogReconciler.Resolve(Catalog(), null);
            Mocker.Resolve<SeriesRepository>().Update(_series);

            var reloaded = Mocker.Resolve<SeriesRepository>().Get(_series.Id);

            reloaded.ExternalEpisodeCatalog.Episodes.Should().HaveCount(2);
            reloaded.ExternalEpisodeCatalog.Selection.Should().Be(_selection);
            Refresh(reloaded.ExternalEpisodeCatalog);
            _episodes.GetEpisodeBySeries(_series.Id).Should().HaveCount(2);
        }

        [Test]
        public void should_leave_default_tvdb_refresh_behaviour_intact()
        {
            _series.SeasonType = SeasonType.Official;
            RefreshEpisodeService refresh = Mocker.Resolve<RefreshEpisodeService>();
            refresh.RefreshEpisodeInfo(_series, new[] { new Episode { TvdbId = 101, SeasonNumber = 1, EpisodeNumber = 1, Title = "Original" } });
            var original = _episodes.FindEpisode(_series.Id, 1, 1);
            _episodes.SetEpisodeMonitored(original.Id, false);

            refresh.RefreshEpisodeInfo(_series, new[] { new Episode { TvdbId = 101, SeasonNumber = 1, EpisodeNumber = 1, Title = "Updated" } });

            var updated = _episodes.FindEpisode(_series.Id, 1, 1);
            updated.Id.Should().Be(original.Id);
            updated.Title.Should().Be("Updated");
            updated.Monitored.Should().BeFalse();
            updated.ExternalEpisodeId.Should().BeNull();
        }

        [Test]
        public void should_use_native_missing_queries_and_native_manual_monitoring()
        {
            Refresh(PlatformEpisodeCatalogReconciler.Resolve(Catalog(), null));
            var paging = new PagingSpec<Episode> { Page = 1, PageSize = 10, SortKey = "AirDate", SortDirection = SortDirection.Ascending };
            paging.FilterExpressions.Add(e => e.Monitored == true && e.Series.Monitored == true);

            _episodes.EpisodesWithoutFiles(paging, false).Records.Should().HaveCount(2);
            var first = _episodes.FindEpisode(_series.Id, 1, 1);
            _episodes.SetEpisodeMonitored(first.Id, false);

            _episodes.EpisodesWithoutFiles(paging, false).Records.Should().ContainSingle(e => e.EpisodeNumber == 2);
        }

        [Test]
        public void should_not_invent_broadcast_dates_for_unavailable_platform_episodes()
        {
            _series.Status = SeriesStatusType.Ended;
            _series.FirstAired = DateTime.UtcNow.AddYears(-5);
            var catalog = Catalog();
            catalog.Episodes.ForEach(e => e.Available = false);

            Refresh(PlatformEpisodeCatalogReconciler.Resolve(catalog, null));

            _episodes.GetEpisodeBySeries(_series.Id).Should().OnlyContain(e => e.AirDateUtc == null && e.AirDate == null);
        }

        [Test]
        public void should_preserve_observed_availability_timestamps_through_native_refresh()
        {
            var catalog = Catalog();
            var observed = catalog.FetchedAt;

            Refresh(PlatformEpisodeCatalogReconciler.Resolve(catalog, null));

            _episodes.GetEpisodeBySeries(_series.Id).Should().OnlyContain(e => e.AirDateUtc == observed && e.AirDateIsEstimated);
        }

        [Test]
        [Explicit("Fetches the public Shahid catalogue and SkyHook; run manually for the proof of concept")]
        public void should_import_the_live_split_pit_catalogue_into_native_episode_records()
        {
            UseRealHttp();
            Mocker.SetConstant<IShahidEpisodeCatalogProvider>(Mocker.Resolve<ShahidEpisodeCatalogProvider>());
            var proxy = Mocker.Resolve<SkyHookProxy>();
            var official = proxy.GetSeriesInfo(335574, Language.English, SeasonType.Official);
            var platform = proxy.GetSeriesInfo(335574, Language.English, "shahid:891580");
            var id = _series.Id;
            var path = _series.Path;
            _series = platform.Item1;
            _series.Id = id;
            _series.Path = path;
            _series.AddOptions = new AddSeriesOptions();
            Mocker.Resolve<SeriesRepository>().Update(_series);

            Refresh(_series.ExternalEpisodeCatalog);

            var stored = _episodes.GetEpisodeBySeries(id);
            stored.Count.Should().BeGreaterThan(official.Item2.Count);
            stored.Count.Should().Be(_series.ExternalEpisodeCatalog.Episodes.Count);
            stored.Should().OnlyContain(e => e.Id > 0 && e.TvdbId == 0 && e.ExternalEpisodeId.StartsWith("shahid:891580:"));
            stored.Select(e => e.ExternalEpisodeId).Distinct().Count().Should().Be(stored.Count);
            var first = stored.First();
            _episodes.SetEpisodeMonitored(first.Id, false);
            var file = Db.Insert(new EpisodeFile { SeriesId = id, RelativePath = "The.Pit.S01E01.mkv", Quality = new QualityModel(Quality.WEBDL1080p), Languages = new List<Language> { Language.Arabic } });
            first.EpisodeFileId = file.Id;
            first.Monitored = false;
            _episodes.UpdateEpisode(first);
            var persisted = Mocker.Resolve<SeriesRepository>().Get(id).ExternalEpisodeCatalog;
            Refresh(PlatformEpisodeCatalogReconciler.Resolve(null, persisted));
            _episodes.GetEpisode(first.Id).EpisodeFileId.Should().Be(file.Id);
            _episodes.GetEpisode(first.Id).Monitored.Should().BeFalse();
            _episodes.GetEpisodeBySeries(id).Should().HaveCount(stored.Count);

            TestContext.Progress.WriteLine($"LIVE PROOF: TVDB={official.Item2.Count}; Shahid={stored.Count}; seasons={_series.Seasons.Count}; stable IDs, manual monitoring and file association survived cached refresh.");
        }
    }
}
