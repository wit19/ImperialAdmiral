// M6 Overlord focus layer (concept v4.1 3.3 + 3.5, S4/S5 sharpening).
//
// The overlord plays the SAME legal moves as every other skill level - what
// differs is the QUALITY of public-information optimisation. This module is
// that optimisation for target choice, and it consumes EXACTLY two inputs:
//
//   (1) FeedWorldView - the deterministic projection of the passive public
//       world feed (M5): wounded/defeated flags, focus MARKS (aim tokens).
//       No positions, no hidden state, no dice. A human GM sees the very
//       same facts at the table.
//   (2) HeroCard (M11b, tactical_hero_cards.json) - the PRINTED hero card
//       values of all 21 campaign heroes (healthy + wounded side, weapon
//       dice, items via the app campaign state); HeroThreatProfile stays the
//       role/chip vocabulary and the fallback for rows outside the app
//       roster (concept 3.3.1a). Every W component is vector-ported sim
//       truth (hero_profiles.json, hero_w.json).
//
// FAIRNESS CANON (concept 3.3.1/12, hard constraint): ranking only ever
// PERMUTES the candidate set - it never filters, never invents a target,
// never reads anything outside the two inputs above. Every skill level may
// choose any living hero (identical legal action set); overlord merely picks
// the economically best one and can say WHY in public terms:
//
//   key (lexicographic, all exact arithmetic, no floats, no RNG):
//     1. aim mark   - the human's own public designation (FocusChange). All
//                     groups converge on it: focus fire, table-visible.
//     1b. reaktion  - R-D (concept eventreaktionen v1.2 §2.3, T.-Punkt
//                     3a): the hero who shot THIS activating figure inside an
//                     open hero window THIS round (R-A feed attribution
//                     LastShotHero/LastShotRound) leads right behind the aim
//                     mark - the human's designation at the throne stays king
//                     - and BEFORE the counter law. One key, set per
//                     activation and consumed with it (no carry-over: the
//                     shot-round must equal the live round). WACH exception
//                     (ReactionHeroFor): a guard anchor at the mission
//                     objective (Guardhold: the objective text names the
//                     figure, or the group rolled the guard doctrine - R-C
//                     anchor law reused) never sets the key; it values the
//                     normal greatest-threat-to-the-objective head instead.
//                     S1 blind (same disclosed handicap as the R-C order
//                     layer): the key runs from S2 up, exactly like R1.
//     2. counter    - "woundAll": two counter-law slots (wounded-focus fix,
//                     T. 03.11): FIRST healthy-beats-wounded (the sim's
//                     leading TargetValue slot - every hit must move the
//                     healthy->wounded counter, a wounded hero is already
//                     counted), then the sim ChipKey verbatim (healer last)
//                     - counter law outranks economics. P88 (T. 28.12.):
//                     the wound multiplier is W=1/3 on the Klammer endpoint
//                     for EVERY race posture (wounded retreat, B1) - under
//                     woundAll the healthy-first slot stands unchanged and
//                     now agrees with the economy instead of fighting it.
//                     The M10b/
//                     Player-19 CARRIER keys (objective actor, then newest
//                     engagement) sit BETWEEN the two slots - win condition
//                     over threat estimation (PlayerFinale 15.11: healthy-
//                     first had drifted below them and the empire kept
//                     beating wounded heroes while a healthy hero who could
//                     still END the mission stood untouched).
//     3. economy    - posture-keyed threat x wound factor x hardness law.
//                     On the M11b hero-card basis: expected damage of the
//                     real printed dice pool (weapon + known loadout items)
//                     against the engaging imperial figure's defense, or the
//                     real-tempo runner value under protect/stall.
//                     P88 (T. ruling 28.12., CONCEPT_zielwert v2): the old
//                     finish-economy x2 (and its ERLEDBAR killable gate) is
//                     RETIRED. New law: Rang = W x F x (B + Zuschlaege),
//                     W = 1/3 for wounded (race postures; the wounded hero
//                     retreats - worse target), F = HardnessAnchor(40/3,
//                     roster median Z) / (Maxleben including bonuses + defense block EV) -
//                     soft heroes with weak defense rise, fresh tanks sink.
//                     Vergeltung/Ballung sit INSIDE the Klammer (B3), so
//                     hardness multiplies them. All rationals, exact.
//                     M11d STRAIN PRESSURE (light, capped): a hero whose
//                     table strain markers reached his printed reaction
//                     buffer cannot pay his costly reactions for a moment ->
//                     +8 on this key ONLY (StrainPressure.Druck), after the
//                     objective-actor +1, BEFORE the tie-chain (5) - never
//                     a key of its own: marks (1), chip law (2), wounded
//                     (4) and a >8 econ gap all stay untouched. Null strain
//                     source (live app today: markers are not modelled) =
//                     zero influence; the polling seam is documented at the
//                     bridge's candidate builder. M11h sits on the SAME
//                     slot with the FUZZY USAGE PRIOR (rounds vs the
//                     reachable buffer, +4/+8, public round count only)
//                     and combines with the exact rule as MAX, never sum.
//     4. reference  - no curated profile: the S1-S3 public proxy ranking
//                     (wounded, printed attack dice, printed health).
//     5. tiebreak   - squad row (stable, deterministic), then hero id.
//
// Golden vectors: Assets/Tests/Fixtures/tacai/overlord_focus.json (C#-side
// pinned via --record, same precedent as world_feed.json: this layer sits on
// the APP feed, the sim has no feed - its W components stay sim-vectored).
using System;
using System.Collections.Generic;
using System.Linq;

