#!/usr/bin/env python3
# F4a law vectors (T. ruling 02.01. "Surge und Keyword beachten - das sind
# gedruckte Werte, generell fixen"). Expect blocks get grafted from the
# record sidecar afterwards and are hand-verified law-by-law against
# tools/p108_rank_ev_verify.py (second engine). reaction_order.json style:
# indent=2, case blocks padded 4.
import json, io

P = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/reaction_order.json'

SRG = {"id": "DGSRG", "name": "Surge Gunner", "miniSize": "Small1x1", "speed": 4,
       "health": 2, "attackType": "Melee", "attacks": ["Green", "Yellow"],
       "keywords": [], "isElite": False, "defense": ["Black"],
       "surges": ["{B}: Recover 1 {H}", "{B}: +2 {H}"], "cost": 3,
       "characterType": "Imperial"}

def events(a, b, size_b):
    return [
      {"kind": "MissionStart", "round": 1, "payload": {"objective": "Defeat the rebels.", "priorityTarget": "Rebel", "roundLimit": -1, "mission": "p108", "missionType": "Story"}},
      {"kind": "Spawn", "round": 1, "payload": {"group": a, "size": 1, "name": "Gunner"}},
      {"kind": "Spawn", "round": 1, "payload": {"group": b, "size": size_b, "name": "Field"}},
    ]

A = {
 "name": "p108_surge_liftet_verwundeten_sprung",
 "_comment": ("F4a (T. 02.01.): the same wounded-card jump gate, printed surge line "
  "included. The gunner's printed dice (G+Y) alone give EV 2 - 5/2 x 2 = 5 < 13/2, "
  "NO jump under the old surge-free yardstick; its printed surge line '{B}: +2 {H}' "
  "is exact EV 11/3 (pip law) and 5/2 x 11/3 = 55/6 >= 13/2 - it jumps. Field max "
  "is the healthy 3-figure Guard (13/6 x 3 = 13/2). This is the Dengar case of "
  "playtest 02.01. r9, pinned on printed data."),
 "round": 3, "skill": 4, "seed": 4711, "posture": "eliminate", "counter": None,
 "cards_add": {"cards": [SRG]},
 "events": events("SRG", "HEAVY", 3),
 "groups": [
   {"id": "SRG", "card": "DGSRG", "index": 0, "name": "Gunner", "pattern": "aggressive", "n_alive": 1, "vitality": "1/2"},
   {"id": "HEAVY", "card": "DG001", "index": 1, "name": "Field", "pattern": "aggressive", "n_alive": 3, "vitality": "1"}],
 "pending": ["HEAVY", "SRG"]}

B = {
 "name": "p108_flachzugabe_ueberschreitet_grenze",
 "_comment": ("F4a keyword half pinned as an ISOLATED law (T. 02.01.: keywords are "
  "printed values too): the Wampa's printed keyword lane carries '+1 {H}' - a flat "
  "damage addition. Old yardstick: EV 4, gate 5/2 x 4 = 10 < 65/6 -> no jump. New: "
  "EV 5 (dice 4 + flat 1), 5/2 x 5 = 25/2 >= 65/6 -> jump. Field is five healthy "
  "Guards (13/6 x 5 = 65/6). Nothing but the keyword line moved this ruling."),
 "round": 3, "skill": 4, "seed": 4711, "posture": "eliminate", "counter": None,
 "events": events("WMP", "FLD", 5),
 "groups": [
   {"id": "WMP", "card": "DG028", "index": 0, "name": "Wampa", "pattern": "aggressive", "n_alive": 1, "vitality": "1/2"},
   {"id": "FLD", "card": "DG001", "index": 1, "name": "Field", "pattern": "aggressive", "n_alive": 5, "vitality": "1"}],
 "pending": ["FLD", "WMP"]}

def block(case, indent):
    body = json.dumps(case, indent=2, ensure_ascii=False)
    pad = ' ' * indent
    return '\n'.join(pad + ln for ln in body.split('\n'))

s = io.open(P, encoding='utf-8-sig').read()
nl = s.endswith('\n'); s = s.rstrip('\n')
tail = '\n  ]\n}'
assert s.endswith(tail), s[-30:]
s = s[:-len(tail)] + ',\n' + block(A, 4) + ',\n' + block(B, 4) + tail + ('\n' if nl else '')
io.open(P, 'w', encoding='utf-8').write(s)
print('inserted p108 A+B')
