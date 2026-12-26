using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public sealed class GameMatcher
    {
        public GameMatchInput? Match(DownloadStatus status, IReadOnlyList<GameMatchInput> games)
        {
            if (status == null || games == null || games.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(status.StoreGameId))
            {
                foreach (var game in games)
                {
                    if (game.Store == status.Store &&
                        string.Equals(game.StoreGameId, status.StoreGameId, StringComparison.OrdinalIgnoreCase))
                    {
                        return game;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(status.InstallDirectory))
            {
                foreach (var game in games)
                {
                    if (PathNormalizer.EqualsNormalized(game.InstallDirectory, status.InstallDirectory))
                    {
                        return game;
                    }
                }
            }

            return null;
        }

        public void Apply(DownloadStatus status, IReadOnlyList<GameMatchInput> games)
        {
            var match = Match(status, games);
            if (match == null)
            {
                return;
            }

            status.PlayniteGameId = match.PlayniteGameId;
            if (string.IsNullOrWhiteSpace(status.Name))
            {
                status.Name = match.Name;
            }

            if (string.IsNullOrWhiteSpace(status.InstallDirectory))
            {
                status.InstallDirectory = match.InstallDirectory;
            }
        }
    }
}
