// WOUNDED-FOCUS FIX live gate (T. 03.11, Lockvogel-Analyse; RE-scoped by
// P88, T. rulings 27./28.12.): the anti-magnet laws against a wounded
// decoy hero, re-based on the new Zielwert law:
//   A) DeriveCounter - the mission's own text decides the end-condition law
//      (untouched by P88).
//   B) woundAll counter -> healthy-first slot (order law untouched); the
//      wound ECONOMY now halves there too - the old "no wound economy" was
//      the absence of the retired x2, the new W = 1/2 applies uniformly.
//   C) the old ERLEDBAR killable-gated x2 is DEAD (P88 B1): a wounded hero
//      halves his rank value (W = 1/2 inside W x F x (B + Zuschlaege)) and
//      NO attacker EV can buy him the lead - the anti-magnet purpose is now
//      served by the halving itself, stronger than the old gate ever did.
// The old "blanket x2 canon must not move" law is superseded by T.'s
// ruling; these pins record the new direction, hand-derived below.
using System;
using System.Collections.Generic;
using System.Linq;
using TacticalAI.Core;

public static class WoundFocusGate
{
    static int fails = 0;
    static void Eq(object expected, object actual, string what)
    {
        bool ok = Equals(expected, actual);
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what +
                          " | expected=" + expected + " actual=" + actual);
        if (!ok) { fails++; Environment.ExitCode = 1; }
    }

    // printed EVs this gate reasons with (accuracy-gated EliminateEv, probed
    // against the real model): Green 2/3, Blue 5/6 (a lone unaccurised Red
    // lands at EV 0 - hit-gating law, not a bug). P88: the cards carry the
    // printed healthy health 12 (typical roster value) and NO defense pool,
    // so every row reads the same hardness F = (40/3)/12 = 10/9 and the
    // only moving parts left are W and the threat itself.
    static HeroCard Card(string attackLetters, int woundedBar)
    {
        return new HeroCard
        {
            Name = "card", BasisAngriffswuerfel = attackLetters,
            VerwundetesGesundheit = woundedBar, Reichweite = 1,
            GesUnderhalt = 12,
        };
    }

    static List<FocusPick> Rank(HeroCard baitCard, bool baitWounded,
                                string counter, Rational? attackerEv)
    {
        var cands = new List<FocusCandidate>
        {
            new FocusCandidate { HeroId = "Bait",   SquadRow = 0, Profile = null,
                                 Card = baitCard, Wounded = baitWounded },
            new FocusCandidate { HeroId = "Healthy", SquadRow = 1, Profile = null,
                                 Card = Card("B", 3), Wounded = false },
        };
        // bait = GREEN (threat 2/3), healthy = BLUE (threat 5/6): both rows
        // carry the same printed hardness (F = 10/9), so the healthy threat
        // leads the healthy bait on plain threat (2/3 < 5/6) and a wounded
        // bait shrinks further (x 1/2). Under P88 NO case in this file can
        // put the wounded bait first - every pin below is the new direction.
        return OverlordFocus.Rank(cands, "eliminate", counter, null, 0, null, attackerEv);
    }

    public static void Run()
    {
        Console.WriteLine("-- WoundFocusGate --");

        // ------------------------------------------------ A) DeriveCounter
        Eq("woundAll", WorldEventVector.DeriveCounter(
            "Mission complete when all rebel heroes are killed. The mission "
            + "fails if all heroes become wounded or incapacitated."),
            "WC::wounded_or_incapacitated_is_woundall");
        Eq("woundAll", WorldEventVector.DeriveCounter(
            "Niederlage, wenn alle Helden verwundet sind."), "WC::de_woundall");
        Eq("incapacitateAll", WorldEventVector.DeriveCounter(
            "The rebels are defeated if all heroes are incapacitated."),
            "WC::incapacitate_all");
        Eq("incapacitateAll", WorldEventVector.DeriveCounter(
            "Die Rebellen verlieren, wenn alle Helden get\u00f6tet werden."),
            "WC::de_kill_end");
        Eq("woundAll", WorldEventVector.DeriveCounter(
            "Das Imperium gewinnt, falls alle Helden verwundet sind."),
            "WC::imperial_win_word_woundall");
        Eq(null, WorldEventVector.DeriveCounter(
            "The wounded rebels flee toward the hangar. Strike quickly."),
            "WC::flavor_wounded_alone_is_null");
        Eq(null, WorldEventVector.DeriveCounter(
            "Recover the artifact. No hero may carry two weapons."),
            "WC::no_end_sentence_is_null");
        Eq(null, WorldEventVector.DeriveCounter(null), "WC::empty_is_null");

        // ------------------------------------- C) P88: wounded halves, ever
        var bait = Card("G", 4);                       // wounded bar 4, green 2/3
        var halvedGreen = new Rational(10, 27);        // 2/3 x 10/9 x 1/2
        var plainGreen  = new Rational(20, 27);        // 2/3 x 10/9
        var blueEcon    = new Rational(25, 27);        // 5/6 x 10/9

        // finisher figure (EV 5 >= printed wounded bar 4): the OLD law gave
        // x2 and the lead; P88 halves the wounded hero regardless of EV -
        // the healthy threat stays first, the bait shrinks to half.
        var r = Rank(bait, true, null, new Rational(5));
        Eq("Healthy", r[0].HeroId, "WC::wounded_never_leads_even_for_a_finisher");
        Eq(halvedGreen, r.First(x => x.HeroId == "Bait").ThreatEconomic,
           "WC::wounded_econ_is_halved_exact");
        Eq(blueEcon, r[0].ThreatEconomic, "WC::healthy_econ_hardness_scaled");

        // weak figure (EV 3): same halving - the EV parameter is inert
        // (its ERLEDBAR gate died with the x2).
        r = Rank(bait, true, null, new Rational(3));
        Eq("Healthy", r[0].HeroId, "WC::ungated_wounded_is_not_a_magnet");
        var baitRow = r.First(x => x.HeroId == "Bait");
        Eq(halvedGreen, baitRow.ThreatEconomic, "WC::wounded_econ_ev_inert");
        Eq(new Rational(2, 3), baitRow.Threat, "WC::threat_key_never_multiplied");

        // round-level projection (no figure EV): same halving, no canon x2.
        r = Rank(bait, true, null, null);
        Eq("Healthy", r[0].HeroId, "WC::projection_wounded_still_halved");
        Eq(halvedGreen, r.First(x => x.HeroId == "Bait").ThreatEconomic,
           "WC::projection_econ_halved");

        // healthy hero: EV never matters (no wound state, W = 1).
        r = Rank(bait, false, null, new Rational(3));
        Eq(plainGreen, r.First(x => x.HeroId == "Bait").ThreatEconomic,
           "WC::healthy_candidate_unaffected_by_gate");

        // ------------------------------------------------ B) woundAll law
        // healthy-first BEFORE threat economy - order law untouched; the
        // wounded bait's econ now halves THERE TOO (P88: W is uniform in
        // eliminate/attrition, the old special was the absence of the x2).
        r = Rank(bait, true, "woundAll", new Rational(5));
        Eq("Healthy", r[0].HeroId, "WC::woundall_healthy_first_beats_econ");
        Eq(halvedGreen, r[1].ThreatEconomic, "WC::woundall_wound_halved_too");
        Eq("card", r[0].Basis, "WC::woundall_label_card_rows");

        // ------------------------------------------------ B2) PlayerFinale
        // 15.11 (T. playtest, EMPIRE1 r9): the healthy-first slot LEADS
        // the carrier keys. Replay: three wounded heroes, the last healthy
        // one is an objective actor with an OLDER engagement round; the
        // wounded newest carrier must never outrank the hero whose wound
        // ENDS the mission (pre-fix the log picked the wounded Verena-
        // analog forever, basis=objactor). Recency still orders WITHIN the
        // wounded tier; the same rows under a null counter keep the
        // Player-19 carrier canon bit-identical (Null-Law).
        var finale = new List<FocusCandidate>
        {
            new FocusCandidate { HeroId = "Verena", SquadRow = 0, Profile = null,
                                 Card = Card("R", 3), Wounded = true,
                                 ObjectiveActor = true, EngagedRound = 9 },
            new FocusCandidate { HeroId = "Loku", SquadRow = 1, Profile = null,
                                 Card = Card("R", 4), Wounded = false,
                                 ObjectiveActor = true, EngagedRound = 7 },
            new FocusCandidate { HeroId = "MHD", SquadRow = 2, Profile = null,
                                 Card = Card("R", 3), Wounded = true,
                                 ObjectiveActor = true, EngagedRound = 8 },
            new FocusCandidate { HeroId = "Jyn", SquadRow = 3, Profile = null,
                                 Card = Card("G", 2), Wounded = true },
        };
        var fr = OverlordFocus.Rank(finale, "protect", "woundAll", null, 0, null, null);
        Eq("Loku", fr[0].HeroId, "WC::finale26_healthy_leads_wounded_carriers");
        Eq("Verena", fr[1].HeroId, "WC::finale26_recency_orders_the_wounded_tier");
        Eq("MHD", fr[2].HeroId, "WC::finale26_recency_within_tier_2");
        var fn = OverlordFocus.Rank(finale, "protect", null, null, 0, null, null);
        Eq("Verena", fn[0].HeroId, "WC::finale26_nullcounter_recency_stands");

        // determinism: same input, same order, twice.
        var a = string.Join(";", Rank(bait, true, null, new Rational(5)).Select(x => x.HeroId));
        var b = string.Join(";", Rank(bait, true, null, new Rational(5)).Select(x => x.HeroId));
        Eq(a, b, "WC::determinism_2x");

        Console.WriteLine(fails == 0 ? "== WFOCUS ALL PASS ==" : "== WFOCUS FAILS=" + fails + " ==");
        if (fails != 0) Environment.ExitCode = 1;
    }
}
