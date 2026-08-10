# .claude/verify.ps1 — das EINE Prüfkommando dieses Projekts.
#
# Vertrag (global, siehe ~/.claude/CLAUDE.md, 'Verify-Konvention'):
#   exit 0        = Build UND Tests grün
#   exit != 0     = kaputt; stdout/stderr enthalten den ersten echten Fehler
#   keine Argumente noetig, laeuft aus dem Repo-Wurzelverzeichnis
#
# Wozu: Subagenten (auch guenstige Modelle) pruefen ihre eigene Arbeit, ohne
# die Toolchain zu kennen. Deshalb NIE mit exit 0 aussteigen, wenn nichts
# geprueft wurde — 'nicht konfiguriert' ist ein FEHLER, kein Erfolg.
#
# Projekt: ASP.NET-Core-Server (net10.0) + xUnit-Testprojekt.
# Der System-'dotnet' hat kein SDK — immer den benutzereigenen unter ~/.dotnet nehmen.
# NuGet.config im Repo klemmt die Firmenquelle ab (sonst 401 beim Restore).

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $root

$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { Write-Error "verify.ps1: $dotnet nicht gefunden"; exit 2 }

& $dotnet build Echolines.sln --nologo
if ($LASTEXITCODE -ne 0) { Write-Error "verify.ps1: Build fehlgeschlagen"; exit $LASTEXITCODE }

& $dotnet test Echolines.sln --no-build --nologo
if ($LASTEXITCODE -ne 0) { Write-Error "verify.ps1: Tests fehlgeschlagen"; exit $LASTEXITCODE }

Write-Host 'verify.ps1: gruen (Build + Tests)'
exit 0
