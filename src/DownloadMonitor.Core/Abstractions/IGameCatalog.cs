using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public interface IGameCatalog
    {
        IReadOnlyList<GameMatchInput> GetGames();
    }
}