namespace TacticalAI.Core
{
    /// One living hero as the overlord sees him: public facts only.
    public sealed class FocusCandidate
    {
        public string HeroId;
        public int SquadRow;
        public HeroThreatProfile Profile;   // curated table hit or null
        public bool Wounded;                // feed HeroView (public tracker)
        public int Marks;                   // feed aim tokens (FocusChange)
        public int MarkedRound;
        public int AttackDice;              // printed card values (reference parity)
        public int Health;
        // M10b (T. revision 27.10): NO hero cell positions - the app
        // cannot see where a hero stands. The objective attribution is built
        // from public events only: objective progress happened, then a hero
        // finished his activation -> he gets the credit (feed vector).
        public bool ObjectiveActor;
        // M11b: his PRINTED hero card (tactical_hero_cards.json, all 21 app
        // heroes). Null only for rows outside the app roster (sim fixture
        // heroes) - those keep the M2a.4 curated fallback.
        public HeroCard Card;
        // M11d: strain markers the TABLE has placed on him. Null = the
        // source cannot see strain at all (live app today -> ready-to-wire,
        // zero influence). The buffer is NOT caller-supplied: it is computed
        // from his Card (StrainPressure.Budget) so no caller can smuggle a
        // bigger one in (fairness canon).
        public int? StrainMarkers;
        // M11d: the hero's CURRENT unspent campaign XP (CampaignHero.xpAmount
        // via the bridge; optional in fixtures). Gates only KNOWN-cost
        // reactions in StrainPressure.Budget - value-neutral on today's
        // roster (every known-cost row prints strain 0), future-proof if a
        // strain-bearing purchasable ability ever joins the tables.
        public int? AvailableXp;
        // M11h: completed hero activations in THIS mission, public feed
        // state (HeroView.Activations - the activation tracker every player
        // at the table counts, see bridge). Drives the FUZZY strain-usage
        // prior (StrainPressure.Unscharf): a prior on markers, NOT marker
        // knowledge. null = no round source (fixture default for a silent
        // row); 0 = round 1 of the mission - prior level 0, bit-identical
        // to pre-M11h canon. The buffer stays computed from his Card, the
        // caller can only ever supply the PUBLIC round count.
        public int? RoundsCompleted;
        // M12d: the table sees a printed focus-condition card effect on this
        // hero (Stunned/Disarmed/Prone/Slowed/Pinned/Weakened on his figure
        // sheet - public tracker state, the same class of knowledge as the
        // strain markers). Only consulted when the caller passes a
        // cardSurcharge (owned focus_surcharge rows); false default keeps
        // every pre-M12d fixture bit-identical.
        public bool Conditioned;
        // Player-19 (T. 03.11): round of the ENGAGEMENT credit - either
        // the terminal objective credit (feed ObjectiveActorRound) or the
        // LAST strike on the figure the objective names (feed StrikeRound).
        // 0 = not engaged (bit-identical pre-Player-19 canon). Where the
        // engaged tier holds more than one hero, the most recent engagement
        // leads - the human GM looks at what just HAPPENED on the table.
        public int EngagedRound;
        // P33-H4b (CONCEPT_missionsachse 2.1): the mission's own win wiring
        // names this hero the ATTACK AXIS (VictoryConditions projected:
        // ImperialWinBy=allyDefeated | heroWithdraws (P45), this is the axis
        // actor, rebel-authored
        // objective). "Fokus-Priorität wie Designation" - an EXPLICIT
        // mission-file fact, not text luck: the Compare slot rides directly
        // behind the human's aim mark and above the local reaction trio
        // (mission-end wiring outranks a local round fact; the human's
        // designation at the throne stays king). false default = key inert,
        // every pre-H4b vector byte-identical (Null-Law). The CALLER masks
        // this per activation: guard/blocker (and every pattern not named
        // by the concept) run with the flag cleared - their axis duty is
        // the BLOCK law (SectionConsumers.BlockSchnittstelle risk fallback),
        // not chasing.
        public bool AxisHunt;
        // P33-H4b Basis-Fallback-Bepreisung (Player-33 gap a2: the mission's
        // ally is a special NPC with NO curation row and NO hero card, so
        // basis=card could never price him and without a Mark he stood zero
        // chances). Only consulted where Card == null AND Profile == null:
        // the threat is then priced from the hero's REAL printed card values
        // - damage EV from the printed attack dice (exact,
        // VictoryHelpers.PrintedDamageEvExactColors) and, for the runner
        // postures, the printed mobility tempo (MobilityTier). null/-1 = no
        // printed basis = today's proxy row, bit-identical (Null-Law).
        public List<string> BasisDice;      // printed attack dice colours
        public int BasisSpeed = -1;         // printed speed, -1 = unknown
        // P87 (T. rulings 27.12., CONCEPT_primarmauswahl_angreifbar_v2 B8):
        // Angreifbarkeits-Zustand fuer DIESE Aktivierung: 0 = nachweislich
        // angreifbar (Fakt-Anker in der Sektion der aktivierenden Figur -
        // P50s eigene Angriffsfenster-Lesart, hier als Fakt, nicht als Ring),
        // 1 = eventuell angreifbar (Fakt-Anker im bewiesenen Nachbar bei
        // Band >= 2 - P68-Spiegelgesetz), 2 = nicht nachweisbar, -1 = keine
        // Reichweiten-Rechnung gelaufen (Default: kein Sektions-Raum, Rung < 4
        // oder Resolver-Ausfall). -1 auf jeder Zeile = Partitions-Slot inert =
        // jeder Bestands-Vektor bit-identisch (Null-Law).
        public int Reach = -1;
        // P87 (B3/B4/B6): wie viele Aktivierungen DIESER Runde den Helden
        // schon als nachweislich angreifbares Primaerziel waehlten - die
        // eigene Zielwahl-Protokoll der App, ein Tafelfakt wie _roundFocus.
        // +5 je Angriff auf der Oekonomie-Stufe, ungedeckelt (B7), Reset auf 0
        // beim Wund-Flip (B4). Default 0 = neutral auf jedem Bestands-Vektor.
        public int Ballung;

        public bool Marked { get { return Marks > 0; } }
    }

    // R-D (concept v1.2 §2.3) NOTE: the reaktion key does NOT extend
    // FocusCandidate - like `mark` it is a PER-HERO comparison signal the
    // caller passes once per Rank call (reactionHero parameter, Row.Reaktion
    // below), so every pre-R-D candidate construction stays bit-identical.

    /// The decision, with its explainable public parts (ui.json localises).
    public sealed class FocusPick
    {
        public string HeroId;
        public bool Marked;
        public bool Wounded;
        public Rational? Threat;            // printed threat BEFORE economy
        public Rational? ThreatEconomic;    // after the wound-economy multiplier
        // P88: the hardness law F that multiplied this row's economy value
        // (null = inert). FIELD ONLY on purpose - AsDict gains NO key (the
        // harness compares key sets; a new key would break every pinned
        // expect dict; record discipline: the number rides threat_econ).
        public Rational? Verwundbarkeit;
        // M15 (Player-26 audit): the threat's operands, printed verbatim by
        // the EXPLAIN cell and the threat accounting. Populated ONLY on card
        // rows under protect/stall (where the threat is NOT just the damage
        // EV - eliminate rows read their damage straight from Threat, every
        // pre-M15 canon vector stays byte-identical, record discipline).
        public Rational? ThreatDamage;      // exchange EV per round (weapon
                                            //  score: dice + M17 energy)
        public Rational? ThreatEnergy;      // M17 price-energy part inside it
        public Rational? ThreatExplosion;   // M21 flat blast increment inside it
                                            //  (printed blast x 1/2, curation
                                            //  skill-id pins; Fenn Havoc Shot)
        public Rational? ThreatBonus;       // M25 flat extra-attack/Verstaerkung
                                            //  increment inside it (printed
                                            //  cards x neutral attack EV;
                                            //  Gideon Hammer/Meisterleistung,
                                            //  Loku recon-token synergy)
        public int? ThreatBand;             // M16 mobility band 1..3 (wound tempo!)
        public int? ThreatRange;            // M16 weapon reach incl. item gates
        public string BestPool;             // dice the damage EV came from
        public string Basis;                // "mark"|"chip"|"card"|"economy"|"proxy"
        // M11d: the LIVE strain-pressure surcharge actually applied to the
        // econ key this call: 8 (buffer full), 0 (source visible, below the
        // buffer) or null (no strain source / no buffer). The public WHY
        // cell fires on == Druck only.
        public int? StrainDruck;
        // M11h: the fuzzy round-prior stage (0/4/8, StrainPressure.Unscharf)
        // for THIS row: 0 = visible rounds, no stage reached; null = no
        // round source or buffer-less hero (never a signal). The ECON key
        // carries MAX(exact, fuzzy), never the sum - both sources describe
        // the same shortage (combination law pinned in strain_budget /
        // overlord_focus vectors).
        public int? StrainDruckUnscharf;
        // M11h WHY args (only set when the fuzzy stage fires and the exact
        // rule did not): the public round count and the reachable ceiling
        // U it was measured against -> "wahrscheinlich angespannt
        // (Runde r/U)".
        public int? StrainPriorRunden;
        public int? StrainPriorDecke;
        // R-D (concept v1.2 §2.3): true on the row whose hero carries the
        // reaktion key of THIS activation (he shot the activating figure
        // inside an open window this round and no WACH exception suppressed
        // it). The AsDict "reaktion" key appears ONLY where it is true -
        // every pre-R-D canon vector stays byte-identical (record discipline).
        public bool Reaktion;
        // S-D (concept positionierung v1 §13.4, card t_c52dd34b): the two
        // section-space reaction keys of THIS activation (Wachzone = hero
        // factually at the mission-critical object inside the guard's mask;
        // Vergeltung = the mask-sharpened shooter candidate, only a
        // suspicion the fact track left open). AsDict keys appear ONLY
        // where true - every pre-S-D canon row stays byte-identical.
        public bool Wachzone;
        public bool Vergeltung;
        // S-E (concept positionierung v1 Z6/D4, card t_9dd56737): the
        // supporter's mask-trust key of THIS activation - the hero factually
        // anchored in the supporter's trust-gated own section ("Feuer in die
        // richtige Sektion"). AsDict key appears ONLY where true - every
        // pre-S-E canon row stays byte-identical.
        public bool Maskenvertrauen;
        // P33-H4b (CONCEPT_missionsachse): the attack-axis key of this row
        // (the mission's own win wiring names the hero). AsDict key "achse"
        // appears ONLY where true - every pre-H4b canon row stays byte-
        // identical (record discipline).
        public bool Achse;
        // P87 (T. rulings 27.12., B6-B8): the reach state this row carried
        // (0 nachweislich / 1 eventuell / 2 nicht nachweisbar, -1 = keine
        // Partition gelaufen) and the Ballung count it carried into the econ
        // key. AsDict keys appear ONLY where active - every pre-P87 row stays
        // byte-identical (record discipline).
        public int Reach = -1;
        public int Ballung;

