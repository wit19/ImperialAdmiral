// Port of sim/order_plan.py — OrderPlanner, concept 3.4.1 (v3.8): the round's
// activation order as a tactical plan, replacing the legacy dice-determined
// chance order.
//
// Fairness law (3.4.1): the plan is a PERMUTATION of the living groups -
// every group exactly once, never more. The planner may only use
//
// * printed strength (DeploymentCard dice/HP/speed/size - cards.py),
// * the Einsatzwert from Posture / Pattern / Belief (public posture is
//   public game state per M2a.1; zone beliefs are AppView-sanctioned;
//   hero-ring beliefs from sim.belief.ActivationInference are zone bands,
//   never coordinates),
// * the Instruktions-Ledger (the App as command authority owns the groups'
//   own Soll-Positions - 3.3.3 Nr. 2b).
//
// Strength-efficiency matrix (Staerke-Effizienz-Matrix): printed value x
// Einsatzwert - printed damage EV x remaining vitality (attrition, 3.3.3
// Nr. 2b side effect) x posture-fit of the pattern x proximity of known
// rebels (ring zones / contested zone).
//
// Synergy-chain hard slots (stable moves over the efficiency order, each one
// logged in the order card's why-text):
//     buff_before_receiver            support before its attack receivers
//     blocker_before_attached_attack  blocker before attackers it covers
//     deploy_before_intercept         fresh arrival before its interceptors
//     finisher_last                   highest damage potential activates last
//                                     - EXCEPT the P50 attack-window law: a
//                                       candidate with a hero ring believed
//                                       in its OWN zone stays at its lifted
//                                       rank and strikes when it activates
//
// Skill binding (concept 6, NO new RNG pot): the planner consumes the skill
// rng handed in by the caller (make_skill_rng stream) and reuses the T2b
// SkillProfile semantics:
//
//     S1  chance-free but plan-less: Aufstellungsreihenfolge (index), no
//         matrix, no chains - the old-app level, recognisable (§6 table)
//     S2  strength-efficiency order, chains still off
//     S3  chains + rough efficiency with seeded missers (miss_rate swap,
//         exactly two rng draws per round when the miss fires)
//     S4  chains + full efficiency + finisher-last, rare missers
//     S5  full chain optimisation, no missers; tempo law at full weight
//
// Determinism: no wall-clock, no own Random - PlanRound() is a pure function
// of its inputs plus the injected rng draws.
using System;
using System.Collections.Generic;

namespace TacticalAI.Core
{
    /// Mirrors Python's AssertionError raised by assert_permutation.
    public class AssertionError : Exception
    {
        public AssertionError(string message) : base(message) { }
    }

    /// Everything the planner may know about one living group (public or
    /// AppView-sanctioned only - never hidden hero coordinates).
    public sealed class GroupFacts
    {
        public string GroupId;
        public int Index;                       // deployment/index order (tiebreak)
        public string CardId;
        public string Name;
        public string Pattern;
        public int NAlive;
        public Rational VitalityFrac;           // remaining vitality / printed total
        public string Zone;                     // current zone id (belief label allowed); null = none
        public int? ArrivedRound;               // null: on board from mission start
        public bool IsHeavy;                    // Large/Massive base (printed size)
        public bool IsSwarm;                    // small + fast doctrine of many bodies
        // R-C: the App's public deployment priority flag (DeploymentCard.
        // priority == 1, the same fact the legacy random draw biases toward).
        // PlanRound NEVER reads it (canon untouched); ReactionOrder consumes
        // it ONLY inside the unknown-card block (fan imports without a
        // catalog entry), where it is the only ordering knowledge there is.
        public bool PriorityOne;
        // O-A supporter identity (concept offizier_supporter §2): the card
        // prints a command token and is not a field-commander exception
        // (DeploymentCard.Supporter, filled by the adapter from the catalog
        // card / printed lane). Default false keeps EVERY pre-O-A vector and
        // caller bit-identical; only OfficerDoctrine reads it.
        public bool Supporter;
        // Player-20 (T. 04.11): the PRINTED plain command token
        // (OfficerOrder WITHOUT OfficerExecOrder) grants only +2 movement —
        // real value, but too thin to earn the head of the activation order
        // ("von einem Angriff einer Truppe hat man viel mehr"). The elite
        // command (Executive Order = extra attack) keeps its chain slot.
        // Default false keeps every pinned vector and caller bit-identical.
        public bool MovementBuffOnly;
        // P66 (T. 03.12., Player-45 Ruling R5): the mission names this group
        // as CRITICAL ("Besiegt Weiss" class): defeating it moves the
        // scenario machinery (Player-22 critical fact channel). A VIP is NOT
        // a finisher - the finisher law assumes its gun survives to the tail
        // slot; for the enemy's victory objective the tail is an execution.
        // Default false = every pre-P66 vector bit-identical (Null-Law).
        public bool CriticalGroup;
        // P66 (T. 03.12., Player-45 Ruling R6): PRINTED elite command
        // (OfficerExecOrder). Only the Elite-Offizier earns the dying-
        // activation jump; every other supporter stays exactly as today.
        // Default false keeps every pinned vector (Null-Law).
        public bool EliteCommander;
        // P78 Kettenpflicht (T. ruling 19.12., playtest LOTHAL5): the card
        // PRINTS the chain comms ("Taktische Kommunikation"/"Tactical Comms"
        // - after your activation, a Death Trooper or LEADER group with
        // printed cost <= 6 may activate immediately; limit once per round).
        // CommsHolder = this group's card prints it; ChainTarget = this
        // group is a LEGAL chain target of somebody else's comms (printed
        // Death Trooper identity or the ANFÜHRER trait, printed cost <= 6).
        // Both lanes read the printed card (bridge helpers PrintedComms /
        // PrintedChainTarget, DG-id belt mirrors PrintedEliteCommand law).
        // Default false keeps EVERY pre-P78 vector and caller bit-identical
        // (Null-Law).
        public bool CommsHolder;
        public bool ChainTarget;

        public GroupFacts(string groupId, int index, string cardId, string name,
                          string pattern, int nAlive, Rational vitalityFrac,
                          string zone = null, int? arrivedRound = null,
                          bool isHeavy = false, bool isSwarm = false,
                          bool priorityOne = false, bool supporter = false,
                          bool movementBuffOnly = false,
                          bool criticalGroup = false, bool eliteCommander = false,
                          bool commsHolder = false, bool chainTarget = false)
        {
            GroupId = groupId;
            Index = index;
            CardId = cardId;
            Name = name;
            Pattern = pattern;
            NAlive = nAlive;
            VitalityFrac = vitalityFrac;
            Zone = zone;
            ArrivedRound = arrivedRound;
            IsHeavy = isHeavy;
            IsSwarm = isSwarm;
            PriorityOne = priorityOne;
            Supporter = supporter;
            MovementBuffOnly = movementBuffOnly;
            CriticalGroup = criticalGroup;
            EliteCommander = eliteCommander;
            CommsHolder = commsHolder;
            ChainTarget = chainTarget;
        }
    }

    public sealed class OrderSlot
    {
        public readonly string GroupId;
        public readonly int Rank;                       // 0-based activation rank
        public readonly List<string> Tags;              // hard-slot tags applied to this group
        public readonly string Why;                     // Begruendungs-String (German, public-safe)

