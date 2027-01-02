// R-C ReactionOrder vectors: reaction_order.json pins the per-click re-
// scoring of concept v1.2 par.2.2 (T. decision 04.11.: at EVERY press
// the order is recomputed from the REMAINING figures - no switch, always).
// Same discipline as hero_ledger: cases run on the REAL WorldEventFeed.Append
// path (fail-loud vocabulary check), expect blocks were recorded once via
// `dotnet run -- <fixtures> --record` and reviewed (record discipline: a
// record run still compares EXISTING expects, so no regression hides behind
// --record). The LAW checks at the bottom are hand-pinned ground truth -
// the law IS the expectation (class dominance, skill gates, unknown block,
// fail-loud, finisher_last stays in the basis, no-feed basis, R3 window+
// round, seq-ordinal class bound).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecReactionOrder()
        {
            var v = LoadJson("reaction_order.json");
            var catalog = Catalog();
            var cases = Json.AsList(v["cases"]);
            var recorded = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var raw in cases)
            {
                var c = Json.AsDict(raw);
                var name = Json.AsStr(c["name"]);
                var round = (int)Json.AsLong(c["round"]);
                var skill = (int)Json.AsLong(c["skill"]);
                var seed = (ulong)Json.AsLong(c["seed"]);
                var posture = Json.AsStr(c["posture"]);
                string counter = c.ContainsKey("counter") && !(c["counter"] is null)
                    ? Json.AsStr(c["counter"]) : null;

                // P108 F4a: optional per-case cards_add rows (same doc shape
                // as keyword_rules.json's "cards") register ONLY into this
                // case's catalog copy - the shared units_core catalog stays
                // byte-identical for every other vector (the "units_core
                // stays untouched" convention, honored, not broken).
                var caseCatalog = catalog;
                if (c.ContainsKey("cards_add"))
                {
                    caseCatalog = new Dictionary<string, DeploymentCard>(catalog, StringComparer.Ordinal);
                    foreach (var kv in DeploymentCard.LoadCatalog(Json.AsDict(c["cards_add"])))
                        caseCatalog[kv.Key] = kv.Value;
                }

                // THE REAL feed path: Append validates kind + payload fail-loud.
                var feed = new WorldEventFeed("vector|" + name);
                AppendFeedEvents(feed, c["events"]);

                var facts = FactsFromJson(c["groups"]);
                var pending = Json.AsList(c["pending"]).Select(Json.AsStr).ToList();

                // -- walk cases: the whole activation sequence of the round ----
                if (Json.AsLong(Json.Get(c, "walk", (long)0)) == 1)
                {
                    var pend = new List<string>(pending);
                    var factsNow = new List<GroupFacts>(facts);
                    var mid = Json.AsList(Json.Get(c, "mid_events", (object)new List<object>()));
                    var picks = new List<object>();
                    string lastWhy = "";
                    int step = 0;
                    bool dup = false;
                    while (pend.Count > 0)
                    {
                        foreach (var mO in mid.Select(Json.AsDict))
                            if ((int)Json.AsLong(Json.Get(mO, "after_step", (long)-1)) == step)
                            {
                                AppendFeedEvents(feed, mO["events"]);
                                // The App truth: a mid-round spawn joins the
                                // pending list ONLY once it is on the board -
                                // same click sees event + candidate.
                                foreach (var nf in FactsFromJson(Json.Get(mO, "groups_add",
                                    (object)new List<object>())))
                                {
                                    factsNow.Add(nf);
                                    if (!pend.Contains(nf.GroupId)) pend.Add(nf.GroupId);
                                }
                            }
                        var viewW = WorldEventVector.Project(feed.Events, "vector|" + name, feed.Hash());
                        var selW = factsNow.Where(f => pend.Contains(f.GroupId)).ToList();
                        var pickW = ReactionOrder.SelectNext(round, pend, selW, caseCatalog,
                            posture, skill, seed, viewW, counter, out lastWhy);
                        if (!pend.Contains(pickW))
                        { Fail(name + ".walk.step" + step, "pick outside pending: " + pickW); break; }
                        if (picks.Select(x => (string)x).Contains(pickW)) dup = true;
                        picks.Add(pickW);
                        pend.Remove(pickW);
                        factsNow.RemoveAll(f => f.GroupId == pickW);
                        step++;
                    }
                    // Permutation law (concept 2.4, App-given via
                    // GetNonExhaustedGroups + ExhaustGroup): the walk visits
                    // EXACTLY the pending set (initial + mid-round arrivals) -
                    // no duplicate, no skipper.
                    Check(name + ".walk_no_duplicate", false, dup);
                    var wWant = new List<string>(pending);
                    foreach (var mO in mid.Select(Json.AsDict))
                        foreach (var nf in Json.AsList(Json.Get(mO, "groups_add", (object)new List<object>())).Select(Json.AsDict).Select(d => Json.AsStr(d["id"])))
                            if (!wWant.Contains(nf)) wWant.Add(nf);
                    wWant.Sort(StringComparer.Ordinal);
                    var wGot = picks.Select(x => (string)x).OrderBy(x => x, StringComparer.Ordinal).ToList();
                    Check(name + ".walk_multiset", string.Join(",", wWant), string.Join(",", wGot));

                    var got = new Dictionary<string, object>
                    {
                        { "pick", picks.Count > 0 ? picks[0] : "" },
                        { "basis", BasisDict(round, facts, caseCatalog, posture, skill, seed, counter) },
                        { "walk", picks },
                    };
                    if (Record)
                    {
                        recorded[name] = got;
                        if (c.ContainsKey("expect"))
                        {
                            var exp0 = Json.AsDict(c["expect"]);
                            Check(name + ".recorded.pick", exp0["pick"], got["pick"]);
                            Check(name + ".recorded.basis", exp0["basis"], got["basis"]);
                            Check(name + ".recorded.walk", exp0["walk"], got["walk"]);
                        }
                        continue;
                    }
                    if (!c.ContainsKey("expect"))
                    { Check(name + ".expect", "present", "missing - run with --record"); continue; }
                    var expW = Json.AsDict(c["expect"]);
                    Check(name + ".pick", expW["pick"], got["pick"]);
                    Check(name + ".basis", expW["basis"], got["basis"]);
                    Check(name + ".walk", expW["walk"], got["walk"]);
                    continue;
                }

                // -- single-pick cases ------------------------------------------
                var view = WorldEventVector.Project(feed.Events, "vector|" + name, feed.Hash());
                var prof = SkillProfile.For("S" + skill);
                string why1, why2;
                var pick1 = ReactionOrder.SelectNext(round, pending, facts, caseCatalog,
                    posture, skill, seed, view, counter, out why1);
                // Determinism law (concept 2.4): same pending set, same seed,
                // same event stream -> identical pick AND identical account
                // line. Checked on EVERY case (the project view rebuilds
                // bit-identical, so does the pick).
                var pick2 = ReactionOrder.SelectNext(round, pending, facts, caseCatalog,
                    posture, skill, seed,
                    WorldEventVector.Project(feed.Events, "vector|" + name, feed.Hash()),
                    counter, out why2);
                Check(name + ".determinism_pick", pick1, pick2);
                Check(name + ".determinism_why", why1, why2);
                Check(name + ".pick_in_pending", true, pending.Contains(pick1));

                var gotS = new Dictionary<string, object>
                {
                    { "pick", pick1 },
                    { "why", why1 },
                    { "basis", BasisDict(round, facts, caseCatalog, posture, skill, seed, counter) },
                };

                // pattern_stability: the basis is the EnsureRound PlanRound
                // VERBATIM - same round-seed formula (M13u: the seeded misses
                // roll the same numbers), same call shape. Pinned against a
                // direct PlanRound call, not just a second internal run.
                if (Json.AsLong(Json.Get(c, "pattern_stability", (long)0)) == 1)
                {
                    var known = facts.Where(f => catalog.ContainsKey(f.CardId)).ToList();
                    var rngD = new DeterministicRandom(ReactionOrder.RoundSeed(seed, round));
                    var direct = OrderPlanner.PlanRound(round, known, catalog, posture, prof,
                                                        rngD, round, null, null, counter, null);
                    var viaBasis = ReactionOrder.BasisPlan(round, known, catalog, posture, prof, seed, counter);
                    Check(name + ".basis_eq_planround", direct.AsDict(), viaBasis.AsDict());
                }

                if (Record)
                {
                    recorded[name] = gotS;
                    if (c.ContainsKey("expect"))
                    {
                        var exp0 = Json.AsDict(c["expect"]);
                        Check(name + ".recorded.pick", exp0["pick"], gotS["pick"]);
                        Check(name + ".recorded.why", exp0["why"], gotS["why"]);
                        Check(name + ".recorded.basis", exp0["basis"], gotS["basis"]);
                    }
                    continue;
                }
                if (!c.ContainsKey("expect"))
                { Check(name + ".expect", "present", "missing - run with --record"); continue; }
                var exp = Json.AsDict(c["expect"]);
                Check(name + ".pick", exp["pick"], gotS["pick"]);
                Check(name + ".why", exp["why"], gotS["why"]);
                Check(name + ".basis", exp["basis"], gotS["basis"]);

                // finisher law of the palpatine case: finisher_last stays
                // PlanRound law - the OVERLAY overrules the pick, the BASIS
                // still shows the finisher slot last. Hand-pinned on the
                // fixture's own recorded basis (expect is ground truth).
                if (name.Contains("palpatine") && exp["basis"] is object)
                {
                    var bOrd = Json.AsList(Json.AsDict(exp["basis"])["order"]);
                    if (bOrd.Count > 0)
                        Check(name + ".basis_finisher_last", "PALP", Json.AsStr(bOrd[bOrd.Count - 1]));
                }
            }

            if (Record)
            {
                var path = System.IO.Path.Combine(FIX, "reaction_order_record.json");
                System.IO.File.WriteAllText(path, DumpJson(recorded));
                Console.WriteLine("   (record) wrote " + path + " for " + recorded.Count + " cases");
            }

            // ================= hand-pinned laws (ground truth) ================
            var cat = Catalog();

            // LAW 1 - class dominance (T. 04.11. #4): Schutzpflicht (R2)
            // beats Vergeltung (R1) EVEN WHEN the R1 event is newer - the
            // Punktklassen order never dissolves into seq comparison.
            var f1 = ReactionLawVector();
            var v1 = WorldEventVector.Project(f1.Events, "law", f1.Hash());
            var g1 = ReactionLawGroups();
            var p1 = new List<string> { "GUARD", "SHOT", "OTHER" };
            string w1;
            var pick1s = ReactionOrder.SelectNext(2, p1, g1, cat, "eliminate", 4, 42UL,
                                                  v1, null, out w1);
            Check("law.class_dominance_pick", "GUARD", pick1s);
            Check("law.class_dominance_push", true, w1.Contains("|R2:"));
            Check("law.class_dominance_points", true, w1.Contains("|R2:3")); // class*1000 block
            Check("law.class_dominance_reason", true, w1.Contains("Missionsziel-Interaktion durch Lokaku"));

            // LAW 2 - skill gate exactly: S2 reads R1+R3, never R2. Same
            // vector: the shot group leads, the guard anchor gets nothing.
            string w2;
            var pick2s = ReactionOrder.SelectNext(2, p1, g1, cat, "eliminate", 2, 42UL, v1, null, out w2);
            Check("law.skill2_pick", "SHOT", pick2s);
            Check("law.skill2_push_r1", true, w2.Contains("|R1:"));
            Check("law.skill2_no_r2", false, w2.Contains("|R2:"));

            // LAW 3 - S1 reads the basis only: no push, pick == basis head.
            string w3;
            var pick3s = ReactionOrder.SelectNext(2, p1, g1, cat, "eliminate", 1, 42UL, v1, null, out w3);
            Check("law.skill1_no_push", true, w3.Contains("|Basis:0|"));
            var head3 = FirstBasis(2, g1, cat, "eliminate", 1, 42UL, null);
            Check("law.skill1_basis_head", head3, pick3s);

            // LAW 4 - unknown cards: basis behind every known figure; inside
            // the unknown block priority==1 (public deployment knowledge)
            // jumps to the front. Pure basis walk at S1, no feed at all.
            var gU = new List<GroupFacts>
            {
                new GroupFacts("K1", 0, "DG021", "Known", "aggressive", 2, Rational.One),
                new GroupFacts("U1", 1, "CUSTOM_FAN", "Fan One", "aggressive", 2, Rational.One),
                new GroupFacts("U2", 2, "CUSTOM_OTHER", "Fan Two", "aggressive", 2, Rational.One,
                               null, null, false, false, true),   // priority == 1
            };
            var pendU = new List<string> { "K1", "U1", "U2" };
            var pendWalk = new List<string>(pendU);
            var factsWalk = new List<GroupFacts>(gU);
            var walkU = new List<string>();
            while (pendWalk.Count > 0)
            {
                string wU;
                var s = ReactionOrder.SelectNext(1, pendWalk, factsWalk, cat, "eliminate", 1, 7UL,
                                                 null, null, out wU);
                walkU.Add(s);
                pendWalk.Remove(s);
                factsWalk.RemoveAll(f => f.GroupId == s);
            }
            Check("law.unknown_block_order", "K1,U2,U1", string.Join(",", walkU));

            // LAW 5 - fail-loud: empty pending and factless candidates throw
            // (the fail-open catch lives in the BRIDGE, the Core never
            // silently invents a pick).
            bool threwEmpty = false, threwNoFact = false;
            try { string wE; ReactionOrder.SelectNext(1, new List<string>(), new List<GroupFacts>(),
                  cat, "eliminate", 3, 1UL, null, null, out wE); }
            catch (ArgumentException) { threwEmpty = true; }
            try { string wE; ReactionOrder.SelectNext(1, new List<string> { "GHOST" },
                  new List<GroupFacts>(), cat, "eliminate", 3, 1UL, null, null, out wE); }
            catch (ArgumentException) { threwNoFact = true; }
            Check("law.fail_loud_empty", true, threwEmpty);
            Check("law.fail_loud_missing_fact", true, threwNoFact);

            // LAW 6 - no feed at all (view == null): pure basis order, honest
            // "|Basis|" account, still a total deterministic order.
            string w6;
            var pick6 = ReactionOrder.SelectNext(2, p1, g1, cat, "eliminate", 4, 42UL, null, null, out w6);
            Check("law.no_feed_basis", true, w6.Contains("|Basis:0|"));
            Check("law.no_feed_basis_head", FirstBasis(2, g1, cat, "eliminate", 4, 42UL, null), pick6);

            // LAW 7 - R3 needs BOTH facts: window AND current round. A spawn
            // outside any window this round, and a window-spawn from an
            // EARLIER round, must both stay un-pushed.
            var f7 = new WorldEventFeed("law");
            f7.Append("MissionStart", 1, new Dictionary<string, object> {
                { "objective", "o" }, { "priorityTarget", "" }, { "roundLimit", -1L },
                { "mission", "law" } });
            f7.Append("HeroActivationStart", 1, P("hero", "Luke"));
            f7.Append("Spawn", 1, new Dictionary<string, object> { { "group", "OLD" }, { "size", 2L } });
            f7.Append("HeroActivated", 1, P("hero", "Luke"));   // OLD: window fact, wrong round
            f7.Append("Spawn", 2, new Dictionary<string, object> { { "group", "OUT" }, { "size", 2L } });
                                                          // OUT: right round, no window
            f7.Append("HeroActivated", 2, P("hero", "Han"));
            var v7 = WorldEventVector.Project(f7.Events, "law", f7.Hash());
            var g7 = new List<GroupFacts>
            {
                new GroupFacts("OLD", 0, "DG021", "Old arrival", "aggressive", 2, Rational.One),
                new GroupFacts("OUT", 1, "DG009", "Quiet arrival", "aggressive", 2, Rational.One),
            };
            string w7;
            ReactionOrder.SelectNext(2, new List<string> { "OLD", "OUT" }, g7, cat, "eliminate",
                                     4, 9UL, v7, null, out w7);
            Check("law.r3_needs_round_and_window", false, w7.Contains("|R3:"));

            // LAW 8 - multi-push figure shows its HIGHEST class only: a guard
            // that is ALSO shot this round reads R2 (stacking R1+R3 would
            // imitate R2 and dissolve the class order - never sums).
            var f8 = ReactionLawVector();   // same vector: GUARD has the R2
            f8.Append("HeroActivationStart", 2, P("hero", "Chewbacca"));
            f8.Append("GroupDamage", 2, new Dictionary<string, object> {
                { "group", "GUARD" }, { "figure", 0L }, { "wheel", 1L }, { "health", 4L } });
            f8.Append("HeroActivated", 2, P("hero", "Chewbacca"));
            var v8 = WorldEventVector.Project(f8.Events, "law", f8.Hash());
            string w8;
            var pick8 = ReactionOrder.SelectNext(2, p1, g1, cat, "eliminate", 4, 42UL, v8, null, out w8);
            Check("law.multipush_top_class_pick", "GUARD", pick8);
            // Winner segment only (the runner-up may legitimately show R1).
            var winSeg = w8.Split(new[] { " ; vor " }, StringSplitOptions.None)[0];
            Check("law.multipush_shows_r2", true, winSeg.Contains("|R2:"));
            Check("law.multipush_no_r1_row", false, winSeg.Contains("|R1:"));

            // LAW 9 - Player-25-B (card t_4fd126ad, fixplan v2 B): the
            // closer-attributed windowless shot must wake the S2 Vergeltung
            // line THROUGH THE REAL VECTOR PATH (no synthetic view): the two
            // p25 fixtures are read back by name (never duplicated
            // literals), so one vector pins bug and rule together. The
            // closer names the shooter at S2 (ReactionHeroFor gate), S1
            // stays blind exactly like the R1 floor, and the discipline
            // vector (hit after the last activation) stays mute at every
            // rung - Tisch-Disziplin on the consumer side.
            // M14f (QA M2): the S2 expectation is NO LONGER hardcoded by case
            // name here. Each p25_* case carries its own optional field
            // "expect_react_s2" ('' = must stay silent, a name = that hero
            // drives the R1 push). Two silent-failure modes die: renaming the
            // prefix used to retire this law in silence (no check, no red) -
            // the count tripwire below fails at zero instead; and every new
            // firing p25_* case used to need another hardcoded exception -
            // it now just declares its expectation in the fixture. A p25_*
            // case WITHOUT the field fails loudly (never a silent '' default).
            int p25Cases = 0;
            foreach (var rawL9 in cases)
            {
                var cc = Json.AsDict(rawL9);
                if (!cc.ContainsKey("name")) continue;
                if (!Json.AsStr(cc["name"]).StartsWith("p25_", StringComparison.Ordinal)) continue;
                var c9 = Json.AsDict(cc);
                var n9 = Json.AsStr(c9["name"]);
                p25Cases++;
                if (!c9.ContainsKey("expect_react_s2"))
                {
                    Check(n9 + ".law.p25_case_declares_expect_react_s2", "field present", "absent");
                    continue;
                }
                var f9 = new WorldEventFeed("law");
                AppendFeedEvents(f9, c9["events"]);
                var v9 = WorldEventVector.Project(f9.Events, "law", f9.Hash());
                var key2 = OverlordFocus.ReactionHeroFor(v9, "ALPHA", "aggressive", 2) ?? "";
                var key1 = OverlordFocus.ReactionHeroFor(v9, "ALPHA", "aggressive", 1) ?? "";
                Check("law.p25_closer_key_s2." + n9, Json.AsStr(c9["expect_react_s2"]), key2);
                Check("law.p25_closer_key_s1_blind." + n9, "", key1);
            }
            // Vacuity tripwire (M14f): zero matching cases = the loop ran no
            // iteration and LAW-9 would be silently gone - loud RED instead.
            Check("law.p25_closer_cases_present", true, p25Cases >= 1);

            // LAW 10 - P59 Verwundeten-Sprung (T. 01.12., Player-44.log
            // DG016): a wounded striker with printed EV in the field's top
            // half rides class 4 ABOVE every reaction class - the waiting
            // R2 guard must not hog slot one while it gets hunted down.
            // Printed damage EV x2 figures (exact, DieExpectations): DG014
            // 29/6*2 = 58/6 field max; DG001 13/6*2 = 26/6, half gate
            // 2*26/6 = 52/6 < 58/6 -> NOT top half; DG009 16/6*2 = 32/6,
            // 2*32/6 = 64/6 >= 58/6 -> top half (but healthy: no jump).
            // Class 4 decides the pick seed-free (basis only orders the
            // runners-up).
            var fW = ReactionLawVector();   // GUARD holds the R2 (anchor)
            var vW = WorldEventVector.Project(fW.Events, "law", fW.Hash());
            var gW1 = new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG001", "Guard", "guard", 2, Rational.One),
                new GroupFacts("WOUND", 1, "DG014", "Wounded walker", "aggressive",
                               2, new Rational(1, 2)),
                new GroupFacts("FRESH", 2, "DG009", "Fresh field", "aggressive",
                               2, Rational.One),
            };
            var pW1 = new List<string> { "GUARD", "WOUND", "FRESH" };
            string wW1;
            var pickW1 = ReactionOrder.SelectNext(2, pW1, gW1, cat, "eliminate", 4, 42UL,
                                                  vW, null, out wW1);
            Check("law.p59_jump_over_guard_pick", "WOUND", pickW1);
            var segW1 = wW1.Split(new[] { " ; vor " }, StringSplitOptions.None)[0];
            Check("law.p59_jump_push_token", true, segW1.Contains("|WS:4"));

            // LAW 10b - the printed supporter NEVER jumps (T.: officers are
            // by far the weakest group). Same vector, supporter flag on the
            // wounded heavy card: the R2 guard keeps the head.
            var gW2 = new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG001", "Guard", "guard", 2, Rational.One),
                new GroupFacts("WOUND", 1, "DG014", "Wounded commander", "aggressive",
                               2, new Rational(1, 2), null, null, false, false, false, true),
                new GroupFacts("FRESH", 2, "DG009", "Fresh field", "aggressive",
                               2, Rational.One),
            };
            string wW2;
            var pickW2 = ReactionOrder.SelectNext(2, pW1, gW2, cat, "eliminate", 4, 42UL,
                                                  vW, null, out wW2);
            Check("law.p59_supporter_never_jumps", "GUARD", pickW2);
            Check("law.p59_supporter_no_ws_row", false, wW2.Contains("|WS:"));

            // LAW 10c (F4b, T. ruling 02.01.) - the SAME board under the
            // 5/2 factor FLIPS by design: the wounded DG001 guard (13/6
            // printed, 13/3 with two figures) now carries two-fifths of the
            // healthy DG014 pair (29/3): 5/2 x 13/3 = 65/6 >= 29/3 -> WS row.
            // This is the p54_low_ev_no_lift vector's twin flip, disclosed
            // with the ruling. The wound ALONE still lifts nothing - a
            // weak striker facing a stronger field stays silent (10c-2).
            var gW3 = new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG001", "Guard", "guard", 2, new Rational(1, 2)),
                new GroupFacts("FRESH", 1, "DG014", "Fresh walker", "aggressive",
                               2, Rational.One),
            };
            string wW3;
            ReactionOrder.SelectNext(2, new List<string> { "GUARD", "FRESH" }, gW3, cat,
                                     "eliminate", 4, 42UL, vW, null, out wW3);
            Check("law.p59_weak_wound_jumps_at_two_fifths", true, wW3.Contains("|WS:"));

            // LAW 10c-2 (F4b) - the new boundary from BELOW: DG001 x2 (13/3)
            // against a three-figure walker field (29/6 x 3 = 29/2):
            // 5/2 x 13/3 = 65/6 < 29/2 -> no WS row. "schlagstark" still
            // means strength AGAINST the field, now at two-fifths of the
            // field's strongest group instead of half of it.
            var gW3b = new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG001", "Guard", "guard", 2, new Rational(1, 2)),
                new GroupFacts("TRIO", 1, "DG014", "Walker trio", "aggressive",
                               3, Rational.One),
            };
            string wW3b;
            ReactionOrder.SelectNext(2, new List<string> { "GUARD", "TRIO" }, gW3b, cat,
                                     "eliminate", 4, 42UL, vW, null, out wW3b);
            Check("law.p59_weak_wound_still_silent_vs_strong_field", false, wW3b.Contains("|WS:"));

            // LAW 10d - inside class 4 the MOST wounded strikes first
            // (equal printed EV: the wound depth orders, seed-free).
            var gW4 = new List<GroupFacts>
            {
                new GroupFacts("NEARLY_DEAD", 0, "DG014", "Crashing walker", "aggressive",
                               2, new Rational(1, 4)),
                new GroupFacts("SCRATCHED", 1, "DG014", "Limping walker", "aggressive",
                               2, new Rational(3, 4)),
            };
            string wW4;
            var pickW4 = ReactionOrder.SelectNext(2, new List<string> { "NEARLY_DEAD", "SCRATCHED" },
                                                  gW4, cat, "eliminate", 4, 42UL, null, null, out wW4);
            Check("law.p59_wound_depth_orders_class4", "NEARLY_DEAD", pickW4);

            // LAW 10e - skill gate: S1 reads the basis only (honest
            // handicap, no push row); S2+ sees the jump.
            string wW5a, wW5b;
            ReactionOrder.SelectNext(2, pW1, gW1, cat, "eliminate", 1, 42UL, vW, null, out wW5a);
            Check("law.p59_s1_no_ws", false, wW5a.Contains("|WS:"));
            var pickW5b = ReactionOrder.SelectNext(2, pW1, gW1, cat, "eliminate", 2, 42UL,
                                                   vW, null, out wW5b);
            Check("law.p59_s2_jump_pick", "WOUND", pickW5b);
            Check("law.p59_s2_ws_row", true, wW5b.Contains("|WS:4"));

            // LAW 11 - the P54 Sterbefenster stays alive for the ONE class of
            // wounded strikers P59 keeps OUT of class 4: a dying printed
            // supporter (top-half EV, vitality <= 1/4) still lifts WITHIN
            // its class over a healthy same-class rival - here even with the
            // NEWER event seq (dying key sits before the seq line).
            // (Non-supporter dying groups are always class 4 by P59 - the
            // in-class branch only serves the supporter lane now.)
            var f11 = ReactionLawVector();   // SHOT already holds R1 (seq 6)
            f11.Append("HeroActivationStart", 2, P("hero", "Leia"));
            f11.Append("GroupDamage", 2, new Dictionary<string, object> {
                { "group", "OFFD" }, { "figure", 0L }, { "wheel", 1L }, { "health", 4L } });
            f11.Append("HeroActivated", 2, P("hero", "Leia"));  // OFFD: NEWER R1 seq
            var v11 = WorldEventVector.Project(f11.Events, "law", f11.Hash());
            var g11 = new List<GroupFacts>
            {
                new GroupFacts("OFFD", 0, "DG021", "Dying officer", "support",
                               1, new Rational(1, 4), null, null, false, false, false, true),
                new GroupFacts("SHOT", 1, "DG021", "Shooter", "aggressive", 2, Rational.One),
            };
            string w11;
            var pick11 = ReactionOrder.SelectNext(2, new List<string> { "OFFD", "SHOT" }, g11,
                                                  cat, "eliminate", 4, 42UL, v11, null, out w11);
            Check("law.p54_dying_supporter_in_class_lift", "OFFD", pick11);
            Check("law.p54_dying_supporter_no_ws", false, w11.Contains("|WS:"));

            // ============ P63 LAW (T. 01.12. GIO, Player-44.log r1) =========
            // "Die Sturmtruppen starten mit Halten ganz vorn, aber weit und
            //  breit ist kein Rebell in der Naehhe - ein verschenkter Zug."
            // Halten ohne nachweisbaren Helden in Reichweite fuehrt nie:
            // Klasse -1 hinter die Basis, pro Tastendruck frisch gelesen.
            // Board: S_TERM (critical, Terminal t-1) -d1- S_HALL -d2- S_OFF.
            var cat63 = Catalog();
            var crit63 = new List<string> { "S_TERM" };
            var edges63 = new List<string[]>
            {
                new[] { "S_TERM", "S_HALL", "d1" },
                new[] { "S_HALL", "S_OFF",  "d2" },
            };

            Func<Dictionary<string, string[]>, bool, SectionSpace> space63 =
                (seeds, heroMovesToOff) =>
            {
                var feed = new WorldEventFeed("p63");
                feed.Append("MissionStart", 1, new Dictionary<string, object> {
                    { "objective", "Hold the terminal." }, { "priorityTarget", "" },
                    { "roundLimit", -1L }, { "mission", "p63" } });
                feed.Append("Spawn", 1, new Dictionary<string, object> { { "group", "GUARD" }, { "size", 1L } });
                feed.Append("Spawn", 1, new Dictionary<string, object> { { "group", "SHOT" }, { "size", 1L } });
                feed.Append("HeroActivationStart", 1, P("hero", "Lokaku"));
                feed.Append("EntityInteract", 1, new Dictionary<string, object> {
                    { "section", "S_TERM" }, { "entity", "t-1" } });
                feed.Append("HeroActivated", 1, P("hero", "Lokaku"));
                if (heroMovesToOff)
                {
                    feed.Append("HeroActivationStart", 1, P("hero", "Lokaku"));
                    feed.Append("EntityInteract", 1, new Dictionary<string, object> {
                        { "section", "S_OFF" }, { "entity", "console-2" } });
                    feed.Append("HeroActivated", 1, P("hero", "Lokaku"));
                }
                return SectionSpace.Project(feed.Events, null, seeds, edges63,
                    new SectionOptions { Refine = true });
            };
            // --- (a) the playtest case reproduced: WACHZONE push, but the
            //     guard stands only PROBABLY in the hero's section (wide
            //     belief over S_TERM+S_HALL). Gate OFF = the old front ride
            //     (bit-identical law), gate ON = waits at the tail.
            var seedsWide = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "GUARD", new[] { "S_TERM", "S_HALL" } },
                { "SHOT",  new[] { "S_OFF" } },
            };
            var spA = space63(seedsWide, false);
            var feedA = new WorldEventFeed("p63a");   // same event rows as spA
            feedA.Append("MissionStart", 1, new Dictionary<string, object> {
                { "objective", "Hold the terminal." }, { "priorityTarget", "" },
                { "roundLimit", -1L }, { "mission", "p63" } });
            feedA.Append("Spawn", 1, new Dictionary<string, object> { { "group", "GUARD" }, { "size", 1L } });
            feedA.Append("Spawn", 1, new Dictionary<string, object> { { "group", "SHOT" }, { "size", 1L } });
            feedA.Append("HeroActivationStart", 1, P("hero", "Lokaku"));
            feedA.Append("EntityInteract", 1, new Dictionary<string, object> {
                { "section", "S_TERM" }, { "entity", "t-1" } });
            feedA.Append("HeroActivated", 1, P("hero", "Lokaku"));
            var viewA = WorldEventVector.Project(feedA.Events, "p63a", feedA.Hash());
            var gA = new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG001", "Guard", "guard", 1, Rational.One),
                new GroupFacts("SHOT", 1, "DG021", "Shooter", "aggressive", 1, Rational.One),
            };
            var pA = new List<string> { "GUARD", "SHOT" };
            string wA63Off, wA63On;
            var pickAOff = ReactionOrder.SelectNext(1, pA, gA, cat63, "eliminate", 4, 42UL,
                                                    viewA, null, out wA63Off, spA, crit63);
            var pickAOn = ReactionOrder.SelectNext(1, pA, gA, cat63, "eliminate", 4, 42UL,
                                                   viewA, null, out wA63On, spA, crit63, true);
            Check("law.p63_gate_off_leads_as_always", "GUARD", pickAOff);
            Check("law.p63_gate_off_line_untouched", true,
                  wA63Off.Contains("Wachzone") && !wA63Off.Contains("-1000"));
            Check("law.p63_wide_belief_waits", "SHOT", pickAOn);
            Check("law.p63_wait_account_shown", true, wA63On.Contains("|WZ:-1000|"));
            // second press (SHOT exhausted): the waiting guard leads the
            // rest and must SAY why - the reason line is only carried by
            // the winner, so the honest-EXPLAIN pin runs on the tail press.
            string wA63b;
            var pickA63b = ReactionOrder.SelectNext(1, new List<string> { "GUARD" }, gA, cat63,
                                                    "eliminate", 4, 42UL, viewA, null,
                                                    out wA63b, spA, crit63, true);
            Check("law.p63_wait_press_still_waits", "GUARD", pickA63b);
            Check("law.p63_wait_reason_honest", true,
                  wA63b.Contains("nicht in Reichweite: wartet"));

            // --- (b) the reach payoff: the SAME vector, but the belief is
            //     SHARP on the hero's own section (deploy seed = exactly
            //     S_TERM) -> InReach known true -> the push rides on.
            var seedsSharp = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "GUARD", new[] { "S_TERM" } },
                { "SHOT",  new[] { "S_OFF" } },
            };
            var spB = space63(seedsSharp, false);
            string wB63;
            var pickB = ReactionOrder.SelectNext(1, pA, gA, cat63, "eliminate", 4, 42UL,
                                                 viewA, null, out wB63, spB, crit63, true);
            Check("law.p63_sharp_at_hero_leads", "GUARD", pickB);
            Check("law.p63_sharp_no_wait_row", false, wB63.Contains("-1000"));

            // --- (c) the general hold lane: a guard with NO Wachzone fact
            //     at all (sharp belief in S_OFF, hero works S_TERM) burns
            //     its basis lead on nothing -> WR tail gate on, basis law
            //     untouched gate off.
            var seedsFar = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "GUARD", new[] { "S_OFF" } },
                { "SHOT",  new[] { "S_HALL" } },
            };
            var spC = space63(seedsFar, false);
            string wC63Off, wC63On;
            ReactionOrder.SelectNext(1, pA, gA, cat63, "eliminate", 4, 42UL,
                                     viewA, null, out wC63Off, spC, crit63);
            var pickC = ReactionOrder.SelectNext(1, pA, gA, cat63, "eliminate", 4, 42UL,
                                                 viewA, null, out wC63On, spC, crit63, true);
            Check("law.p63_far_guard_waits", "SHOT", pickC);
            Check("law.p63_far_wait_row", true, wC63On.Contains("|WR:-1000|"));
            string wC63b;
            var pickC63b = ReactionOrder.SelectNext(1, new List<string> { "GUARD" }, gA, cat63,
                                                    "eliminate", 4, 42UL, viewA, null,
                                                    out wC63b, spC, crit63, true);
            Check("law.p63_far_wait_press", "GUARD", pickC63b);
            Check("law.p63_far_wait_reason", true,
                  wC63b.Contains("kein Held in Reichweite: wartet"));
            Check("law.p63_far_gate_off_basis", false, wC63Off.Contains("-1000"));

            // --- (d) the hope pays out: hero WALKS to the guard's ground
            //     (fresh fact anchor S_OFF) -> the same vector promotes
            //     nothing, but the WR sink is gone: basis law again, the
            //     guard activates on its plain plan position.
            var spD = space63(seedsFar, true);
            string wD63;
            ReactionOrder.SelectNext(1, pA, gA, cat63, "eliminate", 4, 42UL,
                                     viewA, null, out wD63, spD, crit63, true);
            Check("law.p63_hero_arrives_no_wait", false, wD63.Contains("WR:-1000"));

            // --- (e) P59 stays king: a WOUNDED, strong guard (top-half EV,
            //     DG014) that would wait rides class 4 anyway - it has
            //     something to do before the queue hunts it down.
            var gE = new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG014", "Wounded guard", "guard",
                               2, new Rational(1, 2)),
                new GroupFacts("SHOT", 1, "DG021", "Shooter", "aggressive", 1, Rational.One),
            };
            string wE63;
            var pickE = ReactionOrder.SelectNext(1, pA, gE, cat63, "eliminate", 4, 42UL,
                                                 viewA, null, out wE63, spA, crit63, true);
            Check("law.p63_wounded_strong_overrides_wait", "GUARD", pickE);
            Check("law.p63_wounded_strong_ws_row", true, wE63.Contains("|WS:4"));
        }

        // ---- helpers ---------------------------------------------------------

        static void AppendFeedEvents(WorldEventFeed feed, object eventsObj)
        {
            foreach (var eraw in Json.AsList(eventsObj))
            {
                var e = Json.AsDict(eraw);
                var payload = e.ContainsKey("payload")
                    ? new Dictionary<string, object>(Json.AsDict(e["payload"]))
                    : new Dictionary<string, object>();
                feed.Append(Json.AsStr(e["kind"]), (int)Json.AsLong(e["round"]), payload);
            }
        }

        static List<GroupFacts> FactsFromJson(object groupsObj)
        {
            var outl = new List<GroupFacts>();
            var rows = Json.AsList(groupsObj);
            for (int gi = 0; gi < rows.Count; gi++)
            {
                var g = Json.AsDict(rows[gi]);
                int? arrived = g.ContainsKey("arrived_round") && !(g["arrived_round"] is null)
                    ? (int?)Json.AsLong(g["arrived_round"]) : null;
                outl.Add(new GroupFacts(
                    Json.AsStr(g["id"]),
                    (int)Json.AsLong(Json.Get(g, "index", (long)gi)),
                    Json.AsStr(g["card"]),
                    Json.AsStr(g["name"]),
                    Json.AsStr(Json.Get(g, "pattern", (object)"aggressive")),
                    (int)Json.AsLong(Json.Get(g, "n_alive", (long)1)),
                    Rational.Parse(Json.AsStr(Json.Get(g, "vitality", (object)"1"))),
                    zone: null, arrivedRound: arrived,
                    isHeavy: Json.AsLong(Json.Get(g, "heavy", (long)0)) == 1,
                    isSwarm: Json.AsLong(Json.Get(g, "swarm", (long)0)) == 1,
                    priorityOne: Json.AsLong(Json.Get(g, "priority_one", (long)0)) == 1,
                    supporter: Json.AsLong(Json.Get(g, "supporter", (long)0)) == 1,
                    // P78 (T. 19.12.): the two printed-chain facts ride the
                    // fixture as plain flags (the bridge lane reading itself
                    // is pinned by the CommsLaneGate; the CORE law keys on
                    // the facts). Absent = false = every pre-P78 case inert.
                    commsHolder: Json.AsLong(Json.Get(g, "comms_holder", (long)0)) == 1,
                    chainTarget: Json.AsLong(Json.Get(g, "chain_target", (long)0)) == 1));
            }
            return outl;
        }

        // Basis dict of a case: PlanRound over the KNOWN facts with the exact
        // round-seed formula - the same basis the overlay ranks on.
        static Dictionary<string, object> BasisDict(int round, List<GroupFacts> facts,
            Dictionary<string, DeploymentCard> catalog, string posture, int skill,
            ulong seed, string counter)
        {
            var prof = SkillProfile.For("S" + skill);
            var known = facts.Where(f => catalog.ContainsKey(f.CardId)).ToList();
            var sb = new StringBuilder();
            if (known.Count == 0)
                return new Dictionary<string, object> { { "order", new List<object>() }, { "miss", "" } };
            var plan = ReactionOrder.BasisPlan(round, known, catalog, posture, prof, seed, counter);
            var order = new List<object>();
            foreach (var id in plan.GroupIds()) order.Add(id);
            return new Dictionary<string, object> { { "order", order }, { "miss", plan.MissNote } };
        }

        static string FirstBasis(int round, List<GroupFacts> facts,
            Dictionary<string, DeploymentCard> catalog, string posture, int skill,
            ulong seed, string counter)
        {
            var prof = SkillProfile.For("S" + skill);
            var known = facts.Where(f => catalog.ContainsKey(f.CardId)).ToList();
            var plan = ReactionOrder.BasisPlan(round, known, catalog, posture, prof, seed, counter);
            return plan.Slots.Count > 0 ? plan.Slots[0].GroupId : "";
        }

        // LAW vector: round 2, an objective change inside Lokaku's OPEN
        // window (-> R2 event, anchor seq) and a LATER GroupDamage on SHOT
        // inside Han's window (-> R1, newer seq). GUARD (pattern guard) gets
        // the older-event R2; class must still dominate.
        static WorldEventFeed ReactionLawVector()
        {
            var f = new WorldEventFeed("law");
            f.Append("MissionStart", 1, new Dictionary<string, object> {
                { "objective", "Reach the terminal." }, { "priorityTarget", "" },
                { "roundLimit", -1L }, { "mission", "law" } });
            f.Append("Spawn", 1, new Dictionary<string, object> { { "group", "GUARD" }, { "size", 2L } });
            f.Append("Spawn", 1, new Dictionary<string, object> { { "group", "SHOT" }, { "size", 2L } });
            f.Append("Spawn", 1, new Dictionary<string, object> { { "group", "OTHER" }, { "size", 2L } });
            f.Append("HeroActivationStart", 2, P("hero", "Lokaku"));
            f.Append("ObjectiveChange", 2, new Dictionary<string, object> {
                { "objective", "Secure the canteen." } });
            f.Append("HeroActivated", 2, P("hero", "Lokaku"));
            f.Append("HeroActivationStart", 2, P("hero", "Han"));
            f.Append("GroupDamage", 2, new Dictionary<string, object> {
                { "group", "SHOT" }, { "figure", 0L }, { "wheel", 1L }, { "health", 4L } });
            f.Append("HeroActivated", 2, P("hero", "Han"));
            return f;
        }

        static List<GroupFacts> ReactionLawGroups()
        {
            return new List<GroupFacts>
            {
                new GroupFacts("GUARD", 0, "DG001", "Guard", "guard", 2, Rational.One),
                new GroupFacts("SHOT", 1, "DG021", "Shooter", "aggressive", 2, Rational.One),
                new GroupFacts("OTHER", 2, "DG009", "Other", "support", 2, Rational.One),
            };
        }
    }
}
