using System;

namespace DownloadMonitor.Core
{
    public sealed class GameMatchInput
    {
        public Guid PlayniteGameId { get; set; }
        public StoreKind Store { get; set; }
        public string StoreGameId { get; set; } = string.Empty;
        public string InstallDirectory { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public ulong? InstallSize { get; set; }
        public Guid PluginId { get; set; }
        public bool IsInstalled { get; set; }
    }
}