        public OrderSlot(string groupId, int rank, List<string> tags, string why)
        {
            GroupId = groupId;
            Rank = rank;
            Tags = tags ?? new List<string>();
            Why = why;
        }

        public Dictionary<string, object> AsDict()
        {
            var tags = new List<object>();
            foreach (var t in Tags) tags.Add(t);
            return new Dictionary<string, object>
            {
                { "group", GroupId },
                { "rank", (long)Rank },
                { "tags", tags },
                { "why", Why },
            };
        }
    }

    public sealed class OrderPlan
    {
        public readonly int RoundNo;
        public readonly string Level;
        public readonly int IssuedTurn;                 // logical clock (no wall-clock time!)
        public readonly List<OrderSlot> Slots;
        public readonly string MissNote;                // seeded-misser annotation (S3/S4)

        public OrderPlan(int roundNo, string level, int issuedTurn,
                         List<OrderSlot> slots, string missNote = "")
        {
            RoundNo = roundNo;
            Level = level;
            IssuedTurn = issuedTurn;
            Slots = slots ?? new List<OrderSlot>();
            MissNote = missNote ?? "";
        }

        public List<string> GroupIds()
        {
            var outl = new List<string>();
            foreach (var s in Slots) outl.Add(s.GroupId);
            return outl;
        }

        public Dictionary<string, object> AsDict()
        {
            var order = new List<object>();
            foreach (var s in Slots) order.Add(s.GroupId);
            var reasons = new List<object>();
            foreach (var s in Slots) reasons.Add(s.AsDict());
            return new Dictionary<string, object>
            {
                { "round", (long)RoundNo },
                { "level", Level },
                { "ts_round", (long)RoundNo },
                { "ts_turn", (long)IssuedTurn },
                { "order", order },
                { "miss", MissNote },
                { "reasons", reasons },
            };
        }

        /// Leak-audit safe public order card (no banned tokens, only groups
        /// that are already on the board). German string byte-exact against
        /// the order_plan.json "public" rows.
        public string PublicLine(Dictionary<string, string> names)
        {
            var seqParts = new List<string>();
            var whyParts = new List<string>();
            foreach (var s in Slots)
            {
                string n = names != null && names.TryGetValue(s.GroupId, out var v) ? v : s.GroupId;
                seqParts.Add(n);
                whyParts.Add(n + ": " + s.Why);
            }
            return "Reihenfolge-Karte (Stufe " + Level + "): " + string.Join(" > ", seqParts) +
                   " | " + string.Join("; ", whyParts);
        }
    }

    /// GroupFacts + the printed damage EV of its ALIVE figures (exact
    /// Rational - the matrix never touches float dice).
    public sealed class GroupFactsWithEv
    {
        public readonly GroupFacts Facts;
        public readonly Rational PrintedEvTotal;

        public GroupFactsWithEv(GroupFacts facts, Rational printedEvTotal)
        {
            Facts = facts;
            PrintedEvTotal = printedEvTotal;
        }
    }

    public static class OrderPlanner
    {
        /// Posture-fit table (concept 3.4.1 "Einsatzwert aus Posture/Pattern").
        /// Printed strength is multiplied by the doctrine fit of the pattern;
        /// values are curated (documented in docs/balance_sim.md),
        /// deterministic.
        public static readonly Dictionary<string, Dictionary<string, Rational>> PostureFit =
            new Dictionary<string, Dictionary<string, Rational>>
        {
            { "eliminate", new Dictionary<string, Rational> {
                { "aggressive", new Rational(3, 2) }, { "hunter", new Rational(7, 5) },
                { "ambusher", new Rational(11, 10) }, { "support", new Rational(9, 10) },
                { "blocker", new Rational(4, 5) }, { "guard", new Rational(3, 5) } } },
            { "stall", new Dictionary<string, Rational> {
                { "blocker", new Rational(3, 2) }, { "guard", new Rational(7, 5) },
                { "ambusher", new Rational(11, 10) }, { "support", Rational.One },
                { "hunter", new Rational(9, 10) }, { "aggressive", new Rational(4, 5) } } },
            { "protect", new Dictionary<string, Rational> {
                { "guard", new Rational(3, 2) }, { "blocker", new Rational(13, 10) },
                { "support", new Rational(13, 10) }, { "ambusher", new Rational(9, 10) },
                { "hunter", new Rational(4, 5) }, { "aggressive", new Rational(7, 10) } } },
            { "deny", new Dictionary<string, Rational> {
                { "hunter", new Rational(3, 2) }, { "ambusher", new Rational(13, 10) },
                { "aggressive", new Rational(11, 10) }, { "guard", Rational.One },
                { "blocker", new Rational(9, 10) }, { "support", Rational.One } } },
        };
        public static readonly Rational DefaultFit = Rational.One;

        /// Groups whose activation consumes an attack (receiver of buffs,
        /// attacker that a blocker "attaches" to, candidate finisher).
        public static readonly string[] AttackPatterns = { "aggressive", "hunter" };
        /// The order in which the planner names hard slots (deterministic).
        /// Player-24: "receiver_before_buff" rides beside buff_before_receiver -
        /// which of the two an ELITE supporter earns is the CommandTiming
        /// payload decision (Bewegungs- vs. Angriffs-Nutzlast), not a choice
        /// of the chain any more.
        public static readonly string[] HardSlots =
            { "buff_before_receiver", "receiver_before_buff",
              "blocker_before_attached_attack",
              "deploy_before_intercept", "finisher_last" };

        static bool IsAttackPattern(string pattern)
        {
            return pattern == "aggressive" || pattern == "hunter";
        }

        public static GroupFactsWithEv WithEv(GroupFacts facts, DeploymentCard card,
                                             Rational attackEvBonus = default)
        {
            var ev = Dice.PrintedEv(card);
            // M12d: the printed-strength hook adds to the SAME printed-EV
            // yardstick the ORD decks calibrate with (no new scale).
            if (attackEvBonus.Num != 0) ev += attackEvBonus;
            return new GroupFactsWithEv(facts, ev * facts.NAlive);
        }

        // -- P54 Sterbefenster-Gesetz (T. 28.11., Player-42.log r3 JABBA16) ----
        // A group whose own remaining vitality has fallen to a quarter or
        // below AND whose printed damage EV still sits in the field's top
        // half (2 x ev >= field max) loses its strike window with the heroes'
        // NEXT activation (activations interleave - P50 law ground). It must
        // therefore come to action BEFORE the candidates that can wait, both
        // in the reaction overlay (ReactionOrder comparator, between class
        // and seq) and in the basis buff chain (ApplySlotBuff never lets a
        // supporter jump ahead of a receiver with a closing window; behind
        // stands = law already satisfied, quiet).
        // Fairness-clean: own wound state is own-card state (public to the
        // imperial player - the damage wheels the tracker already shows) and
        // printed EV is printed strength. NO hero information involved. The
        // sign question is answered lawfully here: P55 (T. 28.11. Regelfakt)
        // removed the old attrition discount - wounds never reduce firepower
        // - so the Sterbefenster is the ONE lawful vitality effect on the
        // basis order:
        // it LIFTS the turn of a dying group whose damage is perishable.
        // Unknown-card candidates have no EV -> never lifted ("unknown is
        // never better" law). Degenerate fields (max EV zero = nobody can
        // damage) never lift: the law speaks of Schadens-EV only.
        public static readonly Rational DyingVitalityMax = new Rational(1, 4);

