using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture]
    public class PlatformSeriesDiscoveryFixture : CoreTest<PlatformSeriesDiscoveryService>
    {
        private List<PlatformSeriesCandidate> _candidates;

        [SetUp]
        public void Setup()
        {
            _candidates = new List<PlatformSeriesCandidate>();
            Mocker.GetMock<ISearchForNewSeries>().Setup(s => s.SearchForNewSeries("tvdb:288984", Language.English)).Returns(new List<Series>
            {
                new Series { TvdbId = 288984, Title = "Resurrection: Ertugrul", OriginalTitle = "Diriliş Ertuğrul", Year = 2014 }
            });
            Mocker.GetMock<IPlatformSeriesSearchProvider>().Setup(s => s.Search("noorplay", It.Is<List<string>>(t => t.Contains("Diriliş Ertuğrul"))))
                .Returns(() => _candidates);
        }

        [Test]
        public void should_discover_shahid_using_the_exact_arabic_alias_even_after_another_alias_of_the_same_id()
        {
            var series = new Series { TvdbId = 452840, Title = "Far Away", OriginalTitle = "Uzak Şehir", Year = 2024 };
            series.Translations.Add(new SeriesTranslation { Language = Language.Arabic, Title = "المدينة البعيدة" });
            Mocker.GetMock<ISearchForNewSeries>().Setup(s => s.SearchForNewSeries("tvdb:452840", Language.English))
                .Returns(new List<Series> { series });
            Mocker.GetMock<IPlatformSeriesSearchProvider>().Setup(s => s.Search("shahid", It.Is<List<string>>(t => t.Contains("المدينة البعيدة"))))
                .Returns(new List<PlatformSeriesCandidate>
                {
                    new PlatformSeriesCandidate { Selection = "shahid:49922793787969", Title = "Al Madeena Al Ba'eeda", Year = 2024 },
                    new PlatformSeriesCandidate { Selection = "shahid:49922793787969", Title = "المدينة البعيدة", Year = 2024 }
                });

            var result = Subject.Discover(452840, "shahid");

            result.Status.Should().Be("matched");
            result.SelectedSelection.Should().Be("shahid:49922793787969");
            result.Candidates.Should().ContainSingle();
        }

        [Test]
        public void should_fill_a_unique_exact_original_title_match_across_diacritics()
        {
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:238699", Title = "Dirilis Ertugrul" });

            var result = Subject.Discover(288984, "noorplay");

            result.SelectedSelection.Should().Be("noorplay:238699");
            result.Status.Should().Be("matched");
        }

        [Test]
        public void should_require_a_choice_for_distinct_matching_editions()
        {
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:238699", Title = "Dirilis Ertugrul" });
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:999999", Title = "Dirilis Ertugrul" });

            var result = Subject.Discover(288984, "noorplay");

            result.SelectedSelection.Should().BeNull();
            result.Status.Should().Be("choose");
            result.Candidates.Should().HaveCount(2);
        }

        [Test]
        public void should_check_all_results_for_ambiguity_before_limiting_the_display()
        {
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:238699", Title = "Dirilis Ertugrul" });
            for (var i = 1; i < 50; i++)
            {
                _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:" + i, Title = "Unrelated " + i });
            }

            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:999999", Title = "Dirilis Ertugrul" });

            var result = Subject.Discover(288984, "noorplay");

            result.SelectedSelection.Should().BeNull();
            result.Status.Should().Be("choose");
            result.Candidates.Should().Contain(c => c.Selection == "noorplay:238699");
            result.Candidates.Should().Contain(c => c.Selection == "noorplay:999999");
        }

        [TestCase("Dirilis Ertugrul", 2024)]
        [TestCase("Ertugrul Documentary", 2014)]
        public void should_not_guess_from_a_different_year_or_merely_similar_title(string title, int year)
        {
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:238699", Title = title, Year = year });

            Subject.Discover(288984, "noorplay").SelectedSelection.Should().BeNull();
        }

        [Test]
        public void should_distinguish_an_empty_search_from_an_unavailable_service()
        {
            Subject.Discover(288984, "noorplay").Status.Should().Be("notFound");
            Mocker.GetMock<IPlatformSeriesSearchProvider>().Setup(s => s.Search(It.IsAny<string>(), It.IsAny<List<string>>())).Throws(new InvalidOperationException());

            Subject.Discover(288984, "noorplay").Status.Should().Be("unavailable");
        }

        [Test]
        public void should_deduplicate_the_same_id_found_via_multiple_aliases()
        {
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:238699", Title = "Dirilis Ertugrul" });
            _candidates.Add(new PlatformSeriesCandidate { Selection = "noorplay:238699", Title = "Dirilis Ertugrul" });

            Subject.Discover(288984, "noorplay").Candidates.Should().ContainSingle();
        }

        [TestCase(288984, "noorplay", "noorplay:238699")]
        [TestCase(455800, "primevideo", "primevideo:0TCNXRHCBYDPA4KMPAVPR16ZEM")]
        [Explicit("Resolves trusted TVDB metadata and searches the public platform")]
        public void should_discover_the_live_platform_series(int tvdbId, string platform, string selection)
        {
            UseRealHttp();
            Mocker.SetConstant<ISearchForNewSeries>(Mocker.Resolve<SkyHookProxy>());
            Mocker.SetConstant<IPlatformSeriesSearchProvider>(Mocker.Resolve<PlatformSeriesSearchProvider>());

            var result = Subject.Discover(tvdbId, platform);

            result.Status.Should().Be("matched");
            result.SelectedSelection.Should().Be(selection);
            TestContext.Progress.WriteLine($"LIVE DISCOVERY: TVDB {tvdbId} -> {result.SelectedSelection}; no manual platform ID supplied.");
        }
    }
}
