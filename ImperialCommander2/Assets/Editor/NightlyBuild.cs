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
                // Single arm64 APK (run 50771237038: with both ABIs enabled
                // 2020.3 emitted a FOLDER of per-ABI APKs instead of the
                // file at locationPathName - playtesters cannot be asked to
                // guess which one to install). arm64 matches what the
                // official release ships ("Imperial.Admiral.arm64-v8a.apk").
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                // Keystore law: game-ci's docker ONLY forwards its own
                // UNITY_* whitelist - the custom NIGHTLY_KEYSTORE_B64 env
                // never reached Unity (run 50771237038 logged "no
                // NIGHTLY_KEYSTORE secrets"). The file arrives decoded at
                // the container path the workflow passes via
                // UNITY_ANDROID_KEYSTORE_NAME. game-ci does NOT reliably
                // apply those vars to PlayerSettings when a custom
                // buildMethod runs (run 50793662843 still built with the
                // project's user.keystore entry -> silent per-run debug
                // key, APK cert "CN=Android Debug" proven). So apply them
                // HERE; ProjectSettings' user.keystore fallback stays
                // untouched when the vars are absent (forks, desktop).
                var ksName = Environment.GetEnvironmentVariable( "UNITY_ANDROID_KEYSTORE_NAME" );
                var ksPass2 = Environment.GetEnvironmentVariable( "UNITY_ANDROID_KEYSTORE_PASS" );
                var ksAlias = Environment.GetEnvironmentVariable( "UNITY_ANDROID_KEYALIAS_NAME" );
                if ( !string.IsNullOrEmpty( ksName ) && File.Exists( ksName ) )
                {
                    PlayerSettings.Android.keystoreName = ksName;
                    PlayerSettings.Android.keystorePass = ksPass2;
                    PlayerSettings.Android.keyaliasName = ksAlias;
                    PlayerSettings.Android.keyaliasPass = Environment.GetEnvironmentVariable( "UNITY_ANDROID_KEYALIAS_PASS" );
                    Debug.Log( $"[NightlyBuild] Android: nightly keystore applied: {ksName} (alias {ksAlias}) - self-updating nightlies" );
                }
                else
                {
                    Debug.Log( string.IsNullOrEmpty( PlayerSettings.Android.keystoreName )
                        ? "[NightlyBuild] Android: NO keystore configured -> Unity debug keystore (rotates per runner, no self-update)"
                        : $"[NightlyBuild] Android keystore: {PlayerSettings.Android.keystoreName} (alias {PlayerSettings.Android.keyaliasName})" );
                }
                // Co-existence law (T. 21.12.): the nightly gets its OWN
                // package id so it never displaces or collides with an
                // installed official build on the same device. PROVEN in
                // run 50771237038's APK manifest: com.wit19.ImperialAdmiral.nightly.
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
