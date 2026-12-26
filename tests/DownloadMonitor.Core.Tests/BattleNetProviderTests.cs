using System.Linq;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class BattleNetProviderTests
    {
        [Fact]
        public void ParsesInstallProgressJson()
        {
            var json = @"{
  ""installed"": true,
  ""progress"": 0.788332,
  ""download_rate"": 6336703.52,
  ""paused"": false,
  ""download_total"": [100, 200],
  ""download_current"": [50, 50],
  ""download_remaining"": 200
}";
            var status = BattleNetDownloadProvider.ParseInstall("wow", json, new FakeClock().UtcNow);
            Assert.NotNull(status);
            Assert.Equal(DownloadKind.Update, status!.Kind);
            Assert.Equal(0.788332, status.Progress);
            Assert.Equal(100, status.BytesDone);
            Assert.Equal(300, status.BytesTotal);
            Assert.Equal(6336703.52, status.BytesPerSecond);
        }

        [Fact]
        public void ForbiddenAgentFallsBackWithoutThrowing()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\ProgramData\\Battle.net\\Agent");
            fs.AddFile("C:\\ProgramData\\Battle.net\\Agent\\product.db", "wow");
            var http = new FakeHttp();
            http.Set("http://127.0.0.1:1120/agent", 200, "{\"authorization\":\"tok\"}");
            http.Set("http://127.0.0.1:1120/install/wow", 403, "forbidden");
            var provider = new BattleNetDownloadProvider(fs, http, new FakeClock(), "C:\\ProgramData\\Battle.net\\Agent");
            var items = provider.Poll();
            Assert.Empty(items);
            Assert.True(provider.LastAgentForbidden);
        }

        [Fact]
        public void ConnectionRefusedFallsBackWithoutThrowing()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\Agent");
            var http = new FakeHttp();
            var provider = new BattleNetDownloadProvider(fs, http, new FakeClock(), "C:\\Agent");
            Assert.Empty(provider.Poll());
        }

        [Fact]
        public void ReadsActiveInstallFromAgent()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\Agent");
            fs.AddFile("C:\\Agent\\.build.info", "Branch!STRING:0|Product!STRING:0\neu|wow\n");
            var http = new FakeHttp();
            http.Set("http://127.0.0.1:1120/agent", 200, "{\"authorization\":\"tok\"}");
            http.Set("http://127.0.0.1:1120/install/wow", 200, "{\"installed\":false,\"progress\":0.5,\"paused\":false,\"download_rate\":10,\"download_total\":[100],\"download_current\":[50]}");
            http.Set("http://127.0.0.1:1120/game/wow", 200, "{\"install_dir\":\"C:/Games/WoW\",\"installed\":false,\"update_progress\":0.5}");
            var item = Assert.Single(new BattleNetDownloadProvider(fs, http, new FakeClock(), "C:\\Agent").Poll());
            Assert.Equal("wow", item.StoreGameId);
            Assert.Equal(DownloadKind.Install, item.Kind);
            Assert.Equal(0.5, item.Progress);
            Assert.Contains("WoW", item.InstallDirectory);
        }
    }
}
