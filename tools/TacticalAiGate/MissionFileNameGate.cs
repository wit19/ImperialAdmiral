// P58 nameplate gate (Player-44, T. 01.12.): every shipped mission JSON must
// carry a "fileName" field equal to its own disk file name (OrdinalIgnoreCase
// - the exact keying law of the runtime readers). LoadMissionFromResource
// keys the WHOLE tactical data lane on THAT field: the DP anchor table
// (DeploymentAnchors.RowsForMission), the M14e hero entries, the duty-truth
// table and the belief layer all look a mission up by the loaded mission's
// fileName. Upstream shipped CORE12.json with the stale plate
// "RU-CORE12.json" (import a7bb921) and the entire lane was silently dead in
// playtest Player-44: every spawn decision fell to the seed chain
// ("hero entries: 0 field(s)", every dp-score row anchor=- dist=0
// decided=seed). Zero-fixture gate over the shipped corpus, fail-closed like
// MissionCriticalGate:
//   1. one parseable JSON per mission file, fileName present and non-empty;
//   2. plate == disk file name (the runtime keying law, OrdinalIgnoreCase);
//   3. identity: no two mission files may wear the same plate (all tables key
//      on it - a shared plate silently blinds one of the two missions).
// Corpus count pinned exactly like MissionCriticalGate (138 missions).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TacticalAI.Core;

public static class MissionFileNameGate
{
    static int fails = 0;
    static void Ok(bool cond, string what)
    {
        Console.WriteLine((cond ? "PASS " : "FAIL ") + what);
        if (!cond) fails++;
    }

    static readonly string App =
        "/home/open/work/ia-ai/ImperialCommander2/ImperialCommander2";

    public static void Run()
    {
        var root = Path.Combine(App, "Assets", "Resources", "SagaMissions");
        if (!Directory.Exists(root))
        {
            Console.WriteLine("FAIL SagaMissions corpus missing: " + root);
            Environment.ExitCode = 1;
            Console.WriteLine("MissionFileNameGate: 1 FAIL");
            return;
        }
        var files = Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
                             .OrderBy(f => f, StringComparer.Ordinal).ToList();
        Ok(files.Count == 138, "mission corpus count == 138 (got " + files.Count + ")");

        int checkedCount = 0;
        var plates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            var disk = Path.GetFileName(f);
            string plate = null;
            try
            {
                var doc = Json.AsDict(Json.Parse(File.ReadAllText(f)));
                plate = doc == null ? null : Json.AsStr(Json.Get(doc, "fileName", null));
            }
            catch (Exception) { /* a parse failure lands in the FAIL below */ }
            checkedCount++;
            if (string.IsNullOrEmpty(plate))
            {
                Ok(false, "fileName present and file parseable: " + disk);
                continue;
            }
            if (!string.Equals(plate, disk, StringComparison.OrdinalIgnoreCase))
            {
                Ok(false, "nameplate matches disk: " + disk + " wears '" + plate + "'");
                continue;
            }
            string other;
            if (plates.TryGetValue(plate, out other))
            {
                Ok(false, "nameplate unique: '" + plate + "' worn by " + other + " and " + disk);
                continue;
            }
            plates[plate] = disk;
        }
        Ok(checkedCount == 138, "all 138 mission files parsed and checked (got " + checkedCount + ")");
        Ok(plates.Count == checkedCount, "every plate distinct (" + plates.Count + " distinct)");
        if (fails > 0) Environment.ExitCode = 1;
        Console.WriteLine("MissionFileNameGate: " + (fails == 0 ? "ALL PASS" : fails + " FAIL") +
                          " | plates=" + plates.Count + "/" + checkedCount);
    }
}
