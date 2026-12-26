using System;
using System.Collections.Generic;
using System.ComponentModel;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class V22CompletionAndUiTests
    {
        [Fact]
        public void ProgressAtHundredPercentIsRemovedImmediately()
        {
            var state = new DownloadMonitorState();
            var gameId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            state.Replace(new[] { Active(gameId, 0.99) });
            Assert.NotNull(state.GetActiveForGame(gameId));

            var changed = new List<string>();
            state.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

            state.Replace(new[] { Active(gameId, 1.0) });
            Assert.False(state.HasActive);
            Assert.Empty(state.Active);
            Assert.Null(state.GetActiveForGame(gameId));
            Assert.Null(state.ForGame(gameId));
            Assert.Contains(nameof(DownloadMonitorState.HasActive), changed);
        }

        [Fact]
        public void CompletedPhaseIsRemovedImmediately()
        {
            var state = new DownloadMonitorState();
            var gameId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            state.Replace(new[] { Active(gameId, 0.8) });
            Assert.NotNull(state.ForGame(gameId));

            var done = Active(gameId, 0.8);
            done.Phase = DownloadPhase.Completed;
            state.Replace(new[] { done });
            Assert.Null(state.GetActiveForGame(gameId));
            Assert.False(state.HasActive);
        }

        [Fact]
        public void SteamStateFlagsFourClearsActiveGameLookup()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "2784470", Manifest("2784470", "9 Kings", "1048576", "9Kings", 1000, 400, 0, 0));
            var catalog = Catalog("2784470", "9 Kings", "C:\\Steam\\steamapps\\common\\9Kings");
            var gameId = catalog.Games[0].PlayniteGameId;
            var steam = new SteamDownloadProvider(fs, clock, "C:\\Steam");
            var fallback = new SystemFallbackProvider(fs, clock, catalog);
            var state = new DownloadMonitorState();
            var orchestrator = new DownloadMonitorOrchestrator(new IDownloadProvider[] { steam }, fallback, catalog, state);

            orchestrator.Publish(orchestrator.PollOnce());
            Assert.NotNull(state.GetActiveForGame(gameId));

            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_2784470.acf", Manifest("2784470", "9 Kings", "4", "9Kings", 1000, 1000, 0, 0));
            orchestrator.Publish(orchestrator.PollOnce());
            Assert.Empty(steam.Poll());
            Assert.Null(state.GetActiveForGame(gameId));
            Assert.False(state.HasActive);
        }

        [Fact]
        public void SteamSchedulerFinishedClearsOnTheSamePoll()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "2784470", Manifest("2784470", "9 Kings", "1048576", "9Kings", 1000, 400, 2000, 800));
            fs.AddDirectory("C:\\Steam\\logs");
            fs.AddFile("C:\\Steam\\logs\\content_log.txt",
                "[2026-12-26 19:09:19] AppID 2784470 update started : download 0/1000, store 0/0, reuse 0/0, delta 0/0, stage 0/2000\n" +
                "[2026-12-26 19:09:19] AppID 2784470 App update changed : Running Update,Downloading,Staging,\n");

            var provider = new SteamDownloadProvider(fs, clock, "C:\\Steam");
            Assert.Single(provider.Poll());

            fs.AddFile("C:\\Steam\\logs\\content_log.txt",
                "[2026-12-26 19:09:19] AppID 2784470 update started : download 0/1000, store 0/0, reuse 0/0, delta 0/0, stage 0/2000\n" +
                "[2026-12-26 19:09:19] AppID 2784470 App update changed : Running Update,Downloading,Staging,\n" +
                "[2026-12-26 19:09:27] AppID 2784470 scheduler finished\n");
            Assert.Empty(provider.Poll());
        }

        [Fact]
        public void SteamFullyInstalledWinsOverStaleDownloadingLog()
        {
            var fs = new MemoryFileSystem();
            SeedSteam(fs, "4000", Manifest("4000", "Garry's Mod", "4", "GarrysMod", 1000, 1000, 0, 0));
            fs.AddDirectory("C:\\Steam\\logs");
            fs.AddFile("C:\\Steam\\logs\\content_log.txt",
                "[2026-12-26 19:09:19] AppID 4000 App update changed : Running Update,Downloading,\n");

            Assert.Empty(new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll());
        }

        [Fact]
        public void FallbackDoesNotResurrectFinishedInstallAtHundredPercent()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            var catalog = Catalog("2784470", "9 Kings", "C:\\Steam\\steamapps\\common\\9Kings");
            catalog.Games[0].InstallSize = 1000;
            catalog.Games[0].IsInstalled = false;
            fs.AddDirectory("C:\\Steam\\steamapps\\common\\9Kings");
            fs.AddBinaryFile("C:\\Steam\\steamapps\\common\\9Kings\\pak.bin", 1000, clock.UtcNow);

            var fallback = new SystemFallbackProvider(fs, clock, catalog);
            Assert.Empty(fallback.Poll(Array.Empty<DownloadStatus>()));
        }

        [Fact]
        public void GameSessionSeesDownloadAlreadyRunningWhenContextAttaches()
        {
            var state = new DownloadMonitorState();
            var gameId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
            state.Replace(new[] { Active(gameId, 0.42) });

            var session = new GameDownloadSession(state);
            var changed = new List<string>();
            session.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

            session.Attach(gameId, "2784470", "C:\\Steam\\steamapps\\common\\9Kings", "9 Kings");
            Assert.True(session.HasActiveDownload);
            Assert.NotNull(session.Current);
            Assert.Equal(0.42, session.Current!.Progress);
            Assert.Contains(nameof(GameDownloadSession.HasActiveDownload), changed);
        }

        [Fact]
        public void GameSessionClearsAndRaisesWhenDownloadHitsHundredPercent()
        {
            var state = new DownloadMonitorState();
            var gameId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
            state.Replace(new[] { Active(gameId, 0.91) });

            var session = new GameDownloadSession(state);
            session.Attach(gameId, "2784470", null, "9 Kings");
            Assert.True(session.HasActiveDownload);

            var changed = new List<string>();
            session.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
            state.Replace(new[] { Active(gameId, 1.0) });
            session.Refresh();

            Assert.False(session.HasActiveDownload);
            Assert.Null(session.Current);
            Assert.Null(state.GetActiveForGame(gameId));
            Assert.Contains(nameof(GameDownloadSession.HasActiveDownload), changed);
        }

        [Fact]
        public void GameSessionMatchesStoreIdWhenPlayniteIdIsMissing()
        {
            var state = new DownloadMonitorState();
            state.Replace(new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "2784470",
                    Name = "9 Kings",
                    InstallDirectory = "C:\\Steam\\steamapps\\common\\9Kings",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.33,
                    UpdatedAt = DateTime.UtcNow
                }
            });

            var session = new GameDownloadSession(state);
            session.Attach(Guid.NewGuid(), "2784470", "C:\\Steam\\steamapps\\common\\9Kings", "9 Kings");
            Assert.True(session.HasActiveDownload);
            Assert.Equal("9 Kings", session.Current!.Name);
        }

        [Fact]
        public void OpenDownloadsCommandCanExecuteWithZeroDownloads()
        {
            var state = new DownloadMonitorState();
            var opened = 0;
            var settings = new DownloadMonitorSettingsRoot(state, () => opened++);

            Assert.True(settings.OpenDownloadsCommand.CanExecute(null));
            Assert.False(settings.HasActiveDownloads);
            Assert.Equal(0, settings.ActiveDownloadCount);
            Assert.Equal(0, settings.TotalDownloadCount);

            settings.OpenDownloadsCommand.Execute(null);
            Assert.Equal(1, opened);

            state.Replace(new[] { Active(Guid.NewGuid(), 0.2) });
            Assert.True(settings.OpenDownloadsCommand.CanExecute(null));
            Assert.True(settings.HasActiveDownloads);
            Assert.Equal(1, settings.ActiveDownloadCount);
            Assert.Equal(1, settings.TotalDownloadCount);
        }

        private static DownloadStatus Active(Guid gameId, double progress)
        {
            return new DownloadStatus
            {
                Store = StoreKind.Steam,
                StoreGameId = "2784470",
                PlayniteGameId = gameId,
                Name = "9 Kings",
                InstallDirectory = "C:\\Steam\\steamapps\\common\\9Kings",
                Phase = DownloadPhase.Downloading,
                Progress = progress,
                BytesDone = (long)(progress * 1000),
                BytesTotal = 1000,
                BytesPerSecond = 10,
                UpdatedAt = DateTime.UtcNow
            };
        }

        private static StaticCatalog Catalog(string storeId, string name, string installDir)
        {
            var catalog = new StaticCatalog();
            catalog.Games.Add(new GameMatchInput
            {
                PlayniteGameId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Store = StoreKind.Steam,
                StoreGameId = storeId,
                Name = name,
                InstallDirectory = installDir
            });
            return catalog;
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
    }
}
