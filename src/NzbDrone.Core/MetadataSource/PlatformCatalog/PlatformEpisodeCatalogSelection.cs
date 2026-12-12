using System;

namespace NzbDrone.Core.MetadataSource.PlatformCatalog
{
    public static class PlatformEpisodeCatalogSelection
    {
        public static bool SupportsLookup(string platform)
        {
            return platform is "shahid" or "noorplay" or "primevideo" or "hilalplay" or "starzplay";
        }

        public static bool IsExternal(string selection)
        {
            return ShahidEpisodeCatalogProvider.IsShahid(selection) ||
                   NoorPlayEpisodeCatalogProvider.IsNoorPlay(selection) ||
                   PrimeVideoEpisodeCatalogProvider.IsPrimeVideo(selection) ||
                   selection?.StartsWith(HilalPlayEpisodeCatalogProvider.Prefix, StringComparison.Ordinal) == true ||
                   selection?.StartsWith(StarzPlayEpisodeCatalogProvider.Prefix, StringComparison.Ordinal) == true;
        }

        public static bool IsValid(string selection)
        {
            return ShahidEpisodeCatalogProvider.IsValidSelection(selection) ||
                   NoorPlayEpisodeCatalogProvider.IsValidSelection(selection) ||
                   PrimeVideoEpisodeCatalogProvider.IsValidSelection(selection) ||
                   HilalPlayEpisodeCatalogProvider.IsValidSelection(selection) ||
                   StarzPlayEpisodeCatalogProvider.IsValidSelection(selection);
        }
    }
}
