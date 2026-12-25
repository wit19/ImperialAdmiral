#if UNITY_EDITOR
// Release build entry point for LOCAL builds (tools/build_all_windows.ps1).
// Deliberately NOT NightlyBuild: no .nightly package id, no nightly
// keystore, no -nightly file names. Signing rides the project's own
// ProjectSettings Android keystore entry (user.keystore next to the
// project) - and a release that cannot find its keystore ABORTS instead
// of shipping a debug-signed "release" (the exact failure mode the CI
// nightlies proved four times: Unity debug-signs silently).
// Output layout mirrors the official release zips: Build/<Platform>/
// carries the player under the product name, Android keeps the project's
// ABI selection (official release ships per-ABI APKs).
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ReleaseBuild
{
    public static void Build()
    {
        var target = EditorUserBuildSettings.activeBuildTarget;
        // Output lives next to the PROJECT, never next to the process CWD:
        // Unity switches its working directory to the project folder on
        // startup (CI proves it since day one), and the 21.12. local run
        // proved the CWD assumption misplaces the player one level up.
        var root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Build");
        Directory.CreateDirectory(root);

        var scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();
        if (scenes.Length == 0)
        {
            Debug.LogError("[ReleaseBuild] no enabled scenes in EditorBuildSettings - refusing an empty player");
            EditorApplication.Exit(1);
            return;
        }

        var platform = target.ToString();
        var productName = PlayerSettings.productName;
        var location = Path.Combine(root, platform, productName);
        // BuildPipeline takes locationPathName LITERALLY - it appends
        // nothing. Handing it the bare product name on Windows shipped the
        // v1.0.9 player as an extensionless "Imperial Admiral" (MZ header,
        // valid exe, but no .exe - double-click does nothing and Explorer
        // calls it "Datei"; T. 25.12.). NightlyBuild always wrote
        // "...exe" for Windows - the release path now states the extension
        // the same way. macOS appends its .app bundle itself (verified in
        // the shipped v1.0.9 OSX zip), Linux wants no extension at all.
        if (target == BuildTarget.StandaloneWindows64 || target == BuildTarget.StandaloneWindows)
            location += ".exe";

        // Same trap, second victim (T. 25.12.: "die alte Datei ohne .exe
        // ist auch noch da"): BuildPipeline never deletes an OUTDATED
        // player at a neighbouring path - the v1.0.9-era extensionless
        // "<productName>" file survived the locationPathName fix and rode
        // into the next zip right next to the correct .exe. Sweep it.
        if (target == BuildTarget.StandaloneWindows64 || target == BuildTarget.StandaloneWindows)
        {
            var stale = Path.Combine(root, platform, productName);
            if (File.Exists(stale))
            {
                File.Delete(stale);
                Debug.Log($"[ReleaseBuild] swept stale extensionless player {stale}");
            }
        }

        if (target == BuildTarget.Android)
        {
            // Release signing law: the project's keystore entry must point
            // at a REAL file, or the APK ships debug-signed and every
            // future release update breaks. Fail loud instead.
            var ksName = PlayerSettings.Android.keystoreName;
            // Unity's Publishing UI resolves a relative AndroidKeystoreName
            // against ProjectSettings/, NOT the project root (found the
            // real user.keystore in ProjectSettings/ on T.'s box 22.12. -
            // the root-only probe here would have false-aborted his REAL
            // release keystore). Check every candidate Unity might mean.
            string ksReal = null;
            if (!string.IsNullOrEmpty(ksName))
            {
                if (Path.IsPathRooted(ksName)) ksReal = ksName;
                else
                {
                    var proj = Directory.GetParent(Application.dataPath).FullName;
                    foreach (var cand in new[]
                    {
                        Path.Combine(Path.Combine(proj, "ProjectSettings"), ksName),
                        Path.Combine(proj, ksName),
                        Path.Combine(proj, Path.Combine("ProjectSettings", ksName))
                    })
                        if (File.Exists(cand)) { ksReal = cand; break; }
                    ksReal = ksReal ?? Path.Combine(proj, ksName); // for the error message
                }
            }
            if (string.IsNullOrEmpty(ksReal) || !File.Exists(ksReal))
            {
                Debug.LogError("[ReleaseBuild] Android: PlayerSettings keystore '" + ksName
                    + "' does not exist on this machine - refusing to build a debug-signed release. "
                    + "Restore the release keystore (ProjectSettings\\user.keystore is where Unity's UI puts it) or fix ProjectSettings > Publishing.");
                EditorApplication.Exit(2);
                return;
            }
            // one-apk law (T. 22.12., mirrors NightlyBuild): build arm64
            // ONLY. The official release page has always shipped the single
            // arm64-v8a apk, two apks in one zip only confuse the player,
            // and the split folder wastes half the build. (Old 32-bit-only
            // devices keep their last install - same as every release
            // before, the release page never offered armv7.)
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            Debug.Log("[ReleaseBuild] Android: signing with release keystore " + ksName
                + " (alias " + PlayerSettings.Android.keyaliasName + ")");

            // versionCode auto-count (T. 22.12.): derived from
            // DataStore.appVersion - the SAME single source the title badge
            // and the update check read - instead of a hand-toggled
            // ProjectSettings switch someone must remember. v<X>.<Y>.<Z>
            // (any -dev.N suffix ignored) becomes X*10000+Y*100+Z: v1.0.9
            // -> 10009, v1.0.10 -> 10010, v1.1.0 -> 11000, monotonically
            // ordered like the versions themselves (valid while Y,Z<=99).
            // Unity's split-APK scheme adds a 100000-per-ABI offset on top,
            // our range stays far below it, and the old manual code 2
            // (=200002 arm64) is cleanly below the derived 210009.
            // A release whose version cannot be parsed must NOT silently
            // reuse an old code (that is how update-blockers are born):
            // fail loud, like every other signing law in this file.
            var vm = System.Text.RegularExpressions.Regex.Match(
                DataStore.appVersion, @"^v(\d+)\.(\d+)\.(\d+)");
            if (!vm.Success)
            {
                Debug.LogError("[ReleaseBuild] Android: DataStore.appVersion '" + DataStore.appVersion
                    + "' is not v<major>.<minor>.<patch> - refusing to guess a versionCode");
                EditorApplication.Exit(4);
                return;
            }
            var vcode = int.Parse(vm.Groups[1].Value) * 10000
                      + int.Parse(vm.Groups[2].Value) * 100
                      + int.Parse(vm.Groups[3].Value);
            PlayerSettings.Android.bundleVersionCode = vcode;
            AssetDatabase.SaveAssets();
            Debug.Log($"[ReleaseBuild] Android: versionCode {vcode} derived from {DataStore.appVersion}");
        }

        var opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = location,
            target = target,
            options = BuildOptions.None,
        };

        Debug.Log($"[ReleaseBuild] target={target} path={location} scenes={scenes.Length}");

        // Addressables content FIRST - same law as the nightly:
        // StreamingAssets is gitignored, a fresh checkout has no runtime
        // catalog, and the player would ship without tile textures.
        AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult addrResult);
        if (!string.IsNullOrEmpty(addrResult.Error))
        {
            Debug.LogError("[ReleaseBuild] Addressables build failed: " + addrResult.Error);
            EditorApplication.Exit(3);
            return;
        }

        var report = BuildPipeline.BuildPlayer(opts);
        var summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[ReleaseBuild] FAILED {target}: {summary.result} errors={summary.totalErrors}");
            EditorApplication.Exit(1);
            return;
        }
        Debug.Log($"[ReleaseBuild] OK {target} -> {location} ({summary.totalSize / (1024 * 1024)} MB)");
    }
}
#endif
