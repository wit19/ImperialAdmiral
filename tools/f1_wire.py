#!/usr/bin/env python3
# F1 wiring: every entity-section read routes through SectionRehomeLive.
# Every anchor must match EXACTLY once (or a pinned replace_all count).
import io, sys

def edit(path, jobs):
    s = io.open(path, encoding='utf-8-sig').read()
    for old, new, count in jobs:
        n = s.count(old)
        if n == 0 and s.count(new) >= 1:
            continue                      # this site already wired (re-run safe)
        assert n == count, f'{path}: anchor {old[:60]!r} matched {n}, want {count}'
        s = s.replace(old, new)
    io.open(path, 'w', encoding='utf-8').write(s)
    print('wired', path)

WE = 'ImperialCommander2/Assets/Scripts/TacticalAI/WorldEventsUnity.cs'
BR = 'ImperialCommander2/Assets/Scripts/TacticalAI/TacticalAIBridge.cs'
IN = 'ImperialCommander2/Assets/Scripts/TacticalAI/InteriorUnity.cs'
ST = 'ImperialCommander2/Assets/Scripts/TacticalAI/Core/SectionTrust.cs'

edit(WE, [
    # W1 deploy seed DP sections (dpSections list)
    ("""                    if (own == Guid.Empty) continue;
                    var s = own.ToString();
                    if (!dpSections.Contains(s)) dpSections.Add(s);""",
     """                    if (own == Guid.Empty) continue;
                    // F1: bucket-authored DPs read their mined section.
                    var s = SectionRehomeLive.Resolve(me.GUID.ToString(), own.ToString());
                    if (!dpSections.Contains(s)) dpSections.Add(s);""", 1),
    # W2 secOf map
    ("""                        if (me.mapSectionOwner != Guid.Empty)
                            secOf[me.GUID.ToString()] = me.mapSectionOwner.ToString();""",
     """                        if (me.mapSectionOwner != Guid.Empty)
                            secOf[me.GUID.ToString()] = SectionRehomeLive.Resolve(
                                me.GUID.ToString(), me.mapSectionOwner.ToString());""", 1),
    # W3 spawn/resync section payloads (two sites, same shape)
    ("var own = dpe.mapSectionOwner.ToString();",
     "var own = SectionRehomeLive.Resolve(dpe.GUID.ToString(), dpe.mapSectionOwner.ToString());", 2),
    # W4 EntityPayload anchor
    ("""            try { if (e.mapSectionOwner != Guid.Empty) p["section"] = e.mapSectionOwner.ToString(); }
            catch { }""",
     """            try { if (e.mapSectionOwner != Guid.Empty)
                    p["section"] = SectionRehomeLive.Resolve(
                        e.GUID.ToString(), e.mapSectionOwner.ToString()); }
            catch { }""", 1),
    # W5 resync entity payload (src)
    ("""                    if (src.mapSectionOwner != Guid.Empty)
                        p["section"] = src.mapSectionOwner.ToString();""",
     """                    if (src.mapSectionOwner != Guid.Empty)
                        p["section"] = SectionRehomeLive.Resolve(
                            src.GUID.ToString(), src.mapSectionOwner.ToString());""", 1),
    # W6 escape-hint zones
    ("var g = en.mapSectionOwner.ToString();",
     "var g = SectionRehomeLive.Resolve(en.GUID.ToString(), en.mapSectionOwner.ToString());", 1),
    # W7 HeroDeployed section
    ("var own = fe.mapSectionOwner.ToString();",
     "var own = SectionRehomeLive.Resolve(fe.GUID.ToString(), fe.mapSectionOwner.ToString());", 1),
    # W8 critical/door table rows read their OWN section copies -> same map
    ("""                var l = Tac.SectionTrust.MissionCriticalSections(
                    TacticalAIAssets.MissionCriticalRoot, MissionIdFromKey(key));""",
     """                var l = Tac.SectionTrust.MissionCriticalSections(
                    TacticalAIAssets.MissionCriticalRoot, MissionIdFromKey(key),
                    SectionRehomeLive.Map());""", 1),
    ("                    var owners = Tac.SectionTrust.DoorOwnersOf(table, missionId);",
     "                    var owners = Tac.SectionTrust.DoorOwnersOf(table, missionId,\n                        SectionRehomeLive.Map());", 1),
    ("                    edges = Tac.SectionTrust.MissionDoorEdges(table, missionId);",
     "                    edges = Tac.SectionTrust.MissionDoorEdges(table, missionId,\n                        SectionRehomeLive.Map());", 1),
])

