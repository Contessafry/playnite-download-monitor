# Playnite Download Monitor

Plugin C# per **Playnite 10 Fullscreen** che mostra in tempo reale download e aggiornamenti dei giochi. La v2 è pensata per **Solaris 1.3.12** (`And360red/Solaris`) a 4K @ 300% DPI.

`SourceName`: `DownloadMonitor`  
Addon Id: `DownloadMonitor_a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61`  
Versione: `2.0.0`

## Architettura

Due assembly:

- `src/DownloadMonitor.Core` (`net462;net8.0`): modelli, parser, provider, matcher, stato e polling. Nessuna dipendenza da Playnite o WPF. I test girano su Linux con `dotnet test`.
- `src/DownloadMonitor.Plugin` (`net462`, WPF): `GenericPlugin`, catalogo Playnite, fallback Windows e i controlli tema Solaris.

Flusso:

1. I provider dedicati leggono i file locali degli store (e, per Battle.net, l'Agent HTTP su `127.0.0.1:1120`).
2. `GameMatcher` associa ogni stato a un gioco Playnite: prima `Store + GameId`, poi `InstallDirectory` normalizzato.
3. Il fallback di sistema misura crescita e mtime di `Game.InstallDirectory` per i giochi non coperti.
4. `DownloadDeduplicator` tiene il provider dedicato e usa il fallback solo per riempire percentuale/velocità mancanti.
5. `DownloadMonitorOrchestrator` pubblica lo snapshot su `DownloadMonitorState` ogni 2 s se c'è attività, altrimenti ogni 5 s. Il polling resta su thread di background con `SemaphoreSlim`.

### Active vs Queued

- **Active** (`IsActivelyTransferring`): download, update, staging, verifica in corso.
- **Queued / Paused**: elementi in coda o in pausa, anche a 0% e 0 B/s.

`TopBarIndicator`, `GameCardBadge` e `GameDetailsProgress` mostrano solo gli Active. Il menu **All Downloads** mostra entrambe le sezioni. A download completato lo stato sparisce subito da card, dettagli e top bar.

### Provider v2

| Store | Fonte | Percentuale |
|---|---|---|
| Steam | `appmanifest_*.acf` + crescita `steamapps/downloading/<appid>` / `temp/<appid>` + tail di `logs/content_log.txt` | Sì, anche se l'`.acf` non viene flushato |
| Epic | `Manifests/*.item` + tail di `EpicGamesLauncher.log` + crescita `.egstore` / staging | Sì se log o cartella avanzano |
| Xbox | Delivery Optimization + crescita cartella | Sì se il job è associabile o la cartella cresce |
| Battle.net | Agent `/install/{product}`; 403 → crescita cartella dati | Sì |
| Riot | metadata + crescita `InstallDirectory` | Stimata dalla crescita |
| Sistema | crescita `InstallDirectory` | Stimata se `InstallSize` è noto |

Tutte le letture usano `FileShare.ReadWrite | FileShare.Delete`. Velocità smoothed su finestra di 5 s, con fallback al rate del log store. ETA = byte rimanenti / velocità.

## Controlli tema

`GetGameViewControl` restituisce sempre una **nuova** istanza.

| Nome nel tema | Contesto | Comportamento |
|---|---|---|
| `DownloadMonitor_TopBarIndicator` | stato globale, **ignora** `GameContext` | Pill Solaris, titolo o `+N`, barra, `%`, `MB/s`. Click / A apre All Downloads. Nascosto se non c'è un Active. |
| `DownloadMonitor_Queue` | globale | Active + Queued / Paused. |
| `DownloadMonitor_GameCardBadge` | `GameContext.Id` | Scrim + pill in basso sulla cover, solo se Active. |
| `DownloadMonitor_GameDetailsProgress` | `GameContext.Id` | Card con store, stato, barra, byte, velocità, ETA. |

Menu principale Playnite: **Downloads**.

Binding opzionale: `{PluginSettings Plugin=DownloadMonitor, Path=HasActive}`.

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

Senza modifica del tema il plugin si carica; All Downloads resta raggiungibile dal menu principale.

## Test

```bash
dotnet test tests/DownloadMonitor.Core.Tests/DownloadMonitor.Core.Tests.csproj
```

Coprono Steam live (`.acf` stale + cartella downloading + `content_log.txt`), filtro Active/Queued, cleanup a completamento, Epic log/staging, Battle.net 403, Xbox/Riot, I/O locked/malformed e stato thread-safe.
