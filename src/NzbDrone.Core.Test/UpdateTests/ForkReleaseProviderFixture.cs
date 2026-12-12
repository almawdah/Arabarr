using System;
using System.IO;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Update;

namespace NzbDrone.Core.Test.UpdateTests
{
    [TestFixture]
    public class ForkReleaseProviderFixture : CoreTest<ForkReleaseProvider>
    {
        private string _contents;
        private string _path;

        [SetUp]
        public void Setup()
        {
            _path = Path.Combine(TempFolder, "fork-release-history.json");
            _contents = "[{\"version\":\"5.0.0.1\",\"releaseDate\":\"2026-11-04T00:00:00Z\",\"changes\":{\"new\":[\"ترتيب المنصات\"],\"fixed\":[]}}]";
            Mocker.GetMock<IAppFolderInfo>().SetupGet(p => p.StartUpFolder).Returns(TempFolder);
            Mocker.GetMock<IDiskProvider>().Setup(p => p.FileExists(_path)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(p => p.ReadAllText(_path)).Returns(() => _contents);
        }

        [Test]
        public void should_load_the_bundled_fork_history()
        {
            Subject.IsEnabled.Should().BeTrue();
            var releases = Subject.GetReleases();

            releases.Should().ContainSingle(r => r.Version == new Version(5, 0, 0, 1));
            releases[0].Changes.New.Should().ContainSingle().Which.Should().Be("ترتيب المنصات");
        }

        [Test]
        public void should_disable_fork_mode_without_its_package_marker()
        {
            Mocker.GetMock<IDiskProvider>().Setup(p => p.FileExists(_path)).Returns(false);

            Subject.IsEnabled.Should().BeFalse();
        }

        [TestCase("[]")]
        [TestCase("null")]
        [TestCase("[{\"releaseDate\":\"2026-11-04T00:00:00Z\"}]")]
        public void should_reject_invalid_release_history(string contents)
        {
            _contents = contents;

            Action act = () => Subject.GetReleases();

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