        public static bool DyingWindow(GroupFacts f, Rational ev, Rational fieldMaxEv)
        {
            if (f == null || fieldMaxEv <= Rational.Zero) return false;
            if (f.VitalityFrac > DyingVitalityMax) return false;
            return ev + ev >= fieldMaxEv;
        }

        public static Rational FieldMaxEv(IEnumerable<GroupFactsWithEv> ws)
        {
            var max = Rational.Zero;
            foreach (var w in ws)
                if (w.PrintedEvTotal > max) max = w.PrintedEvTotal;
            return max;
        }

        /// Staerke-Effizienz-Matrix: printed value x Einsatzwert.
        ///
        /// printed damage EV x posture-fit
        /// (+ ring proximity x1.25, + contested-zone x1.15,
        ///  tempo law: heavy bonus / swarm discount).
        /// P55: NO vitality term - wounds never reduce firepower (Regelfakt,
        /// T. 28.11.); timing of dying-but-dangerous groups is DyingWindow.
        public static Rational Efficiency(GroupFactsWithEv w, string posture,
                                         HashSet<string> ringZones, string contestZone,
                                         Dictionary<string, int> threatDist = null)
        {
            var f = w.Facts;
            var fit = DefaultFit;
            Dictionary<string, Rational> row;
            if (posture != null && PostureFit.TryGetValue(posture, out row))
            {
                Rational v;
                if (row.TryGetValue(f.Pattern, out v)) fit = v;
            }
            // P55 (T. 28.11. Regelfakt): wounds NEVER reduce firepower -
            // imperial AND rebel. Vitality is durability and the Sterbefenster
            // signal (P54), never a damage scaler; the old attrition weight
            // (1/2 + 1/2 x VitalityFrac, 3.3.3 Nr.2b) delayed a group's own
            // turn while its dice pool stayed whole - the "watch the heavy
            // die waiting" law it imitated does not exist in the rules.
            var eff = w.PrintedEvTotal * fit;
            if (ringZones != null && ringZones.Count > 0 &&
                f.Zone != null && ringZones.Contains(f.Zone))
            {
                // a hero ring was inferred around this group's area: targets are
                // within reach NOW -> shoot before they move again
                eff = eff * new Rational(5, 4);
            }
            if (!string.IsNullOrEmpty(contestZone) && f.Zone == contestZone)
                eff = eff * new Rational(23, 20);
            // M14f Naehesuch (T. 07.11 R2=b: "der GM zieht benachbarte
            // Truppen in die Schlacht und ueberbrueckt nur bewusst
            // Distanz"): a group whose trusted own section sits ONE lower-
            // bound step from the reaction zone activates ahead - it is
            // already on the way. dist 0 needs no extra lift (the ring/
            // contest weights above carry it); dist -1 means NO knowledge
            // and stays NEUTRAL - never "far"; dist >= 2 is not punished
            // (bonus-only law, the playtest sharpens it). ONE fixed lift,
            // never a ladder of stacked zone bonuses (M11h combination
            // law).
            if (threatDist != null && f.GroupId != null)
            {
                int d;
                if (threatDist.TryGetValue(f.GroupId, out d) && d == 1)
                    eff = eff * new Rational(11, 10);
            }
            // tempo law: heavies first when they are not waiting on a blocker;
            // swarms follow the heavy shots (they clear doors/positions)
            if (f.IsHeavy)
                eff = eff + (w.PrintedEvTotal + Rational.One) * new Rational(2, 5);
            if (f.IsSwarm)
                eff = eff - eff * new Rational(1, 8);
            return eff;
        }

