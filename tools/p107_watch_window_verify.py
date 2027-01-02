#!/usr/bin/env python3
# p107_watch_window_verify.py - SECOND ENGINE (word-for-word port) of the F5
# Wachzone freshness window (T. ruling 02.01., CONCEPT_wachzone_sections_
# dengar D1). C# truth: SectionConsumers.WachzoneDecisions -
#   if (space.Round > 0 && wf.Round < space.Round - 1) continue;
# ahead of the HELD law and the round/hero supersede. The window filters
# ONLY this lane: the space ledger and the 3c Eindringling rail keep the
# fact at any age. Exact replay of the A/B fixture boards.
import sys

fails = 0


def pin(name, ok):
    global fails
    print(('PASS ' if ok else 'FAIL ') + name)
    fails += 0 if ok else 1


def wachzone_pushes(facts, hero_section, space_round, guard_groups):
    """facts: list of (hero, section, round) WachzoneFacts rows."""
    out = {}
    for (hero, sec, rnd) in facts:
        if space_round > 0 and rnd < space_round - 1:      # F5 window
            continue
        if hero_section.get(hero) != sec:                   # HELD law
            continue
        best = out.get(guard_groups)                        # single probe group
        if best is not None:
            if rnd < best[2]:
                continue
            if rnd == best[2] and hero >= best[0]:
                continue
        out[guard_groups] = (hero, sec, rnd)
    return out


def three_c(facts, activated_same_round, spawns):
    """3c rail: NO window - presence fact fires at its authored round."""
    rows = []
    for (round_, sec) in activated_same_round:
        heroes = sorted({h for (h, s, r) in facts if r == round_ and s == sec})
        for g, gr, seeds in spawns:
            if gr == round_ and sec in seeds:
                for h in heroes:
                    rows.append(f"{g}|{sec}|{h}|r{round_}")
    return rows


FACTS = [("LU", "s-a", 1)]                    # the probe-credited r1 fact
HERO = {"LU": "s-a"}                          # HELD: LU still anchored in s-a
SPAWNS = [("GUARD", 1, ["s-a"])]
ACT = [(1, "s-a")]

# A: clock r2 -> in window, push stands, anchor round r1
a = wachzone_pushes(FACTS, HERO, 2, "GUARD")
pin('window_r2_push_stands', a.get("GUARD") == ("LU", "s-a", 1))
pin('three_c_in_window', three_c(FACTS, ACT, SPAWNS) == ["GUARD|s-a|LU|r1"])

# B: clock r3 -> fact verjährt: no Wachzone row; 3c and the ledger UNTOUCHED
b = wachzone_pushes(FACTS, HERO, 3, "GUARD")
pin('window_r3_fact_dropped', "GUARD" not in b)
pin('three_c_survives_window', three_c(FACTS, ACT, SPAWNS) == ["GUARD|s-a|LU|r1"])
pin('separation_only_wachzone_lane', "GUARD" not in b and three_c(FACTS, ACT, SPAWNS))

# unknown clock (Round 0) = no window (Null-Law)
z = wachzone_pushes(FACTS, HERO, 0, "GUARD")
pin('null_clock_no_filter', z.get("GUARD") == ("LU", "s-a", 1))

# HELD still decides INSIDE the window: hero moved away -> silent anyway
moved = dict(HERO); moved["LU"] = "s-z"
pin('held_unchanged_in_window', "GUARD" not in wachzone_pushes(FACTS, moved, 2, "GUARD"))

# supersede unchanged: newer fact in window wins, equal round -> lower hero
f2 = FACTS + [("AZB", "s-a", 2)]
sup = wachzone_pushes(f2, {"LU": "s-a", "AZB": "s-a"}, 2, "GUARD")
pin('supersede_newer_wins', sup.get("GUARD") == ("AZB", "s-a", 2))

# the r9 pain replay (playtest 02.01.): machinery facts from r2..r8 feed the
# Wachzone lane at r9 only while <= r8 old; the whole stale tail dies -
# one fresh probe (r9) still pushes.
tail = [(f"H{i}", "s-a", i) for i in range(2, 8)] + [("JYN", "s-a", 9)]
hero_map = {h: "s-a" for h, _, _ in tail}
w9 = wachzone_pushes(tail, hero_map, 9, "GUARD")
pin('r9_only_fresh_facts_push', w9.get("GUARD") == ("JYN", "s-a", 9))
pin('r8_fact_still_in_window',
    wachzone_pushes(tail + [("MAX", "s-a", 8)],
                    dict(hero_map, MAX="s-a"), 9, "GUARD").get("GUARD") == ("JYN", "s-a", 9)
    )  # newest still wins; without JYN the r8 fact must be ELIGIBLE:
pin('r8_fact_eligible_alone',
    wachzone_pushes([("MAX", "s-a", 8)], {"MAX": "s-a"}, 9, "GUARD").get("GUARD")
    == ("MAX", "s-a", 8))
pin('r7_fact_died_at_r9', "GUARD" not in wachzone_pushes(
    [("OLD", "s-a", 7)], {"OLD": "s-a"}, 9, "GUARD"))

print('rows=12 fails=' + str(fails))
sys.exit(1 if fails else 0)
