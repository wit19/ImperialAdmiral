// SectionsFormLaw.cs - FORM LAW (HoteE shapeshifter, Thomas ruling 01.01.:
// the HUMAN manages Shape/Shift - the AI only fights with the printed
// values of the held form card, which lies face-up on the table).
// Vectors on Core/FormLaw.cs: the record overlay (surge box order form-
// first, "+N Accuracy" keyword token, Rifleman red->blue pool swap, Fleet
// speed lane, PriorityTarget token), the Null-Law identity (formless ==
// SAME record instance, base card bit-identical), the UNIQUEITY filter and
// the FromRecord end-to-end values the planner actually reads (speed as
// activation MP budget, parsed surge lines, attack pool).
// Hand-pinned expectations; lanes from the shipped truth files.
using System;
using System.Collections.Generic;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecFormLaw()
        {
            var v = LoadJson("form_law.json");

            Dictionary<string, object> BaseRecord()
            {
                var b = Json.AsDict(v["base"]);
                var attacks = new List<object>();
                foreach (var a in Json.AsList(b["attacks"])) attacks.Add(Json.AsStr(a));
                var surges = new List<object>();
                foreach (var s in Json.AsList(b["surges"])) surges.Add(Json.AsStr(s));
                var kws = new List<object>();
                foreach (var k in Json.AsList(b["keywords"])) kws.Add(Json.AsStr(k));
                // string[] arrays exactly like the bridge's ToRecord lane
                return new Dictionary<string, object>
                {
                    { "id", Json.AsStr(b["id"]) },
                    { "name", Json.AsStr(b["name"]) },
                    { "characterType", "Imperial" },
                    { "miniSize", Json.AsStr(b["miniSize"]) },
                    { "speed", Json.AsInt(b["speed"]) },
                    { "health", Json.AsInt(b["health"]) },
                    { "attackType", Json.AsStr(b["attackType"]) },
                    { "attacks", Strs(attacks) },
                    { "surges", Strs(surges) },
                    { "keywords", Strs(kws) },
                };
            }
            static string[] Strs(List<object> l)
            {
                var a = new string[l.Count];
                for (int i = 0; i < l.Count; i++) a[i] = (string)l[i];
                return a;
            }
            FormFacts Facts(string key)
            {
                var f = Json.AsDict(Json.AsDict(v["forms"])[key]);
                var sg = new List<object>();
                foreach (var s in Json.AsList(f["surges"])) sg.Add(Json.AsStr(s));
                var arr = new string[sg.Count];
                for (int i = 0; i < sg.Count; i++) arr[i] = (string)sg[i];
                return new FormFacts
                {
                    Name = key,
                    Surges = arr,
                    AccuracyMod = Json.AsInt(f["accuracyMod"]),
                    SwapRedToBlue = Json.AsBool(f["swapRedToBlue"]),
                    FleetMp = Json.AsInt(f["fleetMp"]),
                    LosThroughFigures = Json.AsBool(f["losThroughFigures"]),
                    ConspireYellowDice = Json.AsInt(f["conspireYellowDice"]),
                };
            }
            var E = Json.AsDict(v["expect"]);

            // ---------------- Null-Law: formless stays the SAME instance --
            var b0 = BaseRecord();
            Check("law.form.null_facts_same_instance", true,
                  ReferenceEquals(b0, FormLaw.OverlayRecord(b0, null)));
            Check("law.form.empty_facts_same_instance", true,
                  ReferenceEquals(b0, FormLaw.OverlayRecord(b0, new FormFacts())));
            // the untouched base card parses bit-identical (form off == canon)
            var baseCard = DeploymentCard.FromRecord(b0);
            Check("law.form.base_speed", "4", baseCard.Speed);
            Check("law.form.base_attacks", "Red|Green", string.Join("|", baseCard.Attacks));
            Check("law.form.base_keywords_empty", "0", baseCard.Keywords.Count);

            // ---------------- Streetrat: Fleet lands on the MP budget ------
            var srec = FormLaw.OverlayRecord(BaseRecord(), Facts("streetrat"));
            var scard = DeploymentCard.FromRecord(srec);
            Check("law.form.streetrat_fleet_speed",
                  Json.AsStr(E["streetrat_speed"]), scard.Speed);
            Check("law.form.streetrat_surge_count",
                  Json.AsStr(E["streetrat_surge_count"]), scard.SurgeLines.Length);
            Check("law.form.streetrat_surge_first",
                  Json.AsStr(E["streetrat_first"]), scard.SurgeLines[0]);
            Check("law.form.streetrat_no_keywords",
                  Json.AsStr(E["streetrat_keyword_count"]), scard.Keywords.Count);
            Check("law.form.streetrat_pool_untouched", "Red|Green",
                  string.Join("|", scard.Attacks));

            // ---------------- Senator: accuracy token only -----------------
            var trec = FormLaw.OverlayRecord(BaseRecord(), Facts("senator"));
            var tcard = DeploymentCard.FromRecord(trec);
            Check("law.form.senator_speed_untouched",
                  Json.AsStr(E["senator_speed"]), tcard.Speed);
            Check("law.form.senator_acc_token", true,
                  tcard.Keywords.Contains(Json.AsStr(E["senator_keyword"])));
            Check("law.form.senator_surge_last",
                  Json.AsStr(E["senator_surge_last"]),
                  tcard.SurgeLines[tcard.SurgeLines.Length - 1]);

            // ---------------- Scout: pool swap + both tokens ---------------
            var crec = FormLaw.OverlayRecord(BaseRecord(), Facts("scout"));
            var ccard = DeploymentCard.FromRecord(crec);
            Check("law.form.scout_attack_swap",
                  Json.AsStr(E["scout_attack0"]), ccard.Attacks[0]);
            Check("law.form.scout_second_die_kept",
                  Json.AsStr(E["scout_attack1"]), ccard.Attacks[1]);
            Check("law.form.scout_acc_token", true,
                  ccard.Keywords.Contains(Json.AsStr(E["scout_keyword_acc"])));
            Check("law.form.scout_priority_token", true,
                  ccard.Keywords.Contains(Json.AsStr(E["scout_priority_token"])));
            Check("law.form.scout_priority_los_law", true,
                  FormLaw.LosThroughFigures(ccard));
            Check("law.form.scout_surge_count",
                  Json.AsStr(E["scout_surge_count"]), ccard.SurgeLines.Length);
            Check("law.form.base_card_after_overlays_untouched", "Red|Green",
                  string.Join("|", baseCard.Attacks));

            // ---------------- UNIQUEITY filter -----------------------------
            var avail = FormLaw.AvailableForms(
                new List<string> { "FORMCLW001", "FORMCLW002", "FORMCLW003" },
                new HashSet<string> { "FORMCLW002" });
            Check("law.form.uniqueity_filter", "FORMCLW001|FORMCLW003",
                  string.Join("|", avail));
            Check("law.form.uniqueity_null_held", "FORMCLW001|FORMCLW002|FORMCLW003",
                  string.Join("|", FormLaw.AvailableForms(
                      new List<string> { "FORMCLW001", "FORMCLW002", "FORMCLW003" }, null)));
        }
    }
}
