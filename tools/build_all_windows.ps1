# build_all_windows.ps1 - build RELEASE targets locally (Windows client) and
# zip them the way the official release zips are laid out.
#
# Calls ReleaseBuild.Build (NOT NightlyBuild): official package id, the
# project's own signing keystore, no .nightly renames. Android ABORTS if the
# release keystore is missing - a debug-signed "release" is never acceptable.
#
# Usage (PowerShell, run inside the repo root - the folder containing
# ImperialCommander2\ and tools\):
#   powershell -ExecutionPolicy Bypass -File tools\build_all_windows.ps1
#       -> all 4 targets (StandaloneOSX needs the macOS Build Support
#          module in the Hub install; skipped with a hint if it is absent)
#   ... -Targets StandaloneWindows64,Android          (custom selection)
#   ... -UnityVersion 2020.3.49f1                     (which Hub install)
#   ... -UnityPath "D:\Games\Unity\Editor\Unity.exe"  (explicit exe, wins over -UnityVersion)
#
# Notes:
#  - Requires an activated Unity license in the used Editor (Hub is enough).
#  - Android needs the Android module installed in that Unity version.
#  - Android is ALWAYS re-signed by this script with the project's release
#    keystore (apksigner from Unity's SDK / ANDROID_HOME / PATH) and the
#    apk certificate DN is compared against the keystore's own cert -
#    Unity's own signing is not trusted (v1.0.7 official apk was
#    debug-signed!). Prompts for the keystore password once per run,
#    or pass -KeystorePass. The password is never stored anywhere.
#  - Exit code 1 if any target failed; per-target Unity log in Build\logs\.
#  - Outputs: Dist\release-<Target>.zip, players under <ProjectDir>\Build\<Target>\.

param(
    [string[]]$Targets = @('StandaloneWindows64','StandaloneLinux64','StandaloneOSX','Android'),
    [string]$UnityVersion = '2020.3.49f1',
    [string]$UnityPath = '',
    [string]$ProjectDir = 'ImperialCommander2',
    [string]$Version = '',
    [string]$KeystorePass = '',
    [string]$KeystoreKeyPass = '',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Get-Location).Path
if (-not (Test-Path (Join-Path $ProjectDir 'ProjectSettings'))) {
    Write-Error "Run this from the repo root (must contain $ProjectDir\ProjectSettings). Current: $repoRoot"
}

# Unity picker: explicit -UnityPath wins, else the Hub install by -UnityVersion.
if (-not $UnityPath) {
    $UnityPath = "C:\Program Files\Unity\Hub\Editor\$UnityVersion\Editor\Unity.exe"
}
if (-not (Test-Path $UnityPath)) {
    $found = (Get-ChildItem 'C:\Program Files\Unity\Hub\Editor' -ErrorAction SilentlyContinue | ForEach-Object { '  ' + $_.Name }) -join "`n"
    Write-Error "Unity not found: $UnityPath`nInstalled Hub versions:`n$found`nUse -UnityVersion <name> or -UnityPath <full exe path>."
}
Write-Host "Unity: $UnityPath" -ForegroundColor DarkGray

# macOS on Windows IS supported (Unity 2020.3 manual: the macOS target is
# only unavailable on LINUX editors) - but it needs the macOS Build Support
# module in the used Hub install. Without the module Unity cannot switch
# the target; pre-check so the reason lands as one clear line.
if ($env:OS -eq 'Windows_NT' -and ($Targets -contains 'StandaloneOSX')) {
    # module lives at <install>\Editor\Data\PlaybackEngines - ONE level up
    # from Unity.exe (my first probe went two levels up into a folder that
    # does not exist - false warning on T.'s machine 21.12., where Mac
    # builds via Mono have worked all along)
    $editorDir = Split-Path $UnityPath
    $macMod = Join-Path $editorDir 'Data\PlaybackEngines\MacStandaloneSupport'
    if (-not (Test-Path $macMod)) {
        Write-Warning ("macOS Build Support module missing in $editorDir - Unity cannot switch to StandaloneOSX. Add it via Hub > Installed > gear > Add modules (or leave it to the nightly CI).")
        $Targets = $Targets | Where-Object { $_ -ne 'StandaloneOSX' }
    }
}

