// R-C (concept eventreaktionen v1.2 par.2.2/par.4/par.5; T. decision
// 04.11., "so und nicht anders"): at EVERY press of "Imperiale aktivieren"
// the activation order is re-scored from the REMAINING figures - no switch,
// no interruption feature, ALWAYS. The App hands exactly the pending groups
// (SagaController.OnActivateImperial passes dgManager.GetNonExhaustedGroups()
// per click; ExhaustGroup runs per activation), so the permutation
// invariant is enforced by App state: SelectNext chooses ONLY from the list
// it is given (fail-loud otherwise). No interruption, no skipping: every
// pending figure stays pickable until it has acted.
//
// Score of one pending figure = reaction push overlay on top of the round
// plan basis:
//   BASIS    PlanRound over EXACTLY the pending figures, with a
//            DeterministicRandom seeded by the bridge's round formula
//            (sessionSeed ^ round*GOLDEN), so mid-round re-computation
//            reproduces the very same seeded draws as EnsureRound (M13u
//            contract: one pattern/plan roll per figure per ROUND).
//   R2 Schutzpflicht (skill >= S3): an ObjectiveChange credit OR a strike
//            against the mission-named figure landed THIS round, AND the
//            candidate is a guard anchor (pattern guard / the mission
//            objective names this figure - Guardhold law) OR the PlanRound
//            finisher with symbolic target proximity (the hero ledger shows
//            an "at:<figure>" anchor this round, or the objective names the
//            finisher itself). This is the Palpatine case: the S4/S5
//            finisher_last slot is automatically overruled by the overlay -
//            finisher_last stays PlanRound law, no points-fudging against it.
//   R1 Vergeltung (skill >= S2): this figure was shot within an open hero
//            window THIS round (R-A LastShot* attribution).
//   R3 Eindringling (skill >= S2): this figure arrived THIS round and its
//            Spawn fell inside an open hero window (R-B marker).
// Punktklassen (T. 04.11. #4 - collision order, NEVER sums): class
//         descending R2 > R1 > R3, within a class the event seq descends,
//         the PlanRound position is the tertiary key. A push ALWAYS
//         outclasses the bare basis (class*1000 dominates any basis rank),
//         and the highest push of a figure is the one shown - stacking
//         would let R1+R3 imitate R2 and dissolve the class order.
//         P54 (T. 28.11., Player-42.log r3) inserts ONE key inside a class,
//         before the seq line: the Sterbefenster candidate (own vitality
//         <= 1/4, printed EV in the field's top half - see
//         OrderPlanner.DyingWindow) outranks the healthy field WITHIN its
//         class. Class order itself is untouched law.
//   VERWUNDETEN-SPRUNG (P59, T. 01.12., Player-44.log DG016, skill >= S2):
//            a wounded group (own vitality < full) whose printed damage EV
//            sits in the field's top half (same 2 x ev >= field max gate as
//            DyingWindow) rides class 4 - ABOVE Schutzpflicht, even above a
//            waiting Wachzone guard. A wounded heavy hitter queuing behind
//            the watchful units gets hunted down before it ever acts
//            ("sonst werden sie eliminiert, bevor sie dran sind"). Two
//            guards keep the weak out of the front (T.: "es müssen schon
//            starke verwundete Gruppen sein"): a printed SUPPORTER never
//            jumps ("mit Abstand die schwächste Gruppe" - the officer), and
//            a wound alone lifts nothing - the top-half damage gate is the
//            strength floor. Within class 4 the most wounded strikes first,
//            then printed EV descends. Fairness-clean: own wounds are own
//            card state (the damage wheel is public), printed EV is printed
//            strength - no hero information anywhere.
//   WARTE-PFLICHT DES HALTENS (P63, T. 01.12. GIO, Player-44.log r1: die
//            Sturmtruppen leaden mit Halten, obwohl weit kein Rebell stand
//            - "ein verschenkter Zug"): REICHWEITE-Gesetz, opt-in über
//            wzReachGate (bridge: AN, wo eine Sektionsräume mitfährt; alte
//            Calls bit-identisch). Ein Halten-Feld ohne nachweisbaren
//            Helden in Reichweite reitet Klasse -1 - hinter die Basis, als
//            Allerspäteste, "in der Hoffnung, dass bis dahin ein Held in
//            Reichweite gelaufen ist". Die Lesung ist pro Tastendruck frisch
//            (R-C-Gesetz): betritt ein Held nachweisbar das Halt-Gelände,
//            schiebt dieselbe Spur das Feld beim nächsten Pick wieder nach
//            vorn ("ist ein Held in Reichweite, dann wie gehabt").
//            Reichweite = was die App lesen kann: dass die Gruppe SCHARF
//            (alle Figuren, Ein-Kandidaten-Maske) in DERSELBEN Sektion
//            steht wie der Fakt-Anker eines Helden - ein Live-Board kennt
//            nie Koordinaten, Raum-Skala ist die ehrlichste Wahrheit.
//            Zwei Spuren: (a) ein Wachzone-Push dessen Gruppe nicht scharf
//            beim Helden steht wird gewartet (der Fakt bleibt, die EXPLAIN-
//            Zeile bleibt ehrlich); (b) jedes basis-Muster guard ohne
//            Helden-Anker auf seiner scharfen Sektion wird gewartet.
//            Glaube unklar/gespleißt/breit => Basis bleibt (unknown never
//            worse on absence); R-Pushes (Palpatine/R1/R3/3C) und der
//            P59-Sprung überschreiben nie - ein verwundetes schlagkräftiges
//            Halten-Feld hat etwas zu tun und reitet Klasse 4.
//
// S1 reads the basis only (honest handicap, disclosed). Unknown cards
// without a catalog entry (fan imports, M6s-B8 law) keep the legacy popup
// but participate in the order: basis behind every known figure, priority==1
// (public deployment knowledge) leads inside the unknown block. Every point
// comes from a PUBLIC feed event (concept 2.4 fairness invariants); nothing
// in here ever reads hidden hero positions - the ledger anchors are the
// symbolic identities R-B pinned.
//
// Pure: same pending list + same event history + same seed -> bit-identical
// pick and why-line. No wall-clock, no own Random stream beyond the seeded
// basis reproduction.
using System;
using System.Collections.Generic;

