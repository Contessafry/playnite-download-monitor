using System;
using System.Collections.Generic;
using DownloadMonitor.Core;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace DownloadMonitor.Plugin.Host
{
    internal sealed class PlayniteGameCatalog : IGameCatalog
    {
        private readonly IPlayniteAPI _api;

        public PlayniteGameCatalog(IPlayniteAPI api)
        {
            _api = api;
        }

        public IReadOnlyList<GameMatchInput> GetGames()
        {
            var games = new List<GameMatchInput>();
            try
            {
                foreach (Game game in _api.Database.Games)
                {
                    if (game == null)
                    {
                        continue;
                    }

                    games.Add(new GameMatchInput
                    {
                        PlayniteGameId = game.Id,
                        PluginId = game.PluginId,
                        Store = StorePluginIds.FromPluginId(game.PluginId),
                        StoreGameId = game.GameId ?? string.Empty,
                        InstallDirectory = game.InstallDirectory ?? string.Empty,
                        Name = game.Name ?? string.Empty,
                        InstallSize = game.InstallSize,
                        IsInstalled = game.IsInstalled
                    });
                }
            }
            catch
            {
                return games;
            }

            return games;
        }
    }
}
