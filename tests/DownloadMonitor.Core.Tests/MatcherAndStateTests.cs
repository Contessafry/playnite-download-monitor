using System;
using System.Collections.Generic;
using System.ComponentModel;
using DownloadMonitor.Core;
using Xunit;

namespace DownloadMonitor.Core.Tests
{
    public class MatcherAndStateTests
    {
        [Fact]
        public void MatchesByStoreAndGameIdFirst()
        {
            var games = new List<GameMatchInput>
            {
                new GameMatchInput
                {
                    PlayniteGameId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    Store = StoreKind.Steam,
                    StoreGameId = "4000",
                    InstallDirectory = "C:\\Other",
                    Name = "Garry's Mod"
                },
                new GameMatchInput
                {
                    PlayniteGameId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                    Store = StoreKind.Epic,
                    StoreGameId = "4000",
                    InstallDirectory = "C:\\Steam\\steamapps\\common\\GarrysMod",
                    Name = "Wrong"
                }
            };

            var status = new DownloadStatus
            {
                Store = StoreKind.Steam,
                StoreGameId = "4000",
                InstallDirectory = "C:\\Steam\\steamapps\\common\\GarrysMod"
            };

            var match = new GameMatcher().Match(status, games);
            Assert.NotNull(match);
            Assert.Equal(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), match!.PlayniteGameId);
        }

        [Fact]
        public void MatchesByNormalizedInstallDirectory()
        {
            var games = new List<GameMatchInput>
            {
                new GameMatchInput
                {
                    PlayniteGameId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                    Store = StoreKind.Xbox,
                    StoreGameId = "pfn",
                    InstallDirectory = "D:/XboxGames/Halo/Content/",
                    Name = "Halo"
                }
            };

            var status = new DownloadStatus
            {
                Store = StoreKind.Other,
                StoreGameId = "",
                InstallDirectory = "d:\\xboxgames\\halo\\content"
            };

            var match = new GameMatcher().Match(status, games);
            Assert.NotNull(match);
            Assert.Equal("Halo", match!.Name);
        }

        [Fact]
        public void StateRaisesNotificationsAndFiltersForGame()
        {
            var state = new DownloadMonitorState();
            var changed = new List<string>();
            state.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

            var gameId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
            state.Replace(new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "570",
                    PlayniteGameId = gameId,
                    Name = "Dota 2",
                    Phase = DownloadPhase.Downloading,
                    Progress = 0.4,
                    UpdatedAt = DateTime.UtcNow
                }
            });

            Assert.True(state.HasActive);
            Assert.NotNull(state.Primary);
            Assert.Equal("Dota 2", state.Primary!.Name);
            Assert.Contains(nameof(DownloadMonitorState.HasActive), changed);
            Assert.Contains(nameof(DownloadMonitorState.Primary), changed);
            Assert.Equal("Dota 2", state.ForGame(gameId)!.Name);
            Assert.Null(state.ForGame(Guid.NewGuid()));

            state.Replace(Array.Empty<DownloadStatus>());
            Assert.False(state.HasActive);
            Assert.Null(state.Primary);
            Assert.Empty(state.Active);
        }

        [Fact]
        public void QueuedItemsStayOutOfActiveAndForGame()
        {
            var state = new DownloadMonitorState();
            var gameId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
            state.Replace(new[]
            {
                new DownloadStatus
                {
                    Store = StoreKind.Steam,
                    StoreGameId = "730",
                    PlayniteGameId = gameId,
                    Name = "CS2",
                    Phase = DownloadPhase.Queued,
                    Progress = 0,
                    BytesPerSecond = 0,
                    UpdatedAt = DateTime.UtcNow
                }
            });

            Assert.False(state.HasActive);
            Assert.True(state.HasAny);
            Assert.Empty(state.Active);
            Assert.Single(state.Queued);
            Assert.Single(state.All);
            Assert.Null(state.ForGame(gameId));
        }
    }
}
