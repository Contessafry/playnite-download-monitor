using System;
using System.Linq;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class FallbackAndOrchestratorTests
    {
        [Fact]
        public void DetectsDirectoryGrowthAndEstimatesSpeed()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            var catalog = new StaticCatalog();
            var gameId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = gameId,
                Store = StoreKind.Xbox,
                StoreGameId = "pfn.halo",
                Name = "Halo",
                InstallDirectory = "C:\\XboxGames\\Halo\\Content",
                InstallSize = 10_000_000,
                IsInstalled = false
            });

            fs.AddDirectory("C:\\XboxGames\\Halo\\Content");
            fs.AddBinaryFile("C:\\XboxGames\\Halo\\Content\\data.bin", 1000, clock.UtcNow.AddMinutes(-5));

            var fallback = new SystemFallbackProvider(fs, clock, catalog);
            Assert.Empty(fallback.Poll(Array.Empty<DownloadStatus>()));

            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            fs.AddBinaryFile("C:\\XboxGames\\Halo\\Content\\data.bin", 1000 + 512 * 1024, clock.UtcNow);
            var item = Assert.Single(fallback.Poll(Array.Empty<DownloadStatus>()));
            Assert.True(item.IsEstimate);
            Assert.Equal(gameId, item.PlayniteGameId);
            Assert.True(item.Progress.HasValue);
            Assert.True(item.BytesPerSecond.HasValue);
            Assert.True(item.BytesPerSecond!.Value > 0);
        }

        [Fact]
        public void DedicatedProviderWinsOverFallback()
        {
            var gameId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
            var dedicated = new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "570",
                    PlayniteGameId = gameId,
                    Name = "Dota 2",
                    InstallDirectory = "C:\\Steam\\steamapps\\common\\dota 2 beta",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.5,
                    IsEstimate = false
                }
            };
            var fallback = new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "570",
                    PlayniteGameId = gameId,
                    Name = "Dota 2",
                    InstallDirectory = "C:\\Steam\\steamapps\\common\\dota 2 beta",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.1,
                    BytesPerSecond = 1234,
                    IsEstimate = true
                }
            };

            var merged = DownloadDeduplicator.Merge(dedicated, fallback);
            var item = Assert.Single(merged);
            Assert.False(item.IsEstimate);
            Assert.Equal(0.5, item.Progress);
        }

        [Fact]
        public void FallbackFillsMissingEpicProgress()
        {
            var dedicated = new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Epic,
                    StoreGameId = "Hades",
                    Name = "Hades",
                    InstallDirectory = "C:\\Games\\Hades",
                    Phase = DownloadPhase.Downloading,
                    Progress = null,
                    IsEstimate = true
                }
            };
            var fallback = new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Epic,
                    StoreGameId = "Hades",
                    InstallDirectory = "C:\\Games\\Hades",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.33,
                    BytesPerSecond = 5000,
                    IsEstimate = true
                }
            };

            var item = Assert.Single(DownloadDeduplicator.Merge(dedicated, fallback));
            Assert.Equal(0.33, item.Progress);
            Assert.Equal(5000, item.BytesPerSecond);
        }

        [Fact]
        public void OrchestratorMatchesAndPublishes()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            fs.AddDirectory("C:\\Steam\\steamapps");
            fs.AddFile("C:\\Steam\\steamapps\\libraryfolders.vdf", "\"libraryfolders\"\n{\n}\n");
            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_4000.acf",
                "\"AppState\"\n{\n \"appid\" \"4000\"\n \"name\" \"Garry's Mod\"\n \"StateFlags\" \"1048576\"\n \"installdir\" \"GarrysMod\"\n \"BytesToDownload\" \"100\"\n \"BytesDownloaded\" \"40\"\n}\n");

            var gameId = Guid.Parse("11111111-1111-1111-1111-111111111111");
            var catalog = new StaticCatalog();
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = gameId,
                Store = StoreKind.Steam,
                StoreGameId = "4000",
                Name = "Garry's Mod",
                InstallDirectory = "C:\\Steam\\steamapps\\common\\GarrysMod",
                PluginId = StorePluginIds.Steam
            });

            var steam = new SteamDownloadProvider(fs, clock, "C:\\Steam");
            var fallback = new SystemFallbackProvider(fs, clock, catalog);
            var state = new DownloadMonitorState();
            var orchestrator = new DownloadMonitorOrchestrator(new IDownloadProvider[] { steam }, fallback, catalog, state);
            var snapshot = orchestrator.PollOnce();
            orchestrator.Publish(snapshot);

            var item = Assert.Single(snapshot);
            Assert.Equal(gameId, item.PlayniteGameId);
            Assert.True(state.HasActive);
            Assert.Equal(gameId, state.ForGame(gameId)!.PlayniteGameId);
        }

        [Fact]
        public void RiotDetectsMetadataWithoutReportingProgress()
        {
            var fs = new MemoryFileSystem();
            fs.AddFile("C:\\ProgramData\\Riot Games\\RiotClientInstalls.json",
                "{\"associated_client\":{\"C:/Riot Games/VALORANT/live/\":\"C:/Riot Games/Riot Client/RiotClientServices.exe\"}}");
            fs.AddDirectory("C:\\ProgramData\\Riot Games\\Metadata\\valorant.live");
            fs.AddFile("C:\\ProgramData\\Riot Games\\Metadata\\valorant.live\\valorant.live.product_settings.yaml",
                "product_install_full_path: \"C:/Riot Games/VALORANT/live\"\nproduct_install_root: \"C:/Riot Games\"\n");

            var riot = new RiotDownloadProvider(fs, "C:\\ProgramData\\Riot Games\\RiotClientInstalls.json", "C:\\ProgramData\\Riot Games\\Metadata");
            Assert.True(riot.IsAvailable);
            Assert.Empty(riot.Poll());
            Assert.Contains(riot.DetectedInstalls, i => i.StoreGameId == "rg-valorant");
        }

        [Fact]
        public void XboxMapsDeliveryOptimizationWhenIdentifierMatches()
        {
            var catalog = new StaticCatalog();
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = Guid.NewGuid(),
                Store = StoreKind.Xbox,
                StoreGameId = "Microsoft.Halo_8wekyb3d8bbwe",
                Name = "Halo",
                InstallDirectory = "C:\\XboxGames\\Halo\\Content",
                IsInstalled = false
            });
            var source = new StaticDo
            {
                Json = "[{\"FileId\":\"Microsoft.Halo_8wekyb3d8bbwe\",\"Status\":\"Downloading\",\"FileSize\":1000,\"TotalBytesDownloaded\":250,\"SourceURL\":\"https://example/halo\"}]"
            };
            var xbox = new XboxDownloadProvider(new MemoryFileSystem(), new FakeClock(), source, catalog, null);
            var item = Assert.Single(xbox.Poll());
            Assert.Equal(0.25, item.Progress);
        }
    }
}