# Version for the zip names: the appVersion line in DataStore.cs (single
# source of truth, same string the game shows on the title screen).
# Override with -Version 1.1.0 when you cut a release after bumping.
$dsLine = Select-String -Path (Join-Path (Join-Path $repoRoot $ProjectDir) 'Assets\Scripts\GameCore\DataStore.cs') -Pattern 'appVersion = "([^"]+)"' | Select-Object -First 1
if (-not $Version) {
    if ($dsLine) { $Version = $dsLine.Matches[0].Groups[1].Value }
    else { Write-Warning 'appVersion not found in DataStore.cs - zips will be unnamed'; $Version = '' }
}
$vTag = ($Version -replace '[^A-Za-z0-9._-]','_')

$buildRoot = Join-Path $repoRoot 'Build'
$logDir    = Join-Path $buildRoot 'logs'
$distDir   = Join-Path $repoRoot 'Dist'
New-Item -ItemType Directory -Force -Path $logDir, $distDir | Out-Null

# Clean slate after an aborted run: kill only processes that were started
# with -batchmode from THIS Unity exe (never the interactive editor you
# have open) and drop the project lock - the leftover lockfile is what
# made the next start fail with "another instance is running".
$orphans = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -match '-batchmode' -and $_.ExecutablePath -eq $UnityPath }
# A CIM row can go stale between the query and the kill (process just
# exited on its own): its Id reads null and Stop-Process -Id $null is a
# PARAMETER BINDING error - not suppressable by -ErrorAction, so under
# ErrorActionPreference Stop it killed the whole run mid-cleanup
# (T.'s Android attempt 22.12.). Only living rows with a real Id are
# killed, and a dying race row simply means "already gone - fine".
$orphans = @($orphans | Where-Object { $null -ne $_.Id })
if ($orphans.Count -gt 0) {
    Write-Warning ("terminating orphaned batchmode Unity: " + (($orphans | ForEach-Object Id) -join ', '))
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'SilentlyContinue'
    try { $orphans | ForEach-Object { Stop-Process -Id $_.Id -Force } } finally { $ErrorActionPreference = $eap }
    Start-Sleep -Seconds 2
}
Remove-Item (Join-Path $repoRoot "$ProjectDir\Temp\UnityLockfile") -ErrorAction SilentlyContinue