        /// Build the round's activation order card.
        ///
        /// groups      : every LIVING imperial group exactly once
        /// cards       : card_id -> DeploymentCard (printed values only)
        /// posture     : current public posture ('eliminate'/'stall'/...)
        /// skill       : SkillProfile or null (reference path; strings resolve
        ///               via SkillProfile.Resolve)
        /// rng         : the caller's skill rng (make_skill_rng stream) - the
        ///               planner never owns a Random of its own
        /// ringZones   : zone ids carrying a hero-ring belief (belief.py output)
        /// contestZone : zone id the doctrine currently contests (public/belief)
        /// counter     : active VictoryCounter (colors the finisher-last why;
        ///               P51 - no counter exempts the P50 attack window:
        ///               woundAll books wounds as they land, so its biggest
        ///               damage source strikes as early as it can)
        public static OrderPlan PlanRound(int roundNo, List<GroupFacts> groups,
                                          Dictionary<string, DeploymentCard> cards,
                                          string posture, SkillProfile skill, IRandom rng,
                                          int issuedTurn = 0,
                                          IEnumerable<string> ringZones = null,
                                          string contestZone = null,
                                          string counter = null,
                                          CardEffects cardEffects = null,
                                          // Player-24 (T. 04.11 Go): the
                                          // Befehlszeitpunkt table (CommandTiming);
                                          // null/absent = today's blind chain,
                                          // bit-identical canon (every pinned
                                          // order_plan vector runs untouched).
                                          Dictionary<string, CommandTimingDecision> commandTiming = null,
                                          // M14f Naehesuch (Stage B): group ->
                                          // lower-bound distance to the reaction
                                          // zone (SectionConsumers.ApplyThreatLadder
                                          // output). Null/empty = the plan is
                                          // bit-identical canon. Appended LAST:
                                          // every existing caller is positional.
                                          Dictionary<string, int> threatDist = null,
                                          // P66 (T. 03.12., Player-45 R4):
                                          // section -> proven one-hop
                                          // neighbours (ZoneBelief.
                                          // ZoneAdjacency, recorded edges
                                          // only). Given, the P50 attack
                                          // window widens to WEAPONS reach
                                          // over that map (a hero shooting
                                          // from the next section is IN
                                          // reach); null (every pre-P66
                                          // caller) keeps the own-zone-only
                                          // reading bit-identical.
                                          Dictionary<string, string[]> zoneAdjacency = null,
                                          // P67 (T. ruling 03.12., activation
                                          // doctrine): the hard attack cascade
                                          // (see ApplyAttackCascade). False
                                          // (every existing caller) = the
                                          // canon plan, bit-identical.
                                          bool attackCascade = false,
                                          // P68 (T. rulings 03.12.): zone ->
                                          // expected rebel damage (PlanZones
                                          // .ExpectedDamageByZone). With the
                                          // cascade on AND this table, Block
                                          // A sorts by the DEATH SENTENCE
                                          // and non-elite supporters sink to
                                          // the always-last sub-block. Null =
                                          // the P67 reading, bit-identical.
                                          Dictionary<string, Rational> expectedDamageByZone = null)
        {
            var prof = skill;                       // resolve_skill(skill)
            var level = prof != null ? prof.Level : "ref";
            if (groups == null || groups.Count == 0)
                return new OrderPlan(roundNo, level, issuedTurn, null, "");

            // M12d card hooks: MAX-once aggregated (CardEffects), null/neutral
            // -> every number below stays bit-identical to the pre-M12d canon.
            var cardBoost = cardEffects != null && cardEffects.OrderBoost > Rational.Zero
                ? cardEffects.OrderBoost : Rational.Zero;
            var cardEvBonus = cardEffects != null && cardEffects.AtkEvBonus > Rational.Zero
                ? cardEffects.AtkEvBonus : Rational.Zero;
            bool cardsFire = cardBoost > Rational.Zero || cardEvBonus > Rational.Zero;

            var weighted = new List<GroupFactsWithEv>();
            foreach (var g in groups)
                weighted.Add(WithEv(g, cards[g.CardId], cardEvBonus));

            var tags = new Dictionary<string, List<string>>();
            var why = new Dictionary<string, List<string>>();
            foreach (var w in weighted)
            {
                tags[w.Facts.GroupId] = new List<string>();
                why[w.Facts.GroupId] = new List<string>();
            }

            // P50: the ring feed drives the finisher attack-window law too,
            // OUTSIDE the matrix branch - build it once, up front. Empty or
            // null = no knowledge = today's laws, bit-identical canon.
            var ringSet = new HashSet<string>();
            if (ringZones != null) foreach (var z in ringZones) ringSet.Add(z == null ? null : z.ToString());

            // -- base order ----------------------------------------------------
            var order = new List<GroupFactsWithEv>(weighted);
            if (level == "S1" || prof == null)
            {
                // chance-free but plan-less: Aufstellungsreihenfolge (index order).
                SortStable(order, (a, b) => a.Facts.Index.CompareTo(b.Facts.Index));
                foreach (var w in order)
                    why[w.Facts.GroupId].Add("Standardreihenfolge (Aufstellung)");
            }
            else
            {
                // (ringSet built once above - shared with the finisher law)
                // M14f gate: the Naehesuch map is a tier-3 decision tool -
                // the ladder upstream fills it only for S3+, but a caller
                // that hands one in early still sees today's canon plan.
                var naheDist = (level == "S3" || level == "S4" || level == "S5")
                    ? threatDist : null;
                var effs = new Dictionary<string, Rational>();
                foreach (var w in weighted)
                {
                    var e0 = Efficiency(w, posture, ringSet, contestZone, naheDist);
                    // M12d activation-economy stage: printed extra-action /
                    // movement-point cards lift the owning side's groups by
                    // ONE fixed multiplier (MAX-once, never a sum - M11h
                    // combination law), announced in the public why-text.
                    effs[w.Facts.GroupId] = cardBoost > Rational.Zero ? e0 * cardBoost : e0;
                }
                // key = (-eff, -printed_ev_total, index) — stable tie chain
                SortStable(order, (a, b) =>
                {
                    int c = CompareDescending(effs[a.Facts.GroupId], effs[b.Facts.GroupId]);
                    if (c != 0) return c;
                    c = CompareDescending(a.PrintedEvTotal, b.PrintedEvTotal);
                    if (c != 0) return c;
                    return a.Facts.Index.CompareTo(b.Facts.Index);
                });
                foreach (var w in order)
                {
                    var e = effs[w.Facts.GroupId];
                    why[w.Facts.GroupId].Add(
                        "Staerke-Effizienz " + Py.F2(e.ToDouble()) +
                        " (W " + posture + ", Muster " + w.Facts.Pattern + ")");
                }
            }

            // -- S2 and S1: chains stay off --------------------------------------
            bool useChains = prof != null && (level == "S3" || level == "S4" || level == "S5");
            if (useChains)
            {
                ApplySlotBuff(order, tags, why, commandTiming);
                ApplySlotBlocker(order, tags, why);
                ApplySlotDeploy(order, tags, why, roundNo);
            }
            if (prof != null && (level == "S4" || level == "S5"))
            {
                // P67 (T. ruling 03.12., activation doctrine): the attack
                // cascade repartitions the remaining field BEFORE the
                // finisher/VIP law looks at it: provably attackable groups
                // (hero ring touches their zone - own section or PROVEN
                // one-hop, the P66 reach channel) form the hard head block,
                // ordered by wounds taken descending, then printed EV, then
                // index; everything else keeps the efficiency order intact.
                // Hard, not weighted (T.: "jede angriffsfähige Gruppe vor
                // jeder nicht-angriffsfähigen") - a heavy two sections away
                // never out-weighs a shooter at the hero's face. Every
                // special law that must ride above (chain head, deploy
                // head, blocker) already ran; VIP and finisher run right
                // behind and stay consistent by construction (the finisher
                // tail-pull lives in block B, the attackable finisher keeps
                // its P50 window place inside A, vip_early takes the head
                // over the whole cascade). Null-Law: flag off, ring
                // unknown or empty -> bit-identical canon plan.
                if (attackCascade)
                    ApplyAttackCascade(order, tags, why, ringSet, zoneAdjacency,
                                       expectedDamageByZone, cards);
                ApplySlotFinisher(order, tags, why, counter, ringSet, zoneAdjacency);
                // P66 (T. 03.12., Player-45 Ruling R5): the VIP law rides
                // right behind the finisher step (the two are exclusive by
                // law: a critical group is no finisher candidate).
                ApplySlotVip(order, tags, why, ringSet, zoneAdjacency);
            }

            // Player-24 after-slot follow law (T. 04.11 Go): the finisher
            // step can PULL the receiver out from under an after-decision
            // (receiver = strongest attacker = classic finisher candidate).
            // The Befehlszeitpunkt decision then re-anchors the supporter
            // directly behind the receiver — quiet re-move: tag + why were
            // recorded by the chain step and must not double-print.
            if (useChains && commandTiming != null && prof != null &&
                (level == "S4" || level == "S5"))
                ReapplyAfterSlots(order, tags, commandTiming);

            // M12d public announcement: whenever card hooks moved numbers,
            // EVERY group's order card names the owned cards (open book -
            // the deck state is public campaign data once chosen).
            if (cardsFire && cardEffects != null && cardEffects.CardIds.Count > 0)
                foreach (var w in weighted)
                {
                    tags[w.Facts.GroupId].Add("card_effects");
                    bool announced = false;
                    foreach (var s in why[w.Facts.GroupId])
                        if (s.StartsWith("Kartenwirkung")) announced = true;
                    if (!announced)
                        why[w.Facts.GroupId].Add(
                            "Kartenwirkung: Karten " + string.Join(", ", cardEffects.CardIds)
                            + " (Staerke +" + cardEvBonus +
                            (cardBoost > Rational.Zero
                                ? ", Effizienz x" + cardBoost : "") + ")");
                }

            // -- seeded missers (S3/S4): reuse the skill stream, no own pot -----
            string miss = "";
            if (prof != null && (level == "S3" || level == "S4") && rng != null && order.Count > 1)
            {
                double u = rng.NextUnit();
                if (u < prof.MissRate)
                {
                    // Python randrange(1, len) draws _randbelow(len-1) + 1
                    int k = 1 + rng.RandBelow(order.Count - 1);
                    var t = order[k - 1]; order[k - 1] = order[k]; order[k] = t;
                    miss = "Aussetzer (Stufe " + level + "): Rang " + k + "/" + (k + 1) + " vertauscht";
                    string a = order[k - 1].Facts.GroupId;
                    string b = order[k].Facts.GroupId;
                    tags[a].Add("missa_step");
                    tags[b].Add("missa_step");
                }
            }

            // Player-21 head-slot law (T. 05.11 playtest, extends the
            // Player-20 buff exemption): the plain +2-movement order NEVER
            // earns the head slot — not through the buff chain (ApplySlotBuff
            // exempts it) and not through base efficiency either. Player-21
            // log r1: DG004 reached PlanPos 0 on raw guard-fit score, which
            // breaks the same promise from the other side. Law: while the
            // head is a plain-buff supporter, swap it with the first
            // non-plain-buff group (the receiver leads; the officer keeps his
            // slot right where the swap frees it — still ahead of everyone
            // behind). Only plain-buff groups left -> head stands (the law
            // cannot outvote an all-officer order). Runs AFTER the missa step
            // and after finisher_last, so no later law can undo it; S1 index
            // canon untouched (old-app level stays the old-app level).
            if (prof != null && level != "S1" && order.Count > 1)
                while (order[0].Facts.Supporter && order[0].Facts.MovementBuffOnly)
                {
                    int j = 1;
                    while (j < order.Count && order[j].Facts.Supporter &&
                           order[j].Facts.MovementBuffOnly) j++;
                    if (j >= order.Count) break;
                    var head = order[0];
                    order[0] = order[j];
                    order[j] = head;
                    tags[head.Facts.GroupId].Add("plain_order_head_demoted");
                    why[head.Facts.GroupId].Add(
                        "Kopfplatz-Gesetz: die schlichte Bewegungsbefehls-Gruppe " +
                        "führt die Reihenfolge nie an");
                }

            var slots = new List<OrderSlot>();
            for (int i = 0; i < order.Count; i++)
            {
                var w = order[i];
                slots.Add(new OrderSlot(w.Facts.GroupId, i, tags[w.Facts.GroupId],
                                        string.Join(" | ", why[w.Facts.GroupId])));
            }
            return new OrderPlan(roundNo, level, issuedTurn, slots, miss);
        }

