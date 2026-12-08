using System;
using System.IO;

// P75 (Thomas 08.12.: 'Das geht nicht mit dem absoluten Pfad'): every gate
// used to hardcode /home/open/work/ia-ai/ImperialCommander2 - a clone on
// another build machine was dead on arrival. The root is now DISCOVERED:
// walk up from the binary until the repo marker exists, optional override
// via IC2_REPO. Fail-closed: gates that cannot find the repo say so loudly.
static class RepoRoot
{
    static readonly string Marker = Path.Combine(
        "ImperialCommander2", "Assets", "Resources", "SagaMissions");

    public static string Find()
    {
        var env = Environment.GetEnvironmentVariable("IC2_REPO");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(Path.Combine(env, Marker)))
            return Path.GetFullPath(env);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, Marker)))
                return dir.FullName;
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, Marker)))
                return dir.FullName;
        throw new InvalidOperationException(
            "IC2 repo root not found (marker '" + Marker + "' missing above " +
            AppContext.BaseDirectory + "); set IC2_REPO=<repo path>");
    }

    // For probing contexts (TabooLintGate candidate list): never throw.
    public static string Try()
    {
        try { return Find(); } catch { return ""; }
    }

    public static string Root { get { return Find(); } }
    public static string App { get { return Path.Combine(Find(), "ImperialCommander2"); } }
}
