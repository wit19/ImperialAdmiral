# Local builds — `tools/build_all_windows.ps1`

One script, all platforms, on your own machine. It drives the same editor
entry points the CI uses, so what you build locally behaves like what the
nightly and the releases ship.

## Where and how

The script lives at `tools/build_all_windows.ps1` in this repo. Run it
**from the repo root** (the folder that contains `ImperialCommander2\`
and `tools\`):

```powershell
powershell -ExecutionPolicy Bypass -File tools\build_all_windows.ps1
```

That builds every release target your machine can build and leaves the
zips in `Dist\`:

| Output | Content |
|---|---|
| `Dist\release-StandaloneWindows64-<version>.zip` | Windows player |
| `Dist\release-StandaloneLinux64.zip` | Linux player |
| `Dist\release-Android.zip` | APK(s), signed with the project's release keystore |
| `Dist\release-StandaloneOSX.zip` | macOS app bundle (`.app`) |

macOS note: building the macOS target **from Windows is supported**
(Unity 2020.3; the macOS target is only unavailable on Linux editors) —
it just needs the **macOS Build Support** module in the used Hub install
(Hub > Installed > gear > Add modules). Without that module the script
drops `StandaloneOSX` with a one-line hint instead of a confusing Unity
error. Verified from the nightly side: the CI's Linux build produces a
real bundle (`imperial-admiral.app/Contents/MacOS/<product>`).

## Parameters

Version in the file names: the script reads `appVersion` from
`DataStore.cs` (the same string the title screen shows) and appends it;
`-Version 1.1.0` overrides for release cutting.

Android `versionCode` is DERIVED, never hand-toggled (both
`ReleaseBuild` and `NightlyBuild`): `vX.Y.Z` from `DataStore.appVersion`
becomes `X*10000+Y*100+Z` (v1.0.9 -> 10009, v1.0.10 -> 10010, v1.1.0 ->
11000; a `-dev.N` nightly simply carries its upcoming release's code -
equal codes install fine over each other, only LOWER ones Android
refuses). Bumping the version line therefore bumps the Android counter
automatically; a release whose version cannot be parsed aborts instead
of silently shipping a stale code.

```powershell
-Targets StandaloneWindows64,Android   # build a subset
-UnityVersion 2020.3.49f1              # pick a Hub install by version name
-UnityPath "D:\Spiele\Unity\Editor\Unity.exe"  # full exe path (wins over -UnityVersion)
-ProjectDir ImperialCommander2         # only if the layout ever changes
```

Installed Hub versions: `Get-ChildItem 'C:\Program Files\Unity\Hub\Editor'`
— the script prints this list itself if your `-UnityVersion` is missing.

## What it actually calls

- **Release mode (default): `ReleaseBuild.Build`** (`Assets/Editor/ReleaseBuild.cs`)
  — official package id, project signing keystore, player named after
  `productName`, same zip layout as the official releases. Android
  **aborts (exit 2)** if `ProjectSettings > Publishing` points at a
  keystore file that is not on your machine: a debug-signed release must
  never exist, and Unity would otherwise fall back silently.
  **And Unity's signing is not trusted even when the file exists:** the
  script re-signs every apk itself with `apksigner` (Unity's bundled
  Android SDK, else `ANDROID_HOME`, else PATH) using the project
  keystore - it asks for the keystore password once per run - and then
  compares the certificate DN inside each apk against the DN of the
  keystore's own alias. Any mismatch or missing tool = target failed,
  no zip. (Background: the OFFICIAL v1.0.7 apk was found debug-signed,
  and CI nightlies proved Unity ignores keystores silently - so "file
  present" alone never proved anything; see commit history 21.12.)
- The nightly CI calls `NightlyBuild.Build` instead — same player name
  and the RELEASE package id (one-game law, 22.12.): nightlies are
  signed with the release keystore from GitHub secrets and install over
  the official app and back without save loss. Details:
  `docs/ANDROID_build.md` and the run history in the repo commits.
- The nightly release READS as rolling (T. ruling 25.12.): the release
  job first deletes the old `nightly` release (tag survives) and
  force-moves tag `nightly` to the commit it just built, then creates a
  fresh release. GitHub refuses to edit a release's created_at and sorts
  by it, so delete-and-recreate is the only honest way to keep the
  nightly above fresh version releases - and the tag move re-points the
  auto source archives (`Source code.zip/tar.gz`) at the tree actually
  built. Cost: the release is absent for a few seconds mid-run.

## Release-cut checklist (Android notes — REQUIRED)

- **Until the first release cut after 2026-12-22:** every release note
  must tell Android users that the signing key changed (older official
  apks up to v1.0.8 were debug-signed — a packaging bug found 21.12.):
  ONE uninstall + reinstall is required, saves on the device cannot
  survive the uninstall. Wording for release notes: see the Android
  paragraph of the nightly release page (generated from
  `.github/workflows/nightly.yml`), which states this verbatim.
- Once NO published install predates the switch anymore, drop the note.

## Failure behaviour

Unity's batch mode sometimes reports success for failed builds, so the
script checks the exit code **and** scans the Unity log
(`Build\logs\release-<Target>.log`) for hard errors before it zips. A
failing target prints its last 20 log lines and the script exits 1;
the other targets still get built.
