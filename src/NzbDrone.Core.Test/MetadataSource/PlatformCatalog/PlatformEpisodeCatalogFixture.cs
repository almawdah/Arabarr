using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.PlatformCatalog;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture]
    public class PlatformEpisodeCatalogFixture
    {
        private static PlatformEpisode Episode(string id, int number)
        {
            return new PlatformEpisode
            {
                Id = id,
                SeasonNumber = 1,
                EpisodeNumber = number,
                Runtime = 45,
                Available = true
            };
        }

        private static PlatformEpisodeCatalog Catalog(params PlatformEpisode[] episodes)
        {
            return new PlatformEpisodeCatalog
            {
                Selection = "shahid:891580",
                Country = "BHR",
                Episodes = episodes.ToList(),
                FetchedAt = new DateTime(2026, 11, 4, 12, 0, 0, DateTimeKind.Utc)
            };
        }

        [Test]
        public void should_create_real_platform_episodes_without_reusing_tvdb_ids()
        {
            var catalog = Catalog(Episode("893478", 1), Episode("893129", 2), Episode("893130", 3));

            var episodes = PlatformEpisodeCatalogReconciler.Resolve(catalog, null).ToEpisodes();

            episodes.Should().HaveCount(3);
            episodes.Select(e => e.EpisodeNumber).Should().Equal(1, 2, 3);
            episodes.Select(e => e.ExternalEpisodeId).Should().Equal("shahid:891580:893478", "shahid:891580:893129", "shahid:891580:893130");
            episodes.Should().OnlyContain(e => e.TvdbId == 0 && e.Runtime == 45);
        }

        [Test]
        public void should_retain_missing_episodes_when_a_complete_catalogue_shrinks()
        {
            var cached = Catalog(Episode("893478", 1), Episode("893129", 2));
            var remote = Catalog(Episode("893478", 1));

            var result = PlatformEpisodeCatalogReconciler.Resolve(remote, cached);

            result.Episodes.Select(e => e.Id).Should().BeEquivalentTo("893478", "893129");
        }

        [Test]
        public void should_keep_the_last_catalogue_on_an_unavailable_source()
        {
            var cached = Catalog(Episode("893478", 1), Episode("893129", 2));

            var result = PlatformEpisodeCatalogReconciler.Resolve(null, cached);

            result.Episodes.Select(e => e.Id).Should().Equal("893478", "893129");
            result.IsStale.Should().BeTrue();
        }

        [Test]
        public void should_not_reuse_another_selection_cache()
        {
            var cached = Catalog(Episode("893478", 1));
            var remote = Catalog(Episode("1", 1));
            remote.Selection = "shahid:123";

            var result = PlatformEpisodeCatalogReconciler.Resolve(remote, cached);

            result.Episodes.Select(e => e.Id).Should().Equal("1");
            result.Selection.Should().Be("shahid:123");
        }

        [Test]
        public void should_reject_duplicate_source_identities()
        {
            var remote = Catalog(Episode("893478", 1), Episode("893478", 2));

            Action act = () => PlatformEpisodeCatalogReconciler.Resolve(remote, null);

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_keep_cached_numbers_when_retained_episodes_collide_with_new_numbers()
        {
            var cached = Catalog(Episode("893478", 1), Episode("893129", 2));
            var remote = Catalog(Episode("893478", 2));

            var result = PlatformEpisodeCatalogReconciler.Resolve(remote, cached);

            result.Episodes.Single(e => e.Id == "893478").EpisodeNumber.Should().Be(1);
            result.Episodes.Single(e => e.Id == "893129").EpisodeNumber.Should().Be(2);
            result.IsStale.Should().BeTrue();
        }

        [Test]
        public void should_preserve_the_first_observed_availability_across_refreshes()
        {
            var cached = Catalog(Episode("893478", 1));
            var first = PlatformEpisodeCatalogReconciler.Resolve(cached, null);
            var remote = Catalog(Episode("893478", 2));
            remote.FetchedAt = cached.FetchedAt.AddDays(3);

            var result = PlatformEpisodeCatalogReconciler.Resolve(remote, first).ToEpisodes().Single();

            result.AirDateUtc.Should().Be(cached.FetchedAt);
            result.AirDateIsEstimated.Should().BeTrue();
            result.EpisodeNumber.Should().Be(2);
        }

        [Test]
        public void should_not_invent_an_airdate_for_an_unavailable_episode()
        {
            var episode = Episode("893478", 1);
            episode.Available = false;

            var result = PlatformEpisodeCatalogReconciler.Resolve(Catalog(episode), null).ToEpisodes().Single();

            result.AirDateUtc.Should().BeNull();
        }

        [Test]
        public void should_fail_closed_when_there_is_no_remote_or_cached_catalogue()
        {
            Action act = () => PlatformEpisodeCatalogReconciler.Resolve(null, null);

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
