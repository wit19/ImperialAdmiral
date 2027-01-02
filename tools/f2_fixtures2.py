#!/usr/bin/env python3
# Re-insert the two F2 consumer cases at the fixture's own indent style and
# graft the hand-verified expect blocks from the record sidecar.
import json, io

P = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/section_consumers.json'
CARD = [{"id": "CARD_G", "name": "Shield Guard", "miniSize": "Small1x1",
         "speed": 4, "health": 3, "attackType": "Ranged",
         "attacks": ["Blue"], "isElite": False}]
FACTS = [["GUARD", "CARD_G", "Shield Guard", "guard", 2]]

C1 = {
 "name": "sd_wachzone_probe_attempt",
 "_comment": "F2 (T. 02.01.): the clone of sd_wachzone_held driven by a ProbeAttempt instead of an EntityInteract - the Wachzone decision, Rank key and anchor come out the SAME: the press is Wachzone material exactly like the flip (window VORRANG path).",
 "events": [
   {"kind": "MissionStart", "round": 1, "payload": {"objective": "Secure the vault.", "priorityTarget": "REBEL", "roundLimit": 8, "mission": "SD1"}},
   {"kind": "SectionActivated", "round": 1, "payload": {"section": "s-a", "name": "Relay Hall"}},
   {"kind": "SectionActivated", "round": 1, "payload": {"section": "s-b", "name": "Outer Bay"}},
   {"kind": "Spawn", "round": 1, "payload": {"group": "GUARD", "size": 2, "section": "s-a"}},
   {"kind": "HeroActivationStart", "round": 2, "payload": {"hero": "LU"}},
   {"kind": "ProbeAttempt", "round": 2, "payload": {"section": "s-a", "entity": "t-9", "button": "untersuchen", "crit": "1"}},
   {"kind": "HeroActivated", "round": 2, "payload": {"hero": "LU"}}],
 "deploySeeds": {"GUARD": ["s-a"]},
 "critical": ["s-a"],
 "cards": CARD,
 "facts": FACTS,
 "watchProbe": ["GUARD"]}

C2 = {
 "name": "sd_3c_probe_presence",
 "_comment": "F2 (disclosed): an attempt is a TRUE presence fact - hero factually at the entity pressing. Same round as the SectionActivated + fresh seeded spawn, the Eindringling fact 3c fires. Pre-F2 the same mission had NO hero fact leg here (state never flipped).",
 "events": [
   {"kind": "MissionStart", "round": 1, "payload": {"objective": "Secure the vault.", "priorityTarget": "REBEL", "roundLimit": 8, "mission": "SD1"}},
   {"kind": "SectionActivated", "round": 1, "payload": {"section": "s-a", "name": "Relay Hall"}},
   {"kind": "Spawn", "round": 1, "payload": {"group": "GUARD", "size": 2, "section": "s-a"}},
   {"kind": "ProbeAttempt", "round": 1, "payload": {"section": "s-a", "entity": "t-9", "button": "untersuchen", "crit": "1"}},
   {"kind": "HeroActivated", "round": 1, "payload": {"hero": "LU"}}],
 "deploySeeds": {"GUARD": ["s-a"]},
 "critical": ["s-a"],
 "cards": CARD,
 "facts": FACTS,
 "watchProbe": ["GUARD"]}

def block(case, indent):
    body = json.dumps(case, indent=2, ensure_ascii=False)
    pad = ' ' * indent
    return '\n'.join(pad + ln for ln in body.split('\n'))

s = io.open(P, encoding='utf-8-sig').read()
nl = s.endswith('\n'); s = s.rstrip('\n')
tail = '\n  ]\n}'
assert s.endswith(tail), repr(s[-12:])
ins = ',\n' + block(C1, 4) + ',\n' + block(C2, 4) + tail + ('\n' if nl else '')
s = s[:-len(tail)] + ins
io.open(P, 'w', encoding='utf-8').write(s)

# graft the hand-verified expects from the record sidecar
rec = json.load(open('ImperialCommander2/Assets/Tests/Fixtures/tacai/section_consumers_record.json', encoding='utf-8-sig'))
s = io.open(P, encoding='utf-8-sig').read()
nl = s.endswith('\n')
d = json.loads(s)
hit = 0
for c in d['cases']:
    if c['name'] in (C1['name'], C2['name']):
        c['expect'] = rec[c['name']]; hit += 1
assert hit == 2
io.open(P, 'w', encoding='utf-8').write(
    json.dumps(d, indent=2, ensure_ascii=False) + ('\n' if nl else ''))
print('done')
