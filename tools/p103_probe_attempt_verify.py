#!/usr/bin/env python3
# p103_probe_attempt_verify.py - SECOND ENGINE (word-for-word port) of the
# F2 objective-actor arming law (CONCEPT_wachzone_sections_dengar, T. ruling
# 02.01.). The C# truth: WorldEventVector.cs (case "ProbeAttempt" + the
# objectiveActorPending collection in HeroActivated + RoundEnd/ObjectiveChange
# burial) and SectionSpace.cs (ProbeAttempt falls through to EntityInteract).
# Three-engine agreement: C# vector, C# gate/harness pins, this port.
# Decision-parity law, real numbers only - the pins below are the hand-
# verified world_feed/section_consumers expectations from 02.01.
import sys

BUCKET = "11111111-1111-1111-1111-111111111111"


def vector_actor_law(events):
    """Port of the objective-actor lane of WorldEventVector.Project."""
    objective, actor, actor_round = "", "", 0
    hero_window = None
    pending = False          # objectiveActorPending
    strike_pending = False   # kept: ObjectiveChange drops BOTH together
    for e in events:
        k, p, r = e["kind"], e.get("payload", {}), e["round"]
        if k == "MissionStart":
            objective = p.get("objective", objective)
        elif k == "ObjectiveChange":
            objective = p.get("objective", objective)
            actor = hero_window if hero_window else ""   # P84 window-only credit
            actor_round = r if actor else 0
            strike_pending = False                        # P43 phase scope
            pending = False                               # F2: same scope
        elif k == "HeroActivationStart":
            hero_window = p.get("hero", hero_window)      # one window opens
        elif k == "ProbeAttempt":
            if p.get("crit") == "1":
                if hero_window is not None:               # VORRANG, direct credit
                    actor, actor_round = hero_window, r
                else:
                    pending = True                        # the flip collects
        elif k == "HeroActivated":
            if strike_pending:
                actor, actor_round = p.get("hero", ""), r
                strike_pending = False
            if pending:                                   # F2 collection
                actor, actor_round = p.get("hero", ""), r
                pending = False
            if hero_window == p.get("hero"):
                hero_window = None                        # his turn ends
        elif k == "RoundEnd":
            strike_pending = False
            pending = False                               # burial: history !=
    return actor                                          #                      causation


def space_presence_law(events):
    """Port of the SectionSpace fall-through: ProbeAttempt rides the
    EntityInteract law - window VORRANG else buffer to the next flip of the
    same round; the credited interaction is a TRUE presence fact (3c leg)."""
    interactions = []          # (hero, entity, section, round)
    pending = []               # buffered windowless observations
    window = None
    round_now = 0
    for e in events:
        k, p, r = e["kind"], e.get("payload", {}), e["round"]
        round_now = r
        if k == "HeroActivationStart":
            window = p.get("hero")
        elif k in ("ProbeAttempt", "EntityInteract"):
            sec, ent = p.get("section", ""), p.get("entity", "")
            if not sec:
                continue
            if window is not None:
                interactions.append((window, ent, sec, r))     # VORRANG
            else:
                pending.append((ent, sec, r))
        elif k == "HeroActivated":
            hero = p.get("hero")
            due = [x for x in pending if x[2] == r]            # same-round rule
            for ent, sec, _ in due:
                interactions.append((hero, ent, sec, r))
            pending = [x for x in pending if x[2] != r]
            window = None
        elif k == "RoundEnd":
            pending = []                                       # history != causation
    return interactions


def three_c(interactions, activated_same_round, spawns):
    """Port of ThreeCFacts over the interaction list (the disclosed leg:
    probe-presence counts like a flip-presence)."""
    out = []
    for (round_, sec) in activated_same_round:
        heroes = sorted({h for (h, _, s, r) in interactions if r == round_ and s == sec})
        for g, gr, seeds in spawns:
            if gr == round_ and sec in seeds:
                for h in heroes:
                    out.append(f"{g}|{sec}|{h}|r{round_}")
    return out


CASES = []


def case(name, events, actor=None, inter=None, c3=None):
    CASES.append((name, events, actor, inter, c3))


MS = {"kind": "MissionStart", "round": 1, "payload":
      {"objective": "Secure the vault.", "priorityTarget": "REBEL", "roundLimit": 8, "mission": "SD1"}}


def att(r, crit=True, sec="s-a", ent="t-9"):
    p = {"entity": ent, "section": sec, "button": "untersuchen"}
    if crit:
        p["crit"] = "1"
    return {"kind": "ProbeAttempt", "round": r, "payload": p}


case("flip_kreditiert", [MS, att(2),
     {"kind": "HeroActivated", "round": 2, "payload": {"hero": "Jyn Odan"}}], actor="Jyn Odan")
case("fenster_vorrang", [MS,
     {"kind": "HeroActivationStart", "round": 2, "payload": {"hero": "Jyn Odan"}},
     att(2), {"kind": "HeroActivated", "round": 2, "payload": {"hero": "Jyn Odan"}}], actor="Jyn Odan")
case("ohne_crit_stumm", [MS, att(2, crit=False),
     {"kind": "HeroActivated", "round": 2, "payload": {"hero": "Jyn Odan"}}], actor="")
case("roundend_begraben", [MS, att(2),
     {"kind": "RoundEnd", "round": 2, "payload": {}},
     {"kind": "HeroActivated", "round": 3, "payload": {"hero": "Jyn Odan"}}], actor="")
case("phasen_drop", [MS, att(2),
     {"kind": "ObjectiveChange", "round": 2, "payload": {"objective": "Escape to the transports."}},
     {"kind": "HeroActivated", "round": 2, "payload": {"hero": "Jyn Odan"}}], actor="")
# HOTH6 r8 replay (the playtest bug itself): Jyn presses the console, state
# never flips (failed probe), her token flips last in the round -> she IS the
# objective actor; before F2 objActor stayed '' for the whole mission.
case("hoth6_r8_replay", [MS,
     {"kind": "RoundEnd", "round": 7, "payload": {}},
     att(8), {"kind": "HeroActivated", "round": 8, "payload": {"hero": "Jyn Odan"}}], actor="Jyn Odan")
# SectionSpace lane: the attempt becomes an interaction fact via the flip
inter = space_presence_law([MS, att(2),
                            {"kind": "HeroActivated", "round": 2, "payload": {"hero": "Jyn Odan"}}])
INTER_OK = inter == [("Jyn Odan", "t-9", "s-a", 2)]
# 3c on probe presence (sd_3c_probe_presence expectation)
c3 = three_c(
    space_presence_law([MS, att(1), {"kind": "HeroActivated", "round": 1, "payload": {"hero": "LU"}}]),
    [(1, "s-a")], [("GUARD", 1, ["s-a"])])
C3_OK = c3 == ["GUARD|s-a|LU|r1"]

fails = 0
for name, events, actor, _, _ in CASES:
    got = vector_actor_law(events)
    ok = got == actor
    fails += 0 if ok else 1
    print(("PASS " if ok else "FAIL ") + f"p103.{name} actor={got!r} want={actor!r}")
print(("PASS " if INTER_OK else "FAIL ") + "p103.space_flip_credit",
      ("PASS " if C3_OK else "FAIL ") + "p103.3c_probe_presence")
fails += 0 if INTER_OK else 1
fails += 0 if C3_OK else 1
print(f"rows={len(CASES) + 2} fails={fails}")
sys.exit(1 if fails else 0)
