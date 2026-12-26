$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root "src\DownloadMonitor.Plugin\DownloadMonitor.Plugin.csproj"
$Out = Join-Path $Root "artifacts\plugin"
$Stage = Join-Path $Root "artifacts\pext"
$Pext = Join-Path $Root "artifacts\DownloadMonitor.pext"

dotnet build $Project -c Release -o $Out

if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
New-Item -ItemType Directory -Path $Stage | Out-Null

Get-ChildItem $Out | Where-Object {
    $_.Name -notin @("Playnite.SDK.dll", "Playnite.SDK.xml") -and $_.Extension -ne ".pdb"
} | ForEach-Object {
    Copy-Item $_.FullName -Destination $Stage -Recurse
}

if (Test-Path $Pext) { Remove-Item $Pext -Force }
Compress-Archive -Path (Join-Path $Stage "*") -DestinationPath $Pext
Write-Host "Wrote $Pext"
