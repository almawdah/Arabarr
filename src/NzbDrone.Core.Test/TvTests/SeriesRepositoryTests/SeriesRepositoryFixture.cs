using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.TvTests.SeriesRepositoryTests
{
    [TestFixture]

    public class SeriesRepositoryFixture : DbTest<SeriesRepository, Series>
    {
        [Test]
        public void should_lazyload_quality_profile()
        {
            var profile = new QualityProfile
                {
                    Items = Qualities.QualityFixture.GetDefaultQualities(Quality.Bluray1080p, Quality.DVD, Quality.HDTV720p),

                    Cutoff = Quality.Bluray1080p.Id,
                    Name = "TestProfile"
                };

            Mocker.Resolve<QualityProfileRepository>().Insert(profile);

            var series = Builder<Series>.CreateNew().BuildNew();
            series.QualityProfileId = profile.Id;

            Subject.Insert(series);

            StoredModel.QualityProfile.Should().NotBeNull();
        }

        [Test]
        public void should_persist_a_unique_metadata_alias_across_series_updates()
        {
            const string key = "fatihsultanconquests";
            var series = Builder<Series>.CreateNew().BuildNew();
            Subject.Insert(series);
            Subject.FindByMetadataAlias(key, 0).Should().BeNull();

            series.SeriesType = SeriesTypes.Standard;
            series.MetadataAliases = new Dictionary<string, string> { [key] = "Fatih: Sultan Of Conquests" };
            Subject.Update(series);

            Subject.FindByMetadataAlias(key, 0).MetadataAliases[key].Should().Be("Fatih: Sultan Of Conquests");
            Subject.FindByMetadataAlias("fatihsultan", 0).Should().BeNull();

            series.MetadataAliases.Clear();
            Subject.Update(series);
            Subject.FindByMetadataAlias(key, 0).Should().BeNull();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_decline_aliases_shared_by_two_series_or_shadowed_by_a_main_title(bool canonicalTitleCollision)
        {
            const string key = "fatihsultanconquests";
            var series = Builder<Series>.CreateListOfSize(2).BuildList();
            series[0].Id = series[1].Id = 0;
            series[0].SeriesType = series[1].SeriesType = SeriesTypes.Standard;
            series[0].Year = 2024;
            series[1].Year = 2013;
            series[0].MetadataAliases = new Dictionary<string, string> { [key] = "Fatih: Sultan Of Conquests" };

            if (canonicalTitleCollision)
            {
                series[1].CleanTitle = key;
            }
            else
            {
                series[1].MetadataAliases = series[0].MetadataAliases;
            }

            Subject.InsertMany(series);
            Subject.FindByMetadataAlias(key, 0).Should().BeNull();
            Subject.FindByMetadataAlias(key, 2024).Id.Should().Be(series[0].Id);
        }

        private void GivenSeries()
        {
            var series = Builder<Series>.CreateListOfSize(2)
                .All()
                .With(a => a.Id = 0)
                .TheFirst(1)
                .With(x => x.CleanTitle = "crown")
                .TheNext(1)
                .With(x => x.CleanTitle = "crownextralong")
                .BuildList();

            Subject.InsertMany(series);
        }

        [TestCase("crow")]
        [TestCase("rownc")]
        public void should_find_no_inexact_matches(string cleanTitle)
        {
            GivenSeries();

            var found = Subject.FindByTitleInexact(cleanTitle);
            found.Should().BeEmpty();
        }

        [TestCase("crowna")]
        [TestCase("acrown")]
        [TestCase("acrowna")]
        public void should_find_one_inexact_match(string cleanTitle)
        {
            GivenSeries();

            var found = Subject.FindByTitleInexact(cleanTitle);
            found.Should().HaveCount(1);
            found.First().CleanTitle.Should().Be("crown");
        }

        [TestCase("crownextralong")]
        [TestCase("crownextralonga")]
        [TestCase("acrownextralong")]
        [TestCase("acrownextralonga")]
        public void should_find_two_inexact_matches(string cleanTitle)
        {
            GivenSeries();

            var found = Subject.FindByTitleInexact(cleanTitle);
            found.Should().HaveCount(2);
            found.Select(x => x.CleanTitle).Should().BeEquivalentTo(new[] { "crown", "crownextralong" });
        }
    }
}
