// M13u section (variant c, T. 01.11.): the per-group doctrine dice on
// the SHIPPED tactical_pattern_weights.json. Authored invariants only -
// row sums, defend-modifier arithmetic (hand-computed expect blocks in the
// fixture), full shipped-roster coverage (enemies.json + villains.json -
// the same files the game loads), printed-law filter, per-round draw
// determinism + replay, reachability of every weighted pattern, the
// authored monotone law "defend raises the guard/blocker share" and the
// no-asset fallback (empty table = legacy branch authoritative).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static ulong TestSeed(int i) { return PatternWeightsTwinSeedBase + (ulong)i * 0x9E3779B97F4A7C15UL; }
        static readonly ulong PatternWeightsTwinSeedBase =
            0x0123456789ABCDEFUL;

        static List<Dictionary<string, object>> ShippedCardRecords()
        {
            var all = new List<Dictionary<string, object>>();
            foreach (var f in new[] { "enemies.json", "villains.json" })
            {
                // CardData dir, same trailing-comma strip as SectionsPersonas.
                var txt = System.Text.RegularExpressions.Regex.Replace(
                    File.ReadAllText(Path.Combine(LanguagesDir(), "..",
                                                 "CardData", f)),
                    @",\s*([}\]])", "$1");
                foreach (var raw in Json.AsList(Json.Parse(txt)))
                {
                    var d = raw as Dictionary<string, object>;
                    if (d != null) all.Add(d);
                }
            }
            return all;
        }

        static void SecPatternWeights()
        {
            var v = LoadJson("pattern_weights.json");
            PatternWeights.PrimeDoc(Json.AsDict(LoadLangJson("En", "tactical_pattern_weights.json")));
            var t = PatternWeights.Load();
            if (!t.IsActive) throw new InvalidOperationException("pattern-weight asset empty");

            Check("row_count", Json.AsLong(v["row_count"]), (long)t.Rows.Count);

            // ------------------------------------------------- modifier row
            var dm = t.PostureMods["defend"];
            foreach (var kv in Json.AsDict(v["posture_mod_defend"]))
                Check("defend_mod[" + kv.Key + "]", Json.AsLong(kv.Value), (long)dm[kv.Key]);

            // ------------------------------------- effective distributions
            foreach (var raw in Json.AsList(v["effective_cases"]))
            {
                var c = Json.AsDict(raw);
                var id = Json.AsStr(c["id"]);
                var rec = ShippedCardRecords().First(r => Json.AsStr(r["id"]) == id);
                var dist = t.Effective(t.WeightsFor(id, Json.AsStr(rec["name"])),
                                       Json.AsStr(c["posture"]));
                var want = new SortedDictionary<string, long>();
                foreach (var kv in Json.AsDict(c["expect"])) want[kv.Key] = Json.AsLong(kv.Value);
                var got = new SortedDictionary<string, long>();
                foreach (var kv in dist) got[kv.Key] = kv.Value;
                Check("effective[" + id + "|" + Json.AsStr(c["posture"]) + "]",
                      string.Join(",", want.Select(kv => kv.Key + ":" + kv.Value)),
                      string.Join(",", got.Select(kv => kv.Key + ":" + kv.Value)));
            }

            // ---------------------------------------- row hygiene + sums
            for (int i = 0; i < t.Rows.Count; i++)
            {
                var r = t.Rows[i];
                Check("row[" + i + "].sum", 100L, r.Weights.Values.Sum(x => (long)x));
                foreach (var k in r.Weights.Keys)
                    Check("row[" + i + "].pattern[" + k + "]", true, Patterns.IsPattern(k));
            }
            Check("eweb_guard_only", "guard:100",
                  string.Join(",", new SortedDictionary<string, int>(t.Rows[0].Weights)
                      .Select(kv => kv.Key + ":" + kv.Value)));

            // ------------------------------------------------- full coverage
            var cards = ShippedCardRecords();
            Check("shipped_roster_size", 89L, (long)cards.Count);
            foreach (var rec in cards)
            {
                var id = Json.AsStr(rec["id"]);
                var dist = t.WeightsFor(id, Json.AsStr(rec["name"]));
                Check("covers[" + id + "]", true, dist != null && dist.Count > 0);
            }

            // --------------------------------- printed-law filter (massive)
            var big = t.Effective(t.WeightsFor("DG001", "Stormtrooper"), "hunt");
            big.Remove("aggressive");
            big["hunter"] = 30;
            var filt = PatternWeightTable.FilterIllegal(big, true);
            Check("massive_filter_drops_hunter", false, filt.ContainsKey("hunter"));

            // ---------------------- LAGE rows (CONCEPT_panel_klartext_v2 §2)
            // P98 (card t_da6c3cc9, T. clarify ruling 29.12.): 12 -> 15 -
            // the three suspect_* rows (unresolved multi-entry deploy
            // candidates pay the dosiert 40%-belief-line row) join the
            // shelf. Disclosed canon line move: the weight-asset diff is
            // exactly those three rows, every pre-existing LAGE row byte-
            // identical, every consumer vector unchanged.
            Check("lage_key_count", 15L, (long)t.LageMods.Count);
            foreach (var lk in new[] { "stall_end", "protect_end", "eliminate_end",
                "favor_eliminate", "favor_stall", "favor_protect",
                "against_eliminate", "against_stall", "against_protect",
                "goal_eliminate", "goal_stall", "goal_protect" })
                Check("lage_row[" + lk + "]", true, t.LageRow(lk) != null);
            Check("lage_unknown_key_null", null, (object)t.LageRow("no_such_key"));
            Check("lage_null_law_empty_table", null,
                  (object)new PatternWeightTable().LageRow("stall_end"));
            var ld = t.Effective(new Dictionary<string, int> {
                { "aggressive", 55 }, { "hunter", 25 },
                { "blocker", 10 }, { "guard", 10 } }, t.LageRow("stall_end"));
            Check("lage_stall_end_math",
                  "aggressive:45,blocker:20,guard:20,hunter:15",
                  string.Join(",", new SortedDictionary<string, int>(ld)
                      .Select(kv => kv.Key + ":" + kv.Value)));
            foreach (var kv in t.LageMods)
                foreach (var pk in kv.Value.Keys)
                    Check("lage_pattern[" + kv.Key + "|" + pk + "]",
                          true, Patterns.IsPattern(pk));

            // --------------------------------- determinism + replay (round)
            foreach (var rec in cards)
            {
                var id = Json.AsStr(rec["id"]);
                var dist = t.Effective(t.WeightsFor(id, Json.AsStr(rec["name"])), "hunt");
                for (int round = 1; round <= 3; round++)
                {
                    int draw;
                    var a = t.Roll(dist, TestSeed(7), round, id, out draw);
                    var b = t.Roll(dist, TestSeed(7), round, id, out draw);
                    Check("replay[" + id + "|r" + round + "]", a, b);
                    Check("legal[" + id + "|r" + round + "]", true, Patterns.IsPattern(a));
                }
            }

            // --------------------------------------------------- reachable
            foreach (var raw in Json.AsList(v["reach_cases"]))
            {
                var c = Json.AsDict(raw);
                var id = Json.AsStr(c["id"]);
                var posture = Json.AsStr(c["posture"]);
                var rec2 = ShippedCardRecords().First(r => Json.AsStr(r["id"]) == id);
                var dist = t.Effective(t.WeightsFor(id, Json.AsStr(rec2["name"])), posture);
                var seen = new HashSet<string>();
                for (int i = 0; i < 4000; i++)
                {
                    int draw;
                    seen.Add(t.Roll(dist, TestSeed(i), (i % 13) + 1, id, out draw));
                }
                foreach (var praw in Json.AsList(c["patterns"]))
                    Check("reachable[" + id + "|" + posture + "|" + Json.AsStr(praw) + "]",
                          true, seen.Contains(Json.AsStr(praw)));
            }

            // ------------- monotone law: defend RAISES the hold share (DM)
            var trooper = ShippedCardRecords().First(r => Json.AsStr(r["id"]) == "DG001");
            var dHunt = t.Effective(t.WeightsFor("DG001", Json.AsStr(trooper["name"])), "hunt");
            var dDef = t.Effective(t.WeightsFor("DG001", Json.AsStr(trooper["name"])), "defend");
            int holdHunt = 0, holdDef = 0;
            for (int i = 0; i < 4000; i++)
            {
                int draw;
                var ph = t.Roll(dHunt, TestSeed(i), (i % 13) + 1, "DG001", out draw);
                if (ph == "guard" || ph == "blocker") holdHunt++;
                var pd = t.Roll(dDef, TestSeed(i), (i % 13) + 1, "DG001", out draw);
                if (pd == "guard" || pd == "blocker") holdDef++;
            }
            Check("defend_hold_share_rises", true, holdDef > holdHunt);

            // ------------ M6s-B8 role anchor (Player-19 Ivan Talos, Go 03.11.)
            // A mission-custom figure (id = mission GUID, DE name) is no
            // pool card. Its thumbnail role id (DG006) resolves the authored
            // officer row; the role drives pattern weights ONLY.
            var ivanGuid = "bcd900bf-d4f2-491c-810b-94f4f66ac5b3";
            var officerRow = t.WeightsFor("DG006", "");
            Check("role_officer_row_hit", true, officerRow != null);
            var viaRole = t.WeightsFor(ivanGuid, "Ivan Talos", "DG006");
            Check("role_row_equals_pool_row", true,
                  viaRole != null && officerRow != null &&
                  string.Join(",", officerRow.OrderBy(kv => kv.Key).Select(kv => kv.Key + ":" + kv.Value))
                  == string.Join(",", viaRole.OrderBy(kv => kv.Key).Select(kv => kv.Key + ":" + kv.Value)));
            // role miss = no verdict: the card's own id/name lookup still
            // runs, row-for-row the old behavior (fresh copies -> compare
            // CONTENT, never dictionary references).
            var aMiss = t.WeightsFor(ivanGuid, "Ivan Talos", "DG999");
            var bOld = t.WeightsFor(ivanGuid, "Ivan Talos");
            Check("role_miss_falls_through", true,
                  (aMiss == null && bOld == null) ||
                  (aMiss != null && bOld != null &&
                   string.Join(",", aMiss.OrderBy(kv => kv.Key).Select(kv => kv.Key + ":" + kv.Value))
                   == string.Join(",", bOld.OrderBy(kv => kv.Key).Select(kv => kv.Key + ":" + kv.Value))));
            // empty role = exact old path (pool cards unaffected).
            Check("role_empty_identical", true,
                  t.WeightsFor("DG001", "Stormtrooper", "") != null &&
                  t.WeightsFor("DG001", "Stormtrooper", "").Count == t.WeightsFor("DG001", "Stormtrooper").Count);
            // without the role the custom card must NOT magically wear the
            // officer row (nameMatch on an ids row stays a miss - id verdict).
            var roleless = t.WeightsFor(ivanGuid, "Ivan Talos");
            Check("roleless_not_the_officer_row", true,
                  roleless == null || !roleless.TryGetValue("guard", out var gRoleless) ||
                  gRoleless != officerRow["guard"]);

            // ---------------- P62 skill modifiers (T. 01.12., Player-44) ----
            // The asset's carrier rows: diala05 ("Kunst der Bewegung" - walk
            // through figures for free) drosselt the blocker draw by 20.
            // Intake gate + arithmetic + soft law + determinism sweep.
            Dictionary<string, int> sm;
            Check("p62_shipped_diala05_row", true, t.SkillMods.TryGetValue("diala05", out sm));
            Check("p62_shipped_diala05_blocker", -20L, (long)sm["blocker"]);
            Check("p62_shipped_row_count", 3L, (long)t.SkillMods.Count); // P64 added fenn rows
            Check("p62_no_junk_pattern_keys", true,
                  t.SkillMods.Values.All(d => d.Keys.All(Patterns.IsPattern)));
            // Arithmetic: additive, clamp at 0, zero rows dropped, no key
            // invented, the INPUT dictionary never mutated (copy law).
            var baseDist = new Dictionary<string, int>
                { { "blocker", 50 }, { "aggressive", 20 }, { "guard", 30 } };
            var shifted = t.Effective(baseDist, sm);
            Check("p62_arith_blocker", 30L, shifted["blocker"]);
            Check("p62_arith_untouched_a", 20L, shifted["aggressive"]);
            Check("p62_arith_untouched_g", 30L, shifted["guard"]);
            Check("p62_arith_no_new_key", 3L, shifted.Count);
            Check("p62_arith_base_untouched", 50L, baseDist["blocker"]);
            // Softness: blocker 10 + (-20) drops the ROW; the remaining
            // weights stay > 0 - a carrier never deletes a whole roster's
            // option space, only thins the drawn row.
            var thin = new Dictionary<string, int> { { "blocker", 10 }, { "hunter", 90 } };
            var clamped = t.Effective(thin, sm);
            Check("p62_clamp_row_dropped", false, clamped.ContainsKey("blocker"));
            Check("p62_clamp_rest_alive", 90L, clamped.Sum(kv => kv.Value));
            // Null-Law: null and empty mods hand back an untouched copy.
            Func<Dictionary<string, int>, string> flat =
                d => string.Join(",", d.OrderBy(kv => kv.Key).Select(kv => kv.Key + ":" + kv.Value));
            Check("p62_null_mods_copy", flat(baseDist),
                  flat(t.Effective(baseDist, (System.Collections.Generic.IDictionary<string, int>)null)));
            Check("p62_empty_mods_copy", flat(baseDist),
                  flat(t.Effective(baseDist, new Dictionary<string, int>())));
            // Determinism sweep: with and without the mod shift the SAME
            // seed must reproduce the SAME pattern (the shift is part of the
            // input, never a second dice).
            var sweep = new Dictionary<string, int>
                { { "blocker", 20 }, { "aggressive", 30 }, { "guard", 50 } };
            int flipped = 0, blockerDraws = 0, blockerDrawsMod = 0;
            for (int i = 0; i < 64; i++)
            {
                ulong seed = TestSeed(i);
                int d1, d2;
                var patNo = t.Roll(sweep, seed, 1, "P62SWEEP", out d1);
                var patMod = t.Roll(t.Effective(sweep, sm), seed, 1, "P62SWEEP", out d2);
                if (patNo == "blocker") blockerDraws++;
                if (patMod == "blocker") blockerDrawsMod++;
                if (patNo != "blocker" && patNo != null && patNo == patMod) { }
                // a seed that drew blocker WITHOUT the carrier must not draw
                // blocker WITH it (the row is gone in this sweep: 10-20 <= 0)
                if (patNo == "blocker")
                    Check("p62_sweep_row_gone[" + i + "]", false, patMod == "blocker");
                // determinism: replay the exact same input, same verdict
                int d3;
                Check("p62_sweep_replay[" + i + "]", patMod,
                      t.Roll(t.Effective(sweep, sm), seed, 1, "P62SWEEP", out d3));
            }
            Check("p62_sweep_mod_never_blocker", 0L, blockerDrawsMod);
            Check("p62_sweep_blocker_existed_before", true, blockerDraws > 0);

            // ------------------- P64 splash law: Fenn's blast cards (T. 02.12.)
            // T.'s card table: fenn07 "Elitesoldat der Rebellion" raises the
            // blast's Explosion 1 -> 2, fenn05 "Unterstützungsfeuer" adds
            // extra damage/stun to support fire. Blocker doctrine means the
            // troop STANDS CLUSTERED - against that Fenn every attack splashes
            // the whole squad: two attacks x area damage 3 can wipe up to 6
            // life in one round. "Das muss beachtet werden bei der Wahl von
            // Blockierer" - so the shelf thins the blocker line hard while
            // the carrier field is deployed and undefeated (same intake,
            // same arithmetic, same soft law as diala05 - no code at all).
            Dictionary<string, int> f7, f5;
            Check("p64_shipped_fenn07_row", true, t.SkillMods.TryGetValue("fenn07", out f7));
            Check("p64_shipped_fenn07_blocker", -40L, (long)f7["blocker"]);
            Check("p64_shipped_fenn05_row", true, t.SkillMods.TryGetValue("fenn05", out f5));
            Check("p64_shipped_fenn05_blocker", -30L, (long)f5["blocker"]);
            // The beast roster is the blocker-max card of the ship (Wampa/
            // Rancor row, DG017: blocker 48). ONE blast card already cuts it
            // to a stub, BOTH cards take the clustered role out of the draw.
            var wampa = t.WeightsFor("DG017", "");
            Check("p64_wampa_shipped_blocker", 48L, (long)wampa["blocker"]);
            var wampaOne = t.Effective(wampa, f7);
            Check("p64_wampa_fenn07_stub", 8L, (long)wampaOne["blocker"]);
            var both = new Dictionary<string, int> { { "blocker", -70 } };
            var wampaBoth = t.Effective(wampa, both);
            Check("p64_wampa_both_dropped", false, wampaBoth.ContainsKey("blocker"));
            Check("p64_wampa_rest_alive", true,
                  wampaBoth.Sum(kv => kv.Value) > 0 && wampaBoth.ContainsKey("guard"));
            // The everyday roster (default last row, blocker 10): the blast
            // upgrade alone already ends the clustered draw.
            var troop = new Dictionary<string, int>
                { { "aggressive", 55 }, { "hunter", 10 }, { "guard", 25 }, { "blocker", 10 } };
            var troopOne = t.Effective(troop, f7);
            Check("p64_default_fenn07_dropped", false, troopOne.ContainsKey("blocker"));
            Check("p64_default_fenn05_also_dropped", false,
                  t.Effective(troop, f5).ContainsKey("blocker"));
            // Determinism: the shifted beast draw replays identically per
            // seed and never lands on blocker while both cards are live.
            int bBoth = 0;
            for (int i = 0; i < 64; i++)
            {
                ulong seed = TestSeed(i);
                int d1, d2;
                var pat = t.Roll(t.Effective(wampa, both), seed, 1, "P64SWEEP", out d1);
                if (pat == "blocker") bBoth++;
                Check("p64_sweep_replay[" + i + "]", pat,
                      t.Roll(t.Effective(wampa, both), seed, 1, "P64SWEEP", out d2));
            }
            Check("p64_sweep_never_blocker", 0L, bBoth);

            // --------- P64b Massive exemption (T. 02.12.: "Gewaltige Figuren
            // können dennoch blockieren, da der Flächenschaden von Fenn bei
            // denen ja keine Auswirkung hat"). Printed Massive ignores area
            // damage - a Massive base may lawfully keep blocking the lane
            // against the splash hero. The shelf carries the exception as
            // the reserved $massiveExempt flag on the fenn rows; the loader
            // lifts it into SkillModsNoMassive (never into the int rows),
            // and the bridge hands Massive groups the flag-free aggregate.
            Check("p64b_fenn07_massive_exempt", true, t.SkillModsNoMassive.Contains("fenn07"));
            Check("p64b_fenn05_massive_exempt", true, t.SkillModsNoMassive.Contains("fenn05"));
            // diala05 is NOT splash - a Massive body is no wall against a
            // figure that walks through figures, so that row keeps applying
            // to Massive groups too.
            Check("p64b_diala05_still_applies", false, t.SkillModsNoMassive.Contains("diala05"));
            // The flag never leaks into the int rows (the p62 junk filter
            // above already drops it; pinned here for the shipped fenn row).
            Check("p64b_row_keys_clean", true,
                  t.SkillMods["fenn07"].Keys.All(Patterns.IsPattern));
            // The law on the real roster: the beast base (DG017 Wampa row)
            // under the MASSIVE aggregate (fenn cards only -> nothing left
            // after dropping the flagged rows) keeps its untouched blocker
            // 48, while the everyday troop under the full aggregate has
            // blocker gone (pinned above).
            Func<Dictionary<string, int>, string> flatP64 =
                d => string.Join(",", d.OrderBy(kv => kv.Key).Select(kv => kv.Key + ":" + kv.Value));
            var fennOnlyMassiveMods = new Dictionary<string, int>();
            foreach (var sid in new[] { "fenn05", "fenn07" })
                if (!t.SkillModsNoMassive.Contains(sid))
                    foreach (var kv in t.SkillMods[sid])
                    {
                        int curM; fennOnlyMassiveMods.TryGetValue(kv.Key, out curM);
                        fennOnlyMassiveMods[kv.Key] = curM + kv.Value;
                    }
            Check("p64b_massive_agg_empty_for_fenn", 0L, (long)fennOnlyMassiveMods.Count);
            var wampaMassive = t.Effective(wampa, fennOnlyMassiveMods);
            Check("p64b_wampa_massive_untouched", flatP64(wampa), flatP64(wampaMassive));
            // Mixed round (diala + both fenn cards): the MASSIVE aggregate
            // keeps exactly the diala05 line (blocker -20 -> beast 48 to 28),
            // the non-massive aggregate pays all three (-90 -> blocker gone).
            var mixedMassive = new Dictionary<string, int>();
            var mixedAll = new Dictionary<string, int>();
            foreach (var sid in new[] { "diala05", "fenn05", "fenn07" })
                foreach (var kv in t.SkillMods[sid])
                {
                    int curA; mixedAll.TryGetValue(kv.Key, out curA);
                    mixedAll[kv.Key] = curA + kv.Value;
                    if (!t.SkillModsNoMassive.Contains(sid))
                    {
                        int curM; mixedMassive.TryGetValue(kv.Key, out curM);
                        mixedMassive[kv.Key] = curM + kv.Value;
                    }
                }
            Check("p64b_mixed_massive_stub", 28L, (long)t.Effective(wampa, mixedMassive)["blocker"]);
            Check("p64b_mixed_normal_gone", false, t.Effective(wampa, mixedAll).ContainsKey("blocker"));

            // ------------------ P65 loadout combos: Unterlauf HH-4 (T. 02.12.:
            // "bei Fenn ist auch die Ausrüstung Unterlauf zu beachten, da sich
            // so sein AoE akkumuliert"). item124 is GENERIC gear - inert on a
            // hero without an explosion source; the combo row pairs the
            // printed hero id (H2) with the carried item id so the penalty
            // fires only where the printed sheet makes it bite. Fenn +
            // Unterlauf reaches fenn07's killer threshold (Explosion 2) -
            // same price, same $massiveExempt honour.
            Check("p65_combo_shipped", 1L, (long)t.LoadoutCombos.Count);
            var combo = t.LoadoutCombos[0];
            Check("p65_combo_hero", "H2", combo.Hero);
            Check("p65_combo_requires", "item124",
                  string.Join(",", combo.Requires));
            Check("p65_combo_blocker", -40L, (long)combo.Mods["blocker"]);
            Check("p65_combo_massive_exempt", true, combo.MassiveExempt);
            // The predicate: fires ONLY for the printed hero carrying the
            // printed gear - the same item on any other hero stays inert.
            var firedFenn = t.CombosFiredFor("H2", new List<string> { "item124" }, null);
            Check("p65_fires_fenn_with_item", 1L, (long)firedFenn.Count);
            Check("p65_inert_fenn_without", 0L,
                  (long)t.CombosFiredFor("H2", new List<string>(), null).Count);
            Check("p65_inert_other_hero_with_item", 0L,
                  (long)t.CombosFiredFor("H1", new List<string> { "item124" }, null).Count);
            Check("p65_inert_wrong_item", 0L,
                  (long)t.CombosFiredFor("H2", new List<string> { "item101" }, null).Count);
            Check("p65_inert_no_hero", 0L,
                  (long)t.CombosFiredFor(null, new List<string> { "item124" }, null).Count);
            // Multi-channel requires (synthetic row): ALL listed ids must sit
            // on the SAME hero, item AND skill channels count.
            var synth = new PatternWeightTable();
            synth.LoadoutCombos.Add(new PatternWeightTable.HeroComboMod
            {
                Hero = "H9",
                Requires = new List<string> { "skillZ", "itemQ" },
                Mods = new Dictionary<string, int> { { "blocker", -5 } },
            });
            Check("p65_synth_fires_both_channels", 1L,
                  (long)synth.CombosFiredFor("H9", new List<string> { "itemQ" },
                                            new List<string> { "skillZ" }).Count);
            Check("p65_synth_needs_every_id", 0L,
                  (long)synth.CombosFiredFor("H9", new List<string> { "itemQ" }, null).Count);
            // ------------------ P69b numeric blast channel (T. ruling 05.12.,
            // Player-19 Bespin r4): the killer blast must live in ONE hero -
            // the combo row now carries explosion=2 in the PRINTED unit
            // (effekte/explosion). ExplosionsWertMax reads it per hero as a
            // MAX with the printed value (a combo raises the hero's blast,
            // never adds a second one); the cluster gate's threshold constant
            // sits on the SAME number the P64/P65 lanes already price.
            Check("p69_combo_explosion_shipped", 2L, (long)combo.Explosion);
            var fennCard = HeroCards.For("Fenn Signis");
            Check("p69_fenn_card", true, fennCard != null);
            // printed base alone = 1: BELOW the killer level (base stays un-
            // penalised - the P64/P65 law re-confirmed as a number).
            Check("p69_fenn_printed_only", 1L,
                  (long)HeroCards.ExplosionsWertMax(fennCard, null, null));
            // fenn07 upgrade lane over the pin ids reaches exactly 2.
            Check("p69_fenn_upgrade_lane", 2L,
                  (long)HeroCards.ExplosionsWertMax(
                      fennCard, new List<string> { "fenn07" }, null));
            // the Unterlauf combo channel reaches exactly 2 (the fired rows
            // from the shipped predicate).
            Check("p69_fenn_combo_channel", 2L,
                  (long)HeroCards.ExplosionsWertMax(fennCard, null, firedFenn));
            // MAX law, never a sum: upgrade AND combo together stay at 2 -
            // one hero, one blast, one area attack.
            Check("p69_fenn_max_never_sum", 2L,
                  (long)HeroCards.ExplosionsWertMax(
                      fennCard, new List<string> { "fenn07" }, firedFenn));
            // Null-Law half: NO card AND no fired combo = 0 (gate inert).
            Check("p69_no_card_no_blast", 0L,
                  (long)HeroCards.ExplosionsWertMax(null, null, null));
            // A FIRED combo is itself a full printed claim: even without a
            // curated card row the loadout knowledge stands (the loader
            // only ever fires rows authored for that hero id) - facts that
            // EXIST count, the gate errs toward spreading out.
            Check("p69_combo_claim_without_card", 2L,
                  (long)HeroCards.ExplosionsWertMax(null, null, firedFenn));
            Check("p69_cluster_minimum", 2L, (long)HeroCards.ExplosionClusterMinimum);
            // P69b predicate half: an explosion-ONLY combo row (no pattern
            // mods at all) still FIRES - the numeric channel is a full claim.
            var synthExp = new PatternWeightTable();
            synthExp.LoadoutCombos.Add(new PatternWeightTable.HeroComboMod
            {
                Hero = "H9",
                Requires = new List<string> { "itemQ" },
                Explosion = 3,
            });
            Check("p69_explosion_only_fires", 1L,
                  (long)synthExp.CombosFiredFor("H9", new List<string> { "itemQ" }, null).Count);
            Check("p69_explosion_only_inert_other", 0L,
                  (long)synthExp.CombosFiredFor("H1", new List<string> { "itemQ" }, null).Count);
            // Aggregate arithmetic on the real rows: Fenn WITH Unterlauf but
            // no skill card pays -40 (beast 48->8, default row gone);
            // Massive sees nothing (both contributors flagged). Fenn card +
            // gear accumulates to -80 - the whole clustered roster drowns.
            var gearAll = new Dictionary<string, int> { { "blocker", combo.Mods["blocker"] } };
            Check("p65_gear_only_wampa_stub", 8L, (long)t.Effective(wampa, gearAll)["blocker"]);
            Check("p65_gear_only_default_gone", false,
                  t.Effective(troop, gearAll).ContainsKey("blocker"));
            var gearMassive = new Dictionary<string, int>();   // combo flagged -> nothing for Massive
            Check("p65_gear_massive_untouched", flatP64(wampa), flatP64(t.Effective(wampa, gearMassive)));
            var gearPlusCard = new Dictionary<string, int>
                { { "blocker", combo.Mods["blocker"] + f7["blocker"] } };
            Check("p65_accumulated_beast_gone", false,
                  t.Effective(wampa, gearPlusCard).ContainsKey("blocker"));

            // --------------------------------------- no-asset fallback law
            PatternWeights.PrimeDoc(null);
            var empty = PatternWeights.Load();
            Check("fallback_inactive", false, empty.IsActive);
            Check("fallback_no_row", false,
                  empty.WeightsFor("DG001", "Stormtrooper") != null);
            // restore the shipped doc for any later consumer
            PatternWeights.PrimeDoc(Json.AsDict(LoadLangJson("En", "tactical_pattern_weights.json")));
        }
    }
}