        /// Comparable vector row (harness/NUnit pin), exact string fields.
        /// The strain_druck key appears ONLY on rows where the pressure
        /// fired - the pre-M11d canon of every strain-free case is byte-
        /// identical (record discipline: no unexplained Expect diffs).
        /// M11h: strain_druck_unscharf likewise appears ONLY where the
        /// fuzzy stage fired (> 0), so every pre-M11h row stays identical.
        public Dictionary<string, object> AsDict()
        {
            var d = new Dictionary<string, object>
            {
                { "hero", HeroId },
                { "marked", Marked },
                { "wounded", Wounded },
                { "threat", Threat.HasValue ? Threat.Value.ToString() : null },
                { "threat_econ", ThreatEconomic.HasValue ? ThreatEconomic.Value.ToString() : null },
                { "basis", Basis },
            };
            if (StrainDruck.HasValue && StrainDruck.Value > 0)
                d["strain_druck"] = StrainDruck.Value.ToString();
            // M15: the arithmetic operands - appear ONLY on the protect/stall
            // card rows that carry them (record discipline, see fields).
            if (ThreatDamage.HasValue)
            {
                d["threat_damage"] = ThreatDamage.Value.ToString();
                if (ThreatEnergy.HasValue && !ThreatEnergy.Value.IsZero)
                    d["threat_energy"] = ThreatEnergy.Value.ToString();
                if (ThreatExplosion.HasValue && !ThreatExplosion.Value.IsZero)
                    d["threat_explosion"] = ThreatExplosion.Value.ToString();
                if (ThreatBonus.HasValue && !ThreatBonus.Value.IsZero)
                    d["threat_bonus"] = ThreatBonus.Value.ToString();
                d["threat_band"] = (ThreatBand ?? 0).ToString();
                d["threat_range"] = (ThreatRange ?? 0).ToString();
                if (!string.IsNullOrEmpty(BestPool)) d["best_pool"] = BestPool;
            }
            if (StrainDruckUnscharf.HasValue && StrainDruckUnscharf.Value > 0)
                d["strain_druck_unscharf"] = StrainDruckUnscharf.Value.ToString();
            if (Reaktion) d["reaktion"] = true;
            if (Wachzone) d["wachzone"] = true;
            if (Vergeltung) d["vergeltung"] = true;
            if (Maskenvertrauen) d["maskenvertrauen"] = true;
            if (Achse) d["achse"] = true;
            if (Reach >= 0) d["reach"] = Reach.ToString();
            if (Ballung > 0) d["ballung"] = Ballung.ToString();
            return d;
        }
    }

    public static class OverlordFocus
    {
        /// P86 (T. ruling 27.12., playtest 27.12.: "bleibt er solange Ziel,
        /// bis ein anderer direkt dran arbeitet. Das waren hier 7 Runden"):
        /// an engagement credit ("works at the objective", "engaged the
        /// named figure") is a PRESENT-TENSE statement - it is true only
        /// while the public observation that earned it still counts as
        /// fresh. Law: a credit earned in round R carries in round R (the
        /// turn-order fact, ReactionOrder's own reading) and in the NEXT
        /// imperial round (the empire acts one step behind the table: its
        /// popup at the start of R+1 sees the change that fell in R). From
        /// R+2 on it is EXPIRED unless re-earned by a new observation -
        /// nobody inherits last week's engagement. creditRound 0 = never
        /// earned (the Null-Law default) is never fresh.
        public static bool EngagementFresh(int creditRound, int currentRound)
        {
            return creditRound > 0 && currentRound >= creditRound
                 && currentRound - creditRound <= 1;
        }
        /// P88 (T. ruling 28.12., CONCEPT_zielwert_leben_verteidigung v2
        /// B1): the OLD law said finishing a wounded hero costs about half,
        /// so his value carried x2. T. reversed the doctrine: a wounded hero
        /// RETREATS and is the worse target - Verwundete rutschen im Ranking
        /// nach unten. Wounded counts a THIRD (x1/3 - dev.5 follow-up
        /// ruling of 28.12.: the first step x1/2 left a focused wounded
        /// hero on top, the retreat must cut deeper; exact rational -
        /// NEVER a hidden stat bonus, fairness canon unchanged). It rides
        /// the SAME seam law: the Klammer
        /// endpoint in Rank (Rang = W x F x (B + Zuschlaege)), never inside
        /// the additions. Race postures only (eliminate/attrition); under
        /// protect/stall the wound penalty is already REAL card-back data
        /// (tempo, shrinking attribute dice, M11b) - unchanged.
        public static readonly Rational WoundEconomy =
            new Rational(1, 3);

        /// P88 hardness anchor (fixed like the M16 anchors, never a live
        /// average): the MEDIAN Z over the printed 21-hero base roster
        /// (gesUnderhalt + the hero's printed defense-pool block EV; Z runs
        /// 11 = soft white 10-health heroes up to 20 = Onar Koma). Median
        /// Z = 40/3 (the twelve-K-die 12-health cluster, 9 roster members).
        /// An average hero therefore lands at F ~ 1 - the new law keeps him
        /// roughly where he stood before. Re-pin ONLY by T. ruling + vectors.
        public static readonly Rational HardnessAnchor = new Rational(40, 3);

        /// P88 (CONCEPT_zielwert_leben_verteidigung v2 §2): the hero's
        /// HARDNESS Z = max health (printed card health + the loadout's
        /// ±Health deviations - the Heldenbogen value INCLUDING bonuses,
        /// T.'s B2 ruling) + V (his own defense pool's expected blocks per
        /// roll - the pool NEVER changes on a wound, T. ruling 28.12.:
        /// a hero never swaps defense dice when wounded, and the printed
        /// cards agree; white is identity, not injury). Verwundbarkeit
        /// F = anchor / Z: soft heroes with white defense rise, fresh tanks
        /// sink. NO card and NO health on the
        /// row (off-roster silent fixture) = no data = law inert (Null-
        /// Law, F null). Race postures only - protect/stall keep their
        /// untouched M16 percent law (D5 ruling).
        public static Rational? Verwundbarkeit(FocusCandidate c, string posture,
                                               HeroCardTable table)
        {
            if (posture != "eliminate" && posture != "attrition") return null;
            // CARD-ONLY law (P88): H is the card's PRINTED health value
            // (the 10..20 sheet scale). Card-less rows (off-roster sim rows,
            // NPC proxies) live on a different, caller-defined health scale -
            // mixing scales through one anchor would rank them by accident.
            // No card = no data = law inert (Null-Law).
            if (c == null || c.Card == null) return null;
            Rational H;
            {
                int delta = table == null || c.Profile == null
                    ? 0 : table.HealthDelta(c.Profile);
                H = new Rational(System.Math.Max(1, c.Card.GesUnderhalt + delta));
            }
            Rational V = Rational.Zero;
            {
                // DEFENSE NEVER CHANGES ON A WOUND (T. ruling 28.12., and
                // the data agrees: all 21 printed cards carry the same pool
                // on both sides). The white die is NOT a wound marker - it
                // is who the hero is. The healthy-side print is THE pool.
                string pool = c.Card.Verteidigung;
                if (!string.IsNullOrEmpty(pool))
                    foreach (var ch in pool)
                    {
                        // printed letters map onto the dice table colours
                        // (K = schwarz/Black, W = weiss/White); anything the
                        // dice table does not know (an em-dash print = no
                        // defense at all, Onar's law) reads inert.
                        string col = ch == 'K' ? "Black"
                                   : ch == 'W' ? "White" : ch.ToString();
                        try { V = V + Dice.DefenseExpectation(col); }
                        catch (KeyNotFoundException) { }
                    }
            }
            var Z = H + V;
            if (Z.IsZero) return null;
            return HardnessAnchor / Z;
        }

