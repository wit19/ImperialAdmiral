// P66 golden vectors (T. rulings 03.12., Player-45 playtest "Befehlskette").
// Hand-pinned LAWS (the law IS the expectation - never --record), same
// discipline as attack_window: every law runs on the REAL producer/consumer
// path (WorldEventFeed.Append -> SectionSpace.Project / WorldEventVector.
// Project -> SectionConsumers.PlanZones / OrderPlanner via BasisPlan /
// ReactionOrder.SelectNext). The playtest case: General Weiss steigt in den
// AT-ST, die Rebellen beschiessen ihn, und die Aktivierungsreihenfolge zog
// zuerst die Rote Garde vor - zweimal vom Tisch uebersteuert.
// Laws pinned here:
//  R1 rail   - a group's last known section never decays (Spawn section
//              payload and the Move kind are facts, overtaken only).
//  R2 schuss - a GroupDamage inside exactly ONE open hero window anchors
//              the shooter in the VICTIM's section ("schuss-fakt").
//  R3 silent - a silent activation writes no position; the anchor rides.
//  R4 adj    - the attack window widens over the PROVEN one-hop only.
//  R5 vip    - critical group: damage >= 1/3 -> head; heroes provably in
//              reach -> rank stands; undamaged AND nobody in reach -> tail;
//              light damage, no ring -> middle band, rank stands.
//  R6 dying  - ONLY the printed Elite-Offizier (supporter + executive
//              command) jumps when dying under fire; every other
//              supporter stays exactly as today.
//  Null-Law  - every pre-P66 call site (flags/params absent) stays
//              bit-identical: pinned by the shadow pairs below.
using System;
using System.Collections.Generic;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecPlayer45()
        {
            var cat = Catalog();
            var prof = SkillProfile.For("S5");

            // ================= A: die Positions-Schiene (R1+R2+R3) =========
            // Mission r1: Weiss wird mit Sektions-Fakt gesetzt (SECZ).
            // r2: Held K2 aktiviert, der AT-ST wird beschossen (ein Fenster,
            // Schuss-Anker). r3: K2 aktiviert STILL (keine Interaktion).
            var fA = new WorldEventFeed("p45a");
            fA.Append("MissionStart", 1, new Dictionary<string, object>
            {
                { "objective", "o" }, { "priorityTarget", "Rebel" },
                { "roundLimit", -1L }, { "mission", "p45a" },
            });
            fA.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "WEISS" }, { "size", 2L }, { "section", "SECZ" },
                { "critical", true },
            });
            fA.Append("HeroActivationStart", 2, P("hero", "K2"));
            fA.Append("GroupDamage", 2, new Dictionary<string, object>
            {
                { "group", "WEISS" }, { "figure", 0L }, { "wheel", 1L }, { "health", 4L },
            });
            fA.Append("HeroActivated", 2, P("hero", "K2"));
            fA.Append("HeroActivationStart", 3, P("hero", "K2"));   // still:
            fA.Append("HeroActivated", 3, P("hero", "K2"));          // tut nichts
            var spaceA = SectionSpace.Project(fA.Events, null, null,
                new List<string[]> { new[] { "SECZ", "SECY", "door1" } });
            var viewA = WorldEventVector.Project(fA.Events, "p45a", fA.Hash());

            Check("p45.r1_spawn_section_fact", "SECZ", spaceA.GroupSection("WEISS"));
            Check("p45.r2_schuss_fakt_ankert_schuetzen", "SECZ", spaceA.HeroInSection("K2"));
            Check("p45.r3_stille_aktivierung_veraendert_nichts", "SECZ",
                  spaceA.GroupSection("WEISS"));

            var zbOff = SectionConsumers.PlanZones(spaceA, viewA, prof, null);          // canon
            var zbOn = SectionConsumers.PlanZones(spaceA, viewA, prof, null,
                                                  persistentPositions: true);
            Check("p45.r3_canon_ring_verfaellt", "", string.Join(",", zbOff.RingZones));
            Check("p45.r3_persistenter_ring_reitet", "SECZ", string.Join(",", zbOn.RingZones));
            Check("p45.r4_adjacency_nur_auf_schiene", 0L, (long)zbOff.ZoneAdjacency.Count);
            Check("p45.r4_adjacency_karte_da", true,
                  zbOn.ZoneAdjacency.ContainsKey("SECZ"));

            // Move ueberholt den Fakt (R1: rides until OVERTAKEN).
            fA.Append("Move", 4, new Dictionary<string, object>
            {
                { "group", "WEISS" }, { "zone", "SECY" },
            });
            var spaceA2 = SectionSpace.Project(fA.Events);
            Check("p45.r1_move_ueberholt", "SECY", spaceA2.GroupSection("WEISS"));

            // ================= B: das VIP-Gesetz (R5) ======================
            // Roster: WEISS (DG009 Wache, critical, Zone SECZ) + TUSK (DG021
            // aggressiv, Zone ZX). Der Effizienz-Rang ohne VIP-Gesetz wird
            // jeweils mit criticalGroup=false gemessen (Schatten-Paar).
            Func<bool, Rational, GroupFacts> weiss = (crit, vit) =>
                new GroupFacts("WEISS", 0, "DG009", "Weiss", "guard", 2, vit,
                               zone: "SECZ", criticalGroup: crit);
            Func<GroupFacts> tusk = () =>
                new GroupFacts("TUSK", 1, "DG021", "Raider", "aggressive", 2,
                               Rational.One, zone: "ZX");
            var rosterBase = new List<GroupFacts> { weiss(false, Rational.One), tusk() };
            var planBase = ReactionOrder.BasisPlan(3, rosterBase, cat, "eliminate",
                                                   prof, 45UL, null, null, null);
            string baseOrder = Order(planBase);
            Check("p45.b_schatten_kein_vip_tag", "", VipTags(planBase));

            // B1: Schaden >= 1/3 -> Kopf der Reihenfolge, sofort.
            var rosterBurn = new List<GroupFacts>
            {
                weiss(true, new Rational(1, 2)), tusk(),
            };
            var planBurn = ReactionOrder.BasisPlan(3, rosterBurn, cat, "eliminate",
                                                   prof, 45UL, null, null, null);
            Check("p45.r5_brennender_vip_kopf", "WEISS,TUSK", Order(planBurn));
            Check("p45.r5_tag_vip_early", "vip_early", VipTags(planBurn));

            // B2: kein Schaden, HALTER Held in der EIGENEN Zone (Ring) ->
            // Rang bleibt (Effizienz entscheidet, sie hat ja Kampfpreis).
            var rosterGuard = new List<GroupFacts>
            {
                weiss(true, Rational.One), tusk(),
            };
            var planGuard = ReactionOrder.BasisPlan(3, rosterGuard, cat, "eliminate",
                                                    prof, 45UL, null,
                                                    new List<string> { "SECZ" }, null);
            Check("p45.r5_gedeckter_vip_rang_bleibt", Order(planBase), Order(planGuard));
            Check("p45.r5_tag_vip_guarded", "vip_guarded", VipTags(planGuard));

            // B2b: Reach ueber BEWIESENEN Ein-Hopf (Zone SECW, Nachbar SECZ
            // traegt den Ring) -> auch gedeckt.
            var adj = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "SECW", new[] { "SECZ" } },
            };
            var rosterGuardAdj = new List<GroupFacts>
            {
                new GroupFacts("WEISS", 0, "DG009", "Weiss", "guard", 2, Rational.One,
                               zone: "SECW", criticalGroup: true),
                tusk(),
            };
            var planAdj = ReactionOrder.BasisPlan(3, rosterGuardAdj, cat, "eliminate",
                                                  prof, 45UL, null,
                                                  new List<string> { "SECZ" }, null, adj);
            Check("p45.r4_adjazenz_weitet_fenster", "vip_guarded", VipTags(planAdj));
            // Schatte ohne adjacency-Karte bleibt das canon-Fenster zu.
            var planNoAdj = ReactionOrder.BasisPlan(3, rosterGuardAdj, cat, "eliminate",
                                                    prof, 45UL, null,
                                                    new List<string> { "SECZ" }, null, null);
            Check("p45.r4_null_law_ohne_karte", "vip_late", VipTags(planNoAdj));

            // B3: kein Schaden UND kein Held in Reichweite -> spaeter.
            var planLate = ReactionOrder.BasisPlan(3, rosterGuard, cat, "eliminate",
                                                   prof, 45UL, null,
                                                   new List<string> { "ZX" }, null);
            Check("p45.r5_unversehrt_und_blind_spaeter", "TUSK,WEISS", Order(planLate));
            Check("p45.r5_tag_vip_late", "vip_late", VipTags(planLate));

            // B4: mittlere Band (Schaden < 1/3, kein Ring) -> Rang steht,
            // kein VIP-Tag (kein Gesetz beansprucht sie).
            var rosterLight = new List<GroupFacts>
            {
                weiss(true, new Rational(3, 4)), tusk(),
            };
            var planLight = ReactionOrder.BasisPlan(3, rosterLight, cat, "eliminate",
                                                    prof, 45UL, null, null, null);
            Check("p45.r5_mittlere_band_ruhe", "", VipTags(planLight));

            // B5: der VIP ist NIEMALS Finisher-Schwanz aus dem P50-Gesetz -
            // das VIP-Gesetz schreibt seinen Schwanz (vip_late traegt ihn,
            // finisher_last nie).
            Check("p45.r5_vip_ist_nie_finisher_last", false,
                  planLate.Slots[1].Tags.Contains("finisher_last"));

            // ================= C: der Sterbe-Sprung (R6) ===================
            // r2 faellt ein Schuss auf ELITE (Fenster-Zuordnung R-A). r3
            // wird die Rote Garde beschossen (R2 Schutzpflicht, Klasse 3) -
            // der Sterbe-Sprung (Klasse 4) muss darueber gewinnen. Der
            // Schuss auf ELITE liegt eine Runde zurueck (R1 ist dort nicht
            // mehr aktiv - der DE-Sprung greift genau in diesem Fenster:
            // LastShotRound == vround-1, Kandidat noch auf Basis-Klasse).
            var fC = new WorldEventFeed("p45c");
            fC.Append("MissionStart", 1, new Dictionary<string, object>
            {
                { "objective", "o" }, { "priorityTarget", "Rebel" },
                { "roundLimit", -1L }, { "mission", "p45c" },
            });
            fC.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "ELITE" }, { "size", 2L },
            });
            fC.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "RG" }, { "size", 2L },
            });
            fC.Append("HeroActivationStart", 2, P("hero", "K2"));
            fC.Append("GroupDamage", 2, new Dictionary<string, object>
            {
                { "group", "ELITE" }, { "figure", 0L }, { "wheel", 1L }, { "health", 4L },
            });
            fC.Append("HeroActivated", 2, P("hero", "K2"));
            fC.Append("HeroActivationStart", 3, P("hero", "K2"));
            fC.Append("GroupDamage", 3, new Dictionary<string, object>
            {
                { "group", "RG" }, { "figure", 0L }, { "wheel", 1L }, { "health", 5L },
            });
            fC.Append("HeroActivated", 3, P("hero", "K2"));
            var viewC = WorldEventVector.Project(fC.Events, "p45c", fC.Hash());

            Func<bool, GroupFacts> elite = (exec) =>
                new GroupFacts("ELITE", 0, "DG009", "Elite-Offizier", "support", 2,
                               new Rational(1, 4), supporter: true,
                               eliteCommander: exec);
            var rgF = new GroupFacts("RG", 1, "DG009", "Rote Garde", "guard", 2,
                                     Rational.One, supporter: true);
            var pendCE = new List<string> { "RG", "ELITE" };
            var factsCE = new List<GroupFacts> { rgF, elite(true) };
            string whyE;
            var pickE = ReactionOrder.SelectNext(3, pendCE, factsCE, cat, "eliminate",
                                                 5, 45UL, viewC, null, out whyE);
            var winE = whyE.Split(new[] { " ; vor " }, StringSplitOptions.None)[0];
            Check("p45.r6_elite_stirbt_zuerst", "ELITE", pickE);
            Check("p45.r6_de_klasse_gewinnt_ueber_r2", true, winE.Contains("|DE:"));
            Check("p45.r6_grund_satz_liest_elite", true,
                  whyE.Contains("Sterbender Elite-Offizier"));  // die Grund-
            // Satz-Zeile steht am Ende des ganzen why (nach dem Läufer),
            // nicht im Sieger-Segment.

            // Schatten: derselbe Fall fuer einen PLATTEN Supporter ohne
            // Executive Order -> kein DE-Sprung, die Rote Garde bleibt vorn
            // (T.: "sonst alle anderen Supporter weiter NICHT vorziehen").
            var factsCS = new List<GroupFacts> { rgF, elite(false) };
            string whyS;
            var pickS = ReactionOrder.SelectNext(3, pendCE, factsCS, cat, "eliminate",
                                                 5, 45UL, viewC, null, out whyS);
            Check("p45.r6_platter_supporter_huepft_nicht", "RG", pickS);
            Check("p45.r6_schatten_ohne_de_zeile", false, whyS.Contains("|DE:"));

            // Null-Law: ohne Feed ueberhaupt keine Reaktion (canon Basis).
            string whyN;
            ReactionOrder.SelectNext(3, pendCE, factsCE, cat, "eliminate",
                                     5, 45UL, null, null, out whyN);
            Check("p45.null_law_ohne_feed", true, whyN.Contains("|Basis:0|"));
        }

        // ---- tiny local pins ------------------------------------------
        static string Order(OrderPlan p)
        {
            var ids = new List<string>();
            foreach (var s in p.Slots) ids.Add(s.GroupId);
            return string.Join(",", ids);
        }

        static string VipTags(OrderPlan p)
        {
            var t = new List<string>();
            foreach (var s in p.Slots)
                foreach (var tag in s.Tags)
                    if (tag.StartsWith("vip_", StringComparison.Ordinal)) t.Add(tag);
            return string.Join(",", t);
        }
    }
}
