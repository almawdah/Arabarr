using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public interface IHilalPlayEpisodeCatalogProvider
    {
        PlatformEpisodeCatalog Fetch(string selection);
    }

    public class HilalPlayEpisodeCatalogProvider : IHilalPlayEpisodeCatalogProvider
    {
        public const string Prefix = "hilalplay:";
        private const string Host = "https://content.hilalplay.com/";
        private const int PageSize = 50;
        private readonly IHttpClient _httpClient;

        public HilalPlayEpisodeCatalogProvider(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public static bool IsValidSelection(string selection)
        {
            return selection?.StartsWith(Prefix, StringComparison.Ordinal) == true &&
                   Regex.IsMatch(selection[Prefix.Length..], @"\A[a-z0-9][a-z0-9-]{0,127}\z");
        }

        public PlatformEpisodeCatalog Fetch(string selection)
        {
            if (!IsValidSelection(selection))
            {
                throw new ArgumentException("Enter the HilalPlay series code from its detail URL.", nameof(selection));
            }

            var client = new PublicCatalogueRequest(_httpClient);
            var code = selection[Prefix.Length..];
            var show = Read(client, "series/findById", r => r.AddQueryParam("code", code))["data"] as JObject;
            if (show == null || show.Value<string>("code") != code || show.Value<long>("id") <= 0 ||
                show.Value<bool?>("movie") == true || show.Value<int>("seasonCount") is < 1 or > 100)
            {
                throw Incomplete();
            }

            var showId = show.Value<long>("id");
            var seasons = Read(client, "series/seasons", r => r.AddQueryParam("seriesId", showId))["data"] as JArray;
            if (seasons == null || seasons.Count != show.Value<int>("seasonCount") ||
                seasons.Select(s => s.Value<long>("id")).Distinct().Count() != seasons.Count ||
                seasons.Select(s => s.Value<int>("seasonIndex")).Distinct().Count() != seasons.Count)
            {
                throw Incomplete();
            }

            var catalog = new PlatformEpisodeCatalog { Selection = selection, FetchedAt = DateTime.UtcNow };
            foreach (var season in seasons)
            {
                var seasonId = season.Value<long>("id");
                var number = season.Value<int>("seasonIndex");
                if (seasonId <= 0 || number <= 0 || season.Value<long>("seriesId") != showId)
                {
                    throw Incomplete();
                }

                var total = 0;
                for (var offset = 0; offset == 0 || offset < total; offset += PageSize)
                {
                    var page = Read(client, "video/episodesOfSeason", r => r.AddQueryParam("seasonId", seasonId)
                        .AddQueryParam("limit", PageSize).AddQueryParam("offset", offset));
                    var meta = page["meta"];
                    var pageTotal = meta?.Value<int?>("totalCount");
                    if (pageTotal is null or < 1 or > 20000 || (offset > 0 && pageTotal != total) ||
                        page["data"] is not JArray entries || entries.Count != Math.Min(PageSize, pageTotal.Value - offset) ||
                        meta["hasMore"]?.Type != JTokenType.Boolean || meta.Value<bool>("hasMore") != (offset + entries.Count < pageTotal))
                    {
                        throw Incomplete();
                    }

                    total = pageTotal.Value;
                    foreach (var entry in entries)
                    {
                        var id = entry.Value<long>("id");
                        var seconds = entry.Value<int>("duration");
                        if (id <= 0 || seconds <= 0 || entry.Value<string>("videoType") != "EPISODE" ||
                            entry.Value<long>("seriesId") != showId || entry.Value<long>("seasonId") != seasonId ||
                            entry.Value<int>("seasonIndex") != number)
                        {
                            throw Incomplete();
                        }

                        var releaseDate = DateTimeOffset.TryParse(entry.Value<string>("releaseDate"), CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal, out var date) ? date.UtcDateTime : (DateTime?)null;
                        var published = entry.Value<string>("status") == "ACTIVE" && entry.Value<bool?>("webEnableFlag") == true;
                        catalog.Episodes.Add(new PlatformEpisode
                        {
                            Id = id.ToString(CultureInfo.InvariantCulture),
                            SeasonNumber = number,
                            EpisodeNumber = entry.Value<int>("videoIndex"),
                            Runtime = (int)Math.Ceiling(seconds / 60.0),
                            Overview = entry.Value<string>("storyline"),
                            AirDateUtc = releaseDate,
                            Available = published && (releaseDate == null || releaseDate <= catalog.FetchedAt)
                        });
                    }

                    if (catalog.Episodes.Count > 20000)
                    {
                        throw Incomplete();
                    }
                }
            }

            PlatformEpisodeCatalogReconciler.Validate(catalog);
            return catalog;
        }

        internal static IEnumerable<PlatformSeriesCandidate> Search(PublicCatalogueRequest client, string title)
        {
            const int limit = 30;
            var page = Read(client, "series/search", r => r.AddQueryParam("keyword", title)
                .AddQueryParam("offset", 0).AddQueryParam("limit", limit));
            if (page["data"] is not JArray entries || page["meta"]?["hasMore"]?.Type != JTokenType.Boolean ||
                page["meta"].Value<int?>("totalCount") is not int total || total < entries.Count ||
                page["meta"].Value<bool>("hasMore") != (total > entries.Count) ||
                entries.Count != Math.Min(total, limit))
            {
                throw Incomplete();
            }

            foreach (var entry in entries.Where(x => x.Value<int?>("seasonCount") > 0))
            {
                yield return new PlatformSeriesCandidate
                {
                    Selection = Prefix + entry.Value<string>("code"),
                    CanAutoSelect = total == entries.Count,
                    Title = entry.Value<string>("title"),
                    Year = DateTimeOffset.TryParse(entry.Value<string>("productionDate"), CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date) ? date.Year : null
                };
            }
        }

        private static JToken Read(PublicCatalogueRequest client, string path, Func<HttpRequestBuilder, HttpRequestBuilder> query)
        {
            var request = query(new HttpRequestBuilder(Host).Resource(path));
            request.Headers["Accept-Language"] = "en";
            return client.Get(request, "HilalPlay");
        }

        private static InvalidOperationException Incomplete()
        {
            return new InvalidOperationException("HilalPlay returned an incomplete or inconsistent episode catalogue.");
        }
    }
}
