# check_keystore_passwords.ps1 - zwei Passwoerter gefahrlich testen, ohne Build.
#
# Ein JKS-Keystore hat zwei Schichten:
#   1. TRESOR-Passwort  (oeffnet die Datei            -> CI-Secret NIGHTLY_KEYSTORE_PASS)
#   2. SCHLUESSEL-Passwort (entriegelt den privaten Schlüssel im Alias
#                            -> CI-Secret NIGHTLY_KEYSTORE_KEYPASS)
# Unity fragt exakt dieselben beiden ab ("Project Keystore Password" /
# "Private Key Password"). Dieses Skript findet heraus, welches Passwort
# zu welcher Schicht gehoert - Ausgabe ist nur RICHTIG/FALSCH, keine
# Passwoerter, nichts landet in Dateien oder Logs.
#
# Aufruf (PowerShell, von ueberall):
#   powershell -ExecutionPolicy Bypass -File tools\check_keystore_passwords.ps1
#
# Optional abweichende Pfade:
#   ... -Keystore "D:\data\ImperialCommander2\ImperialCommander2\ProjectSettings\user.keystore" `
#       -Alias ic2tacai `
#       -Keytool "D:\apps\unityHub\unityEngine\2020.3.49f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe"

param(
    [string]$Keystore = "D:\data\ImperialCommander2\ImperialCommander2\ProjectSettings\user.keystore",
    [string]$Alias    = "ic2tacai",
    [string]$Keytool  = "D:\apps\unityHub\unityEngine\2020.3.49f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe"
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Keystore)) { Write-Error "Keystore nicht gefunden: $Keystore"; exit 1 }
if (-not (Test-Path $Keytool))  { Write-Error "keytool nicht gefunden: $Keytool ( -Keytool <pfad> )"; exit 1 }

# keytool writes harmless WARNINGS (proprietary-format etc.) to stderr -
# under ErrorActionPreference Stop PowerShell 5.1 turns any stderr write
# into a NativeCommandError and aborts before the exit code is read
# (T. run 22.12.: the very first password test died like this). Tests run
# with the preference downgraded and restored; only the exit code counts.
function Quiet([scriptblock]$body) {
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'SilentlyContinue'
    try { & $body *> $null } finally { $ErrorActionPreference = $eap }
    return ($LASTEXITCODE -eq 0)
}
function Test-Store([string]$pw) { Quiet { & $Keytool -list -keystore $Keystore -storepass $pw } }
function Test-Key([string]$store, [string]$key) { Quiet { & $Keytool -list -v -keystore $Keystore -alias $Alias -storepass $store -keypass $key } }

Write-Host "Keystore: $Keystore"
Write-Host "Alias:    $Alias"
Write-Host ""

$pw1 = Read-Host "Passwort 1 eingeben" -AsSecureString
$p1 = [Net.NetworkCredential]::new('', $pw1).Password

if (-not (Test-Store $p1)) {
    Write-Host "PASSWORT 1: oeffnet den Tresor NICHT - es ist kein Store-Passwort." -ForegroundColor Red
    Write-Host "Tipp: wer das Tresor-Passwort nicht weiss, dreht die Kandidaten (Passwort 2 unten" -ForegroundColor DarkGray
    Write-Host "      zuerst testen) oder setzt in Unity das Keystore neu auf - Key-Backup nicht vergessen!" -ForegroundColor DarkGray
} else {
    Write-Host "PASSWORT 1: TRESOR-Passwort - passt. (Geheimnis-Check: zeigt Fingerabdruck, nicht hier)" -ForegroundColor Green
}
Write-Host ""

if (Test-Store $p1) {
    $storePw = $p1
    Write-Host "Jetzt das SCHLUESSEL-Passwort fuer Alias '$Alias' testen:"
    $pw2 = Read-Host "Passwort 2 (Schluessel) - ENTER = gleich wie Passwort 1" -AsSecureString
    $p2 = [Net.NetworkCredential]::new('', $pw2).Password
    if (-not $p2) { $p2 = $p1 }
    if (Test-Key $storePw $p2) {
        if ($p2 -eq $p1) {
            Write-Host "PASSWORT 2: Schluessel entriegelt - IDENTISCH mit dem Tresor-Passwort." -ForegroundColor Green
            Write-Host "=> Im Skript/Secrets: Passwort 2 mit ENTER ueberspringen (Fallback tut dasselbe)." -ForegroundColor Cyan
        } else {
            Write-Host "PASSWORT 2: SCHLUESSEL-Passwort - Schluessel entriegelt sich damit." -ForegroundColor Green
        }
        Write-Host ""
        Write-Host "Ergebnis: Passwort 1 = NIGHTLY_KEYSTORE_PASS / erste Frage im Build-Skript" -ForegroundColor Cyan
        Write-Host "          Passwort 2 = NIGHTLY_KEYSTORE_KEYPASS / zweite Frage im Build-Skript" -ForegroundColor Cyan
    } else {
        Write-Host "PASSWORT 2: Schluessel NICHT entriegelt - das ist NICHT das Key-Passwort." -ForegroundColor Red
        Write-Host "Nochmal von vorn mit dem anderen Kandidaten fuehrt zum Ziel." -ForegroundColor DarkGray
    }
} else {
    $pw2 = Read-Host "Passwort 2 eingeben (anderer Kandidat als Tresor)" -AsSecureString
    $p2 = [Net.NetworkCredential]::new('', $pw2).Password
    if (Test-Store $p2) {
        Write-Host "PASSWORT 2: DAS ist das Tresor-Passwort. Laufen Sie das Skript erneut an und" -ForegroundColor Green
        Write-Host "Beginnen mit diesem Passwort, um das Schluessel-Passwort zu pruefen." -ForegroundColor Green
    } else {
        Write-Host "Keiner beiden Kandidaten oeffnet den Tresor." -ForegroundColor Red
        Write-Host "=> Store-Passwort unbekannt: Passwort-Walzen oder Unity-Keystore-Neuanlage" -ForegroundColor Red
        Write-Host "   sind die einzigen Wege (vorher Backup von user.keystore!)" -ForegroundColor Red
    }
}
