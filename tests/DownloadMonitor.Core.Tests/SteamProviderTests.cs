using System;
using System.Linq;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class SteamProviderTests
    {
        [Fact]
        public void ParsesDownloadingInstall()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "C:\\Steam", "4000", Manifest(
                appId: "4000",
                name: "Garry's Mod",
                flags: "1048576",
                installDir: "GarrysMod",
                bytesToDownload: 1000,
                bytesDownloaded: 250,
                bytesToStage: 0,
                bytesStaged: 0));

            var provider = new SteamDownloadProvider(fs, clock, "C:\\Steam");
            var items = provider.Poll();

            var item = Assert.Single(items);
            Assert.Equal(DownloadKind.Install, item.Kind);
            Assert.Equal(DownloadPhase.Downloading, item.Phase);
            Assert.Equal(0.25, item.Progress);
            Assert.Equal(250, item.BytesDone);
            Assert.Equal("4000", item.StoreGameId);
            Assert.Contains("GarrysMod", item.InstallDirectory);
        }

        [Fact]
        public void ParsesStagingAndUsesStageBytes()
        {
            var fs = new MemoryFileSystem();
            SeedSteam(fs, "C:\\Steam", "570", Manifest("570", "Dota 2", "2097152", "dota 2 beta", 1000, 1000, 2000, 500));
            var item = Assert.Single(new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll());
            Assert.Equal(DownloadPhase.Staging, item.Phase);
            Assert.Equal(0.25, item.Progress);
            Assert.Equal(500, item.BytesDone);
            Assert.Equal(2000, item.BytesTotal);
        }

        [Fact]
        public void ParsesPausedUpdate()
        {
            var fs = new MemoryFileSystem();
            // FullyInstalled (4) + UpdatePaused (512) = 516
            SeedSteam(fs, "C:\\Steam", "730", Manifest("730", "CS2", "516", "Counter-Strike Global Offensive", 800, 200, 0, 0));
            var item = Assert.Single(new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll());
            Assert.Equal(DownloadKind.Update, item.Kind);
            Assert.Equal(DownloadPhase.Paused, item.Phase);
        }

        [Fact]
        public void DistinguishesUpdateFromInstall()
        {
            var fs = new MemoryFileSystem();
            // FullyInstalled (4) + Downloading (1048576) = 1048580
            SeedSteam(fs, "C:\\Steam", "570", Manifest("570", "Dota 2", "1048580", "dota 2 beta", 1000, 100, 0, 0));
            var item = Assert.Single(new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll());
            Assert.Equal(DownloadKind.Update, item.Kind);
        }

        [Fact]
        public void ReadsMultipleLibrariesFromLibraryFolders()
        {
            var fs = new MemoryFileSystem();
            fs.AddDirectory("C:\\Steam\\steamapps");
            fs.AddFile("C:\\Steam\\steamapps\\libraryfolders.vdf", @"
""libraryfolders""
{
    ""0""
    {
        ""path""    ""C:\\Steam""
    }
    ""1""
    {
        ""path""    ""D:\\SteamLibrary""
    }
}");
            fs.AddDirectory("D:\\SteamLibrary\\steamapps");
            fs.AddFile("D:\\SteamLibrary\\steamapps\\appmanifest_440.acf", Manifest("440", "Team Fortress 2", "1048576", "Team Fortress 2", 400, 100, 0, 0));

            var items = new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll();
            var item = Assert.Single(items);
            Assert.Equal("440", item.StoreGameId);
            Assert.Contains("SteamLibrary", item.InstallDirectory);
        }

        [Fact]
        public void ParsesLegacyLibraryFoldersFormat()
        {
            var paths = SteamDownloadProvider.ParseLibraryFolders(@"
""LibraryFolders""
{
    ""TimeNextStatsReport""    ""1""
    ""1""    ""D:\\Games\\Steam""
}", "C:\\Steam");

            Assert.Contains(paths, p => p.IndexOf("Steam", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.Contains(paths, p => PathNormalizer.EqualsNormalized(p, "D:\\Games\\Steam"));
        }

        [Fact]
        public void FullyInstalledIdleAppIsIgnored()
        {
            var fs = new MemoryFileSystem();
            SeedSteam(fs, "C:\\Steam", "4000", Manifest("4000", "Garry's Mod", "4", "GarrysMod", 1000, 1000, 1000, 1000));
            Assert.Empty(new SteamDownloadProvider(fs, new FakeClock(), "C:\\Steam").Poll());
        }

        [Fact]
        public void MissingSteamDoesNotThrow()
        {
            var provider = new SteamDownloadProvider(new MemoryFileSystem(), new FakeClock(), "C:\\MissingSteam");
            Assert.False(provider.IsAvailable);
            Assert.Empty(provider.Poll());
        }

        [Fact]
        public void EstimatesSpeedFromByteDelta()
        {
            var fs = new MemoryFileSystem();
            var clock = new FakeClock();
            SeedSteam(fs, "C:\\Steam", "4000", Manifest("4000", "Garry's Mod", "1048576", "GarrysMod", 1000, 100, 0, 0));
            var provider = new SteamDownloadProvider(fs, clock, "C:\\Steam");
            provider.Poll();
            clock.UtcNow = clock.UtcNow.AddSeconds(2);
            fs.AddFile("C:\\Steam\\steamapps\\appmanifest_4000.acf", Manifest("4000", "Garry's Mod", "1048576", "GarrysMod", 1000, 500, 0, 0));
            var item = Assert.Single(provider.Poll());
            Assert.True(item.BytesPerSecond.HasValue);
            Assert.InRange(item.BytesPerSecond!.Value, 190, 210);
        }

        private static void SeedSteam(MemoryFileSystem fs, string root, string appId, string manifest)
        {
            fs.AddDirectory(root + "\\steamapps");
            fs.AddFile(root + "\\steamapps\\libraryfolders.vdf", "\"libraryfolders\"\n{\n}\n");
            fs.AddFile(root + "\\steamapps\\appmanifest_" + appId + ".acf", manifest);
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