namespace TacticalAI.Core
{
    public static class ReactionOrder
    {
        /// Round-seed formula of TacticalAIBridge.EnsureRound - reproduced
        /// here verbatim so BasisPlan's seeded draws (S3/S4 missers) are the
        /// same numbers EnsureRound rolled for this round. One constant,
        /// two call sites, harness pattern_stability pins the equality.
        public static ulong RoundSeed(ulong sessionSeed, int roundNo)
            => sessionSeed ^ (ulong)roundNo * 0x9E3779B97F4A7C15UL;

        // Punktklassen (collision order T. 04.11. #4: Schutzpflicht >
        // Vergeltung > Eindringling; class descending). P59 (T. 01.12.):
        // the wounded field-top-half striker rides class 4 above them all.
        public const int ClassWoundedStrike = 4; // P59 Verwundeten-Sprung
        public const int ClassProtect = 3;    // R2
        public const int ClassRetaliate = 2;  // R1
        public const int ClassIntruder = 1;   // R3
        // P63 (T. 01.12. GIO, Player-44 r1: Sturmtruppen lead with Halten
        // although no rebel is anywhere near - a guard that cannot shoot
        // anyone wastes its activation leading the queue): a HOLDING
        // candidate with no hero provably in reach rides BELOW the plain
        // basis - it activates last, in the hope that by then a hero has
        // walked into reach (the reach read is fresh at every press, so
        // the moment reach becomes a known fact the same lane pushes it to
        // the FRONT again - exactly T.'s law). The negative class is the
        // only way below the basis (class 0 IS the basis block); P59's
        // wounded strike overwrites it (a strong wounded guard does have
        // something to do - it acts first).
        public const int ClassWaitingWatch = -1;  // P63 wartende Halten-Feld
        public const int ClassBasis = 0;      // kein Reaktions-Schub

        const int ClassBlock = 1000;          // Punkte = Klasse*1000 + Ordinal

        sealed class Cand
        {
            public string Id;
            public string Name;
            public GroupFacts Fact;
            public FeedWorldView.GroupView Gv;      // null: feed never saw it
            public int PlanPos;                     // basis rank (unique)
            public int Cls;
            public long Seq;                        // raw event seq (0 = none)
            public bool SeqKnown;
            public int Ordinal;                     // seq rank among the field
            public string Push = "Basis";
            public string Reason = "Geplante Reihenfolge";
            // S-D (card t_c52dd34b): Bedrohung key of a Wachzone candidate
            // (printed damage EV x alive, ThreatKnown=false = no catalog
            // record - unknown is NEVER better). Only meaningful together
            // with Push=="WZ"; untouched by every pre-S-D path.
            public Rational Threat;
            public bool ThreatKnown;
            // P54 Sterbefenster (T. 28.11., Player-42.log r3): own vitality
            // <= 1/4 AND printed EV in the field's top half - see
            // OrderPlanner.DyingWindow. EvKnown=false (no catalog record)
            // never lifts. Comparator slot BETWEEN class and seq: within one
            // reaction class the perishable striker outranks the recency
            // line; the healthy field keeps seq/basis order untouched.
            public bool Dying;
            public bool EvKnown;
            public Rational Ev;
            // P78 Kettenpflicht (T. ruling 19.12., playtest LOTHAL5): this
            // candidate prints the chain comms AND at least one legal chain
            // target is still pending in THIS pick (ChainTargets > 0). A key
            // INSIDE the candidate's own class, positioned BETWEEN the
            // Sterbefenster line and the seq/basis line: the dying window
            // outranks the chain economy (T. 19.12.), and the class order
            // itself is untouched law.
            public bool Chain;
            public int ChainTargets;                    // open targets excl. self
        }

