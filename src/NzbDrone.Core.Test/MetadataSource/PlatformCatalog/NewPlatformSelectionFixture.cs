using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.PlatformCatalog;

namespace NzbDrone.Core.Test.MetadataSource.PlatformCatalog
{
    [TestFixture]
    public class NewPlatformSelectionFixture
    {
        [TestCase("hilalplay:the-circle")]
        [TestCase("starzplay:702417960125")]
        public void should_recognize_new_external_episode_orders(string selection)
        {
            PlatformEpisodeCatalogSelection.IsExternal(selection).Should().BeTrue();
            PlatformEpisodeCatalogSelection.IsValid(selection).Should().BeTrue();
        }

        [TestCase("hilalplay:../other")]
        [TestCase("hilalplay:bad?code")]
        [TestCase("starzplay:1/2")]
        [TestCase("starzplay:0")]
        public void should_reject_invalid_catalogue_identifiers(string selection)
        {
            PlatformEpisodeCatalogSelection.IsExternal(selection).Should().BeTrue();
            PlatformEpisodeCatalogSelection.IsValid(selection).Should().BeFalse();
        }
    }
}
