using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public interface INoorPlayEpisodeCatalogProvider
    {
        PlatformEpisodeCatalog Fetch(string selection);
    }

    public class NoorPlayEpisodeCatalogProvider : INoorPlayEpisodeCatalogProvider
    {
        private readonly IHttpClient _httpClient;

        public NoorPlayEpisodeCatalogProvider(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public static bool IsNoorPlay(string selection)
        {
            return selection?.StartsWith("noorplay:", StringComparison.Ordinal) == true;
        }

        public static bool IsValidSelection(string selection)
        {
            return IsNoorPlay(selection) && long.TryParse(selection.Substring(9), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;
        }

        public PlatformEpisodeCatalog Fetch(string selection)
        {
            if (!IsValidSelection(selection))
            {
                throw new ArgumentException("Enter a positive Noor Play show ID.", nameof(selection));
            }

            var showId = long.Parse(selection.Substring(9), CultureInfo.InvariantCulture);
            var root = ReadPage(showId, null);
            var seasons = ReadSeasons(root);
            var catalog = new PlatformEpisodeCatalog { Selection = selection, FetchedAt = DateTime.UtcNow };

            foreach (var season in seasons)
            {
                var document = ReadPage(showId, season.Key);
                var actualSeasons = ReadSeasons(document);
                if (actualSeasons.Count != seasons.Count || seasons.Any(s => !actualSeasons.TryGetValue(s.Key, out var number) || number != s.Value) ||
                    ReadNumber(Text(document.DocumentNode.SelectSingleNode("//*[@id='myDropdown']/span")), "season") != season.Value)
                {
                    throw InvalidCatalog();
                }

                var slider = document.DocumentNode.SelectSingleNode($"//*[@id='tab-1']//*[{HasClass("video-slider")}]") ?? throw InvalidCatalog();
                catalog.Episodes.AddRange(ReadEpisodes(slider, season.Value));
                PlatformEpisodeCatalogReconciler.Validate(catalog);
                var more = document.DocumentNode.SelectSingleNode("//*[@id='loadmore-videos']");
                if (more == null)
                {
                    continue;
                }

                if (more.GetAttributeValue("data-page", "") != "2")
                {
                    throw InvalidCatalog();
                }

                for (var page = 2; page <= 1000; page++)
                {
                    var request = CreateRequest(showId, season.Key)
                        .AddQueryParam("page", page)
                        .AddQueryParam("season_id", season.Key)
                        .AddQueryParam("promo", "")
                        .Accept(HttpAccept.Json).Build();
                    request.Headers["X-Requested-With"] = "XMLHttpRequest";
                    var result = JObject.Parse(Get(request));
                    if (result["has_more"]?.Type != JTokenType.Boolean || result["html"]?.Type != JTokenType.String)
                    {
                        throw InvalidCatalog();
                    }

                    var fragment = new HtmlDocument();
                    fragment.LoadHtml(result.Value<string>("html"));
                    catalog.Episodes.AddRange(ReadEpisodes(fragment.DocumentNode, season.Value));
                    PlatformEpisodeCatalogReconciler.Validate(catalog);
                    if (catalog.Episodes.Count > 20000)
                    {
                        throw InvalidCatalog();
                    }
                    if (!result.Value<bool>("has_more"))
                    {
                        break;
                    }

                    if (page == 1000 || catalog.Episodes.Count > 20000)
                    {
                        throw InvalidCatalog();
                    }
                }
            }

            PlatformEpisodeCatalogReconciler.Validate(catalog);
            return catalog;
        }

        private HtmlDocument ReadPage(long showId, string seasonId)
        {
            var html = Get(CreateRequest(showId, seasonId).Build());
            var identity = Regex.Match(html, @"\bvar\s+show_id\s*=\s*([0-9]+)\s*;", RegexOptions.None, TimeSpan.FromSeconds(2));
            if (!identity.Success || identity.Groups[1].Value != showId.ToString(CultureInfo.InvariantCulture))
            {
                throw InvalidCatalog();
            }

            var document = new HtmlDocument();
            document.LoadHtml(html);
            return document;
        }

        private static HttpRequestBuilder CreateRequest(long showId, string seasonId)
        {
            // Only fixed public catalogue routes are fetched; HTML links cannot choose request hosts.
            return new HttpRequestBuilder("https://www.noorplay.com/ar/show/")
                .Resource(seasonId == null ? $"{showId}/" : $"{showId}/catalogue/{seasonId}");
        }

        private static Dictionary<string, int> ReadSeasons(HtmlDocument document)
        {
            var nodes = document.DocumentNode.SelectNodes("//*[@id='myDropdown']//li[@data-season-id]");
            if (nodes == null || nodes.Count == 0 || nodes.Count > 100)
            {
                throw InvalidCatalog();
            }

            var result = new Dictionary<string, int>();
            foreach (var node in nodes)
            {
                var id = node.GetAttributeValue("data-season-id", "");
                var number = ReadNumber(Text(node), "season");
                if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numericId) || numericId <= 0 ||
                    result.ContainsKey(id) || result.ContainsValue(number))
                {
                    throw InvalidCatalog();
                }

                result.Add(id, number);
            }

            return result;
        }

        private static List<PlatformEpisode> ReadEpisodes(HtmlNode root, int season)
        {
            var cards = root.SelectNodes($".//*[{HasClass("items")}]");
            if (cards == null || cards.Count == 0)
            {
                throw InvalidCatalog();
            }

            var result = new List<PlatformEpisode>();
            foreach (var card in cards)
            {
                var link = card.SelectSingleNode(".//a[@href]")?.GetAttributeValue("href", "");
                if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "www.noorplay.com")
                {
                    throw InvalidCatalog();
                }

                var identity = Regex.Match(uri.AbsolutePath, @"^/ar/video/([0-9]+)(?:/|$)", RegexOptions.None, TimeSpan.FromSeconds(2));
                if (!identity.Success || !long.TryParse(identity.Groups[1].Value, out var id) || id <= 0)
                {
                    throw InvalidCatalog();
                }

                var content = card.SelectSingleNode($".//*[{HasClass("show_content")}]") ?? throw InvalidCatalog();
                var title = Text(content.SelectSingleNode(".//h3"));
                var duration = Text(card.SelectSingleNode($".//*[{HasClass("duration")}]")).Split(':');
                if (duration.Length < 2 || duration.Length > 3 || duration.Any(p => !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                {
                    throw InvalidCatalog();
                }

                var parts = duration.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
                if (parts[^1] >= 60 || (parts.Length == 3 && (parts[1] >= 60 || parts[0] > 24)) ||
                    (parts.Length == 2 && parts[0] > 1440))
                {
                    throw InvalidCatalog();
                }

                var seconds = parts.Length == 3 ? parts[0] * 3600 + parts[1] * 60 + parts[2] : parts[0] * 60 + parts[1];
                result.Add(new PlatformEpisode
                {
                    Id = id.ToString(CultureInfo.InvariantCulture),
                    SeasonNumber = season,
                    EpisodeNumber = ReadNumber(title, "episode"),
                    Title = title,
                    Overview = Text(content.SelectSingleNode(".//p")),
                    Runtime = (int)Math.Ceiling(seconds / 60.0),
                    // Public listing is observed availability, not a claimed broadcast or playback date.
                    Available = true
                });
            }

            return result;
        }

        private static int ReadNumber(string text, string kind)
        {
            var normalized = string.Concat(text.Select(c => char.GetUnicodeCategory(c) == UnicodeCategory.DecimalDigitNumber
                ? ((int)char.GetNumericValue(c)).ToString(CultureInfo.InvariantCulture) : c.ToString()));
            var prefix = kind == "season" ? "(?:الموسم|موسم|Season)" : "(?:الحلقة|حلقة|Episode)";
            var suffix = kind == "season" ? "" : @"(?:\s+.*|[:：].*)?";
            var match = Regex.Match(normalized, $@"^{prefix}\s+([0-9]+){suffix}$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
            if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
            {
                throw InvalidCatalog();
            }

            return number;
        }

        private static string Text(HtmlNode node)
        {
            return HtmlEntity.DeEntitize(node?.InnerText ?? "").Trim();
        }

        private static string HasClass(string name)
        {
            return $"contains(concat(' ', normalize-space(@class), ' '), ' {name} ')";
        }

        private string Get(HttpRequest request)
        {
            request.RequestTimeout = TimeSpan.FromSeconds(30);
            request.AllowAutoRedirect = false;
            request.SuppressHttpError = true;
            var response = _httpClient.Get(request);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException($"Noor Play catalogue request failed (HTTP {(int)response.StatusCode}).");
            }

            return response.Content;
        }

        private static InvalidOperationException InvalidCatalog()
        {
            return new InvalidOperationException("Noor Play returned an incomplete or inconsistent episode catalogue.");
        }
    }
}
