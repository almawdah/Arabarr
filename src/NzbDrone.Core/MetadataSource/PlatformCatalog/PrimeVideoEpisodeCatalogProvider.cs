using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public interface IPrimeVideoEpisodeCatalogProvider
    {
        PlatformEpisodeCatalog Fetch(string selection);
    }

    public class PrimeVideoEpisodeCatalogProvider : IPrimeVideoEpisodeCatalogProvider
    {
        private readonly IHttpClient _httpClient;

        public PrimeVideoEpisodeCatalogProvider(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public static bool IsPrimeVideo(string selection)
        {
            return selection?.StartsWith("primevideo:", StringComparison.Ordinal) == true;
        }

        public static bool IsValidSelection(string selection)
        {
            return IsPrimeVideo(selection) && Regex.IsMatch(selection.Substring(11), @"^(?:[A-Z0-9]{10}|[A-Z0-9]{26})$", RegexOptions.None, TimeSpan.FromSeconds(1));
        }

        public PlatformEpisodeCatalog Fetch(string selection)
        {
            if (!IsValidSelection(selection))
            {
                throw new ArgumentException("Enter a valid Prime Video title ID.", nameof(selection));
            }

            var initial = ReadPage(selection.Substring(11));
            var seasons = ReadSeasons(initial);
            if (seasons == null || seasons.Count == 0 || seasons.Count > 100 ||
                seasons.Select(s => s.Value<string>("seasonId")).Distinct().Count() != seasons.Count ||
                seasons.Select(s => s.Value<int>("sequenceNumber")).Distinct().Count() != seasons.Count)
            {
                throw InvalidCatalog();
            }

            var catalog = new PlatformEpisodeCatalog { Selection = selection, Country = Region(initial), FetchedAt = DateTime.UtcNow };
            foreach (var season in seasons)
            {
                var seasonId = season.Value<string>("seasonId");
                var compactId = TitleIdFromLink(season.Value<string>("seasonLink"));
                var page = compactId == selection.Substring(11) ? initial : ReadPage(compactId);
                var atf = State(page, "atf");
                var btf = State(page, "btf");
                var seasonNumber = season.Value<int>("sequenceNumber");
                var actualSeasons = ReadSeasons(page);
                if (catalog.Country != Region(page) || atf.Value<string>("pageTitleId") != seasonId || btf.Value<string>("pageTitleId") != seasonId ||
                    atf["self"]?[seasonId]?.Value<int>("sequenceNumber") != seasonNumber || seasonNumber < 0 ||
                    actualSeasons == null || !JToken.DeepEquals(
                        new JArray(seasons.Select(s => s.Value<string>("seasonId")).OrderBy(s => s)),
                        new JArray(actualSeasons.Select(s => s.Value<string>("seasonId")).OrderBy(s => s))))
                {
                    throw InvalidCatalog();
                }

                var list = btf["episodeList"];
                var count = list?.Value<int>("totalCardSize") ?? 0;
                var pages = list?["actions"]?["episodePages"] as JArray;
                if (count <= 0 || count > 20000 || pages == null || pages.Count == 0 || pages.Count > 1000 ||
                    pages.Any(p => string.IsNullOrWhiteSpace(p.Value<string>("token"))) || pages.Select(p => p.Value<string>("token")).Distinct().Count() != pages.Count)
                {
                    throw InvalidCatalog();
                }

                var before = catalog.Episodes.Count;
                foreach (var episodePage in pages)
                {
                    var token = episodePage.Value<string>("token");
                    var request = new HttpRequestBuilder("https://www.primevideo.com/gp/video/api/getDetailWidgets")
                        .AddQueryParam("titleID", seasonId)
                        .AddQueryParam("widgets", JsonConvert.SerializeObject(new[] { new { widgetType = "EpisodeList", widgetToken = Uri.EscapeDataString(token) } }))
                        .Accept(HttpAccept.Json).Build();
                    request.Headers["X-Requested-With"] = "XMLHttpRequest";
                    var result = JObject.Parse(Get(request)).SelectToken("widgets.episodeList");
                    var episodes = result?["episodes"] as JArray;
                    if (result?.Value<int>("episodeCount") != count || episodes == null || episodes.Count == 0)
                    {
                        throw InvalidCatalog();
                    }

                    foreach (var episode in episodes)
                    {
                        var id = episode.Value<string>("titleID");
                        var detail = episode["detail"];
                        var self = episode["self"];
                        if (string.IsNullOrWhiteSpace(id) || detail?.Value<string>("catalogId") != id || self?.Value<string>("gti") != id ||
                            detail.Value<string>("titleType") != "episode" || self.Value<string>("titleType") != "episode" ||
                            detail["episodeNumber"]?.Type != JTokenType.Integer || self["isLaunched"]?.Type != JTokenType.Boolean)
                        {
                            throw InvalidCatalog();
                        }

                        var release = detail.Value<string>("releaseDate");
                        DateTime? airDate = DateTime.TryParseExact(release, new[] { "MMM d, yyyy", "MMMM d, yyyy", "yyyy-MM-dd" }, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)
                            ? date : null;
                        catalog.Episodes.Add(new PlatformEpisode
                        {
                            Id = id,
                            SeasonNumber = seasonNumber,
                            EpisodeNumber = detail.Value<int>("episodeNumber"),
                            Title = detail.Value<string>("title"),
                            Overview = detail.Value<string>("synopsis"),
                            Runtime = (int)Math.Ceiling(detail.Value<int>("duration") / 60.0),
                            Available = self.Value<bool>("isLaunched"),
                            AirDateUtc = airDate
                        });
                    }

                    PlatformEpisodeCatalogReconciler.Validate(catalog);
                    if (catalog.Episodes.Count - before > count || catalog.Episodes.Count > 20000)
                    {
                        throw InvalidCatalog();
                    }
                }

                if (catalog.Episodes.Count - before != count)
                {
                    throw InvalidCatalog();
                }
            }

            return catalog;
        }

        public static JObject ReadHydration(string html)
        {
            var document = new HtmlDocument();
            document.LoadHtml(html);
            var script = document.DocumentNode.SelectSingleNode("//script[@id='dv-web-page-hydration-data']") ?? throw InvalidCatalog();
            return JObject.Parse(script.InnerText);
        }

        public static string TitleIdFromLink(string link)
        {
            if (!Uri.TryCreate(new Uri("https://www.primevideo.com"), link, out var uri) || uri.Host != "www.primevideo.com" || uri.Scheme != "https")
            {
                throw InvalidCatalog();
            }

            var match = Regex.Match(uri.AbsolutePath, @"^/(?:-/[a-z]{2}/)?detail/([A-Z0-9]{26}|[A-Z0-9]{10})(?:/|$)", RegexOptions.None, TimeSpan.FromSeconds(1));
            return match.Success ? match.Groups[1].Value : throw InvalidCatalog();
        }

        private JObject ReadPage(string titleId)
        {
            var page = ReadHydration(Get(new HttpRequestBuilder("https://www.primevideo.com/-/ar/detail/").Resource(titleId).Build()));
            var state = State(page, "atf");
            var id = state.Value<string>("pageTitleId") ?? throw InvalidCatalog();
            var self = state["self"]?[id];
            if (self?.Value<string>("titleType") != "season" ||
                (self.Value<string>("compactGTI") != titleId && self["asins"]?.Values<string>().Contains(titleId) != true))
            {
                throw InvalidCatalog();
            }

            return page;
        }

        private static JObject State(JObject page, string section)
        {
            return page.SelectToken($"init.preparations.body.{section}.state") as JObject ?? throw InvalidCatalog();
        }

        private static JArray ReadSeasons(JObject page)
        {
            var state = State(page, "atf");
            var id = state.Value<string>("pageTitleId") ?? throw InvalidCatalog();
            var selectors = state["seasons"] as JObject ?? throw InvalidCatalog();
            if (selectors.Count > 0)
            {
                return selectors[id] as JArray ?? throw InvalidCatalog();
            }

            // Prime omits the selector for single-season titles. Use only the
            // verified season identity/number, with an advertised episode list.
            var self = state["self"]?[id];
            var count = State(page, "btf")["episodeList"]?["totalCardSize"];
            if (self?.Value<string>("titleType") != "season" || self["sequenceNumber"]?.Type != JTokenType.Integer ||
                self.Value<int>("sequenceNumber") < 0 || count?.Type != JTokenType.Integer || count.Value<int>() <= 0)
            {
                throw InvalidCatalog();
            }

            return new JArray(new JObject
            {
                ["seasonId"] = id,
                ["sequenceNumber"] = self.Value<int>("sequenceNumber"),
                ["seasonLink"] = "/detail/" + self.Value<string>("compactGTI")
            });
        }

        private static string Region(JObject page)
        {
            var region = page.SelectToken("init.preparations.body.atf.homeRegion")?.Value<string>();
            if (string.IsNullOrWhiteSpace(region) || page.SelectToken("init.preparations.body.btf.homeRegion")?.Value<string>() != region)
            {
                throw InvalidCatalog();
            }

            return region;
        }

        private string Get(HttpRequest request)
        {
            request.RequestTimeout = TimeSpan.FromSeconds(30);
            request.SuppressHttpError = true;
            request.AllowAutoRedirect = false;
            var response = _httpClient.Get(request);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException($"Prime Video catalogue request failed (HTTP {(int)response.StatusCode}).");
            }

            return response.Content;
        }

        private static InvalidOperationException InvalidCatalog()
        {
            return new InvalidOperationException("Prime Video returned an incomplete, unavailable or inconsistent episode catalogue for this region.");
        }
    }
}
