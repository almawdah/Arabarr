using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture]
    public class ShahidSeriesSearchProviderFixture : CoreTest<PlatformSeriesSearchProvider>
    {
        private string _country;
        private Func<int, JObject> _response;
        private Func<string, int, JObject> _responseByTitle;
        private List<int> _pages;
        private List<string> _queries;

        [SetUp]
        public void Setup()
        {
            _country = "SA";
            _pages = new List<int>();
            _queries = new List<string>();
            _responseByTitle = null;
            _response = page => Page(page, false, Product(49922793787969, "المدينة البعيدة"));
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>())).Returns<HttpRequest>(request =>
            {
                if (request.Url.Host == "shahid.mbc.net")
                {
                    var state = new { props = new { pageProps = new { appGrid = new { userCountryISO2 = _country } } } };
                    return new HttpResponse(request, new HttpHeader(), "<script id='__NEXT_DATA__'>" + JsonConvert.SerializeObject(state) + "</script>");
                }

                request.Url.Host.Should().Be("api3.shahid.net");
                request.Url.FullUri.Should().Contain("/search/TV_SHOWS").And.Contain("country=SA");
                request.Headers["uuid"].Should().Be("Web");
                var profile = JObject.Parse(request.Headers["profile"]);
                Guid.TryParse(profile.Value<string>("id"), out _).Should().BeTrue();
                JObject.Parse(request.Headers["profile-key"]).Value<bool>("isAdult").Should().BeTrue();
                var encoded = request.Url.FullUri.Split("request=")[1].Split('&')[0];
                var parameters = JObject.Parse(Uri.UnescapeDataString(encoded));
                var title = parameters.Value<string>("name");
                request.Headers["language"].Should().Be(title == "المدينة البعيدة" ? "ar" : "en");
                _queries.Add(title);
                parameters.Value<int>("pageSize").Should().Be(30);
                var page = parameters.Value<int>("pageNumber");
                _pages.Add(page);
                return new HttpResponse(request, new HttpHeader(), (_responseByTitle?.Invoke(title, page) ?? _response(page)).ToString(Formatting.None));
            });
        }

        private static JObject Product(long id, string title, string type = "SHOW", string subtype = "SERIES")
        {
            return new JObject
            {
                ["id"] = id, ["title"] = title, ["productType"] = type,
                ["productSubType"] = subtype, ["productionDate"] = "2024-01-01T00:00:00+0000"
            };
        }

        private static JObject Page(int page, bool more, params JObject[] products)
        {
            return new JObject
            {
                ["success"] = true, ["tab"] = "TV_SHOWS", ["pageNumber"] = page,
                ["pageSize"] = 30, ["count"] = products.Length, ["hasMore"] = more,
                ["productList"] = new JArray(products)
            };
        }

        [Test]
        public void should_use_detected_country_and_public_guest_headers_and_read_only_tv_shows()
        {
            _response = page => Page(page, false,
                Product(49922793787969, "المدينة البعيدة"),
                Product(999, "فيلم", "MOVIE", "MOVIE"), Product(998, "حلقة", "ASSET", "EPISODE"));

            var result = Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            result.Should().ContainSingle(c => c.Selection == "shahid:49922793787969" && c.Title == "المدينة البعيدة" && c.Year == 2024);
        }

        [Test]
        public void should_collect_later_search_pages_before_returning_candidates()
        {
            _response = page => Page(page, page == 0, Product(49922793787969 + page, "المدينة البعيدة"));

            var result = Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            result.Should().HaveCount(2);
            _pages.Should().Equal(0, 1);
        }

        [Test]
        public void should_accept_an_explicit_empty_terminal_page()
        {
            _response = page => page == 0 ? Page(0, true, Product(49922793787969, "المدينة البعيدة")) : Page(page, false);

            Subject.Search("shahid", new List<string> { "المدينة البعيدة" }).Should().ContainSingle();
            _pages.Should().Equal(0, 1);
        }

        [Test]
        public void should_recognize_explicit_no_results()
        {
            _response = page => Page(page, false);

            Subject.Search("shahid", new List<string> { "المدينة البعيدة" }).Should().BeEmpty();
        }

        [TestCase(null)]
        [TestCase("BHR")]
        public void should_not_guess_a_country_when_public_configuration_is_missing_or_invalid(string country)
        {
            _country = country;

            Action act = () => Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            act.Should().Throw<InvalidOperationException>();
            _pages.Should().BeEmpty();
        }

        [Test]
        public void should_reject_unfinished_searches_instead_of_claiming_a_unique_match()
        {
            _response = page => Page(page, true, Product(49922793787969 + page, "المدينة البعيدة"));

            Action act = () => Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            act.Should().Throw<InvalidOperationException>();
            _pages.Should().HaveCount(5);
        }

        [Test]
        public void should_reject_a_mismatched_response_page()
        {
            _response = page => Page(page + 1, false, Product(49922793787969, "المدينة البعيدة"));

            Action act = () => Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_preserve_english_and_arabic_aliases_of_the_same_id_across_queries()
        {
            _responseByTitle = (title, page) => Page(page, false,
                Product(49922793787969, title == "المدينة البعيدة" ? title : "Al Madeena Al Ba'eeda"));

            var result = Subject.Search("shahid", new List<string> { "Far Away", "Uzak Şehir", "المدينة البعيدة" });

            result.Select(c => c.Title).Should().BeEquivalentTo("Al Madeena Al Ba'eeda", "المدينة البعيدة");
            result.Should().OnlyContain(c => c.Selection == "shahid:49922793787969");
            _queries.Should().Equal("Far Away", "Uzak Şehir", "المدينة البعيدة");
        }

        [TestCase("pageNumber")]
        [TestCase("count")]
        [TestCase("pageSize")]
        public void should_reject_missing_pagination_fields_even_on_an_empty_first_page(string field)
        {
            _response = page => { var response = Page(page, false); response.Remove(field); return response; };

            Action act = () => Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_reject_missing_result_arrays()
        {
            _response = page => { var response = Page(page, false); response.Remove("productList"); return response; };

            Action act = () => Subject.Search("shahid", new List<string> { "المدينة البعيدة" });

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
