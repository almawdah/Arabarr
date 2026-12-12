using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class series_metadata_aliasesFixture : MigrationTest<series_metadata_aliases>
    {
        [Test]
        public void should_add_alias_storage_without_changing_an_existing_series()
        {
            using var db = WithDapperMigrationTestDb(c =>
            {
                c.Insert.IntoTable("Series").Row(new
                {
                    TvdbId = 446563,
                    TvRageId = 0,
                    TvMazeId = 0,
                    Title = "Mehmed: Sultan of Conquerors",
                    CleanTitle = "mehmedsultanconquerors",
                    Status = 0,
                    Images = "[]",
                    Path = "/data/Series/Mehmed",
                    Monitored = true,
                    SeasonFolder = true,
                    Runtime = 120,
                    SeriesType = 0,
                    UseSceneNumbering = false,
                    OriginalLanguage = 1
                });
            });

            db.QuerySingle<bool>("""
                SELECT "Monitored" FROM "Series"
                WHERE "TvdbId" = 446563 AND "MetadataAliases" IS NULL
                """).Should().BeTrue();
        }
    }
}
