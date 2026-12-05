// P33-H5 (T. 08.11, CONCEPT_drohungsbudget Sec.2 Stufe 2, card
// t_94d361bb): the Beschaffungs-Ranking. Instead of the strict sequence
// (reinforce-then-buy, always the most expensive card, never any saving)
// the tactical round-end popup ranks ALL legal actions in ONE list and
// lets public board facts decide the order.
//
// Laws encoded here (all deterministic, zero RNG, AppView facts only -
// the caller hands NOTHING the human at the table could not see):
//  * Null-Law (concept Sec.0/Sec.6): without ANY battle-zone fact Rank
//    answers null and the caller keeps today's strict sequence VERBATIM.
//    "fehlendes Fakt => kein Takt-Anspruch" is machine-pinned here, not
//    just by the popup gate - budget_rank.json case null_law_no_zones.
//  * Proximity: SectionGraph hop lower bound from the action's sections
//    to the nearest zone. The Loch-Gesetz holds (P33-H4): an unrecorded
//    route is NO CLAIM (never "far", never a penalty) - an unknown fact
//    contributes 0, it cannot push a rival behind.
//  * Achsen-Vorrang (controller order 07.11): the mission-axis zone
//    (H4b: rebel escape zone / axis actor section from the REAL victory
//    condition) is worth MORE than the feed zones - "nutze die
//    Achsen-Kampfzone als hohes Ziel-Sek-Gewicht".
//  * Urgency: losses x URG only for a reinforcement NEAR the fight
//    (<= 1 hop) - "verlustreichste Gruppe in Kampfnaehe".
//  * Posture weights (planPosture truth, concept Sec.3 "EINE Wahrheit"):
//    hunt (jagd)   -> buy bonus      (Neukauf-Waffenprioritaet)
//    defend (halten) -> reinforce + size (Verstaerkungs-/Groessenprioritaet)
//    Feed posture stays descriptive (H4 naming law) - the caller maps it
//    to hunt/defend only as the documented pre-plan fallback.
//  * Leash: a purchase landing on a section that holds own located groups
//    gets the support bonus (Stufe 3 leash law, lifted to the action
//    layer as the concept's "Friendly-Sektionen" input).
//  * P60 pointloser Supporter (T. 01.12., Player-44 CORE12 r4/r6: the
//    purchase law bought a third officer while none of the earlier ones
//    had anyone to lead): a SUPPORTER purchase (the caller sets
//    BudgetAction.Supporter from the printed Leader trait - a row fact,
//    never a name match) whose landing sections hold NO own group (leash
//    false) fails CLOSED - it is removed BEFORE the Spar/P57 stages, so a
//    dead candidate can never pull a real card into the Spar-Regel as
//    "naechste Kaufstufe" either. The card simply stays in the hand: if
//    the facts later give it something to lead, the next ranking may buy
//    it again (skip + rerank, the P41e Massive template; the printed
//    price is never re-priced). Inert in the dump window (the threat MUST
//    be spent there - then even a leaderless body pressures the board)
//    and never touches reinforcements.
//  * Spar-Regel (concept Stufe 2, Player-33 deficit 2 "kein Horizont"):
//    a HEAVY purchase (>= 3/5 of the account) that would leave the rest
//    BELOW the cheapest still-buyable card (naechste-Kaufstufe) AND that
//    does not block reaching a BIGGER card with next round's income is
//    held back - threat may not rot into an unusable remainder while a
//    bigger purchase is one round away. Sparen NIE im Dumpfenster
//    (dumpWindow true => the rule is inert) and NIE for reinforcements
//    (keeping a fighting group at strength is never "wasting").
//  * Tie law (P60 extended, T. 01.12., Player-44 r6: nine candidates all
//    scored 58 - identical section facts - and the name law alone let
//    "AT-ST" lead and a 2-cost officer slip into slot 2 ahead of a 5-cost
//    scout that would also have fit the purse): score, then kind
//    (reinforce before buy - the proven sequence - before hold), then
//    COST DESCENDING (DataStore's proven "the threat must not rot" law:
//    on equal facts the bigger card is the bigger claim, and the leftover
//    stays usable), then name Ordinal, then id Ordinal. Never a coin
//    flip; the hold action (score 0) can only outrank actions the
//    Spar-Regel pushed negative.
using System;
using System.Collections.Generic;

