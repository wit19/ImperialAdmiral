#!/usr/bin/env python3
# F3 wiring (CONCEPT_wachzone_sections_dengar, T. ruling 02.01., RC4):
# the SectionTrust twin reader + the bridge position attachment on dynamic
# section anchors. Anchors must match EXACTLY once.
def edit(path, jobs):
    raw = open(path, 'rb').read()
    bom = raw.startswith(b'\xef\xbb\xbf')
    s = raw.decode('utf-8-sig')
    crlf = '\r\n' in s
    if crlf: s = s.replace('\r\n', '\n')
    for old, new, count in jobs:
        n = s.count(old)
        if n == 0 and s.count(new) >= 1:
            continue
        assert n == count, f'{path}: anchor {old[:70]!r} matched {n}, want {count}'
        s = s.replace(old, new)
    if crlf: s = s.replace('\n', '\r\n')
    out = s.encode('utf-8')
    open(path, 'wb').write((b'\xef\xbb\xbf' + out) if bom else out)
    print('wired', path)

B = 'ImperialCommander2/Assets/Scripts/TacticalAI/'
ST = B + 'Core/SectionTrust.cs'
BR = B + 'TacticalAIBridge.cs'

edit(ST, [
    ('        /// Entity GUIDs (lower-cased, OrdinalIgnoreCase) of the mission\'s\n'
     '        /// objective-critical entities - the IDENTITY twin of',
     """        /// Entity GUID -> its (re-homed) home section (GUID keys
        /// lower-cased, OrdinalIgnoreCase) - the POSITION twin of
        /// MissionCriticalSections, the same row law: unswapped,
        /// Terminal/Token/Crate, data-exists, rehome-resolved row. F3
        /// (CONCEPT_wachzone_sections_dengar, T. 02.01.) feeds the dynamic
        /// section anchor its printed position when EXACTLY ONE live row of
        /// this map claims the section. Missing table/mission => empty map
        /// (Null-Law: the anchor stays section-only, never a guess).
        public static Dictionary<string, string> MissionCriticalEntitySections(
            object doc, string missionId,
            System.Collections.Generic.Dictionary<string, string> rehome = null)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var md = MissionRow(doc, missionId);
            if (md == null) return map;
            object entsRaw;
            if (!md.TryGetValue("criticalEntities", out entsRaw)) return map;
            var ents = entsRaw as List<object>;
            if (ents == null) return map;
            foreach (var e in ents)
            {
                var ed = e as Dictionary<string, object>;
                if (ed == null) continue;
                if (IsTrue(Json.Get(ed, "runtimeSwapped", null))) continue;
                var type = Json.AsStr(Json.Get(ed, "entityType", "")) ?? "";
                if (type != "Terminal" && type != "Token" && type != "Crate") continue;
                var g = (Json.AsStr(Json.Get(ed, "entity", "")) ?? "").Trim();
                var sec = Json.AsStr(Json.Get(ed, "section", "")) ?? "";
                if (g.Length == 0 || sec.Length == 0) continue;   // data-exists
                map[g] = SectionRehome.ResolveRow(rehome, g, sec);
            }
            return map;
        }

        /// Entity GUIDs (lower-cased, OrdinalIgnoreCase) of the mission's
        /// objective-critical entities - the IDENTITY twin of""", 1),
])

edit(BR, [
    # the live map read beside the tile manager read (null-tolerant)
    ("""                var tm = UnityEngine.Object.FindObjectOfType<Saga.TileManager>();
                if (tm == null || !tm.tilesLoaded) return;   // not readable yet""",
     """                var tm = UnityEngine.Object.FindObjectOfType<Saga.TileManager>();
                if (tm == null || !tm.tilesLoaded) return;   // not readable yet
                // F3 (T. 02.01.): the live entity read for the position
                // attachment below - null (odd scene) simply means no live
                // read => every anchor stays section-only (fail-closed).
                var emap = UnityEngine.Object.FindObjectOfType<Saga.MapEntityManager>();""", 1),
    # the position attachment
    ("""                    if (known.Contains(sec)) continue;
                    known.Add(sec);
                    anchors.Add(new Tac.DeployAnchor
                    {
                        EntityGuid = sec,
                        SectionGuid = sec,
                        HasPosition = false,
                    });""",
     """                    if (known.Contains(sec)) continue;
                    known.Add(sec);
                    // F3 (T. ruling 02.01., RC4): the section claim gains a
                    // position when the section carries EXACTLY ONE live
                    // objective-critical entity (mined table, unswapped,
                    // Terminal/Token/Crate, rehome-resolved row - the same
                    // law MissionCriticalSections applies to the set). Its
                    // printed board position rides the anchor (data-exists:
                    // the app's live mapEntity read, the same units the DP
                    // candidates carry - P77 unit lesson). The existing
                    // CompareScored distance stage then decides inside the
                    // section by REAL distance instead of dying at the seed
                    // chain. Ambiguous section, dead/absent entity, no live
                    // read => section-only as before (fail-closed, never an
                    // estimate; the whole-section claim has no positional
                    // fact to prefer).
                    var dyn = new Tac.DeployAnchor
                    {
                        EntityGuid = sec,
                        SectionGuid = sec,
                        HasPosition = false,
                    };
                    try
                    {
                        var mission = DataStore.mission;
                        if (mission != null && emap != null
                            && !string.IsNullOrEmpty(mission.fileName)
                            && mission.mapEntities != null)
                        {
                            var crit = Tac.SectionTrust.MissionCriticalEntitySections(
                                TacticalAIAssets.MissionCriticalRoot,
                                mission.fileName, SectionRehomeLive.Map());
                            Saga.IMapEntity found = null;
                            bool unique = true;
                            foreach (var me in mission.mapEntities)
                            {
                                if (me == null) continue;
                                string csec;
                                if (!crit.TryGetValue(me.GUID.ToString(), out csec)) continue;
                                if (!string.Equals(csec, sec, StringComparison.OrdinalIgnoreCase)) continue;
                                var live = emap.GetEntity(me.GUID);
                                if (live == null) continue;    // only what stands on the board
                                if (found != null) { unique = false; break; }
                                found = live;
                            }
                            if (unique && found != null && found.entityPosition != null)
                            {
                                dyn.EntityGuid = found.GUID.ToString();
                                dyn.X = found.entityPosition.X;
                                dyn.Y = found.entityPosition.Y;
                                dyn.HasPosition = true;
                            }
                        }
                    }
                    catch { /* Null-Law: the honest section-only claim stands */ }
                    anchors.Add(dyn);""", 1),
])
print('F3 wiring done')