$failed = @()
$proc = $null
try {
foreach ($t in $Targets) {
    Write-Host "`n=== release build: $t ===" -ForegroundColor Cyan
    $log = Join-Path $logDir "release-$t.log"
    Remove-Item $log -ErrorAction SilentlyContinue

    $sw = [Diagnostics.Stopwatch]::StartNew()
    if ($SkipBuild) {
        # -SkipBuild: the player from a previous run is still on disk (a gate
        # failure AFTER the build leaves a good APK - rebuilding 20 minutes of
        # Unity to re-test a password was absurd). Verify the output exists,
        # then jump straight to signing/zip.
        Write-Host "SkipBuild: reusing existing player output, no Unity invocation" -ForegroundColor Yellow
        $sw.Restart()
    } else {
    # -WorkingDirectory is what ReleaseBuild's CWD/Build actually follows -
    # Start-Process would otherwise inherit the PS host process CWD.
    $proc = Start-Process -FilePath $UnityPath -PassThru -Wait -WorkingDirectory $repoRoot -ArgumentList @(
        '-batchmode','-quit','-nographics',
        '-buildTarget', $t,
        '-projectPath', (Join-Path $repoRoot $ProjectDir),
        '-executeMethod','ReleaseBuild.Build',
        '-logFile', $log
    )
    }
    $sw.Stop()

    if (-not $SkipBuild) {
        # Unity batchmode returns 0 on some failures - exit code AND log scan.
        $ok = ($proc.ExitCode -eq 0)
        if ($ok -and (Test-Path $log) -and (Select-String -Path $log -Pattern 'Exception:|\[ReleaseBuild\].*(refusing|FAILED)' -Quiet -ErrorAction SilentlyContinue)) {
            $ok = $false
        }
        if (-not $ok) {
            Write-Host "FAILED ($t) - last log lines:" -ForegroundColor Red
            if (Test-Path $log) { Get-Content $log -Tail 20 }
            $failed += $t
            continue
        }
    }

    # zip the player output -> Dist/release-<Target>.zip. Unity cds into
    # the project folder itself, so the player lands in <ProjectDir>\Build;
    # accept either location, whichever exists wins.
    $srcCandidates = @(
        (Join-Path $buildRoot $t),
        (Join-Path (Join-Path $repoRoot $ProjectDir) "Build\$t")
    )
    $src = $srcCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $src) { Write-Host "no output dir (looked in: $($srcCandidates -join ' and '))" -ForegroundColor Red; $failed += $t; continue }

    # Android: never trust Unity's signing - even with a real keystore in
    # PlayerSettings it debug-signs silently (CI proved it six times; the
    # official v1.0.7 apk turned out debug-signed the same way, T. 21.12.).
    # So the SAME runner-owns-signing pattern as nightly.yml: re-sign every
    # apk with the release keystore using apksigner, then compare the
    # certificate DN written into the apk against the DN of the keystore's
    # own alias. Debug-signed or unverifiable == failed release.
    if ($t -eq 'Android') {
        $apks = @(Get-ChildItem -Path $src -Recurse -Filter '*.apk' -File)
        if ($apks.Count -eq 0) { Write-Host "Android: no apk files under $src" -ForegroundColor Red; $failed += $t; continue }
        # one-apk law (T. 22.12., mirrors the nightly): the release zip ships
        # ONLY the arm64-v8a apk - same file the official release page has
        # always shipped ("Imperial.Admiral.arm64-v8a.apk") and what the
        # nightly emits (NightlyBuild forces ARM64). Any extra per-ABI apk
        # Unity's split build left behind is moved OUT of the output folder
        # (kept on disk under Build\android-other-abi, never silently
        # deleted) so it can neither ride into the zip nor get signed.
        $arm = @($apks | Where-Object { $_.Name -match 'arm64' })
        if ($arm.Count -eq 0) {
            $arm = @($apks | Sort-Object Name | Select-Object -Last 1)
            Write-Host ("Android: no arm64 apk found - shipping highest-name apk instead: " + $arm[0].Name) -ForegroundColor Yellow
        }
        $drop = @($apks | Where-Object { $arm -notcontains $_ })
        if ($drop.Count -gt 0) {
            $park = Join-Path $buildRoot 'android-other-abi'
            New-Item -ItemType Directory -Force -Path $park | Out-Null
            foreach ($d in $drop) {
                foreach ($f in @($d.FullName, ($d.FullName + '.idsig'))) {
                    if (Test-Path $f) { Move-Item -Force $f (Join-Path $park (Split-Path $f -Leaf)) }
                }
                Write-Host ("  parked (not shipped): " + $d.Name) -ForegroundColor DarkGray
            }
            $apks = $arm
        }
        $ksName = (Select-String -Path (Join-Path (Join-Path $repoRoot $ProjectDir) 'ProjectSettings\ProjectSettings.asset') -Pattern '^\s*AndroidKeystoreName:\s*(\S+)' | Select-Object -First 1).Matches[0].Groups[1].Value
        $alias  = (Select-String -Path (Join-Path (Join-Path $repoRoot $ProjectDir) 'ProjectSettings\ProjectSettings.asset') -Pattern '^\s*AndroidKeyaliasName:\s*(\S+)' | Select-Object -First 1).Matches[0].Groups[1].Value
        # Unity resolves a relative AndroidKeystoreName against ProjectSettings\ -
        # the real user.keystore lives THERE (T.'s box, 22.12.), not at project root
        $projAbs = Join-Path $repoRoot $ProjectDir
        $ksClean = $ksName -replace '^\./',''
        $ks = @((Join-Path (Join-Path $projAbs 'ProjectSettings') $ksClean), (Join-Path $projAbs $ksClean)) |
              Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $ks) { $ks = (Join-Path $projAbs $ksClean) }
        if (-not (Test-Path $ks)) { Write-Host "Android: keystore $ks missing on this machine - aborting instead of debug-signing" -ForegroundColor Red; $failed += $t; continue }
        if (-not $KeystorePass) {
            $sp = Read-Host -Prompt "keystore (store) password for $ksName" -AsSecureString
            $KeystorePass = [Net.NetworkCredential]::new('', $sp).Password
        }
        # JKS layers: the store password opens the file, the PRIVATE KEY has
        # its own (CI run 51006890335: 'Cannot recover key' with store pass
        # only - Unity asks both too: Project Keystore / Private Key Password)
        if (-not $KeystoreKeyPass) {
            $kp = Read-Host -Prompt "private key password for alias $alias (ENTER = same as store)" -AsSecureString
            $kpv = [Net.NetworkCredential]::new('', $kp).Password
            if ($kpv) { $KeystoreKeyPass = $kpv } else { $KeystoreKeyPass = $KeystorePass }
        }
        # apksigner: Unity's bundled Android SDK first, then ANDROID_HOME, then PATH
        $editorDir = Split-Path $UnityPath
        $signerCandidates = @()
        $signerCandidates += Get-ChildItem (Join-Path $editorDir 'Data\PlaybackEngines\AndroidPlayer\SDK\build-tools') -Recurse -Filter 'apksigner.bat' -ErrorAction SilentlyContinue
        if ($env:ANDROID_HOME) { $signerCandidates += Get-ChildItem (Join-Path $env:ANDROID_HOME 'build-tools') -Recurse -Filter 'apksigner.bat' -ErrorAction SilentlyContinue }
        $cmd = Get-Command apksigner -ErrorAction SilentlyContinue; if ($cmd) { $signerCandidates += $cmd.Source }
        # Select the NEWEST build-tools entry, and keep its FULL PATH: the
        # call operator stringifies a FileInfo to its bare Name
        # ('apksigner.bat') which then looks like a broken command
        # (T.'s run 22.12. - CommandNotFound on a file that exists).
        $signer = $signerCandidates | Select-Object -Last 1
        if ($signer) {
            $signer = if ($signer.FullName) { $signer.FullName }
                      elseif ($signer.Source) { $signer.Source }
                      else { [string]$signer }
            Write-Host ("  apksigner: " + $signer) -ForegroundColor DarkGray
        }
        if (-not $signer) { Write-Host "Android: apksigner not found (Unity SDK / ANDROID_HOME / PATH all empty) - cannot guarantee signing, aborting target" -ForegroundColor Red; $failed += $t; continue }
        # ground truth: the keystore's own certificate DN
        $ktCandidates = @((Join-Path $editorDir 'Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe'))
        $ktCmd = Get-Command keytool -ErrorAction SilentlyContinue; if ($ktCmd) { $ktCandidates += $ktCmd.Source }
        $kt = $ktCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $kt) { Write-Host "Android: keytool not found - cannot establish the release certificate, aborting target" -ForegroundColor Red; $failed += $t; continue }
        # PS 5.1 + ErrorActionPreference Stop: ANY stderr write from a native
        # tool (keytool's proprietary-format warning, apksigner's JDK notices)
        # throws NativeCommandError mid-statement - the abort LOOKS like a
        # password failure but dies before results are read (T.'s v1.0.9 run
        # 22.12.; same quirk that killed check_keystore_passwords.ps1). Every
        # native call in this block runs under SilentlyContinue; only the
        # captured output and $LASTEXITCODE decide.
        function QuietNativ([scriptblock]$body) {
            # 'Continue' is the ONLY setting under which `cmd 2>&1 | ...`
            # keeps native stderr in the pipeline in PS 5.1: Stop throws the
            # NativeCommandError away, SilentlyContinue DROPS the records
            # outright (both lost the real message; T.'s rerun showed the
            # SilentlyContinue failure mode). Continue neither throws nor
            # drops - the text lands in $out, exit code still decides.
            $eap = $ErrorActionPreference
            $ErrorActionPreference = 'Continue'
            $out = try {
                & $body 2>&1 | ForEach-Object {
                    if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.Exception.Message } else { $_ }
                } | Out-String
            } finally { $ErrorActionPreference = $eap }
            return $out
        }
        function Show-NativDiag([string]$text) {
            ($text -split "`r?`n" | Where-Object { $_.Trim() -and $_ -notmatch 'pass:' } |
                Select-Object -First 6) | ForEach-Object { Write-Host ("    | " + $_) -ForegroundColor DarkYellow }
        }
        # keytool speaks the OPERATING SYSTEM's language: on T.'s German
        # Windows it printed 'Eigentümer: O=GlowPuff' - cert found, DN read,
        # and the English-only 'Owner:' grep still called it missing
        # (gate run 22.12.). -J-Duser.language=en pins English at the JVM
        # level; the regex accepts the German label as second source.
        $ksList = QuietNativ { & $kt '-J-Duser.language=en' '-J-Duser.country=US' -list -v -keystore $ks -alias $alias -storepass $KeystorePass -keypass $KeystoreKeyPass }
        # split to lines FIRST: Select-String over one multi-line string
        # returns .Line = the ENTIRE listing, and a DN compare against the
        # apk's one-line 'certificate DN' can then never match
        $dnLine = ($ksList -split "`r?`n" | Where-Object { $_ -match '^(?:\s)*(?:Owner|Eigent\S*mer):\s*(.+)$' } | Select-Object -First 1)
        $ksDn = if ($dnLine) { $Matches[1].Trim() } else { '' }
        # the cryptographic ground truth: the keystore cert's SHA-256
        $fpLine = ($ksList -split "`r?`n" | Where-Object { $_ -match 'SHA256:\s*([0-9A-Fa-f:]{64,})' } | Select-Object -First 1)
        $ksSha = if ($fpLine) { ($Matches[1] -replace ':','').ToLower() } else { '' }
        if (-not $ksDn) {
            Write-Host "Android: keytool gave no certificate for alias '$alias' from $ks - its own words:" -ForegroundColor Red
            Show-NativDiag $ksList
            $failed += $t; continue
        }
        Write-Host "release certificate: $ksDn" -ForegroundColor DarkGray
        foreach ($apkf in $apks) {
            Write-Host ("re-signing " + $apkf.Name)
            $sout = QuietNativ { & $signer sign --ks $ks --ks-pass "pass:$KeystorePass" --ks-key-alias $alias --key-pass "pass:$KeystoreKeyPass" $apkf.FullName }
            if ($LASTEXITCODE -ne 0) {
                Write-Host "apksigner sign FAILED for $($apkf.Name):" -ForegroundColor Red
                ($sout -split "`n" | Where-Object { $_ -notmatch 'pass:' } | Select-Object -First 5) | ForEach-Object { Write-Host "  $_" }
                if ($sout -match 'Cannot recover key') { Write-Host "  -> that is the PRIVATE KEY password, not the store one" -ForegroundColor Yellow }
                $failed += $t; break
            }
            $vout = QuietNativ { & $signer verify --print-certs $apkf.FullName }
            # line-wise (same trap as the keystore side): a multiline string
            # piped to Select-String yields .Line = the WHOLE verify block -
            # the DN compare then fails on two texts that are IDENTICAL
            # (T.'s run 22.12.: 'apk carries: O=GlowPuff<digests>' vs
            # 'release key: O=GlowPuff')
            $vlines = $vout -split "`r?`n"
            $dnL = ($vlines | Where-Object { $_ -match 'certificate DN:\s*(.+)$' } | Select-Object -First 1)
            $apkDn = if ($dnL) { $Matches[1].Trim() } else { '' }
            $shL = ($vlines | Where-Object { $_ -match 'SHA-256 digest:\s*([0-9a-fA-F:]{64,})' } | Select-Object -First 1)
            $apkSha = if ($shL) { ($Matches[1] -replace ':','').ToLower() } else { '' }
            $match = if ($ksSha -and $apkSha) { $apkSha -eq $ksSha } else { $apkDn -eq $ksDn -and $apkDn }
            if (-not $match) {
                Write-Host "SIGNATURE MISMATCH on $($apkf.Name):`n  apk carries: $apkDn  sha256=$apkSha`n  release key:   $ksDn  sha256=$ksSha" -ForegroundColor Red
                $failed += $t; break
            }
            Write-Host ("  signed + verified against release key: " + $apkDn + $(if ($ksSha) { '  (sha256 match)' } else { '' })) -ForegroundColor Green
        }
        if ($failed -contains $t) { continue }
    }
    $zip = Join-Path $distDir ("release-{0}-{1}.zip" -f $t, $vTag)
    Remove-Item $zip -ErrorAction SilentlyContinue
    # .NET ZipFile, NOT Compress-Archive: PS 5.1's Compress-Archive stores
    # folder separators as BACKSLASHES (visible in the shipped v1.0.9 zips
    # as 'Imperial Admiral_Data\\Managed\\...' entries). Backslashes
    # violate the ZIP spec - Windows Explorer tolerates them, 7-Zip and
    # every non-Windows unzipper produce one garbage file per entry.
    # CreateFromDirectory writes spec-correct forward slashes, same
    # Optimal level, same folder layout at the zip root.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $src, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    $mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Host ("OK  {0}  ->  {1}  ({2} MB, {3:N0}s)" -f $t, $zip, $mb, $sw.Elapsed.TotalSeconds) -ForegroundColor Green
}
} finally {
    # Ctrl+C only kills this PowerShell window - the Start-Process child
    # is a separate process and would keep building as an orphan (which
    # is exactly what poisoned the next start). The finally block runs on
    # Ctrl+C, on exceptions and on normal end: the child never survives.
    if ($proc -and -not $proc.HasExited) {
        Write-Warning ("stopping orphaned Unity (PID $($proc.Id))")
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
        Remove-Item (Join-Path $repoRoot "$ProjectDir\Temp\UnityLockfile") -ErrorAction SilentlyContinue
    }
}

Write-Host ''
if ($failed.Count) {
    Write-Host ("failed targets: " + ($failed -join ', ')) -ForegroundColor Red
    exit 1
}
Write-Host ("all release builds done -> $distDir") -ForegroundColor Green
