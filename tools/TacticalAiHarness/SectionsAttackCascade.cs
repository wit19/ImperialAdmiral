// P67 golden vectors (T. ruling 03.12., activation doctrine):
// "Jedes Mal, wenn das Imperium aktiviert wird, muss es fuer die
// verbleibenden Figuren die Aktivierungsreihenfolge pruefen. Dabei gilt:
//  Wer kann angreifen? Wer davon hat relativ gesehen den meisten Schaden?
//  Wer davon macht selbst den meisten Schaden?"
// Rulings (clarify 03.12.): HARD block (any attackable group ahead of any
// non-attackable one - not a bonus), EVERY wound counts (sort wounds taken
// desc inside block A), the cascade applies to ALL groups incl. guards and
// supporters (special laws ride above), S4/S5 only (efficiency tiers).
// Hand-pinned LAWS (SectionsAttackCascade.cs is the expectation - never
// --record). Roster cards carried over from the retired attack_window
// fixture (P99): TUSK = DG021 (printed
// higher damage EV), WEAK = DG009; both run pattern "aggressive" here so
// the posture fit row is identical and EV alone decides efficiency.
// Null-Law: flag off, ring null/empty, or S3 => bit-identical canon.
using System;
using System.Collections.Generic;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecAttackCascade()
        {
            var cat = Catalog();
            var prof5 = SkillProfile.For("S5");

            Func<Rational, string, GroupFacts> weak = (vit, zone) =>
                new GroupFacts("WEAK", 1, "DG009", "Gardist", "aggressive", 2, vit, zone: zone);
            Func<string, GroupFacts> tusk = (zone) =>
                new GroupFacts("TUSK", 0, "DG021", "Raider", "aggressive", 2,
                               Rational.One, zone: zone);

            // K1 - wounds line ABOVE the EV order while BOTH are attackable
            // (the pure discriminator: canon keeps the printed-EV leader
            // first - the P50 window keeps him at the front and no tail
            // pull touches him; the cascade puts the wounded shooter first).
            var roster1 = new List<GroupFacts> { tusk("ZR"), weak(new Rational(1, 2), "ZR") };
            var canon1 = ReactionOrder.BasisPlan(3, roster1, cat, "eliminate", prof5,
                                                 67UL, null, new List<string> { "ZR" }, null,
                                                 null, false);
            var casc1 = ReactionOrder.BasisPlan(3, roster1, cat, "eliminate", prof5,
                                                67UL, null, new List<string> { "ZR" }, null,
                                                null, true);
            Check("k6_shadow_canon_unchanged", "TUSK,WEAK", Order(canon1));
            Check("k1_wunde_vor_ev_beide_angreifbar", "WEAK,TUSK", Order(casc1));
            Check("k1_tags_nur_auf_block_a", "attack_first,attack_first",
                  CascadeTags(casc1));

            // K2 - inside A: wounds desc BEFORE own EV. W2 wounded acts
            // before the healthy field (TUSK's top EV and W1 follow).
            GroupFacts w1 = new GroupFacts("W1", 1, "DG009", "Gardist", "aggressive",
                                           2, Rational.One, zone: "ZR");
            GroupFacts w2 = new GroupFacts("W2", 2, "DG009", "Gardist", "aggressive",
                                           2, new Rational(1, 2), zone: "ZR");
            var roster2 = new List<GroupFacts> { tusk("ZR"), w1, w2 };
            var casc2 = ReactionOrder.BasisPlan(3, roster2, cat, "eliminate", prof5,
                                                67UL, null, new List<string> { "ZR" }, null,
                                                null, true);
            Check("k2_wunde_vor_gesund_in_a", "W2,TUSK,W1", Order(casc2));

            // K3 - tie on wounds: own printed EV desc (third question of the
            // doctrine). Both attackable, both healthy -> TUSK leads.
            var roster3 = new List<GroupFacts> { weak(Rational.One, "ZR"), tusk("ZR") };
            var casc3 = ReactionOrder.BasisPlan(3, roster3, cat, "eliminate", prof5,
                                                67UL, null, new List<string> { "ZR" }, null,
                                                null, true);
            Check("k3_gleichstand_ev_entscheidet", "TUSK,WEAK", Order(casc3));

            // K4 - block B keeps the efficiency order UNTOUCHED (nobody is
            // attackable: ring elsewhere -> canon, bit-identical).
            var roster4 = new List<GroupFacts> { tusk("ZX"), weak(Rational.One, "ZY") };
            var casc4 = ReactionOrder.BasisPlan(3, roster4, cat, "eliminate", prof5,
                                                67UL, null, new List<string> { "ZQ" }, null,
                                                null, true);
            var canon4 = ReactionOrder.BasisPlan(3, roster4, cat, "eliminate", prof5,
                                                 67UL, null, new List<string> { "ZQ" }, null,
                                                 null, false);
            Check("k4_kanone_leer_canon_bitgenau", Order(canon4), Order(casc4));
            Check("k4_kein_tag_ohne_block_a", "", CascadeTags(casc4));

            // K5 - attackable over the PROVEN one-hop (P66 reach channel):
            // WEAK (wounded) sits ZW, the ring anchors ZR, edge ZW-ZR is
            // recorded -> WEAK is provably attackable and the hard block
            // puts her ahead of the healthy TUSK who stands IN the ring.
            // Without the edge map the same roster is the CANON pairing
            // (only TUSK provably attackable, EV leads) - bit-identical.
            var adj = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "ZW", new[] { "ZR" } },
            };
            var roster5 = new List<GroupFacts> { tusk("ZR"), weak(new Rational(1, 2), "ZW") };
            var casc5 = ReactionOrder.BasisPlan(3, roster5, cat, "eliminate", prof5,
                                                67UL, null, new List<string> { "ZR" }, null,
                                                adj, true);
            var shadow5 = ReactionOrder.BasisPlan(3, roster5, cat, "eliminate", prof5,
                                                  67UL, null, new List<string> { "ZR" }, null,
                                                  null, true);
            Check("k5_bewiesener_nachbar_zehlt", "WEAK,TUSK", Order(casc5));
            Check("k5_ohne_karte_kein_nachweis", "TUSK,WEAK", Order(shadow5));

            // K6 - Null-Law: flag ON but no ring knowledge at all (null)
            // must equal the flag-off plan on the SAME input bit-for-bit
            // (order AND tags).
            var casc6 = ReactionOrder.BasisPlan(3, roster1, cat, "eliminate", prof5,
                                                67UL, null, null, null, null, true);
            var shadow6 = ReactionOrder.BasisPlan(3, roster1, cat, "eliminate", prof5,
                                                  67UL, null, null, null, null, false);
            Check("k6_null_ring_bitgenau", Order(shadow6), Order(casc6));
            Check("k6_null_ring_kein_tag", "", CascadeTags(casc6));

            // K7 - skill gate: S3 stays untouched (efficiency tiers only).
            var casc7 = ReactionOrder.BasisPlan(3, roster1, cat, "eliminate",
                                                SkillProfile.For("S3"),
                                                67UL, null, new List<string> { "ZR" }, null,
                                                null, true);
            Check("k7_s3_bleibt_verschont", "", CascadeTags(casc7));

            // K8/K9 - freshness at the PRESS (the table question itself):
            // real feed -> rail -> per-press basis. Press 1: only WEAK is
            // attackable. Move TUSK into the ring section -> press 2 the
            // basis re-decides by EV (both attackable, both healthy).
            // WEAK takes a wound -> press 3 the wounds line decides again.
            var f8 = new WorldEventFeed("p67");
            f8.Append("MissionStart", 1, new Dictionary<string, object>
            {
                { "objective", "o" }, { "priorityTarget", "Rebel" },
                { "roundLimit", -1L }, { "mission", "p67" },
            });
            f8.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "WEAK" }, { "size", 2L }, { "section", "ZR" },
            });
            f8.Append("Spawn", 1, new Dictionary<string, object>
            {
                { "group", "TUSK" }, { "size", 2L }, { "section", "ZX" },
            });
            f8.Append("HeroActivationStart", 2, P("hero", "K2"));
            f8.Append("EntityInteract", 2, new Dictionary<string, object>
            {
                { "entity", "ent1" }, { "section", "ZR" },
            });
            f8.Append("HeroActivated", 2, P("hero", "K2"));

            Func<Rational, List<GroupFacts>> pressFacts = vitW => new List<GroupFacts>
            {
                new GroupFacts("TUSK", 0, "DG021", "Raider", "aggressive", 2, Rational.One),
                new GroupFacts("WEAK", 1, "DG009", "Gardist", "aggressive", 2, vitW),
            };
            var pend8 = new List<string> { "TUSK", "WEAK" };

            var space8 = SectionSpace.Project(f8.Events);
            var view8 = WorldEventVector.Project(f8.Events, "p67", f8.Hash());
            string why8;
            var pick8 = ReactionOrder.SelectNext(2, pend8, pressFacts(Rational.One), cat,
                                                 "eliminate", 5, 67UL, view8, null, out why8,
                                                 space8, null, false, true, true);
            Check("k8_press1_schuetze_zuerst", "WEAK", pick8);

            f8.Append("Move", 3, new Dictionary<string, object>
            {
                { "group", "TUSK" }, { "zone", "ZR" },
            });
            var space9 = SectionSpace.Project(f8.Events);
            var view9 = WorldEventVector.Project(f8.Events, "p67", f8.Hash());
            string why9;
            var pick9 = ReactionOrder.SelectNext(3, pend8, pressFacts(Rational.One), cat,
                                                 "eliminate", 5, 67UL, view9, null, out why9,
                                                 space9, null, false, true, true);
            Check("k8_press2_move_ueberholt_basis", "TUSK", pick9);

            string why10;
            var pick10 = ReactionOrder.SelectNext(3, pend8, pressFacts(new Rational(1, 2)), cat,
                                                  "eliminate", 5, 67UL, view9, null, out why10,
                                                  space9, null, false, true, true);
            Check("k9_press3_wunde_entscheidet_neu", "WEAK", pick10);
        }

        static string CascadeTags(OrderPlan p)
        {
            var t = new List<string>();
            foreach (var s in p.Slots)
                foreach (var tag in s.Tags)
                    if (tag == "attack_first") t.Add(tag);
            return string.Join(",", t);
        }
    }
}
