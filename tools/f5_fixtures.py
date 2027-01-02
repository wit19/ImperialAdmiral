#!/usr/bin/env python3
# F5 freshness-window vectors (T. ruling 02.01.). Facts from the buffer
# path (ProbeAttempt + same-round flip), round advanced by later
# SectionActivated events. Expect blocks get grafted from the record
# sidecar after --record, hand-verified law by law.
import json, io

P = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/section_consumers.json'
CARD = [{"id": "CARD_G", "name": "Shield Guard", "miniSize": "Small1x1",
         "speed": 4, "health": 3, "attackType": "Ranged",
         "attacks": ["Blue"], "isElite": False}]
FACTS = [["GUARD", "CARD_G", "Shield Guard", "guard", 2]]

def base_events():
    return [
      {"kind": "MissionStart", "round": 1, "payload": {"objective": "Secure the vault.", "priorityTarget": "REBEL", "roundLimit": 8, "mission": "SD1"}},
      {"kind": "SectionActivated", "round": 1, "payload": {"section": "s-a", "name": "Relay Hall"}},
      {"kind": "Spawn", "round": 1, "payload": {"group": "GUARD", "size": 2, "section": "s-a"}},
      {"kind": "ProbeAttempt", "round": 1, "payload": {"section": "s-a", "entity": "t-9", "button": "untersuchen", "crit": "1"}},
      {"kind": "HeroActivated", "round": 1, "payload": {"hero": "LU"}},
    ]

A = {
 "name": "p107_watch_fenster_r2_fact_r1_drin",
 "_comment": "F5 (T. 02.01.): the probe happened in r1, the clock now stands in r2 (a NEW section activated) - the fact is in the window (own round + the next), the Wachzone push stands, anchor round r1 printed as authored.",
 "events": base_events() + [
   {"kind": "SectionActivated", "round": 2, "payload": {"section": "s-c", "name": "Far Bay"}}],
 "deploySeeds": {"GUARD": ["s-a"]},
 "critical": ["s-a"],
 "cards": CARD, "facts": FACTS, "watchProbe": ["GUARD"]}

B = {
 "name": "p107_watch_fakt_r1_in_r3_verjaehrt",
 "_comment": "F5 (T. 02.01.): same board, clock in r3 - the r1 fact left the two-round window and no longer moves the Wachzone target (no watch/wachHeroFor row). DISCLOSED separation: the 3c Eindringling line and the space ledger keep printing the fact (entity/position truth untouched) - ONLY the Wachzone lane reads the window. The HELD law alone would have kept the push alive (hero still belief-anchored in s-a); this pin proves the window, not HELD, killed it.",
 "events": base_events() + [
   {"kind": "SectionActivated", "round": 2, "payload": {"section": "s-c", "name": "Far Bay"}},
   {"kind": "SectionActivated", "round": 3, "payload": {"section": "s-d", "name": "Deeper Still"}}],
 "deploySeeds": {"GUARD": ["s-a"]},
 "critical": ["s-a"],
 "cards": CARD, "facts": FACTS, "watchProbe": ["GUARD"]}

def block(case, indent):
    body = json.dumps(case, indent=2, ensure_ascii=False)
    pad = ' ' * indent
    return '\n'.join(pad + ln for ln in body.split('\n'))

s = io.open(P, encoding='utf-8-sig').read()
nl = s.endswith('\n'); s = s.rstrip('\n')
tail = '\n  ]\n}'
assert s.endswith(tail)
s = s[:-len(tail)] + ',\n' + block(A, 4) + ',\n' + block(B, 4) + tail + ('\n' if nl else '')
io.open(P, 'w', encoding='utf-8').write(s)
print('inserted A+B')
