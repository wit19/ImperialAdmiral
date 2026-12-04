// P68 golden vectors (T. rulings 03.12., Player-45 doctrine round 2:
// "Wie viel Schaden hat eine Figur, wie viel Restleben, wie viel Schaden
//  macht die Figur, wie stark greifen die Rebellen an?").
// Rulings (clarify 03.12., verbatim in docs/findings_player45_2026-12-03):
//  Q1  non-elite supporters sink ALWAYS, even under a death sentence
//      ("sinken immer, auch bei Todesurteil"); only VIP/DE lift them.
//  Q2  only the DEATH SENTENCE rises: expected rebel damage >= the
//      ABSOLUTE remaining life (printed Health x living x vitality frac);
//      wounded WITHOUT a verdict sort purely by own EV with the healthy.
//  Q3  reach = hero's own section + PROVEN one-hop when printed
//      RangeMax >= 2 (no edge on the rail, no neighbour - proof law).
//  Q4  the P59 wounded-strike queue uses the SAME verdict scale.
// Cards: DG021 Tusken Raider health 4, DG009 Royal Guard health 8
// (units_core.json) - NAlive 2 throughout, so absolute life =
// 8 x frac (TUSK) / 16 x frac (WEAK). Hand-pinned LAWS, never --record.
// Null-Law: no threat table => the P67 cascade reading, bit-identical.
using System;
using System.Collections.Generic;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecDeathSentence()
        {
            var cat = Catalog();
            var prof5 = SkillProfile.For("S5");

            Func<Rational, string, GroupFacts> weak = (vit, zone) =>
                new GroupFacts("WEAK", 1, "DG009", "Gardist", "aggressive", 2, vit, zone: zone);
            Func<string, GroupFacts> tusk = (zone) =>
                new GroupFacts("TUSK", 0, "DG021", "Raider", "aggressive", 2,
                               Rational.One, zone: zone);

            // D1 - the verdict FLIPS the P67 wound line: both attackable,
            // both sentenced (8 life vs 9 incoming each) - inside tier 1
            // the OWN EV decides (third doctrine question). Shadow with no
            // table reproduces the P67 order bit-identically.
            var roster1 = new List<GroupFacts> { tusk("ZR"), weak(new Rational(1, 2), "ZR") };
            var sent1 = DeathPlan(roster1, new List<string> { "ZR" }, null, Threat(("ZR", 9)));
            var p67_1 = DeathPlan(roster1, new List<string> { "ZR" }, null, null);
            Check("d1_todesurteil_kippt_wundenlinie", "TUSK,WEAK", Order(sent1));
            Check("d1_schatten_ohne_tabelle_p67", "WEAK,TUSK", Order(p67_1));
            Check("d1_tag_beide_verurteilt", "death_sentence,death_sentence",
                  DeathTags(sent1));
            Check("d1_schatten_kein_tag", "", DeathTags(p67_1));

            // D2 - wound is NOT the verdict (the ruling's core swap): TUSK
            // is the MORE wounded one (1/2 vs 3/4) but stands in a section
            // with no proven threat; WEAK is barely wounded yet faces 12
            // incoming against 12 life (>= : the boundary IS the sentence)
            // - she loses her own turn, so SHE goes first. Adjacency makes
            // TUSK attackable over the proven one-hop so BOTH ride block A
            // and the tier order shows raw.
            GroupFacts deep = new GroupFacts("TUSK", 0, "DG021", "Raider", "aggressive",
                                             2, new Rational(1, 2), zone: "ZW");
            var adj2 = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "ZW", new[] { "ZR" } },
            };
            var roster2 = new List<GroupFacts> { deep, weak(new Rational(3, 4), "ZR") };
            var sent2 = DeathPlan(roster2, new List<string> { "ZR" }, adj2,
                                  Threat(("ZR", 12)));
            var p67_2 = DeathPlan(roster2, new List<string> { "ZR" }, adj2, null);
            Check("d2_verurteilt_vor_tiefer_wunde", "WEAK,TUSK", Order(sent2));
            Check("d2_schatten_wundenlinie", "TUSK,WEAK", Order(p67_2));

            // D3 - Q1: the non-elite supporter SINKS even sentenced
            // (SUP life 16 < 20 incoming = verdict, still LAST - her
            // survival is a buff, not firepower). The printed ELITE
            // commander is exempt: sentenced ELI rides tier 1.
            GroupFacts sup = new GroupFacts("SUP", 2, "DG009", "Medic", "aggressive",
                                            2, Rational.One, zone: "ZR", supporter: true);
            GroupFacts eli = new GroupFacts("ELI", 3, "DG021", "Officer", "aggressive",
                                            2, Rational.One, zone: "ZR",
                                            supporter: true, eliteCommander: true);
            var roster3 = new List<GroupFacts> { tusk("ZR"), weak(new Rational(1, 2), "ZR"), sup, eli };
            var sent3 = DeathPlan(roster3, new List<string> { "ZR" }, null, Threat(("ZR", 20)));
            Check("d3_supporter_sinkt_verurteilt", "TUSK,ELI,WEAK,SUP", Order(sent3));
            Check("d3_tag_ohne_den_sinkenden", "death_sentence,death_sentence,death_sentence",
                  DeathTags(sent3));

            // D4 - Q3: how the table is BUILT. Hero K1 anchored SECZ
            // (HeroDeployed fact rail). RangeMax 1 -> own zone only;
            // RangeMax 2 + RECORDED edge SECZ-SECY -> the proven neighbour
            // counts too; the same RangeMax 2 WITHOUT the edge proves
            // nothing (Loch-Gesetz: no recorded corridor, no reach).
            var f4 = new WorldEventFeed("p68d");
            f4.Append("MissionStart", 1, new Dictionary<string, object>
            {
                { "objective", "o" }, { "priorityTarget", "Rebel" },
                { "roundLimit", -1L }, { "mission", "p68d" },
            });
            f4.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "WEAK" }, { "size", 2L }, { "section", "SECZ" },
            });
            f4.Append("HeroDeployed", 1, new Dictionary<string, object>
            {
                { "hero", "K1" }, { "section", "SECZ" }, { "dp", "entry1" },
            });
            var spaceEdge = SectionSpace.Project(f4.Events, null, null,
                new List<string[]> { new[] { "SECZ", "SECY", "door1" } });
            var spaceBare = SectionSpace.Project(f4.Events);
            var view4 = WorldEventVector.Project(f4.Events, "p68d", f4.Hash());

            var zb1 = SectionConsumers.PlanZones(spaceEdge, view4, prof5, null, false,
                ReachMap(("K1", 5, 1)));
            Check("d4_range_1_eigene_zone", "SECZ=10", DmgDump(zb1));

            var zb2 = SectionConsumers.PlanZones(spaceEdge, view4, prof5, null, false,
                ReachMap(("K1", 5, 2)));
            Check("d4_range_2_ueber_bewiesene_kante", "SECY=10,SECZ=10", DmgDump(zb2));

            var zb3 = SectionConsumers.PlanZones(spaceBare, view4, prof5, null, false,
                ReachMap(("K1", 5, 2)));
            Check("d4_ohne_kante_kein_nachbar", "SECZ=10", DmgDump(zb3));

            // Barrage law (P68.1, T. 04.12.): the curated EV is the per-roll
            // proxy and a hero CAN attack twice in his round, so every
            // contribution enters as 2 x EV. Sum law: two heroes stack the
            // zone (the yardstick asks how
            // STRONG the assault is, not how many shoot).
            f4.Append("HeroDeployed", 1, new Dictionary<string, object>
            {
                { "hero", "K2" }, { "section", "SECZ" }, { "dp", "entry1" },
            });
            var view5 = WorldEventVector.Project(f4.Events, "p68d", f4.Hash());
            var spaceEdge5 = SectionSpace.Project(f4.Events, null, null,
                new List<string[]> { new[] { "SECZ", "SECY", "door1" } });
            var zb5 = SectionConsumers.PlanZones(spaceEdge5, view5, prof5, null, false,
                ReachMap(("K1", 5, 1), ("K2", 4, 1)));
            Check("d4_zwei_helden_stapeln", "SECZ=18", DmgDump(zb5));

            // Fail-closed: a hero WITHOUT a profile row contributes nothing
            // (absence is never a threat) - and no reach map at all leaves
            // the whole table empty (Null-Law).
            var zb6 = SectionConsumers.PlanZones(spaceEdge, view5, prof5, null, false,
                ReachMap(("KX", 5, 1)));
            Check("d4_ohne_profil_keine_bedrohung", "", DmgDump(zb6));
            var zb7 = SectionConsumers.PlanZones(spaceEdge, view5, prof5, null, false, null);
            Check("d4_null_law_tabelle_leer", "", DmgDump(zb7));

            // D5 - P68.1 (T. ruling 04.12.): the verdict line is
            // "incoming >= life - 1" (one pip of slack - bonus channels
            // like Diala's Machtschub land ON TOP of the curated attack
            // EV) and zero expected fire never sentences (positive-threat
            // guard: a one-life group nobody reaches is NOT dying).
            GroupFacts low14 = new GroupFacts("LOWEV", 4, "DG009", "Gardist",
                                              "aggressive", 2, new Rational(7, 8), zone: "ZR");
            GroupFacts lone = new GroupFacts("LONE", 5, "DG021", "Raider", "aggressive",
                                             1, new Rational(1, 4), zone: "ZR");
            Check("d5_puffer_grenze_13_gegen_14", true,
                  OrderPlanner.DeathSentence(low14, cat["DG009"], Threat(("ZR", 13))));
            Check("d5_einen_punkt_dahinter_nein", false,
                  OrderPlanner.DeathSentence(low14, cat["DG009"], Threat(("ZR", 12))));
            Check("d5_leben_1_mit_feuer", true,
                  OrderPlanner.DeathSentence(lone, cat["DG021"], Threat(("ZR", 1))));
            Check("d5_leben_1_ohn_feuer_nie", false,
                  OrderPlanner.DeathSentence(lone, cat["DG021"], Threat(("ZR", 0))));
            Check("d5_zone_ohne_eintrag_ohn_feuer_nie", false,
                  OrderPlanner.DeathSentence(lone, cat["DG021"], Threat(("ANDERE", 5))));

            // Cascade-level proof of the pip: LOWEV (life 14, low EV) faces
            // 13 incoming - the OLD line (>= life) would leave it
            // unsentenced and the EV line would put HIGH first; the PIP
            // sentences it and it goes first. HIGH (life 8) faces 6:
            // 6 < 7, no verdict - the guard's sibling, the buffer does not
            // sentence the untouched.
            GroupFacts lowCascade = new GroupFacts("LOWEV", 0, "DG009", "Gardist",
                                                   "aggressive", 2, new Rational(7, 8), zone: "ZR");
            GroupFacts highCascade = new GroupFacts("HIGH", 1, "DG021", "Raider",
                                                    "aggressive", 2, Rational.One, zone: "ZW");
            var adj5 = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "ZW", new[] { "ZR" } },
            };
            var roster5 = new List<GroupFacts> { lowCascade, highCascade };
            var sent5 = DeathPlan(roster5, new List<string> { "ZR" }, adj5,
                                  Threat(("ZR", 13), ("ZW", 6)));
            Check("d5_pip_kippt_die_ev_linie", "LOWEV,HIGH", Order(sent5));

            // D6 - Q4: the P59 wounded-strike queue uses the SAME scale.
            // WEAK (1/2 life 8) stands in the anchored hero's section with
            // 9 incoming -> sentenced; TUSK (1/4, deeper wound) stands
            // where nothing reaches -> no verdict. Old law: wheels decide
            // (TUSK). P68: the verdict decides (WEAK - Player-45's exact
            // near-death Commander case, queued behind the Red Guard).
            var f6 = new WorldEventFeed("p68ws");
            f6.Append("MissionStart", 1, new Dictionary<string, object>
            {
                { "objective", "o" }, { "priorityTarget", "Rebel" },
                { "roundLimit", -1L }, { "mission", "p68ws" },
            });
            f6.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "WEAK" }, { "size", 2L }, { "section", "ZR" },
            });
            f6.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "TUSK" }, { "size", 2L }, { "section", "ZX" },
            });
            f6.Append("HeroDeployed", 1, new Dictionary<string, object>
            {
                { "hero", "K1" }, { "section", "ZR" }, { "dp", "entry1" },
            });
            f6.Append("HeroActivationStart", 2, P("hero", "K1"));
            f6.Append("EntityInteract", 2, new Dictionary<string, object>
            {
                { "entity", "ent1" }, { "section", "ZR" },
            });
            f6.Append("HeroActivated", 2, P("hero", "K1"));
            var space6 = SectionSpace.Project(f6.Events);
            var view6 = WorldEventVector.Project(f6.Events, "p68ws", f6.Hash());
            var pend6 = new List<string> { "TUSK", "WEAK" };
            var facts6 = new List<GroupFacts>
            {
                new GroupFacts("TUSK", 0, "DG009", "Raider", "aggressive", 2,
                               new Rational(1, 4)),
                new GroupFacts("WEAK", 1, "DG009", "Gardist", "aggressive", 2,
                               new Rational(1, 2)),
            };
            string why6;
            var pick6 = ReactionOrder.SelectNext(2, pend6, facts6, cat,
                                                 "eliminate", 5, 67UL, view6, null, out why6,
                                                 space6, null, false, true, true,
                                                 ReachMap(("K1", 9, 1)));
            Check("d6_todesurteil_vor_tieferer_wunde", "WEAK", pick6);
            string why6s;
            var facts6s = new List<GroupFacts>
            {
                new GroupFacts("TUSK", 0, "DG009", "Raider", "aggressive", 2,
                               new Rational(1, 4)),
                new GroupFacts("WEAK", 1, "DG009", "Gardist", "aggressive", 2,
                               new Rational(1, 2)),
            };
            var pick6s = ReactionOrder.SelectNext(2, pend6, facts6s, cat,
                                                  "eliminate", 5, 67UL, view6, null, out why6s,
                                                  space6, null, false, true, true, null);
            Check("d6_schatten_ohne_tabelle_wundenlinie", "TUSK", pick6s);
        }

        static Dictionary<string, Rational> Threat(params (string zone, int dmg)[] rows)
        {
            var m = new Dictionary<string, Rational>(StringComparer.Ordinal);
            foreach (var r in rows) m[r.zone] = new Rational(r.dmg);
            return m;
        }

        static Dictionary<string, HeroThreatProfile> ReachMap(params (string hero, int ev, int range)[] rows)
        {
            var m = new Dictionary<string, HeroThreatProfile>(StringComparer.Ordinal);
            foreach (var r in rows)
                m[r.hero] = new HeroThreatProfile
                {
                    Name = r.hero,
                    Role = "ranged",
                    EvDamagePerRound = new Rational(r.ev),
                    RangeMax = r.range,
                };
            return m;
        }

        static string DmgDump(ZoneBelief zb)
        {
            if (zb == null || zb.ExpectedDamageByZone.Count == 0) return "";
            var keys = new List<string>(zb.ExpectedDamageByZone.Keys);
            keys.Sort(StringComparer.Ordinal);
            var parts = new List<string>();
            foreach (var k in keys) parts.Add(k + "=" + zb.ExpectedDamageByZone[k]);
            return string.Join(",", parts);
        }

        // PlanRound with the P68 threat table as a named input (the
        // cascade's tier law is the round-plan law; the bridge hands the
        // table through the same slot on the live rail).
        static OrderPlan DeathPlan(List<GroupFacts> roster, List<string> ring,
                                   Dictionary<string, string[]> adj,
                                   Dictionary<string, Rational> threat)
        {
            return OrderPlanner.PlanRound(3, roster, Catalog(), "eliminate",
                SkillProfile.For("S5"), new DeterministicRandom(7), 1,
                ringZones: ring,
                zoneAdjacency: adj,
                attackCascade: true,
                expectedDamageByZone: threat);
        }

        static string DeathTags(OrderPlan p)
        {
            var t = new List<string>();
            foreach (var s in p.Slots)
                foreach (var tag in s.Tags)
                    if (tag == "death_sentence") t.Add(tag);
            return string.Join(",", t);
        }
    }
}