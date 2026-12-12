using System;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.PlatformCatalog;
using NzbDrone.Test.Common;
using Sonarr.Api.V5.Series;
using Sonarr.Http.REST;

namespace NzbDrone.Api.Test.v5.PlatformCatalog
{
    [TestFixture]
    public class PlatformCatalogueLookupControllerFixture : TestBase<PlatformCatalogueLookupController>
    {
        [Test]
        public void should_allow_shahid_automatic_discovery()
        {
            var expected = new PlatformSeriesDiscoveryResult { Status = "matched", SelectedSelection = "shahid:49922793787969" };
            Mocker.GetMock<IPlatformSeriesDiscoveryService>().Setup(s => s.Discover(452840, "shahid")).Returns(expected);

            Subject.Lookup(452840, "shahid").Value.Should().BeSameAs(expected);
        }

        [TestCase(0, "noorplay")]
        [TestCase(-1, "primevideo")]
        [TestCase(288984, "https://untrusted.example")]
        public void should_reject_invalid_lookup_targets(int tvdbId, string platform)
        {
            Action act = () => Subject.Lookup(tvdbId, platform);

            act.Should().Throw<BadRequestException>();
        }
    }
}