        /// <summary>The basis the overlay ranks on: PlanRound over the
        /// pending KNOWN figures, seeded exactly like the bridge's round.
        /// Exposed for the harness (pattern_stability pins it against a
        /// direct OrderPlanner.PlanRound call with the same inputs).
        /// S-D (card t_c52dd34b): the two proximity channels ride the
        /// documented PlanRound parameters - both null-defaulted, so every
        /// pre-S-D call stays bit-identical; SelectNext fills them from
        /// SectionConsumers.PlanZones only when a section space is handed.</summary>
        public static OrderPlan BasisPlan(int roundNo, List<GroupFacts> knownFacts,
                                          Dictionary<string, DeploymentCard> catalog,
                                          string posture, SkillProfile skill,
                                          ulong sessionSeed, string counter,
                                          IEnumerable<string> ringZones = null,
                                          string contestZone = null,
                                          // P66 (Player-45 R4): proven one-
                                          // hop adjacency for the window
                                          // law; null = pre-P66 reading,
                                          // bit-identical.
                                          Dictionary<string, string[]> zoneAdjacency = null,
                                          // P67 (T. ruling 03.12.): the hard
                                          // attack cascade for the remaining
                                          // field (see OrderPlanner.
                                          // ApplyAttackCascade); false =
                                          // canon, bit-identical.
                                          bool attackCascade = false,
                                          // P68 (T. rulings 03.12.): zone ->
                                          // expected rebel damage (PlanZones
                                          // .ExpectedDamageByZone); with the
                                          // cascade on the Block A sort is
                                          // the death sentence. Null = the
                                          // P67 reading, bit-identical.
                                          Dictionary<string, Rational> expectedDamageByZone = null)
        {
            var rng = new DeterministicRandom(RoundSeed(sessionSeed, roundNo));
            return OrderPlanner.PlanRound(roundNo, knownFacts, catalog, posture,
                                          skill, rng, roundNo, ringZones, contestZone, counter,
                                          null, null, null, zoneAdjacency, attackCascade,
                                          expectedDamageByZone);
        }

