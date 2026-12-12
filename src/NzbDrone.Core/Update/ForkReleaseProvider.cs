using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Serializer;

namespace NzbDrone.Core.Update
{
    public interface IForkReleaseProvider
    {
        bool IsEnabled { get; }
        List<UpdatePackage> GetReleases();
    }

    public class ForkReleaseProvider : IForkReleaseProvider
    {
        private readonly IDiskProvider _diskProvider;
        private readonly string _path;

        public ForkReleaseProvider(IAppFolderInfo appFolderInfo, IDiskProvider diskProvider)
        {
            _diskProvider = diskProvider;
            _path = Path.Combine(appFolderInfo.StartUpFolder, "fork-release-history.json");
        }

        public bool IsEnabled => _diskProvider.FileExists(_path);

        public List<UpdatePackage> GetReleases()
        {
            var releases = Json.Deserialize<List<UpdatePackage>>(_diskProvider.ReadAllText(_path));
            if (releases == null || releases.Count == 0 || releases.Any(r => r.Version == null || r.ReleaseDate == default || r.Changes == null) ||
                releases.GroupBy(r => r.Version).Any(g => g.Count() > 1))
            {
                throw new InvalidOperationException("The bundled fork release history is invalid.");
            }

            return releases;
        }
    }
}
