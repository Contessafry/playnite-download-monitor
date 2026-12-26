namespace DownloadMonitor.Core
{
    public enum DownloadKind
    {
        Install,
        Update,
        Unknown
    }

    public enum DownloadPhase
    {
        Queued,
        Downloading,
        Staging,
        Paused,
        Verifying,
        Completed,
        Failed
    }

    public enum StoreKind
    {
        Steam,
        Epic,
        Xbox,
        BattleNet,
        Riot,
        Other
    }
}