        public static Rational? ThreatBase(HeroThreatProfile p, string posture)
        {
            if (p == null) return null;
            if (posture == "protect" || posture == "stall")
                // M16 percent law (mirrors HeroThreatModelV2.Threat): 55%
                // damage + 35% speed band + 10% range over the printed game
                // anchors. Curated rows carry the tabled EV (plain Rational -
                // the curation table always has one, NeutralEv on blank
                // reads), the tabled mobility BAND and max range; the law is
                // identical to the card model.
                return HeroThreatModelV2.RunnerThreat(p.EvDamagePerRound,
                                                      p.Mobility, p.RangeMax);
            if (posture == "attrition" || posture == "eliminate")
                return p.EvDamagePerRound;                // damage race
            return null;                                  // deny: node rules
        }

        public static Rational? ThreatEconomic(HeroThreatProfile p, string posture, bool wounded)
        {
            var t = ThreatBase(p, posture);
            if (!t.HasValue) return null;
            // P88: WOUND now counts HALF in the damage races (a wounded hero
            // retreats - worse target, T. ruling 28.12.); protect/stall keep
            // the printed value (card-back tempo is the REAL penalty there).
            // Rank's Klammer endpoint applies the same W on the full sum;
            // this projection helper prices the base only (no additions, no
            // hardness law inputs on a bare profile row).
            bool race = posture != "protect" && posture != "stall";
            return wounded && race ? t.Value * WoundEconomy : t;
        }

