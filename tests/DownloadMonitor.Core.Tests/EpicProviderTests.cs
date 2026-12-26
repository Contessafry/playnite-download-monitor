using System.Linq;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class EpicProviderTests
    {
        [Fact]
        public void IncompleteManifestIsActiveWithoutPercentage()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\Manifests");
            fs.AddFile("C:\\Manifests\\abc.item", @"{
  ""AppName"": ""Fortnite"",
  ""DisplayName"": ""Fortnite"",
  ""InstallLocation"": ""C:\\Games\\Fortnite"",
  ""InstallSize"": 9000,
  ""bIsIncompleteInstall"": true
}");
            var item = Assert.Single(new EpicDownloadProvider(fs, new FakeClock(), "C:\\Manifests", "C:\\Manifests\\Pending", null).Poll());
            Assert.Equal("Fortnite", item.StoreGameId);
            Assert.Null(item.Progress);
            Assert.True(item.IsEstimate);
            Assert.Equal(DownloadKind.Install, item.Kind);
            Assert.Equal(DownloadPhase.Queued, item.Phase);
        }

        [Fact]
        public void PendingSidecarMarksInstalledGameAsUpdating()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\Manifests");
            fs.AddDirectory("C:\\Manifests\\Pending");
            fs.AddDirectory("C:\\Games\\Hades");
            fs.AddFile("C:\\Manifests\\hades.item", @"{
  ""AppName"": ""Hades"",
  ""DisplayName"": ""Hades"",
  ""InstallLocation"": ""C:\\Games\\Hades"",
  ""InstallationGuid"": ""guid-1"",
  ""InstallSize"": 100,
  ""bIsIncompleteInstall"": false
}");
            fs.AddFile("C:\\Manifests\\Pending\\guid-1.item", @"{
  ""AppName"": ""Hades"",
  ""DisplayName"": ""Hades"",
  ""InstallLocation"": ""C:\\Games\\Hades"",
  ""InstallationGuid"": ""guid-1""
}");
            var item = Assert.Single(new EpicDownloadProvider(fs, new FakeClock(), "C:\\Manifests", "C:\\Manifests\\Pending", null).Poll());
            Assert.Equal(DownloadKind.Update, item.Kind);
            Assert.Null(item.Progress);
            Assert.Equal(DownloadPhase.Queued, item.Phase);
        }

        [Fact]
        public void LogStartAndCompleteToggleActiveState()
        {
            var started = EpicDownloadProvider.ParseLogText(
                "[2026.02.24] LogBuildPatchServices: Starting Installation of \"Hades\" AppName:Hades");
            Assert.True(started.IsActive);
            Assert.Equal(DownloadPhase.Downloading, started.Phase);

            var finished = EpicDownloadProvider.ParseLogText(
                "[2026.02.24] LogBuildPatchServices: Starting Installation\n" +
                "[2026.02.24] LogBuildPatchServices: Staged install complete\n" +
                "[2026.02.24] LogBuildPatchServices: Verify stage complete");
            Assert.False(finished.IsActive);
            Assert.Equal(DownloadPhase.Completed, finished.Phase);
        }

        [Fact]
        public void LogActivityWithoutManifestStillDoesNotCrash()
        {
            var fs = new MemoryFileSystem();
            fs.AddFile("C:\\EpicGamesLauncher.log", "LogBuildPatchServices: Starting Installation of \"Hades\"");
            var items = new EpicDownloadProvider(fs, new FakeClock(), "C:\\Missing", "C:\\Missing\\Pending", "C:\\EpicGamesLauncher.log").Poll();
            Assert.Empty(items);
        }
    }
}
