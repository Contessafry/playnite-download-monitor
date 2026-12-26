using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public static class StorePluginIds
    {
        public static readonly Guid Steam = Guid.Parse("CB91DFC9-B977-43BF-8E70-55F46E410FAB");
        public static readonly Guid Epic = Guid.Parse("00000002-DBD1-46C6-B5D0-B1BA559D10E4");
        public static readonly Guid Xbox = Guid.Parse("7E4FBB5E-2AE3-48D4-8BA0-6B30E7A4E287");
        public static readonly Guid BattleNet = Guid.Parse("E3C26A3D-D695-4CB7-A769-5FF7612C7EDD");
        public static readonly Guid Riot = Guid.Parse("91d13c6f-63d3-42ed-a100-6f811a8387ea");

        private static readonly Dictionary<Guid, StoreKind> Map = new Dictionary<Guid, StoreKind>
        {
            { Steam, StoreKind.Steam },
            { Epic, StoreKind.Epic },
            { Xbox, StoreKind.Xbox },
            { BattleNet, StoreKind.BattleNet },
            { Riot, StoreKind.Riot }
        };

        public static StoreKind FromPluginId(Guid pluginId)
        {
            return Map.TryGetValue(pluginId, out var store) ? store : StoreKind.Other;
        }
    }
}