        /// Rank ALL living candidates (permutation only - fairness test pins
        /// that the id-multiset is input-equal for every skill level).
        /// posture/counter come from the public feed derivation; counter
        /// "woundAll" applies the sim ChipKey (profile.py port, vector truth)
        /// AND the healthy-first slot (wounded-focus fix, T. 03.11).
        /// M11b: defenderDefense = the defense dice of the IMPERIAL FIGURE
        /// choosing its target (its printed deployment-card defense - public
        /// card data, identical against every candidate in one call; null ->
        /// no figure engaged yet, e.g. the round-level explain projection).
        /// attackerDamageEv (wounded-focus fix): the engaging figure's printed
        /// damage EV (VictoryHelpers.PrintedDamageEvExactColors over its attack
        /// dice). Where present it GATES the wound economy x2 by the sim's
        /// ERLEDBAR law (printed wounded-side bar <= EV) - only a figure that
        /// can actually finish the wounded hero sees him doubled; the rest of
        /// the army ranks by plain printed threat, so the army spreads across
        /// the healthy threats instead of magnetising onto one wounded bait.
        /// null = round-level projection (no engaging figure) - the classic
        /// blanket x2 the golden vectors pin, bit-identical to pre-fix canon.
        /// reactionHero (R-D, concept v1.2 §2.3): the hero carrying the
        /// reaktion key for THIS activation (build it with ReactionHeroFor);
        /// null/empty = key inactive = every pre-R-D vector byte-identical.
        /// wachzoneHero / vergeltungHero (S-D, concept positionierung v1 §10
        /// + §13.4, card t_c52dd34b): the two section-space reaction keys of
        /// THIS activation, resolved by SectionConsumers (Wachzone = the
        /// hero factually working at the mission-critical object this guard
        /// masks; Vergeltung = the mask-sharpened shooter candidate, ONLY a
        /// suspicion the fact track left open). Slot law as pinned on the
        /// card: Interrupt (reaktion) > Wachzone > Vergeltung, both below
        /// the human's aim mark. null/empty = keys inactive = every pre-S-D
        /// vector byte-identical (multiset fairness untouched: keys reorder,
        /// never re-scope the candidate set).
        /// supporterTrustHero (S-E, concept positionierung v1 Z6/D4 + Ziel-
        /// Matrix, card t_9dd56737): the supporter's mask-trust key - the
        /// hero factually anchored in the SUPPORTER group's trust-gated own
        /// section (SectionConsumers.SupporterTargetFor builds the identity;
        /// the channel speaks on the mask-VERFEINERUNG rung only). Slot 1e:
        /// the mask track rides behind the pinned fact-track law
        /// Interrupt > Wachzone > Vergeltung (that trio stays verbatim) and
        /// ahead of the economy - "Feuer in die richtige Sektion statt
        /// Bedrohungs-Schaetzung". null/empty = key inert, every pre-S-E
        /// vector byte-identical.
        public static List<FocusPick> Rank(IEnumerable<FocusCandidate> candidates,
                                               string posture, string counter,
                                               IList<string> defenderDefense = null,
                                               int cardSurcharge = 0,
                                               EngagementEffects engage = null,
                                               Rational? attackerDamageEv = null,
                                               string reactionHero = null,
                                               string wachzoneHero = null,
                                               string vergeltungHero = null,
                                               string supporterTrustHero = null,
                                               // P87 (T. rulings 27.12., B9):
                                               // the skill rung of THIS
                                               // activation. >= 4 runs the new
                                               // law (reach partition B8 +
                                               // Vergeltungs-/Ballungs-Zuschlag
                                               // B2/B3); the default 0 keeps
                                               // every pre-P87 caller (the
                                               // whole harness canon) on the
                                               // old head-slot law
                                               // bit-identical (Null-Law).
                                               int focusRung = 0)
        {
            var list = candidates == null ? new List<FocusCandidate>()
                                           : candidates.ToList();
            bool woundAll = counter == "woundAll";
            var table = HeroCards.Load();
            var rows = list.Select(c => new Row
            {
                C = c,
                Threat = ThreatOf(c, posture, defenderDefense, table, engage),
                Econ = EconOf(c, posture, counter, defenderDefense, table,
                              engage, attackerDamageEv),
                // P88: hardness law per row (race postures only; null = inert).
                F = Verwundbarkeit(c, posture, table),
                Parts = c.Card != null
                    ? HeroThreatModelV2.PartsOf(c.Card, table, c.Profile, c.Wounded,
                                                posture, defenderDefense, engage)
                    : null,
                // M22: the woundAll chip sees the printed supporter pin of
                // the CARD (identity or chosen support skill id), not just
                // the trait-derived profile column.
                // M24: same shape for the printed HEALER kit - a hero who
                // repairs wounds is chipped before the supporter class.
                // P43 (T. ruling 21.11.): personal reward cards of the
                // unterstuetzer_chip / heiler_chip channels join the SAME
                // class decision, matched by reward id over PinIds - the
                // card follows its holder, class only, never a threat
                // number (chip law remains the sole consumer, M22/M24 law).
                Chip = woundAll && c.Profile != null
                    ? c.Profile.ChipKey(
                        (c.Card != null && c.Card.SupporterEffektiv(c.Profile.PinIds)) ||
                        (table != null && table.RewardUnterstoetzerChip(c.Profile.PinIds)),
                        (c.Card != null && c.Card.HeilerEffektiv(c.Profile.PinIds)) ||
                        (table != null && table.RewardHeilerChip(c.Profile.PinIds)),
                        // P44: printed-health deviations lower the chip's
                        // damage term by the same kill-cost factor the
                        // elimination threat carries (one law, one number).
                        HeroThreatModelV2.HealthKillFactor(c.Card, table, c.Profile))
                    : null,
            }).ToList();

            // R-D REAKTION key (concept v1.2 §2.3, T.-Punkt 3a): mark-style
            // per-hero comparison signal (FocusCandidate stays untouched). The
            // caller resolves it from the R-A feed attribution via
            // ReactionHeroFor; null/empty keeps EVERY row Reaktion=false, the
            // Compare slot never splits and the whole pre-R-D canon runs
            // byte-identical (the old fixture hash is the pin).
            if (!string.IsNullOrEmpty(reactionHero))
                foreach (var r in rows)
                    if (r.C.HeroId == reactionHero) r.Reaktion = true;

            // S-D SECTION-SPACE KEYS (concept positionierung v1 §10 + §13.4):
            // the two reaction keys the section belief resolves for THIS
            // activation (SectionConsumers.WachzoneDecisionFor /
            // VergeltungHeroFor build the identities). Same mark-style
            // per-hero signal as Reaktion - null/empty keeps every row
            // false, both slots inert, the whole pre-S-D canon runs
            // byte-identical.
            if (!string.IsNullOrEmpty(wachzoneHero))
                foreach (var r in rows)
                    if (r.C.HeroId == wachzoneHero) r.Wachzone = true;
            if (!string.IsNullOrEmpty(vergeltungHero))
                foreach (var r in rows)
                    if (r.C.HeroId == vergeltungHero) r.Vergeltung = true;
            // S-E SUPPORTER-MASKEN-VERTRAUEN key (Z6): same mark-style law -
            // null/empty keeps every row false, the slot stays inert, the
            // whole pre-S-E canon runs byte-identical.
            if (!string.IsNullOrEmpty(supporterTrustHero))
                foreach (var r in rows)
                    if (r.C.HeroId == supporterTrustHero) r.Maskenvertrauen = true;

            // M10b OBJECTIVE ACTOR: the hero credited with the last
            // objective progress raises his threat by EXACTLY +1 - "die
            // Bedrohung erhöht sich leicht", exact integer, public-event-
            // derived, never a hidden stat. (M11b: applies on the single
            // hero-card basis directly - the M10b purity guard, which used
            // to gate this to pure curation rounds, is gone.)
            foreach (var r in rows)
                if (r.C.ObjectiveActor && r.Econ.HasValue)
                {
                    r.Threat = r.Threat.Value + Rational.One;
                    r.Econ = r.Econ.Value + Rational.One;
                }

            // M11d STRAIN PRESSURE (T.: "erhöht sich leicht" - light and
            // NEVER a primary signal): a hero whose strain markers reached
            // his printed reaction buffer cannot pay his costly reactions
            // (heal, block, power moves) for a short window. +Druck on the
            // econ component ONLY, after the objective-actor +1 and before
            // the deterministic tie-chain (Compare keys 4/5): it flips ties
            // and <Druck gaps, nothing else. Null markers (live app today -
            // the polling seam at TacticalAIBridge.BuildFocusCandidates) or
            // a buffer-less hero (Onar Koma, Tress Hacnua) = zero influence.
            //
            // M11h FUZZY USAGE PRIOR sits EXACTLY beside it on the same
            // slot: an aggressive hero spends ~1 strain reaction per
            // completed activation (public round count r), so after r >= U
            // round-trips his reachable buffer (U = min(buffer, endurance
            // of the ACTIVE sheet side - endurance is the printed hard cap
            // on markers, Learn to Play v17 "Strain and Endurance"; U == B
            // on today's whole roster, pinned value-neutral like the XP
            // gate) he is PROBABLY unable to pay reactions for a moment:
            // +4 at half the ceiling, +8 at it - exactly the two M11d
            // stages, no scaling. The exact marker rule below keeps its
            // full printed form untouched; when both sources can fire they
            // combine as MAX, never a sum (same shortage, one econ key -
            // pinned by the m11h_max_not_sum overlord_focus case).
            foreach (var r in rows)
            {
                int budget = StrainPressure.Budget(r.C.Card, r.C.AvailableXp);
                r.Druck = StrainPressure.Pressure(r.C.StrainMarkers, budget);
                int? endurance = r.C.Card == null ? (int?)null
                    : (r.C.Wounded ? r.C.Card.VerwundeteAusdauer : r.C.Card.GesundeAusdauer);
                r.Unscharf = StrainPressure.Unscharf(r.C.RoundsCompleted, budget, endurance);
                r.Decke = StrainPressure.Ceiling(budget, endurance);
                int surcharge = System.Math.Max(r.Druck ?? 0, r.Unscharf ?? 0);
                if (surcharge > 0 && r.Econ.HasValue)
                    r.Econ = r.Econ.Value + surcharge;
            }

            // M12d CARD SURCHARGE (light, table-driven): the Empire owning
            // printed focus-condition cards (focus_surcharge hook rows)
            // raises EVERY conditioned candidate's threat by EXACTLY +1 -
            // the M10b objective-actor precedent ("die Bedrohung erhoeht
            // sich leicht"): flips ties and <1 gaps only, never outranks
            // strain (+4/+8), chip law or objective credit. The caller
            // passes 1 when an owned table row fires (ImperialCardEffects.
            // CardSurcharge) - the same value applies to the AI's own deck
            // AND the human Imperial player's deck (faction, not controller).
            if (cardSurcharge > 0)
                foreach (var r in rows)
                    if (r.C.Conditioned && r.Econ.HasValue)
                    {
                        r.Threat = r.Threat.Value + cardSurcharge;
                        r.Econ = r.Econ.Value + cardSurcharge;
                    }

            // P87 VERGELTUNGS- UND BALLUNGS-ZUSCHLAG (T. rulings 27.12.,
            // B2/B3/B5/B6/B7, CONCEPT_primarmauswahl_angreifbar_v2): ab
            // focusRung 4 (ORD-Schiene, B9) fuehrt die Vergeltung nicht mehr
            // als Spitzen-Slot, sie wirkt als Punkt-Zuschlag auf der
            // Oekonomie-Stufe: der Fakt-Schuetze (reactionHero, ueber
            // ReactionHeroFor aufgeloest) traegt +3/2, der Masken-Verdacht
            // (vergeltungHero, der Resolver nennt ihn nur ohne Fakt) die
            // Haelfte +3/4 (B5; dev.6 28.12., T.-Beschluss nach Skalen-
            // rechnung: die alten +10/+5 waren das 4-10-fache der typischen
            // Bedrohungs-Klammer (0,5..3 Schaden/Runde) und haben jede
            // Drohung, Wunde und Haerte uebertoennt - Variante A skaliert
            // die Zuschlaege auf die Klammer-Skala; dev.7 28.12. T.
            // faehrt weiter herunter: +2/+1 -> +3/2 (Fakt) / +3/4 (Maske)
            // - "die Vergeltung ist mir noch zu hoch"). Ballung zaehlt
            // +1 je Angriff dieser Runde
            // (P87-dev.2, T. 27.12.: +5 -> +12; dev.6: +12 -> +1 - ein
            // Angriff soll sichtbar nachziehen, nicht nur mitreden).
            // UNGEDECKELT (B7): die Summe
            // laeuft mit den bisherigen flachen
            // Zuschlaegen (Explosion, Druck) und darf in Ausnahmen die
            // Prozentgesetz-Bande ueberholen - dokumentierte Grenze, Playtest
            // justiert. Die Gewichte sind Schatzungen, hier als ground truth
            // gepinnt. focusRung < 4 = alte Spitzen-Slot-Law, jeder
            // Bestands-Vektor bit-identisch (Null-Law: beide Signale lesen 0).
            if (focusRung >= 4)
                foreach (var r in rows)
                {
                    // dev.7 28.12. (T.-Direktive): Fakt +3/2, Maske +3/4 -
                    // exakte Brueche, kein Fließkomma. Ballung
                    // bleibt +1 je Angriff.
                    Rational vz = r.Reaktion ? new Rational(3, 2) : 0;
                    if (r.Vergeltung) vz = vz + new Rational(3, 4);
                    vz = vz + r.C.Ballung;
                    if (vz > 0 && r.Econ.HasValue)
                        r.Econ = r.Econ.Value + vz;
                }

            // P88 KLAMMER-ENDPUNKT (T. ruling 28.12., v2 §2): the sum in the
            // Klammer is COMPLETE now (base + objective credit + strain +
            // card surcharge + Vergeltung/Ballung). Only here the two outer
            // factors land: Rang = W x F x (B + Zuschlaege). W = 1/3 on a
            // wounded hero (race only, B1); F = the hardness law (race only,
            // null = inert). B3 law visible: a shot-at soft hero gets the
            // additions MULTIPLIED, not just added - the valuable target is
            // the soft one you already fight. protect/stall rows: both
            // factors null/1, every M16 percent-law vector bit-identical.
            bool p88Race = posture != "protect" && posture != "stall";
            foreach (var r in rows)
                if (r.Econ.HasValue && p88Race &&
                    (r.F.HasValue || r.C.Wounded))
                {
                    var v = r.Econ.Value;
                    if (r.C.Wounded) v = v * WoundEconomy;
                    if (r.F.HasValue) v = v * r.F.Value;
                    r.Econ = v;
                }

            var ranked = StableSort(rows, (x, y) => Compare(x, y, woundAll,
                                                            focusRung >= 4));

            return ranked.Select(x => new FocusPick
            {
                HeroId = x.C.HeroId,
                Marked = x.C.Marked,
                Wounded = x.C.Wounded,
                Threat = x.Threat,
                ThreatEconomic = x.Econ,
                Verwundbarkeit = x.F,
                // M15 operands: ride ONLY on the card rows of a runner race
                // (protect/stall) - there the threat is a SUM and the
                // operands are the honest print. Eliminate card rows already
                // ARE pure damage (Threat itself), curated rows have no card
                // -> both stay key-free, every pre-M15 vector identical.
                ThreatDamage = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                    ? x.Parts.Value.DamageEv : (Rational?)null,
                ThreatEnergy = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                               && x.Parts.Value.Energy > Rational.Zero
                    ? x.Parts.Value.Energy : (Rational?)null,
                ThreatExplosion = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                               && x.Parts.Value.Explosion > Rational.Zero
                    ? x.Parts.Value.Explosion : (Rational?)null,
                ThreatBonus = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                               && x.Parts.Value.Bonus > Rational.Zero
                    ? x.Parts.Value.Bonus : (Rational?)null,
                ThreatBand = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                    ? x.Parts.Value.SpeedBand : (int?)null,
                ThreatRange = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                    ? x.Parts.Value.RangeCells : (int?)null,
                BestPool = x.C.Card != null && x.Parts.HasValue
                               && (posture == "protect" || posture == "stall")
                    ? string.Join("+", x.Parts.Value.BestPool ?? new List<string>())
                    : null,
                StrainDruck = x.Druck,
                StrainDruckUnscharf = x.Unscharf,
                // WHY args ride along ONLY when the fuzzy stage actually
                // speaks (fired AND the exact marker rule stayed silent -
                // the exact cell "full strain buffer" is truth, the fuzzy
                // cell "wahrscheinlich" must never double-stamp it).
                StrainPriorRunden = x.Unscharf > 0 && !(x.Druck > 0) ? x.C.RoundsCompleted : (int?)null,
                StrainPriorDecke = x.Unscharf > 0 && !(x.Druck > 0) ? x.Decke : (int?)null,
                Reaktion = x.Reaktion,
                Wachzone = x.Wachzone,
                Vergeltung = x.Vergeltung,
                Maskenvertrauen = x.Maskenvertrauen,
                // P87: the row's own reach state and Ballung count (AsDict
                // emits both ONLY where active, see the FocusPick fields).
                Reach = x.C.Reach,
                Ballung = x.C.Ballung,
                // R-D: "reaktion" rides behind "mark" (the designation stays
                // king) and pre-empts chip/economy - the lexicographic law the
                // Compare slot enforces; null-key rows never see the token.
                // S-D: "wachzone" then "vergeltung" ride directly behind
                // reaktion - the pinned slot law Interrupt > Wachzone >
                // Vergeltung (§13.4); both pre-empt chip/economy, both
                // null-inert for every pre-S-D vector.
                // S-E: "maskenvertrauen" rides behind the whole pinned trio
                // (the mask track never outranks a fact read, Z6 law) and
                // ahead of chip/economy - the supporter's "Feuer in die
                // richtige Sektion". Null-inert for every pre-S-E vector.
                // P33-H4b: "achse" rides directly behind "mark" - the same
                // slot law Compare 1a enforces (mission-file win wiring,
                // explicit designation class). "basis" marks the printed-
                // values fallback row (no card, no curation - Player-33
                // gap a2): it rides where "economy" rides, naming the
                // DIFFERENT source honestly. ui.json labels are the
                // controller's follow-up; per the TF law an unlabelled
                // token stays visible raw, never silently relabelled.
                // P87 (B2): from focusRung 4 the reaktion/vergeltung tokens
                // can no longer carry the win - the pair left the head-slot
                // chain and rides the econ surcharge, so the basis names the
                // key that actually decided (the tokens stay live below rung 4,
                // where the old slot law runs).
                Basis = x.C.Marked ? "mark"
                        : (x.C.AxisHunt ? "achse"
                        : (x.Reaktion && focusRung < 4 ? "reaktion"
                        : (x.Wachzone ? "wachzone"
                        : (x.Vergeltung && focusRung < 4 ? "vergeltung"
                        : (x.Maskenvertrauen ? "maskenvertrauen"
                        // M10b's boolean key (Compare key 2) rides ABOVE chip
                        // and threat - Player-27 (T. 05.11): the label
                        // must name the key that actually carried the win,
                        // not the first non-null number below it.
                        : (x.C.ObjectiveActor ? "objactor"
                        : (x.Chip != null ? "chip"
                        : (x.Econ != null ? (x.C.Card != null ? "card"
                                          : (x.C.Profile != null ? "economy" : "basis"))
                                          : "proxy")))))))),
                Achse = x.C.AxisHunt,
            }).ToList();
        }