        /// <summary>Pick the next group to activate. Returns a member of
        /// pendingIds or throws (fail-loud); the bridge keeps its fail-open
        /// catch so any exception degrades to the legacy random draw.</summary>
        /// <param name="skill">skill rung 1..5 (S1 reads basis only)</param>
        /// <param name="view">fresh FeedWorldView of THIS mission's public
        /// feed (null: no feed yet - pure basis order, no reaction points)</param>
        /// <param name="why">debug account line (T. reads logs as the
        /// explanation UI): only publicly visible facts, no internal jargon.</param>
        public static string SelectNext(int roundNo, IList<string> pendingIds,
                                        List<GroupFacts> factsPending,
                                        Dictionary<string, DeploymentCard> catalog,
                                        string posture, int skill, ulong sessionSeed,
                                        FeedWorldView view, string counter,
                                        out string why,
                                        SectionSpace sectionSpace = null,
                                        IList<string> criticalSections = null,
                                        // P63 Reichweite-Gesetz (opt-in): the
                                        // bridge turns it on wherever a
                                        // section space rides along; every
                                        // pre-P63 call keeps bit-identical
                                        // order (Null-Law).
                                        bool wzReachGate = false,
                                        // P66 (T. 03.12., Player-45 Ruling
                                        // R1-R4, opt-in Null-Law): the
                                        // persistent position rail - ring
                                        // anchors ride until overtaken (no
                                        // freshness decay), zones read the
                                        // fact rail first, and the window
                                        // law widens over the PROVEN one-
                                        // hop. false = every pre-P66 call
                                        // bit-identical.
                                        bool persistentRing = false,
                                        // P67 (T. ruling 03.12., activation
                                        // doctrine): the hard attack cascade
                                        // rides the fresh basis of EVERY
                                        // press (basis is recomputed per
                                        // press anyway) - false = canon.
                                        bool attackCascade = false,
                                        // P68 (T. rulings 03.12.): hero id ->
                                        // curated threat profile; fills the
                                        // ExpectedDamageByZone death-sentence
                                        // table on this call's own PlanZones
                                        // pass. Null = today's reading.
                                        IDictionary<string, HeroThreatProfile> heroReach = null)
        {
            if (catalog == null)
                throw new ArgumentException("ReactionOrder.SelectNext: catalog is null");
            var pending = new List<string>();
            var pendingSet = new HashSet<string>(StringComparer.Ordinal);
            if (pendingIds != null)
                foreach (var id in pendingIds)
                    if (id != null && pendingSet.Add(id)) pending.Add(id);
            if (pending.Count == 0)
                throw new ArgumentException(
                    "ReactionOrder.SelectNext: empty pending list - the caller must " +
                    "never ask without candidates (permutation law: the App's " +
                    "GetNonExhaustedGroups() is the only source)");

            var factById = new Dictionary<string, GroupFacts>(StringComparer.Ordinal);
            if (factsPending != null)
                foreach (var f in factsPending)
                    if (f != null && f.GroupId != null && !factById.ContainsKey(f.GroupId))
                        factById[f.GroupId] = f;

            int rung = skill < 1 ? 1 : (skill > 5 ? 5 : skill);
            var prof = SkillProfile.For("S" + rung);
            var postureE = string.IsNullOrEmpty(posture) ? "eliminate" : posture;

            // -- split: known (PlanRound-capable) vs unknown (fan imports) ----
            var knownFacts = new List<GroupFacts>();
            var unknownFacts = new List<GroupFacts>();
            foreach (var id in pending)
            {
                GroupFacts f;
                if (!factById.TryGetValue(id, out f))
                    throw new ArgumentException(
                        "ReactionOrder.SelectNext: no GroupFacts for pending id '" + id +
                        "' - the bridge contract requires a fact per candidate " +
                        "(synthesized minimal fact for unknown/wiped cards)");
                if (f.CardId != null && catalog.ContainsKey(f.CardId)) knownFacts.Add(f);
                else unknownFacts.Add(f);
            }

            // -- S-D section space: exception maps + proximity feed (card
            //    t_c52dd34b). NULL LAW: no space handed => all three stay
            //    null and every pre-S-D path runs bit-identical. Wachzone
            //    and 3c carry NO skill floor (T.-Gesetz 04.11.: the
            //    event-driven exceptions fire on ALL rungs - fact reaction
            //    is fairness, not an intelligence bonus); the zones inside
            //    PlanZones are trust-gated (fail-closed without a row).
            //    GroupFacts.Zone is the documented belief slot Efficiency
            //    reads - filled ONLY here, ONLY from a trust-gated belief.
            Dictionary<string, WachzoneDecision> wachMap = null;
            Dictionary<string, ThreeCFact> threeMap = null;
            ZoneBelief zones = null;
            if (sectionSpace != null)
            {
                var factList = new List<GroupFacts>(factById.Values);
                wachMap = SectionConsumers.WachzoneDecisions(
                    sectionSpace, criticalSections, factList, catalog, wzReachGate);
                threeMap = SectionConsumers.ThreeCPushes(sectionSpace, pending, roundNo);
                zones = SectionConsumers.PlanZones(sectionSpace, view, prof, criticalSections,
                                                   persistentRing, heroReach);
                if (zones != null)
                    foreach (var f in factList)
                        if (f.Zone == null)
                        {
                            var z = zones.ZoneOf(f.GroupId);
                            if (z != null) f.Zone = z;
                        }
            }

            // -- basis: PlanRound over the known pending figures ---------------
            var planPos = new Dictionary<string, int>(StringComparer.Ordinal);
            string finisherId = null;
            if (knownFacts.Count > 0)
            {
                var plan = BasisPlan(roundNo, knownFacts, catalog, postureE, prof,
                                     sessionSeed, counter,
                                     zones != null ? zones.RingZones : null,
                                     zones != null ? zones.ContestZone : null,
                                     // P66: the adjacency rides ONLY on the
                                     // persistent rail (Null-Law: pre-P66
                                     // callers keep the own-zone-only
                                     // window reading bit-identical).
                                     persistentRing && zones != null && zones.ZoneAdjacency.Count > 0
                                         ? zones.ZoneAdjacency : null,
                                     attackCascade,
                                     // P68: the death-sentence table rides the
                                     // same persistent rail as the adjacency.
                                     zones != null && zones.ExpectedDamageByZone.Count > 0
                                         ? zones.ExpectedDamageByZone : null);
                var knownIds = new List<string>();
                foreach (var f in knownFacts) knownIds.Add(f.GroupId);
                OrderPlanner.AssertPermutation(plan, knownIds);
                for (int i = 0; i < plan.Slots.Count; i++)
                {
                    var s = plan.Slots[i];
                    planPos[s.GroupId] = i;
                    if (s.Tags != null && s.Tags.Contains("finisher_last"))
                        finisherId = s.GroupId;
                }
            }
            // Unknown block: priority==1 leads, then index order, then id -
            // the WHOLE block sits behind every known group (M6s-B8 law:
            // no popup for them, but no random-draw fallback either).
            unknownFacts.Sort((a, b) =>
            {
                int c = (b.PriorityOne ? 1 : 0).CompareTo(a.PriorityOne ? 1 : 0);
                if (c != 0) return c;
                c = a.Index.CompareTo(b.Index);
                if (c != 0) return c;
                return string.CompareOrdinal(a.GroupId, b.GroupId);
            });
            int posNext = knownFacts.Count;
            foreach (var f in unknownFacts) planPos[f.GroupId] = posNext++;

            // -- this round's reaction events (public feed facts, once) --------
            bool live = view != null && view.Round > 0;
            int vround = view != null ? view.Round : 0;

            bool objEvent = false; long objSeq = 0; string objHero = null;
            bool strikeEvent = false; long strikeSeq = 0; string strikeHero = null;
            if (live)
            {
                // ObjectiveChange credit terminal on THIS round (M10b/Player-19
                // law already resolved in the projection). The seq rides the
                // open-window ledger anchor ("obj:<text>", kind fact); the
                // legacy retro channel has no anchor -> seq 0.
                if (view.ObjectiveActorRound == vround && !string.IsNullOrEmpty(view.ObjectiveActor))
                {
                    objEvent = true; objHero = view.ObjectiveActor;
                    foreach (var h in view.Heroes)
                        if (h.HeroId == view.ObjectiveActor && h.LastSeenRound == vround
                            && h.LastSeenZone == "obj:" + view.Objective)
                            objSeq = h.LastSeenSeq;
                }
                // Strike against the mission-named figure THIS round. The
                // window channel names shooter AND exact event seq on the
                // named group's LastShot* (R-A); the pending-closer channel
                // (strikePending) credits a hero but leaves no shot seq -
                // honest fallback: hero known, seq 0. Never from absence.
                if (!string.IsNullOrEmpty(view.Objective))
                {
                    foreach (var g in view.Groups)
                    {
                        if (string.IsNullOrEmpty(g.DisplayName)) continue;
                        if (!WorldEventVector.TextNames(view.Objective, g.DisplayName)) continue;
                        if (g.LastShotRound == vround && g.LastShotHero != null)
                        {
                            if (!strikeEvent || g.LastShotSeq > strikeSeq)
                            { strikeEvent = true; strikeSeq = g.LastShotSeq; strikeHero = g.LastShotHero; }
                        }
                    }
                    if (!strikeEvent)
                        foreach (var h in view.Heroes)
                            if (h.Strikes > 0 && h.StrikeRound == vround)
                            { strikeEvent = true; strikeHero = h.HeroId; break; }
                }
            }

            // -- per-candidate push evaluation ---------------------------------
            var cands = new List<Cand>(pending.Count);
            foreach (var id in pending)
            {
                var f = factById[id];
                var c = new Cand
                {
                    Id = id,
                    Name = string.IsNullOrEmpty(f.Name) ? id : f.Name,
                    Fact = f,
                    Gv = view != null ? view.FindGroup(id) : null,
                    PlanPos = planPos[id],
                };
                bool named = live && c.Gv != null && !string.IsNullOrEmpty(c.Gv.DisplayName)
                             && !string.IsNullOrEmpty(view.Objective)
                             && WorldEventVector.TextNames(view.Objective, c.Gv.DisplayName);

                // R2 Schutzpflicht (>= S3): event AND anchor.
                if (rung >= 3 && live && (objEvent || strikeEvent))
                {
                    bool guardAnchor = f.Pattern == "guard" || named;
                    bool finisherNear = finisherId != null && finisherId == id
                        && (named || LedgerAtThisRound(view, id, vround));
                    if (guardAnchor || finisherNear)
                    {
                        c.Cls = ClassProtect; c.Push = "R2";
                        if (strikeEvent && (!objEvent || !seqVisible(objSeq) || strikeSeq >= objSeq))
                        { c.Seq = strikeSeq; c.SeqKnown = seqVisible(strikeSeq); c.Reason = "Ziel-Interaktion durch " + strikeHero; }
                        else
                        { c.Seq = objSeq; c.SeqKnown = seqVisible(objSeq); c.Reason = "Missionsziel-Interaktion durch " + objHero; }
                    }
                }
                // R1 Vergeltung (>= S2): shot inside an open window THIS round.
                if (c.Cls == 0 && rung >= 2 && live && c.Gv != null
                    && c.Gv.LastShotRound == vround && c.Gv.LastShotHero != null)
                {
                    c.Cls = ClassRetaliate; c.Push = "R1";
                    c.Seq = c.Gv.LastShotSeq; c.SeqKnown = true;
                    c.Reason = "Reaktion auf Beschuss durch " + c.Gv.LastShotHero;
                }
                // R3 Eindringling (>= S2): arrived this round inside a window.
                // No spawn seq is projected (R-B pinned the marker only) - the
                // honest reading is "seq not visible to the overlay", tie goes
                // to the basis position.
                if (c.Cls == 0 && rung >= 2 && live && c.Gv != null
                    && c.Gv.SpawnedInHeroWindow && c.Gv.DeployedRound == vround)
                {
                    c.Cls = ClassIntruder; c.Push = "R3";
                    c.Seq = 0; c.SeqKnown = false;
                    c.Reason = "Neue Ankunft in dieser Runde";
                }
                // S-D section-space exceptions (card t_c52dd34b, concept
                // positionierung v1 10+13.3). NO skill floor - IMMER
                // (T.-Gesetz 04.11.). They ride the classes of their
                // fact family INSTEAD of renumbering T.' pinned
                // collision order (Schutzpflicht > Vergeltung > Eindringling
                // stays 3>2>1, the class CONSTANTS are untouched law):
                //  * WZ rides ClassProtect - it is the section-space
                //    generalization of the guard duty (Baustein 1 IS R2's
                //    ground: mask overlap replaces the symbolic ledger).
                //    No event seq is carried (the fact keys on rounds) -
                //    an R2 with a visible seq therefore stays ahead, and
                //    several WZ candidates queue by BEDROHUNG (comparator
                //    branch, concept 13.3 "Bedrohungsordnung").
                //  * 3C rides ClassIntruder - the section-grounded sibling
                //    of R3 (activation + intruder SAME round, strictly the
                //    stronger Eindringling fact); ties with R3 fall to the
                //    basis position, exactly R3's honest no-seq law.
                // Only where no R push fired (c.Cls == 0): highest push
                // shown, no stacking (T. 04.11. #4 untouched).
                if (c.Cls == 0 && sectionSpace != null)
                {
                    WachzoneDecision wz;
                    if (wachMap != null && wachMap.TryGetValue(id, out wz))
                    {
                        c.Cls = ClassProtect; c.Push = "WZ";
                        c.Seq = 0; c.SeqKnown = false;
                        c.Threat = wz.Threat; c.ThreatKnown = wz.ThreatKnown;
                        c.Reason = wz.Reason;
                        // P63 (T. 01.12. GIO, Player-44 r1): the Wachzone
                        // fact says a hero WORKS the objective - it never
                        // said anyone can SHOOT from this guard's ground.
                        // With the reach gate on, the fact stays true and
                        // the EXPLAIN line stays honest, but a guard whose
                        // figures are not ALL sharply standing in the hero's
                        // own section cannot reach him this activation:
                        // nothing to shoot = no leading activation. It
                        // waits at the tail instead; the reach read is
                        // fresh at every press, so a hero walking onto the
                        // guard's ground pushes it to the FRONT on the very
                        // next pick. Fuzzy belief = not provably there =
                        // waits too (unknown is never better). Gate off or
                        // reach unknown (no law data) = the push rides on,
                        // bit-identical to every pre-P63 vector.
                        if (wzReachGate && wz.InReachKnown && !wz.InReach)
                        {
                            c.Cls = ClassWaitingWatch;
                            c.Reason = "Held in der Wachzone, aber die Wache " +
                                       "steht nicht in Reichweite: wartet";
                        }
                    }
                    else
                    {
                        ThreeCFact tc;
                        if (threeMap != null && threeMap.TryGetValue(id, out tc))
                        {
                            c.Cls = ClassIntruder; c.Push = "3C";
                            c.Seq = 0; c.SeqKnown = false;
                            c.Reason = SectionConsumers.ThreeCReason(sectionSpace, tc);
                        }
                    }
                }
                // P63 hold lane, general form (T.: "das ist generell bei
                // Halten zu beachten"): a guard-pattern candidate that no
                // reaction push claimed stands or falls with the same
                // reach question. Its belief names EXACTLY one section and
                // no hero fact-anchor sits in it -> it would spend the
                // activation on nothing: tail of the queue, hope included.
                // Belief unknown/split/wide = the basis stays (never worse
                // on absence of law data); a hero factually on the guard's
                // ground = the basis stays too - "wie gehabt" (this lane
                // never PROMOTES, only the Wachzone push above does).
                if (wzReachGate && sectionSpace != null && c.Cls == ClassBasis
                    && c.Fact != null && c.Fact.Pattern == "guard")
                {
                    var own = sectionSpace.GroupSharpSection(id, sectionSpace.Round);
                    if (own != "" && !sectionSpace.HeroSharpAt(own))
                    {
                        c.Cls = ClassWaitingWatch; c.Push = "WR";
                        c.Reason = "Hält Stellung, aber kein Held in " +
                                   "Reichweite: wartet";
                    }
                }
                cands.Add(c);
            }

            // -- event-seq ordinal: the raw feed seq may exceed one class's
            //    1000-point block, so the score rides the RANK of the distinct
            //    known seqs (newest event -> highest ordinal). The raw seq
            //    stays visible in the account line.
            var seqs = new List<long>();
            foreach (var c in cands)
                if (c.Cls > 0 && c.SeqKnown && !seqs.Contains(c.Seq)) seqs.Add(c.Seq);
            seqs.Sort();
            foreach (var c in cands)
                c.Ordinal = c.Cls > 0 && c.SeqKnown ? seqs.IndexOf(c.Seq) : 0;

            // -- P54 Sterbefenster flag (T. 28.11., Player-42.log r3) ----------
            // Printed EV on the SAME yardstick the Wachzone threat uses
            // (OrderPlanner.WithEv: printed dice EV x alive figures); field
            // max over the known candidates of THIS pick. No catalog record
            // -> no EV -> never lifted. Own wounds are own-card public state.
            Rational p54FieldMaxEv = Rational.Zero;
            foreach (var c in cands)
            {
                DeploymentCard card = null;
                if (c.Fact.CardId != null) catalog.TryGetValue(c.Fact.CardId, out card);
                if (card == null) continue;
                c.EvKnown = true;
                c.Ev = OrderPlanner.WithEv(c.Fact, card).PrintedEvTotal;
                if (c.Ev > p54FieldMaxEv) p54FieldMaxEv = c.Ev;
            }
            foreach (var c in cands)
                if (c.EvKnown)
                    c.Dying = OrderPlanner.DyingWindow(c.Fact, c.Ev, p54FieldMaxEv);

            // -- P78 Kettenpflicht flag (T. ruling 19.12., playtest LOTHAL5
            //    r2/r3: DG056 rode Basis last while its comms could still
            //    have chained DG058 + Hondo - the printed extra activation
            //    died unused in the queue) -------------------------------------
            // A group whose card prints the chain comms rises to the HEAD of
            // ITS OWN class while at least one legal chain target is still
            // pending in this pick (the pending list IS the "still there and
            // activatable" reading - ExhaustGroup law makes the count self-updating,
            // no per-round counter needed: the holder exhausts with its own
            // activation, so the printed "einmal pro Runde" needs no state).
            // NO class line is ever crossed (the standing class ladder is
            // untouched law, T. 19.12.), and the comparator places the key
            // BEHIND the Sterbefenster line - a dying group's last action
            // belongs to itself, not to the chain economy (T. 19.12.).
            // S2+ (play
            // strength like P59; a comms holder itself dying is simply not
            // promoted beyond its dying-window rank).
            if (rung >= 2)
            {
                int chainAvail = 0;
                foreach (var c in cands)
                    if (c.Fact != null && c.Fact.ChainTarget) chainAvail++;
                foreach (var c in cands)
                {
                    if (c.Fact == null || !c.Fact.CommsHolder) continue;
                    int open = chainAvail - (c.Fact.ChainTarget ? 1 : 0); // never chains itself
                    if (open <= 0) continue;
                    c.Chain = true;
                    c.ChainTargets = open;
                    if (c.Cls == ClassBasis)
                        c.Reason = "Kette: " + open + (open == 1
                            ? " Kettenziel noch aktivierbar" : " Kettenziele noch aktivierbar");
                }
            }

            // -- P59 Verwundeten-Sprung (T. 01.12., Player-44.log DG016) ------
            // Own wounds (vitality < full - the damage wheel is public own-
            // card state) PLUS top-half printed damage EV (the SAME 2*ev >=
            // field max gate as DyingWindow: "es müssen schon starke
            // verwundete Gruppen sein") ride class 4 above every reaction
            // class - the wounded heavy hitter must act BEFORE it can be
            // hunted down in the queue. S2+ (a reaction push, like R1).
            // A printed supporter never jumps (T.: officers are by far the
            // weakest group); unknown cards never jump (EvKnown - "unknown
            // is never better"); a degenerate all-zero-damage field never
            // jumps (nothing to spend before dying).
            if (rung >= 2 && p54FieldMaxEv > Rational.Zero)
                foreach (var c in cands)
                    if (c.EvKnown && c.Fact != null && !c.Fact.Supporter
                        && c.Fact.VitalityFrac < Rational.One
                        && c.Ev + c.Ev >= p54FieldMaxEv)
                    {
                        c.Cls = ClassWoundedStrike;
                        c.Push = "WS";
                        c.Reason = "Verwundet und schlagstark: Sprung an die Spitze";
                    }

            // -- P66 Sterbefenster-Sprung der Elite-Offiziere (R6) ------------
            // T. ruling 03.12. (Player-45, Weiss vor dem ATST): the dying
            // PULL that P59 denies to supporters is owed to the ONE
            // supporter class whose board the mission actually turns on -
            // the PRINTED Elite-Offizier (OfficerExecOrder). Narrow gate,
            // identity not strength: vitality at or below the Sterbefenster
            // (P54's 1/4 yardstick) AND a shot landed on it this round or
            // the last (R-A attribution, public fact). Then it acts BEFORE
            // the field closes on it - "handelt, bevor die Runde ihn
            // überrollt". Every OTHER supporter stays exactly as today
            // (T.: "sonst alle anderen Supporter weiter NICHT vorziehen").
            // No strength floor: the law keys on the printed command, the
            // top-half EV gate would silence exactly the officers it saves.
            if (rung >= 2)
                foreach (var c in cands)
                    if (c.Cls == ClassBasis && c.Fact != null
                        && c.Fact.Supporter && c.Fact.EliteCommander
                        && c.Fact.VitalityFrac <= OrderPlanner.DyingVitalityMax
                        && c.Gv != null
                        && (c.Gv.LastShotRound == vround || c.Gv.LastShotRound == vround - 1))
                    {
                        c.Cls = ClassWoundedStrike;
                        c.Push = "DE";
                        c.Reason = "Sterbender Elite-Offizier: handelt, bevor die Runde ihn ueberrollt";
                    }

            // -- P68 (T. ruling 03.12. Q4): the death sentence rides the WS
            //    queue too. Same yardstick as the round cascade; without the
            //    threat table the P59 reading (wheels first) stands. ---------
            Dictionary<string, bool> sentTbl = null;
            if (zones != null && zones.ExpectedDamageByZone.Count > 0)
            {
                sentTbl = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var c0 in cands)
                {
                    DeploymentCard cc0 = null;
                    if (c0.Fact != null && c0.Fact.CardId != null)
                        catalog.TryGetValue(c0.Fact.CardId, out cc0);
                    sentTbl[c0.Id] = OrderPlanner.DeathSentence(
                        c0.Fact, cc0, zones.ExpectedDamageByZone);
                }
            }
            var sentLaw = sentTbl;