namespace TacticalAI.Core
{
    /// <summary>One candidate procurement action (the caller fills the
    /// facts; Rank fills AxisDist/ZoneDist/Leash/Score/Spared). Sections =
    /// where the action happens: a reinforcement's ENTRY sections (deploy
    /// ledger - the honest last-seen law), a purchase's fresh valid DP
    /// sections (where the landing could go). Empty list = no location
    /// fact, the proximity stages stay inert for this action.</summary>
    public sealed class BudgetAction
    {
        public string Kind;           // "buy" | "reinforce"
        public string Id;             // card id (unique among the actions)
        public string Name;
        public int Cost;              // the affordability law's cost
                                      // (buy: DeployCost, reinforce: Max(1,rcost))
        public int Losses;            // reinforce: dead figures (public signals,
                                      // caller takes the max - never a sum)
        public int Size;              // reinforce: currentSize; buy: card.size
        public int Firepower;         // printed attack dice (row fact; the
                                      // score itself does NOT weigh it)
        public int Speed;             // P57 buy fact: printed card speed
                                      // (0/unknown => the arrival stage is
                                      // inert for this row, Loch-Gesetz)
        public bool Supporter;        // P60 buy fact: caller read the
                                      // printed Leader trait (data-truth
                                      // traits lane, never a name match).
                                      // A supporter WITHOUT leash fails
                                      // CLOSED - nothing to lead at the
                                      // landing sections.
        public bool SupporterElite;   // P69a buy fact (T. ruling 05.12.,
                                      // Player-19 Bespin r4): the caller read
                                      // the PRINTED ELITE command (Executive
                                      // Order / DG006 belt) on this supporter.
                                      // The supporter cap exempts exactly
                                      // this row while plain supporters live.
        public int ArrivalDist = -1;  // P57 buy fact: caller-measured hop
                                      // lower bound from the row's Sections
                                      // (fresh DPs) to the fight anchor;
                                      // -1 = no claim (then axis/zone
                                      // distances serve as the yardstick)
        public readonly List<string> Sections = new List<string>();

        // ---- filled by Rank ------------------------------------------------
        public int AxisDist = -1;     // -1 = no claim (Loch-Gesetz)
        public int ZoneDist = -1;
        public bool Leash;
        public bool Spared;
        public bool ArrivalBlocked;   // P57: could not reach the fight in
                                      // the remaining rounds at printed
                                      // speed - demoted, see Anfahrt law
        public int Score;

        public string Dump()
        {
            return Kind + " " + (Id ?? "")
                   + " cost=" + Cost
                   + " axis=" + (AxisDist < 0 ? "-" : AxisDist.ToString())
                   + " zone=" + (ZoneDist < 0 ? "-" : ZoneDist.ToString())
                   + " leash=" + (Leash ? "1" : "0")
                   + " losses=" + Losses
                   + " size=" + Size
                   + " spare=" + (Spared ? "1" : "0")
                   // P57 forensics markers, conditional so every pre-P57
                   // line stays byte-identical (playtest-log continuity):
                   + (Speed > 0 ? " spd=" + Speed : "")
                   + (ArrivalDist >= 0 ? " arr=" + ArrivalDist : "")
                   + (ArrivalBlocked ? " blocked=1" : "")
                   // P60 marker, same conditional law: absent = pre-P60
                   + (Supporter ? " sup=1" : "")
                   // P69a marker, same conditional law (vector canon stays
                   // byte-identical): absent = not an elite supporter row.
                   + (SupporterElite ? " supE=1" : "")
                   + " score=" + Score;
        }
    }

    /// <summary>The deterministic action ranking (concept Sec.2 Stufe 2).
    /// Pure function: same inputs, same order, no RNG.</summary>
    public static class BudgetPlanner
    {
        // Documented weight table - every value is pinned by a vector in
        // budget_rank.json, so a retune must re-read the playtest, not
        // silently drift.
        public const int AxisNear = 40, AxisRing = 28, AxisFar = 12;
        public const int ZoneNear = 30, ZoneRing = 21, ZoneFar = 9;
        public const int UrgencyPerLoss = 5;
        public const int HuntBuyBonus = 15;
        public const int DefendReinforceBonus = 15;
        public const int DefendSizeWeight = 2;
        public const int LeashBonus = 8;
        // Heavy purchase: 5*COST >= 3*THREAT (integer math, no rounding).
        public const int HeavyNumerator = 5, HeavyDenominator = 3;
        // Big enough to drop any real score below the hold action (0).
        public const int SparePenalty = 400;

        public const string KindBuy = "buy";
        public const string KindReinforce = "reinforce";
        public const string KindHold = "hold";
        public const string PostureHunt = "hunt";
        public const string PostureDefend = "defend";