        /// <summary>R-D (concept eventreaktionen v1.2 §2.3, T.-Punkt 3a):
        /// the reaktion key for ONE activation - the hero who shot the
        /// activating figure inside an open hero window THIS round (R-A feed
        /// attribution on the group row), or null when the key must not fire.
        /// Pure projection over the feed view + the group's already-rolled
        /// doctrine pattern: no positions, no hidden state, no dice.
        /// Laws (all pinned in overlord_focus.json reaction_* cases):
        ///  - S1 blind: the whole reaction layer starts at S2, the key rides
        ///    R1's floor exactly (honest handicap, disclosed - same law the
        ///    R-C order layer documents). Focus is NOT an order topic, so it
        ///    gets no extra gate of its own (T. ruling, card t_41d42c7b).
        ///  - The shot must be from the LIVE round (LastShotRound == view.
        ///    Round): the key is consumed with this activation, no carry-over
        ///    effect into later rounds.
        ///  - WACH exception (T. formulation): a guard anchor AT the
        ///    mission objective never takes revenge - the Guardhold descriptor
        ///    (the objective text names the figure, WorldEventVector.TextNames
        ///    - the Player-19 shipped law) or the rolled guard doctrine (the
        ///    R-C guard-anchor leg) suppress the key; the group values the
        ///    normal greatest-threat-to-the-objective head (plain Rank top).
        ///    Existing law building blocks reused, no parallel law invented.
        /// Hero naming: the feed carries the hero's display name (WorldEvents
        /// Unity emits P("hero", name)); FocusCandidate.HeroId is the same
        /// string (bridge BuildFocusCandidates id = h.name ?? h.id) - the
        /// exact-identity match the R-C match law already relies on.</summary>
        public static string ReactionHeroFor(FeedWorldView view, string groupId,
                                             string pattern, int skill)
        {
            if (skill < 2) return null;                 // S1 blind (see doc)
            if (view == null || string.IsNullOrEmpty(groupId)) return null;
            var gv = view.FindGroup(groupId);
            if (gv == null || string.IsNullOrEmpty(gv.LastShotHero)) return null;
            if (gv.LastShotRound != view.Round) return null;   // consumed key
            // WACH exception - the two shipped anchor descriptors:
            bool named = !string.IsNullOrEmpty(view.Objective)
                         && !string.IsNullOrEmpty(gv.DisplayName)
                         && WorldEventVector.TextNames(view.Objective, gv.DisplayName);
            if (named || pattern == "guard") return null;
            return gv.LastShotHero;
        }