            // -- collision: class desc, seq desc, basis position asc ----------
            //    planPos is unique (plan slots + unknown block ranks), so the
            //    comparison is a total order - fully deterministic.
            cands.Sort((a, b) =>
            {
                int c = b.Cls.CompareTo(a.Cls);
                if (c != 0) return c;
                // P59 Verwundeten-Sprung (inside class 4 ONLY): the most
                // wounded group acts first - its window closes under fire -
                // then printed damage EV descends. Non-WS pairs never enter
                // the branch (Push guard), the old Dying/seq/basis lines
                // stay a total order exactly as before.
                if (a.Push == "WS" && b.Push == "WS")
                {
                    if (sentLaw != null)
                    {
                        // P68 (T. ruling Q4): the SAME verdict scale as the
                        // round cascade - sentenced first, then own EV; the
                        // wound wheels demote to the last tiebreak (Q2: raw
                        // wounds alone no longer decide).
                        bool sa, sb;
                        sentLaw.TryGetValue(a.Id, out sa);
                        sentLaw.TryGetValue(b.Id, out sb);
                        if (sa != sb) return sa ? -1 : 1;
                        if (a.EvKnown != b.EvKnown) return a.EvKnown ? -1 : 1;
                        int e = b.Ev.CompareTo(a.Ev);
                        if (e != 0) return e;
                        int w = a.Fact.VitalityFrac.CompareTo(b.Fact.VitalityFrac);
                        if (w != 0) return w;
                    }
                    else
                    {
                        int w = a.Fact.VitalityFrac.CompareTo(b.Fact.VitalityFrac);
                        if (w != 0) return w;
                        if (a.EvKnown != b.EvKnown) return a.EvKnown ? -1 : 1;
                        int e = b.Ev.CompareTo(a.Ev);
                        if (e != 0) return e;
                    }
                }
                // P54 Sterbefenster (see OrderPlanner.DyingWindow): within one
                // class, the candidate whose own window closes with the
                // heroes' next activation strikes before the healthy field -
                // its damage is perishable, the other one can wait. Pre-P54
                // vectors run full vitality, so the branch is inert there by
                // construction; both flag states fall through to the old law
                // (total order via seq/basis stays intact).
                if (a.Dying != b.Dying) return a.Dying ? -1 : 1;
                // P78 Kettenpflicht (see flag block): WITHIN one class the
                // comms holder rises above the healthy field - placed after
                // the Sterbefenster line on purpose (the dying window always
                // bites first, T. 19.12.), and the class comparison above is
                // untouched (no holder ever crosses a class line). Two
                // holders: more open chain targets first, then printed
                // damage EV desc; everything else falls through to the old
                // seq/basis law. Pre-P78 vectors carry no comms fact, so the
                // branch is inert there by construction.
                if (a.Chain != b.Chain) return a.Chain ? -1 : 1;
                if (a.Chain && b.Chain)
                {
                    if (a.ChainTargets != b.ChainTargets)
                        return b.ChainTargets.CompareTo(a.ChainTargets);
                    if (a.EvKnown != b.EvKnown) return a.EvKnown ? -1 : 1;
                    int ce = b.Ev.CompareTo(a.Ev);
                    if (ce != 0) return ce;
                }
                // S-D Bedrohungsordnung (concept 13.3, card t_c52dd34b):
                // among Wachzone candidates only - higher printed damage EV
                // first, no-catalog candidates last (unknown is never
                // better). Pre-S-D vectors carry no "WZ" push, so this
                // branch is inert there by construction.
                if (a.Push == "WZ" && b.Push == "WZ")
                {
                    if (a.ThreatKnown != b.ThreatKnown) return a.ThreatKnown ? -1 : 1;
                    if (a.ThreatKnown && b.ThreatKnown)
                    {
                        int t = b.Threat.CompareTo(a.Threat);
                        if (t != 0) return t;
                    }
                }
                c = b.Seq.CompareTo(a.Seq);
                if (c != 0) return c;
                return a.PlanPos.CompareTo(b.PlanPos);
            });

