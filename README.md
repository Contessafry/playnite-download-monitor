# Playnite Download Monitor

Plugin C# per **Playnite 10 Fullscreen** che mostra in tempo reale download e aggiornamenti dei giochi. La v1 è pensata per un'integrazione pulita con **Solaris 1.3.12** (`And360red/Solaris`).

`SourceName`: `DownloadMonitor`  
Addon Id: `DownloadMonitor_a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61`

## Architettura

Due assembly:

- `src/DownloadMonitor.Core` (`net462;net8.0`): modelli, parser, provider, matcher, stato e polling. Nessuna dipendenza da Playnite o WPF. I test girano su Linux con `dotnet test`.
- `src/DownloadMonitor.Plugin` (`net462`, WPF): `GenericPlugin`, catalogo Playnite, fallback Windows (Delivery Optimization e I/O processi) e i quattro controlli tema.

Flusso:

1. I provider dedicati leggono i file locali degli store (e, per Battle.net, l'Agent HTTP su `127.0.0.1:1120`).
2. `GameMatcher` associa ogni stato a un gioco Playnite: prima `Store + GameId`, poi `InstallDirectory` normalizzato.
3. Il fallback di sistema misura crescita e mtime di `Game.InstallDirectory` per i giochi non coperti. Marca `IsEstimate = true` e calcola la percentuale solo se `InstallSize` è noto.
4. `DownloadDeduplicator` tiene il provider dedicato e usa il fallback solo per riempire percentuale/velocità mancanti (Epic, Xbox, Riot).
5. `DownloadMonitorOrchestrator` pubblica lo snapshot su `DownloadMonitorState` ogni 2 s se c'è attività, altrimenti ogni 5 s.

Provider v1:

| Store | Fonte | Percentuale |
|---|---|---|
| Steam | `libraryfolders.vdf` + `appmanifest_*.acf`, `StateFlags`, `BytesDownloaded`/`BytesToDownload`, staging | Sì |
| Epic | `Manifests/*.item`, `Manifests/Pending/`, coda `LogBuildPatchServices` | No dai file noti; `IsEstimate`, fallback per crescita cartella |
| Xbox | struttura provider + `Get-DeliveryOptimizationStatus` se il job è associabile | Solo se FileId/URL contiene il PFN; altrimenti fallback |
| Battle.net | `.build.info` / `product.db` + Agent `/install/{product}` | Sì se l'Agent risponde; 403/connessione rifiutata → fallback |
| Riot | `RiotClientInstalls.json` + `Metadata/*.yaml` | Nessuna in v1 (niente password del lockfile); fallback |
| Sistema | crescita `InstallDirectory` + I/O processi launcher | Stimata se `InstallSize` è noto |

I provider non devono far cadere Playnite se lo store non è installato.

## Controlli tema

`GetGameViewControl` restituisce sempre una **nuova** istanza.

| Nome nel tema | Contesto | Comportamento |
|---|---|---|
| `DownloadMonitor_TopBarIndicator` | legge lo stato globale, **ignora** `GameContext` | Nome, %, velocità, INSTALL/UPDATE. Click apre la coda. Nascosto se `!HasActive`. |
| `DownloadMonitor_Queue` | globale | Elenco dei download attivi. |
| `DownloadMonitor_GameCardBadge` | `GameContext.Id` | Badge compatto sulla card. |
| `DownloadMonitor_GameDetailsProgress` | `GameContext.Id` | Stato, barra, byte, velocità. |

In Fullscreen la top bar riceve come `GameContext` il gioco **selezionato**, non quello in download.

Binding opzionale: `{PluginSettings Plugin=DownloadMonitor, Path=HasActive}`.

## Build e pacchetto `.pext`

Requisiti: .NET SDK 8. Su Linux servono `EnableWindowsTargeting` e `Microsoft.NETFramework.ReferenceAssemblies` (già nel progetto). La UI è in C# puro, senza file XAML compilati.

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

Lo script produce `artifacts/DownloadMonitor.pext` (zip di DLL, `extension.yaml`, `icon.png`). `Playnite.SDK.dll` non viene incluso.

## Installazione su Playnite 10 Fullscreen

1. Chiudere Playnite.
2. Copiare `DownloadMonitor.pext` in Playnite oppure usare **Add-ons → Install from file**.
3. Avviare Playnite Fullscreen con un tema che dichiara i `ContentControl` del plugin.
4. Integrare Solaris come descritto in [`themes/solaris/README.md`](themes/solaris/README.md).

Senza modifica del tema il plugin si carica ma non mostra UI: Playnite inietta i controlli solo nei placeholder nominati `DownloadMonitor_*`.

## Integrazione Solaris e altri temi

I tre punti di Solaris 1.3.12, con snippet e diff unificati, sono in `themes/solaris/`:

- `Views/Main.xaml` — indicatore subito dopo `PART_ElemProgressIndicator` / `GameClosing`
- `DerivedStyles/ListGameItemTemplate.xaml` — badge dentro `Grid Content` (**non** `ListGameItemStyle.xaml`)
- `Views/GameDetails.xaml` — barra in `StackPanel Buttons`

Per un altro tema bastano gli stessi nomi `DownloadMonitor_*`.

## Verifica ancora necessaria su Windows (`DESKTOP-OCF3FG2`)

Questi punti non si possono chiudere su Linux:

- Caricamento del `.pext` in Playnite 10 Fullscreen e iniezione dei quattro controlli.
- Layout Solaris: top bar che si nasconde in layout orizzontale; badge card sotto titolo / Now Playing; barra dettagli accanto a Play/Install.
- Steam: `FullyInstalled` durante un update reale; frequenza di aggiornamento degli `.acf`.
- Epic: contenuto reale di `Manifests/Pending/*.item` e presenza di percentuale in-flight.
- Xbox: se `Get-DeliveryOptimizationStatus` è associabile a un gioco senza admin.
- Battle.net Agent: 403 per chiamanti non firmati.
- Riot: eventuale API di progresso senza lockfile.
- Fallback: falsi positivi (shader cache, salvataggi, mod).

## Test

```bash
dotnet test tests/DownloadMonitor.Core.Tests/DownloadMonitor.Core.Tests.csproj
```

Coprono parser Steam (download, staging, pausa, update vs install, multi-libreria), Epic (`.item`, Pending, log), Battle.net (JSON e 403), fallback (crescita cartella, velocità, dedup), `GameMatcher` e `DownloadMonitorState`.
