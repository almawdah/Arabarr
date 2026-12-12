using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using Sonarr.Http;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Series;

[V5ApiController("platformcatalog/lookup")]
public class PlatformCatalogueLookupController : Controller
{
    private readonly IPlatformSeriesDiscoveryService _discovery;

    public PlatformCatalogueLookupController(IPlatformSeriesDiscoveryService discovery)
    {
        _discovery = discovery;
    }

    [HttpGet]
    public Ok<PlatformSeriesDiscoveryResult> Lookup([FromQuery] int tvdbId, [FromQuery] string platform)
    {
        if (tvdbId <= 0 || !PlatformEpisodeCatalogSelection.SupportsLookup(platform))
        {
            throw new BadRequestException("A positive TVDB ID and supported platform are required.");
        }

        return TypedResults.Ok(_discovery.Discover(tvdbId, platform));
    }
}
