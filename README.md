# Playnite Download Monitor

Plugin C# per **Playnite 10 Fullscreen** che mostra in tempo reale download e aggiornamenti dei giochi. La v2 è pensata per **Solaris 1.3.12** (`And360red/Solaris`) a 4K @ 300% DPI.

`SourceName`: `DownloadMonitor`  
Addon Id: `DownloadMonitor_a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61`  
Versione: `2.2.0`

## Architettura

Due assembly:

- `src/DownloadMonitor.Core` (`net462;net8.0`): modelli, parser, provider, matcher, stato e polling. Nessuna dipendenza da Playnite o WPF. I test girano su Linux con `dotnet test`.
- `src/DownloadMonitor.Plugin` (`net462`, WPF): `GenericPlugin`, catalogo Playnite, fallback Windows e i controlli tema Solaris.

Flusso:

1. I provider dedicati leggono i file locali degli store (e, per Battle.net, l'Agent HTTP su `127.0.0.1:1120`).
2. `GameMatcher` associa ogni stato a un gioco Playnite: prima `Store + GameId`, poi `InstallDirectory` normalizzato.
3. Il fallback di sistema misura crescita e mtime di `Game.InstallDirectory` per i giochi non coperti.
4. `DownloadDeduplicator` tiene il provider dedicato e usa il fallback solo per riempire percentuale/velocità mancanti.
5. `DownloadMonitorOrchestrator` pubblica lo snapshot su `DownloadMonitorState` ogni 1 s. Il polling resta su thread di background con `SemaphoreSlim`.

### Active vs Queued

- **Active** (`IsActivelyTransferring`): download, update, staging, verifica in corso.
- **Queued / Paused**: elementi in coda o in pausa, anche a 0% e 0 B/s.

`TopBarIndicator`, `GameCardBadge` e `GameDetailsProgress` mostrano solo gli Active. Il menu **All Downloads** mostra entrambe le sezioni. A 100%, `StateFlags == 4`, `scheduler finished` o completamento lo stato sparisce nello stesso tick da card, dettagli e top bar, senza hold.

### Provider v2

| Store | Fonte | Percentuale |
|---|---|---|
| Steam | `appmanifest_*.acf` + tail di `logs/content_log.txt` (`update started` / `App update changed`) + delta `WriteTransferCount` di `steam`/`steamservice` | Sì, anche se l'`.acf` non viene flushato. I file preallocati in `downloading/<appid>` non contano come byte scaricati |
| Epic | `Manifests/*.item` + tail di `EpicGamesLauncher.log` + crescita `.egstore` / staging + delta I/O di `EpicGamesLauncher` | Sì se log, cartella o I/O avanzano |
| Xbox | Delivery Optimization + crescita cartella + delta I/O | Sì se il job è associabile o la cartella/I/O cresce |
| Battle.net | Agent `/install/{product}`; 403 → crescita cartella dati + delta I/O di `Battle.net`/`Agent` | Sì |
| Riot | metadata + crescita `InstallDirectory` + delta I/O di `RiotClientServices` | Stimata dalla crescita / I/O |
| Sistema | crescita `InstallDirectory` | Stimata se `InstallSize` è noto |

Tutte le letture usano `FileShare.ReadWrite | FileShare.Delete`. Velocità smoothed su finestra di 5 s, con fallback al rate del log store. ETA = byte rimanenti / velocità.

## Controlli tema

`GetGameViewControl` restituisce sempre una **nuova** istanza.

| Nome nel tema | Contesto | Comportamento |
|---|---|---|
| `DownloadMonitor_TopBarIndicator` | stato globale, **ignora** `GameContext` | Pill Solaris, titolo o `+N`, barra, `%`, `MB/s`. Click / A apre All Downloads. Nascosto se non c'è un Active. |
| `DownloadMonitor_Queue` | globale | Active + Queued / Paused. |
| `DownloadMonitor_GameCardBadge` | `GameContext.Id` | Scrim + pill in basso sulla cover, solo se Active. `GameContextChanged` e `Loaded` rileggono lo snapshot live. |
| `DownloadMonitor_GameDetailsProgress` | `GameContext.Id` | Card con store, stato, barra, byte, velocità, ETA. Stesso refresh live di GameContext. |

Menu principale Playnite Desktop: **Downloads**.

Fullscreen Solaris: pulsante TopBar sempre visibile con `{PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand}`.

Binding tema (`AddSettingsSupport`, `SettingsRoot = "Settings"`):

- `{PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand}`
- `{PluginSettings Plugin=DownloadMonitor, Path=HasActive}`
- `{PluginSettings Plugin=DownloadMonitor, Path=HasActiveDownloads}`
- `{PluginSettings Plugin=DownloadMonitor, Path=ActiveDownloadCount}`
- `{PluginSettings Plugin=DownloadMonitor, Path=TotalDownloadCount}`

## Build e pacchetto `.pext`

```bash
dotnet test tests/DownloadMonitor.Core.Tests/DownloadMonitor.Core.Tests.csproj
dotnet build src/DownloadMonitor.Plugin/DownloadMonitor.Plugin.csproj -c Release
./scripts/package-pext.sh
```

Su Windows:

```powershell
dotnet test tests\DownloadMonitor.Core.Tests\DownloadMonitor.Core.Tests.csproj
.\scripts\package-pext.ps1
```

## Installazione su Playnite 10 Fullscreen

1. Chiudere Playnite.
2. Installare `DownloadMonitor.pext`.
3. Integrare Solaris come descritto in [`themes/solaris/README.md`](themes/solaris/README.md).

Senza modifica del tema il plugin si carica; in Desktop All Downloads resta raggiungibile dal menu principale. In Fullscreen serve il pulsante TopBar `OpenDownloadsCommand` descritto in `themes/solaris/README.md`.

## Test

```bash
dotnet test tests/DownloadMonitor.Core.Tests/DownloadMonitor.Core.Tests.csproj
```

Coprono Steam live (log reale `9 Kings` + `.acf` stale + delta I/O a 1 s, re-anchor `.acf`, file preallocati), filtro Active/Queued, cleanup immediato a 100% / `Completed` / `StateFlags == 4` / `scheduler finished`, sync Game Card/Game Details quando `GameContext` arriva a download già in corso, `OpenDownloadsCommand` sempre eseguibile, fallback I/O Epic/Battle.net/Riot, Xbox, I/O locked/malformed, `INotifyPropertyChanged` a ogni tick e stato thread-safe.

## Solaris `Views/GameDetails.xaml`

Non inserire `DownloadMonitor_GameDetailsProgress` nella `StackPanel` orizzontale `Buttons`. In `Grid.Row="6"`:

```xml
<StackPanel Grid.Row="6" Orientation="Vertical" HorizontalAlignment="Left" VerticalAlignment="Bottom">
    <ContentControl x:Name="DownloadMonitor_GameDetailsProgress" HorizontalAlignment="Left" Margin="0,0,0,12" />
    <StackPanel x:Name="Buttons" Orientation="Horizontal" HorizontalAlignment="Left" VerticalAlignment="Bottom">
        <ButtonEx x:Name="PART_ButtonContext" MaxWidth="250" Width="{Binding ActualWidth, ElementName=TimePlayed}" Margin="0,0,10,0" Tag="Alt" />
        <!-- figli originali di Buttons -->
    </StackPanel>
</StackPanel>
```

Pulsante TopBar sempre visibile in `Views/Main.xaml`:

```xml
<ButtonEx x:Name="ButtonDownloadMonitor" Content="&#xe896;" Style="{DynamicResource ButtonIconStyle}" Tag="TopBar"
    Command="{PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand}" VerticalAlignment="Center" />
```

