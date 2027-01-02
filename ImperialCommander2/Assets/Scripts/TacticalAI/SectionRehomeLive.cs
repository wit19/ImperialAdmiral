// F1 (CONCEPT_wachzone_sections_dengar, T. ruling 02.01.) - the ONE live
// choke point for entity section reads. Mission identity is the mission
// file name (DataStore.mission.fileName - the same key the DP-anchor rail
// already uses). The map is cached per mission file: the table is static
// shipped data, the file name is the row identity (same law as
// WorldEventsUnity._critSectionsCache). ANY failure (no mission, missing
// table, parse error) => empty map => every Resolve() returns the authored
// section = pre-F1 behaviour bit-identical (Null-Law).
//
// Consumers (all TacticalAI-side, the app itself is untouched): the feed
// payloads (WorldEventsUnity), the DP/anchor/belief reads (TacticalAIBridge
// incl. the mined anchor rows and duty anchors), the mined critical/door
// table rows (SectionTrust/DutyAnchors maps) and InteriorUnity's DP section
// read. Every one of them routes through Resolve() - two truths about an
// object's section must be structurally impossible.
using System;
using System.Collections.Generic;

namespace TacticalAI
{
    public static class SectionRehomeLive
    {
        static Dictionary<string, string> _map;
        static string _key;

        /// The re-home map for the CURRENT mission ('' when nothing applies).
        public static Dictionary<string, string> Map()
        {
            try
            {
                var mission = DataStore.mission;
                var file = mission != null ? mission.fileName : null;
                if (string.IsNullOrEmpty(file)) return Empty();
                if (_map != null && _key == file) return _map;
                var map = Core.SectionRehome.MapForMission(
                    TacticalAIAssets.SectionRehomeRoot, file);
                _map = map; _key = file;
                return map;
            }
            catch
            {
                // a belief rail never breaks a decision: no map = authored truth
                return Empty();
            }
        }

        static Dictionary<string, string> Empty()
        {
            if (_map == null) _map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return _map;   // stale key irrelevant: consumers only read the map
        }

        /// Replace ONLY the 11111111- catch-all with the mined section;
        /// every other value passes through untouched (see Core.SectionRehome).
        public static string Resolve(string entityGuid, string authoredSection)
        {
            return Core.SectionRehome.Resolve(Map(), entityGuid, authoredSection);
        }

        /// Test/session hook: the next Map() call reloads (mission switch
        /// without a fileName change, editor replays).
        public static void Invalidate() { _map = null; _key = null; }
    }
}
