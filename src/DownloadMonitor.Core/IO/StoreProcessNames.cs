using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    internal static class StoreProcessNames
    {
        public static readonly IReadOnlyList<string> Steam = new[] { "steam", "steamservice" };
        public static readonly IReadOnlyList<string> Epic = new[] { "EpicGamesLauncher" };
        public static readonly IReadOnlyList<string> BattleNet = new[] { "Battle.net", "Agent" };
        public static readonly IReadOnlyList<string> Riot = new[] { "RiotClientServices" };
        public static readonly IReadOnlyList<string> Xbox = new[] { "XboxPcApp", "GamingServices", "gamingservices" };
    }
}