        /// <summary>M11b threat v2 for one candidate: printed hero card
        /// first (all 21 app heroes), M2a.4 curated profile as fallback for
        /// rows outside the app roster.</summary>
        static Rational? ThreatOf(FocusCandidate c, string posture,
                                  IList<string> defenderDefense, HeroCardTable table,
                                  EngagementEffects engage = null)
        {
            if (c.Card != null)
                return HeroThreatModelV2.Threat(c.Card, table, c.Profile,
                                                c.Wounded, posture, defenderDefense, engage);
            if (c.Profile == null)
                // P33-H4b BASIS-FALLBACK (Player-33 gap a2): a hero with NO
                // card AND no curation row (the mission's special NPC ally -
                // Draylen class) is priced from his REAL printed card values
                // where the caller supplies them. No printed basis -> null =
                // today's proxy row, bit-identical (Null-Law).
                return ThreatBasis(c, posture);
            return ThreatBase(c.Profile, posture);
        }

        /// P33-H4b: the Basis-Fallback pricing (CONCEPT_missionsachse 2.1,
        /// "Basis-Fallback-Bepreisung der Threat-Tabelle aus echten
        /// Kartenwerten"). Deterministic, exact rationals, zero new inputs
        /// beyond the hero's own printed deployment values:
        ///   race (eliminate/attrition): threat = printed damage EV
        ///     (exactly what an eliminate card row reads - printed damage);
        ///   runner (protect/stall): threat = RunnerThreat(damage EV,
        ///     MobilityTier(printed speed), 0) - the M16 percent law with
        ///     the KNOWN operands only; range unknown reads 0 (absence is
        ///     never a penalty beyond the missing 10% share).
        /// Health does NOT price in (parity: card rows never price it in the
        /// race either) - it keeps breaking the reference tie-chain below,
        /// where printed values legitimately speak (proxy keys).
        public static Rational? ThreatBasis(FocusCandidate c, string posture)
        {
            if (c.BasisDice == null || c.BasisDice.Count == 0) return null;
            var dmg = VictoryHelpers.PrintedDamageEvExactColors(c.BasisDice);
            if (posture == "protect" || posture == "stall")
            {
                int band = c.BasisSpeed >= 0
                    ? HeroThreatModelV2.MobilityTier(c.BasisSpeed) : 1;
                return HeroThreatModelV2.RunnerThreat(dmg, band, 0);
            }
            if (posture == "attrition" || posture == "eliminate") return dmg;
            return null;                                  // deny: node rules
        }

        static Rational? EconOf(FocusCandidate c, string posture, string counter,
                                IList<string> defenderDefense, HeroCardTable table,
                                EngagementEffects engage = null,
                                Rational? attackerDamageEv = null)
        {
            // P88 (T. ruling 28.12.): the WOUND multiplier LEFT this seam.
            // The old x2 (finish economy + ERLEDBAR gate + woundAll special)
            // is retired; the new W = 1/3 (B1) rides the Klammer endpoint in
            // Rank as W x F x (B + Zuschlaege), so the wound cuts the SUM to a third
            // including Vergeltung/Ballung - symmetric flip of where the old
            // constant sat would have half-priced the additions too. The
            // attackerDamageEv parameter stays for caller parity; its old
            // gate died with the x2. woundAll's healthy-first ORDER stays in
            // the Compare slots untouched - there it is even in service of
            // the new direction.
            return ThreatOf(c, posture, defenderDefense, table, engage);
        }

        sealed class Row
        {
            public FocusCandidate C;
            // P88: hardness law value for this row (null = inert, race only).
            public Rational? F;
            public Rational? Threat;
            public Rational? Econ;
            // M15: threat operands (card rows only - PartsOf is card-based).
            public HeroThreatModelV2.ThreatParts? Parts;
            public List<object> Chip;
            public int? Druck;              // M11d strain surcharge (see Rank)
            public int? Unscharf;           // M11h fuzzy round-prior stage (see Rank)
            public int? Decke;              // M11h reachable ceiling U behind it
            public bool Reaktion;           // R-D reaktion key (see Rank)
            // S-D section-space reaction keys (concept positionierung v1
            // §10+§13.4, card t_c52dd34b): per-hero comparison signals on
            // the reactionHero pattern (FocusCandidate stays untouched).
            public bool Wachzone;
            public bool Vergeltung;
            // S-E supporter mask-trust key (Z6, card t_9dd56737): same
            // pattern - the hero in the supporter's trusted own section.
            public bool Maskenvertrauen;
        }

