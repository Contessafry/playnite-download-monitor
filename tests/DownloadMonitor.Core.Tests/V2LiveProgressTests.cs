using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class V2LiveProgressTests
    {
        [Fact]
        public void SteamStaleAcfUsesLogAndIoDeltaAcrossTicks()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "4000", Manifest("4000", "Garry's Mod", "1048576", "GarrysMod", 10_000_000, 0, 0, 0));
            fs.AddDirectory("C:\\Steam\\logs");
            fs.AddFile("C:\\Steam\\logs\\content_log.txt",
                "[2026-12-25 12:00:00] AppID 4000 update started : download 0/10000000, store 0/0, reuse 0/0, delta 0/0, stage 0/0\n" +
                "[2026-12-25 12:00:00] AppID 4000 state changed : Update Running,Downloading,\n" +
                "[2026-12-25 12:00:00] Current download rate: 16.000 Mbps\n");
            fs.AddDirectory("C:\\Steam\\steamapps\\downloading\\4000");
            fs.AddBinaryFile("C:\\Steam\\steamapps\\downloading\\4000\\chunk.bin", 10_000_000, clock.UtcNow);

            var io = new FakeIo();
            var provider = new SteamDownloadProvider(fs, clock, "C:\\Steam", ioSampler: io);
            var first = Assert.Single(provider.Poll());
            Assert.Equal(DownloadPhase.Downloading, first.Phase);
            Assert.True(first.IsActivelyTransferring);
            Assert.True(first.Progress < 0.05);

            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            io.WriteTransferCount += 3_000_000;
            fs.AddFile("C:\\Steam\\logs\\content_log.txt",
                "[2026-12-25 12:00:00] AppID 4000 update started : download 0/10000000, store 0/0, reuse 0/0, delta 0/0, stage 0/0\n" +
                "[2026-12-25 12:00:00] AppID 4000 state changed : Update Running,Downloading,\n" +
                "[2026-12-25 12:00:00] Current download rate: 16.000 Mbps\n" +
                "[2026-12-25 12:00:02] Current download rate: 16.000 Mbps\n");

            var second = Assert.Single(provider.Poll());
            Assert.Equal(3_000_000, second.BytesDone);
            Assert.True(second.Progress > first.Progress);
            Assert.True(second.BytesPerSecond.HasValue);
            Assert.True(second.BytesPerSecond!.Value > 0);
            Assert.True(second.EtaSeconds.HasValue);
            Assert.True(second.EtaSeconds!.Value > 0);
        }

        [Fact]
        public void SteamQueuedZeroPercentIsNotActive()
        {
            var fs = new MemoryFileSystem();
            SeedSteam(fs, "730", Manifest("730", "CS2", "2", "Counter-Strike Global Offensive", 8000, 0, 0, 0));
            var item = Assert.Single(new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll());
            Assert.Equal(DownloadPhase.Queued, item.Phase);
            Assert.False(item.IsActivelyTransferring);

            var state = new DownloadMonitorState();
            state.Replace(new[] { item });
            Assert.False(state.HasActive);
            Assert.Empty(state.GetActiveSnapshot());
            Assert.Single(state.GetQueuedSnapshot());
            Assert.Single(state.GetSnapshot());
        }

        [Fact]
        public void CompletedDownloadDisappearsImmediately()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "4000", Manifest("4000", "Garry's Mod", "1048576", "GarrysMod", 1000, 400, 0, 0));
            var catalog = new StaticCatalog();
            var gameId = Guid.Parse("11111111-1111-1111-1111-111111111111");
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = gameId,
                Store = StoreKind.Steam,
                StoreGameId = "4000",
                Name = "Garry's Mod",
                InstallDirectory = "C:\\Steam\\steamapps\\common\\GarrysMod"
            });

            var steam = new SteamDownloadProvider(fs, clock, "C:\\Steam");
            var fallback = new SystemFallbackProvider(fs, clock, catalog);
            var state = new DownloadMonitorState();
            var orchestrator = new DownloadMonitorOrchestrator(new IDownloadProvider[] { steam }, fallback, catalog, state);
            orchestrator.Publish(orchestrator.PollOnce());
            Assert.True(state.HasActive);
            Assert.NotNull(state.ForGame(gameId));

            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_4000.acf", Manifest("4000", "Garry's Mod", "4", "GarrysMod", 1000, 1000, 1000, 1000));
            orchestrator.Publish(orchestrator.PollOnce());
            Assert.False(state.HasActive);
            Assert.Null(state.ForGame(gameId));
            Assert.Empty(state.GetSnapshot());
            Assert.Empty(state.Active);
        }

        [Fact]
        public void EpicLiveLogAndStagingGrowthUpdateProgress()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            fs.AddDirectory("C:\\Manifests");
            fs.AddDirectory("C:\\Games\\Hades");
            fs.AddDirectory("C:\\Games\\Hades\\.egstore\\bps");
            fs.AddFile("C:\\Manifests\\hades.item", @"{
  ""AppName"": ""Hades"",
  ""DisplayName"": ""Hades"",
  ""InstallLocation"": ""C:\\Games\\Hades"",
  ""StagingLocation"": ""C:\\Games\\Hades\\.egstore"",
  ""InstallSize"": 10000000,
  ""bIsIncompleteInstall"": true
}");
            fs.AddFile("C:\\EpicGamesLauncher.log",
                "[2026.12.25] LogBuildPatchServices: Starting Installation of \"Hades\" AppName:Hades\n");
            fs.AddBinaryFile("C:\\Games\\Hades\\.egstore\\bps\\chunk", 500_000, clock.UtcNow);

            var provider = new EpicDownloadProvider(fs, clock, "C:\\Manifests", "C:\\Manifests\\Pending", "C:\\EpicGamesLauncher.log");
            var first = Assert.Single(provider.Poll());
            Assert.Equal(DownloadPhase.Downloading, first.Phase);
            Assert.True(first.IsActivelyTransferring);

            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            fs.AddBinaryFile("C:\\Games\\Hades\\.egstore\\bps\\chunk", 2_000_000, clock.UtcNow);
            fs.AddFile("C:\\EpicGamesLauncher.log",
                "[2026.12.25] LogBuildPatchServices: Starting Installation of \"Hades\" AppName:Hades\n" +
                "[2026.12.25] LogBuildPatchServices: Progress: 20.0% Download 12.5 MB/s\n");
            var second = Assert.Single(provider.Poll());
            Assert.True(second.Progress.HasValue);
            Assert.True(second.Progress!.Value > 0);
            Assert.True(second.BytesPerSecond.HasValue);
            Assert.True(second.BytesPerSecond!.Value > 0);
        }

        [Fact]
        public void BattleNetForbiddenFallsBackToFolderGrowth()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            fs.AddDirectory("C:\\Agent");
            fs.AddFile("C:\\Agent\\.build.info", "Branch!STRING:0|Product!STRING:0\neu|wow\n");
            fs.AddDirectory("C:\\Games\\WoW");
            fs.AddBinaryFile("C:\\Games\\WoW\\data.bin", 1000, clock.UtcNow.AddMinutes(-2));

            var catalog = new StaticCatalog();
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = Guid.NewGuid(),
                Store = StoreKind.BattleNet,
                StoreGameId = "wow",
                Name = "World of Warcraft",
                InstallDirectory = "C:\\Games\\WoW",
                InstallSize = 10_000_000,
                IsInstalled = true
            });

            var http = new FakeHttp();
            http.Set("http://127.0.0.1:1120/agent", 403, "forbidden");
            var provider = new BattleNetDownloadProvider(fs, http, clock, "C:\\Agent", catalog: catalog);
            Assert.Empty(provider.Poll());
            Assert.True(provider.LastAgentForbidden);

            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            fs.AddBinaryFile("C:\\Games\\WoW\\data.bin", 1000 + 256 * 1024, clock.UtcNow);
            var item = Assert.Single(provider.Poll());
            Assert.True(item.IsEstimate);
            Assert.Equal(DownloadPhase.Downloading, item.Phase);
            Assert.True(provider.LastAgentForbidden);
        }

        [Fact]
        public void XboxAndRiotSeparateActiveFromQueued()
        {
            var catalog = new StaticCatalog();
            var xboxId = Guid.NewGuid();
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = xboxId,
                Store = StoreKind.Xbox,
                StoreGameId = "Microsoft.Halo_8wekyb3d8bbwe",
                Name = "Halo",
                InstallDirectory = "C:\\XboxGames\\Halo\\Content",
                IsInstalled = false
            });
            var source = new StaticDo
            {
                Json = "[{\"FileId\":\"Microsoft.Halo_8wekyb3d8bbwe\",\"Status\":\"Queued\",\"FileSize\":1000,\"TotalBytesDownloaded\":0,\"SourceURL\":\"https://example/halo\"}]"
            };
            var xboxQueued = Assert.Single(new XboxDownloadProvider(new MemoryFileSystem(), new FakeClock(), source, catalog, null).Poll());
            Assert.Equal(DownloadPhase.Queued, xboxQueued.Phase);
            Assert.False(xboxQueued.IsActivelyTransferring);

            source.Json = "[{\"FileId\":\"Microsoft.Halo_8wekyb3d8bbwe\",\"Status\":\"Downloading\",\"FileSize\":1000,\"TotalBytesDownloaded\":250,\"SourceURL\":\"https://example/halo\"}]";
            var xboxActive = Assert.Single(new XboxDownloadProvider(new MemoryFileSystem(), new FakeClock(), source, catalog, null).Poll());
            Assert.Equal(DownloadPhase.Downloading, xboxActive.Phase);
            Assert.True(xboxActive.IsActivelyTransferring);

            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            fs.AddDirectory("C:\\Riot Games\\VALORANT\\live");
            fs.AddBinaryFile("C:\\Riot Games\\VALORANT\\live\\pak.bin", 1000, clock.UtcNow.AddMinutes(-3));
            fs.AddFile("C:\\ProgramData\\Riot Games\\RiotClientInstalls.json",
                "{\"associated_client\":{\"C:/Riot Games/VALORANT/live/\":\"C:/Riot Games/Riot Client/RiotClientServices.exe\"}}");
            fs.AddDirectory("C:\\ProgramData\\Riot Games\\Metadata\\valorant.live");
            fs.AddFile("C:\\ProgramData\\Riot Games\\Metadata\\valorant.live\\valorant.live.product_settings.yaml",
                "product_install_full_path: \"C:/Riot Games/VALORANT/live\"\n");

            var riot = new RiotDownloadProvider(fs, clock, "C:\\ProgramData\\Riot Games\\RiotClientInstalls.json", "C:\\ProgramData\\Riot Games\\Metadata");
            Assert.Empty(riot.Poll());
            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            fs.AddBinaryFile("C:\\Riot Games\\VALORANT\\live\\pak.bin", 1000 + 256 * 1024, clock.UtcNow);
            var riotActive = Assert.Single(riot.Poll());
            Assert.True(riotActive.IsActivelyTransferring);
        }

        [Fact]
        public void MalformedManifestAndLockedReadsDoNotThrow()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\Steam\\steamapps");
            fs.AddFile("C:\\Steam\\steamapps\\libraryfolders.vdf", "\"libraryfolders\"\n{\n}\n");
            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_1.acf", "not a valid vdf {{{");
            var steam = new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam");
            Assert.Empty(steam.Poll());

            var throwing = new ThrowingFileSystem(fs, "C:\\Steam\\steamapps\\appmanifest_1.acf");
            var locked = new SteamDownloadProvider(throwing, new FakeClock(), "C:\\Steam");
            Assert.Empty(locked.Poll());
        }

        [Fact]
        public void OrchestratorSurvivesNullCatalogAndConcurrentPublish()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            var catalog = new ThrowingCatalog();
            var steam = new SteamDownloadProvider(fs, clock, "C:\\Missing");
            var fallback = new SystemFallbackProvider(fs, clock, catalog);
            var state = new DownloadMonitorState();
            var orchestrator = new DownloadMonitorOrchestrator(new IDownloadProvider[] { steam }, fallback, catalog, state);
            var snapshot = orchestrator.PollOnce();
            Assert.Empty(snapshot);

            Parallel.For(0, 20, _ =>
            {
                state.Replace(new[]
                {
                    new DownloadStatus
                    {
                        Store = StoreKind.Steam,
                        StoreGameId = "1",
                        Name = "Game",
                        Phase = DownloadPhase.Downloading,
                        Progress = 0.2,
                        UpdatedAt = DateTime.UtcNow
                    }
                });
                var snapshot = state.GetSnapshot();
                var missing = state.ForGame(Guid.NewGuid());
                Assert.NotNull(snapshot);
                Assert.Null(missing);
            });
        }

        [Fact]
        public void IncrementalLogTailReadsOnlyAppendedBytes()
        {
            var fs = new MemoryFileSystem();
            fs.AddFile("C:\\logs\\content_log.txt", "one\n");
            var tail = new IncrementalLogTail(1024);
            var first = tail.ReadNewLines(fs, "C:\\logs\\content_log.txt");
            Assert.Contains(first, line => line.Contains("one"));
            fs.AddFile("C:\\logs\\content_log.txt", "one\ntwo\n");
            var second = tail.ReadNewLines(fs, "C:\\logs\\content_log.txt");
            Assert.Contains(second, line => line.Contains("two"));
            Assert.DoesNotContain(second, line => line == "one");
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

        private sealed class FakeIo : IProcessIoSampler
        {
            public long WriteTransferCount { get; set; }

            public ProcessIoSnapshot Sample(System.Collections.Generic.IReadOnlyList<string> processNames)
            {
                return new ProcessIoSnapshot(0, WriteTransferCount, 0);
            }
        }

        private sealed class ThrowingCatalog : IGameCatalog
        {
            public System.Collections.Generic.IReadOnlyList<GameMatchInput> GetGames()
            {
                throw new InvalidOperationException("database not ready");
            }
        }

        private sealed class ThrowingFileSystem : IFileSystem
        {
            private readonly IFileSystem _inner;
            private readonly string _locked;

            public ThrowingFileSystem(IFileSystem inner, string locked)
            {
                _inner = inner;
                _locked = locked;
            }

            public bool FileExists(string path) => _inner.FileExists(path);
            public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

            public string ReadAllText(string path)
            {
                if (string.Equals(path, _locked, StringComparison.OrdinalIgnoreCase) ||
                    path.Replace('/', '\\').EndsWith("appmanifest_1.acf", StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("locked");
                }

                return _inner.ReadAllText(path);
            }

            public string ReadTail(string path, int maxBytes) => _inner.ReadTail(path, maxBytes);
            public string ReadFromOffset(string path, long offset, out long newOffset) => _inner.ReadFromOffset(path, offset, out newOffset);
            public System.Collections.Generic.IReadOnlyList<string> EnumerateFiles(string directory, string searchPattern, bool recursive) => _inner.EnumerateFiles(directory, searchPattern, recursive);
            public System.Collections.Generic.IReadOnlyList<string> EnumerateDirectories(string directory) => _inner.EnumerateDirectories(directory);
            public bool TryGetFileMetrics(string path, out long length, out DateTime lastWriteUtc) => _inner.TryGetFileMetrics(path, out length, out lastWriteUtc);
            public DirectoryMetrics GetDirectoryMetrics(string directory) => _inner.GetDirectoryMetrics(directory);
        }
    }
}
