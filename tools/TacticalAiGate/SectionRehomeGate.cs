// F1 live gate (CONCEPT_wachzone_sections_dengar, T. ruling 02.01.): the
// SHIPPED re-home table (tools/section_rehome_mine.py) must mirror the real
// mission corpus - zero fixtures. Laws, all against the REAL files in
// Assets/Resources/SagaMissions:
//   1. schema + columns + pinned census (rows, missions, per-type homed).
//   2. every row's entity GUID exists in its mission, and the entity is
//      STILL authored into the catch-all bucket there (a row for a named
//      entity is a lie: the law would override authored truth).
//   3. entityType column matches the entity's type in the mission file;
//      entityName matches the authored name.
//   4. the row's section GUID is a REAL named section of that same mission
//      (mapSections) and never the bucket itself - no phantom homes.
//   5. key uniqueness: one row per (missionFile, entityGuid).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TacticalAI.Core;

public static class SectionRehomeGate
{
    static int fails = 0;
    static void Ok(bool cond, string what)
    {
        Console.WriteLine((cond ? "PASS " : "FAIL ") + what);
        if (!cond) fails++;
    }

    const string BUCKET = "11111111-1111-1111-1111-111111111111";
    static readonly Dictionary<string, long> TYPE_NUM =
        new Dictionary<string, long> { { "terminal", 1 }, { "crate", 2 },
                                       { "dp", 3 }, { "door", 6 } };

    public static void Run()
    {
        var app = RepoRoot.App;
        var tablePath = Path.Combine(app, "Assets", "Resources", "Data",
                                     "taktische_section_rehome.json");
        Console.WriteLine("== SectionRehomeGate");
        if (!File.Exists(tablePath))
        {
            Console.WriteLine("FAIL taktische_section_rehome.json missing");
            Environment.ExitCode = 1; fails++;
            return;
        }
        var doc = Json.AsDict(Json.Parse(File.ReadAllText(tablePath)));
        var meta = Json.AsDict(Json.Get(doc, "_meta", null));
        Ok(Json.AsStr(Json.Get(meta, "schema", "")) == "tacai.section_rehome/1",
           "schema tacai.section_rehome/1");
        var cols = Json.AsList(Json.Get(doc, "columns", null)) ?? new List<object>();
        Ok(string.Join(",", cols.Select(Json.AsStr)) ==
           "missionFile,entityGuid,sectionGuid,entityType,entityName",
           "columns shape");
        var rows = Json.AsList(Json.Get(doc, "rows", null)) ?? new List<object>();

        // ---- pinned census (mine of 02.01., repin via re-running the miner)
        Ok(rows.Count == 917, "rows == 917");
        var perType = new Dictionary<string, int>();
        var perMission = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows)
        {
            var c = Json.AsList(r);
            if (c == null || c.Count != 5) { Ok(false, "row shape (ragged row)"); continue; }
            var t = Json.AsStr(c[3]);
            perType[t] = perType.TryGetValue(t, out var n) ? n + 1 : 1;
            perMission.Add(Json.AsStr(c[0]));
        }
        Ok(perType.TryGetValue("terminal", out var te) && te == 37, "homed terminal == 37");
        Ok(perType.TryGetValue("crate", out var cr) && cr == 120, "homed crate == 120");
        Ok(perType.TryGetValue("dp", out var dp) && dp == 636, "homed dp == 636");
        Ok(perType.TryGetValue("door", out var dr) && dr == 124, "homed door == 124");
        Ok(perMission.Count == 95, "missions covered == 95");

        // ---- data-exists over the REAL mission files
        var missionsDir = Path.Combine(app, "Assets", "Resources", "SagaMissions");
        var cache = new Dictionary<string, Dictionary<string, object>>(
            StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int phantom = 0, notBucket = 0, wrongType = 0, badSection = 0, dup = 0;
        foreach (var r in rows)
        {
            var c = Json.AsList(r);
            if (c == null || c.Count != 5) continue;   // counted above
            var file = Json.AsStr(c[0]) ?? "";
            var guid = (Json.AsStr(c[1]) ?? "").ToLowerInvariant();
            var sec = (Json.AsStr(c[2]) ?? "").ToLowerInvariant();
            var type = Json.AsStr(c[3]) ?? "";
            var name = Json.AsStr(c[4]) ?? "";
            if (!seen.Add(file + "|" + guid)) { dup++; continue; }
            if (!cache.TryGetValue(file, out var md))
            {
                var hits = Directory.Exists(missionsDir)
                    ? Directory.GetFiles(missionsDir, file, SearchOption.AllDirectories)
                    : new string[0];
                md = hits.Length == 1
                    ? Json.AsDict(Json.Parse(File.ReadAllText(hits[0])))
                    : null;
                cache[file] = md;
            }
            if (md == null) { phantom++; continue; }
            var ents = Json.AsList(Json.Get(md, "mapEntities", null)) ?? new List<object>();
            Dictionary<string, object> ent = null;
            foreach (var e in ents)
            {
                var ed = Json.AsDict(e);
                if (ed != null && (Json.AsStr(Json.Get(ed, "GUID", "")) ?? "")
                        .ToLowerInvariant() == guid) { ent = ed; break; }
            }
            if (ent == null) { phantom++; continue; }
            if ((Json.AsStr(Json.Get(ent, "mapSectionOwner", "")) ?? "")
                    .ToLowerInvariant() != BUCKET) { notBucket++; continue; }
            if (!TYPE_NUM.TryGetValue(type, out var want) ||
                Json.AsLong(Json.Get(ent, "entityType", -1L)) != want) { wrongType++; continue; }
            if ((Json.AsStr(Json.Get(ent, "name", "")) ?? "") != name) { wrongType++; continue; }
            if (sec == BUCKET) { badSection++; continue; }
            var secs = Json.AsList(Json.Get(md, "mapSections", null)) ?? new List<object>();
            bool real = secs.Any(s0 =>
                (Json.AsStr(Json.Get(Json.AsDict(s0), "GUID", "")) ?? "")
                .ToLowerInvariant() == sec);
            if (!real) badSection++;
        }
        Ok(dup == 0, "unique (mission,entity) keys");
        Ok(phantom == 0, "every row's mission+entity exists (" + phantom + " phantom)");
        Ok(notBucket == 0, "every row's entity is still bucket-authored (" + notBucket + " lie)");
        Ok(wrongType == 0, "entityType+name match the mission file (" + wrongType + " wrong)");
        Ok(badSection == 0, "every home is a REAL named section of its mission (" + badSection + " bad)");

        Console.WriteLine("SectionRehomeGate: " + (fails == 0 ? "ALL PASS" : fails + " FAIL"));
        if (fails > 0) Environment.ExitCode = 1;
    }
}
