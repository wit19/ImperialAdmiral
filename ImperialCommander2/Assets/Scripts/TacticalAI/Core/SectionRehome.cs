// F1 (CONCEPT_wachzone_sections_dengar, T. ruling 02.01.): the section
// re-home map. Mission files author most objects into the catch-all section
// 11111111-1111-1111-1111-111111111111; the offline miner
// (tools/section_rehome_mine.py) re-homed them by the tile geometry the
// sections themselves carry, into the named section that OWNS the spot.
// This class is the ONLY reader of that table: every consumer resolves
// entity sections through Resolve() so no rail can run a different truth
// (review law: one sidecar, one choke point).
//
// Resolve law (fail-closed, authored-first):
//   * null/empty map, unknown mission, unknown entity     -> authored
//   * authored section is a REAL named section           -> authored wins
//   * authored is the catch-all AND a row exists         -> row section
//   * row section empty or itself the catch-all          -> authored
// Never the other direction: the map replaces ONLY the catch-all sentinel,
// and a missing row keeps every legacy reading bit-identical (data-exists
// law; Null-Law: absent table => today's behaviour).
using System;
using System.Collections.Generic;

namespace TacticalAI.Core
{
    public static class SectionRehome
    {
        public const string CatchAll = "11111111-1111-1111-1111-111111111111";

        /// entity GUID -> section GUID for one mission file (table shape
        /// like DeploymentAnchors: columns missionFile/entityGuid/sectionGuid
        /// /entityType/entityName; OrdinalIgnoreCase mission key, trimmed
        /// cells, ragged/junk rows absent - the same reading law).
        public static Dictionary<string, string> MapForMission(object tableRoot, string missionFile)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var doc = tableRoot as Dictionary<string, object>;
            if (doc == null || string.IsNullOrEmpty(missionFile)) return map;
            object colsRaw, rowsRaw;
            if (!doc.TryGetValue("columns", out colsRaw) ||
                !doc.TryGetValue("rows", out rowsRaw)) return map;
            var cols = colsRaw as List<object>;
            var rows = rowsRaw as List<object>;
            if (cols == null || rows == null) return map;
            int iFile = -1, iGuid = -1, iSec = -1;
            for (int i = 0; i < cols.Count; i++)
            {
                var c = Json.AsStr(cols[i]) ?? "";
                if (c == "missionFile") iFile = i;
                else if (c == "entityGuid") iGuid = i;
                else if (c == "sectionGuid") iSec = i;
            }
            if (iFile < 0 || iGuid < 0 || iSec < 0) return map;
            int max = Math.Max(iFile, Math.Max(iGuid, iSec));
            foreach (var raw in rows)
            {
                var cells = raw as List<object>;
                if (cells == null || cells.Count <= max) continue;   // junk/ragged: absent
                var file = (Json.AsStr(cells[iFile]) ?? "").Trim();
                if (!string.Equals(file, missionFile, StringComparison.OrdinalIgnoreCase))
                    continue;
                var guid = (Json.AsStr(cells[iGuid]) ?? "").Trim();
                var sec = (Json.AsStr(cells[iSec]) ?? "").Trim();
                if (guid.Length == 0 || sec.Length == 0) continue;   // no row: absent
                map[guid] = sec;
            }
            return map;
        }

        /// The one replacement law. Returns the section to READ for this
        /// entity; see the header. Never mutates, never invents.
        public static string Resolve(Dictionary<string, string> map,
                                     string entityGuid, string authoredSection)
        {
            var authored = authoredSection ?? "";
            if (map == null || map.Count == 0) return authored;
            if (string.IsNullOrEmpty(entityGuid)) return authored;
            if (!string.Equals(authored, CatchAll, StringComparison.OrdinalIgnoreCase))
                return authored;                            // authored named wins
            string sec;
            if (!map.TryGetValue(entityGuid, out sec)) return authored;   // no row
            sec = (sec ?? "").Trim();
            if (sec.Length == 0 ||
                string.Equals(sec, CatchAll, StringComparison.OrdinalIgnoreCase))
                return authored;                            // junk row
            return sec;
        }

        /// Critical-table rows carry their OWN authored section copy (the
        /// tables were mined before this hop) - the same law over a row:
        /// replace only the catch-all copy when the row's entity has a
        /// re-home row. Callers that carry (entityGuid, section) pairs use
        /// this; null map => every row reads authored (bit-identical legacy).
        public static string ResolveRow(Dictionary<string, string> map,
                                        string entityGuid, string rowSection)
        {
            return Resolve(map, entityGuid, rowSection);
        }
    }
}