        // kind rank for the tie law: reinforce before buy before hold.
        static int KindRank(string kind)
        {
            if (kind == KindReinforce) return 0;
            if (kind == KindBuy) return 1;
            return 2;   // hold / anything unrecognized
        }

        /// <summary>Rank all legal actions, best first. The hold action
        /// (score 0, Kind "hold", empty ids) is appended and part of the
        /// returned order - the caller stops consuming AT the hold row.
        ///
        /// graph null OR both zone lists empty => NULL: no battle-zone
        /// fact exists, the Null-Law sends the caller back to the strict
        /// sequence (bit-identical legacy order).
        /// posture: PostureHunt / PostureDefend / "" (inert); any other
        /// token is treated like "" (honest: unknown posture claims nothing).
        /// threat: the CURRENT account (before the popup's gain? no - the
        /// caller passes the value AFTER its threat gain, the same number
        /// the affordability laws read).
        /// projectedGain: the documented next-round income estimate
        /// (threatLevel (+1 landing)) - only ever used by the Spar-Regel's
        /// reachability test, never as a spendable value.
        /// futureHandCosts: DeployCost law costs of hand cards that are
        /// NOT affordable now - the bigger card the saving would reach.
        /// friendlySections: sections holding own located groups (entry
        /// ledger). null/empty => leash stage inert.
        /// roundsLeft (P57): the rounds still to be played AFTER this
        /// popup (roundLimit - currentRound; 0/unknown => the Anfahrt law
        /// stays inert - a mission without a clock claims no deadline).
        /// actions: junk rows fail CLOSED (null entries, unknown kinds,
        /// empty ids are skipped).</summary>
        public static List<BudgetAction> Rank(SectionGraph graph,
                                              IList<string> battleZones,
                                              IList<string> axisZones,
                                              IList<string> friendlySections,
                                              string posture,
                                              long threat, long projectedGain,
                                              bool dumpWindow,
                                              IList<BudgetAction> actions,
                                              IList<long> futureHandCosts,
                                              int roundsLeft = 0,
                                              bool ownSupporterAlive = false,
                                              bool ownEliteSupporterAlive = false)
        {
            // ------------------------------------------------- Null-Law gate
            if (graph == null) return null;
            bool anyFact = false;
            if (battleZones != null)
                foreach (var z in battleZones)
                    if (!string.IsNullOrEmpty(z)) { anyFact = true; break; }
            if (!anyFact && axisZones != null)
                foreach (var z in axisZones)
                    if (!string.IsNullOrEmpty(z)) { anyFact = true; break; }
            if (!anyFact) return null;

            if (actions == null) return null;
            var list = new List<BudgetAction>();
            foreach (var a in actions)
            {
                if (a == null || string.IsNullOrEmpty(a.Id)) continue;
                if (a.Kind != KindBuy && a.Kind != KindReinforce) continue;
                list.Add(a);
            }

            // --------------------------------------------------- score parts
            foreach (var a in list)
            {
                a.AxisDist = Distance(graph, axisZones, a.Sections);
                a.ZoneDist = Distance(graph, battleZones, a.Sections);
                a.Leash = a.Kind == KindBuy && SectionHit(a.Sections, friendlySections);

                int s = ProximityWeight(a.AxisDist, AxisNear, AxisRing, AxisFar)
                      + ProximityWeight(a.ZoneDist, ZoneNear, ZoneRing, ZoneFar);

                bool near = (a.AxisDist >= 0 && a.AxisDist <= 1)
                         || (a.ZoneDist >= 0 && a.ZoneDist <= 1);
                if (a.Kind == KindReinforce && a.Losses > 0 && near)
                    s += a.Losses * UrgencyPerLoss;

                if (posture == PostureHunt && a.Kind == KindBuy)
                    s += HuntBuyBonus;
                if (posture == PostureDefend && a.Kind == KindReinforce)
                    s += DefendReinforceBonus + a.Size * DefendSizeWeight;

                if (a.Leash) s += LeashBonus;
                a.Score = s;
            }

            // ------------------------------------------- P60 pointloser
            // Supporter (T. 01.12., Player-44 CORE12: three officers on
            // the board, each bought to lead figures that were not near
            // any landing point). A supporter purchase WITHOUT leash has
            // nothing to lead where it would land - it fails CLOSED here,
            // before the Spar-Regel and P57 read the row: a dead candidate
            // must not become anyone's "naechste Kaufstufe" and must not
            // occupy a landing slot a fighting card could use. Skip +
            // rerank exactly as the P41e Massive gate does on the caller
            // side: no cost math moves, the card stays in the hand, and
            // when the facts later give it figures to lead the next
            // ranking buys it again. Inert in the dump window (the threat
            // MUST be spent - then a body still pressures); reinforcements
            // never carry the flag's consequence (leading is not the job
            // of keeping a standing group whole).
            if (!dumpWindow)
                list.RemoveAll(a => a.Kind == KindBuy && a.Supporter && !a.Leash);

            // ------------------------------------------- P69a Supporter-Kappe
            // (T. ruling 05.12., Player-19 Bespin r4: threat 14 on the clock,
            // an own officer already ALIVE on the board - and the shelf bought
            // the 2-cost officer AGAIN instead of saving toward a card that
            // could meet the threat. A second plain supporter leads nothing
            // the living one does not already lead: it is a zero-job repeat.)
            // CAP law over the supporter lane: while an own supporter is
            // alive, plain supporter buys are REMOVED from the shelf; the
            // ELITE supporter (printed Executive Order - it heads the
            // activation order on its own, a different printed job) is the
            // only exception while plain supporters live. An own ELITE
            // supporter alive caps every supporter buy. Facts are the
            // caller's board read (alive = currentSize > 0, undefeated side
            // of the deploy ledger); both false => the law is inert and the
            // P60 lane alone runs, bit-identical. Inert in the dump window
            // (the threat MUST be spent - then a leading body still counts).
            // Same skip+rerank shape as P60: no cost math moves, the card
            // stays in the hand; when the board facts change the next
            // ranking re-reads it.
            if (!dumpWindow && (ownSupporterAlive || ownEliteSupporterAlive))
                list.RemoveAll(a => a.Kind == KindBuy && a.Supporter &&
                    (ownEliteSupporterAlive ||
                     (ownSupporterAlive && !a.SupporterElite)));

            // ---------------------------------------------------- Spar-Regel
            // Cheapest other buy cost = the "naechste Kaufstufe" the rest
            // must not fall below. Bigger-card reachability uses the SAME
            // affordability law the caller built the candidates with.
            if (!dumpWindow && threat > 0)
            {
                foreach (var a in list)
                {
                    if (a.Kind != KindBuy) continue;
                    if ((long)HeavyNumerator * a.Cost < (long)HeavyDenominator * threat)
                        continue;                               // not heavy
                    long rest = threat - a.Cost;
                    long restCost = CheapestOtherBuy(list, a);
                    if (restCost < 0 || rest >= restCost) continue;
                    if (!BiggerReachable(list, futureHandCosts, a, threat, projectedGain))
                        continue;
                    a.Spared = true;
                    a.Score -= SparePenalty;
                }
            }

            // ---------------------------------------- P57 Anfahrtsgesetz
            // (T. 29.11., Player-43 CORE16: a speed-2 purchase landed with
            // two rounds left at hop-distance 9 from the fight anchor -
            // it could never act on the objective, while a fast card in
            // the same hand would have.) A purchase that can no longer
            // REACH the fight this mission is worse than one that can:
            // printed speed x roundsLeft vs. the best measured hop lower
            // bound (the caller's arrival fact, else the axis/zone
            // proximity distances). Blocked rows sink below every
            // REACHABLE non-spared buy - but never to or below the hold
            // row: a body on the board still pressures; the law orders,
            // it never starves the board. No claim = inert: unknown
            // speed, no measured route, no clock (roundsLeft 0) or the
            // dump window (threat MUST be spent) - Loch-Gesetz holds, an
            // unmeasured route is never "far". If nothing reachable
            // stands un-spared the floor is undefined and the law stays
            // inert too (all-blocked = buy with what you have). The seat
            // floor-1 must be a real slot above hold: floor < 2 leaves
            // no room -> inert (a reachable zero-score row already sits
            // at hold level; the buy-before-hold kind law keeps it
            // first). Known interaction, documented: a SPARED reachable
            // buy sits below hold and can therefore rank behind a
            // blocked buy - spending on a body then beats saving for a
            // bigger unit that is even further from the fight next
            // round. Runs after the Spar-Regel so the floor reads the
            // Spared flags; Rank recomputes scores from facts on every
            // call, so re-ranking stays deterministic.
            if (!dumpWindow && roundsLeft > 0)
            {
                var blocked57 = new List<BudgetAction>();
                int floor57 = -1;
                foreach (var a in list)
                {
                    if (a.Kind != KindBuy) continue;
                    // The anchor fact measures the fight the purchase is
                    // supposed to reach - when it exists it IS the
                    // yardstick (a merely close battle zone does not make
                    // a far objective reachable). Only without it the
                    // axis/zone proximity claims serve.
                    int d = a.ArrivalDist;
                    if (d < 0 && a.AxisDist >= 0) d = a.AxisDist;
                    if (d < 0 && a.ZoneDist >= 0) d = a.ZoneDist;
                    if (d < 0 || a.Speed <= 0) continue;    // no claim: never blocks
                    if ((long)roundsLeft * a.Speed < d) blocked57.Add(a);
                    else if (!a.Spared && (floor57 < 0 || a.Score < floor57))
                        floor57 = a.Score;
                }
                if (floor57 >= 2)
                    foreach (var a in blocked57)
                    {
                        a.ArrivalBlocked = true;
                        int dem = a.Score < floor57 ? a.Score : floor57 - 1;
                        a.Score = dem > 0 ? dem : 1;
                    }
            }

            // ------------------------------------------------------ total law
            // The hold action JOINS the sort at score 0: "sparen und nichts
            // tun" is a real option, and only Spar-penalised actions fall
            // BEHIND it. Appending it after the sort would make the penalty
            // cosmetically invisible (own-harness caught this, run #2).
            list.Add(new BudgetAction { Kind = KindHold, Id = "", Name = "" });
            list.Sort((x, y) =>
            {
                if (x.Score != y.Score) return x.Score > y.Score ? -1 : 1;
                int kr = KindRank(x.Kind) - KindRank(y.Kind);
                if (kr != 0) return kr;
                // P60 tie law: equal facts, equal posture - the bigger
                // card claims first ("the threat must not rot", the
                // proven GetStrictDeployable law): the leftover after the
                // big card stays spendable at the next rank, while the
                // cheap-first order used to strand the account on trinkets.
                if (x.Cost != y.Cost) return x.Cost > y.Cost ? -1 : 1;
                int n = string.Compare(x.Name ?? "", y.Name ?? "", StringComparison.Ordinal);
                if (n != 0) return n;
                return string.Compare(x.Id ?? "", y.Id ?? "", StringComparison.Ordinal);
            });
            return list;
        }