        /// Python sorted(): stable. List.Sort is unstable — sort index order out.
        static void SortStable<T>(List<T> list, Comparison<T> cmp)
        {
            var keys = new int[list.Count];
            for (int i = 0; i < list.Count; i++) keys[i] = i;
            Array.Sort(keys, (ia, ib) =>
            {
                int c = cmp(list[ia], list[ib]);
                return c != 0 ? c : ia.CompareTo(ib);
            });
            var sorted = new List<T>(list.Count);
            foreach (var i in keys) sorted.Add(list[i]);
            for (int i = 0; i < list.Count; i++) list[i] = sorted[i];
        }

        /// Python tuple key (-a, -b) descending order on Rationals.
        static int CompareDescending(Rational a, Rational b)
        {
            if (a > b) return -1;
            if (a < b) return 1;
            return 0;
        }

        /// Hard fairness gate: the plan is a permutation of the living groups.
        public static void AssertPermutation(OrderPlan plan, IEnumerable<string> livingGroupIds)
        {
            var got = plan.GroupIds();
            var wantList = new List<string>();
            foreach (var g in livingGroupIds) wantList.Add(g == null ? "null" : g.ToString());
            wantList.Sort(StringComparer.Ordinal);
            got.Sort(StringComparer.Ordinal);
            bool same = got.Count == wantList.Count;
            if (same)
                for (int i = 0; i < got.Count; i++)
                    if (got[i] != wantList[i]) { same = false; break; }
            if (!same)
                throw new AssertionError(
                    "order plan is not a permutation of the living groups: " +
                    "plan=" + Py.ListRepr(plan.GroupIds()) +
                    " living=" + Py.ListRepr(wantList));
        }

        // --- hard-slot moves (stable; each keeps the permutation property) ----
        // Identity equality on the GroupFactsWithEv objects mirrors Python's
        // list.index()/remove() on dataclass instances.

        static void MoveBefore(List<GroupFactsWithEv> order, GroupFactsWithEv mover,
                               GroupFactsWithEv anchor, Dictionary<string, List<string>> tags,
                               Dictionary<string, List<string>> why, string tag, string text)
        {
            if (ReferenceEquals(mover, anchor))
                return;                              // a group is never its own anchor
            int iM = IdentityIndexOf(order, mover);
            int iA = IdentityIndexOf(order, anchor);
            if (iM < iA)
                return;
            order.RemoveAt(iM);
            iA = IdentityIndexOf(order, anchor);
            order.Insert(iA, mover);
            if (!tags[mover.Facts.GroupId].Contains(tag))
                tags[mover.Facts.GroupId].Add(tag);
            why[mover.Facts.GroupId].Add(text);
        }

        /// Mirror of MoveBefore: the mover lands DIRECTLY behind the anchor.
        /// Already-immediate-follower = the slot law stands satisfied: no
        /// move, but tag + why are recorded the same way (the law must stay
        /// visible in ExplainFor, and the pinned canon never sees this path).
        static void MoveAfter(List<GroupFactsWithEv> order, GroupFactsWithEv mover,
                              GroupFactsWithEv anchor, Dictionary<string, List<string>> tags,
                              Dictionary<string, List<string>> why, string tag, string text)
        {
            if (ReferenceEquals(mover, anchor))
                return;                              // a group is never its own anchor
            int iM = IdentityIndexOf(order, mover);
            int iA = IdentityIndexOf(order, anchor);
            if (iM == iA + 1)
            {
                if (!tags[mover.Facts.GroupId].Contains(tag))
                    tags[mover.Facts.GroupId].Add(tag);
                why[mover.Facts.GroupId].Add(text);
                return;
            }
            order.RemoveAt(iM);
            iA = IdentityIndexOf(order, anchor);
            order.Insert(iA + 1, mover);
            if (!tags[mover.Facts.GroupId].Contains(tag))
                tags[mover.Facts.GroupId].Add(tag);
            why[mover.Facts.GroupId].Add(text);
        }

