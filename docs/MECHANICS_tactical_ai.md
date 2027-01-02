# Tactical AI — Mechanics Behind the Scenes

Mechanics reference for the Tactical AI mode, written in the style of the IC2 concept
docs. Every value in this document is read out of the shipped code and data files — file
and class names are given so anything can be checked. Diagrams are Mermaid (render
directly on GitHub).

- Code: `ImperialAdmiral/Assets/Scripts/TacticalAI/` (pure-C# decision core in
  `Core/`, Unity adapters at the top level)
- Data: `ImperialAdmiral/Assets/Resources/Languages/En/tactical_*.json`
- Tests/verification: `tools/TacticalAiHarness/` (parity harness), `Assets/Tests/` (NUnit)
- Player-facing doc: `docs/WIKI_tactical_ai.md`

---

## 1. Design principles (what the mode is allowed to be)

1. **Zero new input.** No feature may ever ask the human to report positions or states
   into the app. Everything the AI reads is either already in the app's mission data or
   already entered while playing. This is enforced in code, not just on paper (§5).
2. **Fair information.** The AI sees only public table knowledge. Hidden information
   (hero cards, dice, hands, villain deck) has no representation in the AI's vocabulary;
   the event feed **rejects unknown payload keys fail-loud** (`WorldEventFeed.Append`).
   The legacy hidden bonus-effect rolls never fire while a tactical mission is active.
3. **Human as actuator.** The app plans and orders; the board is the rules engine. Every
   order is an if–then tree whose conditions the human evaluates on the real board
   (range, line of sight). The app never decides "the hero stands on tile X".
4. **Determinism.** Same campaign seed + same mission + same difficulty ⇒ identical
   orders, purchases and market draws. The skill layer uses its OWN RNG stream derived
   from the mission seed; the legacy shuffle/dice RNG is never touched, so the
   "switch off" path stays bit-identical to the original app.
5. **Difficulty = decision quality, never power.** All five levels choose among the
   IDENTICAL set of legal options; a level changes only the selection (rank band,
   filters, delays, lookahead). Stats, ranges, action counts and option legality are
   never touched — verified by an option-set diff test that must always be empty.

## 2. Architecture

```mermaid
flowchart LR
  subgraph App [IC2 app - existing classes]
    SE[SagaSetup / CampaignStructure\nper-mission badge]
    SC[SagaController\nMedPac policy, round start]
    ME[MapEntityManager\ndeployment point pick]
    DGP[DeploymentGroupPopup\nactivation popup]
    EH[MissionEventHandler\nXP / reward hooks]
    CM[CampaignScreen\npersona chip + badges]
  end
  subgraph Bridge [Unity adapters - TacticalAI/]
    BR[TacticalAIBridge]
    WE[WorldEventsUnity\npassive capture]
    UI[TacticalAISettingsUI\n4 settings rows + badges]
  end
  subgraph Core [Pure C# decision core - TacticalAI/Core/]
    SET[TacticalAISettings]
    WF[WorldEvents feed+projection]
    HP[HeroProfiles]
    FC[Focus / Doctrine]
    OP[OrderPlanner / ReferencePlanner]
    TL[ThreatLedger]
    SK[SkillProfile S1..S5]
  end
  SE --> BR
  SC --> BR
  ME --> BR
  EH --> BR
  BR --> WF
  BR --> OP
  WE --> WF
  UI --> SET
  OP --> SK
  OP --> FC
  OP --> TL
  FC --> HP
  WF --> OP
  OP --> DGP
```

The core is Unity-free (it is compiled as a standalone project by
`tools/TacticalAI.Core/` for the parity harness), so the exact decision code that ships
in the app is the code the tests replay.

## 3. Where settings live

`TacticalAISettings` (serialized like other app settings; since M6p the FRESH defaults are
master switch **ON** at difficulty **S5/Thrawn** — a stored player value always wins):

| Setting | Values | Consumed by |
|---|---|---|
| Master switch | OFF / ON (default ON) | every hook; OFF means the legacy code path executes verbatim |
| Difficulty | S1..S5 named Recruit…Thrawn (default S5) | `SkillProfile.For()` (§8) |
| Explain | NONE / FULL (default NONE) | popup "why" lines |
| Info text | ON / OFF | rules reminder block on popups |

Per mission, a campaign-mission badge cycles `AUTO → OFF → S1..S5 → AUTO`; `AUTO`
follows the global difficulty. Mission-level choice is stored on the mission item and
resolved at mission start (`TacticalAIBridge.TacticalMissionActive()`).

## 4. What the app actually knows (the world feed)

All of this is ALREADY digital in the app when playing a Saga mission; the mode reads it,
writes nothing back:

| Knowledge | Source in existing app data |
|---|---|
| Map geometry: tiles, walls, doors, room/region layout | mission `mapSections` / tile entities |
| Objective entity positions (terminals, crates, tokens, DPs) | entity list with `entityPosition` + type; ~1,660 deployment-point entities carry position + side |
| Round number, round limit (incl. runtime re-wires), objectives announced | `gameVars`, `OnChangeObjective` |
| Which deployment points were chosen, spawn groups | DeploymentManager state |
| Own group positions at spawn and own movement (the AI placed them) | the mode's own orders (spawn DP + activation outcomes) |
| Own group damage | the OPTIONAL per-group wound-tracker dial next to the deployment card (it is not tied to individual figures; if a table doesn't use the dial, the model only learns losses through Death/Removal events) |
| Hero wounded / defeated status | hero card toggles (`heroState.isWounded/isDefeated`) |
| Which hero activates when (public activation order) | the hero's END-of-turn activation-chip flip (`SagaHGPrefab.OnActivation1/2` writes the GroupActivation log line — M6s-B7; the ONLY carrier of `HeroActivated`) |
| Threat spend/replacement | `gameVars.threat`, threat ledger hooks |
| Campaign bookkeeping: hero items, known skills, XP | CampaignManager state (read-only) |

**What NOBODY in the app knows, by design:** figure positions on the physical board, line
of sight, hero hand/exhaustion state. These remain human calls at every difficulty.

### Event vocabulary (the complete surface)

`WorldEvents.cs` — append-only, per-mission, sequence-verified and hashable. Kinds:

`MissionStart, Spawn, Move, Death, Removal, ObjectiveChange, TileChange, FocusChange,
ThreatSpend, ActivationStart, ActivationEnd, HeroActivationStart, HeroActivated,
HeroWounded, HeroDefeated, GroupDamage, RoundEnd, DoorOpen, DoorClosed, SectionActivated,
EntityInteract, PlayerSelection, HeroDeployed, RoundLimitChanged, VictoryConditions,
MissionObject`

(The list grew with the shipped chains and every kind sits in the closed set below:
`DoorOpen`/`DoorClosed` = R-A digital door flips; `SectionActivated` = a map section
became publicly visible — deactivation carries NO kind on purpose, a section the feed
has no event for stays through-pass, never "closed"; `EntityInteract` = a
Token/Terminal/Crate flipped its digital `isActive` (doors ride their own R-A pair);
`PlayerSelection` = the prompt-box button/click logger line, joinable with the flag
flips by seq adjacency; `HeroDeployed` = a hero/ally entered through its printed blue
entry field (M14e/P33-H2 — one event per field the ledger carries, the SET is the
honest claim); `RoundLimitChanged` = the clock was rewired at runtime (M8/F5);
`VictoryConditions` = the mission's public win wiring (P33-H4b, below); `MissionObject`
= an object whose own text prints the attackable rule (P33-H4c, below).)

Payloads carry only public values (names, zone labels, rounds, wheel damage numbers,
threat balance). Unknown keys are rejected. Position coordinates are structurally
outside the payload alphabet; the ONE scoped exception is the `position` key, allowed
by `KindScopedKeys` on `MissionObject` only (the printed map position of an attackable
object is public briefing data). A `door_feed` and a `section_feed` leak-guard fixture
pin that the GLOBAL position rejection stands — the H4c hop learned this the honest
way: a first design that opened the key loosely failed both guards on the first harness
run and was corrected to per-kind scoping.

**Player contract for `HeroActivated` (the activation-chip rule).** The only
carrier of this event is the hero's end-of-turn activation checkbox flip, and
the law on the consumers is strict: the flip must come at the END of the
hero's turn — after the damage is announced, the kills are removed and every
interaction is declared — because ALL table-event attribution keys on it: the
closer-law credits (M14a), the hero activation window close, the section
observations (`SectionSpace.cs`), the M10b retro channel ("the hero whose turn
closed after the event did it") and the focus handoff. A turn whose chip is
never flipped is, to the AI, a turn that never happened; a chip flipped at the
START misattributes that hero's whole turn to the previous closer. This is a
table discipline the docs state in player words in
[`WIKI_tactical_ai.md`](WIKI_tactical_ai.md) ("golden rule of the table").

**P52 flip attribution (26.11., `SectionSpace.cs`).** The contract got a
completion, not an exception: in live play the runtime NEVER emits the
window-open event (`HeroActivationStart`), so live observations cannot wait
for a window. A section observation or door flip that arrives with no open
window buffers and rides the next chip flip of the SAME round - the M6s-B7
closer causality, the same seam the M10b retro channel rides. Two edges pin
the honesty: a round advance before the flip kills buffered facts
unattributed (Null-Law twin - history is not causation), and a real window
keeps VORRANG on the anchor (a window fact is always newer than the buffer
it meets at the flip). Pinned by the `ss_flip_*` cases in
`section_space.json`; player words in WIKI ("An observation without a window
still finds its hero").

```mermaid
flowchart LR
  A[app emits event\nwhile playing] --> B[WorldEventFeed.Append\npublic-keys only, fail-loud]
  B --> C[project to planner view\nWorldEventVector]
  C -->|delayed by beta rounds| D[planner belief state\nrings, zones, heat]
  D --> E[order planning]
```

Hero positions are modeled as **zones and rings, never points**: when a hero activates
the model widens a reachable ring around the last public location; a
`HeroWounded/HeroDefeated` flip during imperial activation says "a group could reach and
shoot that hero" and narrows the area. Difficulty controls how fresh this feed is (§8,
beta).

## 5. Focus selection (who gets shot at)

`Focus.cs` + `OverlordFocus.cs` + `HeroProfiles.cs`. The round's focus target is
computed once per round, announced publicly at round start (and re-ranked each
activation from the same keys). The shipped comparator (`Compare`, keys in order):

0. **Aim mark** (public designation — the mission text or the Imperial feed names
   a hero; most recent designation first). This is the ONLY human input that
   ranks above everything else.
0a. **Axis key (P33-H4b, slot 1a in `OverlordFocus.cs`, vectors `axis.json`)**: when
   the mission's own win wiring says the Empire wins by this rebel figure's death
   or forced retreat (`imperialWinBy=allyDefeated` - ally slot from
   `fixedAlly`/`specificAlly` incl. the name hop, or `heroWithdraws` (P45) - the
   mission's OWN hero: actor=`specificHero`, name via the hero card; the dead
   ally boilerplate must not masquerade as the axis), that hero leads directly behind the aim mark — a public mission-file
   fact outranks every local round fact and the whole threat economy ("Fokus-Priorität
   wie Designation, explizit statt Text-Glück"). Two masks keep it honest: the flag
   rides ONLY the chase patterns per activation (the stand duties run the BLOCK law;
   the round-level designation already carries the key), and it lives ONLY for
   rebel-authored objectives — on an Imperial-authored objective the named ally is OUR
   escort figure and hunting him would be the polarity misread. No parsed wiring ⇒
   both rows false, slot inert, every pre-H4b vector byte-identical (Null-Law). Log
   basis token `achse`, riding directly behind `mark` in the `basis=` chain.
0b. **Reach partition (P87, T. rulings 27.12.; ORD track only — live from skill
   rung 4, `focusRung >= 4` in `OverlordFocus.Rank`; vectors `p87_*` in
   `overlord_focus.json`)**: candidates split into three blocks by what the
   activating figure can PROVE about attackability — its own printed speed plus
   the accuracy gate of its printed attack pool (the distance the pool still
   hits on average) form a reach BAND over the section graph. **Block A**: the
   hero's FACT anchor sits in the figure's own section (provably attackable —
   P50's attack-window reading, as a fact). **Block B**: anchor in a PROVEN
   neighbour and band >= 2 (possibly attackable — the P68 mirror law).
   **Block C**: everything else. A > B > C; inside each block the whole chain
   below runs unchanged (the partition orders, it never filters — permutation
   law). In this era the two retaliation keys below LEAVE the head chain and
   ride the threat number (key 1) as flat surcharges: fact shooter +3/2, mask
   suspect +3/4 (B5 half), and **Ballung** +1 per activation THIS round that
   (dev.7, T. 28.12., second scale ruling: "die Vergeltung ist mir noch zu
   hoch" - +2/+1 came down to +3/2/+3/4; dev.6 had established the bracket
   scale itself: the original +10/+5/+12 sat at 4-10x the typical threat
   bracket of 0.5..3 damage/round and drowned threat, wounds
   and hardness alike - the weights now ride the bracket's own scale;
   earlier eras: +10/+5/+12, dev.2 briefly raised Ballung to
   +12)) already named the hero a provable primary target — the app's own
   target-choice ledger (board-visible; session-scoped like `_roundFocus`,
   honest limit recorded). UNGEDECKELT (B7): the surcharges may overtake the
   base value in exceptions — playtest tunes, no cap (P89 note: the
   "percent law" this clause once guarded against is retired - one economy
   law for all four postures since 28.12.). Ballung resets at round
   end and a hero's counter falls to 0 the moment his wound flips (B4: no
   follow-up fire credit on a wounded hero). Fail-closed: a row-pair with a
   side at -1 never splits; no section space or figure zone => every row -1 =>
   the whole chain is bit-identical to the pre-P87 law (Null-Law). Below rung
   4 (the REF track S1-S3) the old chain below runs untouched.
0b-alt. **Reaction keys** (era < rung 4 — chain R-D/S-D/S-E): `Reaktion` (the
   hero who shot THIS activating figure inside an open window this round), then
   `Wachzone`, then `Vergeltung`, then `Maskenvertrauen` — fact-track before
   suspicion-track, each null-inert when its card/module is not in play. In the
   P87 era only `Wachzone` and `Maskenvertrauen` stay head slots (fact-track
   before suspicion-track still holds); `Reaktion`/`Vergeltung` act as the
   surcharges of 0b instead. The activation-ORDER exception R1 "Vergeltung"
   (`ReactionOrder`, all skill levels) is untouched by all of this.
0c. **Objective actor** (M10b): the hero credited with the last mission-objective
   progress (activation-window attribution from the world feed, never a position
   read) OUTRANKS the entire counter/role doctrine below; two objective actors
   tie-break by most recent engagement (Player-19). The +1 threat bump is
   per-tier and rides on top of the number. ONE exception since the PlayerFinale
   playtest 15.11 (P42a): under a `woundAll` counter the healthy-first slot of
   0d LEADS — the carrier keys are threat estimation and estimation never
   outranks the win condition itself (see 0d).
0d. **Wound-objective law** (`woundAll` counter class, wounded-focus fix 03.11,
   final phrasing 06.11, slot law corrected 15.11 P42a): when the mission's
   printed END demands wounded heroes
   ("all heroes wounded"), a hit on an already-wounded hero earns ZERO counter
   progress — so healthy heroes rank first, the ×2 finisher economy is OFF, and
   within the healthy the printed chip vector orders: `[healer-kit 3, supporter
   2, plain 1, identity-healer role 0]` → mobility → damage-EV (lexicographic,
   `HeroProfiles.ChipKey`). The healthy-first comparison LEADS the whole
   counter block — above the 0c carrier keys (the 03.11 header always said
   FIRST counter slot, but the Player-19 carrier keys silently moved in front
   of it the same day; EMPIRE1 finale r9 proved the cost: three wounded, the
   last healthy hero untouched while the army beat a wounded carrier). Without
   the counter none of this exists — the
   null-counter canon stays bit-identical.
1. **Threat value per hero** — current law (M15–M25, T. rulings 05.–06.11): the
   hero's TRUE standard-weapon dice from `tactical_hero_cards.json` (never the
   printed attribute pool — "auf der Heldenkarte stehen nur Attribute") plus the
   weapon's price-energy (`weapon_ev_per_1000_cost × tier × cost / 1000`, M17:
   E-11 +2/5, lightsaber +3, gloves 0). The score itself is the **band average**
   (M19, Player-28 DL-44 finding; two-economy law since M27→M29, see those
   sections): every distance 1..reach is paired once, and each distance is
   ONE attack with the ONE strongest weapon that can physically fight there
   (M29, T. ruling "Zwei-Ökonomien-Bande"). Ranged candidates compete
   for the gun slot ONCE — `score(gun) = Σ_d≤gate ev(d)+price` over the whole
   band, argmax wins, no per-distance gun switching (the M19 free switch let
   a strictly weaker printed pistol win single cells; the M26 replace decree
   and the M27 single-weapon rule were both shortcuts, see their sections).
   Melee options (a P hero's printed attack, melee items, attribute-bound
   pools) score their OWN coverage cells under the melee economy — no
   distance accuracy spend (M20 distance-inert rule) — and take a cell only
   with a STRICTLY greater own-economy value (dice + price); a tie keeps the
   gun, reach wins ties. Distances no option can fight at count as 0. The
   operand is a mean over distances, never a sum over weapons: no cell ever
   combines two weapons, one attack = one weapon (T., 06.11.). In hold
   postures
   (protect/stall) that average is percent-weighted — and since M20 (T.
   melee ruling, 05.11) WITHOUT a range cell:
   `threat = 100 × (60% × score/(8/3) + 40% × band/3)`
   with fixed anchors (max exchange EV 8/3 = RR item weapon, band 3). Range
   is counted exactly once — inside the band average (wide weak bands dilute,
   melee pays nothing); the old 10% × range/7 cell double-counted reach and
   only taxed printed melee heroes. In kill/wound postures the band average
   stands raw. Wound rides purely
   through the printed `tempoVerwundet` (no percent malus — proven redundant).
   Since M21 (T. ruling, 06.11) the printed ability effects count too, as
   language-independent SKILL-ID pins in the hero's `effekte` asset block (schema
   `tacai.hero_cards/5`): a hero whose ability prints a Blast/Explosion adds a flat
   hold-posture increment of half the printed value in damage-EV terms
   (`1/2 × H × 2/6 per round` — Fenn: 1H healthy, 2H once his printed upgrade card
   `fenn07` is equipped); tempo cards (`fenn01` "Taktisches Vorrücken") raise the
   hero's band tempo in the healthy AND the wounded state (speed 5 / 4; since
   M22 also `diala05` "Kunst der Bewegung" for Diala Passil). Unknown skill ids
   never match — an absent `effekte` block is the null law, every pre-M21 hero
   parses bit-identical. Both summands print as their own EXPLAIN clause.
   Since M22 (T. ruling, 06.11.) the same block can print a SUPPORTER
   role: `supporter.always` pins identity (Davith Elso the commander, MHD-19),
   `supporter.skills` pins chosen cards — Diala Passil is a supporter while she
   carries `diala02` "Machtadept" (friendly reroll) or `diala03`
   "Kampfmeditation" (friendly Focused); her `diala05` "Kunst der Bewegung"
   ("Apply +1 Speed") rides the tempo-pin law (72→85 healthy, 58→72 wounded).
   The supporter flag is read ONLY by the woundAll chip law (supporters are
   chipped first — `HeroCard.SupporterEffektiv` into `ChipKey`); it never
   moves a threat number: eliminate stays pure dice (findings 06.11. §1).
   M24 (T. ruling, 06.11.) added the HEALER pin (`healer.skills` — printed
   repair kits like the MHD-19 sets): a hero who can repair wounds is chipped
   BEFORE the supporter class ("Heiler mit Priorität ausschalten"). M25
   (same day) extended the block with `angriffs_bonus` (printed extra attacks —
   Gideon's `gideon07` "Hammer und Amboss" and `gideon08` "Meisterleistung",
   each HALF of one neutral attack EV, flat on the damage operand like the
   blast), `genauigkeit_pins` (equipped cards printing static accuracy —
   `loku08`, `vinto04`, `drokkata03`) and the hero-row prints
   `waffenGenauigkeit` (weapon line, rides BOTH states: CT +2, Loku +1,
   Saska +1), `genauigkeitGesund` / `verstaerkungGesund` (healthy-side prints
   only — the side law: `wiki_heros_raw` models wounded-side abilities for 16
   of 21 heroes, Loku has NO 'b ability' print, so his "Clear-Minded" +2 AND
   his recon-token synergy end with the wound; his All-Weather Rifle's +1
   Accuracy rides on). Accuracy consumption is the EXISTING keyword seam of
   `Dice.BuildAttackStats` — the M12d pairing rule couples the pips with the
   damage exactly like item accuracy. Schema `tacai.hero_cards/5`.
   Campaign purchases still count twice: the bought weapon moves the score
   (M17), the XP-ability index stays the economic basis (M4) — the hero who is
   really strongest on THIS campaign, not from a tier list.
   **Basis fallback (P33-H4b, Player-33 gap a2):** a rebel figure with NEITHER a
   printed card row NOR a curated profile (the mission's special NPC ally — the
   Draylen class) is priced from his REAL printed deployment values: `BasisDice`
   (attack die colours), speed and health from the live card. ALL FOUR postures
   take the exact printed EV (P89, T. ruling 28.12. - the hold postures left the
   M16 percent law together with the card rows; printed `basis_speed` no longer
   prices anywhere); a missing range is never a penalty. Basis token `basis`
   marks such a row.
   Both facts present on a priced hero ⇒ the fallback inputs stay null and the
   card/curation path runs bit-identical (Null-Law) — Player-33's `threat=-` row
   was the gap this closes.
2. **Wound economy** (`EconOf`, non-woundAll only): ×2 in the removing races when
   the figure can actually finish the wounded hero (printed wounded bar fits the
   figure's damage EV — the sim's ERLEDBAR law, M10a part 2). Protect/stall rows
   carry no doubling (the penalty there is already the printed tempo).
3. Deterministic parity + tie chain: for no-profile rows wounded first, then
   EquipmentIndex (tier × price), AbilityIndex (XP sum), attack dice, health;
   then squad row left-to-right, then hero id.

The popup's "why" line states which key decided ("the mission objective names
him", "highest firepower among the remaining heroes", "finishing him counts
double — except when the mission demands new wounds"). No hidden dice, no
randomness except the documented skill-layer fumble draw.

## 6. Doctrines (how a group plays the mission)

`Doctrine.cs` + `PatternWeights.cs` (M13u). Each group gets one of the named patterns
per round from **one single rule engine for every mission**:

1. **Printed movement law first** (no dice): a deployed Stativ/Tripod can only Guard —
   its printed rule forbids moving while set up; Massive groups never roll Hunter.
2. **Public weight row**: every group matches a row in
   `Resources/Languages/En/tactical_pattern_weights.json` (printed-flavour distribution,
   e.g. Stormtrooper 55 Advance / 10 Hunter / 25 Guard / 10 Block; bounty hunters
   60 Hunter; E-Web 100 Guard). First match wins; a catch-all row covers the roster.
   The file is reviewable in the repo — fairness rule: no hidden modifiers, ever.
3. **Mission-structure modifier as DATA, not code**: when the mission structurally
   defends (a Terminal entity or an escort priority target is in play), the authored
   defend row shifts it: Advance −25, Hunter −10, Guard +20, Block +15 (clamped at 0;
   a positive shift can open a pattern the row never carried). No second code branch —
   the mission clock's final third switches the row off (hunt phase), announced once.
   LAGE rows (CONCEPT_panel_klartext_v2, T. 25.12.): a third additive data-row space
   `lageModifiers` bends the SAME distribution in the direction the mission's WIN
   CONDITION points — `<posture>_end` in the last quarter of a timed mission (stall:
   wall +10/block +10/advance −10/hunter −10; protect: hold +8/press −5; eliminate:
   press +10/hunter +5 — "2 rounds left" means OPPOSITE things per win path, so the
   clock never has its own direction), `favor_*`/`against_*` on the fielded-groups vs
   living-heroes ratio (≥1.5 / ≤0.7), `goal_*` one row per escape/critical zone the
   ring feed believes hero-occupied (cap two). Direction is the EFFECTIVE
   doctrine posture after the phase law (hunt/defend) — the layer AMPLIFIES
   the direction the phase system picked (which is itself win-wiring-aware:
   defend flips to hunt in the end phase only when `imperialWinBy` says the
   kill ends the mission) and never contradicts it; the defensive flavour
   splits on the feed posture (stall = wall vs. the rebel race, protect =
   shield around our own escort figure). Public inputs only (victory
   wiring, feed counts, ring knowledge); missing source → no key → dice
   bit-identical (Null-Law). The popup states the RESULT as the
   plain-language `Befehl:` line — the raw draw value moved to the Debug
   channel (see EXPLAIN panel §).
4. **Per-round draw**: seed = mission session key ^ Fnv1a64(card id + round), so the
   doctrine is stable within a round, differs per mission, replays identically. The rolled
   doctrine NAME stands permanently on the doctrine line of
   every activation popup — since T.'s playtest of 21.11. **ABOVE** the primary-target
   line (was: under it): the doctrine is the single most decision-relevant fact of an
   imperial activation (zone doctrines like Guard/Hunter/Block decide the attack more
   strongly than the target choice — the AI never sees the board, the player should read
   the lever first), independent of EXPLAIN (M6p). (P82, 25.12.: the popup was
   rebuilt - the raw draw value "Muster-Wurf: N/100", the Rang line, the risk line and
   the focus-score detail moved OUT of the panel onto the forensic Debug channel; see
   the P82 section at the end of this file.) Player-facing terminology (T. 21.11.): the internal focus target is called
   **„Primärziel“** in the German UI („Fokus-Ziel“ retired across all 11 language files;
   `focusZone`/„Fokuszone“ — the hunter's area brand — is UNAFFECTED and keeps its name),
   English surface: "Primary target". Soft-wish brackets (T. 24.11.): under the zone
   patterns guard/hunter/blocker the bridge prints the name parenthesised on the target
   line (`Primärziel: (Fenn)`) — the doctrine's zone outweighs the target wish there;
   aggressive/support/ambush print the bare strict wish. Blocker attack branch (T.
   24.11., second ruling): the printed tree offers the board choice "ein Held oder
   Primärziel ... → diesen angreifen" — a human Imperial may take any hero in range or
   the primary target; the planner itself still computes the attack against the focus
   target (ActionBuilder target=focus) and EXPLAIN discloses that. Brackets are BRIDGE presentation
   only (`plan.TargetWhy`): `plan.TargetName` stays the bare identity for UI highlighting,
   the EXPLAIN reason line stays bare, and no Core/fixture text changes. Full localized
   text inventory per doctrine:
   `docs/EXPORT_doktrin_texte_2026-11-21.md` (regenerable: `tools/export_doktrin_texte.py`).
5. On top of the roll the two persona layers still apply unchanged: the captain's guard
   band pins the back half of the advancing squad in defend deployments (S4/S5), and
   persona pattern multipliers bias flips.

No asset / no matching row -> the legacy M4 classification branch runs bit-identical
(the pre-M13u fixtures stay green either way).

## 7. Round and activation pipeline

```mermaid
flowchart TD
  A[IncreaseRound] --> B[Bridge.OnNewRound]
  B --> C[project world feed\ndelay per beta]
  C --> D[plan round:\nfocus, doctrines, activation order\nthreat spend per economy]
  D --> E[order list shown\nas plain-language line]
  E --> F[human activates a group\nlegacy spinner still exists OFF-mode only]
  F --> G[Bridge.TryBuildActivationPlan]
  G --> H[popup: focus line,\ndoctrine line, action tree,\nwhy lines, optional villain option]
  H --> I[human executes on board:\nevaluates range/LoS conditions]
  I --> J[GroupDamage / Move events\nback into the feed]
  J --> F
```

Key classes: `TacticalAIBridge.OnNewRound` (planner trigger), `TryPeekNextActivation`
(order preview for the UI), `TryBuildActivationPlan` (popup content),
`TryChooseDeploymentPoint` (reinforcement placement, §11).

Action economics on the popup follow the printed rules: at most two action slots, one
attack unless the card prints more (attack cap; IG-88-style multi-attack cards print
their own exception), doors cost an interaction action.

## 8. Difficulty = the SkillProfile table

`Core/SkillProfile.cs`. Each level is a parameter set; NOTHING else differs. The legal
option set is identical at every level (enforced by test).

| Param (meaning) | S1 Recruit | S2 Stormtrooper | S3 Veteran | S4 Commandant | S5 Thrawn |
|---|---|---|---|---|---|
| RankLo/Hi (focus rank band) | 2–4 | 1–2 | 1–2 | 1 | 1 |
| MissRate (fumble widens band) | — | 0.30→3 | 0.10→3 | 0.05→2 | — |
| CounterBlind (ignores wounded/killable) | **yes** | **yes** | no | no | no |
| Horizon (lookahead: 1 reactive / 2 race window 1 / 3 window 2) | 1 | 2 | 2 | 3 | 3 |
| FeedDelay (world feed staleness in rounds) | 2 (halved) | 2 | 1 | 0 | 0 |
| Positioning quality | first legal | hillclimb | shortest path, no lane-avoid | full planner | full planner |
| Economy (threat saving) | dump everything now | save 1 round | save 2, ±12% noise | save 2 | save 2 |
| Rho (risk judgement depth) | 0 always press | 1 only extreme | 2 thresholds | 2 thresholds | 3 full incl. threat replacement value |

Notes:
- All fumbles/draws come from a per-(seed, level) RNG stream — a higher level never
  gets luckier, only better.
- S1/S2 being `CounterBlind` is why "Veteran is the turning point": from S3 the wounded
  marks actually drive focus order.
- "Plans two rounds ahead" (S4/S5) is a **race computation against the heroes'
  reachable area** (movement envelope per ring), not a prediction of player decisions —
  it scores positions by how much they shrink the heroes' options.

## 9. Threat economy

`ThreatLedger.cs` + `RiskPosture.cs`. The Imperium's spendable threat is the mission
threat budget the app already tracks; the ledger models what is on the table (spawned
groups, their damage state) and what replacing a wounded group would cost. The economy
parameters (save rounds / force-after-idle / dump) decide when new groups may spawn;
risk posture (rho) decides between press / hold / disengage per group using own group
damage state (from the optional dial when the table uses it, plus death/removal events in
any case) and ring distance — with the fallback clauses printed on the popup.
`ThreatSpend` events flow back into the feed so the human sees the ledger reasoning in
the explain texts.

## 10. Villain special abilities and keyword rules

From S4 up, a third popup block can propose ONE special action per activation — only
from the `{A}` abilities **printed on the shipped villain card data** (17 printed
abilities: e.g. Darth Vader's Force Choke, General Sorin's Bombardment, Bossk's Wildfire;
Vader/Thrawn print none, so they get no block). Conditions shown are the card's own
printed conditions; the human judges whether they are met. Keyword mechanics that come
from unit keywords rather than cards (e.g. Stativ/Tripod "movement OR attack, never
both", attack caps) are enforced as printed text on the popup, never as hidden
modifiers. One example with a visible effect: a card that **prints Assault**
("multiple attack actions each activation" — the shipped roster prints it on
E-Web Engineer, E-Web Elite, AT-DP and IG-88) gets both action slots rendered as
attacks; every other figure keeps the printed one-attack-per-activation cap.
The keyword is read from the card's own printed ability line in every shipped
language, never from a hidden table.

## 11. Reinforcement deployment

`OptionalDeploy.cs` + `TryChooseDeploymentPoint`. Where a newly spawned group enters is
chosen deterministically from the plan among the mission's legal deployment points
instead of a random DP pick. Since M14c the deterministic chooser has a **mission
objective anchor** (Missionsziel-Anker): the mined table
`Resources/Data/taktische_mission_critical.json` (schema `tacai.dp_anchor/1`,
regenerated by `tools/dp_anchor_mine.py`, never hand-edited) lists per mission FILE
the scenario-critical entities (Terminal/Token/Crate) as GUID + coordinates only —
language-neutral, no names (the M14b trait-filter law holds for the whole DP path).
At decision time `TacticalAIBridge.MissionDpAnchors()` resolves each row by GUID
against the LIVE map entities — live position and live section owner are the truth,
a row the live map does not carry drops (data-exists, never an invented anchor).
**P33-H4 (T. 08.11) extends the anchor set with the DYNAMIC ANKER-LAW**: every
map section the mission activated per MapManagement event (the feed's
`SectionActivated` fact without the resync baseline) anchors its WHOLE section
while it is still live (`TileManager.IsMapSectionActive`, the same phase law as the
mined rows); such a section anchor claims the tier but no position — coordinates of
candidates inside it never leak into the ranking. The choice is now the ranked
**DP-Score** (`Core.DeploymentAnchors.ChooseScored`, one stage ladder, decided
sequentially): (a) DP section == anchor section first; (b) distance to the nearest
live anchor INSIDE that section (world distance across section borders is still
never compared); (c) battle-zone distance — `SectionGraph` hop lower bound from the
DP's section toward the Kampfzone (anchor sections + the S-D threat/contest/ring
zones; a recorded route beats no recorded route, absence is never a penalty);
**(d) the P61 SEAL claim (T. 01.12., Player-44 r6)** — when an objective
section (anchor or zone) is a pure-Banned hole for the Massive card being
placed, the Core's existing seal doctrine (`InteriorLaw.SealSection`: nearest
OPEN section over passable ground, fixed tie = BFS layer then ordinal id)
names the open ground hugging it, and a usable DP standing there gets a
claim (harness vectors `dp_score.json` `p61_*`). Pure claim-raiser: no seal
fact, no seal section occupied, or a non-Massive card ⇒ zero rows marked,
the ladder is bit-identical; no DP is ever demoted, so rebels can never
"enforce quiet" at a DP, and the seal is open ground by construction — the
law never spawns into the hole. The forensic line `[dp-seal] card=… banned=…
seal=…` prints per pass; (e)
the friend leash as a **Vollrecht** (own group's section wins after all
spatial stages — concentration instead of splitting the landing); (f)
DP-DIVERSITAET — a
point the deploy ledger already recorded loses to an unused one (the Green-1 cluster
of Player-33 §3; inert when every point is used); (g) every remaining tie falls onto
the PRE-EXISTING seed chain (sessionSeed^round → name → GUID). With NO fact at all
(no anchor, no zone, no ledger data) the legacy chooser line runs bit-identical
(harness pin `dp_anchors.json` D1, live law gate `DpScoreGate`, vectors
`dp_score.json`). Each choice logs one language-neutral line naming every
candidate's score parts
(`[dp-score tier=… anchor=<GUID>|<section-GUID>[/dyn] dist=<n> zone=<n>|— leash=0/1
fresh=0/1 all=<rows>]`). Fairness: section activations, objectives, ledger points
and zone beliefs are all public mission knowledge — the human knows them from the
mission brief and the board, so anchoring spawns near them adds no hidden
information. The printed optional-deployment rule is honored for eligible cards.
Deployment remains public: the human could have made the same choice with the same
information.

## 12. Integration hooks (the complete touch list)

Every place the app was touched, all guarded so OFF = legacy verbatim:

| Hook | App class | What it does when ON |
|---|---|---|
| Settings rows + badges | SettingsPanel (UI tab), campaign mission rows | master/difficulty/explain/info |
| Round start | `SagaController` IncreaseRound | planner round plan + feed advance |
| Activation popup | `EnemyActivationPopup` / `DeploymentGroupPopup` | plan-based popup, MedPac/bonus suppression |
| MedPac policy | `SagaController.OnMedPac/ApplyTacticalMedPacPolicy` | MedPac fully off (reference rules) |
| Reward text | `MissionEventHandler` + `ScrubMedpacRewardText` | crate MedPac rewards skipped & text scrubbed |
| Deployment point | `MapEntityManager` | deterministic reinforcement entry |
| XP hooks | `MissionEventHandler` CM6/CM7 | anchors present, **retired**: hook logs and skips (personas decision) |
| Campaign load/save | `SagaCampaign` | unchanged in release — Imperial deck/agenda state models exist but are not persisted/wired |
| Campaign UI | badge chips + persona display | no IMPERIUM panel in this release |

## 13. Fairness invariants (each one has a test)

1. Master switch OFF ⇒ byte-identical legacy behavior (no hook executes).
2. Hidden bonus-effect rolls cannot fire in a tactical mission.
3. All difficulties share one legal option set (option-set diff must be empty).
4. Event feed has no vocabulary for hidden information; unknown keys rejected.
5. The skill RNG is a side stream; legacy shuffle/dice RNG untouched.
6. Agendas' secret text never renders before resolution requires it.
7. Same seed + level ⇒ identical plan hash (`WorldEventFeed.HashOf`, log hash).

## 14. Verification (reproducible by anyone)

- **Parity harness** (`tools/TacticalAiHarness`, plain dotnet console): replays
  machine-generated golden vectors exported from a Python reference model the C# core was
  ported from; full run **45,266 checks / 0 fails** (count after the section-space chain closed 2026-11-04; 44,788 pre-chain + 478 additive section checks). Two ~250k-line vectors are not
  shipped in this PR (the harness SKIPs them; they regenerate on request).
- **NUnit**: 45 tests in `Assets/Tests/TacticalAI/Editor/` (fairness invariants above,
  settings/badge cycling, hook isolation, vector mirrors).
- Run locally: `dotnet run --project tools/TacticalAiHarness -- ImperialAdmiral/Assets/Tests/Fixtures/tacai`

## 15. Known limits (honest list)

- No point-position world model and no LoS model — by design (§1); the human resolves
  sight lines at the board.
- One group per enemy card id (planner state keys on card id).
- Higher difficulties fall back to the reference brain on missions without the tactical
  world feed — logged loudly, never silent.
- Announcement-only card effects (see §12) require the human to apply them — deliberate,
  so no hidden engine behavior can appear.

---

## Reactive layer — as shipped (2026-11-04)

- **Feed attribution (RA, 7d1dcd8).** `GroupDamage` carries victim+index;
  the shooter is resolved against the open hero-activation window
  (lastActivator closes it; `strikePending` at RoundEnd) in
  `WorldEventsUnity.cs`. Doors enter as GUID events.
