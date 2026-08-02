# ============================================================
# install-service.ps1
# À exécuter en PowerShell EN ADMINISTRATEUR
# Publie POSPrintService et l'installe comme service Windows
# qui démarre automatiquement au boot.
# ============================================================

$ErrorActionPreference = "Stop"

$ServiceName   = "POSPrintService"
$InstallDir    = "C:\Services\POSPrintService"
$ProjectPath   = "."   # <- lance ce script depuis le dossier du .csproj, ou mets le chemin ici

Write-Host "1) Publication de l'application (self-contained, un seul .exe)..." -ForegroundColor Cyan
dotnet publish $ProjectPath -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $InstallDir

if (!(Test-Path "$InstallDir\POSPrintService.exe")) {
    throw "Publication échouée : POSPrintService.exe introuvable dans $InstallDir"
}

Write-Host "2) Arrêt/suppression d'une éventuelle ancienne installation..." -ForegroundColor Cyan
if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

Write-Host "3) Création du service Windows (démarrage automatique)..." -ForegroundColor Cyan
New-Service -Name $ServiceName `
    -BinaryPathName "$InstallDir\POSPrintService.exe" `
    -DisplayName "POS Print Service" `
    -Description "Service local d'impression de tickets ESC/POS (port 5000)" `
    -StartupType Automatic

Write-Host "4) Configuration du redémarrage auto en cas de plantage..." -ForegroundColor Cyan
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/5000/restart/10000

Write-Host "5) Démarrage du service..." -ForegroundColor Cyan
Start-Service -Name $ServiceName

Start-Sleep -Seconds 2
Get-Service -Name $ServiceName | Format-List Name, Status, StartType

Write-Host ""
Write-Host "Terminé. Vérifie avec :" -ForegroundColor Green
Write-Host "  Invoke-RestMethod http://localhost:5000/status"
Write-Host ""
Write-Host "Fichiers du service : $InstallDir"
Write-Host "  -> édite $InstallDir\appsettings.json si tu dois changer le nom de l'imprimante"
Write-Host "  -> redémarre le service après modif : Restart-Service $ServiceName"