        // Nearest recorded hop distance from any of the action's sections
        // to any zone. -1 = no claim (no sections, no graph route). The
        // Loch-Gesetz: unmeasured routes are skipped, NEVER counted as far.
        static int Distance(SectionGraph graph, IList<string> zones, IList<string> sections)
        {
            if (graph == null || zones == null || sections == null) return -1;
            int best = -1;
            foreach (var s in sections)
            {
                if (string.IsNullOrEmpty(s)) continue;
                foreach (var z in zones)
                {
                    if (string.IsNullOrEmpty(z)) continue;
                    int d = graph.DistanceLowerBound(s, z);
                    if (d < 0) continue;
                    if (best < 0 || d < best) best = d;
                }
            }
            return best;
        }

        static int ProximityWeight(int dist, int near, int ring, int far)
        {
            if (dist < 0) return 0;             // no claim contributes 0
            if (dist == 0) return near;
            if (dist == 1) return ring;
            return far;
        }

        static bool SectionHit(IList<string> sections, IList<string> set)
        {
            if (sections == null || set == null) return false;
            foreach (var s in sections)
                if (!string.IsNullOrEmpty(s))
                    foreach (var f in set)
                        if (string.Equals(s, f, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Cheapest buy cost among the OTHER candidates (the cheapest thing
        // still buyable from the leftover). None => -1 => no saving stage.
        static long CheapestOtherBuy(List<BudgetAction> list, BudgetAction self)
        {
            long best = -1;
            foreach (var b in list)
            {
                if (b.Kind != KindBuy || ReferenceEquals(b, self)) continue;
                if (best < 0 || b.Cost < best) best = b.Cost;
            }
            return best;
        }

        // Saving must aim at something: a card BIGGER than the deferred
        // purchase that the NEXT round's income could pay for. Candidates
        // already affordable now trivially qualify (income only grows);
        // not-yet-affordable hand costs qualify up to threat + projectedGain.
        static bool BiggerReachable(List<BudgetAction> list, IList<long> futureHandCosts,
                                    BudgetAction self, long threat, long projectedGain)
        {
            foreach (var b in list)
            {
                if (b.Kind != KindBuy || ReferenceEquals(b, self)) continue;
                if (b.Cost > self.Cost) return true;
            }
            if (futureHandCosts != null)
                foreach (var c in futureHandCosts)
                    if (c > self.Cost && c <= threat + projectedGain) return true;
            return false;
        }
    }
}