- **Strike = objective work (Player-21-b + -22, T. 04.11).** Two laws in
  `WorldEventVector`. VOCABULARY LAW first (Player-22 incident, T.'
  #1002 EMPIRE2 log): the feed's `Validate` throws on ANY payload key not
  in `WorldEventFeed.PayloadKeys`, and the old seen-ledger marked a group
  consumed BEFORE the Append — so the freshly added `critical` key silently
  killed every garrison Spawn (poll error, spawn lost forever), starved the
  strike law and Davith stayed focus. Triple fix: `critical` registered in
  `PayloadKeys`; PollGroups marks seen ONLY after a successful Append and
  quarantines a failing spawn for honest retry (warn-once); the harness
  pre-validates every fixture payload through the now-public
  `WorldEventFeed.Validate` — the Core-only harness had shipped past exactly
  this class of bug, so fixtures now trip the SAME law the poll loop enforces.
  GARRISON, TWO-FACTOR (Player-22, T.' objective-
  panel screenshot law: "Truppen, die NICHT Missionskritisch sind, würden
  den Missionsmarker auf sich ziehen - dicker Bug"): (1) the Spawn carries
  a `critical` FACT - the emitter reads the group's deployment override
  (`gameVars.dgOverrides`, `setTrigger`/`setEvent != Guid.Empty`: the
  mission file wires THIS group's defeat to scenario machinery; EMPIRE2's
  diner garrison DG006/DG047 are wired, the mid-war Stormtrooper DG002 and
  probe droids DG012 are NOT); and (2) the group is the CURRENT phase's own
  spawn (deployed during/after the last ObjectiveChange). Rounds alone
  dragged the marker onto ambient mid-phase waves; the flag alone would
  credit a last phase's kill during this one - only AND arms it. EMPIRE2's
  "Sucht im Diner nach dem Duros." never names the garrison (the naming
  bullet in the objective PANEL is not the feed payload), yet fighting the
  garrison IS the phase's objective work. CLOSED-WINDOW CREDITS: the closer
  who finishes a `strikePending` window also takes the marker. The door-opener
  Davith case: no attack = no marker (he lost it to CT-1701 who shot the
  phase troops). BEFORE the first ObjectiveChange the garrison channel is
  closed (initial vectors byte-identical). `engages` = named-hero canon
  branch OR two-factor garrison branch; pinned `p21_garrison_strike_window`
  (critical=true) + `p22_ambient_spawn_inert` (critical=false stays inert) +
  `p21_prechange_spawn_inert`. Canon prints `|crit=0|1` ONLY where the
  Spawn carried the key (data-existence law, old vectors byte-identical).
- **Ledger (RB, b893b58).** `WorldEventVector.cs` stores `obj:` /
  `door-GUID:` / `at:` facts with `fact|hypothesis` grading — symbolic
  last-seen anchors; the projection stays coordinate-free outside the hole.
- **Order (RC, 2bbf4d8).** `ReactionOrder.SelectNext` re-evaluates the
  remaining pool at EVERY activation click; no interrupt feature, no flag.
- **Focus (RD, fc8200e).** Reaction key in `OverlordFocus.Rank`
  (`reactionHero` resolved via `ReactionHeroFor`; null => every pre-R-D
  canon vector byte-identical). Compare-slot pinned.
- **Officer (OA–OC, 4772efe/a91232a/e9ac6a6).** Supporter flag +
  `OfficerEmergency` cascade; `TreeKindFor` picks Keep/Emergency popup
  trees (11 languages); supporter pattern rows split; advance/leash laws.
- **Section space (S-A..S-E, 20c283a -> 3463c41, 2026-11-04).** Positioning
  layer shipped: section graph, mask beliefs, trust table, exceptions and
  consumers — full description in the "Section-space module" section below.
  Still true after S: the feed remains a state-differ, there is STILL no
  line-of-sight wall model (the section graph models section-to-section
  passability, not sight lines), and the old R-chain `Belief.cs` remains
  harness-only (zero app call sites, grep-pinned by the law scan).

---

## Section-space module (chain S-A..S-E — 2026-11-04, player-visible)

Positioning layer per `CONCEPT_positionierung_v1.md` (work dir). Landed as
S-A..S-E; closing QA (fresh-worktree re-run on the full chain) closed PASS:
L1/L2, Z1–Z6, law audit and language gates all green, canon proof
44788 + 478 additions = 45266 with zero existing-fixture touches
(`findings_sektionsraum_qa_2026-11-04.md`, local QA record):

- **S-A (20c283a).** Feed producers, state-diff pattern like doors
  (`WorldEventsUnity.cs`): `SectionActivated` (hook at
  `TileManager.ActivateMapSection`, caller MissionEventHandler),
  `EntityInteract` (entity isActive diff keyed by GUID + PlayerSelection
  logger join), mission-critical table as data file.
- **S-B (7f4c191).** Pure Core module: `SectionGraph` (tri-state edges —
  unknown edges are ALWAYS passable, no blocking conclusions ever),
  `sec:` ledger facts next to `obj:`/`door-GUID:`/`at:`, `SectionMask`
  per group (deploy-fact seeding), speed trace (section changes per
  activation window), disjunctives (anonymous victim, HeroWounded).
  Mandatory fixtures: guard/objective-section case, new-section-with-
  intruder case. Section census documented.
- **S-C (1611aeb/1dc3b99).** Mask update rules wired into a
  SectionSpace projection per computation in the app lifecycle; trust
  threshold as DATA table (rational constant); skill curve — exception
  rules run at ALL skill levels (fact-reaction is fairness, not an
  intelligence bonus), mask refinement / posture clamps / support
  navigation gate by skill; calibration rail (audit channel only).
- **S-D (cef788b + 0b9e7f6).** Consumer layer `SectionConsumers.cs`:
  guard-zone exception order (mission-critical object works first),
  C(shooter) retaliation key, 3c fresh-intrusion push priority,
  `PlanZones` feeds the planner's ringZones/contestZone, posture clamp
  (S3+, gated at the consumer). The **null law**: every entry point takes
  an absent belief/fact and returns the INERT answer — fallback ladder
  concept §10, "key OFF = today's canon", machine-pinned
  (`section_consumers.json`, inert pair: same stream, space null ->
  today's pick). Event-driven exceptions (Wachzone, Vergeltung, 3c) fire
  at ALL skill levels; ordering reaction > guard > retaliation
  (`law.slot_basis`).
- **S-E (4d4852e + 3463c41).** Z6 consumer: supporter MASK TRUST
  (`SupporterTargetFor`) — trusted own section with exactly one fresh hero
  anchor = strike behind the pinned fact-chain (focus slot 1e), diffuse /
  below-threshold / ambiguous = support with NO named target; the bridge
  only consults it at emergency stage None (fact beats mask, no second
  cascade). Dead S-D-era hook `SupportNavigationEnabled` renamed to
  `SupporterMaskTrustEnabled` and given its real consumer (zero dead keys
  remain, grep-pinned). `section_support.json` (9 cases, 92 checks) pins
  Z6 monotonicity numerically (support share 3/3 diffuse > 2/3 medium >
  0/3 tight) and the F3 zone order-flips decision-side (S2 and S4). 4 new
  player keys x 11 languages. F2 resolved as wording fix: calibration
  runs audit-channel against fixture reality, no live-rail promise.
- **Player-20-B (T. 04.11, "Go").** Focus-zone lock
  `SectionConsumers.FokuszoneHeadFor` (Baustein 7): the hunter brand — S3+
  gate INSIDE the entry point; zone = the critical sections the Wachzone key
  already consumes (never a guess); the first canon-rank hero factually
  anchored inside takes the head (no new ranking, permutation law intact);
  null law pair everywhere else. The bridge consumes it only while ALL fact
  keys are silent (reaktion/wachzone/vergeltung beat the brand — the shot
  back stays a fact, not a chase). Popup tree family `apTreeHunter` +
  officer/elite/keep variants (DE/EN, stale-asset fallback to the aggressive
  rows) rides the SAME rung via `SkillRungNow()`, so plan and popup cannot
  diverge; disclosed on the focus line (`ordFocusFokuszone`) and the EXPLAIN
  line (`ordExplainFokuszone`), Debug channel `fokuszone`. 7 hand-pinned
  laws (`fokuszone.*` checks) over the real feed path. Companion law from
  the same playtest: `buff_before_receiver` EXEMPTS support groups whose
  printed command is the plain +2-movement order
  (`GroupFacts.MovementBuffOnly`, bridge fills it from the printed ability
  law). Player-21 closed the loophole from the other side (T. log r1:
  the plain officer reached PlanPos 0 on RAW guard-fit score): the
  HEAD-SLOT law now also guards the base order — a plain-buff group never
  activates first; it swaps with the first non-plain group (an all-plain
  order keeps its head — the law cannot outvote what it cannot replace).
  Runs after chains, finisher-last and the missa step so nothing can undo
  it; S1 index canon untouched; the elite officer (executive command) is
  NOT demoted — early starts are his; reaction pushes (R2 Schutzpflicht)
  still outrank the order law. Executive command and plain support keep
  the chain slot (`order_plan.player20.*`, `order_plan.player21.*`).
  Canon: 45266 → 45282 checks, additions only, no existing fixture
  touched.
- **Befehlszeitpunkt law (Player-24, T. 04.11 „Go").** The blind
  `buff_before_receiver` treated commands like stat buffs — the printed
  cards (De enemies.json, DG004/DG005/DG006, verified 04.11) say otherwise:
  the plain Befehl is a campaign RE-ORDER (the receiver interrupts for A
  TURN — zero net action gain, so the Player-21 head demotion stays its
  whole story and the new law never speaks for it); the elite
  Vollstreckungsbefehl is the only command that CREATES an action
  (interrupt: one movement OR attack). Only the elite's slot is therefore a
  timing question at all, and `CommandTiming.ForRound` decides it per round
  on zone facts: named receiver = the living attack-pattern group with the
  highest PrintedEvTotal x VitalityFrac (finisher key; unknown card = never
  bet on), slot follows the PAYLOAD — a FRESH hero anchor inside the
  receiver's zone means the troop activates first and the interrupt pays
  the second attack (tag `receiver_before_buff`, direct adjacency survives
  `finisher_last` through a quiet follow-law re-anchor); no anchor, the
  supporter goes first and the command's movement leg doubles the troop's
  reach this round. The printed 2-field ring stays TABLE knowledge: same
  zone = zone-fact claim in the why-line, anything else hands the check to
  the table (E2 discipline, the app never sees cells). The bridge feeds it
  from the `SupporterMaskTrustEnabled` rung (S4/S5); below and on every
  failure the blind chain runs bit-identical. `officer_timing.json`: 11
  decision vectors on the real feed path (recorded + reviewed line by line,
  silence laws hand-pinned) + 4 plan-consumption cases (before-relation,
  adjacency after the finisher pull, engaged-weaker adjacency, blind canon
  intact). **Player-24.log review follow-up (T. 04.11):** the raw-EV
  receiver pick had sent the plan across the map (Diner garrison engaged,
  receiver = far stormtroopers) — receiver choice is now TIERED: groups
  whose zone carries a fresh same-round hero anchor compete first
  (`engaged_first_over_global_ev`), the global strongest is the
  no-contact fallback (all pre-review vectors untouched — record diff
  verified additions-only). **Review 2 (same day, T.):** a command is
  given to ONE named figure, never to a group — the ordered stormtrooper
  attacks with ITS dice. Receiver ranking therefore switched from
  WithEv.PrintedEvTotal (GROUP sum, overrates crowds) to the card's
  PRINTED PER-FIGURE attack EV x VitalityFrac (`FigurePayloadKey`);
  `command_pays_one_figure` pins the deliberate flip (4-figure squad vs
  1-figure squad of the same card: per-figure EV ties, lower Index wins —
  the old key would have picked the crowd). Every pre-review vector runs
  n_alive=1, so all of them are untouched by the key change.
  Same review: the decision now also prints per
  activation in the Player log (`TacticalAIBridge::timing DGxxx:` + the
  public-safe why line; silent where the law never spoke).
  Canon: 45312 → 45370 checks, additions only + the two law flips pinned
  in `engaged_first_over_global_ev` / `command_pays_one_figure`.
- **Canon through the whole chain:** 45174 -> 45312 checks. Additions
  only, with ONE deliberate law-flip exception: `p19_causal_strike_closer`
  flips its expected objective_actor from empty to Jyn Odan because the
  Player-21-b closed-window credit now also moves the marker (commented in
  the fixture). Every new behaviour fires only on a present fact or a
  trusted belief, never on absence; Player-22's `|crit=` column prints
  only where the Spawn carried the key, so every pre-Player-22 vector
  stays byte-identical.
- **Player-25 laws (M14a–M14d, 2026-11-04).** Three facts, one text hop —
  all pinned on the real feed path.
  **Closer attribution (Closer-Zuschreibung, M14a, `WorldEventVector.cs`).**
  The window path was dead in the live game: `HeroActivationStart` never
  fires there and `LastShotHero` was never set, so the whole Vergeltung
  lane slept (T. 04.11; the strike channel has proven the same closing
  law live since M6s-B7). New key `shotPending` (group -> {hit seq, hit
  round}): a `GroupDamage` WITHOUT an open window arms the pending credit
  for THAT group — hit-gain: the first hit of the round counts, groups are
  independent. The next `HeroActivated` of the SAME round is the **closer**
  (Schliesser): the hero whose activation closes the damage credit becomes
  the suspected shooter. `RoundEnd` deletes the credit (history !=
  causation) — the table discipline reads *mark your damage before the
  round ends*: a hit after the round's last hero activation credits
  nobody. The window path stays untouched and takes precedence: a later
  in-window hit (higher seq) is never overwritten by the older pending
  credit (Seq-Guard; fixture `p25_window_vorrang` pins both paths in one
  vector). Consumers unchanged — `OverlordFocus.ReactionHeroFor` (S2 lane),
  `ReactionOrder` R1-push and `OfficerDoctrine` E1 read the same fields and
  wake without any new event.
  **Spawn visibility (M14a, `WorldEventsUnity.cs`).** `SessionStart` now
  restates already-deployed enemy groups as `Spawn {resync:true}` — payload
  identical to the mid-session `Resync()` (group/size/name/critical/resync,
  every key already in the vocabulary register, no new vocabulary; the
  Player-22 append-before-seen law applies verbatim). These are resync
  FACTS, not claimed events. Consequence: start troops (DG015/DG047 in the
  Player-25 log) are visible to the wake zone, the mask and EXPLAIN from
  the first round. Honest boundary: the SessionStart resync is adapter
  code (Unity glue) — compile-pinned + projection-pinned
  (`p25_session_start_resync`); the live-board proof follows in the next
  playtest.
  **Deployment anchors (M14c, `Core/DeploymentAnchors.cs` + bridge):**
  mission-objective anchors on the deterministic DP choice — full law in §11.
  **Hunter text (M14d, ui.json only):** the shipped `apTreeHunter` stage 1,
  the hunter's creed and `ordExplainFokuszone` now name the hero *moving
  into* the focus zone as a candidate next to the hero working inside
  (several candidates -> the higher threat value, EXPLAIN shows it). Pure
  text hop: `FokuszoneHeadFor` is UNCHANGED — the plan-side lock still
  heads on the hero factually anchored inside; the widened candidate set is
  the board-level doctrine the human evaluates from the popup.
  Canon: 45370 → 45426 → 45485 checks, additions only. Three existing
  canon vectors gain the `|shot=|` column per law (`p19_causal_strike_closer`
  `|shot=Jyn Odan|3|2`, `sd_vergeltung_mask_track` `|shot=JY|8|2`,
  `sd_vergeltung_ambiguous` `|shot=JY|5|2`) — record → review → pin; all
  readouts stayed byte-identical (mask-channel retaliation never reads the
  fields).

---

## Activation planning, in depth (Noldorion question, 2026-11-04)

Source of truth: `OrderPlan.cs` (port of sim/order_plan.py, concept 3.4.1),
`Patterns.cs` (concept 3.5), `SkillProfile.cs`, `ThreatEconomy.cs`,
`ReactionOrder.cs`. Everything below is stated code behaviour with file
anchors — no design wishes.

### The contract

`OrderPlanner.PlanRound(roundNo, groups, cards, posture, skill, rng, ...)`
(OrderPlan.cs:308) computes the round's activation order as a **pure
function**: no wall-clock, no private RNG instance — the caller-injected
skill rng is the only randomness, seeded per round via
`sessionSeed ^ round * GOLDEN` (the same formula the legacy dice used, so a
recomputation reproduces identical draws; ReactionOrder.cs header,
SectionsReactionOrder.cs:150 pins it). The result must satisfy
`AssertPermutation` (OrderPlan.cs:464): every living group appears exactly
once in the plan — enforced at runtime and exercised by the harness
(SectionsB.cs:396).

### Inputs the planner may legally know

`GroupFacts` (OrderPlan.cs header + class docs) carries four kinds of
information only:

1. **Printed strength** — DeploymentCard dice/HP/speed/size (cards are
   public data).
2. **Public posture** — mission doctrine state (public per M2a.1).
3. **AppView-sanctioned beliefs** — zone bands (ring zones, contested
   zone). Zone granularity only; hero coordinates never enter a plan.
   *App status: fed since S-D — `SectionConsumers.PlanZones` derives the
   bands from the section belief (objective section + overlaps); the
   decision-side order flips are pinned for S2 and S4 in
   `section_support.json`.*
4. **Instruktions-Ledger** — the App as command authority owns the groups'
   own Soll-Positions (own orders are own knowledge, 3.3.3 Nr. 2b).

### Posture and patterns (the "posture" half of the wiki line)

Two posture vocabularies coexist **by design** and answer different questions.
The **doctrine posture** (`hunt`/`defend`, Debug lines `doctrines planPosture=…`
and `patternRoll … planPosture=…`) is
the structural mission state behind `ClassifyPattern`'s dice rows and the guard
band (the "Punkt-2" phase rule); it has no word for stall. The **planner
posture** (`eliminate`/`stall`/`protect`/`deny`, Debug line `feedPosture=… round=N`)
is the round stance derived from the public feed and drives formation, focus
measure and clamps. An escort/infiltration mission legitimately prints `hunt`
and `stall` side by side in the same round — different layers, not a
misclassification.

Posture is derived per round from public feed state, not chosen secretly:
the objective-verb law (`WorldEventVector.DerivePosture`: protect words win,
then — since M23 — imperial attack verbs, then the round clock, then stall
verbs, fallback eliminate) sets the stance; the bridge's doctrine phase rule
(defend → hunt phase flip,
TacticalAIBridge.cs "Punkt-2") feeds `ClassifyPattern`, which assigns each
card a pattern and discloses the roll in the EXPLAIN / Debug channel as
`pattern|drawPct|dist` tokens (bridge `_patternRoll`) — "what did the AI
draw" is auditable. Patterns (Patterns.cs, concept 3.5) are **tiebreak
overlays and movement shackles only, never legality changes**: aggressive
(shortest attack path), guard (guard-zone clamp until threat), blocker
(holds the path valley of the heroes' terrain-cost field), hunter
(from tier 3 the **Fokuszone lock** — target is the hero factually anchored
in the focus zone, pass-by heroes outside it are ignored, retaliation
outranks the brand; the plan-side pick is unchanged since M14d, while the
shipped popup text additionally names the hero *moving into* the zone as a
board-level candidate — see the Player-25 laws entry; below tier 3 the
hunter plays the aggressive rows
verbatim — popup trees `apTreeHunter*` ride the identical rung gate),
support (distance ≥ 2
from heroes, keeps its most wounded ally in LOS), ambusher (inert until a
hero is inside AMBUSH_RADIUS).

### Printed threat budget (the "threat budget" half)

Two distinct printed economies, both in ThreatEconomy.cs:

- **Mission threat budget / reinforcements** (`ThreatLedger`): income per
  round scales with living Imperials (`ProjectIncome(aliveImperials)` /
  `Tick`). Reserve groups carry the card's printed cost (cost reductions
  only via printed Imperial card effects, `EffectiveCost`). Release is
  deterministic: cheapest affordable first, ties by group id; a saving rule
  (`balance - cost >= save_rounds * projected income`) holds money for
  later waves; an anti-stall rule forces the cheapest affordable group
  after long idling. The ledger is private data — its entries never reach
  the public log (ThreatEconomy.cs header).
- **Printed strength as the planner's currency**: the strength-efficiency
  matrix multiplies printed damage EV x posture-fit of the pattern x
  proximity of known rebels (the zone bands of point 3 above — fed by
  `PlanZones` since S-D). P55 (T. Nov 28, Regelfakt): wounds NEVER reduce
  firepower — imperial and rebel alike — so the old attrition term
  (remaining vitality) is gone; the dice pool of a wounded group stays
  whole until it falls.

### From matrix to order: hard slots and laws

On top of the efficiency order, named synergy chains move pairs
(OrderPlan.cs:241): `buff_before_receiver` and `receiver_before_buff`
(the Player-24 Befehlszeitpunkt law made them ONE payload decision —
`CommandTiming` names which side the elite supporter earns: Bewegung vor
dem Empfänger, Angriff direkt nach ihm; P54 occasion limit, T. Nov 28:
while ANY receiver sits in its Sterbefenster, the chain re-anchors BEHIND
that receiver instead of jumping ahead — support for a group that may not
survive to its turn is wasted, tag `sterbefenster_receiver_first`, and the
named-receiver "before" wish loses to the closing window too),
`blocker_before_attached_attack`,
`finisher_last` (highest damage potential activates last — CONDITIONAL since
the P50 attack-window law, T. Nov 25: activations interleave with the heroes,
so if the ring feed believes a hero ring around the CANDIDATE's own zone it
is attackable now and keeps its ring-lifted efficiency rank instead, tag
`attack_window`; no feed / empty feed / unknown own zone keep the tail pull
bit-identical. NO VictoryCounter exempts the window (P51, T. Nov 25 — woundAll
books wounds the moment damage lands, so its biggest damage source strikes as
early as it can; the counter only colors the pull's why-text). Vectors: `attack_window.json`).
`deploy_before_intercept` is DELETED (T. ruling Dec 25, CONCEPT_panel_klartext_v2
§1): fresh arrivals keep their plain efficiency rank — the per-click
re-evaluation law (Nov 4) re-plans hunter reactions on the REAL remaining
board, and hauling arrivals forward costs engaged groups extra hero
activations (P50 logic). The bridge logs `lawRemoved` wherever the old
condition would have fired, so playtests can re-check the decision.
The tempo law weights heavies/swarms (OrderPlan.cs:262,
286). Every deviation is logged per slot: `OrderSlot.Why` is a
public-safe German reason string carried in the order record
(OrderPlan.cs:108, 127).

### Skill binding S1-S5 (quality, not hidden luck)

Per OrderPlan.cs header and SkillProfile.cs: S1 = chance-free but
plan-less index order (old-app level); S2 = efficiency order, chains off;
S3 = chains + rough efficiency with seeded missers; S4 = full efficiency +
finisher-last, rare missers; S5 = full chain optimisation, no missers,
tempo law at full weight. Missers are implemented as a seeded draw against
`SkillProfile.MissRate` (OrderPlan.cs:417) and annotated in the plan
(`MissNote`, surfaced as "miss" in the order record). Skill levels share
one rng stream — no separate luck pot.

### Liveness: the order is re-planned every click

R-C (T.' 04.11 decision, ReactionOrder.cs): at EVERY press of
"activate Imperials" the order is re-scored from the REMAINING figures —
basis = `PlanRound` over exactly the pending list (App:
`GetNonExhaustedGroups()` per click), plus a reaction-push overlay from the
public event ledger. The round-seed formula is reused VERBATIM, so
mid-round recomputations roll the same seeded misses as the round start
(SectionsReactionOrder.cs:150). Determinism law pinned: same pending set +
same seed + same event stream -> identical pick AND identical account
(:130). The permutation invariant of the walk is checked as
`walk_multiset` (:95). No interruption, no skipping: every pending figure
stays pickable until it acted.

P54 (T. Nov 28, Player-42.log r3) inserts ONE key INSIDE a reaction class,
before the event-seq line: the **Sterbefenster** candidate — own remaining
vitality <= 1/4 AND printed damage EV in the field's top half
(2 x ev >= field max over the known candidates; `OrderPlanner.DyingWindow`)
— outranks the healthy field, because activations interleave with the heroes
and its damage is perishable: the window closes with the heroes' next
activation (same ground as the P50 attack-window law). Fairness-clean: own
wounds are own-card state (the wound tracker the imperial player reads
anyway) and printed EV is printed strength — no hero information.
P55 (T. Nov 28, Regelfakt) settled the sign question: wounds NEVER discount
firepower, so the Sterbefenster is the ONE lawful vitality effect on order —
it LIFTS the turn of a dying group whose damage is perishable; the old
attrition discount that once shared the VitalityFrac reading is removed. Inert by construction where it cannot
apply: full-vitality fields (every pre-P54 vector), no-catalog candidates
(unknown is never better), zero-EV fields, and BOTH-flagged fields (shared
key falls through to the untouched seq/basis law — total order intact).
The same predicate anchors the buff chain (see hard slots above): a
supporter never jumps ahead of a receiver with a closing window
(tag `sterbefenster_receiver_first`; already-behind stands quiet, no tag).
Vectors: `reaction_order.json` p54_* (lift, healthy twin, field-top-clause
twin, both-dying seq twin) + hand-pinned chain checks in
`SectionsB.cs` (`order_plan.p54.*`).

### Precise attribution of the fairness pins

The **id-multiset-equal-across-skill-levels** pin belongs to TARGET
selection (OverlordFocus.Rank; harness skill-21/22 fixtures) — the planner
side is pinned by `AssertPermutation` (runtime) and the RC walk multiset
check. Both sides share the principle (skill changes quality of choice,
never who is choosable), but the tests are different — keep the
attribution straight.

### Concept-level layering (where each piece sits)

legality (never touched by planning) -> pattern overlay (public roll,
shackles only) -> strength-efficiency matrix (printed value x belief x
posture fit) -> synergy chains and laws (named, why-logged) -> skill
binding (draw budget + miss rate) -> per-click re-plan over the remaining
pool (RC). Each layer is separately testable; each layer's inputs are
public, App-sanctioned, or the group's own orders.


## Printed-card law, wound objective, and data governance (2026-11-06, M24+M25)

What the 06.11. card audit changed under the hood, beyond §5:

- **Print honesty is the law.** Every effect enters exactly as the physical card
  prints it — verified against the `wiki_data` raw fields (`wiki_heros_raw.json`,
  `wiki_class_cards_raw.json`, `hero_weapons.json`), never against a paraphrase.
  Surge-prefixed (`{{Z}}`) and exhaustion-gated lines stay OUT (they are options,
  not prints); static lines are in. Three first-pass "damage buffs" were
  misreadings caught by this rule ({{V}} is the Evasion pip, there is no orange
  attack die in this system).
- **The side law.** Hero-card abilities live on the side that prints them.
  `wiki_heros_raw` models wounded-side ("b ability") prints for 16 of 21 heroes;
  heroes whose back side prints nothing (Loku, Fenn, Jyn, Biv, Davith) lose ALL
  card abilities when wounded. Loku's recon-token marker AND "Clear-Minded" +2
  end with the wound; only his weapon's static "+1 Accuracy" rides on. A missing
  b-print means "ends" — never assume a default.
- **Naming discipline (T. rulings, same evening).** No invented in-game
  words in player-facing texts: the woundAll counter class is presented with the
  mission's own words — **"Missionsziel 'alle Helden verwunden'"** — in DE and EN
  ui texts, the asset conventions and the code comments ("Wundzähler",
  "Wunden-Zähler", "Wunden-Tracker", "Battle Vision" all removed; residue-checked
  across all 11 ui.json). The basis label "mark" was corrected too: it is the
  *aim mark the mission objective names* ("Zielmarke dieser Runde: das
  Missionsziel nennt ihn"), not a wound marker — the old wording contradicted the
  shipped `ordMarked` text.
- **Generator ownership restored.** `wiki_data/tools/curate_hero_cards.py` had
  silently fallen behind (schema /2 since M21 while the asset grew M22–M25 by
  hand) — a regeneration would have wiped the curated pins. It is now the asset's
  OWNER again: SKILL_EFFECTS carries every pin (including the late `drokkata03`
  "Bank Shot" backfill — its raw `effect1: "+1 Accuracy"` print was audited from
  the start but never made it into the asset), `ROW_PRINTS` carries the hero-row
  prints, the key order matches the shipped asset, and regeneration is
  **idempotent** (regenerate + `cmp` is now a supported verification step).
- **QA battery updates.** `tools/m20_vector_sweep.py` was a corpse (its import of
  the renamed M19 module had died in the M21 rename — nobody noticed because the
  M21 sweep covered the same rows); it is now a thin forwarder to the canonical
  second implementation, `tools/m21_fenn_effects_verify.py`, which re-derives
  every card-basis row under the CURRENT law. `language_m13c_texts.py` is a
  one-time migration validator, not a battery entry. `m24_healer_verify.py`
  anchors follow schema bumps (/5).
- **Final 06.11. battery:** harness ALL PASS 45591 checks ×2 (deterministic),
  gate ALL PASS (incl. 11-language key parity), m21 sweep 71 rows + anchors
  0 drift, m22 ALL PASS, m24 anchors OK, m19 drift check empty, compile_check
  APP rc=0 errors=0 (285 files) / TESTS rc=0 (10 files).

## The carried weapon replaces the standard — M26 (T. ruling 06.11., Player-29 log)

**Trigger.** In the Player-29 session log the planner scored Jyn Odan with her
printed Green+Green pistol because the M19 per-distance switch let the strongest
pool at d=1 win that cell ("1:Green+Green"). T.' ruling: "Jyn hat den DL-44 …
Ein Blaster mit Reichweite 1 ist totaler Quatsch. Jyn ist kein Nahkämpfer." The
rule text backs it: for a hero the attack value *is found on his weapon item
card* — the hero attacks with what she CARRIES.

**Law (HeroCards.cs, band loop).**
1. A carried {{O}} (ranged) item weapon OCCUPIES the hero's ranged slot: the
   printed standard blaster never competes at ANY distance (`baseReplaced`),
   not even where its green dice would score higher at d=1. A {{P}} hero's
   printed melee value is never replaced (fists are the body, not a stored
   weapon); {{P}} items merely ADD a melee option at reach 1.
2. Every pool scores only inside its OWN coverage (`poolGate[i]`): base =
   printed Reichweite, a ranged item = its own accuracy gate (the same gate
   law that extends `RunnerRange`), a melee item = one cell. The free
   per-distance switch across the whole band is dead — Verena's gauntlets can
   no longer "shoot" at 4.
3. The display energy operand is the winners' ACTUAL surcharge share:
   `energy = Σ(winner's price-energy over the band) / reach` — a mixed band
   (Verena: melee item at 1, blaster at 2..) stays hand-re-addable.
4. `best_pool` (print) = the pool that won the most distances of the band.

**Verified shifts (record 06.11., port m21 re-derivation 0 fails).** Jyn Odan
(DL-44 Blue+Yellow, acc 4, green bonus 1/2): band cells 2 + 2 + 1.5 + 0.5 →
damage operand 19/12 → **3/2**, stall threat 76 → **74**. MHD-19 stays Blue+Yellow
printed — p19 tie now rides entirely on the price share (Verena 73/80 vs MHD
13/20, eqIndex holds the dearer gear first). item303 "Einsicht" (melee-only
Blue+Yellow, reach 1) became a REAL option at d=1 without buying phantom range
(m19_band_melee_inert: 78 → 54, energy 3/40 — paid as price share, never as
reach). Loku/Fenn without gear keep the M25 printed-bonus numbers (8/3 =
13/6 + 1/2).

**QA battery, M26 (06.11.):** harness ALL PASS 45579 checks ×2 (deterministic);
`m19_band_average_verify.py` re-ported to the new candidate law (20 drifted rows
0 fails before merge, 0 drift after); `m21_fenn_effects_verify.py` (canonical
second engine) 63 card-basis rows 0 fails; m22 ALL PASS; m23 rows=43 fails=0;
m24 anchors OK; fixture `overlord_focus.json` rebased via
`tools/m26_merge_drift.py` (style-proven surgical expect merge, 10 cases) with
fresh M26 explain-comments per case; compile_check APP rc=0 (285 files).

## The best weapon is a result, not a decree — M27 (T. ruling 06.11.)

**Trigger.** T. on the M26 law: "Hart auf die getragene Waffe zu gehen ist
nicht logisch, sondern einfach. Was ist, wenn der Held 2 Waffen gekauft hat?
Die Waffenrechnung muss bestimmen, was die beste Waffe ist. Und der
Standard-Blaster von Jyn ist schlechter als der DL-44 — das muss unsere
Rechnung auch ergeben." M26's `baseReplaced` was a rule, not arithmetic, and
its per-cell leftovers still "computed with" reach-1 weapons nobody would
equip (item301/item101 class).

**Law (HeroCards.cs, two passes).**
1. Options = every attack the hero owns: printed standard, each carried
   ranged weapon, each attribute-bound weapon pool. Coverage as under M26
   (`poolGate[i]`: base = printed Reichweite, ranged item = its own
   acc-gate, melee item = one cell).
2. `score(option) = Σ_{d=1..reach} (d ≤ poolGate ? ev(d) + price : 0)` —
   what the option delivers AS THE ONLY WEAPON over the hero's whole band.
   3. argmax equips; that single weapon then decides EVERY band cell
   (`threat = Σ cells(equipped)/reach + price-share`, price only on cells
   the weapon can fire). Ties keep the printed weapon (earlier pool).
   No per-distance switching (M19 artifact: "1:Green+Green"), no replace
   decree (M26 shortcut).

**What the arithmetic now shows (all re-derived, record 06.11.).** Jyn: GG
pistol band score 4/12·6=… → average 1, DL-44 average 3/2 — the computation
itself retires the standard (M26 demanded it by decree; same threat 74,
different justification). Two bought weapons simply compete (p19: Verena
item108 and MHD item109 - both GY guns - LOSE to the printed Blue+Yellow
standard in the pairing average; both heroes equip the standard, threats
tie at 1, the eqIndex price key still leads the dearer investment).
Diala Passil ({{P}}, carries item303 'Einsicht'): the argmax legitimately
EQUIPS her three-dice attribute pool weapon (printed Blue+Green+Yellow
healthy / Blue+Red+Green wounded — printed dice swap with the wound state):
operand 35/12 → 92 healthy, 43/12 → 94 wounded (was 116/115 while per-cell
switching mixed attribute-at-1 with base-at-2). Fenn's Fenn-with-Einsicht
row drops 83 → 69 for the same reason. m19_band_melee_inert: a
reach-1 melee option is now MATHEMATICALLY always worse than Verena's own
full-band blaster — "mit einem Blaster mit Reichweite 1 rechnet man nicht"
holds by construction; it only wins where the printed attribute pool really
out-scores everything else (Diala), and then it wins over the WHOLE band as
her one weapon.

**Direction note (honesty):** the single-weapon law is never more optimistic
than the old per-cell switch (the switch was an envelope). Where it lowers
threat (Diala 116→94, Fenn 83→69), the old number had been reading two
weapons into one attack. Jyn's "never underestimate" stays intact — her
DL-44 rides with full price surcharge.

**QA, M27 (06.11.):** harness ALL PASS 45579 checks ×2 (deterministic);
second engines re-ported (m19 band-law reference + the drift oracle now
delegates to `m21.threat21`, the full-law implementation; both tools gained
proper `__main__` guards — import = helpers only, run = verification);
m21 sweep 63 rows 0 fails, m22 ALL PASS, m23 43/0, m24 anchors OK; 16
drifted rows C# == port before the fixture merge (m26_merge_drift.py, 4
cases rebased + all six affected explain-comments rewritten); compile APP
rc=0 (285 files) / TESTS rc=0; gate ALL PASS. Lesson logged: two uncommitted
patches (fixture M25 rows, m19 position-key rank branch + layers) died to
`git checkout` the same day — the drift-oracle delegation exists so such a
loss can never masquerade as a passing check again.

## Two economies, one attack per distance — M29 (T. ruling 06.11.)

**Trigger.** M27's single-weapon law answered "which weapon is best" but
broke T.' lightsaber question ("Ich habe ein Lichtschwert und einen
Blaster — das Lichtschwert sollte gewinnen und nicht der Blaster wegen der
Distanz"): the band average punished melee options with cells they can
never fight at. The M28 "dominance override" patch that grew from it died
the same day — T. asked for the CONCEPT instead: "es muss unterschieden
werden, ob eine Nahkampf- oder eine Fernkampfwaffe bewertet wird … die
Panzerhandschuhe sind wirklich gut."

**Law (HeroCards.cs).** Two weapon economies, scored under their OWN laws:

1. **Gun slot (ranged economy, pays the distance accuracy spend).** All
   ranged candidates (printed O standard, every carried gun) compete over
   the whole band exactly as under M27 — argmax wins ONCE and holds every
   distance it covers. Multiple carried guns are legal and encouraged:
   the best one wins by arithmetic, per-distance gun switching stays dead
   ("mit einem Blaster mit Reichweite 1 rechnet man nicht").
2. **Melee economy (no distance spend — the M20 distance-inert rule).**
   A P hero's printed attack, every melee item, and attribute-bound pools
   score their own coverage (melee items: cell 1; P base: 1..printed
   reach) with their own dice law plus price.
3. **Cell law.** At each distance the value is the strongest weapon that
   can physically fight there; melee takes a cell only on a STRICTLY
   greater own-economy value — a tie keeps the gun ("Gleichstand +
   Distanz = die Waffe mit Coverage"). Distances nothing can fight at: 0.

**What it is NOT (T., same ruling):** never two weapons in one
attack — each cell is one hypothetical attack with one weapon. The
operand is a MEAN OVER DISTANCES, the empire's "expected damage per
attack if we land somewhere in her band" — never a sum over weapons.

**Direction property:** M27 ≤ M29 ≤ M26. The single-weapon rule never
over-reads a mixed loadout; the free-switch envelope never under-reads
it. Both bounds were wrong for opposite reasons and both are now gone.

**What the arithmetic prints (all re-recorded, harness 06.11.).**
Verena Talos + Panzerhandschuhe: cell 1 = gloves 2 + 3/10 (strictly
above the blaster's 3/2), cells 2–4 stay blaster → operand 6/5, threat
54, energy 3/40 (case renamed m19_band_melee_inert →
**m29_band_melee_overlay** — "melee never wins anything" was overruled
by T.' "die sind wirklich gut"). Diala + Lichtschwert: saber cell 1,
printed fists cell 2 → 55/12 wounded (116) / 47/12 healthy (115).
m29_saber_and_blaster (new case): item303 + item110 → saber head (d1,
operand 59/24, threat 82, energy 9/8, headline Blue+Green+Yellow) AND
the DL-44 beyond it — "saber wins over blaster" no longer means the
blaster is deleted. Fenn + saber: 83 / 5/2 — exactly the old M26
number, now derived cleanly (M26 had the same mixed cells but also kept
the illegal gun switching). p19/Jyn/Loku vectors: untouched (no melee
in them). The M28 dominance-override (defender-invariant strip test) is
removed from all three implementations — under M29 the saber wins with
dice, no decree needed.

## Where does the distance come from? (T. question 06.11.)

The model never sees the board. The distance axis is 100 % printed data:
the hero's `reichweite` from the card table, extended only by verified
ranged items whose own accuracy justifies a longer band (RunnerRange —
Jyn's printed 3 + DL-44 gate 4 = band 1..4, and the asset value is
`"reichweite": 3` in `tactical_hero_cards.json` — her 5 is TEMPO, and
Fenn has range 5). Averaging the whole band WITHOUT board knowledge is
the M19 ruling's point: the empire does not choose where it stands, and
runners run — assuming "we stay at 4" is exactly the optimistic bias
M19 removed. Actual board position enters one layer DOWN (target
legality, movement, blocking), so the chip order (who gets wounded
first) does not wobble whenever a figure steps closer. Static weapon
profile vs. tactics of the moment — deliberately separate.

**QA, M29 (06.11.):** harness ALL PASS 45582 ×2 (deterministic, +3 checks
= new case); m21 full-law sweep 64 card rows 0 fails; m22 ALL PASS; m23
43/0; m24 anchors OK; gate ALL PASS; compile APP rc=0 (285) / TESTS rc=0;
three drifted cases merged via m26_merge_drift.py (C# == port == the
throwaway concept probe — three independent implementations agreed on
every number BEFORE the fixture moved). Lesson logged: when a ruling
changes the LAW, prototype it in a throwaway probe with real numbers
first — M29 was argued and accepted on engine output, not on prose.
## Entry ledger, reaction zones, and the geometry census (2026-11-07, M14d–M14f)

The location question got its data foundation this day. Three layers, each
mission-frozen Tactical-only (the Legacy rail is bit-for-bit untouched —
standing rule, T. 06.11/07.11):

**M14d — deployment decision.** Reinforcement priority is a deterministic
law now, not a random pick (priority ranking over legal DPs, `bf15225`);
DP-anchor coverage/phase and the strict threat economy gate it
(`0bf3ae7`); persona economy hooks (CostFor/SwapDeployCandidate) ride the
`TacticalMissionActive()` seam, closing the three shared-rail legacy paths
(landing d1/d2, onslaught draw loop, M13c manual-optional window).

**M14e — the standort ledger.** `SagaSession.deployLedger` (save/loaded,
survives the Loch-Gesetz) carries THREE honest origins for EVERY figure:
`authored` (the mission file's own pointList — 293 of 297 start groups carry
a usable DP; the old in-memory recorder never saw the Specific flow — plus
authored Specific-event DPs at deploy time), `active` (the DP the Active-DP
choice actually used), `hero-entry` (the mined blue entry fields). None/
empty placement spots get NO row: honest unknown, ever. Hero-entry mining
law (`tools/hero_entry_mine.py`, fail-closed gates): blue Highlight AND
((theText ~ /deploy|place/ AND ~ /hero|helden|rebel/) OR (text empty AND
name=='Entrance')) → 134/138 missions, 143 entries, 8 multi-field, 4
fieldless (CORE11, CORE28, EMPIRE13, OTHER11), 0 false positives; a
multi-field mission is a SET of possible entry sections (SectionSpace
`_heroEntrySet`) — nodes exist, an anchor forms only when the set collapses
to one, an observation always outranks. `spawn.dp` rides the ledger into
SectionSpace: spawn belief seeds on the figure's OWN entry section. C4
friend leash in `DeploymentAnchors.Choose(ownSections)` acts ONLY in the
cross-section tie (anchor tier and intra-section distance keep Primat;
empty/no leash = bit-identical seed chain). Fixtures: `deploy_ledger.json`
(50 checks) + `dp_anchors.json` (92 checks).

**M14f — the geometry census and the reaction answer.** Census over all 138
missions / 2313 tiles (`docs/SECTIONS_census.md`): the grid is clean, but
only 3.5 % of tile contacts carry a Door entity and 228/260 doors float on
no contact, and `TileDescriptor` carries no opening/wall data — VERDICT:
physical tile geometry CANNOT ground sound rings (opening-vs-wall is
unknowable to the app). Rings therefore stay on the OBSERVED SectionGraph
(Grundgesetz: unknown = permeable; `DistanceLowerBound` −1 = no knowledge =
neutral, never "far"). On that graph the live proximity law ships:
`ZoneBelief.ThreatZone` = contestZone, else EXACTLY one fresh ring (several
rings without contest = no goal, neutral); `GroupThreatDist` =
DistanceLowerBound over the observed graph; `OrderPlan.Efficiency` lifts a
`dist==1` group by ONE fixed ×11/10 (dist 0 already rides the ring ×5/4 /
contest ×23/20 — no double signal; dist ≥ 2 unpunished — bonus-only pending
playtest calibration; the lift provably cannot flip finisher candidacy,
vectored). Gate S3+ (ladder fills the table only there; PlanRound
re-gates). Null-Law: absent/empty/−1 maps bit-identical to canon
(`nahe_plan.null_eq_*`, `gate_s2_identical`). Text law R3 §8.4:
`CleanSectionName` strips the "Section <n> - " boilerplate and refuses junk
(Start Section, bare Section, R1..L5, digits) — the explain line names the
reaction zone (`ordExplainNahe`) or falls back to a purely RELATIVE wording
(`ordExplainNaheRel`): never an id, never a coord; both keys in all 11
languages (UiCompletenessGate PASS). Architecture correction pinned in the
CONCEPT v3 addendum: `Core/Belief.cs` (BeliefState/AppView/SelectDoctrine,
Contest) has NO live caller — sim-theater only; the live rail is
SectionSpace → SectionConsumers → OverlordFocus. Forensic log lines for the
playtest (log-only, no decision reads them): `DeployLedger::card<-dps(origin)`
per ledger write, `TacticalAIBridge::SD-ZONES::zone/ring/contest` per S-D pull.

**QA (07.11):** harness ALL PASS 45657 checks; compile APP rc=0 (285 files)
/ TESTS rc=0 (10); TacticalAiGate + UiCompletenessGate + DeploymentFilterGate
ALL PASS; taboo lint 12/12; hero-entry miner + geometry census OK.

**The player-side consequence (why this sits next to the feed law):** the
entry ledger and the threat-zone belief both consume exactly the public
events the table writes — and the biggest single event carrier is the hero
activation-chip flip (§4 player contract). No flip, no observation, no zone,
no reaction: the ledger knows where figures CAME IN, the flip is the only
thing that says where the HEROES have BEEN.

## The P33 chain H1–H4c — Player-33 remediation (2026-11-07/08)

Findings source: `~/work/ia-ai/playtests/findings_Player-33.md` (HOTH12
"An der Schwelle", persona Feldherr, T. + Sohn). Laws:
`CONCEPT_drohungsbudget.md` (procurement) and `CONCEPT_missionsachse.md`
(§1–2.4, mission/object axis). The H4 DP-scoring law itself lives in §11
(dynamic anchor law + DP-Score), the posture rename in "Activation planning,
in depth", and the H5 procurement ranking has its own section directly below
— this section collects the chain parts not yet written down. Commits:
0a2aa25 (H1), e95b087 (H2+H3+H4 stacked honestly, per-hop QA on the kanban
cards t_db6814bb / t_0bd6f7d3 / t_31d8b805), ff42a0c (H4b+H5, likewise
stacked and QA'd per hop on t_d673a95d / t_94d361bb), e56a637 (H4c).

### H1 — landing presentation law (`SagaDeploymentPopup.cs`)

`HandleReinforcements()` FAIL-OPENs per the printed fallback: nothing legally
reinforceable ⇒ the treasury buys NEW groups. That fallback wore the upgrade
optic (topPanel/bottomPanel active with only R1 Init'd) — the uninitialized
second `ReinforcePrefab` thumb showed the prefab placeholder ("enemy name"
text + genericEnemy art, Player-33 screenshot). `PresentFallbackAsLanding()`
switches the fallback to the LANDING presentation: title `deployModeLanding` +
`threatIncreasedUC` bar (existing keys, zero new text in any of the 11
languages), the bought cards rendered into the landing slots full-size, and
BOTH upgrade containers + `reinforcePanel` explicitly hidden before anything
becomes visible. Thumb GameObjects are never toggled (`ReinforcePrefab.Init`
does not restore their active state); containers re-activate per mode via
`Show()`. The real reinforcement path (r1/r2 with both thumbs Init'd) is
untouched. H5's mixed runs reuse the same presentation (purchase +
reinforcement = a landing).

### H2 — hero start anchors (`DeploymentManager.cs`, `SagaController.cs`, `WorldEventVector.cs`)

The start deploy runs in `StartNewGame` BEFORE `InstantiateEntities`, so the
data-exists check dropped every blue hero-entry field: the INITIAL heroes —
the only figures whose entry section every player reads off the briefing —
carried no ledger row all mission (Player-33 §1: exactly one ring in the
whole mission, from the one mid-mission joiner). `ReplayHeroEntryRecords()`
replays the hero-entry law once the live map exists: same law, same
data-exists check, honest origin `"hero-entry"` (one law / one origin for
start deploy and mid-mission joins — the `DeployLedger::` audit line tells
which hero wrote when). Called on BOTH rails: fresh start right after
`InstantiateEntities`, resumed pre-H2 saves after `RestoreState`. Cards that
already carry a row KEEP it (an active row would outvote; the ledger's
last-write law is preserved by NOT writing). The dummy 3-hero squad filler is
excluded — no physical figure sits there, an anchor would be an invented
position. No field ⇒ nothing is filled (Null-Law); the call never throws into
the game loop (loud `Debug.LogWarning` instead). Feed side: one `HeroDeployed`
per ledger field; the projection REGISTERS the entering hero at view entry
(`case "HeroDeployed": Hero(v, hero)` — status healthy / never-acted, nothing
else changes), so round-1 rings, threat zones and the Nahe calibration have an
anchor for the initial heroes. Consumers sit only on the tactical bridge —
legacy bit-identical. Log: `ReplayHeroEntryRecords()::N hero row(s) anchored`.

### H3 — tracker bind law (`Core/TrackerBindLaw.cs`, `HPTrackerContainer.cs`)

Root cause of the mid-fight dial reset (Player-33 §2a: `[1,5,0] → [0,0,0]`
oscillation after an off-board deploy): the container committed the wheels on
EVERY close without an open/close transaction — a stray second close (card
re-shown behind a popup, then scene teardown) wrote zeroed wheels back onto
the board card, and the next open re-read the zeroed card, shuffling existing
damage onto wrong slots. New Unity-free law: `TryBeginCommit(ref wasVisible)`
— only `ResetTracker` (the open) starts a commit session, `OnEnable` never
touches `wasVisible`, so the `ShowMissionCard` null-wipe channel is
STRUCTURALLY dead (single commit per open, at BOTH commit paths). Wheels
re-read from the board object (`ResolveBoard` over `DataStore.deployedEnemies`)
— the popup copy is never authoritative (board-rebound). Forensics logs carry
caller + id + hash + wounds. Shared rail: the bug was equally real in legacy —
bugfix, not rule drift (pre-authorized on the card). The oscillation replay is
pinned in `tracker_bind.json` (ops sequence verbatim from the Player-33 log).

### H4 — pointer

Dynamic anchor law + scored DP choice: §11 ("Dynamische Anker + DP-Score",
already written by the H4 hop). `feedPosture=`/`planPosture=` rename:
"Activation planning, in depth". Log vocabulary: the `[dp-score …]` line names
every candidate's tier/anchor/bd/zone/leash parts; the posture lines split into
`feedPosture=` (feed side, `WorldEventVector`) vs `planPosture=` (doctrine
layer) so the old same-word-different-values contradiction (Player-33 §4)
cannot recur.

### H4b — mission axis (`WorldEventsUnity.cs`, `WorldEventVector.cs`, `OverlordFocus.cs`, `SectionConsumers.cs`, `RiskPosture.cs`, `TacticalAIBridge.cs`)

**Producer.** One `VictoryConditions` event per mission (and on phase changes):
built ONLY from app-owned, printed fields — `fixedAlly`/`specificAlly` as axis
actor, `useAllyDefeated` + `EndMission` wiring (incl. the variable-hop over the
actor's NAME), escape/evacuation intent read from entity/button text +
`mapSectionOwner`; phase law on activity changes. NOTHING parseable ⇒ no event
(Null-Law). Both win tokens (`imperialWinBy`, `rebelWinBy`) are REQUIRED keys
(`""` = explicit absence); the adapter emit log names both. Reading fields,
never guessing beyond the printed escape vocabulary.

**Hunt axis + polarity.** `DerivePosture` reads the parsed victory row FIRST
(an escort/escape mission no longer mis-stalls on a clock reading); the focus
comparator gained slot 1a (§5, basis `achse`), masked per activation to the
chase patterns and gated to REBEL-authored objectives — on an
imperial-authored objective the ally is OUR escort (protect), never the hunt.
Threat fallback pricing for unpriced mission NPCs: §5 "Basis fallback".
`ModifyRndLimit` DISABLE reaches `EffectiveRoundLimit` (gv-witness law) —
Player-33's mission reported `posture=stall` all mission ON A CLOCK THE
MISSION HAD SWITCHED OFF; that root is closed.

**Block axis.** The escape/evac section (the entity's OWN `mapSectionOwner`)
is a battle zone; `SectionConsumers.BlockSchnittstelle` resolves the
Schnittstelle = connecting section of MINIMAL `DistanceLowerBound` in the
OBSERVED graph (Loch-Gesetz: −1 = does not exist, never "far"; ordinal ties),
and `RiskPosture` BlockHold duties for blocker/guard in press+hold make the
stand duty HOLD it (hunter keeps the Reaktionsgesetz). The resolved value
surfaces as `schnittstelle=` in the ACHSE line.

**Midround replan.** `MidroundReplanTrigger` watches the feed PAST the round's
build-seq (`_planSeqAtBuild`): `ObjectiveChange`, `VictoryConditions` or
`HeroDeployed` after the plan was built ⇒ rebuild ONCE, at the next activation,
through the SAME deterministic code path (only the inputs legitimately moved);
the Reaktionsgesetz keeps precedence; log
`TacticalAIBridge::REPLAN rN trigger=…`. No new fact ⇒ return exactly like
before (all pre-existing fixtures zahlgleich — the Null-Law pin).

**ACHSE:: diagnostic (explain=full only, Debug-only, NO ui.json key).**
`TacticalAIBridge::ACHSE:: rN achse=<jage:/block:akteur=… polaritaet=…|none>
blockzonen=… schnittstelle=…`: what the Empire's own win-condition law sees;
with an actor named, the block zones and their resolved Schnittstelle (or
"unbekannt" — no knowledge, Loch-Gesetz). ACHSE stays raw inside the German
Debug row: it is T.'s debug channel, not popup prose. Vectors: `axis.json`
106 hand-pinned checks (two pins sighted by independent recomputation);
harness 45879 → 45985.

### H4c — object axis: MissionObject feed, Polaritätspflicht, Tür-sprengen

**Producer** (`WorldEventsUnity.cs`). An object enters the feed ONLY when its
OWN text prints the board rule — the canonical EN mission file's `theText`
carrying "can attack … (Health: N[, Defense: …])" (Type is irrelevant, the
TEXT decides; `Health: *N*` with a variable star = variable-driven ⇒ NOT
parseable, no guessing). Payload: `{name, entity, section, position, health,
defense}` + RAW public wiring evidence `buttons`/`eventNames`/`outcomeSide`.
Fail-open to empty; emit log `WorldEvents::objects … parsed=` (explain-full
diagnostics). Language files are display-only — law texts are read in the
canonical EN file only.

**Polarity ladder** (`WorldEventVector.cs`, CORE law, never a producer claim),
recomputed over the COMPLETED stream because P2 needs the FINAL projected
objective: **P2** objective channel (startingObjective/ObjectiveChange text +
`objectiveForEmpire` phase) > **P1** buttons/wired event names ("Claim for
Empire" ⇒ the Empire attacks) > **P3** outcome text at the wired end-event
(the side that LOSES a claim event needs the object kept) > **P4** nothing
derivable ⇒ NEUTRAL. P2-over-P1 on conflict is an explicit T. ruling;
otherwise the rung order decides. `failImperial`/`failRebel` are read ZERO
times — measured dead (0 true rows in all 138 missions). Polarität values:
`jagt` | `schuetzt` | `neutral`; the deciding rung surfaces as `basis=P1..P4`.

**Consumers.** (1) *Plan target:* `TryObjectTarget` behind every gate — only
the chase duties (hunter/aggressive), only when NO fact key spoke
(reaktion/wachzone/vergeltung/maskenvertrauen all silent), and only when the
DECIDING focus basis sits on the estimation side (`card|economy|basis|proxy`
plus `objactor` — `mark` stays king, `achse` outranks object wiring, `chip`
keeps the hero target). P36 correction: `objactor` WAS excluded — but in the
protester shape (EMPIRE3) the contested object IS the mission objective, so
every single activation decided with `basis=objactor` (Player-36: 21/21) and
the slot could never open for the one mission it was built for; ladder P1
(claim/rescue button ⇒ Imperium greift das Objekt an) overrules the old
exclusion — `objactor` means "the object fight" here, not "a rival reason".
The slot reads `ziel=OBJEKT:<name>`; the GLOBAL `fokus=` stays
figures-only. Ordering: a hunt object that IS a door ON a shortest
group→focus route rides FIRST (Tür sprengen as Weg-Alternative; visibly OPEN
doors drop out — `DoorStateOfGuid` is the ONLY state read, no
Aufwand-/Rest-Health-Kalkül anywhere), then nearest `DistanceLowerBound`,
name-ordinal ties. The why names only public mission text — never "fast
zerstört" (the damage counter is physical, unprojected; the human reports
progress via doorOpen/mission events; non-door state = honest
`zustand=unknown`). Log
`TacticalAIBridge::OBJEKT ziel=OBJEKT:<name> muster= polaritaet= basis= zustand=…
health=… [public mission-file text; explain=full]`.
(2) *Schutzgesetz:* mirrored block axis — an object the OPPONENT must
destroy/claim (`schuetzt`) is a defence anchor; the stand duties hold the
SCHNITTSTELLE ZUM OBJEKT (same `BlockSchnittstelle` over the observed graph,
anchor = the observed hero section with a known route to an object section;
shortest known distance, ties zone-then-anchor ordinal; free block slot — the
H4b end-wiring outranks). (3) *Zonen-Zusatz:* POLAR object sections (jagt OR
schuetzt — contested by wiring) ride the contested/critical-section channels —
the S-D zone rails gain the mission's flashpoints. NEUTRAL objects reach NO
consumer at all (deliberate, not a bug).

**Leak discipline.** The ladder reads names/ids/printed text; damage-counter
and Health-token reads at Token/Door/Terminal/Crate are ZERO (the single hit
in a grep is a do-not-read comment line). `position` entered the payload
register per-kind-scoped on `MissionObject` ONLY (§4) — the global leak-guard
fixtures (`door_feed`, `section_feed`) caught a loose first design with two
FAILs (design corrected, fixtures NOT pulled). Vectors: `marker_object.json`
94 checks, hand-pinned (no RNG, no --record): EMPIRE3 P1 hunt, LOCKED-DOOR P2
+ door-on-route before nearer, Sabotage+Schutzpflicht, neutral P4 unarmed,
P2-priority, P3 both sides, P2-final-objective, guard/plantarget 9. Canon
`object=` rows pin the Null-Law; all 35 pre-existing fixtures stay zahlgleich.
The `OBJEKT:` prefix + why-line localization shipped on the P33-H7 follow-up
card: 5 keys x 11 languages (`ordTargetObjekt`, `ordExplainObjekt`,
`ordPolarJagt/Schuetzt/Neutral`), De byte-identical to the raw-token line it
replaces, a missing/malformed key falls back to that raw line verbatim; the
`ziel=OBJEKT:` log line stays language-neutral by law.

**Chain QA (docs hop re-ran on the final tree).** Harness ALL PASS 46,241 =
46,147 base + 94 `marker_object`, every earlier fixture count zahlgleich;
TacticalAiGate ALL PASS rc=0; taboo_lint GREEN; compile APP 287 / TESTS 10,
C#8 gate, rc=0.

## The procurement ranking — Kauf vs. Verstärkung (2026-11-08, P33-H5)

Player-33 exposed the strict procurement sequence as two decision
deficits: the Reinforcements popup always spent on the fixed order
"first reinforce, then buy, always the most expensive affordable card"
(FAIL-OPEN bought the 10-threat Trandoshan while 2 remained and a bigger
card stayed out of reach), and neither half of the choice consulted the
battle-field facts the H2–H4b chain now provides. `Core/BudgetPlanner.cs`
is the new action-ranking head (CONCEPT_drohungsbudget §2 Stufen 1–2);
the popups only ever execute what its ranking says they may.

**Candidate law (bridge, `TacticalAIBridge.TryRankProcurement`).** Legal
actions are built with the SAME legality laws the strict sequence reads —
reinforcements: `rcost >= 0 && currentSize < size && max(1,rcost) <=
threat && (override == null || override.canReinforce)` (verbatim
`DataStore.GetReinforcement`); purchases: `MinusDeployed` hand with
`DeployCost(card,false) <= threat` (`GetFuzzyDeployable` law — cost
`DeployCost`, PersonaState.CostFor applied when the action runs). The
head never proposes an illegal action; the runners RE-CHECK legality
against the CURRENT threat before each execution (the first action's bill
can make the second unaffordable — then it is skipped, exactly like the
strict second pick). Max 2 actions per round stays the table law.

**Score law (fixed integer weights, zero RNG, section granularity —
never a hex, never a coordinate):**

| part | weight | fact |
|---|---|---|
| mission-axis distance | 40 / 28 / 12 (dist 0/1/≥2, −1 = 0) | H4b win-condition axis — the highest target weight (controller order 07.11) |
| battle-zone distance | 30 / 21 / 9 / (−1 → 0) | H4 feed zones via `SectionGraph.DistanceLowerBound` (Loch-Gesetz: unmeasured ≠ far, contributes 0) |
| urgency | +5 per lost figure, only when near (dist ≤ 1) | the wounded group in the fight is the one that must be restored first |
| posture hunt | +15 to buys | Neukauf-Waffenpriorität (jagd) |
| posture defend | +15 + 2 × currentSize to reinforces | Verstärkungs-/Größenpriorität (halten) |
| friendly leash | +8 to buys landing on a section holding own located groups | entry-ledger Kontaktlage |
| Spar-Regel | −400 on the deferred buy | see below |
| P57 Anfahrt | demotion below the weakest reachable buy (never below hold) | see below |
| P60 pointloser Supporter | FAIL-CLOSED — the row is removed before Spar/P57 | Leader-trait buy (printed trait lane, `traitsEn` data truth) whose landing sections hold no own located group; inert in the dump window (`budget_rank.lone_supporter_fails_closed`, `supporter_with_leash_survives`, `supporter_gate_inert_in_dump`) |

Posture truth is the doctrine-level `_doctrineEffective` (hunt/defend);
before any doctrine round the descriptive feed posture maps over
(eliminate → hunt, protect/stall → defend); any other token claims
nothing (inert weights, honestly). Distance parts are ADDITIVE — axis and
zone can both speak; the axis table is strictly higher at every distance
class, which is what "hohes Ziel-Sek-Gewicht" means operationally
(`budget_rank.axis_primes_over_zone`).

**Spar-Regel (Stufe 2, Player-33 deficit "kein Horizont").** A buy is
HEAVY when `5·cost ≥ 3·threat` (integer math — no rounding anywhere in
this planner). A heavy buy is deferred (−400, below the hold action) iff
(a) the leftover `threat − cost` is BELOW the cheapest still-buyable card
(the next purchase stage must survive), (b) something bigger is within
reach: another candidate with a higher cost, or a hand card unaffordable
NOW whose cost ≤ `threat + projectedGain` (projectedGain =
`setupOptions.threatLevel` (+1 landing popup), an estimate used ONLY by
this reachability test — never spendable), and (c) it is NOT a dump
window: the FINAL-ROUND-DUMP law (M14d-R) outranks saving — threat may
not survive the last round, so inside the dump window the Spar penalty is
inert (`budget_rank.spare_off_in_dump`). WINDOW law (12.12, Lothal1
playtest): the popup arms the dump at `round ≥ roundLimit − 1` — a buy at
the end of round N lands in round N+1, so arming only AT the final round
was one window too late: missions that end by event never open a final
round popup at all, the window never fired and the threat rotted through
the mission end. The final-round popup itself stays inside the window
(Bespin-type missions, which do open it — the 06.11 shape is unchanged
there). Sparing must AIM at something:
with no bigger card reachable the heavy buy stays first
(`spare_never_without_a_bigger_goal`) — deferring the best card for
nothing would just lose a round of pressure. A fully spared round shows
NO warning and keeps the threat (the money is held, not wasted); the
ordinary warning still fires when there truly were no candidates
(H1 display law stays grifffest).

**Anfahrtsgesetz (P57, T. 29.11., Player-43 CORE16).** A purchase that
can no longer REACH the fight this mission is worse than one that can.
Yardstick: `roundsLeft × printed card speed` vs. the best measured hop
lower bound — the caller's ARRIVAL fact (fresh landing DPs → nearest
mission anchor section, the same anchor set and `SectionGraph` the DP
scorer consumes) when present, else the axis/zone proximity distances.
`roundsLeft = roundLimit − currentRound` (the popup sits at the round's
end; its buys land next round); `DoctrineRoundLimit()` semantics apply —
a clock the user switched off claims no deadline. Blocked buys sink to
`floor − 1`, where floor is the weakest score among REACHABLE non-spared
buys; never to or below the hold row (a body on the board still
pressures — the law orders, it never starves the board), and never when
there is no room between floor and hold (floor < 2). Inert — the
Loch-Gesetz and the dump window: unknown speed, no measured route, no
clock, dump window (threat MUST be spent, same exemption as Spar), or no
reachable un-spared row (all-blocked = buy with what you have). The
`blocked` flag marks the DEMOTION, not the bare fact. Known documented
interaction: a spared reachable buy sits below hold and can therefore
rank behind a blocked buy — spending on a body beats saving for a unit
even further from the fight next round
(`budget_rank.p57_spared_row_out_of_floor`). Fairness-clean: printed
speed is card truth, the anchor is public-board observation — no hero
information beyond what the DP scorer already reads
(`budget_rank.p57_*`, replay case `p57_arrival_reorders_player43`).

**Pointloser Supporter (P60, T. 01.12., Player-44 CORE12).** In that
playtest the purchase law landed a THIRD Imperial Officer while none of
the officers already on the board had any figure near a landing point to
lead ("warum ein Offizier? da holt man doch keinen Supporter"). The fact
is public: the card's printed trait lane says Leader, and the friendly
entry-ledger says whether the landing sections hold anything to lead. So
a Leader-trait buy WITHOUT leash fails CLOSED — the row is removed before
Spar-Regel and P57 read it (a dead candidate must not become anyone's
"nächste Kaufstufe" and must not occupy a landing slot a fighting card
could use), the rest re-ranks untouched, the card stays in the hand and
may be bought again once the facts give it figures to lead (skip +
rerank, the P41e Massive template; no cost math moves). Inert in the dump
window (threat MUST be spent — then even a leaderless body pressures the
board, `supporter_gate_inert_in_dump`) and never touches reinforcements
(keeping a standing group whole is not leading). Fail-open half: the same
officer landing where own located groups stand scores leash +8 and buys
normally (`supporter_with_leash_survives`). Fairness-clean: printed trait
+ own entry ledger — nothing the table cannot see
(`budget_rank.lone_supporter_fails_closed`).

**Hold row.** "Do nothing this round" participates in the sort at score 0
— only Spar-penalised actions fall behind it. The consumer STOP LAW: the
bridge returns picks only up to the hold row; everything below it is
spared by design and never reaches the popup.

**Tie law.** Score → kind (reinforce before buy before hold — the proven
strict default survives inside the ranking) → **cost descending** (P60,
T. 01.12.: nine candidates in one Player-44 round scored identically 58 —
identical section facts — and the old name law alone handed the AT-ST the
lead while a 2-cost officer slipped into slot 2 ahead of a 5-cost scout
that would also have fit the purse; now the bigger card claims first, the
DataStore's proven "die Bedrohung darf nicht rotten" law) → name Ordinal
→ id Ordinal. Zero RNG
(`budget_rank.tie_law_name_then_id_and_kind_first`,
`budget_rank.cost_desc_tiebreak_p60`).

**Null-Law + Mode-Gate (acceptance (d)).** No section graph OR (no feed
zone AND no axis zone) ⇒ `Rank` returns null ⇒ both popups run today's
strict sequence VERBATIM. `TacticalMissionActive() == false` ⇒ same. Any
exception inside the head ⇒ fail-open to the strict sequence (dev 30
law). The legacy mode never calls the head at all —
`HandleReinforcements`/`HandleLanding` below the head call are unchanged
down to comment text. Machine proof: `budget_rank.null_law_no_zones`
(Rank == null with full candidate rosters present) + the unchanged strict
branches (structural).

**Consumer wiring.** `SagaDeploymentPopup`: the ranked path REPLACES
`GetReinforcement`/`GetFuzzyDeployable` selection for the ordinary
round-end Reinforcements and Landing popups only. Override-costed flows
(`deploymentOverride != null`), the event rails (optional deployments,
button flow) and the FINAL-ROUND-DUMP chain keep the strict line verbatim
(the dump popup arrives `isOptionalDeployment=true`). Presentation law
(P33-H1 extended): ANY bought group makes the popup wear the landing
outfit (the player sees a landing when figures land); a pure
reinforcement run keeps the native upgrade slots with the +1 thumb; a
mixed run shows both actions in the landing slots, the reinforced veteran
carrying the +1 thumb itself (`Init(card, 1)` — the same optic as the native
slots, P33-H7 follow-up; the BUDGET log line names every action). The ranked path
applies the documented reinforce law to EVERY returning figure (the
strict Reinforcements branch resets only its first slot — a Legacy
quirk; Onslaught and the printed law reset per returning figure).

**Diagnostics (log-only, no ui.json keys — Overlord debug rail).** One
`TacticalAIBridge::BUDGET r<n>: posture= dump= threat= gain= axis=[..]
zones=[..] | <row dump>... -> picks=[..]` line per procurement decision
(the explain=full budget trace T. reads in Player-N.log, M6s-B9
channel), one `-> strict sequence (Null-Law)` line when the head stays
silent. Row dump carries kind/id/cost/axis/zone/leash/spare/score.

**QA (08.11):** harness ALL PASS 46147 checks (`budget_rank.json` 162
pins — hand-pinned against the table above; the section deliberately has
no `--record` branch, so the pins cannot be blindly overwritten);
TacticalAiGate ALL PASS; taboo lint 12/12; compile APP/TESTS rc=0.

## Mission objective duty — duty anchors, escort quota, briefing scrub (2026-11-08, P37a–d)

The HOTH10 finding (concept `docs/CONCEPT_missions_duty.md`, decisions §6 +
§9, Rev-3.4 state): the mode read the escort objective's *text* but never its
*counter machinery*. The P37 chain turns a mission's own variable wiring into
a printed movement branch. Every layer is tactical-gated (INVARIABLE
META-LAW): tactical OFF ⇒ legacy bit-identical, pinned per hop.

**Mining law + polarity ladder (Hop A).** `tools/mission_critical_mine.py`
grew its fourth mechanical rule (`duty_mine`, mission_critical_mine.py:190;
law header :49–119). CANDIDATE: a mission variable whose threshold trigger
(`additionalTriggers` of an `endMission` event, value ≥ 1) sits on an end
event of the EMPIRE-WIN page — and the page is decided by the producer's OWN
polarity ladder, never an ad-hoc regex: a Python secondary machine of
`WorldEventsUnity.OutcomeSideOfText` (C# original WorldEventsUnity.cs:1310;
mirror mission_critical_mine.py:163–187, lose-first fixed vocabulary order,
claim rung last — the P34-A2 law mirrored). Then the Täter check (§7(c)
„wer bewegt den Zähler", structural evidence only, no narrative text):
Zielfeld/Crate/Token button carriers, side-marked fields, InputPrompt
adjudication, DG activation and qualifying threshold-chain listeners are
IMPERIUM; combat/round bookkeeping (setter name words, combat flags,
missionProperties round refs) is BOOK (borderline ceiling); setter-is-end-event
and struct-only variables are DEAD. Class = `duty` iff some channel is
IMPERIUM, `borderline` iff channels survive unresolved, else `none`.
Fail-closed golden vector: **DUTY=7** (CORE23, CORE27, CORE28, HOTH10,
HOTH12, OTHER9, OTHER31), **BORDERLINE=7** (CORE10, CORE16, EMPIRE2, EMPIRE4,
HOTH15, OTHER6, OTHER7), **RUHE=124** — any deviation exits 1
(mission_critical_mine.py:620–678); `DutyMineGate` re-pins it independently
plus data-exists GUID checks on BOTH artifact paths (registered
`prog.cs:48` + `gate.csproj`, W7). Anchor export per duty (:561): targetFields
= button carriers of the duty channels, markerTokens = Token spawns of the
setter/chain writer (HOTH10's invisible marker `isActive:false` is authored
law, not a miss; CORE23 exports zero anchors — counter rides figures).

**objectiveCounter (Hop B).** `Board.CounterTypes` gained exactly one entry
(Board.cs:47) riding the existing validation (Board.cs:342–346). §9.1: no
mapping onto `capture` (it would wake the `killbare` rule on the eliminate
posture and break bit-identity); the type carries NO runtime semantics —
whitelist entry + validation, nothing else. Unknown counter types still throw.

**dutyAnchors channel (Hop B).** Own channel, own validation — §9 documented
assumption (protect semantics untouched; Board's walkability wall would throw
on HOTH10's non-walkable escape rim). `Core/DutyAnchors.cs:56` is the ONLY
reader of the mined duty rows (same only-reader discipline as
`SectionTrust.DoorOwnersOf` over the same artifact), fail-closed, never
throws: empty counter name drops the DUTY row, empty anchor name or a GUID
outside the caller's entity truth (GHOST) drops the ANCHOR
(DutyAnchors.cs:16–28); a duty with zero surviving anchors stays legal
(CORE23). Loch-Gesetz: GUID + authored name + type — no coordinate ever
leaves the reader (DutyAnchors.cs:30–33). `dutyModifiers` (W8) became a
generic top-level key of the pattern-weight loader (PatternWeights.cs:226–231,
per-pattern table field :68) — free data-row space, no code branch per
mission.

**Skill modifiers — P62 (T., 01.12., Player-44: Diala Passil).** The same
loader slot exists a third time as `skillModifiers`, keyed by SKILL ID (never
a hero name — names are localised across 12 languages, skill ids are not;
`CampaignData/skills.json` carries `diala05` "Art of Movement" in every one
of them). One shipped row, `diala05: { blocker: -20 }`: the printed card lets
its bearer walk through figures for free, so a wall of blockers costs her
nothing, and the doctrine dice must stop paying blocker draws for a wall she
ignores. Carrier read (bridge `ComputeSkillMods`, right after
`SetDoctrinePhase`, BEFORE this round's BuildGroups dice): for every DEPLOYED,
undefeated campaign hero, `TacticalAIAssets.ProfileFor` merges the LIVE
`hero.campaignSkills` (bought XP abilities) into `LoadoutSkills`; every
carried skill id with a table row sums its deltas into one round map
(`_roundSkillMods`, reset by ResetSession — no stale carrier crosses the
session boundary). Application: one extra `Effective` pass between the
posture row and the printed-law filter — SAME arithmetic as posture/duty
mods (additive, clamp at 0, zero rows dropped, no renormalisation). Soft by
law: a negative mod thins a row, it never deletes a role option-space
entirely. Public-truth law: bought skills are the human's own cards, the
same two-input leak invariant the ORD focus layer pins. Fail-closed
everywhere (no table, no key, no heroes, exception ⇒ null map ⇒ untouched
copy) — a hero-less or skill-less game is bit-identical to every pre-P62
golden vector (the existing roll goldens still pin it). Forensic line per
carrier: `TacticalAIBridge::skill-mods carrier=… skill=… mod=…`; the roll's
`_patternRoll` disclosure prints the shifted weights, so EXPLAIN stays
honest. Harness: `pattern_weights.json` section `p62_*` vectors (intake,
arithmetic, copy law, clamp-softness, Null-Law, 64-seed determinism sweep
where the carrier removes the blocker row).

**Quota dice — why fmix64 (Hop C).** `Core/DutyQuota.Compute`
(DutyQuota.cs:117) is a pure function of public inputs. The house
Seeded-draw-Gesetz (DutyQuota.cs:22–26, same law as `PatternWeights.Roll`)
forbids taking top bits of an end-salted hash: the value a modulo or ranking
reads must be the FINALIZED value — hence the draw hashes an END-THREADED key
(`fnv1a64("dutyq|r<round>") ^ sessionSeed`) and runs the Murmur3/splitmix
finalizer fmix64 (DutyQuota.cs:80–85) BEFORE modulo:
`k = 1 + fmix64(…) % ceil(n/2)` (cap :134, draw :156–157) — the §9.2 band
[1…⌈n/2⌉]: never 0 while a duty + a mobile group exists (floor :172–174),
never all by construction. Session seed = `fnv1a64(campaign|mission)` with
the 0-guard (`SessionSeedOf` :91–95) — same public material as the bridge
SessionSeed. All groups get the seed ranking (`fmix64("dutyrank|id|rN")`,
:107, applied :139–143) — that ranking is the demotion net for over-cap
escorts (seed-ablesbar, reproducible). Escort CANDIDATES are the modifizierte
Muster: `dutyModifiers` rows with positive integer sum ride the duty
(`RowPositive` :99–105, filtered :166–169); a shipped asset WITHOUT the key
degrades cleanly to base weights + quota ranking (`ModeDegraded`, :163–164 —
the shipped path today). Immobile tripods are never candidates
(`DutyGroup.Mobile` :42; bridge sets it from the catalog's IsTripod,
TacticalAIBridge.cs:1959–1962). G1 purity: the rolled pattern is an INPUT,
echoed never re-rolled; no board read, no attack-slot touch — DutyCoreGate
runs the Purity + Fairness scans over the source.
DESIGN DECISION (T., 08.11., closing the P37c open point 3): the Duty
branch is deliberately PRINTED before the pattern tree — movement authority
stays with the pattern tree (TreeFor untouched), the escort branch is the
printed order with its own threat fallback. Replacing TreeFor with the duty
tree for escort-slot groups was the alternative and is REJECTED; do not
"fix" the double print — it is the law, not an oversight.

**Plan markers, popup, Objectives feed (Hop C/D).** `EnsureRound` computes
ONE `_dutyRound` per round (TacticalAIBridge.cs:767, Explain debug line
:768–770); the per-activation seam writes ONLY plan markers — `plan.Duty` +
`DutyTarget` + `DutyQuotaLine` (TacticalAIBridge.cs:1244–1264), Null-Law
keeps every pre-P37c popup byte-identical. `RenderBlocks` prints the escort's
`apDutyEscortTree` (anchor name substituted — the Anker name is READ, never
hardcoded) right after `apRule` and before the pattern tree, plus the
`apDutyQuotaLine` raw-explain disclosure — escort popup only, combat popups
carry ZERO duty rows (TacticalAIBridge.cs:1461–1488), both behind fail-closed
key guards (missing key or stale `{`placeholder renders nothing — Hop C
shipped the seam before Hop D's values, popup stayed byte-identical in
between). The §9.4 threat-range definition rides INSIDE the tree key (printed
law, never evaluated — „Mensch löst am Brett"). W4 feeding: the optional
`dutyAnchors` parameter of `Doctrine.SelectDoctrine` (Doctrine.cs:323–325)
appends anchor NAMES at the END of the refs chain, deduped, existing entries
never move (Doctrine.cs:384–390) so `gewinntraeger` carries them
posture-independently; null/empty keeps the refs chain bit-identical
(Null-Law; the runtime popup does not render the refs chain — the feed rides
the Core doctrine-card layer, pinned by the harness vectors). 11/11 ui.json
keys `apDutyEscortTree`+`apDutyQuotaLine` (De/ui.json:361–362 genuine De
translation with umlauts, En :361–362, nine byte-exact EN copies; append-only
line surgery).

**Scrub scope (§9.3, Hop D).** ONLY duty missions, sentence level,
language-stem law (MedPac machinery). `Core/DutyScrub.cs`: four stem families
(Officer ∧ Trooper ∧ object word ∧ goal word — the 4th family is why generic
„stormtroopers capture the prisoners" flavor NEVER matches, :58–76; the QA
catch was the Es plural stem `soldados de asalto`, :61–62); sentence-span law
:107; table keyed BY MISSION FILE (:86–91) so no sentence can scrub a foreign
mission. Measured inventory (all 138 canonical files × every shipped
injection, briefing channels): ONLY HOTH10 (2 sentences/language, Nl=1 — the
missionInfo injection leaves one out) and OTHER9 (2/language) carry legacy
duty sentences; the other five duty missions brief REF-clean already; QA-
BLOCKED list empty; corpus leak-scan zero (other 131 missions byte-identical).
Runtime seam `TacticalAIBridge.ScrubDutyBriefingText` (TacticalAIBridge.cs:486)
rides `TacticalMissionActive()` + the artifact duty class behind the same
fail-closed reader seam (`DutyMissionLive` :460–478), applied at the four
MedPac briefing sites (MissionEventHandler.cs:31, HeroDashboard.cs:33,
InputBox.cs:42, PromptBox.cs:57); blank-box fail-open (DutyScrub.cs:177).

**QA (chain handoffs, re-measured at HEAD 7aed41e + this docs hop).** Canon
46298 checks zahlgleich across all four hops; additive hand-pinned sections
(no `--record` branch): duty_loader 107, duty_core 103, duty_popup 83. Gates:
DutyMineGate (`DutyMineGate: ALL PASS | duty=7 borderline=7 ruhe=124
anchors=28`, both artifact paths), DutyCoreGate (23 PASS incl. golden rerun in
a second compile context), DutyScrubGate (98 PASS: 7×11 mission×language
counts vs inventory + corpus leak-scan + empty QA-BLOCKED list). Fresh re-run
at this hop (docs-only change): harness `== summary: ALL PASS | checks=46591
fails=0` (= canon 46298 + 107 + 103 + 83); gate rc=0 `ALL PASS`, 6243 `^PASS`
lines; compile_check `APP: rc=0 errors=0 files=291` / `TESTS: rc=0 errors=0
files=10`.

## P39 — the four P37-QA MINORs, closed (2026-11-08, card t_a697bc1a)

The P37-QA MINOR table was partially re-measured against the live seam before
acting (controller correction): the Runtime duty pipeline was ALIVE —
`TacticalAIBridge.ComputeDutyRound` calls `DutyAnchors.ForMission` with entity
truth and feeds `DutyQuota.Compute`; the escort popup names the anchor via
`apDutyEscortTree` since P37d. What was actually dead: `SelectDoctrine`
(zero runtime callers), `DutyRound.Combat()` (zero runtime consumers),
`DutyAnchor.Threshold`/`.Law` (zero runtime consumers). Dispositions, each
with its own evidence:

1. **MINOR-1a — SelectDoctrine/dutyAnchors: KEPT + DECLARED (App layer, no
   runtime wiring).** Doctrine.cs header line 3 is the truth: selection is the
   App's layer; the runtime never renders a doctrine CARD (DoctrineLine = the
   pattern name from ui.json, the tree is TreeFor), so a runtime caller would
   be Schein-Architektur with unused output. The W4 law „einspeisen, nicht
   ersetzen" stays implemented and pinned HERE (duty_core.json refs_feed via
   SectionsDutyCore; golden vectors: VectorRowTests, SectionsB). The decision
   is written into the SelectDoctrine doc comment (P39 DECLARATION block).
2. **MINOR-1b — officer/briefing texts: measured, one REAL gap closed.** The
   QA claim „Officer-Texte nennen den Anker noch nicht" is FALSE for the six
   anchored duty missions — the escort popup names the anchor (fixture-pinned
   HOTH10 DE/EN since P37d; duty_loader.json measures every anchor name). The
   gap: CORE23 is the shipped ANCHORLESS duty (duties=1, anchors=0 →
   TargetName ""), and the named key rendered "Missionsobjekt  —" with a
   dangling gap. Fix: NEW key `apDutyEscortTreeNameless` (same Wenn-Dann tree,
   no {0} name slot) in all 11 ui.json (append-only +1/0, De genuine with
   umlaut, 9 byte-exact EN copies), selected by the bridge seam ONLY when the
   round's TargetName is empty; named targets render bit-identically. Pinned
   by the new harness section duty_nameless.json (47 checks; the CORE23
   premise is measured off the shipped artifact, never hardcoded).
3. **MINOR-2 — DutyRound.Combat(): REMOVED (single source).** The runtime
   derives combat as "not escort" from the per-group marker `DutyOf`
   (plan.Duty) — the bulk complement list had zero runtime consumers and was a
   second derivation of one status inside Core. Consumers adapted WITHOUT
   touching any fixture pin: SectionsDutyCore/SectionsDutyPopup/DutyCoreGate
   derive the cohort locally (`CombatOf`) — the gate keeps counting the combat
   vectors (not silently dropped).
4. **MINOR-3 — DutyAnchor.Threshold/.Law: DECLARED EVIDENCE FIELDS.** Not
   consumed at runtime, and deliberately so: escort rotation is the per-round
   quota law (G2), never a counter gate — reading Threshold would INVENT a law
   owned by a different card; Law (setter channel) is never rendered (the
   player-facing law rides briefing prose + printed tree). Both fields carry
   a DECLARATION comment (DutyAnchors.cs) and remain pinned by the named
   harness checks (now unconditional, see 4) plus DutyMineGate's golden
   variable@threshold pairs for the 7 duty missions.
5. **MINOR-4 — harness sum alarm: HARDENED.** The variable/threshold/law pins
   in SectionsDutyLoader ran only `if (duties.Count > 0)`, so a missing duty
   line silently dropped 3 checks (the QA mutation measured 46591→46588 — an
   unnamed delta). The pins now run NAMED per case regardless; the check total
   is data-invariant. Mutation re-measure at P39 HEAD: HOTH10 class→none gives
   SIX named FAILs (duties, anchors, variable, threshold, law, tfNames) and
   the total stays `checks=46883` exactly; surgical restore cmp-clean, harness
   back `ALL PASS | checks=46883 fails=0`.

**P39 measured trio (worker).** Harness `ALL PASS | checks=46883 fails=0`
(= P38 basis 46836 + 47 duty_nameless; duty sections 107/103/83 UNCHANGED,
prey 245 unchanged). Gate rc=0, 6260 `^PASS` lines (= P38 basis, gate counts
untouched), DutyMineGate/DutyCoreGate/DutyScrubGate ALL PASS, UiCompleteness
missing=0 across 11. compile_check `APP: rc=0 errors=0 files=293` / `TESTS:
rc=0 errors=0 files=10` (= P38 basis, no new Assets/Scripts files). taboo_lint
GREEN 12/12. Behaviour diff of the 7 duty missions: six anchored missions
render bit-identically (named key path unchanged, popup pins green on the
same fixtures); ONE disclosed change — CORE23's escort popup swaps the
dangling named head for the nameless head; all other 131 missions Null-Law
untouched. Mode aus / legacy bit-identical (every seam behind plan.Duty /
ActiveNow, fields additive). Unity-machine TODO grows one line: .meta for
duty_nameless.json (fixture precedent P37d/P38: JSON ships without meta).

**Build stamp (documented at last — P40 MINOR-D).** `TacticalAiBuildStamp.cs`
holds one const: `Value` carries the most recent published tag (currently
`v1.0.1-dev.N`) and stamps itself into the boot log and the producer session
line, so any player log answers "which build did this?" without archaeology.
Ritual: after pushing a new dev tag, bump `Value` to it in the next commit
(the stamp lags by design — it names the last PUBLISHED build, never an
unreleased HEAD). First written documentation: this paragraph.

## The massive interior law — the printed tile table goes live (2026-11-09, P41a–e, docs hop P41f)

Concept `docs/CONCEPT_massive_interior_v1.md` v1.3 (Commit 3cf6020), chain
hops P41a–e (merge commits `cfcbd86` census, `5f56f3e` Core law, `43fcf4a`
builder + DP filter, `2c31084` masking/seal/REPLAN/popups, `165e48a`
USEFULNESS + refund). Every layer sits behind `ActiveNow()`/
`TacticalMissionActive()` (INVARIABLE META-LAW): tactical OFF stays
bit-identical, and an empty interior snapshot Null-Laws every consumer.

**The printed law and the tile table (P41a census, P41b Core).** RR
"Interior Spaces": interior tiles are 19A–36A and 19B–36B; tiles
38A/38B/39A/39B are exterior by the RR text; campaign Massive figures
cannot enter interior spaces. Interior is TILE PROPERTY keyed
`(expansion, tileID, side)` — the enumeration is CORE-scoped: Hoth ids
19..28 numerically overlap but are different physical tiles (census §10,
the one error class the design must not commit). The shipped table is the
276-row `InteriorLaw.CrosswalkRows` (schema `wa.massive_crosswalk/1`,
generated by `tools/massive_interior_census.py`, byte-mirrored by
`MassiveInteriorGate`). Law sources are ONLY the RR pins and T.-signed
rows — an unsigned census reading is evidence, never a BANNED row (D2
fail-open: unresolved reads OPEN, and the ambiguity surfaces at the
decision seams — `[interior-anchor] fact=ambiguous` and
`[dp-massive] status=Ambiguous`; spec 4-D2's per-tile
`[interior] ambigious-tile` line ships as the owed-line helper
`SectionNeedsAmbiguousForensic`, not as a standalone runtime emitter —
delta disclosed below); a placed biome drifting from its signed row
fail-CLOSES to Ambiguous (`row_biome_drift`). Massive identity is the
catalog keyword view (`IsMassive`, M13t injection); six shipped cards
qualify (AT-ST,
SC2-M Repulsor Tank, Rancor, AT-DP, Bantha Rider (Elite), General Weiss).
The census was re-run at this docs hop: byte-identical output (tree
stays git-clean), `CENSUS OK missions=138 tiles=2313 dps=1660
massive_cards=6 override_rows=22 text_hits=42`, sha256 census `328cf52a`,
crosswalk `aad4cd84`. Fleet-wide under the PINNED reading: 481 DP anchors
BANNED, 7 OPEN, 1172 UNKNOWN-family; 131 of 403 sections MIXED; 0 tileless
DPs; exactly ONE mission leaves a Massive zero usable DPs (CORE3); D6
authored-indoor pin candidates: two rows, both CORE4 on RR-BANNED Core19A
(General Weiss + the custom "Hijacked AT-ST"). Custom-lane disclosure:
the live keyword split misses a CRLF tail (`'Massive\r'`), so the two
shipped custom Massive groups are NOT live-Massive today — a live-code
finding for a later hop, disclosed in census §1.

**Four-state derivation (D1).** `TileStatus {Open, Banned, Ambiguous}` is
the tile level; `SectionStatusT {Open, Banned, Mixed, Ambiguous}` is the
section level; `InteriorLaw.SectionStatus` is the ONE derivation law. The
exactness split is disclosed, not smoothed: enforcement is EXACT at the DP
layer (a DP resolves to its tile by the point-in-rect mapping — the same
corner-anchor AABB law as both census engines, tie-break strict-interior →
own `mapSectionOwner` → same-status pool; mixed-status survivors and
zero-rect DPs stay Ambiguous and are reported, never silently defaulted),
and section-exact only against PURE-BANNED sections. MIXED (the common
case) stays traversable — the street half IS legal ground — and the order
carries the printed stay-out reminder instead. Sections with zero tiles
under them derive AMBIGUOUS (fleet-wide 7), never silently OPEN.

**D6 — the mission outranks the guide rule (P41c).** Override registration
is derived at mission start (never stored — D5: saves recompute), scoped
card × mission, FULL lift (the ban is INACTIVE for that card's groups in
that mission; `two_massive_same_space` stays). Registration reads the
MISSION'S OWN authored lanes from the mission JSON — start-group
`pointList` + event deployment lanes (`eventActionType` 6/7/21 with
`deploymentPoint==1`) — mirroring `InteriorDpProbe` 1:1; override-set
equality (runtime == census) holds in BOTH directions and is pinned by
the gate through the law engine plus a source contract on the Unity
builder — the builder itself is harness-invisible (the spec-9.4 framing,
never silence).
DOCUMENTED DEVIATION (spec 9.2 words the source as "the deployLedger
authored rows"): the deployed reader uses the mission file instead — the
ledger is campaign-scoped and survives mission switches (a stale row
could lift a ban in a mission that never authored the indoor DP) and its
event lane only fills at event-DEPLOYMENT time, after the builder runs;
spec 4-D6's law ("for every group the mission authors") is satisfied
exactly, and the deviation was controller-QA'd into `43fcf4a`. Fail-closed
law: only a VERIFIED-BANNED read (RR pin or signed row — structurally
impossible for an unsigned row) registers the lift; anything unverified
registers NOTHING and logs `[interior] override_unverified` — the ban
stays. D6 also short-circuits the economy: an overridden card is USEFUL by
definition (`override_allopen`).

**DP hard filter (P41c, spec 4-D3-B/9.3-1).** Inside
`TacticalAIBridge.TryChooseDeploymentPoint`, gated on the triple
(non-empty snapshot ∧ catalog Massive ∧ not D6-covered), running on the
caller's DP list IN PLACE before the score tiers, so both pick paths
(scored ladder AND the fallback line) consume the same legal pool — every
rail sharing this seam (attack/reinforce, landing d1/d2, onslaught, popup
re-roll) inherits the filter; mission-start placement is authored and
untouchable (it registers D6 instead). A Banned-tile DP (or, since P41e,
a DP outside the USEFUL set) is dropped with a
`[dp-massive] card=… dp=… status=… override=… useful=… drop=…` line per
candidate. Zero usable DPs answers TRUE with `chosen = Guid.Empty` — the
app's OWN no-DP marker, honest no-deploy (fresh-look MAJOR-4 law:
returning FALSE hands a mutated list to the legacy random draw →
`GenerateRandomNumbers(0)==[0]` crash or, pool restored, random ban
bypass; picking a surviving Banned DP breaks the ban). The app's own
`GetValidDeploymentPoints` and the authored `FilterDP` are NOT touched —
legacy callers stay bit-identical; the `card == null` callers are the M13c
existence probes (2-Gesetz: never a deploy rail).

**USEFUL-DP — DP first, then load (P41e, spec 4-D3-C2).**
Core's `InteriorLaw.UsefulDps` (delegate-based — per-DP section, status
and neighborhood probes plus the op-zone set; the bridge wrapper is
`MassiveUsefulDps(card, pool, snap)`) computes the set
FIRST: a DP enters iff its tile is not Banned for this card AND its own
component on the not-Banned subgraph reaches OR adjoins an op-zone element.
Op zone = today's contested/believed sections UNION the authored
MissionCritical endgame sections (the mission's FUTURE truth rides the
buy decision); union-reach semantics (DECIDED 09.11): the endgame never
vetoes alone while any element — today's OR endgame — is still in reach.
Per-DP reasons ride the fact string
`opzone=<zone>;dp:<reason>,…`: `reach` (an op-zone element INSIDE the
component), `blockade` (adjacency-blockade — an op-zone element BANNED
and adjoining the open component: USEFUL as a
SEAL/patrol, never a chase), `beyond`, `banned_tile`. The buy gates
(`MassiveBuyUseful` — the ONE gate `DataStore.GetStrictDeployable` and
`PersonaState.SwapDeployCandidate` also call) ask only `USEFUL-DP ≠ {}`
BEFORE scoring: a dead Massive is skipped, the strongest USEFUL
alternative at the same threat takes the slot, no cost is ever repriced
(`[dp-massive] usefulness=skip …`); unknown pool/op zone fails OPEN loudly
(`usefulness=failopen`). The DP scorer consumes the SAME set for Massive
cards (`useful-set` line), so buy-side and deploy-side can never disagree
about the DPs on the table. The named D3-C2 scenario is pinned on the REAL
CORE4 topology: (a) indoor op zone ADJOINS the outdoor DP component → buy
allowed + pinned seal answer; (b) one fact later, op zone beyond
reach-and-adjacency → USEFUL-DP empty → AT-ST skipped, the strongest
USEFUL alternative takes the slot at the same threat (pin: DG015),
refund fires, nothing spawns.

**Refund (spec 4-D3-C2 decision 2).** A HELD Massive whose USEFUL-DP set
empties mid-mission never deploys to idleness: the deploy trigger does not
fire, the attack-point spend returns to the budget and the buy ranking
re-runs (`[dp-massive] refund card=<c> ap=<n>
reason=no_useful_dp_after=<fact>`). Refund == spend BY CONSTRUCTION: the
popup's `spentBy41e` ledger records every `ModifyThreat(−)` it books per
deployed instance and hands the guard the recorded value — the guard never
models a cost itself (fresh-look MAJOR-1/2: persona-swapped elites,
zero-bill override rails, onslaught bill shapes all refund exactly). A
human pick (manual window) is the table's call and is never refunded; no
hand to return into ⇒ the full deploy proceeds (no half refund).

**Goal masking, seal, REPLAN fact 4 (P41d).** Every `HeroInSection` anchor
read for a Massive card passes `InteriorLaw.AnchorMaskFor` (one law, never
a second implementation): `seal` — the Banned anchor is replaced by
`SealSection`, the nearest OPEN section over not-Banned ground (BFS, tie:
nearest layer then ordinal-smallest id; a SOFT goal — which edge carries
the door is unknowable, spec 4-D3 caveat); `seal_missing` — honest absence,
the consumer gets NO goal, never a chase into the hole; `advisory` — a
Mixed anchor stays, the order carries the stay-out reminder; `ambiguous` —
D2 fail-open, surfaced as `fact=ambiguous` (the spec's per-tile line:
disclosed delta below). Non-Massive cards and covered cards
read their anchor untouched (bit-identity vectors). Forensic
`[interior-anchor] card=… fact=… anchor=… masked=…`. The player words ship
×11 languages on the existing switches (clutter law, T. 04.11):
`ordExplainMassiveSeal` rides EXPLAIN, `ordInfoMassiveInterior` rides INFO
and states the ban "unless the mission says otherwise" — De genuine with
umlauts, ten byte-exact EN copies. Mid-round, a tracked anchor hero moving
INTO a Banned section is the fourth REPLAN fact (`trigger=InteriorIngress`,
`[interior-ingress]` line) on the P33-H4b same-round channel — the three
feed facts keep precedence; no capture ⇒ the fact stays silent (Null-Law).

**Forensic prefixes.** `[interior]` — snapshot builder (per-mission
`snapshot`/`snapshot-empty` summary, `row_biome_drift`,
`tile_no_descriptor`, `tile_no_position`, `tile_rot_skipped`,
`massive-override`, `override_unverified`, `override_lane_unparsed`,
`override_lane_json_missing`);
`[interior-anchor]` — goal-mask decisions; `[interior-ingress]` — REPLAN
fact 4; `[dp-massive]` — every DP decision (per-candidate filter rows,
`useful-set`, `usefulness=skip|failopen`, `refund`, `zero-usable-dps`).
DISCLOSED DELTA (spec 4-D2 wording): the per-tile `[interior]
ambigious-tile` line has no standalone shipped emitter —
`SectionNeedsAmbiguousForensic` computes which sections OWE it (pinned
by harness and gate), while the consumers print the ambiguity on the two
decision prefixes above; the law (fail-open, never silent) holds on the
decision lines.
Spec §8's playtest law: every rejection of a DP/goal/buy is a
human-readable line; a runtime override absent from the census (or vice
versa) is a build failure, not a puzzle.

**QA measured at THIS docs hop (this worktree).** Harness (card-mandated
command, worktree-local fixture dir): `== summary: ALL PASS |
checks=13273 fails=0` — NOTE for anyone comparing totals: a fresh worktree
lacks the ~20 git-ignored `*_record.json` golden vectors that live in the
main tree's fixture dir, so this number is the same code over a smaller
vector corpus, not a canon delta. Canon comparison (same compiled
harness, full main-tree vector dir): `== summary: ALL PASS |
checks=47104 fails=0` — canon 46883 zahlgleich + 221 `massive_interior`
checks, kein Canon-Vektor gerührt. TacticalAiGate rc=0 `ALL PASS`,
`MassiveInteriorGate: ALL PASS | checks=97 fails=0`. Census regenerated
byte-identical (measured above). build.sh (APP/TESTS rc=0) is measured by
the controller on the merged main tree per the chain rule. This hop ships
docs only — no code, fixture, ui.json or concept-file lines.

## The language lane and the resale law (2026-11-15, P42–P42b, PlayerFinale playtest)

**The clobber mechanism (the root of all three fixes).**
`DataStore.SetCardTranslations` replaces card fields from the shipped
language overlay UNCONDITIONALLY (verified 15.11: `toCards[i].keywords =
langcard.keywords;` with no empty-guard) — every law that reads a keyword
token therefore reads the TRANSLATED lane in a non-English session. This
is the same class as the 02.11 `ignored`-lane lesson, now proven on the
`keywords` and `surges` lanes as well.

**P42 — exact keyword lanes.** Three law-consumed keywords are printed as
whole tokens: `Massive` (interior/danger laws), `Mobile`, `Reach`. The
overlays translate them wholesale. Fix: `TacticalAIBridge.KeywordLaneForms`
(measured union over every shipped overlay: Gewaltig/Massiva/Descomunal/
Immense/Massiccio/Masywny/Огромный …) — the canonical token is APPENDED
next to the displayed one (the print never changes), plus the DG-id belt
(the 20 base-pool cards that print them). Gate: `RunKeywordLaneTranslation`
— per language: union(overlay forms) == CardData set, both directions, plus
bridge-table drift pins.

**P42b — the "+N Accuracy" pattern lane.** `KwAcc`/`SurgeAcc`
(`Core/Dice.cs`) read hit-probability bonuses from the token pattern, and
the overlays translate the WORD: `+2 Zielsicherheit`, `+1 de Precisão`,
`+2 к точности`, … Measured 15.11: 60 CardData cards print an accuracy
keyword or surge; the DE threat math silently missed every one of them.
Fix: `TacticalAIBridge.AccPhraseRx` (8 form words, case-insensitive,
word-end lookahead — the Dutch short form `nauwkeurig` must not eat
`nauwkeurigheid`) normalizes BOTH lanes (keyword + surge) by appending the
canonical `+N Accuracy` next to the displayed token. The pattern lane needs
no DG belt (the number rides in the token), but one card-level belt: the
De/Es/Fr/It/Pl/Ru overlays ship **A026** (Echo Base Trooper (Elite)) with
`keywords: []` — the clobber erases `+1 Accuracy` AND `Pierce 1` there, so
ToRecord restores both from CardData for that id only. Gate:
`RunAccuracyLaneTranslation` mirrors the runtime set semantics (each
distinct fact counts once; belt applies to the overlay side only) and
asserts facts(CardData) == facts(overlay+normalization) per card per
language, both directions, plus a leak scan.

**Reported dead lanes (measured, not fixed):** `HealContribution`'s
heal/support substrings and `ActiveSpecialKeywords`'
Overwatch/Multifire/"Push 1"/"Move 2" hit ZERO shipped cards in any lane
(they exist for the Python sim's synthetic decks); a hand-authored DE
custom card typing those keywords in German would still miss the law —
there is no shipped token to normalize, so nothing was guessed. The
`ImperialDecks` family regexes read the EN-only deck/agenda data files,
not the card lane — language-neutral by construction.

**P42b resale law (campaign UI, Tactical-AI-mode only).** Removing a
purchased campaign item in the campaign screen refunds
`ceil(cost/2)` while `TacticalAISettings.Enabled` (the AI economy plans
against the same credit pool; the old full refund was a buy/remove churn
loop), classic campaigns keep the full refund. `Screens/CampaignManager.cs`
— a UI-layer law: no harness vector can see it; it is pinned by the code
comment and build.sh (APP rc=0).

**QA (main working tree, 15.11).** build.sh: APP rc=0 errors=0 files=295,
TESTS rc=0. TacticalAiHarness (canon dir): `ALL PASS | checks=47123
fails=0`. TacticalAiGate: `ALL PASS`, `MassiveInteriorGate: ALL PASS |
checks=166 fails=0` (P42 keyword lanes + 12 new P42b accuracy-lane rows).

---

## The phase-scoped strike credit (2026-11-15, P43)

**The law (T. 15.11: "in dem Moment in dem sich die Missionsziele ändern
sollte der Wert bei allen Helden resettet werden").** `HeroView.Strikes`
counted strikes on the objective-named figure for the WHOLE mission — never
reset — and the bridge-side engaged boolean reads `hv.Strikes > 0`
(`TacticalAIBridge.cs`, focus key 2b + the exactly-+1 Bedrohung). A phase-1
striker therefore stayed an objective actor under a LATER objective: pinned
in the focus priority ahead of every never-engaged hero for the rest of the
mission, for a target that belongs to the old objective. `engages` always
counted ONLY the CURRENT objective (named-hero branch, two-factor garrison
branch) — the counter accumulated phase-scoped work but never forgot it.
P43 makes it forget at the one moment the old number becomes a lie: every
`ObjectiveChange` resets `Strikes`/`StrikeRound` for ALL heroes.

What the reset deliberately does NOT touch — the channels that were never
Strikes:
- **The Player-19 terminal credit**: at the change the view-level
  `ObjectiveActor` (open window first, else lastActivator) rides its own
  channel — the hero who CARRIED the change keeps the engaged tier honestly.
- **The M10b retro progress credit**: the hero finishing his turn right
  after the change carries the PROGRESS credit (different law, untouched).
- **The round-scope retaliation rail** (`LastShotHero`/`LastShotRound`):
  it self-resets every round anyway; the Vergeltung law is round-scoped by
  construction.
- **`strikePending` DIES with the phase** (part of the reset): a windowless
  hit armed the pending closer for the OLD phase's named figure — the hero
  closing his turn after the change must not be credited with that shot
  (history != causation, the RoundEnd burial law applied to the phase
  boundary).

**Pinned.** `hero_ledger.json`: `p43_strike_credit_resets_at_change` (Jyn
strikes Ivan Talos in-window — the p19 law arms her counter; the change ends
the phase — her H-row loses the `|strikes|round` tail, the terminal credit
moves on the view channel to Verena, who acted last before the change; the
hypothesis anchor and the shot column stay, they are different laws) and
`p43_pending_closer_dies_with_phase` (windowless hit + change + Han closes:
no strike tail for Han — but the retro PROGRESS credit stays his, honestly).
Expect blocks recorded once via `--record`, then reviewed line-by-line
against the law; hand-pinned law checks in `SectionsHeroLedger.cs`: the
strike is armed BEFORE the change (fail-closed belt — a reset check that
cannot see an armed counter passes vacuously), `Strikes`/`StrikeRound` read
0 after the change, the terminal credit survives, the pending closer is
buried, the retro credit intact.

**QA (working tree, 15.11).** build.sh: APP rc=0 errors=0 files=295,
TESTS rc=0. TacticalAiHarness (canon dir): `ALL PASS | checks=47157
fails=0` (47123 + 34: 2 new cases × 11 fields + 7 hand-pinned law checks);
all pre-existing vectors byte-identical (the record files proved it — zero
drift, no fixture's objective ever named its groups, so no pre-existing
canon held strikes across a change). TacticalAiGate: `ALL PASS`,
`MassiveInteriorGate: ALL PASS | checks=166 fails=0`. taboo_lint GREEN.

---

## The reward-channel and health-delta laws (November 21, P43/P44)

**P43 — one channel per PERSONAL reward card (T. rulings 21.11).** Every
PERSONAL reward card the hub assigns to a hero now reaches the planner
through EXACTLY ONE channel from a closed vocabulary {waffen_pool,
angriffs_bruchteil, unterstuetzer_chip, heiler_chip, nur_rekord}, curated
data-side in `tactical_hero_cards/6→7` (new top-level `rewards` section,
21 rows, each carrying its literal card quote + rationale), generated by
`wiki_data/tools/curate_hero_cards.py` REWARD_EFFECTS with per-quote
verification against the wiki mirror — card-text drift BREAKS the
generator run instead of silently muting a card. The fraction ladder has
two rungs (activation-cost-free printed threat -> 1/2, strain/surge/
exhaust/conditional -> 1/4); today zero cards ride 1/2 — an empty rung is
allowed, a blanket rate is not. Rest-heal is NEVER a healer chip
(heiler_chip = 0 cards); supporter requires explicit other-benefiting
print; Foresight retaliation and gear/token/strain economy stay record.
Consumers: `flatBonus += table.RewardAngriffsBonus(PinIds)` (M25 flat
seam), `waffen_pool` in the EliminateEv pool list + RunnerRange mirror
(argmax law keeps deciding, M27), supporter/healer ONLY in the woundAll
ChipKey (M22/M24: never a threat number). Matching runs over the REWARD
ID — the card follows whoever HOLDS it; there is no hero code. The
`extra` field of the app data, not the wiki hero column, is ownership
truth (4 corrections: personal01->Ko-Tun, personal10->Gaarkhan,
personal20->Drokkatta, personal13->Davith).

**P44 — the health-delta law (T. ruling 21.11., bestanden).** Only the
DEVIATION from the printed hero card is priced, never the status
(same principle as P42's equipment law). Factor = H/(H+delta): H = the
card's printed healthy health (`GesUnderhalt`), delta = the loadout's
sum of printed ±Health — static item prints (curated: item106 +2,
item107 +1, item119 +2, item205 +2, item206 **-2**, item217 +3, item218
+1, item302 +1, item315 +3) plus PERSONAL cards without a `traeger`
(personal11, personal16, each +2 at the holder). A card with a carrier
(personal21 -> the J4X-7) is zero delta AT THE HOLDER — it strengthens
the droid, not the man, and it stays the null-law witness. One fraction,
two consumers: the eliminate/attrition threat
(`HeroThreatModelV2.Threat` -> `HealthKillFactor`) AND the woundAll
`ChipKey` EV term — the armored hero costs more to kill (priced lower,
hunted later) and gets wounded later; hits to down scale linearly with
printed capacity, nothing else is assumed. Runner postures
(protect/stall) stayed UNSCALED in that era (then-current m15 witness);
P89 note: the P44 factor left the threat entirely with P88 - only the
woundAll `ChipKey` EV term still consumes it - and the m15 case rides the
single law since 28.12. PartsOf/EXPLAIN vectors and the AsDict golden stay
naked. delta 0 -> factor exactly 1 -> every pre-existing canon row
bit-identical. No card row (off-roster/fallback) or H+delta <= 0 -> the
law is inert (fail-closed over an invented base). **Honest remainder:
defense deltas (+1 V cards) deliberately have NO consumer** — an exact
+1V fraction needs the attacker pairing, which focus does not know at
decision time; it stays a printed fact/EXPLAIN record until an honest
channel exists. Canon re-record (hand-verified, `p44_note` in the case):
`m11b_equal_threat_investment_tie` Murne 13/30 -> 26/75 (item315,
13/30·12/15); order and the investment-tie chain untouched.

**QA (working tree, 21.11).** build.sh: APP rc=0 files=295, TESTS rc=0.
TacticalAiHarness: `ALL PASS | checks=47232 fails=0` (+34 over P43: 7
hand-pinned health_law relations — factor + eliminate + attrition +
protect-inert per case — and 2 hand-nail chip flips [6/7 < 1, 10/9 > 1]
with the per-hero display-weight arithmetic shown in each `_comment`).
Mutation test: factor denominator +1 -> exactly 18 failures in the two
new sections, revert -> ALL PASS (the checks are alive). Item
registration now follows ANY printed effect (pure-health armors were
silently unregistered before — seam audit in `findings_p44_final_qa.md`).
taboo_lint GREEN. Version v1.0.3-dev.2 (DataStore + BuildStamp, P35
lockstep). Docs-Hop 21.11. zusätzlich: `tools/gen_whats_new.py` hält den
generierten „Was ist neu"-Block im Spieler-Wiki (Marker `WHATSNEW:BEGIN/
END`, rein insertiv, idempotent; `--check` ist der Gate-Modus — QA läuft
ihn, Drift im Digest wird rot, niemals stumm veraltet).

## The hero-withdraw channel (November 21, P45, Player-40 wall)

The playtest of side mission CORE25 "Temptation" (log Player-40,
build v1.0.3-dev.2) showed the hunt behaving against its own win
condition: the mission is won by the Imperium when Diala Passil must
withdraw (mission hero defeated twice), yet round 1 focused Fenn Signis.
The producer log names the cause itself: `WorldEvents::victorynone
candidates=20 parsed=0 [Null-Law]` - the victory grammar of P34 knew two
forms (direct `useAllyDefeated` end event, and the HOTH12 one-hop variable
chain), and CORE25 wires its Empire win through a THIRD one: the event
"End of Mission - Rebels lose" listens with `useHeroWithdraws` on
`heroWithdraws = H1`, where H1 is the mission's own `specificHero` - both
public fields of the SAME mission file - and carries a MissionManagement
endMission action. All 20 CORE25 events additionally ship a DEAD
`allyDefeated="A001"` boilerplate (useAllyDefeated never set anywhere), so
the ally channel honestly stayed empty: the Null-Law behaved exactly as
designed (no parse, no claim, pure threat law decides). The threat law in
round 1 then put Fenn ahead of Diala on the printed M11h strain prior
(19/10 + Verbandsstufe 4 = 59/10 against Diala's 2 despite her bare 2 >
1.9) - law-conform, but blind to the axis.

**The law (P45-a, T. ruling 21.11.).** The victory grammar gains form (c)
HERO-WITHDRAW: an event with `useHeroWithdraws`, `heroWithdraws ==
mp.specificHero` (slot-equal, public data of one file, never guessed) and
`HasEndAction` sets `imperialWinBy = "heroWithdraws"` with the watched hero
as axis: `actor = mp.specificHero`, `actorName = ResolveCardName(...)` -
the boilerplate ally slot must NOT masquerade as the hunted figure. The
channel enters every axis consumer unchanged (DerivePosture hunt polarity:
rebel-authored eliminate / imperial-authored protect; bridge axisHunt gate;
axis-zone anchor) - the comparator axis slot (1a) already rides behind the
human mark and re-ranks Diala above Fenn before any threat math. The WIN
event of CORE25 carries no withdraw wiring, so the polarity cannot flip
(A3 proof). Everything else stays Null-Law.

**Proofs.** `tools/p45_hero_withdraw_verify.py` mirrors the producer law
over the shipped files: CORE25 parses exactly the LOSE event, the ally
channel parses 0 there (the wall as empirical record), and the sweep over
all 138 shipped mission files matches EXACTLY one mission (CORE25) with
ZERO foreign-hero end-wirings - no false-knowledge exposure anywhere else.
`axis.json` gains two feed vectors (hunt polarity + protect twin, objective
sentence neutral in both - wiring, never text luck). Fail-closed twin: no
`specificHero`, no `useHeroWithdraws`, no end action or slot mismatch ->
no row, today's law verbatim.

---

## P53 (27.11.) — EN language-copy surgery + language-parity gates (support ticket)

A customer on v1.0.3 reported the EN "activation boxes" as hard to read.
Diagnosis (NOT AI slop — the telegraphic question+infinitive design is
intentional and De-mirrored): one genuine content bug plus a body of
translationese shipped into all ten non-De locales (the M6c fleet law copies
En byte-exact into nine, so an En defect multiplies x10).

**The content bug.** `apTreeOfficerEliteHunter` was born truncated (fd9b18e):
De 8 rows, En 5 — the header question, the Executive Order choice line and
the Movement branch were never translated. The EN player saw a decision tree
starting mid-answer at "Attack →". OfficerTextGate had the exact laws to
catch it but only iterates its key list — and the Hunter pattern joined the
family after the gate was written and was never listed there.
UiCompletenessGate could not see it either: the key was PRESENT, only rows
inside its value were missing.

**The second-pass lesson.** Structure checks cannot see content lost INSIDE
a line — the Aggressive fallback movement lost its direction (De "in Richtung
des Primärziels" shipped as bare "move up to {0} spaces") at equal line
counts. The audit that works: render every uiTacticalAI key as aligned
De|EN line pairs and read all of them (175 keys). Findings fixed in all 10
EN-shipping locales, De untouched:
- EliteHunter tree restored to 8 rows (choice/Movement rows reused verbatim
  from the sibling trees, so the O-C byte-identity law holds by construction);
- "attack yourself" -> "attack it yourself" (reflexive misread, 8 sites);
- "resp." (Germanism) -> "or" (apTreeHunter, ordExplainFokuszone);
- "seeded draw" -> "seeded roll" (card-draw ambiguity in a card game; De
  says Wuerfel) + NeutralPreyGate en-anchor + regenerated prey_core.json;
- leash clause "...than it is right now" -> "...than you are right now"
  (36 sites; "it" had no antecedent) + OfficerTextGate keep-law EN core pin;
- "may reap your shot back" -> "may expect one shot back" (sibling vocab);
- tripod "exclude each other" -> "are mutually exclusive";
- Ambush officer trees rebuilt to the regular sibling's natural wording
  ("Ambush shot at the first hero you can shoot ... ? -> attack him");
- ordThreatCalcRunner: De "÷ 8/3" had shipped as "/ 8-3" — reads "minus";
- ordFocusDetail "Focus score" -> "Primary target score" (the P46 phrase
  sweep missed this key — a sweep leaves stragglers, only a full read finds
  them); "priced weapon" -> "costlier weapon".
Deliberate NON-changes: "risk posture" and "tier" stay — the EN player WIKI
defines both consistently; the UI follows its own docs.

**New fail-closed laws.** (1) UiCompletenessGate check 4: per locale, every
multi-line uiTacticalAI value must match De's row count, every value De's
{N} placeholder multiset — a dropped translation row is now an incomplete
build, proven RED on the shipped defect before the fix. (2) OfficerTextGate
key lists cover the Hunter family (RegularKeys/EliteKeys law: a new popup
tree family is only shipped once listed in the same commit). (3) Keep-tree
banned list carries old AND new self-attack spellings (vacuum trap law).

**Proofs.** gate ALL PASS rc=0 (checks 6549 -> 7528: Hunter trees x 11
locales + parity laws x 11); TacticalAiHarness ALL PASS checks=47310
fails=0; taboo GREEN; gen_whats_new UP TO DATE (no WIKI chapter touched);
build.sh APP rc=0 TESTS rc=0; De/ui.json byte-identical to v1.0.3 for the
tactical section (De was never the broken copy); the 9 copy locales stay
byte-exact vs En on every previously-identical key (asserted before write).

**Follow-up read-through (27.11., dev.8).** A second, fresh-eyes read over
EVERY shipped EN surface — all nine ui.json sections, help.json end to end —
plus a render-contract audit of the whole En file (TMP tag balance, the
`{...}` brace whitelist around `{-}`/`{O}`/glyph/dice tokens, longest-line vs
De for the 1100 px row budget, charset delta). Printed-card corpora stay
untouched (1:1 transcription law); persona `flavor` is Core data, never
rendered (names/mottos travel as personaCapt* ui keys, which were read).
Five findings fixed: "then healthy come first" -> "then the healthy come
first" (missing article; fleet x 10) and "(choose one option, no priority)"
-> "(free choice)" — translationese of De "keine Rangfolge" — in both Guard
trees (fleet x 10). help.json is genuinely translated per locale, so the
fleet law does NOT apply there and only En changed: "overview over" ->
"overview of", "Click / tap have the app" -> "Click / tap to have the app",
"Select your preferred language the app will use" -> "Select which language
the app will use", and two `{B}` dice tokens restored in the DeploymentCard
surge text (De keeps all four; without them the line reads "if the figure
has any remaining,"). Deliberately kept: "Help Support The App" (upstream
voice, not ours to restyle), curly quotes (legitimate EN typography, the
shipped upstream font renders them), `{d}` in noRandomMatchesUC (dead — the
only consumer is commented out, De carries the same token).

**De-side mirror read (27.11., dev.9).** The same fresh-eyes protocol ran over
the German side — where the legacy layer is the TRANSLATION (upstream EN is the
original there), so the review direction flips. Deterministic sweep over the
whole 11-locale tree (tag balance, per-file EN-vs-De glyph-token multiset
census, line parity, transliteration scan) plus a full read of De/ui.json and
De/help.json. Findings fixed: "Naechster" in the fork's own Primärziel EXPLAIN
line; six lowercase ASCII transliterations inside fork tactical keys
(laeuft/verlaesst/Polaritaet/schuetzt/Schaltflaeche/waehlt); fourteen ALL-CAPS
legacy labels unified to real umlauts (ZURUECK sat beside ZURÜCK — the mixed
convention reads like an encoding bug); ordPolarSchuetzt still showed the raw
CORE TOKEN "schuetzt" as display while En/Fr already said "protects" (display
layer only — the protocol token `Polaritaet`/`"schuetzt"` stays, code compares
it and fixtures carry it as `pol` keys); the De SETTINGS HELP PANEL was seven
items behind En (22 vs 15 — upstream features never translated; added in house
terms: Tastenbelegung, Schurken, Death Trooper); help.json grammar calque
"Die kleine Zahl ... sind die Kosten" -> "gibt die Kosten ... an" (x2), the
Medipacks minority spelling against the 573x print term Medpac (x2), the stale
brand "Imperial-Commander-Team" (same file already says Imperial Admiral x2),
two glued-space defects; two lost {-} bullet markers in De events; four tag
imbalances (unclosed color/italic leaking out of the tutorial boxes) restored
in BOTH languages (upstream defect that the De mirror had faithfully copied);
bonuseffects DG008 VETERAN De "{B}" -> "{H}" (the per-file token census pinpoints
it: En original says {H}, ten other locales agree, only De deviates). Code
fallback literals and the UiCompletenessGate DeReference pins (KARTE ZURUECK /
TASTE DRUECKEN) synced in the same commit — the gate went RED on exactly those
two pins first, which is the proof the pins work. Pending rulings (flagged,
untouched): the En VETERAN self-inconsistency (6x {B} + 1x {H} across DGs —
unresolvable without the printed source), "Rasten" vs the printed action name
"Ausruhen", "seed-stabil"/"seeded roll" dev jargon in player popups,
"Condition-Bedingung", persona-signature " - " vs house " – " dash. Fr is also
two settings items behind — reported, not touched (not this review's locale).

## Wartepflicht des Haltens — das Reichweite-Gesetz (December 1, P63, Player-44 r1)

Player-44 r1: „in Runde 1 ist das Imperium mit Halten bei den Sturmtruppen
gestartet. Aufgrund der Startpositionen war dies direkt ein verschenkter
Zug, da gar kein Rebell in deren Nähe war und die durch Halten auch nicht
zu den Rebellen gehen sollen." T.'s ruling (GIO): a holding group needs an
enemy hero IN REACH to lead the activation queue; with no hero in reach it
activates LAST — „in der Hoffnung, dass bis dahin ein Held in Reichweite
gelaufen ist."

The law ships as `ClassWaitingWatch = -1` (ReactionOrder.cs:87-99), riding
BELOW the plain basis block (class 0 is the basis; a negative class is the
only way under it). Two lanes, both fresh per press (the R-C re-score law,
line 1068 bridge):

* **Wachzone lane** — the S-D WZ push fires when a hero factually works a
  critical object inside the guard's mask overlap. That fact says someone
  WORKS the objective; it never said anyone can SHOOT from the guard's
  ground. With the reach gate on, the decision additionally carries
  `InReachKnown/InReach` (SectionConsumers.cs:64-75, computed via
  `space.GroupSharpAt`, SectionSpace.cs:243-291): true only when EVERY
  figure of the guard has narrowed its belief to exactly the hero's own
  section. Not sharp → the WZ candidate sinks to -1 with the honest line
  „Held in der Wachzone, aber die Wache steht nicht in Reichweite:
  wartet". The Wachzone FACT stays true either way — only the leading
  activation is withheld.
* **General hold lane** — a `guard`-pattern candidate no reaction push
  claimed: if its belief names EXACTLY one section and no hero fact-anchor
  sits there (`HeroSharpAt`), it sinks to -1 („Hält Stellung, aber kein
  Held in Reichweite: wartet"). This lane never promotes — a hero on the
  guard's ground leaves the plain basis order („wie gehabt").

Reach = what a live app can actually know. The companion never sees grid
coordinates; the finest public truth is the section-belief ledger
(S-A deploy seeds + mask refinement + hero fact anchors). Room scale — all
figures sharp in the hero's own section — is the honest finest reading;
unknown/split/wide belief is never treated as in-reach AND never punished
(the sink needs the PROVED-far fact; the WZ lane sinks on fuzzy because
there the fuzzy state is exactly the „verschenkter Zug" case T. saw).

Interaction law with the pinned ladder: P59's wounded-strike class 4
overwrites the wait (a wounded strong guard HAS something to do); every R
push (Palpatine anchor, Vergeltung, Eindringling, 3c) outranks the basis
and is untouched; within the -1 block the WZ Bedrohung order and the P54
Sterbefenster lift still run (comparator branches are push-keyed, not
class-keyed). The account line renders the wait as negative points
(„|WZ:-1000|", „|WR:-1000|") so the debug EXPLAIN never hides it.

Null-Law: the whole law is opt-in behind `wzReachGate` (SelectNext tail
parameter, SectionConsumers `reachLaw`): the bridge turns it on only where
a section space rides along; every pre-P63 call, every recorded vector and
the whole reaction_order goldens run bit-identical with the gate off — the
full harness stayed green over the change. Harness: 16 hand-pinned
`law.p63_*` checks in SectionsReactionOrder.cs reproduce the playtest case
(wide belief at the terminal → waits), the payoff (sharp at the hero →
leads anyway), the far-guard basis sink + the hero-walks-in promotion back
to basis, and the P59 override.

## Das Splash-Gesetz der Blockierer-Wahl (December 2, P64, T. card table)

T. at the card table: Fenn carries two campaign skills — „Elitesoldat der
Rebellion" (fenn07) raises his blast's Explosion 1 → 2, „Unterstützungsfeuer"
(fenn05) adds extra damage or a stun to support fire. The blast itself is
his base ABILITY „Chaosschuss" (printed Explosion 1) — and the base level
stays deliberately unpenalised: „Das ist aber kein Grund gegen einen
Blocker, der Schaden ist zu gering. Erst die Kombination mit den genannten
optionalen Skill-Karten macht daraus einen Killer gegen eng beieinander
stehende Truppen." The shelf trigger is the upgrade cards, never the hero,
never his rifle (fenn00 carries no explosion — T. 02.12.), never the base
ability. A `blocker` doctrine
means the troop STANDS CLUSTERED on the lane; against that Fenn every blast
splashes the whole squad — two attacks with area damage reach up to 6 life
points and can wipe the entire troop in one round. „Das muss beachtet werden
bei der Wahl von Blockierer."

The law is pure data on the shelf P62 built: `skillModifiers` rows for
fenn07 (blocker −40) and fenn05 (blocker −30) in
`Languages/En/tactical_pattern_weights.json`. Same intake (live, deployed,
undefeated carrier only), same arithmetic (additive, clamp 0, zero rows
drop out of the draw), same soft law (thin a row, never delete a roster's
option space — and against the beast blocker-max card Wampa/Rancor 48 one
card leaves a stub of 8, both cards take the clustered role out of the
round). No code changed for the law itself; the harness pins the shipped
rows, the arithmetic on the real roster rows and a 64-seed sweep that never
lands on blocker while both cards are live.

Side finding while auditing the skill data across all 12 languages:
`Languages/Ru/CampaignData/skills.json` carried an illegal trailing comma
from the upstream import a7bb921 — strict JSON parsers reject the whole
file; fixed in this hop.

### The Massive exception (P64b, same day, T.: „Gewaltige Figuren können
dennoch blockieren")

Printed Massive ignores area damage — Fenn's blast cards are no threat to a
Massive base standing in the lane, so the penalty must not talk IT out of
blocking. The exception rides in the shelf itself: the fenn rows carry the
reserved key `$massiveExempt` (any non-pattern key is already junk-filtered
by the P62 loader law, so the flag can never invent a pattern; the loader
lifts it into `SkillModsNoMassive`). The bridge now aggregates the carrier
rows TWICE — one map for every group, one map with the flagged rows left
out — and `ClassifyPattern` hands Massive groups the flag-free aggregate.
The beast base (Wampa/Rancor row, blocker 48) keeps its untouched draw
while the same Fenn round takes the blocker role from the everyday troop;
in a mixed diala+Fenn round the Massive base still pays only the diala05
line (48 → 28, the wall law applies to Massive bodies too — Diala walks
through them), the normal troops pay all three rows. No flag anywhere in
the shelf: both aggregates carry identical content, every pre-P64b vector
draws bit-identical.

## The gear that completes the blast — loadout combos (December 2, P65, T. card table)

T. at the card table again: „Falls wenn bei einer Waffe Unterlauf ausgerüstet
hat, dann steigt sein Explosionsschaden auch." The item „Unterlauf HH-4"
(`item124`, EN „Under-Barrel HH-4", a grenade-launcher bracket in every
language store) adds to the blast beyond the skill cards — Fenn's AoE
ACCUMULATES: base Chaosschuss 1 → 2 with the gear, further with fenn07.
So the blocker choice must weigh the equipment, not just the skills.

An item, unlike a skill id, is GENERIC gear: any hero can buy `item124`, and
on a hero without an explosion source it produces at most the weak Explosion 1
that P64c ruled no reason against a blocker. The shelf therefore grows a
third, HERO-GATED row type: `loadoutCombos`. Each row names a printed hero
id, the ids the SAME deployed undefeated hero must carry (item channel and
skill channel count; all of them), and the pattern mods the combo adds. The
shipped row: H2 + `item124` → blocker −40, `$massiveExempt` — Fenn with the
gear reaches fenn07's printed Explosion-2 killer threshold, so it pays the
same price and Massive still walks free. Accumulation is plain addition:
fenn07 + gear = −80, and even the beast blocker-max row is gone.

Evaluation lives in the testable Core predicate
`PatternWeightTable.CombosFiredFor(heroId, itemIds, skillIds)` — the bridge
only wires it into the same per-round aggregate as the skill rows (flagged
combos stay out of the Massive map). The carrier read is `ProfileFor`'s
merged `LoadoutItems` — the app already knows every loadout because it
sells it (v3.11 law). No combo row, no match: bit-identical to every
pre-P65 golden vector.


## Die Kettenreaktion der Befehlskette — Schiene, VIP, Sterbefenster, Kaskade (December 3, P66/P67, Player-45 "Befehlskette")

The Player-45 playtest named both the bug and the doctrine. General Weiss
boards his AT-ST in round 3; the rebels' victory condition is his defeat; the
heroes stand right beside the walker and shoot it. The AI pulled the Red
Garrison forward TWICE, and the table had to override. Root cause chain
(`docs/findings_player45_2026-12-03.md`): the position knowledge the P50
attack-window law keys on had a freshness gate and almost no producers — a
shot landing inside a hero's activation window wrote no position anywhere,
and a silent hero activation erased yesterday's anchor. So the window never
opened for the group under fire, and the finisher law (printed-EV tail pull)
ran unchecked on the mission's own victory objective.

**The position rail (P66 R1–R4, `SectionSpace`).** A group's last known
section is now a FACT that never decays: `Spawn` with its own `section`
payload (the deploy-ledger read — single entry DP -> that DP's
`mapSectionOwner`) and the `Move` kind `{group, zone}` overwrite each other;
nothing else touches the rail (`GroupSection`, `RailSections`). Deploy-seed
candidate SETS never enter (a kandidatenmenge is not a position claim — same
law as the retracted hero entry-sets). The SCHUSS-ANKER closes the playtest
hole: a `GroupDamage` that lands while exactly ONE hero window is open
attributes its shooter (R-A window law) and anchors that hero IN THE VICTIM's
section — rule `schuss-fakt`, ungated by belief or freshness, because a shot
proves weapons reach. Silent activations move nothing: anchors ride until
overtaken, age is not a counter-proof (T.: "die Informationen sollen nicht
verfallen"). Consumers opt in (`PlanZones(persistentPositions: …)`,
`SelectNext(persistentRing: …)`, both switched on by the bridge wherever a
section space rides): zones read the rail before the belief table, the ring
carries ALL anchors, and `ZoneAdjacency` (proven one-hop over RECORDED edges
only — permeability without an edge stays "no wall", never "adjacent")
widens the reach laws. `Resync()` re-log carries the same section payload —
a save/load may not amnesiate a rail that never decays.

**The VIP law (P66 R5, `OrderPlanner.ApplySlotVip`, S4/S5).** A group the
mission flags critical (Player-22 `critical` channel) is the enemy's victory
objective, so `ApplySlotFinisher` skips it — for a VIP the tail slot is an
execution. Two public facts decide its own slot (T.: "mindestens 1/3 Schaden
=> ganz frueh; kein Schaden UND kein Held in Reichweite => spaeter"): damage
>= 1/3 -> HEAD (`vip_early`), heroes provably in reach (`RingTouch` — own
section or proven neighbour) -> the efficiency rank stands (`vip_guarded`),
undamaged AND nobody in reach -> tail (`vip_late`); light damage without a
ring is the documented middle band: no law claims it.

**The dying jump (P66 R6, `ReactionOrder` push `DE`, class 4).** Only the
PRINTED Elite-Offizier (`supporter && EliteCommander` — the Executive-Order
identity) at or below the P54 Sterbefenster (vitality <= 1/4) that took a
shot THIS or the LAST round jumps above the reaction classes ("handelt,
bevor die Runde ihn ueberrollt"). Every other supporter stays exactly as
today (T.: "sonst alle anderen Supporter weiter NICHT vorziehen"); no
strength floor — the law keys on the printed command, and the top-half EV
gate would silence exactly the officers it saves.

**The attack cascade (P67, `OrderPlan.ApplyAttackCascade`, S4/S5).** T.'s
activation doctrine, ruled HARD (not a bonus): at every press the remaining
field is re-checked — provably attackable groups (hero ring touches their
section or a PROVEN neighbour; unknown zone is never "attackable") form a
hard head block, ordered by wounds taken descending (EVERY wound counts),
then own printed EV, then index. Everything else keeps the efficiency order
untouched, so heavies may still walk closer. It applies to every group
(guards and supporters included); the chain/deploy/blocker moves and the
VIP/finisher laws ride above. Opt-in everywhere: no ring knowledge, flag
off, or S2/S3 -> the canon plan, bit-identical.

Evidence: `player45_rail.json` (25 checks) + `attack_cascade.json` (15
checks) run on the real feed path (`WorldEventFeed.Append ->
SectionSpace.Project -> PlanZones / BasisPlan / SelectNext`), all hand-pinned
laws incl. Null-Law and S3 shadows and the press-level freshness pair (a
`Move` overtakes the basis, a fresh wound re-decides). Unity build
`APP rc=0 errors=0`; harness `ALL PASS checks=47773 fails=0`.

**The death sentence (P68, `OrderPlanner.DeathSentence`, doctrine round 2,
December 3). ** T.'s second read of the same doctrine: "wie viel Schaden hat
eine Figur, wie viel Restleben, wie viel Schaden macht die Figur, wie stark
greifen die Rebellen an?" — the relative wound wheels are too coarse. With
the threat table on, the cascade's Block A yardstick becomes the VERDICT:
expected rebel damage against the group's last known section >= its
ABSOLUTE remaining life (printed `Health` x living figures x vitality frac).
"Wird sie sterben, bevor sie selbst handeln kann?" The table
(`ZoneBelief.ExpectedDamageByZone`, filled in `PlanZones`): every undefeated
hero with a curated profile row contributes his printed `EvDamagePerRound`
(loadout included) at his LAST KNOWN anchor section — own zone always, a
PROVEN one-hop neighbour only with printed `RangeMax >= 2` (no recorded
corridor, no reach — Loch-Gesetz); two heroes stack; a hero without a
profile contributes nothing (absence is never a threat). P68.1 (T., same
day) sharpened both ends of the yardstick: the curated EV is the per-roll
proxy and a hero CAN attack twice in his round, so each contribution
enters as `2 x EV` — the empire plans against what CAN happen, not what
the hero promised; and the verdict line is `incoming >= life - 1`, one pip
of slack, because bonus channels outside the attack EV (Diala's
Machtschub) land on top. The slack's guard keeps the Null-Law intact:
ZERO expected fire never sentences (a one-life group nobody reaches is not
dying). Block A then
tiers: sentenced first (own EV desc — what is lost most fires first), then
everyone else by own EV desc (raw wounds WITHOUT a verdict no longer pull
forward at all), and non-elite supporters ALWAYS last — even sentenced
(T.: "sinken immer, auch bei Todesurteil"; only the VIP law and the elite
DE jump lift anyone, and the printed elite commander is exempt from the
sink). The P59 wounded-strike queue uses the SAME scale (sentenced first,
then EV; the wheels demote to the last tiebreak). Fail-closed every way:
no table, no zone, no card health -> no verdict, and no table means the
P67 reading stands bit-identical (all 15 cascade vectors + every shadow
untouched). Player-45's Commander-Weiss case is vector `d6`: the sentenced
shooter outranks the deeper-wheeled group the old law put first.
Evidence: `death_sentence.json` (22 checks, hand-pinned incl. the pip
boundary `life - 1`, the zero-fire guard, the `2 x EV` barrage law, the
stacking law, the edge law and both Null-Law shadows); harness
`ALL PASS checks=47795 fails=0`.

**The cap and the blast radius (P69, T. ruling December 5, Player-19 Bespin
playtest).** Two findings, one numeric channel. (a) The SUPPORTER CAP
(`BudgetPlanner.Rank` facts `ownSupporterAlive`/`ownEliteSupporterAlive`,
bridge `OwnSupporterBoardFacts`): r4 showed threat 14 with an own officer
already ALIVE on the board and the shelf buying the 2-cost officer AGAIN —
a second plain supporter leads nothing the living one does not already
lead. While an own supporter lives (deployed, not dummy, `currentSize > 0`;
identity over the two lanes the AI already trusts — printed Leader trait or
command token, DG075/DG078 walled), PLAIN supporter buys are removed from
the shelf; the ELITE supporter (printed Executive Order, belt: exactly
DG006 — `OfficerSupporterGate` law 2b) is exempt while plain supporters
live, and an own elite alive caps every supporter buy. Inert in the dump
window and without the facts (P60 lane alone runs, bit-identical).
Evidence: `budget_rank.json` 5 hand-pinned vectors (order + per-row fields,
cap removal before Spar/P57 so no cost math moves).
(b) The BLAST-CLUSTER gate (`DeploymentAnchors` stage 5, bridge
`BestSingleHeroExplosion` + `_dpLandingsThisMission`): the Gamorrean wave
landed in one section and the officer of the SAME purchase wave landed
right next to it — the leash pulled there — and Fenn's upgraded blast cut
the whole cluster with one area attack. T.'s ruling, in his words: the
explosion damage must be that high IN ONE HERO, never accumulated across
heroes. The gate therefore reads a per-hero MAX (`HeroCards.ExplosionsWertMax`
= printed `effekte/explosion` upgrade lane over the hero's pin ids, raised
to its level by his own FIRED loadout combos — the new NUMERIC channel: the
H2+item124 row now states `explosion: 2` in the same printed unit
(`PatternWeightTable.HeroComboMod.Explosion`, parsed fail-closed, fireable
alone); threshold `HeroCards.ExplosionClusterMinimum = 2`). While one
deployed, undefeated hero reaches it on his OWN, every DP standing in a
section this round's picks already landed on is DEMOTED (`DpRow.Crowded`,
dump marker `|crowd=1`) — decided BEFORE the leash, a pure demotion that
never seats a DP, inert on every pre-P69 input. Evidence: `dp_score.json`
3 relation vectors (crowd>leash, crowd>fresh, all-crowded inert),
`pattern_weights.json` 11 checks pinning the shipped channel (printed 1 <
cap, fenn07 lane = 2, combo = 2, MAX never a sum, explosion-only row fires).
Evidence: harness `ALL PASS checks=47866 fails=0`.

## The wiki rebuild — themed sections, honest version (December 8, P70, docs hop, T. review)

T. read the wiki and found two things at once. (a) Commits that landed AFTER
v1.0.6 showed under "Stand: v1.0.6" as newest entries - the digest printed a
release nobody had cut, because the P66-P68.1 hops (and P69's own stamp)
skipped the dev bump (deviation recorded in the DataStore appVersion line).
(b) Twenty-eight dated chapters appended below the manual made the page
useless as a reference - the structure had become a log.

The wiki now reads: manual chapters (unchanged, same anchors), then EIGHT
theme blocks - board and reactions, combat order, procurement, deployment,
doctrine, printed truth, missions, interface - then a short maintenance
chapter. Every dated law chapter moved VERBATIM under its theme (heading
text untouched, so every old anchor and link still lands); the December-5
law was split in its two halves: the supporter cap lives under procurement
("The second officer led nobody"), the blast-cluster rule under deployment
("The wave that landed in the blast's shadow", rewritten to the deployment
half only). Each theme heading carries a generated line naming that theme's
newest law and its count; the digest shrank to a summary: version, counts,
and the three newest laws BY DATE (document order is theme order, so it can
no longer answer "what is newest").

Version law (the part that was broken): `tools/gen_whats_new.py` takes the
digest version from `TacticalAiBuildStamp.Value` and `--check` is the gate
mode - a hop that ships laws without the stamp bump now fails QA RED instead
of quietly showing a stale release in the wiki. Pitfall recorded: the stamp
file lives under `Assets/Scripts/TacticalAI/` (not `Models/`); a tool that
looks somewhere else must exit loudly, not guess. New laws arrive in their
theme, dated as always, chronological within the theme; run the tool after
each law-chapter edit, run `--check` in QA. Both version lines reset to
v1.0.7-dev.2 in this hop (DataStore + BuildStamp, P35 lockstep restored).

## The wiki EN surgery (December 8, P71, docs hop, T.: "Das Wiki muss englisch sein")

The player wiki had drifted into a bilingual mess: the digest label read
"Stand:", the doctrine and persona tables quoted the GERMAN popup strings,
and several chapters quoted German log lines a player in the English build
never sees. The wiki is the English surface — every term and quote now
equals the string the EN build actually prints, verified against
`Languages/En/ui.json` (uiTacticalAI) and `Languages/En/CampaignData/
skills.json`, never from memory: Advance / Guard / Blocker / Hunter /
Support / Ambush (`doc*` keys), focus zone, guard zone, primary target
(`focusPrefix` = "primary target:"), the six persona names (Stormtrooper
Captain, Field Marshal, ISB Commander, Hutt Warlord, Droid Director,
Grand Moff of Oppression), and the printed cards ("Hammer and Anvil",
"Masterstroke", "Sharpshooter", "Bank Shot", "Mon Cala Special Forces").
Two quotes were retired instead of translated, because the English build
prints no equivalent: a Core `why`-lane line (German-only forensic text —
now described, not quoted) and a door-attack phrase that was never a
shipped string in ANY language (invented by the wiki author; removed).
Residual scan after the pass: zero umlauts, zero German quotes and
guillemets, every remaining "die" the English dice word. The digest label
is "Version:" now (tool change). Code identifiers (`FokuszoneHeadFor`,
`ordExplainWachzone`) survive untouched — word-boundary replacement cannot
match inside them. Both version lines to v1.0.7-dev.3 (DataStore +
BuildStamp, P35 lockstep). Evidence: gen_whats_new --check UP TO DATE,
harness ALL PASS, gates ALL PASS, taboo_lint GREEN, compile APP/TESTS rc=0.

## The docs de-publish (December 8, P72, Thomas: "soll gar nicht veröffentlich sein")

The public docs/ folder had grown into a workroom: concepts, geometry and
prey censuses, a doctrine text export, a PR draft and eighteen QA findings
files rode on the public fork. Only three documents belong there: this
file, the player wiki and the Android build guide (plus docs/images/, the
wiki's showcase photo). Everything else was `git rm`'d — concepts and
censuses remain local work papers, findings records stay in the local
tree — and `.gitignore` now carries a docs allowlist (`docs/*` ignored,
the three files + images excepted) so a future hop CANNOT re-publish a
work paper by accident. The wiki's three links into the removed files
were retargeted (log evidence stands on its own, the concept pointer
merged into the MECHANICS sentence, the doctrine export pointer now names
the real home: the `doc*`/`apTree*` keys in `Languages/<lang>/ui.json`).
MECHANICS mentions of census/findings files are prose references to
historical records — kept, no dead markdown links remain in either
published file. Honest limit: git HISTORY still contains the removed
files (deletion does not erase history); full erasure needs a history
rewrite, which is Thomas' call, not a silent side effect. Both version
lines to v1.0.7-dev.4 (P35 lockstep). One gate leg to know: the interior
gate's census section asserts `docs/CENSUS_beute_objekte.md` exists - that
path is now an UNTRACKED local work paper (gitignored), so a fresh clone
must restore it before the gate runs, or that leg has to move into a
local-only script. Evidence: gen_whats_new --check UP
TO DATE, harness ALL PASS, gates ALL PASS, taboo_lint GREEN, compile
APP/TESTS rc=0; `git ls-tree HEAD docs/` shows exactly the four allowed
entries. The census anchor no longer needs the local doc: the 117 blessed
rows are embedded in NeutralPreyGate.cs (P74), so the gate is green on a
bare clone; re-bless via the gate's 'golden' mode, which prints
embed-ready rows.

P77 (playtest 19.12., LOTHAL5 - "The ban that never fired"): the interior
DP ban had never fired in a live mission. DPointPrefab.Init rewrites
mapEntity.entityPosition with the Unity transform ((X/10+.5, 0, -Y/10-.5),
DPointPrefab.cs:22 - every entity prefab does this); InteriorUnity.Build
read exactly those runtime points against tile rects in AUTHORED ICE units,
so every DP resolved tileless -> Ambiguous -> the published D2 fail-open
made it usable (the law and the census rows were right the whole time:
DP Yellow 1=Core34B, DP Yellow 2=Core20B, RR-pinned BANNED). Root fix, not
a patch: the builder reads the DP points from session.missionStringified -
the same authored truth the census, the InteriorDpProbe and the D6 lane
read - via the ONE parse law InteriorLaw.TryAuthoredPoint, pinned by 9
harness vectors in SectionsInterior; the forensic line
"[interior] dp_coords authored=N runtime=M" names the source of every
point. Fourth-engine lesson: the three offline engines all read the
authored JSON, only the Unity builder read the transform-rewritten copy -
any future geometry consumer must ask WHO reads WHICH coordinate copy,
authored numbers come from the mission file, runtime numbers from the
engine, never both in one comparison. Same playtest: tactical mission
start sweeps the serialized per-card dgOverrides in InitGameVars (gated on
TacticalMissionActive, legacy bit-identical) - the stale "+5 Ges." label
was an old DeploymentGroupOverride surviving in the session save across
mission borders (the label lane always prints ovrd.modification); and the
playtest log's poll NRE got the TileManager.IsMapSectionActive null guard.
Evidence: harness ALL PASS (47875 checks), MassiveInteriorGate ALL PASS,
compile_check 295 files errors=0. Both version lines to v1.0.8-dev.1
(P35 lockstep).

P78 (playtest 19.12., LOTHAL5 - Kettenpflicht des Komms-Inhabers): the
printed chain comms died in the queue. A DG056 holder rode the basis tail
while its comms targets (DG056 #2 cost<=6, Hondo DG001 as ANFUEHRER) sat
pending in the same pick; the manual pre-pull in the playtest proved the
value - one activation, then the comms chained further activations. Law: a
CommsHolder with >=1 legal pending ChainTarget rises to the HEAD of its own
class - comparator key placed BETWEEN the Sterbefenster line and the
seq/basis line, so the dying window always bites first (the dying window
outranks the chain economy - ruling T. 19.12) and no class line is ever
crossed (the standing class ladder is
untouched law - ruling T. 19.12; boost INSIDE the rules, never a P59-style leap). Facts ride the printed card:
PrintedComms (Taktische Kommunikation/Tactical Comms keyword) and
PrintedChainTarget (printed Death Trooper identity or ANFUEHRER trait,
printed cost <= 6) - both mirrored from the PrintedEliteCommand belt law,
default false = Null-Law, every pre-P78 vector bit-identical. Exhaustion is
stateless by construction: the ChainTarget count reads the PENDING LIST per
pick, and the holder itself exhausts with its activation (printed einmal pro
Runde needs no counter). Two holders in one class: more open targets first,
then printed EV desc. Skill gate rung>=2 (S2+, like P59 - the p78_s1_inert
case pins the Recruit handicap honestly). The winner's account line names
the reason and the number ("Kette: N Kettenziel(e) noch aktivierbar"), and
every group whose own card prints the comms carries the rule text in its
INFO block (ordInfoCommsChain, 11 languages, De translated - who follows is
the human's table decision, the line says so). Evidence: 6 new fixture cases
(1 Grundfall, 2 Grenzen, 3 Null-Laws incl. p78_target_exhausted =
on-board-but-already-activated target does NOT boost; 4 cases pin the full
activation walk), harness ALL PASS (47907 checks), TacticalAiGate ALL PASS,
compile APP 295/TESTS 10 rc=0. Both version lines to v1.0.8-dev.2 (P35
lockstep); release act 19.12. resets both to the plain v1.0.8 (tag v1.0.8;
cumulative v1.0.7..v1.0.8: P77 + P78 + upstream merge).

P79 (20.12., interior law upgrade - "The printed list is the law now"): the
P41/P77 ban only ever enforced the CORE enumeration (19A-36A/19B-36B); every
expansion tile read UNKNOWN and the published D2 fail-open made expansion
interiors live-exterior - on the six expansion sets the ban was paper law.
Stage 0 (docs/COUPLING_tile_ids_v1.md, untracked local paper) proved the
coupling first: app tile ids are the printed FFG numbers over ALL seven
sets - 30+ missions match the official Campaign Tile Guide mapsheet for
mapsheet (tile, side, count: all six Twin/Bespin missions complete, HOTH7
16/16), and the official FFG FAQ v4 (6.12.19, TERRAIN section) independently
types the enumeration gaps (Hoth 21B snow, HotE 13A/14A city, Tyrants
02A/09A-10A forest) - the same gaps our census found. Stage 1: InteriorLaw
scalar RR constants -> side-exact FAQ v4 table (RrInterior gains SIDE as a
mandatory parameter: Core 19B-37B interior vs 37A exterior is the asymmetry
a side-blind rule could never express; Hoth 01B-20B + 22B-24B; Twin 01A-07A
+ 01B-03B; Bespin 01A-10A + 01B-12B; Jabba point set; HotE 01A-12A + 15A-18A
A-side only; Lothal point sets), closure sentence ("not listed interior =
exterior") becomes law over the seven enumerated expansions, explicit RRG
core 38/39 exterior unchanged; expansions OUTSIDE the printed text stay
UNKNOWN -> D2 fail-open + forensic log (the app never invents a ban no
printed document names). Stage 2: census (massive_interior_census.py)
rewritten to the FAQ v4 enumeration, docs/MASSIVE_interior_census.md +
crosswalk JSON regenerated byte-idempotent (missions=138 dps=1660, 276 rows,
137 interior tile sides BANNED / 139 OPEN, all 276 rr_enumerated), the
shipped InteriorLaw.CrosswalkRows regenerated 1:1 from the artifact;
MassiveInteriorGate gained the independent gate-side FAQ v4 copy: 141-pair
fail-closed completeness (every enumerated (expansion,side,id) in
dimensions.json AND the law table AND resolving Banned/Open by rr reason),
enumeration-gap + side-asymmetry guard (Core 37A/37B, Hoth 21B/25B/27B/28B,
Twin 7B/10B/11B, Bespin 11A/12A, HotE 13A/14A, Lothal 2A/9A/10A must resolve
Open BY THE ENUMERATION, never by biome guess) replacing the numeric-overlap
guard (the error class is now resolved by law, not by guard), and a
documented repin lane (gate.csproj -- dumppools) that prints the golden
truth instead of hand-editing tables. Goldens re-pinned from the third
engine (never from the implementation): FilterPoolPin 78->95 missions /
167->256 Banned-among-active (523 total unchanged), Banned-mapped DP seats
481->757, CORE4 Hangar Mixed->Banned and Clearing Ambiguous->Open (the old
readings WERE the missing enumeration on the real map), override rows
Core2A/Core4A/Core6A/Core14A/Core15B/Core16A/Core2B/Empire1B/Empire8B/
Hoth2A/Hoth5A/Hoth20A/Jabba3B/Jabba4A/Jabba8B/Twin4B UNKNOWN->OPEN; the two
CORE4 Core19A D6 registrations and the D6 fail-closed law are untouched -
authored indoor Massives keep lifting the ban mission-scoped (outdoor
census cases became honest outdoor_noneed: CORE11 AT-ST, JABBA9 Rancor on
Jabba3B which the printed list does NOT name interior despite the palace
biome). Stage 3: harness fixture massive_interior.json repinned + 18 edge
vectors added (Hoth 20B/21B-gap/22B/25B, Twin 3B/4B, Bespin 12B + synthetic
13A "no row, no fabricated pin", Jabba 2A/3A/3B, HotE 12A/13A-gap/15A,
Lothal 1A/2A-gap/9A-gap/11A), 266 interior checks. Stage 4: WIKI law chapter
"The printed list is the law now (December 20)" + the legacy-delta row +
gen_whats_new. Stage 5 (live, theirs): the current campaign rides Tyrants of
Lothal - Lothal interiors flip BANNED live for the first time. Evidence:
MassiveInteriorGate ALL PASS (checks=167 fails=0), full gate ALL PASS,
harness ALL PASS (47943 checks), census idempotent (sha256 stable across two
runs), compile APP 295 rc=0. Both version lines to v1.0.9-dev.1 (P35
lockstep).


## P80 - 20.12.2026: the mission's own random draw asks the ONE usefulness gate (Thomas)

Question (Thomas): can the pre-round-1 selection of open groups notice that
a Massive cannot act on this map and take another figure instead? Rail
audit: every PURCHASE rail (strict economy, ranked popups, fallback buy via
GetFuzzyDeployable->GetStrictDeployable, persona swaps) already asked the
single P41e gate MassiveBuyUseful before booking; the STARTING groups are
authored mission content (never rewritten - that is why the D6 law exists);
ONE rail was blind: the RandomDeployment mission event
(MissionEventHandler.cs) drew open groups by pure RNG within the cost
budget, no Massive check, no interior check - a useless walker drawn on an
interior map strands (the deployment can never close, the group rots in the
pool). Law applied at that one rail: drawn candidate -> the SAME single
bridge gate -> rejected: card leaves the pool (rejectedP80 rides the draw
filter), the loop redraws; pool dry: deploy what was drawn before, stop.
No second usefulness model (the gate is THE law, per its own docstring -
the gate seam scan now pins MissionEventHandler as the third caller), no
invented replacement figures (mission pool stays untouched), Legacy
bit-identical (ActiveNow lives inside the gate). Gate: new P80 seam section
(marker order: rejection pool before the draw filter, filter before the RNG,
gate between draw and acceptance, redraw forensic with the rejection);
MassiveInteriorGate checks 167->168 ALL PASS, full TacticalAiGate ALL PASS,
harness regression ALL PASS (47943 checks unchanged - no core law moved),
compile APP 295 files errors=0 / TESTS 10 errors=0. WIKI: law paragraph
"The mission's own dice ask the same question (December 20)" inside the
Massive/interior chapter (chapter keeps its date; no new law chapter). Playtest
forensic: "[dp-massive] RandomDeployment redraw card=..." per rejected draw.
Both version lines to v1.0.9-dev.2 (P35 lockstep).

## P81 - 20.12.2026: playtest audit - printed card truth + per-row DP-anchor polarity (Thomas' playtest log + Player.log)

Three playtest complaints, two real bugs, one honest non-bug (crate credits:
every crate pays 50 - the log shows exactly ONE crate opened, 50 + 4x200
mission-end = 850, the missing crate was the missing 50; no code defect).

Card lane (commit 71cf493f). The Repulsor Tank pop-up printed 1 AP for
Konzentrierter Beschuss where the printed card carries 2: the live ability
lane (Languages/{De,En}/DeploymentGroups - the ONLY two overlays carrying
the ability, the No/Hu/Nl/Br hits are the dead ignored lane, 0 runtime
readers per the OVERWRITE law) said "{A}" - one AP icon; the 2-AP syntax
"{A} {A}" already existed in-project (Get Into Position) and each {A}
renders one icon (EnemyActivationPopup.cs). Full audit of all 69 enemy
cards (36 Imperial + 33 Mercenary) against the audited community dataset
(lvisintini/imperial-assault-data master, MIT, test suite): health, speed
and groupTraits correct on EVERY card (only the HeavyWeapon spelling
differs); 14 cost digits had drifted from the first digitization upstream
(AT-ST 11->14, DG025 8->10 Thomas ruling "gedruckte Karte ist law",
DG003/007/008/027/033/034/035/052/064 deploy + DG026/027/068/069 rcost).
Receipts: the untouched fame lane equals the official deployment cost on
ALL 69 cards - the file always carried the truth next to the drift.
Corpus-wide zero cost mismatches after the fix; the language overlay has
no cost lane (cost lives only in CardData), so no mirrors to sweep.

DP-anchor polarity (commit 6919086b). Player.log HOTH7 rounds: rounds with
zero activated stations = every dp-score "anchor=-" (all anchors dropped);
every round after a station Success = "decided=dist winner anchor=0" AT THE
COMPLETED station. Root cause: M14d assumed ONE global phase polarity
(anchor while isActive==true) - right for claimed-clue/protester missions,
INVERTED for power-station missions (authored INACTIVE, Success flips
true): anchors came alive exactly when the objective was consumed. Fix =
per-row mined polarity, never a mission special case:
tools/dp_anchor_mine.py COMPLETION-SIGNATURE law - an event completes an
objective iff its action types are a subset of {3 ModifyVariable,
15 ModifyMapEntity, 17 EndEvent} AND carry the variable change; a row
flives to liveWhen="inactive" only when completion events flip isActive
true and NEVER false. Phase-start events (deployments 6-10, section
activations 16, text/threat 1-2 - "First door open", "Reveal Tree Houses")
keep the momentary law. 23/598 rows flip across 10 missions (HOTH6/7/8,
OTHER22/29/31/33/34, EMPIRE6/14); inside HOTH7 the split is per-entity
correct (activation-completion stations flip; briefing-activated turret/PS3
keep the old reading - verified against their own Success events).
Core: DeployAnchor.LiveWhen (default "active", optional column, fail-open
parse - anything but "inactive" = legacy); single pure truth
DeploymentAnchors.AnchorLive(liveWhen,isActiveNow); the bridge filter
routes through it, props-missing through-pass unchanged. Miner idempotency
proven (two runs, table sha256 byte-identical).

QA: harness ALL PASS 47943->47956 (Canon zahlgleich; 13 new checks: 4
AnchorLive vectors + 4 parse table cases (count+when each) + shipped
EMPIRE11 liveWhen=active canon pin; anchor_live_cases OPTIONAL in the
runner per counter-proof law; fixture diff additive - minus lines = _meta
law sentence + brace only). TacticalAiGate ALL PASS rc=0; build.sh APP
rc=0 errors=0 files=295 / TESTS rc=0 files=10, warning CS on touched files
empty. WIKI: two law paragraphs under their themes ("Landing points chase
the objective that is still open", "The printed number is the number").
Both version lines to v1.0.9-dev.3 (P35 lockstep).

## P82 - 25.12.2026: Klartext-Panel v2 - every sentence names its fact (Thomas' panel playtest, six rounds)

The activation popup stopped being a debug readout and became a
one-point-per-sentence explanation. Concept CONCEPT_panel_klartext_v2.md,
implemented in the ui.json uiTacticalAI group + TacticalAIBridge
CommandLines/TargetLines/ActivationLines (all text via TF, Null-Law: an
unset key or a missing feed fact drops the sentence, never a lie).

Structure (three sections, no fourth):

- AKTIVIERUNG: head "{name} · laut Plan Platz N dieser Runde" (plan slot,
  NOT the activation count - ReactionOrder may push the real order; the
  number is labelled for what it is). The efficiency line states ONLY
  damage-per-round ("Sie bringt pro Runde am meisten Schaden ins Gefecht")
  plus proximity - NEVER cost. Activation order never reads as a cost
  claim: cost enters the round order only through the fixed +CostBias=10
  unit preference (ReactionOrder), NOT a per-unit damage/cost quotient
  (which is the ATTACK-target metric, ordTargetCost). WoundAll missions
  replace the efficiency line with the mission's wound rule ("Diese
  Mission zählt verwundete Helden - die Gesunden zuerst.").
- BEFEHL: one line, the why rides the label behind an en dash. The why
  clause is a full sentence, uppercase start, NO internal dash (internal
  seams are colons). Doctrine never contradicts the order: the goal clause
  is a bare fact ("Die Rebellen wollen ein Missionsziel erreichen."), not
  an imperative - the Jaeger+Angriff "wir blockieren sie genau dort"
  contradiction is dead. Mission-goal proximity is a BELIEF ("Helden werden
  am Missionsziel vermutet" - goal_eliminate counts RING zones hitting
  mined critical/escape zones, Last-Seen inference, not knowledge). The
  raw "Muster-Wurf: N/100", "Rang", risk and focus-score lines moved OUT of
  the popup onto the forensic debug channel ("[TacticalAI][Plan] group X:
  ... (pat|draw|dist)", "focus score ... threat ... range ... rank") -
  Thomas reads the Player.log, the panel stays clean.
- Primärziel: NO header line (the permanent panel line already names the
  target); the target section carries only its evidence sentences
  (retaliation / threat / cost / guard-zone / objective-actor / axis /
  wound rule). Rank inversion is disclosed for EVERY priority basis, not
  just retaliation, and names the WINNING RULE via ordRule* keys (chip =
  Wundregel der Mission, mark = Zielmarke, achse = Missionsachse,
  wachzone = Wachzonen-Regel, objactor = Missionsziel-Vorrang,
  economy = x2-Regel): "Drokkatta wäre gefährlicher - die Wundregel der
  Mission steht darüber." A role clause explains doctrine choice ONLY when
  the doctrine was NOT player-chosen (role_source "gewählt" = silent):
  "Als Blockierer entscheidet sie, wo die Rebellen durchkommen." /
  "Als Wache bleibt sie in ihrer Zone - wer sie betritt, wird beschossen."

Language: EN base + DE overlay 1:1 across all 11 files; the chip sentence
uses the mission's own words ("verwundete Helden", not "Chip"/"Wundmarker"
- Thomas could not decode those); "verstellen" is not German - the panel
text went through a critical DE proofread (final QA pass: casing
uniform, no double-dash seams, no steht/steht echoes, EN hero pronouns
de-gendered "their").

Explain-line option default = ON (T. 25.12.): TacticalAISettingsUnity
explain default 0 (off) -> 1 (full), persisted off stays off.

QA: mcs APP+TESTS rc=0 errors=0, TacticalAiGate ALL PASS (language_parity
759 pairs), harness ALL PASS 47994 checks. Commits (fork/main, 25.12.):
first panel v2, doctrine contradiction fix, slim+Jäger pass, rank-slot +
belief-goal + rule-names pass, final text-QA pass.
Both version lines to v1.0.10-dev.1 (P35 lockstep; the six panel commits that rode plain v1.0.9 are recorded as a deviation in the DataStore history comment).

## P83 - 25.12.2026: the AP trees shed their duplication (T. "-40%" ruling)

The activation popups' instruction block (between AKTIONSPUNKTE and
ERKLÄRUNG) was halved of duplication, rules intact, in one tranche
(fork/main 0331ea4c..9a4b64f8):

- movement rule stated once as "Bewegung (Regel): ..." at the bottom of
  each tree; both former branches reference it ("Bewegung (Regel
  unten)") - T. approved the reference pattern ("Regel unten ist
  in Ordnung, das kann man gut lesen");
- officer AP-cost sentence hoisted into the command question; elite
  preamble defines Bewegung-oder-Angriff once, answer lines became menus;
- keep-tree emergency block: emergency DEFINITION moved into the
  "Notfall?" branch (first use = first explanation), ban+position
  program live on the "Kein Notfall?" line in execution order;
- line-of-sight blocker fallback completed in the last four attack-
  bearing keys (officer aggressive x2, support x2, elite support menu) -
  no attack point forfeited outside zone doctrines;
- ordAbilitiesLane became T.'s dictated instruction, explanation cut
  ("Gedruckte Sonderfähigkeiten (wenn sinnvoll) eigenständig aktivieren
  - AI schlägt nur Bewegung und Angriff vor.");
- lengths: DE trees 37195->~24.3k chars (-35%, playtest guard tree
  1016->616 = -40%), EN -36%; AI-slop audits run over the final texts
  (upstream EN detector: score 0 Clean; DE overlay pass - one double-
  dash seam found in the tripod branch and fixed to a colon).

OfficerTextGate followed the new shape with three honest adjustments,
each commented at the pin: AP-cost asserted on the choice preamble
(not the answer line), group-leash count 3->2 (the two movement tails
became one rule - engine-law words verbatim in both carriers),
abilities pin = the instruction opening. All engine-law sentences the
gate pins (emergency conditions, leash, "nur eines von beiden, nie
beides", guard-zone definition) survived verbatim - the compression
happened AROUND them.

Nightly release law (same day, e8e412e1, see BUILD_lokal.md): the
release job deletes + recreates the nightly release and force-moves the
tag to the built commit - created_at is immutable and GitHub sorts by
it; the tag move re-points the source archives. Version lines to
v1.0.10-dev.2 (P35 lockstep; this docs hop records the tranche, the
counter last moved with the dedup commit); this docs hop carries the
version to v1.0.10-dev.3 (P35 lockstep).

P84 (T. playtest 27.12., Player.log CORE12+JABBA14): objective-actor
credit is CAUSAL or NOBODY'S. The two guess channels are gone from
WorldEventVector: the ObjectiveChange terminal fallback ("the hero who
acted LAST before the change keeps the credit") and the M10b retro
channel ("the hero who FINISHES his turn after the change did it").
The playtest fingerprint: every briefing that set the objective text
after the round-1 chips had flipped named the right-most deployed hero
(Shyla Varad, all three runs) objective worker for the WHOLE mission -
+1 Bedrohung, focus basis objactor, every guard zone targeting her
while she never touched an objective. New law: an ObjectiveChange
credits ONLY an open hero window (fixture-representable, causal), and
it CLEARS a stale strike-carrier of the old phase (P43's own reading:
the phase change ends the old phase's engagement - with the terminal
fallback deleted nothing survives the change without proof). Damage-
causal strike credits (window strike, strikePending closer, Player-25-B
shooter LastShotHero) and the window ledger anchor are untouched.
Harness: p43.terminal_credit_survives -> p84.stale_carrier_cleared_at_change
(""), p43.retro_progress_credit -> p84.windowless_change_no_actor (""),
new root vector p84.briefing_after_chips_no_actor + p84.window_change_
credits_actor + p43.window_strike_credits; 7 world_feed/hero_ledger
vectors re-recorded (aim_retro_and_explicit, m10b_actor_follows_capture,
m10b_actor_fallback_previous, p22_ambient_spawn_inert, rb_shot_is_
hypothesis, p43_strike_credit_resets_at_change, p43_pending_closer_
dies_with_phase - each delta reviewed case-by-case, all seven were the
deleted channels paying out guesses); version lines to v1.0.10-dev.4
(P35 lockstep). QA: harness ALL PASS 47997, TacticalAiGate ALL PASS,
compile APP+TESTS rc=0 errors=0.

P85 (T. ruling 27.12., same push wave - version stays v1.0.10-dev.4):
tactical deployment economy goes printed-rules-only ("Wir halten uns an
die Referenzregeln und nicht an die Cheating Regeln aus Imperial
Commander 2"). The 2D6+modifier mode roll (Calm/Reinforcement/Landing/
Onslaught bands) is the app's own layer: SagaController.DoDeployment now
opens the full-procurement Reinforcements popup directly while tactical
is on - legacy keeps the roll byte-identical (Null-Law + Mode-Gate).
Round income is fixed at +threat level (T.: "Also nur +Bedrohungsstufe"):
every popup handler drops the +1/+2 mode bonuses, the danger-mode
doubling and ALL deployment-modifier writes behind one TacticalMission-
Active gate (SagaSession.InitGameVars additionally forces the modifier
to hard 0 - the playtest menu had shown -2 left over from an Onslaught
round). The Spar-Regel horizon in TryRankProcurement projects exactly
+threat level (the old +1 landing bonus rode the deleted roll). Saving
stays legal ("Sparen ist erlaubt"); the FINAL-ROUND THREAT DUMP chain is
untouched and still spends everything ("nur in der letzten Runde soll
alles ausgegeben werden"). Imperium menu: the Aufstellungs-Modifikator
row (label + value) is hidden in tactical - a number that never moves
and never acts. This also explains the two playtest spawn findings
away: the Ansturm cost-decreases let a 7-cost Loth-cat+droid group out
of 6 threat (JABBA14 r7) and the +2/+4 mode gains armed the round-2
sentry spawn (JABBA14) - both bonus sources are gone in tactical.
Side hop (T. question 3): the SD explain line says what the fact IS,
not a riddle - DE "Nächste Aktivierung: {0} — sie stehen direkt am
Geschehen." (named-zone variant "... {1} liegt direkt am Geschehen."),
EN "Next activation: {0} — they are right at the action." across all 11
ui.json (no gate pinned the old "Nächste Reaktion"/"Next to react"
wording; the line fires when the group sits 1 zone from the threat
zone - the old text never said whose position was meant). QA: compile
UI/TMP/APP/TESTS rc=0 errors=0, harness ALL PASS 47997 (Core untouched
this hop), TacticalAiGate ALL PASS.

P86 (T. rulings 27.12., same playtest): two follow-ups. (1) ENGAGEMENT
FRESHNESS: "works at the objective" / "engaged the named figure" is a
present-tense statement - the P84 fix made the FIRST credit causal but the
credit still pinned its hero until someone else earned it (playtest: one
round-2 window = Shyla as primary target through round 8). New Core law
OverlordFocus.EngagementFresh: a credit earned in round R carries in R
(ReactionOrder's own ==vround reading) and in the NEXT imperial round (the
empire plans one step behind the table); from R+2 it is expired unless
re-earned. The bridge's candidate flag - the single point feeding the +1
Bedrohung, the focus basis and the guard targeting - now ages BOTH
channels: the feed's ObjectiveActorRound and, replacing "Strikes > 0"
(a phase-scoped count that never falls - P43 named it the pinning
channel), the last strike's StrikeRound. Harness: new hand-pinned section
engagement_fresh.json (truth table, null-law 0-never, no backwards read,
the Shyla replay r2->r3 fresh / r4..r8 not, re-earning, the round-1
edge). (2) DYNAMIC PROCUREMENT POPUP (T.: "Mache das Beschaffungspopup
dynamisch statt auf 2 Plätze limitiert"): the ranked lane's max-2 cap is
gone - what the planner ranks as worth it gets executed. That made the
legality check SEQUENTIAL for real (the old collection tested every pick
against the UNSPENT threat, harmless under the cap, overspending without
it; each pick now faces the budget its predecessors left, same arithmetic
as the bills; a card never reinforces more often than it lost figures).
Presentation: two or fewer actions keep the familiar fixed slots; more
ride the Onslaught SCROLL grid (depGrid+depPrefab - the app's existing
dynamic-row mechanic), one row per action, the landing outfit's title
law rides along, the popup's existing icon sweep cleans the rows.
version v1.0.10-dev.5 (P35 lockstep - this hop also RE-PAIRS the pair:
P84/P85 had moved the DataStore line to dev.4 while the stamp stayed
dev.3, recorded in the history comment).

## P87 - 27.12.2026: Primärzielwahl mit Angreifbarkeits-Vorfilter (T. Konzept + Rulings 27.12.)

T. Ausgangsanfrage: die Primärziel-Auswahl soll ZUERST prüfen, welche Rebellen
überhaupt angreifbar sind (Bewegungsreichweite + Angriffsreichweite inkl.
Zielgenauigkeit), und die Priorisierung Held am Missionsziel / wenigste Leben /
Vergeltung / Bedrohungslogik nur innerhalb dieses Felds anwenden. Konzept:
CONCEPT_primarmauswahl_angreifbar_v2.md (Beschlüsse B1-B9 dort, hier die
Umsetzung).

- **Vorfilter = Partition, kein Filter** (B8): Block A nachweislich angreifbar
  (Fakt-Anker in der eigenen Sektion) > B eventuell (Anker im bewiesenen
  Nachbar, Band >= 2) > C Rest; innerhalb jedes Blocks die unveränderte Kette.
  Band = gedruckter Speed + AccGate des gedruckten Angriffs-Pools (Dice-Law:
  Distanz, auf die der Pool im Schnitt noch trifft) - bandgenau, nicht
  feldgenau (Leak-Invariante: Bänder, nie Punkte). Der Popup-Pfad, der für
  S-D bewusst zone: null übergab, liest die Figuresektion jetzt aus dem
  Standort-Ledger (LastSdZones.ZoneOf); ohne Sektionsraum/Zone bleibt jede
  Zeile bei -1 = Partition inert = Alle Altdaten bit-identisch (Null-Law).
- **Vergeltung wird Zuschlag** (B2/B5): Slots 1b/1d verlassen die Spitze ab
  rung 4 (ORD-Schiene, B9 - REF S1-S3 bleibt bit-genau die alte Kette,
  Harness-Pin p87_gesetz_gated_rung_klein_4); Fakt-Schütze +10, Masken-Verdacht
  +5 auf der Ökonomie-Stufe. Die R1-Ausnahme der AKTIVIERUNGSREIHENFOLGE
  (ReactionOrder) bleibt auf allen Stufen, wie sie ist.
- **Ballung** (B3/B4/B6/B7): Runden-Akkumulator _focusAttacksThisRound über die
  EIGENEN Block-A-Entscheidungen (Zählregel B6: nur das genannte Endziel mit
  Reach 0 zählt; Bewegungsziel/OBJEKT-Zeile/Fokuszonen-Ueberschreitung zählen
  nicht), +5 je Angriff, UNGEDECKELT, Reset bei Rundenwechsel und je Held beim
  Wund-Flip (B4: Nachschießen auf Verwundete bringt keinen Zuschlag mehr -
  Reset, nicht Lese-Maske: ein Geheilter sammelt erst mit neuen Angriffen
  wieder). Ehrliche Grenze v1: Session-Zustand (Neustart mitten in der Runde
  startet bei null; Welt-Fakten überleben, eigene Entscheidungen nicht).
- **"Wenigste Leben" = Wund-Mark** (B1): die App sieht keine Helden-HP; das
  Wundzähler-Gesetz (gesund-zuerst bei 'alle Helden verwunden') bleibt in
  diesen Missionen Vorrang (Kette 0d unverändert).
- **Offenlegung**: neue Grundzeilen auf der Fokus-Zeile in 11 Sprachen
  (ordFocusAngreifbar / ordFocusEventuell / ordFocusBallung) - nur Tafelfakten
  (Reichweiten-Rechnung der eigenen Karte, eigene Zielwahl, public
  Reaktions-Signal via ordFocusReaktion wie bisher). AsDict-Keys reach/ballung
  reiten nur, wo aktiv (record discipline).
- **Vektoren**: 6 neue Pins in overlord_focus.json (Block A vor Objekt-Träger,
  Gate rung<4, eventuell vor Rest, gemischt-inert, Ballung +5-Flip 5/3+5=20/3,
  Vergeltungs-Zuschlag 5/3+10=35/3), expect --record-published und
  handverifiziert. Bestand: alle 44 Altfälle zahlgleich. Harness 48036 checks
  ALL PASS, Gate ALL PASS, build APP 295/TESTS 10 rc=0.
- **dev.2 (27.12., T.-Direktive)**: Ballungs-Gewicht +5 → **+12** pro
  Angriff („Der bonus für Feuerballung soll von +5 auf +12 geändert werden").
  Nur das Gewicht, die Struktur bleibt (B7 ungedeckelt, B4-Resets, B6-Zählregel
  unberührt; Vergeltung +10/+5 unverändert). Pin p87_ballung_hebt_wundpaar
  erwartet seither 5/3+12=41/3 (Spitzenplatz unverändert, Zahl neu); alle
  übrigen Pins ballung-frei und damit zahlgleich.
## P88 - 28.12.2026: Zielwert = Verwundbarkeit x (Bedrohung + Zuschläge) (T. Entscheide 27./28.12.)

Ausgang: T.'s Frage, wie Maximalleben und Verteidigerwürfel in die
Bedrohungswertung fließen - ein weiches Ziel soll das bevorzugte Primärziel
sein. Konzept: CONCEPT_zielwert_leben_verteidigung_v2.md (Beschlüsse B1-B3
dort, hier die Umsetzung).

- **Verwundet kehrt um** (B1): der alte Fertig-machen-Chip x2 gestrichen;
  ein Verwundeter zählt beim Zielwert nur noch ein Drittel (W = 1/3,
  Umkehr der alten Regel; dev.5
  28.12.: der erste Schritt auf 1/2 ließ einen doppelt beschossenen
  Verwundeten trotzdem vorn, der Rückzug greift jetzt tiefer). Gilt
  pauschal in allen vier Posturen (seit P89, 28.12.; zuerst nur
  eliminate/attrition, dort auch im woundAll-Rennen - der alte x2 hatte
  dort keine Ausnahme, der neue W auch nicht).
- **Verwundbarkeit** (B2): F = Anker / Z mit Z = gedruckter Lebenswert
  (Heldenbogen-Wert + Lebens-Boni/-Abweichungen aus Ausrüstung und Belohnungen
  - die P44-Delta-Summe, unverändert wiederverwendet) + Block-Erwartungswert
  des gedruckten Verteidiger-Pools. Würfelsyntax wie beim Angriffs-EV, nur
  spiegelverkehrt (schwarz K = 4/3, weiß W = 1). Der Pool ändert sich NIE
  durch eine Wunde - weiße Würfel sind Identität, kein Wundmarker (T.-Ruf
  28.12., und alle 21 gedruckten Karten tragen beidseitig dasselbe Bild);
  unlesbare Druckzeichen wie der Gedankenstrich bei Onar =
  keine Verteidigung = inert). Kartenlose Zeilen (Sim-Reihen, NPC-Proxies)
  haben keinen gedruckten Lebenswert - dort bleibt das Gesetz inert
  (fail-closed statt erfundener Basis; die Sim-Gesundheit lebt auf einer
  anderen Skala und würde über einen gemeinsamen Anker Äpfel mit Birnen
  vergleichen).
- **Anker 40/3, nicht 6** (Korrektur an Konzept §2, vor Umsetzung
  aufgefallen): die gedruckten Lebenswerte liegen auf der 10..14er-Skala,
  nicht bei 6 - die Konzept-Ableitung traf die echten Daten nicht. Der Anker
  ist jetzt der Mediane Z über die 21 Helden des Grundrosters (Spanne 11 bei
  den weißen 10er-Helden bis 20 bei Onar Koma; Modus-Cluster 12 mit
  Schwarz-Pool, Z = 40/3, hält die Medianhälfte). Zweck wie gehabt: ein
  Durchschnittheld bleibt bei F ~ 1, weiche Ziele steigen (Jyn/Loku/Mak ~
  1,21), Panzer sinken (Onar 2/3). Fester Anker wie die M16-Anker, Wandern
  nur per T.-Ruling und Vektoren.
- **P44-Faktor raus aus der Bedrohung** (M20-Doppelzählungs-Lektion): der
  Faktor H/(H+delta) hat den Lebensbonus ein erstes Mal bepreist, ab jetzt
  bepreist ihn nur noch Z. HealthKillFactor lebt nur als Schadensterm des
  Wund-Chips weiter (M22/M24-Ketten-Gesetz, keine Ranking-Rechnung, bleibt
  unberührt). personal_rewards-Harness neu bemessen: Bedrohung-Zeilen müssen
  mit und ohne Lebens-Delta bit-identisch sein; der Faktor-API-Wert bleibt
  als Chip-Preis gepinnt.
- **Zuschläge in die Klammer** (B3): Vergeltung (+3/2 Fakt / +3/4 Maske) und
  Feuerballung (+1 je Angriff dieser Runde) werden nicht
  mehr nach x2 bzw. xF addiert, sondern innen - Härte und Wundfaktor wirken
  damit auch auf sie. Zielwert = W x F x (B + Zuschläge); die P87-Zuschläge
  wandern von Kopf-Slots in die Ökonomie (P87), diese Tranche verschiebt sie
  in die Klammer.
- **Vektoren**: 24 Felder in 16 Goldvektoren aus dem --record-Lauf neu
  gepinnt, jede geänderte Zeile unabhängig handnachgerechnet
  (Zielwert = W x F x (B + Alt-Zuschlag)); zwei p44-Chip-Fälle tragen die
  Correction, dass ihr threat-Feld den alten P44-Faktor eingebacken trug und
  ihn ehrlich verliert (Shyla 12/7 -> 2, Onar 10/27 -> 1/3). In allen
  21 Fallordnungen: null Rangwechsel - die neue Regel ändert in den
  Altsituationen Zahlen, nicht Sieger. Der erste Pin, der das neue Gesetz
  als Siegerwechsel kodiert hält: m11b_equal_threat_investment_tie - Murne mit
  Laminate-Rüstung (+3 Leben) rutscht bei gleicher Bedrohung hinter den
  ungerüsteten Fenn (52/147 < 14/15).
- **Nachtrag (dev.4, T.-Verifikation 28.12.)**: zwei Funde aus T.'s
  Gegenprüfung. (1) Der Verteidiger-Pool ändert sich NIE durch eine Wunde
  („Ein Held tauscht im Wundzustand keine Verteidigerwürfel, und sein
  Maximalleben bleibt gleich") — die Daten geben ihm recht: alle 21 Karten
  tragen beidseitig dasselbe Bild. Der Wundseite-Zweig in der
  Verwundbarkeit war ein toter Pfad und ist entfernt; weiße Würfel sind
  Identität, kein Wundmarker. (2) Der alte Finisher-Rest in Schlüssel 4
  (Gesundheits-Gleichstand kartenloser Reihen ohne Profil) lief noch mit
  „verwundet zuerst" — gekippt auf gesund zuerst, konsistent mit B1; live
  unerreichbar (jede Live-Zeile trägt eine Karte), der Pin
  deny_proxy_fallback sortiert sich entsprechend um (Han, Fenn, verwundeter
  Gaarkhan zuletzt) — die Proxy-Verweigerung selbst (Karten-Zeilen führen)
  bleibt unangetastet. Harness und Gates nach beide Änderungen ALL PASS.
- **Wund-Faktor tiefer** (dev.5, T.-Direktive 28.12.): 1/2 → **1/3**.
  Begründung aus T.'s Gegenprobe: bei 1/2 blieb ein doppelt beschossener
  Verwundeter (Ballung +24 in der Klammer) trotzdem deutlich vorn — das
  Rückzugssignal muss gegen die Zuschläge bestehen können. Sieben
  Zielwert-Felder der Goldvektoren skalieren exakt ×⅔; der Vergeltungs-Pin
  p87_vergeltung_zuschlag_rang_vier kippt in der Reihenfolge: der
  verwundete Gaarkhan mit Vergeltungs-Zuschlag fällt hinter den gesunden
  Han Solo — genau die neue Doktrinwirkung. Harness und Gates ALL PASS.
- **Zuschläge auf Klammer-Skala** (dev.6, T.-Beschluss Variante A
  28.12.): Vergeltung +10/+5 → **+2 Fakt / +1 Maske**, Feuerballung +12 →
  **+1 je Angriff**. Begründung: Die Bedrohung in der Klammer liegt typisch
  bei 0,5..3 Schaden pro Runde; die alten Gewichte waren ihr 4- bis
  10-Faches und konnten jede Drohung, Wunde und Härte übertönen — selbst
  mit W = 1/3 blieb ein doppelt beschossener Verwundeter vorn. Neu: die
  Vergeltung verdoppelt einen typischen Wert, ein Ballungs-Angriff zieht
  sichtbar nach, nichts davon hebelt den Rückzug aus. Pins
  p87_ballung_hebt_wundpaar und p87_vergeltung_zuschlag_rang_vier
  nachgerechnet und neu gepinnt (Handrechnung: 110/207 und 170/207,
  deckungsgleich); beide Fall-Kommentare dokumentieren die gekehrte
  Wirkung. Harness und Gates ALL PASS.
- **Vergeltung weiter herunter** (dev.7, T.-Direktive 28.12.: „die
  Vergeltung ist mir noch zu hoch"): Fakt +2 → **+3/2**, Maske +1 →
  **+3/4** (exakte Brüche, Ballung bleibt +1). Einziger Pin-Effekt:
  p87_vergeltung_zuschlag_rang_vier — der verwundete Fakt-Schütze
  Gaarkhan trägt jetzt (5/6+3/2) × 1/3 × 20/23 = 140/207 (Handrechnung
  deckungsgleich, Reihenfolge unverändert). Harness und Gates ALL PASS.
- **Volle Umstellung ohne Tempo** (P89, T.-Entscheid 28.12.: Beispielläufe
  Sichern/Hinhalten gegen die Zielwert-Kette gerechnet, dann „Mache bitte
  die volle Umstellung ohne Tempo"): Sichern und Hinhalten verlassen das
  M16-Prozentgesetz. Alle vier Posturen teilen jetzt EINE Ökonomie:
  Rang = W × F × (B + Zuschläge), B = gedruckter Schadigungs-EV (Karten-,
  Kurven- und Basis-Zeilen gleich). W und F gelten überall (D5-Renn-Only-
  Tor gefallen), die Vergeltungs-/Ballungszuschläge reiten erstmals auch
  bei Sichern/Hinhalten auf ihrer kalibrierten Skala (auf der alten
  Prozent-Skala 34..100 waren +3/2/+3/4 faktisch unsichtbar - der
  innenliegende Widerspruch, den die Umstellung heilt). Tempo ist
  bewusst kein Wertterm mehr: Die Läufergeschichte tragen Gesterns Slots
  (Missionsziel-Akteur, Achse, Wachzone, Reichweiten-Partition); die
  Ökonomie kennt nur Schaden, Härte, Wunde, Zuschläge.
  Umsetzung: `Threat`/`ThreatBase`/`ThreatBasis` ein EV-Pfad für alle
  Posturen; `RunnerThreat`/`MobilityTier` nur noch Gesetz-Geschichte
  (Alte-Zeit-Vektoren, kein Pfad ruft sie); Läufer-Operand-Keys
  (threat_band/threat_damage/best_pool ...) lesen überall inert, das
  Popup zeigt die Klammerrechnung. Neu gepinnt: 18 Fälle overlord_focus +
  1 Vektor axis.json (`basis_runner_postur_temppo` →
  `basis_runner_postur_single_law`); jede geänderte Zeile handverifiziert
  gegen die echte Karten-Härte-Tabelle (31 Zeilen W×F×(B+Zuschlag)
  deckungsgleich; m11d: Druck 8 in der Klammer (47/12+8)×40/39=110/9;
  m15: Biv mit Item315 +3 Leben → Z=52/3 → F=10/13 → 35/39). In allen
  Fall-Ordnungen ohne Härtungs- oder Wund-Asymmetrie bleibt die Sieger-
  reihenfolge erhalten. Harness 48036 Checks ALL PASS, Gate ALL PASS.
- **Erklärtext auf den Zielwert** (P89b, T.-Frage 28.12. „In dem Erklärtext
  steht nun auch der neue Rankingwert?“): Nein stand er nicht — das Popup
  zeigte nur die Grundbedrohung. Jetzt Erstzahl des Panels = Zielwert
  (ordRankTotal), dazu neu die Verwundbarkeits-Klausel (ordRankHardness,
  nur bei F != 1); Grundbedrohungs-Zeile sagt nun „Grundlage des
  Zielwerts“. Nebenfund beim Prüfen: drei Gesetz-Texte aus der P88-Aera
  waren unübersetzt geblieben und behaupteten noch das alte x2 —
  focusWounded („fertig machen zählt doppelt“), ordFocusBasisEconomy
  („Verwundeten fertig machen (x2)“) und ordRuleEconomy („die x2-Regel für
  fertige Wunden“); alle drei auf die Drittel-Regel gezogen. Der
  Läufer-Rechenzweig (ordThreatCalcRunner, 60/40-Prozent-Text) ist samt
  Key aus allen 11 Sprachstores entfernt. Harness 48036 ALL PASS, alle
  Gates ALL PASS.
- P90+P91 dev.10 28.12.: Missions-Mod-Gate und Wachzonen-Vollflächen-Null-Law
  (T.-Direktive 28.12., Playtest 'Weisses Rauschen'/HOTH9-Log 28.12.).
  P90 — das Missionsbriefing dieser Mission deployt ihre drei
  Slicer-Offiziere (DG004/DG005/DG006) mit der authored Modifier-Zeile
  "+1 {F}" (showMod=true) — Altdaten-Erbe der cheat-getriebenen
  Legacy-Engine; die gedruckten Missionsregeln (hoth9rules.txt) kennen nur
  Bewegungs- und BEFEHL-Zeilen, kein +1. Neues Sichtbarkeits-Gesetz
  DeploymentGroupOverride.ShowModVisible(): in Tactical-Missionen bleibt die
  Modifier-Box an allen vier Anzeigestellen aus (Gruppenkarte SagaDGPrefab,
  Aktivierungspopup EnemyActivationPopup, Kartenansicht DynamicCardPrefab,
  Würfel-Panel DiceRoller) — dieselbe P85-Familie ("Referenzregeln, nicht
  Cheating-Regeln aus Imperial Commander 2"). Legacy-Missionen zeigen die
  Zeile bit-identisch weiter; die Missionsdaten selbst werden nie angefasst,
  Namens-Overrides bleiben live. Das Aktivierungspopup loggt jeden
  Unterdrückungsfall ("mission modifier suppressed (Tactical fairness
  law)") für die Playtest-Forensik. Nebenbefund aus dem Log: die 21
  "RE-USING PREVIOUS ACTIVATION DATA::bonus"-Zeilen sind kein Beleg für
  sichtbare Boni — sie feuern auch für gespeicherte leere Boni, und alle 39
  Offizier-Aktivierungen waren TACTICAL (Bonus dort per Gesetz leer).
  P91 — Wachzonen-Vollflächen-Null-Law (SectionConsumers.WachzoneDecisions,
  deckt über die Delegations-Anrufe auch WachzoneHeroFor/Fokus-Detail-Lane):
  deckt die kritische Sektionssammlung JEDE Sektion des Graphen ab, ist
  "Held in der Objektsektion" eine Aussage über nichts — auf der
  Ein-Sektionen-Map von HOTH9 qualifiziert sich jeder Held von der Saat
  an, die HELD-Regel kann nie lösen (keine andere Sektion als Anker), und
  die wachenden Gruppen queueen auf einen Ort, den niemand verlassen kann
  (Playtest: Flag "Jyn Odan am Missionsobjekt" ab Runde 1, Wechsel auf
  Verena erst über die Bedrohung-Reihenfolge 17/60 — rein rechnerisch, null
  Terminalbezug). Der Schlüssel bleibt AUS: Wachgruppen würfeln ihr normales
  Muster; Reaktions- und Weck-Schlüssel unberührt. Mehrsektions-Boards:
  Prädikat greift nicht, alle gepinnten Wachzonen-Kanons bit-identisch
  (der neue Harness-Fall sd_wachzone_fullcover fährt das
  held-Szenario mit Vollflächen-critical und pinnt watch/Rank-Key beide
  "-", Gesetze law.wz_fullcover_watch_off/law.wz_fullcover_rankkey_off).
  Dazu ehrlicher Text: Core-Reason und die Popup-Zeilen sagen jetzt
  "im Bereich des Missionsobjekts" statt "am Missionsobjekt"
  (ordFocusWachzone/ordFocusBasisWachzone in allen 11 Sprachstores,
  DE echt, die 9 Platzhalter-Stores synchron auf die neue EN-Kopie);
  Bridge-Forensik |wzFullCover=1 auf der SD-ZONES-Zeile. Runde-6-Befund
  aus demselben Log, kein Fix: Runde 5 hielt mit Absicht (Spar-Regel —
  billige Käufe lassen weniger als die nächste Kaufstufe und die große
  Karte ist mit +3 Horizont erreichbar), die 4 Bedrohung trugen in Runde 6
  zum HK-Kauf (8/10), die vermeintlich "9 trotz nichts gespawnt" waren
  10→2 nach Kauf mit deployedem HK am Aufstellungspunkt; gesparte Zeilen
  stehen per Design unter der Hold-Zeile und erscheinen im Dump nicht.
- Harness 48043 Checks ALL PASS (7 Checks neu: sd_wachzone_fullcover),
  Vollkompil APP 295/TESTS 10 rc=0.
## P92 - 28.12.2026: Wachzonen-Polaritätsgesetz - die Missionsanweisung entscheidet, wer am Objekt arbeitet (T.-Direktive 28.12.)

Gegenlesung zu P91 vom selben Tag, aus T.'s Gegenfrage: "Warum wurde denn
überhaupt so oft die Doktrin Wachzone verwendet, wo doch das Imperium
angreifen musste?" und seiner Richtungsweisung: "Die Rebellen haben gar
keine Missionsziele, an denen sie arbeiten, sie verteidigen nur. Das
Imperium muss an den Missionszielen arbeiten. Damit ist es auch egal, dass
die gesamte Karte eine Sektion ist." Die Sektionszahl war der falsche
Hebel - P91's Vollflächen-Null-Law wird im selben Hop zurückgebaut
(Textkorrekturen "im Bereich des Missionsobjekts" und die Core-Reason
bleiben; Chronik-Eintrag dev.10 steht als Geschichte).

Das Gesetz (WorldEventVector.WachzonePolarity(objective,
objectiveForEmpire), reine Core, kein Unity): die GEDRUCKTE Missionsanweisung
im Objective-Kanal + ihre Perspektive entscheiden, wer am Objekt arbeitet.
Perspektive ist M23-Gesetz: alle Kampagnen außer Empire drucken die
REBELLISCHE Aufgabenliste - das Imperium ist der Gegner dessen, was die
Zeile befiehlt; im Empire-Szenario ist sie der imperiale Auftrag.
- protect-Verb ("defend/protect/guard/hold/escort", DE-Stämme
  "verteidig/schützt/schuetzt/halte/eskortier"): benennt die verteidigende
  Seite. Rebellen-Auftrag "Verteidigt die Sicherheitskonsolen" (HOTH9,
  wörtliche Feedzeile aus dem Playtest-Log) => die Rebellen verteidigen =>
  das Imperium stürmt => "jagt". Imperial-Auftrag protect => "schuetzt".
- work-Verb (activate/recover/steal/deliver/escape/reach/flee/evacuate/
  repair + Zerstör-/Claim-Familie + DE-Stämme): benennt die arbeitende
  Seite - Rebellen-Arbeit => "schuetzt" (Wachzone ist im Sinn),
  Imperial-Arbeit => "jagt".
- protect schlägt work bei gemischten Zeilen (deterministisch, gepinnt).
- Nichts ableitbar => "neutral": Null-Law, die Wachzone-Lane verhält sich
  wie heute (T.'s Fallback-Entscheid 28.12.).
Eigene Vokabelliste - die geteilten DerivePosture-Keywörter bleiben
unberührt (Ökonomie-Lane "Terminal auf dem Brett => defend" ist T.'s
Beschluss eine separate Karte). DE-Stämme sind hier Gesetz, nicht
Nachtrag: der Playtest-Feed trug die Zielzeile lokalisiert
("Verteidigt die Sicherheitskonsolen") - ein EN-only-Gesetz wäre auf
einem deutschen Spielschirm stumm geblieben.

Verdrahtung (Bridge, ein Gate): "jagt" => LastWachzoneSections=null.
Wachzonen-Schlüssel (WachzoneDecisions), WachzoneHeroFor, das
PostureClamp-Ankerbein und die Fokuszone lesen jetzt die gegatete Menge
und schweigen; Planzonen, Zielzonen, Reaktions-Schiene und Op-Zonen
lesen weiter die volle kritische Menge - eine angreifende Mission
rückt weiter auf ihr Objekt vor (Vorrücken ist die gewünschte Wirkung,
T.: "Vorrücken wäre doch sinnvoll gewesen"). Das 3c-Bein des Clamps
(brandfrischer Einbruch in dieser Runde) bleibt an: Live-Ereignis, keine
Objekt-Deutung. Bridge-Forensik: |wzPolaritaet=<wert> auf der
SD-ZONES-Zeile ersetzt |wzFullCover=1.

Wirkung im Playtest-Board (HOTH9 "Weißes Rauschen", Log 28.12.): Feed-
Zeile objective="Verteidigt die Sicherheitskonsolen...", Kampagnencode
Hoth => jagt => 59 "basis=wachzone"-Reihungen und die Dauer-
Wachzonendoktrin der Wachen sind weg; die Terminals bleiben Plan- und
Zielzonen-Anker, die Einheiten rücken auf sie vor. Die gepinnte
Wachzone-Kanon-Literatur (sd_wachzone_held und Geschwister, mehr-
sektige Szenarien mit Imperial-Schutzlage) bleibt bit-identisch - das
Gate greift nur bei abgeleiteter Jagd-Polarität.

Pins: Fixture sd_wachzone_fullcover => sd_wachzone_objektangriff (leere
kritische Menge, Readout bitgleich OFF - Verhalten identisch, Begründung
und Hebel ausgetauscht); 10 Checks law.wzpolar_* (Anker: die wörtliche
HOTH9-Feedzeile; dazu EN/DE, Perspektiven, both-verbs, leer/null/
unbekannt => neutral). Harness 48053 Checks ALL PASS, Vollkompil
APP 295/TESTS 10 rc=0, alle Gates ALL PASS.

version v1.0.11-dev.11 (P35 lockstep - RELEASE AKT 27.12. v1.0.10 liegt unter
diesem Hop; DataStore-Zeile und Build-Stamp paarweise gesetzt).

## P93 - 28.12.2026: Polaritätsgesetz führt jetzt auch die Ökonomie-Lane (T.-Vorschlag 28.12., Playtest "Weißes Rauschen" Runde 2)

Der Playtest kaufte rundenlang Verteidiger-Figuren, obwohl HOTH9 dem Imperium
einen Sturmangriff aufgibt. Die Wachzonen-Lane war seit P92 geheilt; die
Ökonomie-Lane las weiter die Roh-Vokabel. Die Kette war doppelt falsch:

* Der EN-Auftragstext ("Defend the supply outpost") traf die
  ProtectKeywords-Vokabelliste in DerivePosture => posture=protect =>
  BudgetPlanner "defend (halten) => Verstaerkungs-/Groessenprioritaet" -
  die stürmende Seite plante wie eine Besatzung.
* Der lokalisierte DE-Feed ("Verteidigt die Sicherheitskonsolen") traf die
  EN-only-Listen garnicht und fiel aufs Uhr-Gesetz => stall => defend =>
  dieselbe Fehlkalkulation.

Fix (T.: "Kann er seine Rolle nicht einfach aus der Rollenzuweisung
auslesen?"): exactly that - EINE Wahrheit (Konzept Sec.3). In DerivePosture
führt jetzt dieselbe gedruckte Anweisung die Kette, die seit P92 die
Wachzonen-Lane führt: WachzonePolarity(objective, objectiveForEmpire) ==
"jagt" => return "eliminate" - VOR der Vokabel- und der Uhr-Kette, nach dem
Achsen-Gesetz (die Gewinn-Verdrahtung bleibt oberstes Gesetz). Die
Polaritäts-Listen tragen EN+DE-Stämme (P92-Gesetz), damit füttern beide
Feed-Lesungen dieselbe Rolle. "schuetzt"/"neutral" => exakt die alte Kette
(Null-Law). Die geteilten DerivePosture-Vokabellisten selbst bleiben
unangetastet; DE-Lücken in der stall-Kette sind folgenlos, weil Bridge
protect UND stall auf defend mappt - dieselbe Kauf-Law.

Wirkung: jagt-Missionen (Rebellen-Auftrag mit protect-Verb wie
"Verteidigt die Konsolen", Imperial-Auftrag mit work-Verb) rechnen in
Doktrin, Beschaffung und Klartext jetzt hunt: purchase-Kandidaten führen,
Rückkauf tritt hinter die Käufe zurück. Der Doctrine-Layer liest view.Posture
(Doctrine.cs:344) - ein Fix, alle Konsumenten.

Kanondebatte, ehrlich ausgefochten:
* 34 Canon-Zeilen in 4 Fixtures bewegen sich (world_feed 9, section_feed 1,
  section_space 19, section_trust 5). Diff-Beweis: Delta ist exakt das
  posture-Token (protect=>eliminate), Hash blieb unangetastet (history
  hasht die Event-Sequenz, nicht die Posture), 45 Minus-Zeilen = 32 canon +
  8 posture + 2 hash + 1 name, sonst nichts.
* Zwei Cases pinnten M8/F5 "protect schlägt die Uhr" - das Gesetz lebt auf
  der Imperial-Seite weiter, also tragen genau diese zwei Vektoren jetzt
  objectiveForEmpire=1 und pinnen die alte Law unverändert auf der Seite,
  wo sie gilt. Ihre history-Hashes-move legitimerweise (Payload-Zeile neu).
* protect_mission => polarity_rebel_defend_to_hunt umbenannt (Name war nach
  dem Flip irreführend; canon-Token mitgezogen).
* Zwei neue Anker: polarity_hoth9_de_line (wörtliche Playtest-Feedzeile,
  => eliminate) und polarity_imperial_defend_stays (derselbe Auftragstext
  unter Imperial-Perspektive => protect - Spiegelgesetz, nebeneinander
  gepinnt).
* WorldFeedGate: posture.defend => posture.rebel_defend_flips_to_hunt
  (eliminate), + posture.hoth9_de_line_hunts, + posture.defend_imperial_side,
  hold_beats_clock auf die Imperial-Seite gezogen. 4 neue Gate-Zeilen.
* Zweit-Engine m23_posture_verify.py trägt die Polaritäts-Vorordnung
  wortgleich (objective-only, EN+DE-Stämme): rows=45 fails=0.

Harness 48073 Checks ALL PASS (+20: zwei neue Vektoren), Vollkompil
APP 295/TESTS 10 rc=0, alle Gates ALL PASS.

version v1.0.11-dev.12 (P35 lockstep - RELEASE AKT 27.12. v1.0.10 liegt unter
diesem Hop; DataStore-Zeile und Build-Stamp paarweise gesetzt).


## P94 - 29.12.2026: Schichten-Polarität - die gedruckten Missionsregeln sagen, wer arbeitet (T.-Idee + Rulings 29.12.)

Ausgangslage (T.-Einwand gegen die Playtest-Ableitung): statt die Rollenableitung
aus Spiel-Regeldateien zu erbetteln (hoth9rules.txt - abgelehnt, das stammt aus
Imperial Commander 2 selbst), trägt jede Mission ihre Arbeitsteilung schon in sich:
Ihre **gedruckten Briefing-Sätze** - genau die Text-Boxen, die der Tisch laut
vorliest - nennen Seite und Objekt ("The Rebels lose when the captive is defeated",
"Imperial figures can attack civilians"). Wer am Objekt arbeitet, ist Public
Briefing Material, dieselbe Klasse wie die Achsen-Events (P33-H4b).

**Gesetz (WorldEventVector, drei Schichten, attack-priority über alle):**
1. `WinClauseWorker(missionRules)` - liest NUR Sätze mit Gewinn-/Verlustwort
   (Mechanik-Prosa ist Tabu: die 138er-Sweep fing sonst Einheiten-Statzeilen wie
   "x-8 droids ... attack" als Scheinarbeiter). Ankerseite S gewonnen + Objekt
   geändert => S arbeitet; S verloren + Objekt geändert => die Gegenseite
   arbeitet. Imperium-Akteur + Arbeitsverb + Objekt im Satz => das Imperium
   arbeitet (Pattern B). Combat-Grenzen: Änderung an imperiumseigenen Körpern
   ist Kampf, nicht Objektarbeit; defeat-Wörter zählen nur an Gefangenen- und
   Flüchtlingskörpern in Imperium-gewinnt-/Rebellen-verlieren-Sätzen (HOTH2-
   Klasse: das Imperium jagt das fliehende Objekt). change-Wort-Fenster = 6
   Tokens, nur berechtigte change-Wörter verankern das Fenster (Jabba-11-Satz:
   "...kallenn is defeated and both power cells are destroyed" - das Fenster
   gehört "destroyed", nicht dem rausgefilterten "defeated"; der Zwilling hatte
   hier zuerst falsch, die C#-Fassung ist Gesetz).
   1b. `ObjectiveActorWorker(objective)` - nur wenn Schicht 1 schwieg: die
   Objektzeile selbst nennt das Imperium als Arbeiter ("Stop the Empire from
   binding...", "Lose less than 5 supply caches") => jagt. Halt: ein
   Imperium-Noun direkt hinter Kampfverb ("Defeat Imperial figures") ist das
   KampfZIEL, nicht der Arbeiter (CORE26-Fehllesung, gemessen).
   B2. **Ability-Worker-Pass** (T.-Ruling Empire 13: "Da sollen die Rebellen
   die Bürger beschützen und das Imperium jagt die Bürger"): kein
   Gewinn-/Verlustsatz über das Objekt, aber die gedruckte Fähigkeitszeile
   "imperial figures can attack civilians" nennt die Rolle. Gesetz:
   Imperium-Akteur + LEBENDES Missionsobjekt (Zivilisten, Flüchtlinge,
   Gefangene, Informanten, Helden; Türen und Objekte mit Defense-Werten sind
   Prosa - Hoth 13 "can attack the door" bleibt stumm) + explizite
   Angriffsfähigkeit ('can' direkt vor attack/kill-Verb, oder Modal +
   Attack-Verb im selben Satz) + keine Negation => jagt. Gemessen: 3 Korpus-
   treffer (Empire 13, Core 14, Other 11), alle drei GT=jagt, null Schaden
   auf den 87 schuetzt-Zeilen.
2. `WachzonePolarity` - das P92-Wortgesetz, Arbeits- und Schutz-Vokabular um
   die gemessenen Lücken verbreitert (investigate/interrogate/locate/rescue/
   find/release/open/secure + DE-Stämme; keep/stay auf der Schutzseite).
3. Stumm (keine Regeltexte, keine lesbare Vokabel) => "neutral" = Kanon
   (Null-Law - ohne missionRules-Feld im Feed verhält sich alles exakt wie
   vor P94, replay-pflichtig: der Resync-Log trägt missionRules).

**Wire (Unity):** `WorldEventsUnity.CollectMissionRules()` sammelt zur Laufzeit
jede ShowTextBox.theText (globalEvents + mapSections + eventGroups über
GetEventFromGUID, dedupliziert) und legt sie als `missionRules` ins
MissionStart-Payload (und in den Resync-Re-log - kein Amnesie-Fenster nach
Save/Load). `DerivePosture` bekam den optionalen `missionRules`-Parameter;
Wachzone-Lane (Bridge) und Ökonomie-Lane lesen dieselbe
`WachzonePolarityLayered` - EINE Wahrheit (P93-Gesetz bleibt).

**QA (Zweit-Engine p94_layer1.py, 138 Missionen, 120 mit Regeltext):**
Vokabel-Parität C#-Arrays gegen Zwilling maschinell gedifft: EXAKT.
Entscheidungs-Parität über alle 138: 138/138. Simulierter Missionsverlauf
(138 Start-Phasen + 37 Spät-Phasen = 175 geloggte Entscheidungen): jagt=>
eliminate in allen 175, null Verletzung; Doktrin-Ketten (objektbedroher/
timer_bediener/Jagdkette) 100 % posture-konsistent. GT-Tabelle: **jagt 29/29**
erreicht (das alte Wortgesetz allein: 17/29), **0** von 87 schuetzt-Missionen
falsch auf jagt gedreht. Empire 13 hält als einzige Zeile, in der GT und
Missionstext-Logik auseinanderlaufen, seit T.s Ruling jagt-Linie (B2-Pass) -
gepinnt durch die Fähigkeitszeile. Die 7 Postur-Phasenwechsel im Verlauf sind
inhaltlich geprüft (Fluchtphasen => stall, "Defend the main computer" =>
jagt/eliminate). Hoth 9 (Playtest-Auslöser): "Defend the security consoles"
=> jagt => eliminate mit Jagdkette, kein objektbedroher mehr.

**Canon:** ein einziger disclosed Flip - `m23_empire_verbless_clock_stays_stall`
=> `m23_empire_workverb_clock_storms` (stall => eliminate): die Prämisse
"verbless" existiert nicht mehr, seit "Interrogate" ein lesbares Arbeitsverb
ist. Re-base über record-Zweitmaschine + m26_merge_drift (Byte-Stil-Beweis),
Diff = 3 Zeilen, alle anderen 448 world_feed-Vektoren bit-identisch.
Harness 48073 Checks ALL PASS, TacticalAiGate ALL PASS, Vollkompil
APP 295/TESTS 10 rc=0.


## P94b - 29.12.2026: Regelpayload liest hart das englische Original (T.-Ruling 29.12., "hart englisch parsen")

Frage hinter der Frage: warum trugen die P94-Regel-Vokabulare überhaupt
DE-Stämme? Antwort des Spiels: `TranslationController` überschreibt
ShowTextBox.theText IN-PLACE mit der Sprachversion des Players - ohne
sourceText-Slot am Modell wäre das englische Original danach weg, und das
Regelgesetz müsste für elf Stores elf Vokabulare pflegen (aussichtslos; die
DE-Stämme waren nur die zwei bereits gemessenen Sprachen).

Gesetz (derselbe Chokepoint wie die P34-A1 sourceText-Gesetze für Entity- und
Button-Texte): die G7-Injektion zeichnet VOR dem Überschreiben das englische
Original in die GUID-Ledger `TranslationController.EnglishTextBoxTexts`
(erste Injektion gewinnt - die Basisdatei ist immer die englische).
`CollectMissionRules` liest über das Ledger: das Gesetz sieht in ALLEN
Sprachen denselben autorisierten Englischtext, das Gemessene (138er-Sweep,
GT-Tabelle) gilt damit wörtlich auch im deutschen Playtest. Unübersetzte
Boxen und englische Spiele sind ohnehin englisch; nur ein fehlender
Ledger-Eintrag fällt auf die Sprachversion zurück - dort lesen die
EN+DE-Stämme weiter (Fallback, nicht Hauptpfad). Am Gesetz selbst ändert
sich nichts: kein Canonvektor bewegt sich (Feed-Vektoren tragen ihren
Regeltext im Payload, Replay unverändert), Zweit-Engine und 138/138-Parität
bleiben gültig, sie beschreiben jetzt den Hauptpfad jedes Languages.


## P95 - 29.12.2026: Auch die Objektzeile liest ihr englisches Original (T.-Einwand: "warum nicht auch da cachen?")

Bisher las das Objekt-Gesetz den bereits uebersetzten Laufzeitstring mit
EN+DE-Staemmen - der Grund war kein Konzept, sondern ein Denkfehler von mir:
ich hatte "das Feed-Feld muss in der Spielersprache bleiben" (Anzeige und
Helden-Namensabgleich, vrai) mit "das Gesetz kann nur Uebersetztes sehen"
(faux) verwechselt. Die Objektzeile kommt als Laufzeitstring
(gameVars.currentObjective aus dem ChangeObjective-Kurztext oder der
startingObjective-Zeile, beide in-place ueberschrieben, ohne GUID an der
Lesestelle), also cache die Injektion jetzt das UebersetzungsPAAR
(localisiert -> authorisiertes English, erste Aufzeichnung gewinnt) und der
Feed fuehrt ein zweites Feld objectiveEnglish. Die Gesetze lesen English
(DerivePosture inkl. der rein-englischen Schutz-/Angriffs-/Stillstand-
Schluesselwortlisten, die in fremdsprachigen Spielen bisher lautlos nie
trafen - einen Altfehler, den P95 mit behebt); Anzeige, Klartextfeld und
Namensabgleich bleiben Spielersprache, der Zaehlersuffix bleibt lokal (das
Gesetz liest den Verbsatz). Kein Canonvektor traegt objectiveEnglish ->
alle Replays fallen auf die alte Lesart zurueck, Harness 48073 bitgleich.


## P95b - 29.12.2026: Playtest HOTH9 - die Wortliste frisst das neue Feld (mein Fehler, dokumentiert)

Der deutsche Playtest zeigte Blockierer-Doktrin und "Helden am Objekt" statt
jagt. Ursache nicht das Gesetz, sondern der Kanal: P94 und P95 hatten zwei
neue Payload-Keys (missionRules, objectiveEnglish) erzeugt, aber NICHT in
WorldEventFeed.PayloadKeys registriert. Validate warf, der Poll isolierte
den Fehler, und MissionStart sowie ObjectiveChange starben COMPLETE - das
Gesetz sah weder Regeln noch Objekt, fiel auf neutral, die neutral-Schiene
vermutet Helden am Missionsobjekt, die Truppen stellten sich als
Blockierer am Objekt auf. Die
Player-22-Lehre steht wortwoertlich in derselben Datei: neuer key = hier
registrieren UND Fixture-Fall, der den key durch Validate traegt. Der
Guard fehlte, weil die Zweit-Engine-Fixtures die keys nie trugen - die
48073-Paritaet prüfte nur die alte Payload-Form.

Behoben: beide keys registriert; Fixture-Fall p95_vocab_hoth9 spielt den
Playtest nach (objektivdeutsch, englisches Gesetz, Regeltext,
posture=eliminate festgenagelt) - ohne Registrierung faellt
jetzt die Harness. Damit gesichert: Harness 48083 ALL PASS, Gate ALL PASS, Vollkompil
APP 295/TESTS 10 ---

Das Gesetz selbst war und ist richtig - der Playtest
bestaetigt es nach dem Fix indirekt (gleicher Input, festgenagelte Antwort).


## P96 - 29.12.2026: Polaritaetsgesetz auf der Doctrine-Schiene

Zweiter HOTH9-Playtest nach dev.16: Feed ehrlich (feedPosture=eliminate,
wzPolaritaet=jagt), aber MissionPosture() entschied allein "Terminal auf
Brett => defend" - der defend-Zeile (blocker +15, aggressive -25) warf die
Suchdroide in "blocker" gegen das Objekt, das die eigene Seite stuermen
muss, und goal_stall behauptete Missionsziel-Druck, den die gedruckten
Regeln verneinen. Neues Core-Gesetz (Doctrine, rein, handgepinnt):
PolarityGatePosture kehrt die Terminal-Strukturpostur defend NUR bei jagt
auf hunt (nichts zu bewachen, wenn die Rebellen verteidigen);
schuetzt/neutral/kein Urteil = bit-identisch (Null-Law); der Ally-Zweig der
Postur ist ein anderes Faktum und bleibt ungegate (T.-Preisgabe:
Terminal-Zweig only). GoalKeysSuppressed unterdrueckt bei jagt die
Kritische-Sektionen-Zielschiene; die Fluchtzonen-Leitung bleibt eigen.
Nebenbefund: die once-perround Lage-Logzeile feuerte mitten im Deployment
und druckte halbleere Brett-Zahlen - sie reitet jetzt die erste Aktivierung
und zeigt, was die Wuerfel wirklich trugen; Forensik postureGate
terminal->hunt. Fixture p96_polarity_gate.json (11 Cases / 13 Checks),
Anker: die woertliche HOTH9-Feedzeile durch die echte Verdict-Schicht.
Kein Canonvektor bewegt.


## P97 - 29.12.2026: goal-Druck nur bei Heldenbefund in der Zone

P96-Nebenbefund (Karte t_58b649de): die goal_*-Schluessel zahlten +5 auf
geminede Kritische-Sektionen-Zonen, ohne je nach Helden zu fragen - der
dev.16-Log trug goal_eliminate, waehrend zwei Zeilen weiter oben derselbe
Feed alle vier Helden-Fakten an der Startzone auswies; die Panelzeile
"Helden werden am Missionsziel vermutet" behauptete eine Beobachtung, die
niemand gemacht hatte. P96 schwieg nur bei jagt; dieses Gesetz ist
polaritaetsunabhaengig: HeroBelievedGoalZones haelt eine geminede Zone nur,
wenn der Praedikat-Layer des Aufrufers einen Helden-FACT-Anker in ihr sieht
- die Bridge fuettert SectionSpace.HeroSharpAt (das eine P63-Held-Gesetz,
keine zweite Glauber-Schiene). Null-Law: null-Praedikat (kein
Glauber-Layer) laesst jede Zone durch, bit-identisch. Die Fluchtzonen-
Leitung bleibt eigen und ungegate (Wettlauf zum Ausgang ist unter jeder
Polaritaet und jedem Glauberzustand eine echte Aktion). Panelzeile
ordCmdGoal reitet den goal_-Schluessel - Stille ohne Schluessel ist
automatisch, kein UI-Key geaendert. Fixture p97_goal_belief.json (7
Handverifikations-Vektoren), Anker hoth9_playtest_anchor = der
Playtest-Bug selbst (Konsolen gemined, Helden-Fakten an der Startzone ->
goal leer). Kein Canonvektor bewegt.


## P98 - 29.12.2026: goal-Druck dosiert nach Glaubenslinie (Multi-Entry-Kandidaten)

T.-Einwand gegen P97: "wenn ein Held deployt wird, dann ignorierst du seine
Position?" - Nein fuer Einzel-Entry (deploy-fakt ist Fakt-Anker, goal-Key
feuer ab Runde 1), ja fuer den engen Rand MULTI-Entry: die gedruckte
Anweisung "die HAELFTE der Helden hier" x2 liefert pro Held nur eine MENGE
moeglicher Sektionen, keine Einzel-Behauptung, bis der erste Ring-Befund
die Paarung aufloest (P63-Disziplin: die KI liest nie Koordinaten). Ist
eine Kandidatenzone das Missionsziel, schwieg das P97-Gate. T.-Wahl per
clarify-Frage: DOSIERT nach der vorhandenen 40%-Glaubenslinie, nicht Voll
und nicht stumm. Neues Core-Gesetz (Doctrine, rein, handgepinnt):
SuspectGoalZones - Zone mit ungeklaertem Multi-Entry-Kandidat
(SectionSpace.HeroDeployCandidateAt: Menge >1, Held ohne jeden FACT-Anker;
erste Sichtung toetet die Kandidatur - dieselbe Ledger-Wahrheit, keine
zweite Glauber-Schiene) und ohne scharfen FACT zahlt suspect_<p> +2 statt
+5; scharfe Fakten zahlen zuerst, die Zwei-Zonen-Kappe ist geteilt; Null-
Law doppeltes (null-Praedikat = leer). Panel: Moeglichkeits-Zeile
ordCmdGoalSuspect neu in 11 Stores (En fleet-gesetzlich byte-exakt in 10,
De uebersetzt; schweigt, wo die Fakten-Zeile spricht), Fakten-Zeile
ordCmdGoal auf die Fakten-Stufe gehoben ("Am Missionsziel wurden Helden
eingesetzt oder gesichtet" - deploy-fakt ist ein Fakt). Disclosed
Canon-Zeilenbewegung: lage_key_count-Pin 12->15 (genau die drei
suspect-Zeilen; jede Alt-Zeile bit-identisch, kein Konsumenten-Vektor
bewegt). Harness 48114 ALL PASS (48103 zahlgleich + 7), Gate ALL PASS,
Vollkompil APP 295/TESTS 10 rc=0.


## P99 - 29.12.2026: Finisher-Gesetz entfernt (T. nach HOTH9-Playtest-Log)

Ausloeser: Player.log (release-StandaloneWindows64-v1.0.11-dev.19, HOTH9
Runde 1) - die Schneetruppen (groesster gedruckter Schadens-EV, Muster
Vorstoss) tragen why "Finisher zuletzt: sieht die Vorsaeden und stoest zu"
tags=[finisher_last] auf Planplatz 5. T.: "Das Gesetz finisher_last haben
wir verworfen. Das soll gar nicht mehr genutzt werden. Das haben wir doch
als 'Dumm' erkannt und entfernt. Entferne das finisher last Gesetz
komplett!" Ehrliche Chronik-Notiz dazu: die Verwerfung war NIE protokolliert -
git-Historie kennt nur die Weichzeichnung (P50 25.11. Angriffsfenster-
Ausnahme, P51 25.11. Fenster ohne Zaehler-Ausnahme, P66 03.12. VIP-
Ausnahme), kein Commit entfernt je das Gesetz; das Playtest-Gefuehl
"schon entfernt" traf auf ein Gesetz, das in dev.19 weiter feuerte.
Entfernung ist daher HEUTIGE Entscheidung, nicht Vollzug eines alten.

Gesetz raus (OrderPlan.cs ApplySlotFinisher samt Aufruf, HardSlots-Eintrag,
tags finisher_last + attack_window): kein Rundenplan zieht die scharfste
Waffe mehr ans Heck. Die P50/P51-Angriffsfenster-Ausnahme war nur die
Ausnahme VON diesem Nachzug - ohne Nachzug nichts mehr auszunehmen, sie
geht mit. Die Schaden-zuerst-Doktrin bleibt unangetastet und ungestaerkt:
P67-Angriffs-Kaskade (jede angriffsfaehige Gruppe vor jeder nicht-
angriffsfaehigen), P68-Todesurteil (wer vor ihrem eigenen Zug sterben
wuerde, aktiviert zuerst, schadensstaerkste zuerst), P59-Verwundeten-Sprung
(Reaktionsschicht, Klasse 4). Der groesste Schoerer aktiviert ab sofort auf
seinem Rang - die Staerke-Effizienz-Matrix bepreist Reichweite bereits,
der natuerliche Rang liegt vorn. P55-Regelfakt (Wunden senken die
Feuerkraft nie) UEBERLEBT und wirkt jetzt umgekehrt: die fast tote schwere
Waffe fuehrt das Feld an statt es zu beschliessen (Pin
order_plan.p99.finisher_law_gone). ReactionOrder: R2-Dritter-Arm
finisherNear (Palpatine-Anker: Finisher-Heckslot wurde vom Overlay
ueberschrieben) war Totcode ohne Tag und ist samt LedgerAtThisRound
gefallen - Schutzpflicht bleibt guard-Anker + Missionsnamens-Anker.

UI: Tags finisher_last/attack_window hatten Popup-Zeilen
(ordActTagFinisher/ordActTagWindow) - beide Keys aus allen 11 ui.json +
beide Felder aus UILanguage.cs (P89b-OP; Feldloeschung im selben Commit,
damit die EN-Merge nicht auf dem fehlenden Feld NullRef laeuft, 11/11
Completeness PASS).

Disclosed Canon-Bewegung (record-published, jede Zeile handgeprueft):
order_plan.json 16 Faelle (genau die S4/S5 x 4 Posturen x 2 Seeds, S1/S2/S3
und null bit-identisch) + 2 trace-Vektoren - in jedem der fruehere Heck-
G0 (hochster Printed EV, volle Vitalitaet) zurueck auf seinen
Effizienz-Rang, finisher_last-Tag und why-Zeile raus; reaction_order.json
rc_pattern_stability (basis-Ordnung + basis:1->2 derwhy-Zeile, Pick
unberoehrt) und rc_tie_break (basis-Ordnung, walk-Pin unveraendert);
section_consumers.json sd_wachzone_bedrohung (nur rung4-basis-Zahlen +1
durch den rang Rueckkehrer, Auswahl-Gesetze zahlgleich). Fixtures
attack_window.json + SectionsAttackWindow.cs geloescht (-30 Checks).
Harness 48084 ALL PASS (48114 - 30 geloeschte, 0 Canon-Faelle verloren),
Gate ALL PASS, Vollkompil APP 295/TESTS 10 rc=0, taboo 12/12.


## P100 - 29.12.2026: Loth-Katze (Elite) Datenfehler behoben (T.-Playtest-Meldung nach v1.0.11)

Ausloeser: T. mit Kartenfoto + Screenshot (Mission "Kenne deinen Feind"/HOTH11):
"Der Blitz macht 2 Schaden und nicht einen wie in der App angezeigt."
Befund: CardData-Raw-Lane DG061 surges = "{B}: +2 {H}" (korrekt, gedrucktes
+2). Das Laufzeit-Autoritaets-Sprach-Overlay (Karte-Ueberschreib-Gesetz
M13f: Overlay gewinnt ueber CardData) schrieb fuer DG061 "{B}: +1 {H}" -
Kopie-Fehler von der Basis-Karte DG060 (deren +1 ist korrekt). 7 der 11
Stores waren falsch (Br De En Hu Nl No Ru), 4 Stores trugen das gedruckte
+2 (Es Fr It Pl) - der interne Widerspruch ist der Daten-Beweis fuer +2.
Wirkung: App-Zeile "1) : +1" UND Bedrohungs-/Schadensrechnung mit +1
(Overlay-Lane ist Runtime-Wahrheit fuer beides). Fix: genau eine Zeile pro
Store, nur im DG061-Block (Block-Anker naechste '"id": "DG0'-Zeile),
DG060-Block ausdruecklich unberuehrt, Parse-Beweis je Datei (Fabrik-
Trailing-Commas fuer den Beweis entfernt), 11/11 Stores zeigen danach +2.
Harness 48084 zahlgleich ALL PASS (Canon haengt an der Raw-Lane, nicht am
Overlay), Gate rc=0, Vollkompil APP 295/TESTS 10 rc=0, taboo 12/12.
Stamp v1.0.12-dev.1 (erster Dev-Hop nach dem Release-Akt, beide Zeilen).
Lehre: Overlay-Pflege muss Basis- und Elite-Karte als VERSCHIEDENE Zeilen
behandeln - Copy-Paste vom Basis-Block auf den Elite-Block ist genau die
M13f-Falle, die dieses Gesetz schon einmal dokumentiert hat.


## P101 Landen am gedruckten Eingang (29.12.2026 nach HOTH11-Playtest 'Kenne deinen Feind')

Der Playtest: Runde-2-Aufstellung HOTH11, die AI nimmt DP 'links', obwohl alle
Rebellen zwingend durch die Tuer zum Kommandozentrum müssen. Ursache: Ivan Talos
startet versteckt (authored isActive=false, Aufdeckung per Tuer-Interaktion), die
DP-Anker-Law (M14c P25-C2) sieht das Ziel erst NACH der Aufdeckung — der
Zeitpunkt, an dem Abfangen zu spaet ist.

Drittes liveWhen 'always' (DeploymentAnchors.AnchorLive, phasenblind true;
unbekannte Spaltenwerte bleiben Fail-open 'active' — alter Fallback unveraendert).
Kern-Verbraucher unveraendert: LoadAnchors ruft pro Tabellen-Eintrag genau einmal
AnchorLive — die always-Zeile lebt immer, die hidden-Zeile behaelt ihr P20-Moment
(Aufdeckungs-Moment bleibt Gesetz fuer die Token-Position selbst).

Miner-Regel (tools/dp_anchor_mine.py): eigene Tuer-Zeile nur wenn (a) Ziel
active-Polaritaet traegt UND authored isActive=false (startversteckt), (b) ein
SICHTBARER type-6-Door dieselbe Mission bewohnt, (c) der authored theText der Tuer
den Ziel-Namen nennt (>=4 Zeichen, lower-contains). Nennung, nie Naehe:
Kalibrierlauf 29.12. — Naehe-Anker (40mm) haette 197 Zeilen in 33 Missionen
gesetzt, darunter BESPIN25/28/30 Hinweisjagden mit inhaltleerer 'naechste Tuer'-
Setzung (die dort benannten Rebellen-Namen sind HINWEIS-Kandidaten, keine
Aufenthalts-Koordinaten); die Nennungsregel liefert 7 Tueren in 4 Missionen
(HOTH11, OTHER13 x3, OTHER27 x2, TWIN5), jede eine gedruckte Tuer, deren Text das
Ziel wörtlich nennt; Distanz-Screen gegen die Naehe-Schein-Treffer: real 16-26 mm,
Schein 168-399 mm. Miner liest dafuer die LEBENDEN objectiveTriggers statt der
Tabellen-Kopie (Kolumne liveWhen ist 20.12-Abschrift, S.3646 caveat gilt weiter);
Nebenbefund OTHER13: authored isActive=true traegt das P20-Ziel, aber das
Trigger-Skript feuert isCompleted beim Schalter-Flip — completion-by-activation,
die Zeile bleibt 'inactive' (P20-Kanon), und die Tuer-Zeile kommt wegen (a) nie.

Daten: 598->605 Zeilen, Diff-Beweis = reine Plus-Zeilen + eine META-notiz-Zeile,
0 bestehende Bestellungen veraendert. HOTH11: 1->2 Zeilen (Talos active, Door 1
1020,1000 immer, Sektion identisch zum gruenen DP).

Pins: 4 Fixture-Faelle anchor_live_cases (8->12: always phasenblind pending+open;
parse 'always'; parse 'ALWAYS' case-insensitive) + 8 Shipped-Pins shipped.hoth11.*
(rowCount 2, Tuer-Zeile da, Pos+Y+Sektion, Tuer-GUID auf der ECHTEN Missionskarte
[data-exists-Law], hidden-Zeile bleibt active). WIKI-Kapitel 'The briefing's door
is a target too (December 29)' unter Laws of deployment (Digest 41 Laws).

Harness 48098 ALL PASS (48084 zahlgleich + 14), Gate ALL PASS, Vollkompil APP
295/TESTS 10 rc=0, taboo 12/12. Stamp v1.0.12-dev.2 (beide Zeilen).
Lehre: Anker-Laws duerfen keine Positions-Fakten vor ihrer Freigabe-Leitung
lesen — der Ausgangspunkt des Rebellen ist oeffentlich (die Tuer steht auf dem
Brett), das Versteck nicht; die Nennung im Missionstext macht die Tuer zum
oeffentlichen Ziel-Anker, ohne das Versteck zu leaken.

---

## 31.12. Drei Tisch-Fixes aus dem Playtest (T.) — Bonus-Rotation + zwei Karten-Prints

(1) BONUS-TOKEN (SagaHGPrefab.cs): Die Frage "Wer bekommt die Bonus-Aktivierung?"
wurde einmal beantwortet und dann dauerhaft gemerkt — Tischregel ist das Gegenteil:
DE Referenzhandbuch, Statusphase: der Holder muss den Marker am Rundenende "an einen
anderen Helden seiner Wahl weitergeben". BonusChipFlip fragt jetzt bei JEDEM
manuellen ON-Flip; AskBonusHolder blendet den bisherigen Holder aus (erste Runde: alle
drei); GroupActivation-Log schreibt den Gewaehlten (M6s-B7-Kette unveraendert,
completingBonusFlip-Guard gegen Rekursion); OFF-Flip schreibt hasActivated=false wie
beim Helden-Chip; bonusHolderId/Name nur noch Letztwahl-Rekord.

(2) BESPIN-SICHERHEITSKRAEFTE DG033-035: Ordnungshüter-Wirkung war eine andere
Faehigkeit ("zielt der Angriff stattdessen auf dich"). Print (Foto-OCR + englisches
Rulebook 'Keep the Peace'): 1 C selbst erleiden, der ANGREIFENDE erleidet 1 C, "Nur 1
Ordnungshüter-Faehigkeit pro Angriff". instructions.json DG033-035 enthielt eine
erfundene Nahkampf-Aura (Rebell in Sichtlinie, einmal pro Rebell) — ersetzt durch
echte Ausloeser-Wirkung, Limit einmal pro ANGRIFF. De+En, 12 Zeilen; 9 leere
Overlays fallen zurueck, nichts zu tun.

(3) AGENT BLAISE DG079 DE: Paraphrase ("Truppeneinsatz", "Einsatzkosten", Wort
"Bedrohung") ersetzt durch Print-Wortlaut aus dem DE-FAQ (Kartentext "Agent
aktivieren: Führe eine optionale Aufstellung aus. Bei dieser Aufstellung werden
die Aufstellungskosten aller SPION- und TROOPER-Gruppen um 1 verringert.";
"Bedrohung: Erhöhe {D} um 1."). EN war bereits wortgleich zum Rulebook-OCR,
Surges stimmen (+1H x2, Durchschlagen 2, +3 Zielsicherheit);
VillainOptions-EnName-Matcher unangetastet.

Beweis: JSON-Edits count-asserted mit Klammer-Strip-Validierung (trailing-comma-
Dateien); Harness 48098 ALL PASS (zahlgleich), Gate ALL PASS, Vollkompil APP
295/TESTS 10 rc=0. WIKI: Bonus-Token-Abschnitt im Golden-Rule-Kapitel + neues Law
'Das gedruckte Wort ist die Faehigkeit / The printed word is the ability (December
31)' unter Printed truth (Digest 42 Laws). Stamp v1.0.12-dev.3 (beide Zeilen),
gen_whats_new.py neu gelaufen. Lehre: Karte-Text ist Print-Fakt wie eine Kosten-
Zeile — transkribieren, nie nacherzaehlen; eine paraphrasierte Wirkung ist eine
andere Faehigkeit mit dem richtigen Namen.

## 01.01. Voll-Kontrolle der Deployment-Karten gegen das Referenz-Datenset (T.)

Kontrolllauf: alle 117 App-Katalogkarten (enemies 69 / villains 20 / allies 28)
gegen die Maschine-Daten von lvisintini.github.io/imperial-assault-data
(data/deployment-cards.json, 184 Karten; health, speed, Aufstellungs- und
Verstaerkungskosten, Elite-Flag, Fraktion; Name-Abgleich mit Elite-/Hero-
Suffix-Normalisierung, Plural-Folding, Luke-Unterscheidung ueber Subname).

Ergebnis vorher: enemies.json 69/69 sauber (inkl. der am 29.12. in P100
gefixten Loth-Katze). Alle Abweichungen sasssen in villains/allies:
16 Aufstellungskosten unter Kartendruck (u.a. Vader 13 statt 18, Weiss 12
statt 16, IG-88 10 statt 12; Allies: Luke Hero 7 statt 10, Chewbacca 12
statt 15, Han 9 statt 12), 10 Trupp-Allies mit rcost 0 statt Print 2-6,
2 Einzelwerte (Rebel Saboteur speed 4 statt 5; Echo Base Trooper (Elite)
health 7 statt 8), 16 Allies mit isElite=false, deren Druckkarten Elite-
Karten sind.

rcost-Entscheid (T.-Frage: wird das bentigt?): JA, Feld existiert und ist
live - DataStore.GetReinforcement (Pool-Bedingung rcost >= 0, Preis
Max(1, rcost)), Fuzzy-Reinforce-Pool TacticalAIBridge, SagaDeploymentPopup.
rcost 0 war kein "Verstaerkung aus", sondern Verstaerkung fuer 1 Bedrohung.
Deshalb mit Print-Werten gefüllt, nicht ignoriert.

Fix: 36 Karten, 42 Zeilen, ausschliesslich CardData/*.json (keine Sprach-
Overlays beruehrt; Kosten/rcost/health/speed/isElite sind keine
Ueberschreib-Lanes von SetCardTranslations - die Names-/Text-Lanes blieben
unangetastet). Nach-Gegenprobe mit identischem Abgleich: 0 Restabweichungen
ueber alle 117 Karten. Rueckwaerts: 63 Referenzkarten ohne Katalog-Gegen-
stueck, ausnahmslos Skirmish-only (T.: Skirmish nicht relevant, duerfen
fehlen); keine Kampagnenkarte fehlt. Nicht maschinell pruefbar über die
Seite: Wuerfel- und Faehigkeitstexte (publiziert sie nicht; die bleiben
gegen Print/OCR, zuletzt DG033-035/DG079 am 31.12.).

Beweis: JSON-Edits count-asserted mit Klammer-Strip-Validierung pro Objekt-
Span; Harness 48098 ALL PASS (zahlgleich), Gate ALL PASS, Vollkompil APP
295/TESTS 10 rc=0. Stamp v1.0.12-dev.4 (beide Zeilen), gen_whats_new.py neu
gelaufen. Lehre: Karten-Zahlen sind so Print-Fakt wie Karten-Text (Law vom
31.12.) - ein Kostenfeld, das niemand explizit pflegt, driftet; der Abgleich
gegen ein externes Datenset ist in Minuten machbar und haelt als Ankerzahl
fest: 184 Referenzkarten, 117 App-Karten, 72 Name-Gruppen.


---

## Formkarten: der Mensch setzt die Gestalt, die AI kaempft damit (01.01.)

Ausloeser: Bespin-Playtest. Auf der Gestaltwandler-Karte standen die
Faehigkeiten aller drei Formkarten als Union, und die Legacy-Aktivierungs-
anweisungen wuerfelten pro Aktivierung eine erfundene "Formvariante" -
inklusive einer SHAPESHIFT-Faehigkeit (besiegte Figur auf die Deployement-
Karte nehmen), die es auf keinem Print gibt. T.-Regel 01.01.: "Die
Gestaltwandlung managed der menschliche Spieler ... Powertoken managed der
menschliche spieler. Dann setze A+B+C um. Mit dem von dir nachgewiesenem
Timing."

A (Print-Wahrheit der Karte): DG053/054/055 tragen wieder den gedruckten
Shape/Shift-Punkt (En wortgleich RRG, De uebersetzt, 9 Stores EN-Kopie).
FormCard-Datensatz + form_cards.json in 11 Stores: 3 Forms mit
maschinenlesbaren Feldern (accuracyMod, swapRedToBlue, moveAtActivation,
conspireYellowDice, losThroughFigures), locale-invariant; FormCardsGate
(216 Checks) nagelt beides - Print-Lane "Shape/Shift-Paar oder leer" und
Byte-Identitaet der Maschine-Felder ueber alle 11 Stores. Fehlurteil unterwegs,
ehrlich protokolliert: nach der Union-Entfernung schienen die 9 Nicht-
EN/DE-Stores "leer als Regression" - ein EN-Kopie-Nachzug wurde gebaut und
vom FormCardsGate zurecht verworfen (27 FAILs). Gegenprobe gegen HEAD:
die GlowPuff-Union lebte NUR in En+De, die 9 Stores waren VOR dem Projekt
leer (die FR-Datei ist echtes Uebersetzungsmaterial - "Curieux/Après que" -
dorthin gehoert keine EN-Kopie). FR-User haben also nie Faehigkeiten an
dieser Karte verloren. Rueckbau auf leer, Gate 216 Checks ALL PASS. Beim
EN-Kopie-Versuch war ausserdem die Re-Indentierung eines Block-Slices auf
ein fehlendes ']' hereingefallen (Br-Store brotzen-repariert) - die Lehre
gegen Slicing statt Praefix-Ersetzung bleibt gueltig.

B (Mensch verwaltet): FormPrompts baut die Dialoge zur Laufzeit (kein
Scene-Edit). Shape feuert an allen Deploy-Chokepoints (Ende der Multi-
Deploy-Koroutine + DoDeployGroup-Ende, Dedupe-Guard gegen Doppelfrage),
Shift an IncreaseRound - vor der ersten Aktivierung der Runde. Timing-
Begruendung (T. nachgefragt, Antwort gilt): print "At the start of each
round"; Aktivierungs-Timing waere Hausregel MIT Informations-Vorteil
(der Mensch saehte den Rebellenzug erst und tauschte dann perfekt) und
Plan-Widerspruch (die Reihenfolge wird zu Rundenanfang aus Schaden pro
Runde gerechnet). Runde 1: nur Shape, die Shift-Frage waere dieselbe
Netto-Wahl. Uniqueity (Consolidated Rules): gehaltene Forms anderer
lebender Gruppen = grau "(in Gebrauch)"; besiegt => Form zurueck in den
Vorrat (Halter-Zhlung filtert lebende Gruppen). Zustand auf
DeploymentCard.activeFormCardId, save-persistiert, Null-Law: alte Staende
= formlos = alles beim Alten. Kartenpanel zeigt die gehaltene Form
(formShown-Key, 11/11). Legacy (Tactical OFF): kein Prompt, bit-identisch;
die erfundenen instructions.json-Zeilen der OFF-Schiene sind als Follow-up
markiert und bewusst NICHT angefasst (ohne echte Form-Zustandsmaschine waere
jeder Ersatz-Text dort again nur Tisch-Theater).

C (AI kaempft mit gedruckten Werten): FormLaw (Core, rein, deterministisch)
laegt die Form als Record-Overlay ueber die Katalog-Position - Surges:
Form-Box vor Base-Box; Accuracy-Bar -> KwAcc-Token "+N Accuracy"; Rifleman
-> 1 roter Wuerfel im Pool wird blau; Fleet -> +2 auf die Speed-Lane (die
Aktivierungs-MP); PriorityTarget -> Token, konsumiert im zentralen
Angriffskonzentrat Focus.AttackGeometryOk: Figuren blocken die Sichtlinie
nur fuer DIESEN Angreifer nicht, Waende/Tueren bleiben. Conspire: kein
Token-System in der App, Tokens fuehrt der Mensch - der gelbe Wuerfel hat
keinen AI-Hebel, nichts wird vorgetaeuscht. Null-Law: formlose Fact-
Menge liefert dieselbe Instanz zurueck, Base-Karten werden nie mutiert;
der Katalog-Aufbau (EnsureCatalog, beide Pfade) faehrt das Overlay, ein
Formwechsel wirft den Rundenplan (InvalidateFormPlan -> naechste
Aktivierung baut neu, deterministisch wie der P33-H4b-Midround-Pfad).

Beweis: Harness 48120 ALL PASS (48098 zahlgleich + 22 neue form_law-
Handpins: Overlay-Effekte, Null-Law-Identitaet per ReferenceEquals,
UNIQUEITY-Filter, FromRecord-Endwerte Speed/Pool/Keywords/SurgeLines);
Gate ALL PASS (FormCardsGate 216); Vollkompil APP 298/TESTS 10 rc=0
(295 + FormCard.cs + FormLaw.cs + FormPrompts.cs). Stamp v1.0.12-dev.5;
ehrlich: dev.3/dev.4 waren Stamp-only-Hops, die Konstante blieb dev.2 -
dieser Hop zieht beide Zeilen gleich (Lockstep wiederher). ui.json: 7 neue
Keys x 11 Stores (formShape/formShift/formNone/formKeep/formActive/
formInUse/formShown), Zeilen-Surgery mit Comma-Regel + Parse-Beweis +
Landeobjekt-Assert. Lehre: das Formular-Gate (UiCompleteness) haelt von
allein - es sah die 7 Keys 11/11 ohne Nacharbeit.


### Nachtrag zum Formkarten-Hop: DE-Print-Ruling und EXPLAIN-Zeile (01.01., dev.6)

T.-Ruling auf Nachfrage: "Einen DE Print habe ich nicht, da ich Heart of
the Empire nur auf englisch besitze. Daher nimm dann einfach auch im
deutschen die englischen Original Texte." Karten-Print ist Print-Fakt -
und der erworbene Print ist englisch. De form_cards.json wird damit die
byte-identische EN-Kopie, die De-Lanes DG053/054/055 tragen das gedruckte
Shape/Shift-Paar im EN-Original; die Eigenuebersetzungen des Hops davor
(Gestalt/Wandler, Meuchlerdolch/Flink/Verschwoerung) sind retired - im
Gate-Kommentar steht das Ruling wuertlich. Das FormCardsGate wurde durch
das Ruling VERSTAERKT: statt De-Sondervergleich jetzt 11/11
Byte-Identitaet (216 auf 184 Checks, alle grin). Abgrenzung, die haelt:
App-UI-Text (Dialoge, Panel-Zeilen) ist kein Karten-Print und bleibt
deutsch - ui.json-De-Werte sind App-Eigensprache wie bei allen Keys vor
ihnen.

Punkt 1 des T.-Auftrags ("Setze Punkt 1 auch um"): ExplainFor
(Bridge, ExplainLevel != none) haengt bei gehaltener Form eine
Disclosure-Zeile an den EXPLAIN-Block - Formname + ausschliesslich die
Werte, mit denen die AI kaempft (Accuracy-Token, Pool-Swap, Fleet-MP,
PriorityTarget). Conspire wird nie genannt: gelber Wuerfel kauft
Power-Token, die fuehrt der Mensch, die AI hat dort keinen Hebel - eine
Zeile ueber einen Hebel, den sie nicht hat, ware unehrliche Disclosure.
Senator ohne AI-seitigen Effekt listet keine Zeile statt einer leeren.
Sensor-Gate der Zeile: ExplainLevel != none UND aktive
activeFormCardId - formlose Aktivierungen und Tactical OFF bleiben
bit-identisch. 5 neue ui-keys x 11 Stores (Zeilen-Surgery, Parse-Beweis,
Landeobjekt-Assert; 9 EN-Kopien byte-exakt). Beweis: Harness 48120 ALL
PASS, Gate ALL PASS (184), Vollkompil APP 298/TESTS 10 rc=0, taboo 12/12;
beide Stamp-Zeilen v1.0.12-dev.6. Live-Nachweisfahrt (Playtest-Paket
docs/PLAYTEST_formkarten.md, lokal): EMPIRE3/4/11+OTHER13 fuehren die
Trio-Karten - verifiziert gegen die Missionsdateien; erwartete
FORM_STATE::/FORM_OVERLAY::-Zeilenkette liegt im Paket.


## P103 dev.7 - Sektions-Rehome (F1, 02.01.)

Das Brett hat Geometrie, das Datenmodell hatte sie nicht sichtbar: Die
Missionsdateien schreiben Terminal, Kisten, DP und Tuer ueberwiegend in die
Fangkoerb-Sektion 11111111 ("Start Section"). Jede Schiene, die Sektionen
liest - Wachzone, kritische Menge, DP-Distanz, Primaerziel-Akteur - sah
dadurch "ein einziger grosser Raum": Die Wachzone war landesweit aktiv, der
Primaerziel-Bericht behauptete Arbeit an Objekten, an denen nie ein Held
stand, und Aktivierungsgewichte liefen an der Brett-Wirklichkeit vorbei.

Rehome-Gesetz (T.-Ruling 02.01., D3): Ein Offline-Miner
(tools/section_rehome_mine.py) bringt bucket-authorisierte Objekte in die
benannte Sektion, deren KACHELN den Stand des Objekts besitzen. Gewichtung:
jede Kachel einer BENANNTEN Sektion innerhalb T=120 stimmt mit 1/(d+10);
kein Fangkoerb-Veto, keine Nahe Rates: der Sieger muss den Zweiten um
Faktor 2 uebersteigen, sonst bleibt das Objekt ehrlich im Fangkoerb.
917 Zeilen in 95 Missionen; shipped als Data/taktische_section_rehome.json
(shape law wie die Anker-Tabelle, oeffentlich einsehbar - fairness rule).

Lesart-Gesetz: Core.SectionRehome ersetzt NUR die Fangkoerb-Station eines
Objekts; authorisiert benannte Sektionen gewinnen immer; ohne Zeile gilt
die bisherige Lesung bit-genau (Null-Law). Ein Choke-Point
(SectionRehomeLive, Mission-file-Key) fuellt alle 18 Entity-Lesstellen der
Feed-, Bridge-, Anker- und Interior-Schiene UND die Sektions-Kopien der
Minen-Zeilen (criticalEntities/Door in taktische_mission_critical.json) -
die Bedingung des Reviews: nie zwei Schienen, zwei Wahrheiten ueber ein
Objekt. SectionTrust-Leser nahmen eine optionale rehome-Karte an (null =
alle Goldvektoren bit-genau).

Beweis: Harness 48142 ALL PASS (48120 zahlgleich + 22 Handpins
section_rehome.json), SectionRehomeGate ALL PASS (Tabelle gegen echte
Missionsdateien: Objekt existiert, ist noch bucket-authorisiert, Typ+Name
stimmen, Home ist echte benannte Sektion derselben Mission; Census fest),
Vollkompil APP 300/TESTS 10 rc=0; beide Stamp-Zeilen v1.0.12-dev.7.

## P104 dev.8 - Versuchsfakt der Objekt-Betreuung (F2, 02.01.)

T.-Ruling aus dem Doppel-Playtest 02.01. (findings_playtest_2027-01-02):
Runde 8, Jynprobe am Terminal - das Primaerziel meldete niemanden als
Missionsziel-Akteur, und dieselbe Behauptung ("hat am Missionsziel
gearbeitet") ging an Helden, die nie dort standen. F1 (P103) stellte die
Sektions-Wahrheit wieder her; die Akteur-Schiene blieb trotzdem stumm, denn
als Arbeit galt bisher nur ein Zustand-Flip (EntityInteract: Klappe auf,
Tuer offen, Terminal geschaltet). Ein fehlgeschlagener Versuch - Knopf
gedrueckt, der Zustand flippte nicht - hinterliess ueberhaupt keine Zeile.

Das neue Gesetz (WorldEventVector, Fall "ProbeAttempt"): der Tastendruck auf
ein objekt-kritisches Entity ist ein Versuchs-Fakt ("er hat es versucht" ist
Brett-Wahrheit, unabhaengig davon, was das Event daraus machte). Nur crit-
Zeilen ruesten den Marker: das Adapter-Feld crit kommt aus der mined
criticalEntities-Tabelle (Terminal/Token/Kiste, F1-Section mitgelesen).
Bewaffnung wie beim strikePending-Zwilling: Fenster offen -> direkte
Kreditierung mit VORRANG und obj:FACT-Anker (die Fenster-Lesung, die P84
erlaubt hatte); kein Fenster -> der naechste Flip kassiert (Zuerst-Flip-
Gesetz, T.-Regel "wie bisher" - der Druckende eigenes Token-flippt, seine
Runden-End-Ursache). Ohne crit: der Fakt existiert im Stream und bewegt den
Hash, ruehrt den Marker aber nie. RoundEnd begraebt die unbeloohnte
Waffentung (Geschichte != Ursache, dieselbe Law wie strikePending),
ObjectiveChange traegt sie mit der Phase ab (P43-Scope).

Adapter (WorldEventsUnity): die ShowTextBox-Zeile traegt das machine-Feld der
gedruckten Ereignis-Kennung; TryMapButtonEvent mappt die Kennung ueber die
authored buttonActions aller Entities zurueck zum Entity (dieselbe
Props-Kopie, aus der der Prompt das Event huelt - Rueckwaerts-Pfeil, keine
zweite Wahrheit), Section ueber den einen F1-Resolver. Absagen, unmappede
GUIDs und Resync-Zeilen ohne machine-Feld erzeugen keinen Versuch (Null-Law:
Alt-Logs bit-genau, Glauber-Schiene bricht nie - jeder Weg faellt stumm).

Disclosed Folge (T. vorgefuehrt, bewusst gewaehlt): SectionSpace behandelt
ProbeAttempt wie EntityInteract (Fall-Through, Puffer-Gesetz inklusive) -
ein Versuch ist eine ECHTE Praesenz-Beobachtung, der Held stand faktisch am
Objekt und drueckte. Damit feuert die Eindringlings-Tatsache 3c am
Versuchsort, wenn Sektions-Aktivierung und frische Landung in derselben
Runde liefen (Pin sd_3c_probe_presence; vor F2 gab es fuer denselben
Missionstext ueberhaupt keine Held-Fakt-Bein).

Beweis: Harness 48202 Checks ALL PASS (48142 zahlgleich + 60: fuenf
world_feed-Faelle [Flip-Kreditierung, Fenster-VORRANG, ohne-crit-stumm,
RoundEnd-Begraebnis, Phasen-Abtrag] und zwei consumer-Faelle
[Wachzone-Klon zum Flip-Zwilling: Entscheidung, Rang-Key und Anker
zahlgleich; 3c-Praesenz], expects record-erkoren und Gesetz fuer Gesetz
handverifiziert); WorldFeedGate fuenf neue Zeilen ALL PASS; Zweit-Engine
tools/p103_probe_attempt_verify.py rows=8 fails=0 - der HOTH6-r8-Replay
macht Jyns Terminal-Versuch jetzt zum Missionsziel-Akteur, das war der
Playtest-Fehler selbst. Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12;
beide Stamp-Zeilen v1.0.12-dev.8.

## P105 dev.9 - Position auf dem dynamischen Anker (F3, 02.01.)

T.-Ruling aus dem Doppel-Playtest (HOTH3 r7, findings_playtest_2027-01-02
Befund 6): drei gruene DPs in einer Sektion, der Anker war der dynamische
Sektions-Anker ohne Position - alle drei Zeilen banden bei anchor=sec,
zone/own/fresh gleich, decided=seed, der Offizier landete per Saatband auf
dem vom Ziel am weitesten entfernten DP. Die Schiene vermisst kein Gesetz,
sie vermisst Daten, die die Missionsdatei schon enthaelt.

Das Gesetz der Stufe 2 (CompareScored: Sektions-interne Distanz bei tier 0,
VOR zone/siegel/clustering/leash/diversitaet/seed; DecideScored-Label
"dist") stand immer da - der Konzept-Reviewpunkt ist mit der Quelle
abgehandelt: DeploymentAnchors.cs CompareScored/DecideScored, die
Distanzstufe sitzt vor den Zonaatzen. Was fehlte, war die Position am Anker.

F3 schliesst die Lueitung (TacticalAIBridge.AddDynamicSectionAnchors):
traegt eine Sektion GENAU EIN lebendes objekt-kritisches Entity - gelesen
ueber SectionTrust.MissionCriticalEntitySections, den Positions-Zwilling von
MissionCriticalSections mit derselben Zeilen-Law (unswapped,
Terminal/Token/Crate, data-exists, rehome-Zeile) -, bekommt der Anker die
gedruckte Brettposition dieses Entity: dieselbe live-Lesart
(MapEntityManager, P77-Einheitenlektion) wie die DP-Kandidaten, EntityGuid
des Ankers wird das Entity (der Log-Zweisatz nennt jetzt das Objekt, kein
"/dyn" mehr). Mehrdeutige Sektion, Entity von der Brettflaeche, kein
Live-Read: alles bleibt section-only wie zuvor - fail-closed, nie eine
Schaetzung, die Ganz-Sektion-Behauptung hat kein Positionsfakt. Kein neuer
Leiter-Abschnitt, keine neue Law - nur Daten in eine Schiene, die schon
danach fragt. Zusammen mit F1 (DPs und Anker in ihren echten benannten
Sektionen) gewinnt im r7-Fall der naechste DP am Ziel durch Gesetz, nicht
durch Seed.

Disclosed (Zweit-Engine-Auswertung, Offline-Untergrenze): 81
objekt-kritische Sektionen haben genau ein Entity - alle 81 mit gedruckter
Position in der Missionsdatei (data-exists-Halten); 117 Sektionen sind
statisch mehrdeutig (>= 2 Entity) und bleiben offline section-only. Der
Liveness-Filter (nur was auf dem Brett steht) laeuft zur Laufzeit und kann
zur Laufzeit aufloesen, was statisch mehrdeutig wirkt - HOTH3 Sektion 4
haelt Green (abgeschlossen, von der Flaeche) und Blue (gedruckt 1070,950):
Untergrenze, nie Obergrenze, ein Attach geschieht nie auf ein Entity, das
die Live-Karte nicht traegt.

Beweis: Harness 48214 Checks ALL PASS (48202 zahlgleich + 12:
p105_r7_seedband_dyn_section_only [RC4-Pin: drei Zeilen banden bei
anchor=sec, Seed-Kette waehlt dp-strooper-1, record-erkoren und
handgeprueft - der Playtest-Vorwurf, festgenagelt] und
p105_r7_position_gewinnt [derselbe Satz, Anker mit gedruckter Position
(5,0): Distanzen 5/7/15, DP Green 3 gewinnt durch die Distanzstufe,
Handpin, record-konform]); Zweit-Engine tools/p105_dyn_position_verify.py
fails=0 (Zeilen-Law, Rehome-Zwilling, bucket-Reinheit, HOTH3-Mehrdeutigkeits-
Pin); Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen
v1.0.12-dev.9.

## P106 dev.10 - Verwundet-Faktor zwei und ein halbes (F4b, 02.01.)

T.-Ruling (D2): beide Original-Optionen a/c verworfen; die Richtung ist die
Messlatte selbst. Der Faktor im Verwundet-Tor sitzt auf der EIGENEN Seite
(Faktor x eigene EV >= Feldmaximum), 2.0 -> 5/2 senkt daher die Latte:
Qualifikation statt "halbes Feldmaximum" jetzt "zwei Fuenftel davon". Die
Rang-EV-Umstellung (surge-/keyword-aware, F4a) bleibt ein eigener
Recherche-Hop und kommt als Entscheidungszurueckkarte - dieser Hop liefert
nur den Faktor, wie regelt.

Umsetzung: OrderPlanner.WoundedStrikeFactor = 5/2 ist die einzige benannte
Konstante der Messlatte. Das P54 Sterbefenster misst gegen sie (und ueber
seine Aufrufstellen - Todesurteil-Empfaenger, Todesurteil-Rangliste - der
P68-Ueberbau), das P59-Sprungtor in ReactionOrder liest dieselbe Zahl: drei
Schreibungen derselben Law, keine Drift moeglich.

Disclosed Flips (Gesetz-Aenderungs-Disziplin: Flip-Tabelle VOR dem Umbau
gemessen, genau zwei Zeulen): reaction_order.json
p54_low_ev_no_lift -> p54_low_ev_liftet_bei_zwoe_nfunftel (Sturmtruppen
1/4 Leben, 13/6 aufgedruckt, gegen das AT-ST-Paar 29/6: 5/2 x 13/6 = 65/12
>= 58/12 -> WS-Sprung, pick W; Handpin, wortgleich zum C#-Druck) und der
Hand-Law-Pin law.p59_weak_wound_no_jump ->
law.p59_weak_wound_jumps_at_two_fifths (Gruppengesamt 13/3 gegen 29/3:
65/6 >= 29/3). Gegengewicht neu dazugenagelt (LAW 10c-2): gegen das
AT-ST-Trio (29/2) bleibt 65/6 < 29/2 - stumm; die Wunde allein hebt weiter
nichts, supporters springen nie (10b unangetastet). Dengar auf dem r9-Feld
bleibt unter BEIDEN Lesungen eingefroren (2 x 2 = 4 < 6,5 und
2,5 x 2 = 5 < 6,5): der Faktor war nie sein Hebel, sein Hebel ist F4a -
exakt die Messung, die T. verlangt hatte. death_sentence.json und
attack_cascade.json zahlgleich, kein Bleed der Messlatte.

Zweit-Engine tools/p106_wounded_factor_verify.py rows=6 fails=0: die
aufgedruckten EVs werden hier aus den ausgelieferten Kartendateien mit den
exakten Wuerfelflaechen von Dice.AttackDieFaces hergeleitet (DG001/DG023
13/6, DG014 29/6, DG077 2, DG078 3/2) - die Messwerte des Konzepts, jetzt
abgeleitet statt gemessen; festgenagelt: Flip-Richtung, Dengar-Frost,
"r9 niemand neu", Schwelle 1/2 -> 2/5, Monotonie (der eigene Faktor kann
nur Springer HINZUFUEGEN, nie streichen) und der Grenzbereich der Latte.

Beweis: Harness 48215 Checks ALL PASS (48214 zahlgleich + 1 neuer
Grenzpin; beide Flip-Zeilen handgeprueft uebergeben), alle Gates rc=0,
Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen
v1.0.12-dev.10.

## P107 dev.11 - Wachzone-Frische-Fenster (F5, 02.01.)

T.-Ruling (D1): Die Wachzone-Zielewahl liest ein Zwei-Runden-Fenster. Eine
Tatsache, die in Runde R entstanden ist, ist Wachzone-Material in R und in
R+1 - danach verlaesst sie diesen Kanal. Das aendert die P66-Permanenz-
Regel (03.12.) NUR fuer die Wachzone-Drueckspur: "erzeugte Information
altert nie" gilt in voller Kraft weiter fuer das Raum-Ledger und jede
andere Schiene - entity-/Positions-Wahrheit bleibt unangetastet, nur die
Zielewahl der Wache filtert. Der Abspann des Doppel-Playtests (r8-Terminal-
Rattenschwanz: rundenalte Beobachtungen hielten die Wachzone-Schiene
beschaeftigt, lange nachdem das Brett laengst woanders stand) hoert damit
auf, Kanon-Verhalten zu sein.

Umsetzung (SectionConsumers.WachzoneDecisions, direkt vor dem HELD-Gesetz):
wf.Round < space.Round - 1 => kein Kandidat. space.Round ist die eigene
Projektionsuhr (Round = letzte projizierte Event-Runde); Uhr unbekannt
(0) = kein Fenster (Null-Law: ohne Messung wird nicht gefiltert). HELD,
Runden-/Held-Supersede und alle Konsumenten (ReactionOrder, Bridge-Dekoder,
WachzoneHeroFor) bleiben Wort-fuer-Wort unangetastet - das Fenster sitzt
vor der Kandidatenaufnahme, nicht in den Gesetzen dahinter.

Disclosed Separation (Pin p107_watch_fakt_r1_in_r3_verjaehrt): derselbe
Sachverhalt mit Uhr r3 - Wachzone-Feld leer (watch.GUARD=-,
wachHeroFor.GUARD=-), die 3c-Eindringlings-Zeile druckt unveraendert
(3cf.GUARD|s-a|LU|r1) und das Ledger behaelt hero/interact bei r1: die
Trennung ist exakt die regelte - nur die Wachzone-Schiene liest das Fenster,
Praesenz- und Vergeltungs-Wahrheit bleiben zeitlos. (Der Pin beweist auch:
das Fenster, nicht HELD, hat getoetet - der Held steht glaubend weiter in
s-a.) Anker-Runde bleibt die authentifizierte: im-Fenster-Fall druckt die
Zeile |r1|, nicht die Uhr.

Beweis: Probe VOR dem Umbau - null bestehende watchProbe-Vektoren tragen
aeltere Tatsachen, Kanon bit-genau (48215 zahlgleich nach dem Guard); zwei
neue Vektoren p107_watch_fenster_r2_fact_r1_drin (drin: Druck steht,
Anker r1) und p107_watch_fakt_r1_in_r3_verjaehrt (draussen: leer, 3c lebt),
expects record-erkoren und handgeprueft; Zweit-Engine
tools/p107_watch_window_verify.py rows=12 fails=0 (Fenster beide Seiten,
Separation, Null-Uhr, HELD unveraendert, Supersede, r9-Schmerz-Replay mit
r8-drin/r7-draussen-Eligibility). Harness 48225 ALL PASS (48215 zahlgleich
+ 10), alle Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12;
beide Stamp-Zeilen v1.0.12-dev.11.

## P108 dev.12 - Rangier-Skala aus dem echten gedruckten Angriff (F4a, 02.01.)

T.-Ruling (02.01., GO zum Recherche-Hop): "Ja Surge und Keyword beachten.
Das SIND DOCH AUCH GEDRUCKTE WERTE!!!! Generell und allgemein fixen."
Die Rang-/Gate-/Basis-Skala wechselt von Dice.PrintedEv (reine
Wuerfelsumme, surge-frei, keyword-frei) auf Dice.AttackValue: den RAW-Wert
derselben BuildAttackStats-Rechnung, die die Angriffs-Oekonomie schon immer
kennt - gedruckte Wuerfel + Keyword-Zusatzwuerfel (+1 {G}) + Keyword-
Flachzugabe (+1 {H}) + der EXAKT erwartete Surge-Verbrauch ueber die
gedruckte Pip-Verteilung (greedy: erst ein Schaden-, dann ein Ziel-
faehigkeit). Bewusst RAW ohne Paarung/Block/Distanz - PrintedEv war auch
raw; geaendert hat sich nur, WAS ein Angriff Zaehlt, nicht welche Ebene
ihn liest. Text-Faehigkeiten (Verachtung-Freiwuerfel, Bergungs-Ausruestung)
bleiben draussen - ihre Gewichtungstabelle ist die regelte Folgekarte.

Umschaltung an der einen Trichter-Stelle, damit es wirklich "generell"
ist: OrderPlanner.WithEv fuellt die neue Skala in RankEvTotal (vormals
PrintedEvTotal - ehrlicher Name, Compiler-gepruefter Rein-Namen-Flip, an
allen Konsumenten inkl. OverlordFairnessTests), und CommandTiming.
FigurePayloadKey (Befehsladung pro Figur) zieht mit. Damit reiten
fieldMax, Prioritaets-Eff, Tie-Break, Sterbefenster (P54), P59-Sprungtor,
Wachzone-Drohung und Kettenpflicht-Payload alle auf einer Skala.
NICHT umgeschaltet (disclosed, Angriffsoekonomie-Seite, wie im Konzept
vorgesehen): VillainOptions.Angriffswert und Victory.PrintedDamageEv -
deren Goldvektoren bleiben zahlgleich und pinnen die alte Haelfte.

Gleich mit gefixt (toter-Daten-Falle, Klasse ignored-lane): Die Live-
Karten hatten ueberhaupt keine Surge-Zeilen mehr - DataStore.
SetCardTranslations ueberschreibt die surges-Lane WERTFREI mit dem
Sprachoverlay, und die Sprachoverlay-Lane ist in ALLEN 11 Sprachen leer
(gemessen: 0 nicht-leere surges-Karten in En und De; die rohe CardData
traegt sie sehr wohl, 19/20 Schurken-Karten). Ohne Gegenmassnahme waere
das neue Gesetz live dekorativ geblieben. Muster treu kopiert: surgesRaw
cacht die rohe EN-Lane vor dem Ueberschreiben (??= wie traitsEn M14b-C1,
Restore-Passes ueberschreiben den Cache nie zurueck); ToRecord liest erst
die rohe Lane, die Anzeige-Lane `surges` bleibt bit-identisch (kein
Popup-Rendert sich anders). Null-Law: Karten ohne Uebersetzungsdurchlauf
fallen auf `surges` zurueck.

Kanon: Census VOR dem Umbau - in units_core bewegen sich exakt drei Karten
(DG028 Wampa Flachzugabe 4->5, DG045 Rancor +1-G-Wuerfel 14/3->6, DG046
AT-DP +1-G-Wuerfel 7/2->29/6), alle anderen bit-identisch. Getroffene
Kanon-Zeilen: genau die 6 p54-Zeilen der DG046/DG021-Konstellation
(dying_lift, healthy_twin, both_dying: why + basis). Gegenbeweis beider
Baeume mit scratch-Probe auf exakt diesen Fakten: alt AT-DP-Eff 2.80 <
Offizier 3.00 (Kanon wie bisher), neu 58/15 = 3.87 > 3.00 - der Flip ist
pure Arithmetik des gedruckten Keyword-Wuerfels, kein Nebenbefund. Alt-
Engine gegen die neuen Fixtures: reaction_order rot, alle anderen Dateien
gruen - disclosed, sonst nichts. Die
expects record-erkoren + pro Fall
handgeprueft.

Zwei neue Vektoren pinnen das Gesetz an den beiden Getrieben:
p108_surge_liftet_verwundeten_sprung (gedruckte Surge-Zeile "{B}: +2 {H}"
hebt den verletzten Schuetzen von EV 2 auf exakt 11/3 - 5/2x2 = 5 < 13/2
kein Sprung nach altem Mass, 5/2x11/3 = 55/6 >= 13/2 Sprung; das ist
Dengars r9-Fall, gepinnt an gedruckten Daten, nicht an Dengar-Namen) und
p108_flachzugabe_ueberschreitet_grenze (nur das Keyword "+1 {H}" schiebt
den Wampa von 4 auf 5 und ueber die Tor-Linie 65/6; sonst rien). Runner-
Seam dafuer: optionales cards_add im Fall-Dokument (Muster
keyword_rules.json), registriert NUR in die Fall-Katalog-Kopie -
units_core bleibt unangetastet, die Alt-Engine-Counter-Proof-Regel (runner
ignoret den neuen Key) ist erfuellt. Zweit-Engine tools/p108_rank_ev_verify.py
rows=10 fails=0 (alle drei Census-Karten exakt, Flip-Arithmetik, beide
Tor-Kreuzungen beide Seiten, unveraenderte Karte bit-identisch).
WIKI-Satz: "printed damage" ist jetzt definiert als echter gedruckter
Angriffswert inkl. Surge und Keyword-Zugaben. Harness 48237 ALL PASS
(48225 + 12), Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12;
beide Stamp-Zeilen v1.0.12-dev.12.

## P109 dev.13 - Toetbarkeit und Boesewicht-Optionen auf demselben Mass (F4a-Halbzeit, 02.02.)

T.-Rueckfrage zur Konzeptkarte (02.01./02.02.): "Was ist in P66 nun noch
fuer die Ewigkeit... Und: der interne Bedrohungswert, der das kann, soll
verwendet werden." Auf die Restfrage, welche Verbraucher ausserhalb der
Rangschaetzung noch die surgefreie Wuerfelsumme lesen, antwortete T.:
"Ja, beide umstellen." Das sind genau zwei Stellen, beide jetzt auf
Dice.AttackValue (seit P108 eine Trichter-Funktion ueber die vorhandene
BuildAttackStats-Rechnung - kein Zweitrechenwerk):

* Victory.Killable (M9-F6 Erledibarkeits-Tor, traenkt die Eliminate-
  Prioritaet und die sim-geerannten Sieges-Flows): altes Mass war der
  sim/victory.py-Wuerfelsummen-Mirror; der bleibt als
  PrintedDamageEvExact- Familie fuer die sim-Geschichte ungeaendert
  gepinnt, das TOR selbst fragt jetzt, was der gedruckte Angriff wirklich
  kann (Surge-Pips und Keyword-Zugaben mitgezahlt). Die Pool-Aufer ohne
  Kartenkontext (OverlordFocus BasisDice, Bridge-Colorpfad) bleiben bei
  der Wuerfelsumme - in einer Wuerfellane liegen nun einmal nur Wuerfel
  (data-exists law, disclosed).
* VillainOptions.Angriffswert (PickForPosition und PickLive): die
  gedruckten Faehigkeitsoptionen zeigen sich nur streng ueber dem
  Angriffswert; mit dem echten Wert kann der Angriff eine Option
  verbergen, die die Wuerfelsumme durchliess.

Kanon: 12 disclosed Flips in villain_options.json. Elf davon bewegen nur
den attack_value-Account (Vader 14/3->335/54, Kayn 3->34/9, GI 4->175/36,
Palpatine 10/3->47/12, Blaise 8/3->65/18, Terro 17/6->83/18 je Fall), die
Wahl bleibt - die Reach-Ueberlegenheits-Klausel und die Utility-Lane sind
vom Mass unanhaengig und unveraendert. EIN echter Entscheidungsflip:
live_sorin_s4 - Bombardment (kuratiert Value 2, OrderLike, strenges Tor)
sitzt 3/2 < 2 <= 41/18: vorher sichtbar, jetzt verdeckt, weil Sorins
gedruckte '{B}: +1 {H}'-Zeile seinen Angriff ueber die Faehigkeit hebt.
Pure Tor-Arithmetik, Zweit-Engine-Zeile sorin_bombardment_gate_flip.
Alt-Kern gegen neue Tabellen: genau diese 12 rot, alle anderen Dateien
gruen - disclosed, sonst nichts.

Drei neue Gesetz-Pins im victory-Runner (law.p109_*): der Kreuzzug
(Surge-Karte G+Y+'{B}: +2 {H}' = 11/3 ueberschreitet die 3er-Leiste,
Dengars gedruckte Lane), der Status-Zwilling (gesunder Held bleibt
unerreichbar - die Wundstatus-Klausel ist unberuehrt) und der Surge-freie
Zwilling (identische Wuerfel OEHNE gedruckte Zeile bleiben unter der
Leiste - die Surge-Zeile allein ist der Beweger). Diese drei Pins
fingen uebrigends einen Prozessfehler: der erste Umschalt-Skript lief
nach einem cd-Fehler nie an, der Build war gruen, weil er den alten Code
baute - die Pins schlugen Rot, bevor die Kanon-Zahlen die Luege
erzaehlen konnten. Zweit-Engine tools/p108_rank_ev_verify.py wuchs auf
rows=20 fails=0 (alle sechs Boesewicht-Angriffswerte exakt ueber die
Lanes der villains.json-Zeilen, Torflip, Killable-Kreuz). Harness 48240
ALL PASS (48237 + 3 Pins), Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0,
taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.13.

## P110 dev.14 - Aktivierungs-Ausgabe: Assault-Figuren zaehlen doppelt (T.-Frage 02.02.)

T. fragte nach dem P109-Report, ob die Schadensseite der
Aktivierungsreihenfolge den E-Web kennt - Figuren, die pro Aktivierung
MEHRFACH angreifen, machen natuerlich mehr Schaden als Einstreich-Einheiten.
Der Befund: ja, und die App wusste es langst besser als ihre Rechnung. Die
Assault-Zeile ("can perform multiple attack actions each activation",
unbedingt) drucken ueber alle ausgelieferten Sprach-Assets genau vier Karten
(02.11 programmatisch verifiziert, brustriemen-kodiert im Bridge-Keyword):
DG007/DG008 (E-Web, Elite), DG046 (AT-DP), DG071 (IG-88). Der
Aktivierungsplan-Kopf der App verspricht ihnen selbst 2 Angriffsaktionen
(plan.Assault ? 2 : 1) - nur die EV-Rechnung tat so, als kaeme pro
Aktivierung ein Angriff. Das ist derselbe gedruckte-Werte-Fehler, den T.
02.01. generell untersagt hat.

Gesetz: Dice.AttacksPerActivation = 2 fuer gedrucktes Assault, sonst 1;
Dice.ActivationAttackValue = Angriffe x AttackValue (Erwartungswerte sind
pro Angriff additiv, die Rechnung bleibt exakt: zwei Angriffe, jeder mit
vollem Wuerfelpool und eigenen Surges). Alle Aktivierungs-Verbraucher lesen
jetzt die Aktivierungs-Stufe: WithEv/Rang-ENV, Payload-Bedrohung
(FigurePayloadKey), Toetbarkeits-Tor (ein verwundeter Held kassiert beide
Angriffe, bevor die Aktivierung endet), Boesewicht-Optionen-Angriffswert
(IG-88-Popup). Das angreifsweise Duell-Mass (ExpectedDamage pro Paar)
bleibt unangetastet - es beschreibt EINEN Angriff.
AttackValue selbst bleibt die Pro-Angriff-Einheit; der Multiplikator sitzt
in der Trichter-Schicht darueber, nicht in der Wuerfelrechnung.

Fixture-Spiegel (data-exists): units_core DG007 bekam die wirklich
gedruckten Surge-Zeilen ('{B}: Recover 2 {H}' ist kein Schaden, '{B}: +1
{H}' schon) und das Assault-Keyword; DG046 das Assault-Keyword. Hinweis an
eine spaetere Daten-Karte: die units_core-DG046-Lane treibt in den
Keywords sonst noch von der Auslieferung ab (Reach/+3 Accuracy) - bewusst
NICHT stillschweigend nachgezogen, weil andere Gesetze an den Fixture-Lanes
gepinnt sind.

Kanon: EIN Flip, keine Schwaermung. p54_both_dying_seq_canon: der Offizier
verliert seinen WS-Push (Tor 5/2 x EV >= Feldmaximum; das Feldmaximum ist
jetzt der verdoppelte AT-DP 29/3, sein EV reicht gegen das neue Feldmaximum nicht mehr hin) und behaelt seinen R1-Vergeltungs-Push. Gewinner und Reihenfolge
bleiben identisch, die Begruendung ist ehrlicher geworden: der Offizier ist
gegenueber dem verdoppelten AT-DP nicht mehr "schlagstark". Alt-Kern gegen
neue Tabellen: genau diese eine Zeile rot, Rest gruen. Zweit-Engine
rows=26 fails=0 - darin zwei Lehrstuecke: die E-Web-Aktivierung 233/27 ist
die GEGENMESSENE Engine-Wahrheit (beide Engines einigen sich auf 233/54 pro
Angriff; das Kopf-Nachrechnen mit alter Pip-Tabelle lag daneben - pinnt,
wer misst), und der WS-Tor-Flip ist als exakte Bruchrechnung beidseitig
gepinnt (5/2 x EV >= 29/6 alt ja, >= 29/3 neu nein). Harness 48240 ALL
PASS, Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide
Stamp-Zeilen v1.0.12-dev.14.

## P111 dev.15 - Daten-Gleichheit: die AT-DP-Fixtur bekommt ihre Surge-Zeilen (T.-Go 02.02.)

T. wollte zu der angemerkten Fixtur-Drift Genaueres sehen. Der direkte
Vergleich (Lane fuer Lane, gemessen) zeigt: die units_core-DG046 (AT-DP,
kaiserlicher Walker Huge2x3, 16 Leben) spiegelte Name, Groesse, Tempo,
Leben, Wurfart, Angriffswuerfel und Keywords exakt - es fehlte nur die
gedruckte Surge-Lane ('{B}: +1 {H}' und '{B}: Pierce 2'). Meine Meldung
eines Keyword-Drifts (Reach/+3 Accuracy) war ein Messfehler meines eigenen
Scanners, der beim Durchscannen der Kartei das Keywords-Feld der
vorangehenden Karte gegriffen hatte - hiermit zurueckgenommen und
dokumentiert, damit niemand der Geisterbahn hinterherlaeuft.

Go auf die Reparaturkarte: Surge-Lane gespiegelt. Der AT-DP rangiert in
den Testvektoren jetzt mit dem Wert, den das echte Spiel ihm ueber die
Bruecke laengst gibt (155/27 pro Angriff, 310/27 pro Aktivierung - zuvor
29/6/29/3, die Surge-Zeile fehlte ja). Kanon: NULLE Drift, beidseitig
gemessen - neu wie alt gruen. Das ist ehrlich so zu lesen: die Lane fliesst
in die Rechnung (Gegenprobe am Kern: AV springt 29/6 -> 155/27), aber
keine einzige pinnede Zeile haengte an einem Ergebnis, das der hoehere
AT-DP-Wert kippen koennte (er war in allen betroffenen Anordnungen
laengst vorn, der Offizier blieb auch gegen das hoehere Feldmaximum
draussen). Zweit-Engine rows=30 fails=0: neu sind zwei
PARITAETS-Pins, die Fixtur-Lanes programmatisch gegen die ausgelieferte
Kartenzeile pruefen (Keywords ohne das Gurtel-Keyword Assault, Surges
woertlich) - die Drift-Klasse ist damit nicht mehr nur repariert, sondern
gepinnt: wer kuenftig eine Fixtur-Lane von der Auslieferung abtreiben
laesst, sieht rot. Harness 48240 ALL PASS, Gates rc=0, Vollkompil
APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.15.
