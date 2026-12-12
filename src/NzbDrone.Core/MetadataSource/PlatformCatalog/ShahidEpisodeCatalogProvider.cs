using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public interface IShahidEpisodeCatalogProvider
    {
        PlatformEpisodeCatalog Fetch(string selection);
    }

    public class ShahidEpisodeCatalogProvider : IShahidEpisodeCatalogProvider
    {
        private readonly IHttpClient _httpClient;

        public ShahidEpisodeCatalogProvider(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public static bool IsShahid(string selection)
        {
            return selection?.StartsWith("shahid:", StringComparison.Ordinal) == true;
        }

        public static bool IsValidSelection(string selection)
        {
            return IsShahid(selection) && long.TryParse(selection.Substring(7), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;
        }

        public PlatformEpisodeCatalog Fetch(string selection)
        {
            if (!IsValidSelection(selection))
            {
                throw new ArgumentException("Enter a positive Shahid series ID.", nameof(selection));
            }

            var showId = long.Parse(selection.Substring(7), CultureInfo.InvariantCulture);

            var root = ReadShow($"series-{showId}");
            var show = root.SelectToken("productModel.show") ?? throw InvalidCatalog();
            if (show.Value<long>("id") != showId)
            {
                throw InvalidCatalog();
            }

            var seasons = show["seasons"]?.ToList() ?? throw InvalidCatalog();
            if (seasons.Count == 0 || seasons.Count > 100 || seasons.Select(s => s.Value<long>("id")).Distinct().Count() != seasons.Count)
            {
                throw InvalidCatalog();
            }

            var catalog = new PlatformEpisodeCatalog
            {
                Selection = selection,
                Country = root.Value<string>("country"),
                FetchedAt = DateTime.UtcNow
            };

            foreach (var season in seasons)
            {
                var seasonId = season.Value<long>("id");
                var detail = ReadShow($"season-{showId}-{seasonId}");
                var detailShow = detail.SelectToken("productModel.show");
                var detailSeason = detailShow?["season"];
                if (detail.Value<string>("country") != catalog.Country || detailShow?.Value<long>("id") != showId ||
                    detailSeason?.Value<long>("id") != seasonId ||
                    !int.TryParse(season.Value<string>("seasonNumber"), out var seasonNumber) || seasonNumber < 0 ||
                    detailSeason.Value<string>("seasonNumber") != season.Value<string>("seasonNumber"))
                {
                    throw InvalidCatalog();
                }

                // Shahid may repeat the same playlist as a smaller free-episode
                // promotion. It is not the complete catalogue for this season.
                var playlist = detailSeason["playlists"]?.SingleOrDefault(p => p.Value<string>("productSubType") == "EPISODE" &&
                    p.Value<string>("playlistType") != "FREE_EPISODES") ?? throw InvalidCatalog();
                var count = playlist.Value<int>("count");
                var playlistId = playlist.Value<string>("id");
                if (count <= 0 || count > 20000 || string.IsNullOrWhiteSpace(playlistId))
                {
                    throw InvalidCatalog();
                }

                var received = 0;
                for (var page = 0; page < 1000; page++)
                {
                    var request = new HttpRequestBuilder("https://api3.shahid.net/proxy/v2.1/")
                        .Resource("product/playlist")
                        .AddQueryParam("request", JsonConvert.SerializeObject(new
                        {
                            playListId = playlistId,
                            pageNumber = page,
                            pageSize = 30,
                            sorts = new[] { new { order = "ASC", type = "SORTDATE" } }
                        })).Build();
                    var response = ReadJson(request);
                    var list = response["productList"];
                    var products = list?["products"]?.ToList();
                    if (response.Value<string>("country") != catalog.Country || list?.Value<int>("count") != count ||
                        list?.Value<int>("pageNumber") != page || list?["hasMore"]?.Type != JTokenType.Boolean || products == null || products.Count == 0)
                    {
                        throw InvalidCatalog();
                    }

                    foreach (var product in products)
                    {
                        if (product.Value<string>("productSubType") != "EPISODE" || product.Value<long>("id") <= 0 ||
                            product["available"]?.Type != JTokenType.Boolean)
                        {
                            throw InvalidCatalog();
                        }

                        var releaseDate = product.Value<string>("releaseDate");
                        DateTime? airDate = !string.IsNullOrWhiteSpace(releaseDate) && DateTimeOffset.TryParse(releaseDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                            ? parsed.UtcDateTime : null;
                        catalog.Episodes.Add(new PlatformEpisode
                        {
                            Id = product.Value<long>("id").ToString(CultureInfo.InvariantCulture),
                            SeasonNumber = seasonNumber,
                            EpisodeNumber = product.Value<int>("number"),
                            Title = product.Value<string>("title"),
                            Overview = product.Value<string>("description"),
                            Runtime = (int)Math.Ceiling(product.Value<int>("duration") / 60.0),
                            Available = product.Value<bool>("available"),
                            AirDateUtc = airDate
                        });
                    }

                    received += products.Count;
                    if (!list.Value<bool>("hasMore"))
                    {
                        if (received != count)
                        {
                            throw InvalidCatalog();
                        }

                        break;
                    }

                    if (received >= count || page == 999)
                    {
                        throw InvalidCatalog();
                    }
                }
            }

            if (catalog.Episodes.Count != show.Value<int>("totalNumberOfEpisodes"))
            {
                throw InvalidCatalog();
            }

            PlatformEpisodeCatalogReconciler.Validate(catalog);
            return catalog;
        }

        private JObject ReadShow(string id)
        {
            var request = new HttpRequestBuilder("https://shahid.mbc.net/en/series/catalogue/").Resource(id).Build();
            var response = ReadPageData(Get(request))["response"] as JObject;
            if (response?.Value<bool>("success") != true)
            {
                throw InvalidCatalog();
            }

            return response;
        }

        public static JObject ReadPageData(string html)
        {
            var match = Regex.Match(html, "<script[^>]*id=[\"']__NEXT_DATA__[\"'][^>]*>(.*?)</script>", RegexOptions.Singleline, TimeSpan.FromSeconds(2));
            if (!match.Success)
            {
                throw InvalidCatalog();
            }

            return JObject.Parse(match.Groups[1].Value).SelectToken("props.pageProps") as JObject ?? throw InvalidCatalog();
        }

        private JObject ReadJson(HttpRequest request)
        {
            var result = JObject.Parse(Get(request));
            if (result.Value<bool>("success") != true)
            {
                throw InvalidCatalog();
            }

            return result;
        }

        private string Get(HttpRequest request)
        {
            request.RequestTimeout = TimeSpan.FromSeconds(30);
            request.SuppressHttpError = true;
            var response = _httpClient.Get(request);
            if (response.HasHttpError)
            {
                throw new InvalidOperationException($"Shahid catalogue request failed (HTTP {(int)response.StatusCode}).");
            }

            return response.Content;
        }

        private static InvalidOperationException InvalidCatalog()
        {
            return new InvalidOperationException("Shahid returned an incomplete or inconsistent episode catalogue.");
        }
    }
}