            var win = cands[0];
            if (!pendingSet.Contains(win.Id))
                throw new AssertionError(
                    "ReactionOrder.SelectNext: pick '" + win.Id + "' left the pending " +
                    "list - permutation invariant broken (never activate what the App " +
                    "did not hand as non-exhausted)");

            var sb = new System.Text.StringBuilder();
            sb.Append("TACTICAL next r").Append(roundNo).Append(" -> ")
              .Append(win.Name).Append(' ').Append(Account(win));
            if (cands.Count > 1)
                sb.Append(" ; vor ").Append(cands[1].Name).Append(' ').Append(Account(cands[1]));
            sb.Append(" \u2014 ").Append(win.Reason);
            why = sb.ToString();
            return win.Id;
        }

        static bool seqVisible(long seq) { return seq > 0; }

        /// Symbolic proximity per the Last-Seen-Ledger (R-B): the hero's
        /// latest anchor THIS round is "at:<group>" - a public presence fact
        /// (hypothesis kind for hits; consumers of proximity read exactly
        /// this symbol, never a coordinate).
        static bool LedgerAtThisRound(FeedWorldView view, string groupId, int vround)
        {
            foreach (var h in view.Heroes)
                if (h.LastSeenRound == vround && h.LastSeenZone == "at:" + groupId)
                    return true;
            return false;
        }

        // Account segment of one candidate for the debug why-line. Shape per
        // card spec:  |R2:3001(seq 41)|basis:2|  (seq omitted when the event
        // carries no visible seq; push "Basis" for an un-pushed figure).
        static string Account(Cand c)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append('|');
            if (c.Cls > 0)
            {
                sb.Append(c.Push).Append(':')
                  .Append((long)c.Cls * ClassBlock + Math.Min(c.Ordinal, ClassBlock - 1));
                if (c.SeqKnown) sb.Append("(seq ").Append(c.Seq).Append(')');
            }
            // P63: the waiting lane prints its negative class as points
            // (same shape as the positive pushes) - an account line that
            // hides WZ/WR would read like a plain basis candidate. Only
            // ever rendered for the new Cls < 0 candidates - the classic
            // "|Basis:0|" output is untouched for every pre-P63 vector.
            else if (c.Cls < 0)
                sb.Append(c.Push).Append(':').Append((long)c.Cls * ClassBlock);
            else sb.Append("Basis:0");
            sb.Append("|basis:").Append(c.PlanPos).Append('|');
            return sb.ToString();
        }
    }
}
