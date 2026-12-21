#if UNITY_EDITOR
// Nightly CI build entry point (GitHub Actions, game-ci/unity-builder).
// The workflow calls:  -executeMethod NightlyBuild.Build -buildTarget <t>
// The scene list is the project's own EditorBuildSettings (enabled only) -
// CI never hand-picks scenes. Android rides the debug keystore (no customer
// signing material anywhere in CI); every desktop target builds as the
// project configures it. Failure exits non-zero so the runner marks the
// job red - never a silent half-build artifact.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NightlyBuild
{
    public static void Build()
    {
        var target = EditorUserBuildSettings.activeBuildTarget;
        var root = Path.Combine(Directory.GetCurrentDirectory(), "Build");
        Directory.CreateDirectory(root);

        var scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();
        if (scenes.Length == 0)
        {
            Debug.LogError("[NightlyBuild] no enabled scenes in EditorBuildSettings - refusing an empty player");
            EditorApplication.Exit(1);
            return;
        }

        var platform = target.ToString();
        var location = Path.Combine(root, platform);
        switch (target)
        {
            case BuildTarget.Android:
                location = Path.Combine(location, "imperial-admiral-nightly.apk");
                // debug keystore only: CI must never hold release signing
                // material, and an unsigned APK is exactly what a nightly is.
                PlayerSettings.Android.keystoreName = string.Empty;
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasName = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                break;
            case BuildTarget.StandaloneWindows64:
            case BuildTarget.StandaloneWindows:
                location = Path.Combine(location, "imperial-admiral-nightly.exe");
                break;
            default:
                location = Path.Combine(location, "imperial-admiral-nightly");
                break;
        }

        var opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = location,
            target = target,
            options = BuildOptions.None,
        };

        Debug.Log($"[NightlyBuild] target={target} path={location} scenes={scenes.Length}");
        var report = BuildPipeline.BuildPlayer(opts);
        var summary = report.summary;
        Debug.Log($"[NightlyBuild] result={summary.result} size={summary.totalSize} time={summary.totalTime}");
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[NightlyBuild] FAILED: {summary.result} ({summary.totalErrors} errors)");
            EditorApplication.Exit(1);
        }
    }
}
#endif
