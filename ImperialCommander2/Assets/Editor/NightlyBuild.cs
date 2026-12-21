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
using UnityEditor.AddressableAssets.Settings;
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
                // Stable NIGHTLY keystore (secret), never the release key
                // and never the per-runner debug key: a fresh debug key per
                // CI run means every nightly collides with yesterday's
                // (same package id, different signature -> reinstall
                // hell). NIGHTLY_KEYSTORE_B64/PASS are throwaway nightly
                // credentials; without them we fall back to the old debug
                // behaviour (nightly still builds, just cannot
                // self-upgrade).
                var ksB64 = Environment.GetEnvironmentVariable( "NIGHTLY_KEYSTORE_B64" );
                var ksPass = Environment.GetEnvironmentVariable( "NIGHTLY_KEYSTORE_PASS" );
                if ( !string.IsNullOrEmpty( ksB64 ) && !string.IsNullOrEmpty( ksPass ) )
                {
                    var ksPath = Path.Combine( Path.GetTempPath(), "nightly.keystore" );
                    File.WriteAllBytes( ksPath, Convert.FromBase64String( ksB64 ) );
                    PlayerSettings.Android.keystoreName = ksPath;
                    PlayerSettings.Android.keystorePass = ksPass;
                    PlayerSettings.Android.keyaliasName = "nightly";
                    PlayerSettings.Android.keyaliasPass = ksPass;
                    Debug.Log( "[NightlyBuild] Android: stable nightly keystore (self-updating nightlies)" );
                }
                else
                {
                    // debug keystore only: CI must never hold release signing
                    // material, and an unsigned APK is exactly what a nightly is.
                    PlayerSettings.Android.keystoreName = string.Empty;
                    PlayerSettings.Android.keystorePass = string.Empty;
                    PlayerSettings.Android.keyaliasName = string.Empty;
                    PlayerSettings.Android.keyaliasPass = string.Empty;
                    Debug.Log( "[NightlyBuild] Android: no NIGHTLY_KEYSTORE secrets - debug keystore (no self-update)" );
                }
                // Co-existence law (T. 21.12.): the nightly gets its OWN
                // package id so it never displaces or collides with an
                // installed official build on the same device.
                PlayerSettings.SetApplicationIdentifier( BuildTargetGroup.Android,
                    PlayerSettings.GetApplicationIdentifier( BuildTargetGroup.Android ) + ".nightly" );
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
        // Where does the content actually land? Addressables.LibraryPath is
        // "Library/com.unity.addressables/" (Addressables.cs:523), so the
        // EDITOR build output is Library/com.unity.addressables/aa/<target> -
        // Assets/StreamingAssets stays EMPTY by design and only the player
        // build's AddressablesPlayerBuildProcessor copies the tree into the
        // package. A guard reading Assets/StreamingAssets exit-3'd two green
        // content builds (runs 50764448792 + 50768489371). Ask Addressables
        // itself for the build path and search that tree for catalog+bundles.
        var aaRoot = UnityEngine.AddressableAssets.Addressables.BuildPath;
        var catalogs = Directory.Exists( aaRoot )
            ? Directory.GetFiles( aaRoot, "catalog.json", SearchOption.AllDirectories )
            : Array.Empty<string>();
        var bundles = Directory.Exists( aaRoot )
            ? Directory.GetFiles( aaRoot, "*.bundle", SearchOption.AllDirectories )
            : Array.Empty<string>();
        if ( catalogs.Length == 0 || bundles.Length == 0 )
        {
            Debug.LogError( $"[NightlyBuild] content build reported success but {aaRoot} holds {catalogs.Length} catalogs / {bundles.Length} bundles" );
            EditorApplication.Exit( 3 );
            return;
        }
        Debug.Log( $"[NightlyBuild] addressables content: {catalogs.Length} catalogs, {bundles.Length} bundles under {aaRoot}" );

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