        /// Lexicographic compare of two rows, DESC (a before b => -1).
        /// woundAll = the counter-law flag (wounded-focus fix): healthy-first.
        /// p87 = the new-law era (focusRung >= 4, T. rulings 27.12.): the reach
        /// partition leads the block and the reaktion/vergeltung head slots
        /// step down to the econ surcharge (the surcharge math runs in Rank,
        /// the slots here simply stay closed). false = the pinned old chain,
        /// every Bestands-Vektor bit-identical (Null-Law).
        static int Compare(Row a, Row b, bool woundAll, bool p87)
        {
            // 1. aim mark (public designation): marked first, then the most
            //    recently marked (the CURRENT designation, not an old one).
            if (a.C.Marked != b.C.Marked) return a.C.Marked ? -1 : 1;
            if (a.C.Marked)
            {
                int mr = b.C.MarkedRound.CompareTo(a.C.MarkedRound);
                if (mr != 0) return mr;
            }
            // 1a. P33-H4b ACHSEN-SCHLUESSEL (CONCEPT_missionsachse 2.1): the
            //     hero the mission's OWN win wiring names the attack axis
            //     leads directly behind the human's aim mark - "Fokus-
            //     Priorität wie Designation (explizit, nicht Text-Glück)":
            //     a public mission-file fact outranks every local round
            //     fact and the whole threat economy below. The caller masks
            //     the flag per activation (only the chase patterns carry
            //     it; guard/blocker run the BLOCK law instead). No axis
            //     candidate -> both rows false, slot inert, every pre-H4b
            //     vector byte-identical (Null-Law).
            if (a.C.AxisHunt != b.C.AxisHunt) return a.C.AxisHunt ? -1 : 1;
            // 1b. P87 REICHWEITEN-PARTITION (B8, T. rulings 27.12.): zuerst die
            //     nachweislich angreifbaren Helden, dann die eventuell
            //     angreifbaren, dann der Rest - innerhalb jedes Blocks laeuft
            //     die unveraenderte Kette. Nichts wird gestrichen, nur
            //     bewertet (Permutations-Gesetz). Ein Zeilenpaar mit
            //     (eine Seite -1) spaltet den Slot nie
            //     (fail-closed). p87 = false (fuer jede Rung < 4 und JEDEN
            //     Bestands-Vektor) laesst den Slot zu und oeffnet die alten
            //     Spitzen-Slots 1b/1d unten (Null-Law, bit-identisch).
            if (p87 && a.C.Reach >= 0 && b.C.Reach >= 0 && a.C.Reach != b.C.Reach)
                return a.C.Reach < b.C.Reach ? -1 : 1;
            // 1b-alt. R-D REAKTION (concept v1.2 §2.3, T.-Punkt 3a) — ab P87
            //     nur noch unterhalb von Rung 4 (B2): der Schuetze dieser Figur
            //     fuehrte hier direkt hinter Zielmarke und Achse; ab focusRung
            //     4 wirkt er als Oekonomie-Zuschlag (Rank, P87-Block). Ohne
            //     reactionHero: beide Zeilen false, Slot ohnehin inert.
            if (!p87 && a.Reaktion != b.Reaktion) return a.Reaktion ? -1 : 1;
            // 1c. S-D WACHZONE (concept positionierung v1 §10: "Wachzonen-
            //     Schluessel ... Ausnahme-Aktivierung laeuft auf der
            //     Reihenfolge-Ebene, das Ziel auf der Rank-Ebene"; §13.4
            //     slot law: Interrupt > Wachzone > Vergeltung): the hero
            //     factually working at the mission-critical object inside
            //     the activating guard's mask leads behind the fact-track
            //     reaktion, ahead of the counter law. Null key => inert.
            if (a.Wachzone != b.Wachzone) return a.Wachzone ? -1 : 1;
            // 1d-alt. S-D VERGELTUNG, mask track — ab P87 nur noch unterhalb
            //     von Rung 4 (B2/B5): der Masken-Verdacht fuehrte hier; ab
            //     focusRung 4 wirkt er als halber Oekonomie-Zuschlag (Rank).
            //     Der Fakt-Kanal steht eh immer nur allein (Resolver-Law:
            //     FAKT > MASKE), beide Signale sind im P87-Block Zuschlaege.
            if (!p87 && a.Vergeltung != b.Vergeltung) return a.Vergeltung ? -1 : 1;
            // 1e. S-E SUPPORTER-MASKEN-VERTRAUEN (Z6, card t_9dd56737): the
            //     supporter fires into his trust-gated own section - the hero
            //     factually anchored there leads the mask track. It rides
            //     behind the whole pinned trio (reaktion > wachzone >
            //     vergeltung stays verbatim, this key never enters it) and
            //     ahead of the Bedrohungs-Schaetzung (chip/economy), exactly
            //     the concept's "Feuer in die richtige Sektion statt
            //     Bedrohungs-Schaetzung". Null key => inert.
            if (a.Maskenvertrauen != b.Maskenvertrauen) return a.Maskenvertrauen ? -1 : 1;
            // 2a. WOUNDED-FOCUS FIX (T. 03.11, slot law corrected in the
            //     PlayerFinale playtest 15.11, EMPIRE1 r9): under a woundAll
            //     counter the sim's LEADING counter slot applies - "healthy
            //     BEATS wounded, every hit counts and counter progress is
            //     irreversible" (VictoryCounter.TargetValue woundAll law).
            //     It LEADS the whole counter block: the 03.11 header comment
            //     always documented it as the FIRST counter slot, but the
            //     same-day Player-19 carrier keys below silently moved in
            //     front of it. The finale proved the damage: three wounded
            //     heroes, Loku Kanoloa the last healthy one - and the army
            //     beat on the wounded carrier who had the newest engage-
            //     ment round instead of taking the fourth wound that WINS
            //     the mission. Counter progress is the win condition itself;
            //     the carrier keys below are threat estimation - estimation
            //     never outranks the win condition (same precedence the
            //     slot has over the chip: "must never pull the army back
            //     onto a wounded hero"). Without the woundAll counter this
            //     slot does not exist - the null-counter canon (carrier
            //     keys, finisher doctrine, key 4) stays bit-identical.
            if (woundAll && a.C.Wounded != b.C.Wounded)
                return a.C.Wounded ? 1 : -1;
            // 2b. counter block, threat estimation. M10b: an objective actor
            //     OUTRANKS the static role doctrine below - a hero who just
            //     did real mission damage is the live threat, ahead of any
            //     printed-role preference (only the human's aim mark, key 1,
            //     and under woundAll the healthy-first slot, override him).
            if (a.C.ObjectiveActor != b.C.ObjectiveActor)
                return a.C.ObjectiveActor ? -1 : 1;
            // Player-19 (T. 03.11): engaged-vs-engaged - the most recent
            // engagement leads (the door-crusher from two rounds ago yields
            // to the hero who just struck the mission figure). 0/0 rows (all
            // pre-Player-19 canon) keep the old fall-through order verbatim.
            if (a.C.ObjectiveActor && b.C.ObjectiveActor)
            {
                int er = b.C.EngagedRound.CompareTo(a.C.EngagedRound);
                if (er != 0) return er;
            }
            if (a.Chip != null || b.Chip != null)
            {
                int ck = CompareChip(a.Chip, b.Chip);
                if (ck != 0) return ck;
            }
            // 3. threat economy: posture-keyed printed value x wound economy,
            //    exact rationals. No-profile rows carry null -> they rank
            //    BELOW profiled rows on this key (unknown is not better).
            //    M10b OBJECTIVE ACTOR (pure curated rounds): the +1 above
            //    already moved him up this key; the tie-break fired at key 2.
            if (a.Econ != null || b.Econ != null)
            {
                int e = CompareEcon(a.Econ, b.Econ);
                if (e != 0) return e;
            }
            // 4. reference parity (no curated profile): P88 (T. ruling
            //    28.12.) flips the old finisher-doctrine remainder -
            //    HEALTHY first here too, the wounded hero retreats and is
            //    the worse target everywhere the new law speaks. This slot
            //    only ever fires for card-less, econ-tied rows (off-roster
            //    sim fixtures; the live roster always carries a card and
            //    meets W x F on the economy key above). Then M10a CAMPAIGN
            //    INVESTMENT (T. playtest 27.10): four
            //    expansion heroes share the neutral prior 10, so keys 1-3
            //    tie and the old chain fell straight to squad row - a
            //    predictable top-to-bottom kill queue. Items+skills from the
            //    campaign table are PUBLIC board data the Imperial player
            //    reads off the hero sheets: the better-equipped hero is
            //    objectively the bigger threat, so EquipmentIndex (weighted
            //    tier x cost) then AbilityIndex (xp sum) break the tie BEFORE
            //    any row order. (P88: the old "Wounded keeps priority
            //    (finisher doctrine)" line flipped with the doctrine -
            //    healthy leads the tie now.)
            if (a.C.Wounded != b.C.Wounded) return a.C.Wounded ? 1 : -1;
            var eqA = a.C.Profile != null ? a.C.Profile.EquipmentIndex : Rational.Zero;
            var eqB = b.C.Profile != null ? b.C.Profile.EquipmentIndex : Rational.Zero;
            int eq = eqB.CompareTo(eqA);                                   // desc
            if (eq != 0) return eq;
            int ab = (b.C.Profile != null ? b.C.Profile.AbilityIndex : 0)
                   .CompareTo(a.C.Profile != null ? a.C.Profile.AbilityIndex : 0);
            if (ab != 0) return ab;                                       // desc
            int ad = b.C.AttackDice.CompareTo(a.C.AttackDice);
            if (ad != 0) return ad;
            int hp = b.C.Health.CompareTo(a.C.Health);
            if (hp != 0) return hp;
            // 5. stable tie-chain: squad row left-to-right, then id.
            int row = a.C.SquadRow.CompareTo(b.C.SquadRow);
            if (row != 0) return row;
            return string.CompareOrdinal(a.C.HeroId ?? "", b.C.HeroId ?? "");
        }

        /// ChipKey = [int class, int runner, Rational ev] (HeroProfiles.cs
        /// port of the sim chip_key). Higher leads; missing chip loses.
        static int CompareChip(List<object> a, List<object> b)
        {
            if (a == null) return 1;
            if (b == null) return -1;
            for (int i = 0; i < a.Count && i < b.Count; i++)
            {
                object x = a[i], y = b[i];
                int c;
                if (x is Rational && y is Rational)
                    c = ((Rational)y).CompareTo((Rational)x);          // desc
                else if (x is Rational)
                    c = -1;                                            // number leads
                else if (y is Rational)
                    c = 1;
                else
                    c = Convert.ToInt32(y, System.Globalization.CultureInfo.InvariantCulture)
                      .CompareTo(Convert.ToInt32(x, System.Globalization.CultureInfo.InvariantCulture));
                if (c != 0) return c;
            }
            return b.Count.CompareTo(a.Count);
        }

        static int CompareEcon(Rational? a, Rational? b)
        {
            if (!a.HasValue) return 1;
            if (!b.HasValue) return -1;
            return b.Value.CompareTo(a.Value);                         // desc
        }

        /// Stable insertion sort (candidate sets are hero-sized; avoids the
        /// List.Sort instability question entirely - fairness demands the
        /// tie-chain in Compare to decide, nothing else).
        static List<T> StableSort<T>(List<T> input, Func<T, T, int> cmp)
        {
            var outp = new List<T>();
            foreach (var item in input)
            {
                int lo = 0, hi = outp.Count;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (cmp(outp[mid], item) <= 0) lo = mid + 1;
                    else hi = mid;
                }
                outp.Insert(lo, item);
            }
            return outp;
        }
    }
}
