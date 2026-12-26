using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class V21LiveProgressTests
    {
        private const string NineKingsLogStart =
            "[2026-12-26 19:09:19] AppID 2784470 preallocated 15 files (217 MB)\n" +
            "[2026-12-26 19:09:19] AppID 2784470 update started : download 0/130144320, store 0/0, reuse 0/0, delta 0/0, stage 0/228762905\n" +
            "[2026-12-26 19:09:19] AppID 2784470 App update changed : Running Update,Downloading,Staging,\n" +
            "[2026-12-26 19:09:19] Downloading 254 chunks for depot 2784471 (1974620550131068302)\n";

        private const string NineKingsLogCommitting =
            NineKingsLogStart +
            "[2026-12-26 19:09:26] AppID 2784470 App update changed : Running Update,Committing,\n";

        private const string NineKingsLogDone =
            NineKingsLogCommitting +
            "[2026-12-26 19:09:27] AppID 2784470 App update changed : None\n";

        [Fact]
        public void NineKingsReplayAdvancesEverySecondAndDisappearsOnComplete()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock { UtcNow = new DateTime(2026, 12, 26, 19, 9, 19, DateTimeKind.Utc) };
            SeedSteam(fs, "2784470", Manifest("2784470", "9 Kings", "1048576", "9Kings", 130144320, 0, 228762905, 0));
            fs.AddDirectory("C:\\Steam\\logs");
            fs.AddFile("C:\\Steam\\logs\\content_log.txt", NineKingsLogStart);
            fs.AddDirectory("C:\\Steam\\steamapps\\downloading\\2784470");
            fs.AddBinaryFile("C:\\Steam\\steamapps\\downloading\\2784470\\pak.bin", 217L * 1024 * 1024, clock.UtcNow);

            var io = new FakeProcessIoSampler();
            var provider = new SteamDownloadProvider(fs, clock, "C:\\Steam", ioSampler: io);

            var first = Assert.Single(provider.Poll());
            Assert.Equal(DownloadPhase.Downloading, first.Phase);
            Assert.True(first.IsActivelyTransferring);
            Assert.True(first.Progress.HasValue);
            Assert.True(first.Progress!.Value < 0.05);
            Assert.NotEqual(1d, first.Progress.Value);
            Assert.Equal(228762905, first.BytesTotal);

            DownloadStatus? previous = first;
            for (var tick = 1; tick <= 6; tick++)
            {
                clock.UtcNow = clock.UtcNow.AddSeconds(1);
                io.WriteTransferCount += 20_000_000;
                var current = Assert.Single(provider.Poll());
                Assert.True(current.Progress.HasValue);
                Assert.True(current.Progress!.Value > previous!.Progress!.Value);
                Assert.True(current.Progress.Value <= 0.99);
                Assert.True(current.BytesPerSecond.HasValue);
                Assert.True(current.BytesPerSecond!.Value > 0);
                Assert.True(current.EtaSeconds.HasValue);
                Assert.True(current.EtaSeconds!.Value > 0);
                previous = current;
            }

            fs.AddFile("C:\\Steam\\logs\\content_log.txt", NineKingsLogCommitting);
            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 5_000_000;
            var committing = Assert.Single(provider.Poll());
            Assert.Equal(DownloadPhase.Staging, committing.Phase);
            Assert.True(committing.Progress.HasValue);
            Assert.True(committing.Progress!.Value <= 0.99);
            Assert.True(committing.Progress.Value >= 0.99 - 0.0001);

            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_2784470.acf", Manifest("2784470", "9 Kings", "4", "9Kings", 130144320, 130144320, 228762905, 228762905));
            fs.AddFile("C:\\Steam\\logs\\content_log.txt", NineKingsLogDone);
            Assert.Empty(provider.Poll());
        }

        [Fact]
        public void PreallocatedDownloadingFolderDoesNotJumpToHundredPercent()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "2784470", Manifest("2784470", "9 Kings", "1048576", "9Kings", 130144320, 0, 0, 0));
            fs.AddDirectory("C:\\Steam\\logs");
            fs.AddFile("C:\\Steam\\logs\\content_log.txt", NineKingsLogStart);
            fs.AddDirectory("C:\\Steam\\steamapps\\downloading\\2784470");
            fs.AddBinaryFile("C:\\Steam\\steamapps\\downloading\\2784470\\pak.bin", 217L * 1024 * 1024, clock.UtcNow);

            var item = Assert.Single(new SteamDownloadProvider(fs, clock, "C:\\Steam").Poll());
            Assert.True(item.Progress.HasValue);
            Assert.True(item.Progress!.Value < 0.05);
            Assert.True(!item.BytesDone.HasValue || item.BytesDone.Value < 10_000_000);
        }

        [Fact]
        public void AuthoritativeAcfFlushReanchorsWithoutDoubleCounting()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "4000", Manifest("4000", "Garry's Mod", "1048576", "GarrysMod", 0, 0, 100_000_000, 0));
            fs.AddDirectory("C:\\Steam\\logs");
            fs.AddFile("C:\\Steam\\logs\\content_log.txt",
                "[2026-12-25 12:00:00] AppID 4000 update started : download 0/50000000, store 0/0, reuse 0/0, delta 0/0, stage 0/100000000\n" +
                "[2026-12-25 12:00:00] AppID 4000 App update changed : Running Update,Downloading,Staging,\n");

            var io = new FakeProcessIoSampler();
            var provider = new SteamDownloadProvider(fs, clock, "C:\\Steam", ioSampler: io);
            provider.Poll();

            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 10_000_000;
            var afterIo = Assert.Single(provider.Poll());
            Assert.Equal(10_000_000, afterIo.BytesDone);

            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 10_000_000;
            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_4000.acf", Manifest("4000", "Garry's Mod", "1048576", "GarrysMod", 0, 0, 100_000_000, 40_000_000));
            var reanchored = Assert.Single(provider.Poll());
            Assert.Equal(40_000_000, reanchored.BytesDone);

            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 5_000_000;
            var continued = Assert.Single(provider.Poll());
            Assert.Equal(45_000_000, continued.BytesDone);
            Assert.True(continued.Progress!.Value <= 0.99);
        }

        [Fact]
        public void IoFallbackAdvancesEpicBattleNetAndRiotWhenManifestsAreStale()
        {
            var clock = new FakeClock();
            var io = new FakeProcessIoSampler();

            var epicFs = new MemoryFileSystem();
            epicFs.AddDirectory("C:\\Manifests");
            epicFs.AddDirectory("C:\\Games\\Hades");
            epicFs.AddDirectory("C:\\Games\\Hades\\.egstore\\bps");
            epicFs.AddFile("C:\\Manifests\\hades.item", @"{
  ""AppName"": ""Hades"",
  ""DisplayName"": ""Hades"",
  ""InstallLocation"": ""C:\\Games\\Hades"",
  ""StagingLocation"": ""C:\\Games\\Hades\\.egstore"",
  ""InstallSize"": 10000000,
  ""bIsIncompleteInstall"": true
}");
            epicFs.AddFile("C:\\EpicGamesLauncher.log",
                "[2026.12.25] LogBuildPatchServices: Starting Installation of \"Hades\" AppName:Hades\n");
            epicFs.AddBinaryFile("C:\\Games\\Hades\\.egstore\\bps\\chunk", 500_000, clock.UtcNow);
            var epic = new EpicDownloadProvider(epicFs, clock, "C:\\Manifests", "C:\\Manifests\\Pending", "C:\\EpicGamesLauncher.log", ioSampler: io);
            var epicFirst = Assert.Single(epic.Poll());
            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 1_000_000;
            var epicSecond = Assert.Single(epic.Poll());
            Assert.True(epicSecond.BytesDone > epicFirst.BytesDone);
            Assert.True(epicSecond.BytesPerSecond > 0);

            var bnetFs = new MemoryFileSystem();
            bnetFs.AddDirectory("C:\\Agent");
            bnetFs.AddFile("C:\\Agent\\.build.info", "Branch!STRING:0|Product!STRING:0\neu|wow\n");
            var http = new FakeHttp();
            http.Set("http://127.0.0.1:1120/agent", 200, "{\"authorization\":\"t\"}");
            http.Set("http://127.0.0.1:1120/install/wow", 200, "{\"paused\":false,\"progress\":0.10,\"installed\":false,\"download_rate\":0,\"download_current\":[1000000],\"download_total\":[10000000]}");
            http.Set("http://127.0.0.1:1120/game/wow", 200, "{\"install_dir\":\"C:\\\\Games\\\\WoW\",\"installed\":false}");
            var battleNet = new BattleNetDownloadProvider(bnetFs, http, clock, "C:\\Agent", ioSampler: io);
            var bnetFirst = Assert.Single(battleNet.Poll());
            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 500_000;
            var bnetSecond = Assert.Single(battleNet.Poll());
            Assert.True(bnetSecond.BytesDone > bnetFirst.BytesDone);

            var riotFs = new MemoryFileSystem();
            riotFs.AddDirectory("C:\\Riot Games\\VALORANT\\live");
            riotFs.AddBinaryFile("C:\\Riot Games\\VALORANT\\live\\pak.bin", 1000, clock.UtcNow.AddMinutes(-3));
            riotFs.AddFile("C:\\ProgramData\\Riot Games\\RiotClientInstalls.json",
                "{\"associated_client\":{\"C:/Riot Games/VALORANT/live/\":\"C:/Riot Games/Riot Client/RiotClientServices.exe\"}}");
            riotFs.AddDirectory("C:\\ProgramData\\Riot Games\\Metadata\\valorant.live");
            riotFs.AddFile("C:\\ProgramData\\Riot Games\\Metadata\\valorant.live\\valorant.live.product_settings.yaml",
                "product_install_full_path: \"C:/Riot Games/VALORANT/live\"\n");
            var riot = new RiotDownloadProvider(riotFs, clock, "C:\\ProgramData\\Riot Games\\RiotClientInstalls.json", "C:\\ProgramData\\Riot Games\\Metadata", ioSampler: io);
            Assert.Empty(riot.Poll());
            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            riotFs.AddBinaryFile("C:\\Riot Games\\VALORANT\\live\\pak.bin", 1000 + 256 * 1024, clock.UtcNow);
            var riotFirst = Assert.Single(riot.Poll());
            clock.UtcNow = clock.UtcNow.AddSeconds(1);
            io.WriteTransferCount += 128 * 1024;
            var riotSecond = Assert.Single(riot.Poll());
            Assert.True(riotSecond.BytesDone > riotFirst.BytesDone);
        }

        [Fact]
        public void PropertyChangedFiresOnEachTickWhenProgressSpeedAndEtaChange()
        {
            var state = new DownloadMonitorState();
            var gameId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            state.Replace(new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "2784470",
                    PlayniteGameId = gameId,
                    Name = "9 Kings",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.10,
                    BytesDone = 10,
                    BytesTotal = 100,
                    BytesPerSecond = 5,
                    EtaSeconds = 18,
                    UpdatedAt = DateTime.UtcNow
                }
            });

            var item = Assert.Single(state.Active);
            var changed = new List<string>();
            item.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
            var stateChanged = new List<string>();
            state.PropertyChanged += (_, e) => stateChanged.Add(e.PropertyName ?? string.Empty);

            state.Replace(new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "2784470",
                    PlayniteGameId = gameId,
                    Name = "9 Kings",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.25,
                    BytesDone = 25,
                    BytesTotal = 100,
                    BytesPerSecond = 8,
                    EtaSeconds = 9,
                    UpdatedAt = DateTime.UtcNow.AddSeconds(1)
                }
            });

            Assert.Same(item, Assert.Single(state.Active));
            Assert.Contains(nameof(DownloadItemViewModel.Progress), changed);
            Assert.Contains(nameof(DownloadItemViewModel.BytesPerSecond), changed);
            Assert.Contains(nameof(DownloadItemViewModel.EtaSeconds), changed);
            Assert.Contains(nameof(DownloadMonitorState.Tick), stateChanged);
            Assert.Equal(0.25, item.Progress);
        }

        [Fact]
        public void ContentLogParsesNineKingsUpdateStartedAndAppUpdateChanged()
        {
            var state = new SteamContentLogState();
            var now = DateTime.UtcNow;
            foreach (var line in NineKingsLogStart.Split('\n'))
            {
                SteamContentLog.ApplyLine(state, line, now);
            }

            var app = state.Apps["2784470"];
            Assert.Equal(0, app.DownloadDone);
            Assert.Equal(130144320, app.DownloadTotal);
            Assert.Equal(0, app.StageDone);
            Assert.Equal(228762905, app.StageTotal);
            Assert.Equal(DownloadPhase.Downloading, app.Phase);
            Assert.False(app.Completed);

            SteamContentLog.ApplyLine(state, "[2026-12-26 19:09:26] AppID 2784470 App update changed : Running Update,Committing,", now);
            Assert.True(app.Committing);
            Assert.Equal(DownloadPhase.Staging, app.Phase);

            SteamContentLog.ApplyLine(state, "[2026-12-26 19:09:27] AppID 2784470 App update changed : None", now);
            Assert.True(app.Completed);
        }

        [Fact]
        public void WindowsSamplerReturnsZeroOnLinux()
        {
            var snapshot = WindowsProcessIoSampler.Instance.Sample(new[] { "steam" });
            Assert.Equal(0, snapshot.WriteTransferCount);
            Assert.Equal(0, snapshot.ReadTransferCount);
        }

        private static void SeedSteam(MemoryFileSystem fs, string appId, string manifest)
        {
            fs.AddDirectory("C:\\Steam\\steamapps");
            fs.AddFile("C:\\Steam\\steamapps\\libraryfolders.vdf", "\"libraryfolders\"\n{\n}\n");
            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_" + appId + ".acf", manifest);
        }

        private static string Manifest(
            string appId,
            string name,
            string flags,
            string installDir,
            long bytesToDownload,
            long bytesDownloaded,
            long bytesToStage,
            long bytesStaged)
        {
            return "\"AppState\"\n{\n" +
                   " \"appid\" \"" + appId + "\"\n" +
                   " \"name\" \"" + name + "\"\n" +
                   " \"StateFlags\" \"" + flags + "\"\n" +
                   " \"installdir\" \"" + installDir + "\"\n" +
                   " \"BytesToDownload\" \"" + bytesToDownload + "\"\n" +
                   " \"BytesDownloaded\" \"" + bytesDownloaded + "\"\n" +
                   " \"BytesToStage\" \"" + bytesToStage + "\"\n" +
                   " \"BytesStaged\" \"" + bytesStaged + "\"\n" +
                   "}\n";
        }

        private sealed class FakeProcessIoSampler : IProcessIoSampler
        {
            public long WriteTransferCount { get; set; }

            public ProcessIoSnapshot Sample(IReadOnlyList<string> processNames)
            {
                return new ProcessIoSnapshot(0, WriteTransferCount, 0);
            }
        }
    }
}
