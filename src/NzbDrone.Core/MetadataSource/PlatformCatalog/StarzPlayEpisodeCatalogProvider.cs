using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public interface IStarzPlayEpisodeCatalogProvider
    {
        PlatformEpisodeCatalog Fetch(string selection);
    }

    public class StarzPlayEpisodeCatalogProvider : IStarzPlayEpisodeCatalogProvider
    {
        public const string Prefix = "starzplay:";
        // Public catalogue locale for the Bahrain deployment. No playback or session headers are used.
        private const string Country = "BH";
        private const int PageSize = 50;
        private readonly IHttpClient _httpClient;

        public StarzPlayEpisodeCatalogProvider(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public static bool IsValidSelection(string selection)
        {
            return selection?.StartsWith(Prefix, StringComparison.Ordinal) == true &&
                   long.TryParse(selection.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
                   id > 0 && selection[Prefix.Length..] == id.ToString(CultureInfo.InvariantCulture);
        }

        public PlatformEpisodeCatalog Fetch(string selection)
        {
            if (!IsValidSelection(selection))
            {
                throw new ArgumentException("Enter the numeric STARZPLAY series ID from its URL.", nameof(selection));
            }

            var id = selection[Prefix.Length..];
            var client = new PublicCatalogueRequest(_httpClient);
            var root = $"https://static-api.aws.playco.com/api/v1.1/mediaCatalog/titles/series/{id}/";
            var data = Read(client, new HttpRequestBuilder(root).Resource("seasons"));
            var total = data.Value<int?>("totalEpisodes");
            if (total is null or < 1 or > 20000 || data["titles"] is not JArray seasons ||
                seasons.Count is < 1 or > 100 ||
                seasons.Select(s => s.Value<int>("tvSeasonNumber")).Distinct().Count() != seasons.Count)
            {
                throw Incomplete();
            }

            var counts = seasons.Select(s => s.Value<int>("numberEpisodes")).ToList();
            if (counts.Any(c => c < 1 || c > total) || counts.Sum() != total)
            {
                throw Incomplete();
            }

            var catalog = new PlatformEpisodeCatalog { Selection = selection, Country = Country, FetchedAt = DateTime.UtcNow };
            foreach (var season in seasons)
            {
                var number = season.Value<int>("tvSeasonNumber");
                var count = season.Value<int>("numberEpisodes");
                if (number < 1)
                {
                    throw Incomplete();
                }

                for (var start = 1; start <= count; start += PageSize)
                {
                    var page = Read(client, new HttpRequestBuilder(root).Resource($"seasons/{number}/episodes")
                        .AddQueryParam("lang", "en").AddQueryParam("limit", PageSize).AddQueryParam("start", start));
                    if (page is not JArray entries || entries.Count != Math.Min(PageSize, count - start + 1))
                    {
                        throw Incomplete();
                    }

                    foreach (var entry in entries)
                    {
                        var info = entry["programInfo"];
                        var episodeId = entry.Value<string>("id");
                        var seconds = entry.Value<int>("duration");
                        if (info == null || info.Value<int>("type") != 3 || info.Value<string>("seriesId") != id ||
                            info.Value<int>("seasonNumber") != number || info.Value<int>("seasonsCount") != seasons.Count ||
                            !long.TryParse(episodeId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedId) ||
                            parsedId <= 0 || seconds <= 0)
                        {
                            throw Incomplete();
                        }

                        catalog.Episodes.Add(new PlatformEpisode
                        {
                            Id = parsedId.ToString(CultureInfo.InvariantCulture),
                            SeasonNumber = number,
                            EpisodeNumber = info.Value<int>("episodeNumber"),
                            Title = entry.Value<string>("title"),
                            Overview = entry["synopsis"]?.Type == JTokenType.Object ? entry["synopsis"].Value<string>("short") : entry.Value<string>("synopsis"),
                            Runtime = (int)Math.Ceiling(seconds / 60.0),
                            Available = true
                        });
                    }
                }
            }

            PlatformEpisodeCatalogReconciler.Validate(catalog);
            return catalog;
        }

        internal static IEnumerable<PlatformSeriesCandidate> Search(PublicCatalogueRequest client, string title)
        {
            const int limit = 48;
            var language = title.Any(c => c is >= '\u0600' and <= '\u06ff') ? "ar" : "en";
            var request = new HttpRequestBuilder("https://sp-new-api.aws.playco.com/api/v1.1/search")
                .AddQueryParam("query", title).AddQueryParam("maxResults", limit)
                .AddQueryParam("maxDidUMean", 1).AddQueryParam("maxKeywords", 10)
                .AddQueryParam("parentalControl", 18).AddQueryParam("lang", language)
                .AddQueryParam("origin", "website").AddQueryParam("geoCountry", Country)
                .AddQueryParam("version", 3).AddQueryParam("mediaAssetTypes", "dash_t01_movie_spa,hls_t01_movie_spa");
            var result = Read(client, request);
            if (result.Value<string>("query") != title || result["results"] is not JArray entries || entries.Count > limit)
            {
                throw new InvalidOperationException("STARZPLAY did not return a complete search result.");
            }

            foreach (var entry in entries.Where(x => x.Value<string>("contentType") == "series" &&
                        x["programInfo"]?.Value<int?>("type") == 1))
            {
                yield return new PlatformSeriesCandidate
                {
                    Selection = Prefix + entry.Value<string>("id"),
                    CanAutoSelect = entries.Count < limit,
                    Title = entry.Value<string>("title"),
                    Year = entry.Value<int?>("productionYear")
                };
            }
        }

        private static JToken Read(PublicCatalogueRequest client, HttpRequestBuilder builder)
        {
            builder.Headers["Origin"] = "https://starzplay.com";
            builder.Headers["xtype"] = "portal";
            builder.Headers["client-type"] = "website";
            builder.Headers["platform"] = "website";
            builder.Headers["x-geo-country"] = Country;
            builder.Headers["x-profile-category"] = "Adult";
            builder.Headers["x-profiletype"] = "EV";
            return client.Get(builder, "STARZPLAY");
        }

        private static InvalidOperationException Incomplete()
        {
            return new InvalidOperationException("STARZPLAY returned an incomplete or inconsistent episode catalogue.");
        }
    }
}