edit(BR, [
    # B1 mission anchor list: SectionGuid of mined anchors (live object wins)
    ("""                            EntityGuid = e.GUID.ToString(),
                            SectionGuid = ent.mapSectionOwner.ToString(),""",
     """                            EntityGuid = e.GUID.ToString(),
                            // F1: bucket-authored anchor objects read their
                            // mined section (CONCEPT_wachzone_sections F1).
                            SectionGuid = SectionRehomeLive.Resolve(
                                ent.GUID.ToString(), ent.mapSectionOwner.ToString()),""", 1),
    # B2 dpSecs collection
    ("if (x != null) dpSecs.Add(x.mapSectionOwner.ToString());",
     "if (x != null) dpSecs.Add(SectionRehomeLive.Resolve(x.GUID.ToString(), x.mapSectionOwner.ToString()));", 1),
    # B3 belief-seed Section payload (one site)
    ("""Section = x.mapSectionOwner == Guid.Empty
                        ? "" : x.mapSectionOwner.ToString(),""",
     """Section = x.mapSectionOwner == Guid.Empty
                        ? "" : SectionRehomeLive.Resolve(
                            x.GUID.ToString(), x.mapSectionOwner.ToString()),""", 1),
    # B5 dynamic-anchor de-dup comparison (dp side; a side resolved at build)
    ("""if (string.Equals(dp.mapSectionOwner.ToString(), a.SectionGuid,""",
     """if (string.Equals(SectionRehomeLive.Resolve(dp.GUID.ToString(), dp.mapSectionOwner.ToString()),
                                       a.SectionGuid,""", 1),
    # B6-P31 sections list (SectionGuid = x...)
    ("                    SectionGuid = x.mapSectionOwner.ToString(),",
     "                    SectionGuid = SectionRehomeLive.Resolve(x.GUID.ToString(), x.mapSectionOwner.ToString()),", 1),
    # B7 belief rail section pulls (four sites, same shape)
    ("                    var s = e.mapSectionOwner.ToString();",
     "                    var s = SectionRehomeLive.Resolve(e.GUID.ToString(), e.mapSectionOwner.ToString());", 4),
])

edit(IN, [
    ("""                    var dpsec = e.mapSectionOwner.ToString().ToLowerInvariant();""",
     """                    var dpsec = global::TacticalAI.SectionRehomeLive.Resolve(
                        e.GUID.ToString(), e.mapSectionOwner.ToString()).ToLowerInvariant();""", 1),
])

edit(ST, [
    # S1 critical rows: optional rehome map (null => shipped law bit-identical)
    ("        public static List<string> MissionCriticalSections(object doc, string missionId)\n        {",
     """        // F1: optional re-home map (Core.SectionRehome) - null keeps every
        // harness reading bit-identical; the LIVE adapter passes the mission
        // map so bucket-authored rows read their mined section.
        public static List<string> MissionCriticalSections(
            object doc, string missionId,
            System.Collections.Generic.Dictionary<string, string> rehome = null)
        {""", 1),
    ("""                var sec = Json.AsStr(Json.Get(ed, "section", "")) ?? "";
                if (sec.Length == 0) continue;
                set.Add(sec);""",
     """                var sec = Json.AsStr(Json.Get(ed, "section", "")) ?? "";
                if (sec.Length == 0) continue;
                sec = SectionRehome.ResolveRow(rehome,
                    Json.AsStr(Json.Get(ed, "entity", "")), sec);
                set.Add(sec);""", 1),
    # S2 door owners/edges share the row source - one map for both
    ("        public static Dictionary<string, string> DoorOwnersOf(object doc, string missionId)",
     "        public static Dictionary<string, string> DoorOwnersOf(\n            object doc, string missionId,\n            System.Collections.Generic.Dictionary<string, string> rehome = null)", 1),
    ("        public static List<string[]> MissionDoorEdges(object doc, string missionId)",
     "        public static List<string[]> MissionDoorEdges(\n            object doc, string missionId,\n            System.Collections.Generic.Dictionary<string, string> rehome = null)", 1),
    ("            return CriticalDoorSections(md);",
     "            return CriticalDoorSections(md, rehome);", 1),
    ("            var owners = CriticalDoorSections(md);",
     "            var owners = CriticalDoorSections(md, rehome);", 1),
    ("        static Dictionary<string, string> CriticalDoorSections(Dictionary<string, object> md)",
     "        static Dictionary<string, string> CriticalDoorSections(\n            Dictionary<string, object> md,\n            System.Collections.Generic.Dictionary<string, string> rehome = null)", 1),
    # S3 the door row's OWN section copy re-homes with its entity
    ("                map[guid] = sec;",
     "                map[guid] = SectionRehome.ResolveRow(rehome, guid, sec);", 1),
])
print('all wiring anchors matched')
