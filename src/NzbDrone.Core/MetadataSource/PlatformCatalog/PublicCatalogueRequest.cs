using System;
using System.Diagnostics;
using System.Net;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    internal class PublicCatalogueRequest
    {
        private readonly IHttpClient _httpClient;
        private readonly Stopwatch _watch = Stopwatch.StartNew();

        public PublicCatalogueRequest(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public JToken Get(HttpRequestBuilder builder, string platform)
        {
            var remaining = TimeSpan.FromSeconds(75) - _watch.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new InvalidOperationException($"{platform} catalogue exceeded its time limit.");
            }

            var request = builder.Accept(HttpAccept.Json).Build();
            request.RequestTimeout = remaining < TimeSpan.FromSeconds(20) ? remaining : TimeSpan.FromSeconds(20);
            request.AllowAutoRedirect = false;
            request.SuppressHttpError = true;

            var response = _httpClient.Get(request);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException($"{platform} catalogue request failed (HTTP {(int)response.StatusCode}).");
            }

            return JToken.Parse(response.Content);
        }
    }
}
