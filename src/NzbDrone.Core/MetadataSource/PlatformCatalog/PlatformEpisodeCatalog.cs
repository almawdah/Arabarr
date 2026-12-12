using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public class PlatformEpisodeCatalog : IEmbeddedDocument
    {
        public string Selection { get; set; }
        public string Country { get; set; }
        public DateTime FetchedAt { get; set; }
        public bool IsStale { get; set; }
        public List<PlatformEpisode> Episodes { get; set; } = new List<PlatformEpisode>();

        public List<Episode> ToEpisodes()
        {
            return Episodes.Select(e =>
            {
                var date = e.AirDateUtc ?? e.FirstSeenAvailableUtc;
                return new Episode
                {
                    ExternalEpisodeId = $"{Selection}:{e.Id}",
                    SeasonNumber = e.SeasonNumber,
                    EpisodeNumber = e.EpisodeNumber,
                    Title = string.IsNullOrWhiteSpace(e.Title) ? $"Episode {e.EpisodeNumber}" : e.Title,
                    Overview = e.Overview,
                    Runtime = e.Runtime,
                    AirDateUtc = date,
                    AirDate = date?.ToString(Episode.AIR_DATE_FORMAT, CultureInfo.InvariantCulture),
                    AirDateIsEstimated = e.AirDateUtc == null && date != null
                };
            }).ToList();
        }
    }

    public class PlatformEpisode
    {
        public string Id { get; set; }
        public int SeasonNumber { get; set; }
        public int EpisodeNumber { get; set; }
        public string Title { get; set; }
        public string Overview { get; set; }
        public int Runtime { get; set; }
        public bool Available { get; set; }
        public DateTime? AirDateUtc { get; set; }
        public DateTime? FirstSeenAvailableUtc { get; set; }
    }

    public static class PlatformEpisodeCatalogReconciler
    {
        public static PlatformEpisodeCatalog Resolve(PlatformEpisodeCatalog remote, PlatformEpisodeCatalog cached)
        {
            if (remote == null)
            {
                if (cached == null)
                {
                    throw new InvalidOperationException("No complete platform episode catalogue is available. Refresh was stopped to protect the library.");
                }

                var fallback = cached.JsonClone();
                fallback.IsStale = true;
                return fallback;
            }

            if (cached?.Selection != remote.Selection)
            {
                cached = null;
            }

            try
            {
                Validate(remote);
                if (cached != null && cached.Country != remote.Country)
                {
                    throw new InvalidOperationException("The platform catalogue region changed.");
                }

                var result = remote.JsonClone();
                var previous = cached?.Episodes.ToDictionary(e => e.Id) ?? new Dictionary<string, PlatformEpisode>();
                foreach (var episode in result.Episodes)
                {
                    previous.TryGetValue(episode.Id, out var oldEpisode);
                    episode.FirstSeenAvailableUtc = oldEpisode?.FirstSeenAvailableUtc ??
                        (episode.Available ? result.FetchedAt : null);
                }

                var ids = result.Episodes.Select(e => e.Id).ToHashSet();
                var retained = previous.Values.Where(e => !ids.Contains(e.Id)).ToList();
                result.Episodes.AddRange(retained);
                result.IsStale = retained.Count > 0;
                Validate(result);
                return result;
            }
            catch (InvalidOperationException) when (cached != null)
            {
                return Resolve(null, cached);
            }
        }

        public static void Validate(PlatformEpisodeCatalog catalog)
        {
            if (string.IsNullOrWhiteSpace(catalog.Selection) || catalog.Episodes == null || catalog.Episodes.Count == 0 ||
                catalog.Episodes.Any(e => string.IsNullOrWhiteSpace(e.Id) || e.SeasonNumber < 0 || e.EpisodeNumber < 1 || e.Runtime <= 0) ||
                catalog.Episodes.GroupBy(e => e.Id).Any(g => g.Count() > 1) ||
                catalog.Episodes.GroupBy(e => (e.SeasonNumber, e.EpisodeNumber)).Any(g => g.Count() > 1))
            {
                throw new InvalidOperationException("The platform returned an empty, ambiguous or invalid episode catalogue.");
            }
        }
    }
}
