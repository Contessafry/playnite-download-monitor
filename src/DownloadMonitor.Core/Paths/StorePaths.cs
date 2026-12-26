using System;
using System.IO;

namespace DownloadMonitor.Core
{
    public sealed class StorePaths
    {
        public string? SteamRoot { get; set; }
        public string? EpicManifestsDirectory { get; set; }
        public string? EpicPendingDirectory { get; set; }
        public string? EpicLogPath { get; set; }
        public string? BattleNetAgentDirectory { get; set; }
        public string BattleNetAgentBaseUrl { get; set; } = "http://127.0.0.1:1120";
        public string? RiotInstallsJson { get; set; }
        public string? RiotMetadataDirectory { get; set; }
        public string? XboxGamesDirectory { get; set; }

        public static StorePaths FromEnvironment(IFileSystem fileSystem)
        {
            var programData = Environment.GetEnvironmentVariable("ProgramData") ?? @"C:\ProgramData";
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var paths = new StorePaths
            {
                SteamRoot = DiscoverSteamRoot(fileSystem, programFilesX86),
                EpicManifestsDirectory = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests"),
                EpicPendingDirectory = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests", "Pending"),
                EpicLogPath = Path.Combine(localAppData ?? string.Empty, "EpicGamesLauncher", "Saved", "Logs", "EpicGamesLauncher.log"),
                BattleNetAgentDirectory = Path.Combine(programData, "Battle.net", "Agent"),
                RiotInstallsJson = Path.Combine(programData, "Riot Games", "RiotClientInstalls.json"),
                RiotMetadataDirectory = Path.Combine(programData, "Riot Games", "Metadata"),
                XboxGamesDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "XboxGames")
            };
            return paths;
        }

        private static string? DiscoverSteamRoot(IFileSystem fileSystem, string programFilesX86)
        {
            var candidates = new[]
            {
                Environment.GetEnvironmentVariable("STEAM_PATH"),
                TryReadSteamRegistry(),
                Path.Combine(programFilesX86 ?? string.Empty, "Steam"),
                @"C:\Program Files (x86)\Steam"
            };

            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && fileSystem.DirectoryExists(candidate!))
                {
                    return candidate;
                }
            }

            return candidates[3];
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416:Validate platform compatibility")]
        private static string? TryReadSteamRegistry()
        {
            try
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    return null;
                }

                using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Wow6432Node\Valve\Steam")
                    ?? Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam"))
                {
                    return key?.GetValue("InstallPath") as string;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
