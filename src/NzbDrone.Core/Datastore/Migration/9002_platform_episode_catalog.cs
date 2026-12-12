using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // Experimental fork schema. Never open a production database with this build.
    [Migration(9002)]
    public class platform_episode_catalog : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Series").AddColumn("ExternalEpisodeCatalog").AsString().Nullable();
            Alter.Table("Episodes").AddColumn("ExternalEpisodeId").AsString().Nullable();
            Alter.Table("Episodes").AddColumn("AirDateIsEstimated").AsBoolean().NotNullable().WithDefaultValue(false);
        }
    }
}