        static int IdentityIndexOf(List<GroupFactsWithEv> list, GroupFactsWithEv item)
        {
            for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], item)) return i;
            return -1;
        }

        /// buff_before_receiver: every support group acts before the attack
        /// groups it would buff (receiver = first aggressive/hunter in order).
        /// Playtest Player-20 (T. 04.11): a group whose PRINTED command is
        /// the plain +2-movement order (MovementBuffOnly) is EXEMPT — that
        /// buff never earns the head of the order. Elite command and every
        /// non-officer support pattern keep the chain untouched.
        /// Player-24 (T. 04.11 Go): when the bridge feeds a CommandTiming
        /// decision for an elite supporter, the blind "first receiver" anchor
        /// is REPLACED by the named receiver and the slot follows the
        /// payload: before = movement leg extends the receiver's reach, after
        /// ("receiver_before_buff") = the interrupt pays a second attack once
        /// the receiver has activated. No decision for the group = the blind
        /// law, bit-identical to the pinned canon.
        static void ApplySlotBuff(List<GroupFactsWithEv> order,
                                  Dictionary<string, List<string>> tags,
                                  Dictionary<string, List<string>> why,
                                  Dictionary<string, CommandTimingDecision> timing = null)
        {
            var receivers = Filter(order, w => IsAttackPattern(w.Facts.Pattern));
            if (receivers.Count == 0)
                return;
            var firstReceiver = receivers[0];
            // P54 Sterbefenster anchor (T. 28.11., Player-42.log r3): the
            // first receiver whose own window is closing (DyingWindow on the
            // SAME field-max yardstick the overlay comparator uses). While
            // one exists, no supporter may sit AHEAD of it - support a group
            // that may not survive to its turn is wasted, and the receiver's
            // perishable damage outranks the buff either way.
            var maxEv = FieldMaxEv(order);
            GroupFactsWithEv dyingReceiver = null;
            foreach (var r in receivers)
                if (DyingWindow(r.Facts, r.PrintedEvTotal, maxEv)) { dyingReceiver = r; break; }
            foreach (var w in Filter(order, x => x.Facts.Pattern == "support" &&
                                                 !x.Facts.MovementBuffOnly))
            {
                CommandTimingDecision d = null;
                GroupFactsWithEv rec = null;
                if (timing != null && timing.TryGetValue(w.Facts.GroupId, out d) && d != null)
                {
                    foreach (var cand in receivers)
                        if (string.Equals(cand.Facts.GroupId, d.ReceiverGroup,
                                          StringComparison.Ordinal))
                        { rec = cand; break; }
                }
                if (d == null || rec == null)
                {
                    // P54: dying receiver present -> the chain re-anchors
                    // BEHIND it instead of jumping ahead of the field. A
                    // supporter that already sits behind stands quiet
                    // (no tag, no move - same table discipline as the
                    // satisfied MoveBefore).
                    if (dyingReceiver != null)
                    {
                        if (IdentityIndexOf(order, w) < IdentityIndexOf(order, dyingReceiver))
                            MoveAfter(order, w, dyingReceiver, tags, why,
                                      "sterbefenster_receiver_first",
                                      "Sterbefenster-Gesetz: der Empfaenger mit dem " +
                                      "schliessenden Fenster schlaegt zuerst - " +
                                      "der Support tritt hinter ihn zurueck");
                        continue;
                    }
                    MoveBefore(order, w, firstReceiver, tags, why, "buff_before_receiver",
                               "Buff zuerst: Staerkt die Angreifer dieser Runde");
                    continue;
                }
                if (d.Before)
                {
                    // P54 on the named-receiver branch: the Befehlszeitpunkt
                    // decision says "before", but the named receiver is the
                    // one dying -> the window outranks the timing wish.
                    if (DyingWindow(rec.Facts, rec.PrintedEvTotal, maxEv))
                    {
                        if (IdentityIndexOf(order, w) < IdentityIndexOf(order, rec))
                            MoveAfter(order, w, rec, tags, why,
                                      "sterbefenster_receiver_first",
                                      "Sterbefenster-Gesetz: der benannte Empfaenger " +
                                      "mit dem schliessenden Fenster schlaegt zuerst - " +
                                      "der Support tritt hinter ihn zurueck");
                    }
                    else
                        MoveBefore(order, w, rec, tags, why, "buff_before_receiver", d.Why);
                }
                else
                    MoveAfter(order, w, rec, tags, why, "receiver_before_buff", d.Why);
            }
        }

        /// blocker_before_attached_attack: a blocker takes its position before
        /// the attackers in its zone (the attack is 'attached' to its block).
        static void ApplySlotBlocker(List<GroupFactsWithEv> order,
                                     Dictionary<string, List<string>> tags,
                                     Dictionary<string, List<string>> why)
        {
            foreach (var b in Filter(order, x => x.Facts.Pattern == "blocker"))
                foreach (var a in Filter(order, x =>
                             IsAttackPattern(x.Facts.Pattern) && x.Facts.Zone == b.Facts.Zone))
                    MoveBefore(order, b, a, tags, why, "blocker_before_attached_attack",
                               "Blockade vor dem angeh\u00e4ngten Angriff halten");
        }

        /// deploy_before_intercept: a group arriving this round activates
        /// before the hunters that rely on it being on the board.
        static void ApplySlotDeploy(List<GroupFactsWithEv> order,
                                    Dictionary<string, List<string>> tags,
                                    Dictionary<string, List<string>> why, int roundNo)
        {
            var fresh = Filter(order, x => x.Facts.ArrivedRound.HasValue &&
                                           x.Facts.ArrivedRound.Value == roundNo);
            if (fresh.Count == 0)
                return;
            foreach (var h in Filter(order, x => x.Facts.Pattern == "hunter"))
                foreach (var f in fresh)
                    MoveBefore(order, f, h, tags, why, "deploy_before_intercept",
                               "Neue Ankunft vor den Intercepts einsetzen");
        }

        /// finisher_last: the highest damage potential sees the pre-damage and
        /// activates last. The 3.4.1 exception (kill would change the focus of
        /// the next group) is respected: finisher must be an ATTACK group;
        /// woundAll counters want fresh damage anyway, so the last slot stays
        /// correct.
        /// P50 attack-window law (T. 25.11.): hero and Imperial activations
        /// INTERLEAVE, so a damage group pulled to the tail while a hero ring
        /// is believed around its own zone just stands in the heroes' fire
        /// for the whole round without returning it. Such a candidate keeps
        /// its (ring-lifted) efficiency rank and strikes the moment it
        /// activates; a candidate that CANNOT reach a hero still goes last on
        /// purpose - the heroes must cross the open ground to reach it.
        /// Honest fail-closed: no ring feed (null/empty) or an unknown own
        /// zone keeps today's tail pull, bit-identical. P51 (T. 25.11.): the
        /// window also overrides the woundAll counter - the counter books a
        /// wound the moment damage lands, so parking the biggest damage
        /// source to the tail works AGAINST 'wound all heroes'; the counter
        /// only keeps coloring the why-text of the pull.
        static void ApplySlotFinisher(List<GroupFactsWithEv> order,
                                      Dictionary<string, List<string>> tags,
                                      Dictionary<string, List<string>> why,
                                      string counter = null,
                                      HashSet<string> ringSet = null,
                                      Dictionary<string, string[]> zoneAdjacency = null)
        {
            if (order.Count < 2)
                return;
            GroupFactsWithEv fin = null;
            Rational best = Rational.Zero;
            bool haveBest = false;
            for (int i = 0; i < order.Count - 1; i++)
            {
                var w = order[i];
                if (!IsAttackPattern(w.Facts.Pattern) || !(w.Facts.VitalityFrac > Rational.Zero))
                    continue;  // standing figures only - liveness, not strength
                // P66 (T. 03.12., Player-45 R5): the mission's VIP is NEVER
                // the finisher - the tail slot presumes the gun survives the
                // round; the enemy's victory objective does not. The VIP
                // rides its own law (ApplySlotVip) instead.
                if (w.Facts.CriticalGroup)
                    continue;
                // P55 (T. 28.11. Regelfakt): the strongest PRINTED shooter is
                // the finisher even when nearly dead - wounds never dethrone
                // the gun (the old x VitalityFrac crowned healthy mediums).
                var key = w.PrintedEvTotal;
                // max(key, -index): ties keep the EARLIER index (Python max
                // keeps the first maximum; -index breaks ties to lower index).
                bool better = !haveBest || key > best ||
                              (key == best && w.Facts.Index < fin.Facts.Index);
                if (better) { best = key; fin = w; haveBest = true; }
            }
            if (fin == null)
                return;
            // P50: the candidate's OWN zone carries a hero ring belief ->
            // targets are within reach NOW -> the tail slot is a punishment,
            // not a plan. Same channel the x5/4 matrix lift already prices.
            // P51: NO counter exemption - woundAll counts wounds as they
            // land, so an attackable damage dealer strikes early there too.
            bool attackWindow = RingTouch(ringSet, fin.Facts.Zone, zoneAdjacency);
            if (attackWindow)
            {
                tags[fin.Facts.GroupId].Add("attack_window");
                why[fin.Facts.GroupId].Add(
                    "Angriffsfenster offen: der Finisher bleibt vorn und schlaegt frueher zu");
                return;
            }
            order.Remove(fin);
            order.Add(fin);
            tags[fin.Facts.GroupId].Add("finisher_last");
            why[fin.Facts.GroupId].Add(
                "Finisher zuletzt: sieht die Vorsaeden und stoest zu" +
                (counter == "woundAll" ? " (Zaehler will frischen Schaden)" : ""));
        }

        // -- P68 Todesurteil (T. rulings 03.12., Player-45 doctrine round 2) --
        /// The verdict: expected rebel damage against the group's LAST
        /// KNOWN section (PlanZones.ExpectedDamageByZone - heroes at their
        /// carried anchors, printed EV incl. loadout) >= the group's
        /// ABSOLUTE remaining life (printed Health x living figures x
        /// vitality frac - the wound wheels are public own-card state).
        /// "Stirbt sie, bevor sie selbst handeln kann?" Fail-closed every
        /// way: no threat table, no zone, no card health -> NO verdict
        /// (absence is never a death sentence - Null-Law).
        public static bool DeathSentence(GroupFacts f, DeploymentCard card,
                                         Dictionary<string, Rational> expectedDamageByZone)
        {
            if (expectedDamageByZone == null || expectedDamageByZone.Count == 0) return false;
            if (f == null || string.IsNullOrEmpty(f.Zone)) return false;
            if (card == null || card.Health <= 0 || f.NAlive <= 0) return false;
            var life = new Rational((long)card.Health * f.NAlive) * f.VitalityFrac;
            Rational incoming;
            if (!expectedDamageByZone.TryGetValue(f.Zone, out incoming))
                incoming = Rational.Zero;
            // P68.1 (T. ruling 04.12.): one pip of SLACK - bonus channels
            // outside the curated attack EV (Diala's Machtschub extra
            // damage) can land on top, so the verdict line is
            // "erwarteter Schaden >= Restleben - 1". Positive-threat
            // guard: zero expected fire never sentences (a one-life
            // group that nobody reaches is NOT dying - absence remains
            // no verdict, Null-Law untouched).
            if (!(incoming > Rational.Zero)) return false;
            return incoming >= life - Rational.One;
        }

        // -- P67 Angriffs-Kaskade (T. ruling 03.12., "Wer kann angreifen?
        // Wer davon hat relativ den meisten Schaden? Wer davon macht selbst
        // den meisten Schaden?") --------------------------------------------
        // The doctrine as a HARD partition of the remaining field (S4/S5):
        //  Block A - provably attackable NOW: RingTouch (hero anchor in the
        //    group's own section, or in a PROVEN one-hop neighbour - the
        //    P66 reach channel; unknown zone is never "attackable"). Inside
        //    A: wounds taken descending (T.: "jede Wunde zählt"), then the
        //    group's own printed damage EV descending, then index (stable,
        //    deterministic).
        //  Block B - everything else, relative order UNTOUCHED (the
        //    efficiency matrix with heavy/swarm tempo and M14f Naehesuch
        //    keeps deciding - non-attackable heavies still walk closer).
        // Why hard, not weighted: the T. ruling names it a rule, not a
        // bonus - the shooter at the hero's face never loses the head slot
        // to a heavy two sections away. No ring knowledge at all (null /
        // empty) -> nothing is provably attackable -> canon plan,
        // bit-identical (Null-Law). The cascade re-decides the whole field
        // fresh, exactly like the table asks at every press.
        static void ApplyAttackCascade(List<GroupFactsWithEv> order,
                                       Dictionary<string, List<string>> tags,
                                       Dictionary<string, List<string>> why,
                                       HashSet<string> ringSet,
                                       Dictionary<string, string[]> zoneAdjacency,
                                       Dictionary<string, Rational> expectedDamageByZone,
                                       Dictionary<string, DeploymentCard> cards)
        {
            if (ringSet == null || ringSet.Count == 0) return; // no attack knowledge
            var a = new List<GroupFactsWithEv>();
            var b = new List<GroupFactsWithEv>();
            foreach (var w in order)
                if (RingTouch(ringSet, w.Facts.Zone, zoneAdjacency)) a.Add(w);
                else b.Add(w);
            if (a.Count == 0) return; // nothing provably attackable: canon
            // P68 (T. rulings 03.12.): with the threat table the yardstick
            // is the DEATH SENTENCE, not the relative wound: tier 1 =
            // sentenced ("sie verliert ihren eigenen Zug") ordered by own
            // EV desc - what is lost most fires first; tier 2 = the rest
            // without the non-elite supporter identity, own EV desc (Q2:
            // wounds WITHOUT a verdict no longer pull forward at all);
            // tier 3 = non-elite supporters ALWAYS last (Q1: "sinken
            // immer, auch bei Todesurteil" - their survival is a buff, not
            // firepower; only VIP and DE lift them, by their own laws).
            // Without the table the P67 reading stands bit-identical.
            bool sentenced = expectedDamageByZone != null && expectedDamageByZone.Count > 0;
            if (!sentenced)
                SortStable(a, (x, y) =>
                {
                    // wounds taken desc = vitality frac asc (P55: wounds never
                    // scale firepower - here they only order WHO GOES FIRST).
                    int c = x.Facts.VitalityFrac.CompareTo(y.Facts.VitalityFrac);
                    if (c != 0) return c;
                    c = CompareDescending(x.PrintedEvTotal, y.PrintedEvTotal);
                    if (c != 0) return c;
                    return x.Facts.Index.CompareTo(y.Facts.Index);
                });
            else
            {
                var t1 = new List<GroupFactsWithEv>();
                var t2 = new List<GroupFactsWithEv>();
                var t3 = new List<GroupFactsWithEv>();
                foreach (var w in a)
                {
                    DeploymentCard card = null;
                    if (w.Facts.CardId != null) cards.TryGetValue(w.Facts.CardId, out card);
                    bool sink = w.Facts.Supporter && !w.Facts.EliteCommander;
                    if (!sink && DeathSentence(w.Facts, card, expectedDamageByZone)) t1.Add(w);
                    else if (!sink) t2.Add(w);
                    else t3.Add(w);
                }
                Func<List<GroupFactsWithEv>, List<GroupFactsWithEv>> evSort = l =>
                {
                    SortStable(l, (x, y) =>
                    {
                        int c = CompareDescending(x.PrintedEvTotal, y.PrintedEvTotal);
                        if (c != 0) return c;
                        return x.Facts.Index.CompareTo(y.Facts.Index);
                    });
                    return l;
                };
                a = evSort(t1);
                a.AddRange(evSort(t2));
                a.AddRange(evSort(t3));
            }
            order.Clear();
            order.AddRange(a);
            order.AddRange(b);
            foreach (var w in a)
            {
                tags[w.Facts.GroupId].Add("attack_first");
                if (sentenced)
                {
                    DeploymentCard card = null;
                    if (w.Facts.CardId != null) cards.TryGetValue(w.Facts.CardId, out card);
                    bool sent = DeathSentence(w.Facts, card, expectedDamageByZone);
                    if (sent && !(w.Facts.Supporter && !w.Facts.EliteCommander))
                    {
                        tags[w.Facts.GroupId].Add("death_sentence");
                        why[w.Facts.GroupId].Add(
                            "Todesurteil: der erwartete Heldenschaden uebersteigt die Restleben - diese Gruppe verliert sonst ihren eigenen Zug");
                    }
                    else why[w.Facts.GroupId].Add(
                        "Angriffs-Kaskade: Helden in Reichweite - zuerst am Zug");
                }
                else why[w.Facts.GroupId].Add(
                    "Angriffs-Kaskade: Helden in Reichweite - zuerst am Zug" +
                    (w.Facts.VitalityFrac < Rational.One
                        ? ", der erlittene Schaden entscheidet"
                        : ""));
            }
        }

        /// P66 (T. 03.12., Player-45 R4): does a hero ring touch this zone?
        /// TRUE when a ring anchor sits IN the zone or in one of its PROVEN
        /// neighbours (recorded edges: door + confirmed crossings - the
        /// Grundgesetz permeability is "no wall", never a reach proof).
        /// Null adjacency (every pre-P66 caller) = own-zone-only, bit-
        /// identical to P50/P51.
        static bool RingTouch(HashSet<string> ringSet, string zone,
                              Dictionary<string, string[]> zoneAdjacency)
        {
            if (ringSet == null || ringSet.Count == 0 || zone == null) return false;
            if (ringSet.Contains(zone)) return true;
            if (zoneAdjacency == null) return false;
            string[] nb;
            if (!zoneAdjacency.TryGetValue(zone, out nb)) return false;
            for (int i = 0; i < nb.Length; i++)
                if (nb[i] != null && ringSet.Contains(nb[i])) return true;
            return false;
        }

        // -- P66 VIP-Gesetz (T. ruling 03.12., Player-45 "Befehlskette") ----
        // The mission's critical group ("Besiegt Weiss"-class, Player-22
        // critical fact) is the enemy's victory objective. Two facts decide
        // its slot (T.: "mindstens 1/3 Schaden => ganz frueh; kein Schaden
        // UND kein Held in Reichweite => spaeter"):
        //  * damage >= 1/3 -> HEAD of the order. The protected group is
        //    already burning - every further hero activation before its own
        //    is free ammunition on the mission goal.
        //  * heroes provably in reach (ring touch, P50 channel) -> the
        //    EFFICIENCY rank stands: it fights, and the matrix already
        //    prices that.
        //  * undamaged AND nobody in reach -> tail. Nothing to answer yet;
        //    like the finisher it lets the heroes step into fire first.
        //  * light damage (< 1/3), no ring -> rank stands (the documented
        //    middle band: no law claims it).
        // S4/S5 only (the finisher tier - low rungs stay the honest
        // handicap). Multiple VIPs: the law runs per critical group in
        // current order; the first head-move wins the head slot.
        public static readonly Rational VipEarlyDamage = new Rational(1, 3);

        static void ApplySlotVip(List<GroupFactsWithEv> order,
                                 Dictionary<string, List<string>> tags,
                                 Dictionary<string, List<string>> why,
                                 HashSet<string> ringSet,
                                 Dictionary<string, string[]> zoneAdjacency)
        {
            foreach (var w in new List<GroupFactsWithEv>(order))
            {
                if (!w.Facts.CriticalGroup) continue;
                var dmg = Rational.One - w.Facts.VitalityFrac;
                if (dmg < Rational.Zero) dmg = Rational.Zero;
                if (dmg >= VipEarlyDamage)
                {
                    order.Remove(w);
                    order.Insert(0, w);
                    tags[w.Facts.GroupId].Add("vip_early");
                    why[w.Facts.GroupId].Add(
                        "VIP-Gesetz: die Schutzgruppe traegt bereits Schaden und handelt sofort");
                    continue;
                }
                if (RingTouch(ringSet, w.Facts.Zone, zoneAdjacency))
                {
                    tags[w.Facts.GroupId].Add("vip_guarded");
                    why[w.Facts.GroupId].Add(
                        "VIP-Gesetz: Helden in Reichweite - die Schutzgruppe bleibt in ihrem Rang");
                    continue;
                }
                if (dmg <= Rational.Zero)
                {
                    order.Remove(w);
                    order.Add(w);
                    tags[w.Facts.GroupId].Add("vip_late");
                    why[w.Facts.GroupId].Add(
                        "VIP-Gesetz: unversehrt und kein Held in Reichweite - die Schutzgruppe handelt spaeter");
                    continue;
                }
                // light damage, no ring: rank stands (middle band, quiet).
            }
        }

        static List<GroupFactsWithEv> Filter(List<GroupFactsWithEv> order,
                                             Func<GroupFactsWithEv, bool> pred)
        {
            var outl = new List<GroupFactsWithEv>();
            foreach (var w in order) if (pred(w)) outl.Add(w);
            return outl;
        }

        /// Quiet re-anchoring of the after-decisions (see the follow law in
        /// PlanRound): moves only, no tags, no why - the chain step already
        /// stated the law. before-decisions need nothing: the finisher can
        /// only pull the receiver FURTHER behind the supporter, never ahead.
        static void ReapplyAfterSlots(List<GroupFactsWithEv> order,
                                       Dictionary<string, List<string>> tags,
                                       Dictionary<string, CommandTimingDecision> timing)
        {
            foreach (var kv in timing)
            {
                var d = kv.Value;
                if (d == null || d.Before) continue;
                GroupFactsWithEv w = null, rec = null;
                foreach (var x in order)
                {
                    if (w == null && string.Equals(x.Facts.GroupId, d.SupporterGroup, StringComparison.Ordinal)) w = x;
                    if (rec == null && string.Equals(x.Facts.GroupId, d.ReceiverGroup, StringComparison.Ordinal)) rec = x;
                }
                if (w == null || rec == null || ReferenceEquals(w, rec)) continue;
                if (!tags[w.Facts.GroupId].Contains("receiver_before_buff")) continue;  // chain never spoke
                int iM = IdentityIndexOf(order, w);
                int iA = IdentityIndexOf(order, rec);
                if (iM == iA + 1) continue;                    // still adjacent - done
                order.RemoveAt(iM);
                iA = IdentityIndexOf(order, rec);
                order.Insert(iA + 1, w);
            }
        }
    }
}
