using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cloud;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Update;

namespace NzbDrone.Core.Test.UpdateTests
{
    [TestFixture]
    public class ForkUpdateRoutingFixture : CoreTest<UpdatePackageProvider>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ISonarrCloudRequestBuilder>(new SonarrCloudRequestBuilder());
            Mocker.GetMock<IPlatformInfo>().SetupGet(p => p.Version).Returns(new Version(10, 0, 14));
            // All remote calls are intercepted at the HTTP boundary.
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get<UpdatePackageAvailable>(It.IsAny<HttpRequest>()))
                .Throws(new Exception("Official update network must not be used by a fork package"));
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get<List<UpdatePackage>>(It.IsAny<HttpRequest>()))
                .Throws(new Exception("Official changes network must not be used by a fork package"));
            Mocker.GetMock<IForkReleaseProvider>().SetupGet(p => p.IsEnabled).Returns(true);
            Mocker.GetMock<IForkReleaseProvider>().Setup(p => p.GetReleases()).Returns(new List<UpdatePackage>
            {
                new UpdatePackage { Version = new Version(5, 0, 0, 1), Changes = new UpdateChanges { New = new List<string> { "Private fork changes" } } }
            });
        }

        [Test]
        public void should_never_offer_official_binary_updates_for_a_fork()
        {
            Subject.GetLatestUpdate("platform-preview", new Version(5, 0, 0, 1)).Should().BeNull();
        }

        [Test]
        public void should_use_the_bundled_changes_in_the_native_updates_api()
        {
            var changes = Subject.GetRecentUpdates("platform-preview", new Version(5, 0, 0, 1), null);

            changes.Should().ContainSingle().Which.Changes.New.Should().Contain("Private fork changes");
        }

        [Test]
        public void should_not_fall_back_to_official_updates_when_fork_history_is_invalid()
        {
            Mocker.GetMock<IForkReleaseProvider>().Setup(p => p.GetReleases()).Throws(new InvalidOperationException("invalid history"));

            Action act = () => Subject.GetRecentUpdates("platform-preview", new Version(5, 0, 0, 1), null);

            act.Should().Throw<InvalidOperationException>();
        }

        [Test]
        public void should_preserve_the_upstream_update_path_without_the_fork_marker()
        {
            Mocker.GetMock<IForkReleaseProvider>().SetupGet(p => p.IsEnabled).Returns(false);
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get<UpdatePackageAvailable>(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => new HttpResponse<UpdatePackageAvailable>(new HttpResponse(r, new HttpHeader(),
                    "{\"available\":true,\"updatePackage\":{\"version\":\"5.0.0.2\"}}")));

            Subject.GetLatestUpdate("main", new Version(5, 0, 0, 1)).Version.Should().Be(new Version(5, 0, 0, 2));
        }
    }
}
