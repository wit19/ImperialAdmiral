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
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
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

        Debug.Log( $"[NightlyBuild] target={target} path={location} scenes={scenes.Length}" );

        // Addressables content FIRST. StreamingAssets is gitignored (repo
        // law: no built bundles in git), so a fresh CI checkout has NO
        // runtime catalog - without this step the player ships without tile
        // textures and mission data ("LoadTile()::Empire_7B not found",
        // Windows nightly 21.12.). BuildPlayerContent runs the project's
        // active data builder for the ACTIVE target, so every platform
        // gets its own bundles + catalog into StreamingAssets/aa, exactly
        // like the manual editor build the releases ride on.
        AddressableAssetSettings.BuildPlayerContent( out AddressablesPlayerBuildResult addrResult );
        if ( !string.IsNullOrEmpty( addrResult.Error ) )
        {
            Debug.LogError( $"[NightlyBuild] Addressables content build FAILED: {addrResult.Error}" );
            EditorApplication.Exit( 2 );
            return;
        }
        var catalog = Path.Combine( Application.streamingAssetsPath, "aa", "catalog.json" );
        if ( !File.Exists( catalog ) )
        {
            Debug.LogError( $"[NightlyBuild] content build reported success but {catalog} is missing" );
            EditorApplication.Exit( 3 );
            return;
        }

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
