#if UNITY_EDITOR
// Nightly CI build entry point (GitHub Actions, game-ci/unity-builder).
// The workflow calls:  -executeMethod NightlyBuild.Build -buildTarget <t>
// The scene list is the project's own EditorBuildSettings (enabled only) -
// CI never hand-picks scenes. Android signs with the nightly-only
// keystore dropped into the tree by the workflow (sibling-file route -
// env never crosses into Unity's container); forks without the files
// ride Unity's debug keystore. Every desktop target builds as the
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
                // Keystore law (runs 50771237038, 50793662843, 50797276246):
                // game-ci's docker forwards NOTHING custom to Unity - not
                // even the documented UNITY_ANDROID_KEYSTORE_* set (each
                // var appears exactly ONCE in the run log: the step env
                // echo, never inside the container; buildMethod reads saw
                // empty twice). The ONLY channel that provably crosses the
                // boundary is the checked-out tree: the workflow decodes
                // the nightly keystore to ImperialCommander2/nightly
                // .keystore and its password to nightly.keystore.pass
                // (container saw both, 2.7K listing, run 50797276246).
                // Fixed filenames, applied HERE; absent (forks, desktop)
                // -> ProjectSettings' user.keystore entry keeps the old
                // behaviour untouched. CWD is NOT guaranteed to be the
                // project root in game-ci's container, so probe both the
                // CWD and the true project root (parent of Assets/).
                string ksPath = null, passPath = null;
                foreach (var ksRoot in new[]
                {
                    Directory.GetCurrentDirectory(),
                    Directory.GetParent(Application.dataPath).FullName
                })
                {
                    var candKs = Path.Combine(ksRoot, "nightly.keystore");
                    var candPass = Path.Combine(ksRoot, "nightly.keystore.pass");
                    if (File.Exists(candKs) && File.Exists(candPass)) { ksPath = candKs; passPath = candPass; break; }
                }
                if (ksPath != null)
                {
                    // Fail LOUD on wrong credentials (runs 50806025777 +
                    // 50811552203 + 50816409006: Unity swallows ANY
                    // unopenable/unreadable keystore and ships a
                    // debug-signed APK - log said "applied" three times,
                    // the cert said Android Debug three times).
                    // Format law (5th layer): OpenSSL-PKCS12 opens fine
                    // in Mono X509 yet Unity's own publisher still could
                    // not use it - the era-native format is JKS, so the
                    // v4 nightly keystore is JKS (magic 0xFEEDFEED). JKS
                    // cannot be opened by X509Certificate2 at all, so JKS
                    // files are validated RUNNER-side by keytool in the
                    // workflow decode step (real Java sees the alias);
                    // PKCS12 twins keep the in-build X509 pre-open test.
                    byte[] head = new byte[4];
                    using (var fs = File.OpenRead(ksPath)) { fs.Read(head, 0, 4); }
                    bool isJks = head[0] == 0xFE && head[1] == 0xED && head[2] == 0xFE && head[3] == 0xED;
                    if (!isJks)
                    {
                        var x509 = Type.GetType(
                            "System.Security.Cryptography.X509Certificates.X509Certificate2, System.Security.Cryptography.X509Certificates");
                        if (x509 == null)
                        {
                            // assembly may not be loaded yet in a fresh editor domain
                            try
                            {
                                System.Reflection.Assembly.Load("System.Security.Cryptography.X509Certificates");
                                x509 = Type.GetType("System.Security.Cryptography.X509Certificates.X509Certificate2");
                            }
                            catch (Exception) { }
                        }
                        if (x509 == null)
                        {
                            throw new Exception("[NightlyBuild] Android: X509Certificate2 type unavailable - cannot pre-verify keystore, refusing blind signing");
                        }
                        try
                        {
                            Activator.CreateInstance(x509, new object[] { ksPath, File.ReadAllText(passPath).Trim() });
                        }
                        catch (Exception e)
                        {
                            // mono's real complaint hides behind the reflection
                            // wrapper - unwrap or the log is worthless (run
                            // 50806025777: "target of an invocation" vs the
                            // actual "Input data cannot be coded as a valid
                            // certificate" = Mono cannot read JDK25 PKCS12)
                            var real = e is System.Reflection.TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e;
                            throw new Exception("[NightlyBuild] Android: nightly keystore does not open with nightly.keystore.pass - aborting instead of silently debug-signing: " + real.GetType().Name + ": " + real.Message);
                        }
                    }
                    else
                    {
                        Debug.Log("[NightlyBuild] Android: JKS keystore detected - alias was keytool-verified runner-side in the workflow decode step");
                    }
                    PlayerSettings.Android.keystoreName = ksPath;
                    PlayerSettings.Android.keystorePass = File.ReadAllText(passPath).Trim();
                    var aliasPath = Path.Combine(Path.GetDirectoryName(ksPath), "nightly.keystore.alias");
                        PlayerSettings.Android.keyaliasName = File.Exists(aliasPath)
                            ? File.ReadAllText(aliasPath).Trim()   // release keystore: alias secret drops this file
                            : "nightly";
                    PlayerSettings.Android.keyaliasPass = PlayerSettings.Android.keystorePass;
                    // PERSIST before BuildPipeline: run 50811552203 showed
                    // the player build RELOADS the app domain and RE-IMPORTS
                    // ProjectSettings.asset from disk one second after the
                    // setters ran - in-memory-only values were lost and the
                    // Android publisher saw the old user.keystore entry and
                    // debug-signed again (13:37:44 applied -> 13:37:45
                    // "Start importing ProjectSettings/ProjectSettings.asset"
                    // + "Registering precompiled user dll's").
                    AssetDatabase.SaveAssets();
                    Debug.Log("[NightlyBuild] Android: nightly keystore applied from sibling files + ProjectSettings persisted - self-updating nightlies");
                }
                else
                {
                    Debug.Log( string.IsNullOrEmpty( PlayerSettings.Android.keystoreName )
                        ? "[NightlyBuild] Android: NO keystore configured -> Unity debug keystore (rotates per runner, no self-update)"
                        : $"[NightlyBuild] Android keystore: {PlayerSettings.Android.keystoreName} (alias {PlayerSettings.Android.keyaliasName})" );
                }
                // One-game law (T. 22.12., supersedes the co-existence law
                // of 21.12.): the nightly ships the RELEASE package id and
                // the release keystore (via the workflow secrets) - nighty
                // and release are one and the same app, like on desktop.
                // Any user may cross nightly<->release in either direction
                // without ever losing a save. The old com.wit19.
                // ImperialAdmiral.nightly installs become orphaned apps
                // after this change (old saves live there until uninstalled).
                // versionCode auto-count (T. 22.12., same law as
                // ReleaseBuild): derived from DataStore.appVersion
                // (v<X>.<Y>.<Z>, -dev.N suffix ignored) as X*10000+Y*100+Z,
                // so a nightly of the UPCOMING release always carries that
                // release's code - crossings nightly<->release stay
                // installable (equal codes are allowed, only LOWER ones are
                // refused) and no hand-toggled switch can rot. Unparseable
                // version = abort loudly: a silent stale code would one day
                // block the very update chain this whole saga fixed.
                var vm = System.Text.RegularExpressions.Regex.Match(
                    DataStore.appVersion, @"^v(\d+)\.(\d+)\.(\d+)");
                if (!vm.Success)
                    throw new Exception("[NightlyBuild] Android: DataStore.appVersion '"
                        + DataStore.appVersion + "' is not v<major>.<minor>.<patch> - refusing to guess a versionCode");
                var vcode = int.Parse(vm.Groups[1].Value) * 10000
                          + int.Parse(vm.Groups[2].Value) * 100
                          + int.Parse(vm.Groups[3].Value);
                PlayerSettings.Android.bundleVersionCode = vcode;
                AssetDatabase.SaveAssets();
                Debug.Log($"[NightlyBuild] Android: versionCode {vcode} derived from {DataStore.appVersion}");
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
