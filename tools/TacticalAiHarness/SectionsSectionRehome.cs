// F1 golden vectors (CONCEPT_wachzone_sections_dengar, T. rulings 02.01.):
// the section re-home law over the shipped table shape. Hand-pinned, never
// recorded. The law in one line: the map replaces ONLY the catch-all
// 11111111-1111-1111-1111-111111111111 sentinel for entities that carry a
// row - named authored sections always win, missing rows keep every legacy
// reading bit-identical (Null-Law), junk (empty/bucket row values, ragged
// cells, empty guids) is ABSENT, never a rewrite.
using System;
using System.Collections.Generic;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecSectionRehome()
        {
            var doc = LoadJson("section_rehome.json");
            const string BUCKET = SectionRehome.CatchAll;

            // ---- table reading: rows that survive the law
            var m3 = SectionRehome.MapForMission(doc, "HOTH3.json");
            Check("tabelle_hoth3_zeilen", 3L, m3.Count);          // junk + ragged absent
            var m6 = SectionRehome.MapForMission(doc, "hOTH6.json");
            Check("tabelle_hoth6_zeilen", 3L, m6.Count);           // trimmed file row counts
            Check("tabelle_bucket_row_zaehlt_mit_ost_null", BUCKET,
                  SectionRehome.Resolve(m6, "bbbbbbbb-0000-0000-0000-000000000002", BUCKET));
            Check("tabelle_unbekannte_mission_leer", 0L,
                SectionRehome.MapForMission(doc, "OTHER.json").Count);
            Check("tabelle_null_doc_leer", 0L,
                SectionRehome.MapForMission(null, "HOTH3.json").Count);
            Check("tabelle_ohne_datei_leer", 0L,
                SectionRehome.MapForMission(doc, null).Count);

            // ---- the resolve law, pinned case by case
            foreach (var craw in Json.AsList(Json.Get(doc, "cases")))
            {
                var c = Json.AsDict(craw);
                var mission = Json.AsStr(Json.Get(c, "mission", ""));
                var map = SectionRehome.MapForMission(doc, mission);
                var got = SectionRehome.Resolve(map,
                    Json.AsStr(Json.Get(c, "guid", "")),
                    Json.AsStr(Json.Get(c, "authored", "")));
                Check("fall_" + Json.AsStr(Json.Get(c, "name", "")),
                      Json.AsStr(Json.Get(c, "expect", "")), got);
            }
            // the null map is the Null-Law door: authored everywhere
            Check("fall_null_karte_authored", "77777777-0000-0000-0000-000000000007",
                  SectionRehome.Resolve(null, "aaaaaaaa-0000-0000-0000-000000000001",
                      "77777777-0000-0000-0000-000000000007"));
            Check("fall_null_karte_bucket_bleibt", BUCKET,
                  SectionRehome.Resolve(null, "aaaaaaaa-0000-0000-0000-000000000001", BUCKET));

            // ---- mined table rows carry their OWN section copies: the same
            // map must flip them too, or two rails read two truths. Null map
            // keeps the shipped reading bit-identical (harness pins below).
            var trustDoc = Json.Get(Json.AsDict(Json.Get(doc, "trustDoc")), "missions");
            var rehome = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "aaaaaaaa-0000-0000-0000-000000000001", "15830aba-8636-46f0-a923-a83a71c31db2" },
                { "bbbbbbbb-0000-0000-0000-000000000001", "22222222-0000-0000-0000-000000000002" },
            };

            // critical sections WITHOUT the map: the shipped law, verbatim
            var legacy = SectionTrust.MissionCriticalSections(
                Json.Get(doc, "trustDoc"), "M1");
            Check("trust_legacy_ordnung", "11111111-1111-1111-1111-111111111111,55555555-0000-0000-0000-000000000006",
                  string.Join(",", legacy));
            // WITH the map: bucket row re-homes, named row stays, swapped row absent
            var mined = SectionTrust.MissionCriticalSections(
                Json.Get(doc, "trustDoc"), "M1", rehome);
            Check("trust_rehome_ordnung", "15830aba-8636-46f0-a923-a83a71c31db2,55555555-0000-0000-0000-000000000006",
                  string.Join(",", mined));

            // door owners: the door's OWN section copy moves with it
            var ownersLegacy = SectionTrust.DoorOwnersOf(Json.Get(doc, "trustDoc"), "M1");
            Check("trust_door_legacy", BUCKET,
                  ownersLegacy["bbbbbbbb-0000-0000-0000-000000000001"]);
            var ownersMined = SectionTrust.DoorOwnersOf(Json.Get(doc, "trustDoc"), "M1", rehome);
            Check("trust_door_rehome", "22222222-0000-0000-0000-000000000002",
                  ownersMined["bbbbbbbb-0000-0000-0000-000000000001"]);
        }
    }
}
