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
            Debug.Log("[ReleaseBuild] Android: signing with release keystore " + ksName
                + " (alias " + PlayerSettings.Android.keyaliasName + ")");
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
