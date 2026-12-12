using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;
using NzbDrone.Core.Languages;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public class PlatformSeriesCandidate
    {
        public string Selection { get; set; }
        public string Title { get; set; }
        public int? Year { get; set; }
        internal bool CanAutoSelect { get; set; } = true;
    }

    public class PlatformSeriesDiscoveryResult
    {
        public string Status { get; set; }
        public string SelectedSelection { get; set; }
        public List<PlatformSeriesCandidate> Candidates { get; set; } = new List<PlatformSeriesCandidate>();
    }

    public interface IPlatformSeriesSearchProvider
    {
        List<PlatformSeriesCandidate> Search(string platform, List<string> titles);
    }

    public interface IPlatformSeriesDiscoveryService
    {
        PlatformSeriesDiscoveryResult Discover(int tvdbId, string platform);
    }

    public class PlatformSeriesDiscoveryService : IPlatformSeriesDiscoveryService
    {
        private readonly ISearchForNewSeries _seriesSearch;
        private readonly IPlatformSeriesSearchProvider _platformSearch;

        public PlatformSeriesDiscoveryService(ISearchForNewSeries seriesSearch, IPlatformSeriesSearchProvider platformSearch)
        {
            _seriesSearch = seriesSearch;
            _platformSearch = platformSearch;
        }

        public PlatformSeriesDiscoveryResult Discover(int tvdbId, string platform)
        {
            if (tvdbId <= 0 || !PlatformEpisodeCatalogSelection.SupportsLookup(platform))
            {
                throw new ArgumentException("A valid TVDB ID and supported platform are required.");
            }

            try
            {
                var series = _seriesSearch.SearchForNewSeries($"tvdb:{tvdbId}", Language.English).Single(s => s.TvdbId == tvdbId);
                var titles = new[] { series.Title, series.OriginalTitle }
                    .Concat(series.Translations.Select(t => t.Title)).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
                var queries = new[] { series.Title, series.OriginalTitle, series.Translations.FirstOrDefault(t => t.Language == Language.Arabic)?.Title }
                    .Where(t => !string.IsNullOrWhiteSpace(t) && t.Length >= 3).Distinct().ToList();
                var candidates = _platformSearch.Search(platform, queries)
                    .Where(c => c.Selection?.StartsWith(platform + ":", StringComparison.Ordinal) == true && PlatformEpisodeCatalogSelection.IsValid(c.Selection))
                    .ToList();
                var names = titles.Select(NormalizeTitle).ToHashSet();
                var exact = candidates.Where(c => names.Contains(NormalizeTitle(c.Title)) &&
                    (!c.Year.HasValue || series.Year <= 0 || c.Year.Value == series.Year))
                    .GroupBy(c => c.Selection).Select(g => g.First()).ToList();

                var matched = exact.Count == 1 && candidates.All(c => c.CanAutoSelect);
                return new PlatformSeriesDiscoveryResult
                {
                    Candidates = exact.Concat(candidates).GroupBy(c => c.Selection).Select(g => g.First()).Take(50).ToList(),
                    SelectedSelection = matched ? exact[0].Selection : null,
                    Status = matched ? "matched" : candidates.Count == 0 ? "notFound" : "choose"
                };
            }
            catch (Exception)
            {
                // Interactive discovery is optional; a failed lookup must not change a saved order.
                return new PlatformSeriesDiscoveryResult { Status = "unavailable" };
            }
        }

        private static string NormalizeTitle(string title)
        {
            var text = (title ?? "").Normalize(NormalizationForm.FormD);
            text = Regex.Replace(text, @"\s*[-–:]\s*(?:Season|الموسم|الجزء)\s*[0-9٠-٩]+\s*$", "", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            return string.Concat(text.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))).ToLowerInvariant();
        }
    }

    public class PlatformSeriesSearchProvider : IPlatformSeriesSearchProvider
    {
        private readonly IHttpClient _httpClient;

        public PlatformSeriesSearchProvider(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public List<PlatformSeriesCandidate> Search(string platform, List<string> titles)
        {
            if (platform == "shahid")
            {
                return SearchShahid(titles);
            }

            if (platform is "hilalplay" or "starzplay")
            {
                return SearchAdditionalPlatforms(platform, titles);
            }

            if (platform != "noorplay" && platform != "primevideo")
            {
                throw new ArgumentException("Unsupported platform.", nameof(platform));
            }

            var result = new List<PlatformSeriesCandidate>();
            foreach (var title in titles.Distinct().Take(3))
            {
                if (platform == "noorplay")
                {
                    var request = new HttpRequestBuilder("https://www.noorplay.com/en/search_result")
                        .AddQueryParam("term", title).AddQueryParam("page", 1).Accept(HttpAccept.Json).Build();
                    request.Headers["X-Requested-With"] = "XMLHttpRequest";
                    var json = JObject.Parse(Get(request));
                    if (json["html"]?.Type != JTokenType.String)
                    {
                        throw new InvalidOperationException("Noor Play search response is invalid.");
                    }

                    var document = new HtmlDocument();
                    document.LoadHtml(json.Value<string>("html"));
                    var offers = document.DocumentNode.SelectSingleNode("//*[@id='offers']");
                    if (offers == null && document.DocumentNode.SelectSingleNode("//*[contains(concat(' ', normalize-space(@class), ' '), ' search-no-results ')]") != null)
                    {
                        continue;
                    }

                    if (offers == null)
                    {
                        throw new InvalidOperationException("Noor Play show search is unavailable.");
                    }
                    foreach (var link in offers.SelectNodes(".//a[@href]") ?? Enumerable.Empty<HtmlNode>())
                    {
                        if (!Uri.TryCreate(link.GetAttributeValue("href", ""), UriKind.Absolute, out var uri) || uri.Host != "www.noorplay.com" || uri.Scheme != "https")
                        {
                            continue;
                        }

                        var match = Regex.Match(uri.AbsolutePath, @"^/(?:en|ar)/show/([0-9]+)(?:/|$)", RegexOptions.None, TimeSpan.FromSeconds(1));
                        var name = HtmlEntity.DeEntitize(link.SelectSingleNode(".//img[@alt]")?.GetAttributeValue("alt", "") ?? "").Trim();
                        if (match.Success && name.Length > 0)
                        {
                            result.Add(new PlatformSeriesCandidate { Selection = "noorplay:" + match.Groups[1].Value, Title = name });
                        }
                    }
                }
                else
                {
                    var request = new HttpRequestBuilder("https://www.primevideo.com/-/en/search").AddQueryParam("phrase", title).Build();
                    var page = PrimeVideoEpisodeCatalogProvider.ReadHydration(Get(request)).SelectToken("init.preparations.body");
                    var containers = page?["containers"] as JArray ?? throw new InvalidOperationException("Prime Video search is unavailable.");
                    if (page.Value<string>("phrase") != title)
                    {
                        throw new InvalidOperationException("Prime Video returned a different search.");
                    }

                    foreach (var entity in containers.SelectMany(c => c["entities"] as JArray ?? new JArray()).Where(e => e.Value<string>("entityType") == "TV Show"))
                    {
                        var id = PrimeVideoEpisodeCatalogProvider.TitleIdFromLink(entity["link"]?.Value<string>("url"));
                        result.Add(new PlatformSeriesCandidate
                        {
                            Selection = "primevideo:" + id,
                            Title = entity.Value<string>("title"),
                            Year = int.TryParse(entity.Value<string>("releaseYear"), out var year) ? year : null
                        });
                    }
                }
            }

            return result.GroupBy(c => c.Selection).Select(g => g.First()).ToList();
        }

        private List<PlatformSeriesCandidate> SearchAdditionalPlatforms(string platform, List<string> titles)
        {
            var client = new PublicCatalogueRequest(_httpClient);
            var candidates = new List<PlatformSeriesCandidate>();
            Exception failure = null;
            foreach (var title in titles.Distinct().Take(3))
            {
                try
                {
                    var matches = platform == "hilalplay"
                        ? HilalPlayEpisodeCatalogProvider.Search(client, title)
                        : StarzPlayEpisodeCatalogProvider.Search(client, title);
                    candidates.AddRange(matches.ToList());
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            }

            if (failure != null)
            {
                if (candidates.Count == 0)
                {
                    throw new InvalidOperationException("Platform title search failed.", failure);
                }

                candidates.ForEach(candidate => candidate.CanAutoSelect = false);
            }

            return candidates.DistinctBy(candidate => (candidate.Selection, candidate.Title, candidate.Year, candidate.CanAutoSelect)).ToList();
        }

        private List<PlatformSeriesCandidate> SearchShahid(List<string> titles)
        {
            var watch = Stopwatch.StartNew();
            string Read(HttpRequest request)
            {
                var remaining = TimeSpan.FromSeconds(60) - watch.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new InvalidOperationException("Shahid search exceeded its time limit.");
                }

                return Get(request, remaining < TimeSpan.FromSeconds(20) ? remaining : TimeSpan.FromSeconds(20));
            }

            var countryPage = ShahidEpisodeCatalogProvider.ReadPageData(Read(new HttpRequestBuilder("https://shahid.mbc.net/ar/search").Build()));
            var country = countryPage.SelectToken("appGrid.userCountryISO2")?.Value<string>();
            if (!Regex.IsMatch(country ?? "", "^[A-Z]{2}$", RegexOptions.None, TimeSpan.FromSeconds(1)))
            {
                throw new InvalidOperationException("Shahid search country is unavailable.");
            }

            // These are the public anonymous web profile descriptors, never a
            // signed-in user's profile, session or API key.
            var profile = JsonConvert.SerializeObject(new { ageRestriction = false, id = Guid.NewGuid().ToString(), master = true });
            var profileKey = JsonConvert.SerializeObject(new { ageRestriction = false, isAdult = true });
            var result = new List<PlatformSeriesCandidate>();
            foreach (var title in titles.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().Take(3))
            {
                for (var page = 0; page < 5; page++)
                {
                    var request = new HttpRequestBuilder("https://api3.shahid.net/proxy/v2.1/search/TV_SHOWS")
                        .AddQueryParam("request", JsonConvert.SerializeObject(new { name = title, pageNumber = page, pageSize = 30 }))
                        .AddQueryParam("country", country).Build();
                    request.Headers["uuid"] = "Web";
                    request.Headers["language"] = title.Any(c => c >= '\u0600' && c <= '\u06ff') ? "ar" : "en";
                    request.Headers["profile"] = profile;
                    request.Headers["profile-key"] = profileKey;
                    var response = JObject.Parse(Read(request));
                    var products = response["productList"] as JArray;
                    if (response["success"]?.Type != JTokenType.Boolean || response.Value<bool>("success") != true ||
                        response.Value<string>("tab") != "TV_SHOWS" || response["pageNumber"]?.Type != JTokenType.Integer ||
                        response.Value<int>("pageNumber") != page || response["hasMore"]?.Type != JTokenType.Boolean ||
                        response["pageSize"]?.Type != JTokenType.Integer || response.Value<int>("pageSize") != 30 ||
                        response["count"]?.Type != JTokenType.Integer || products == null || products.Count > 30 ||
                        response.Value<int>("count") != products.Count)
                    {
                        throw new InvalidOperationException("Shahid search response is incomplete or inconsistent.");
                    }

                    foreach (var product in products.Where(p => p.Value<string>("productType") == "SHOW" &&
                        (p.Value<string>("productSubType") == "SERIES" || p.Value<string>("productSubType") == "PROGRAM")))
                    {
                        var id = product.Value<long>("id");
                        var name = product.Value<string>("title");
                        if (id <= 0 || string.IsNullOrWhiteSpace(name))
                        {
                            throw new InvalidOperationException("Shahid search returned an invalid series.");
                        }

                        result.Add(new PlatformSeriesCandidate
                        {
                            Selection = "shahid:" + id.ToString(CultureInfo.InvariantCulture),
                            Title = name,
                            Year = DateTimeOffset.TryParse(product.Value<string>("productionDate"), CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out var production) ? production.Year : null
                        });
                    }

                    if (!response.Value<bool>("hasMore"))
                    {
                        break;
                    }

                    if (products.Count == 0 || page == 4)
                    {
                        throw new InvalidOperationException("Shahid search did not return a complete result set.");
                    }
                }
            }

            return result.GroupBy(c => new { c.Selection, c.Title, c.Year }).Select(g => g.First()).ToList();
        }

        private string Get(HttpRequest request, TimeSpan? timeout = null)
        {
            request.RequestTimeout = timeout ?? TimeSpan.FromSeconds(20);
            request.SuppressHttpError = true;
            request.AllowAutoRedirect = false;
            var response = _httpClient.Get(request);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException($"Platform search failed (HTTP {(int)response.StatusCode}).");
            }

            return response.Content;
        }
    }
}
