# build_all_windows.ps1 - build all platforms locally (Windows client) and
# produce the same nightly-<Target>.zip layout the GitHub nightly publishes.
#
# Mirrors the CI call exactly: Unity -batchmode -quit -nographics
# -buildTarget <t> -executeMethod NightlyBuild.Build, run FROM THE REPO ROOT
# so Build/<Target> lands where the CI puts it (NightlyBuild uses CWD/Build).
#
# Usage (PowerShell, run inside the repo root - the folder containing
# ImperialCommander2\ and tools\):
#   powershell -ExecutionPolicy Bypass -File tools\build_all_windows.ps1
#   ... -Targets StandaloneWindows64,Android        (custom selection)
#   ... -UnityPath "C:\Program Files\Unity\Hub\Editor\2020.3.49f1\Editor\Unity.exe"
#
# Notes:
#  - StandaloneOSX CANNOT be built from Windows (Unity limitation) - the
#    nightly CI covers it.
#  - Android needs the Android module installed in Unity Hub for 2020.3.49f1.
#    Without nightly.keystore + nightly.keystore.pass next to the project the
#    build falls back to Unity's debug key (installs fine, but a nightly
#    cannot update the previous nightly - same rules as the CI).
#  - Requires an activated Unity license in this Editor (Hub is enough).
#  - Exit code 1 if any target failed; per-target Unity log in Build\logs\.

param(
    [string[]]$Targets = @('StandaloneWindows64','StandaloneLinux64'),
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\2020.3.49f1\Editor\Unity.exe',
    [string]$ProjectDir = 'ImperialCommander2'
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Get-Location).Path
if (-not (Test-Path (Join-Path $ProjectDir 'ProjectSettings'))) {
    Write-Error "Run this from the repo root (must contain $ProjectDir\ProjectSettings). Current: $repoRoot"
}
if (-not (Test-Path $UnityPath)) {
    Write-Error "Unity not found: $UnityPath`nFind yours: Get-ChildItem 'C:\Program Files\Unity\Hub\Editor' | Select Name"
}

$buildRoot = Join-Path $repoRoot 'Build'
$logDir    = Join-Path $buildRoot 'logs'
$distDir   = Join-Path $repoRoot 'Dist'
New-Item -ItemType Directory -Force -Path $logDir, $distDir | Out-Null

$failed = @()
foreach ($t in $Targets) {
    Write-Host "`n=== building $t ===" -ForegroundColor Cyan
    $log = Join-Path $logDir "$t.log"
    Remove-Item $log -ErrorAction SilentlyContinue

    $sw = [Diagnostics.Stopwatch]::StartNew()
    # -WorkingDirectory is what NightlyBuild's CWD/Build actually follows -
    # Start-Process would otherwise inherit the PS HOST process CWD.
    $proc = Start-Process -FilePath $UnityPath -PassThru -Wait -WorkingDirectory $repoRoot -ArgumentList @(
        '-batchmode','-quit','-nographics',
        '-buildTarget', $t,
        '-projectPath', (Join-Path $repoRoot $ProjectDir),
        '-executeMethod','NightlyBuild.Build',
        '-logFile', $log
    )
    $sw.Stop()

    # Unity batchmode is famous for returning 0 on failures - the exit
    # code alone lies, so scan the log for hard errors too.
    $ok = ($proc.ExitCode -eq 0)
    if ($ok -and (Test-Path $log) -and (Select-String -Path $log -Pattern 'Exception:|\[NightlyBuild\].*(refusing|aborting)' -Quiet -ErrorAction SilentlyContinue)) {
        $ok = $false
    }
    if (-not $ok) {
        Write-Host "FAILED ($t) - last log lines:" -ForegroundColor Red
        if (Test-Path $log) { Get-Content $log -Tail 20 }
        $failed += $t
        continue
    }

    # zip with the CI naming: contents of Build/<Target> -> Dist/nightly-<Target>.zip
    $src = Join-Path $buildRoot $t
    if (-not (Test-Path $src)) { Write-Host "no output dir $src" -ForegroundColor Red; $failed += $t; continue }
    $zip = Join-Path $distDir "nightly-$t.zip"
    Remove-Item $zip -ErrorAction SilentlyContinue
    Compress-Archive -Path (Join-Path $src '*') -DestinationPath $zip -CompressionLevel Optimal
    $mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Host ("OK  {0}  ->  {1}  ({2} MB, {3:N0}s)" -f $t, $zip, $mb, $sw.Elapsed.TotalSeconds) -ForegroundColor Green
}

Write-Host ''
if ($failed.Count) {
    Write-Host ("failed targets: " + ($failed -join ', ')) -ForegroundColor Red
    exit 1
}
Write-Host ("all built -> $distDir") -ForegroundColor Green
