#!/usr/bin/env python3
# F2 fixture vectors (hand-shaped events; expects come from --record and are
# hand-verified against the ruled law afterwards, per R-B record discipline).
import json, io

def insert_case(path, case):
    s = io.open(path, encoding='utf-8-sig').read()
    nl = s.endswith('\n')
    s = s.rstrip('\n')
    tail = '\n ]\n}' if 'world_feed' in path else '\n  ]\n}'
    assert s.endswith(tail), repr(s[-12:])
    body = json.dumps(case, indent=2, ensure_ascii=False)
    body = '\n'.join(('  ' + ln) if ln.strip() else ln for ln in body.split('\n'))
    s = s[:-len(tail)] + ',\n' + body + tail + ('\n' if nl else '')
    io.open(path, 'w', encoding='utf-8').write(s)
    print('case added:', case['name'])

WF = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/world_feed.json'
SC = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/section_consumers.json'

def ms(r=1):
    return {"kind": "MissionStart", "round": r,
            "payload": {"objective": "Secure the vault.", "mission": "SD1"}}
def attempt(r, crit=True):
    p = {"entity": "t-9", "section": "s-a", "button": "untersuchen"}
    if crit: p["crit"] = "1"
    return {"kind": "ProbeAttempt", "round": r, "payload": p}
def flip(r, hero):
    return {"kind": "HeroActivated", "round": r, "payload": {"hero": hero}}

# 1: no window -> the next flip collects it (the presser's own token).
insert_case(WF, {
 "name": "p103_attempt_flip_kreditiert",
 "_comment": "F2 (T. 02.01.): windowless objective-critical attempt -> the next HeroActivated flip earns the credit (first-flip law, ruled 'wie bisher'). This IS the failed-attempt case: the event flipped no entity state, no EntityInteract ever arrives - the press alone is the Versuchs-Fakt.",
 "events": [ms(), attempt(2), flip(2, "Jyn Odan")]})
# 2: open window -> immediate credit + obj FACT anchor (VORRANG).
insert_case(WF, {
 "name": "p103_attempt_fenster_vorrang",
 "_comment": "F2: open window credits immediately (P84's window reading), the obj: FACT anchor rides. Vorrang over the flip path.",
 "events": [ms(),
   {"kind": "HeroActivationStart", "round": 2, "payload": {"hero": "Jyn Odan"}},
   attempt(2), flip(2, "Jyn Odan")]})
# 3: no crit flag -> the attempt is a fact but never arms the marker.
insert_case(WF, {
 "name": "p103_attempt_ohne_crit_stumm",
 "_comment": "F2: button presses on NON-critical entities (no crit flag from the table) exist in the stream and move the hash, but objective_actor stays empty - the arming law reads only crit=1.",
 "events": [ms(), attempt(2, crit=False), flip(2, "Jyn Odan")]})
# 4: RoundEnd buries the uncollected arming (history != causation).
insert_case(WF, {
 "name": "p103_attempt_roundend_begraben",
 "_comment": "F2: an arming that found no closer inside its round dies at RoundEnd - exactly the strikePending law. The next round's flip credits nobody.",
 "events": [ms(), attempt(2),
   {"kind": "RoundEnd", "round": 2, "payload": {}}, flip(3, "Jyn Odan")]})
# 5: ObjectiveChange drops the pending with the phase (P43 scope).
insert_case(WF, {
 "name": "p103_attempt_phasen_drop",
 "_comment": "F2: a restated objective ends the old phase's engagement credits - the attempt arming is dropped with the strikes, nobody is credited from the old phase.",
 "events": [ms(), attempt(2),
   {"kind": "ObjectiveChange", "round": 2, "payload": {"objective": "Escape to the transports."}},
   flip(2, "Jyn Odan")]})

# Consumer 1: the Wachzone rail sees the probe - same decision as the flip twin.
insert_case(SC, {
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
 "cards": [{"id": "CARD_G", "name": "Shield Guard", "miniSize": "Small1x1",
            "speed": 4, "health": 3, "attackType": "Ranged",
            "attacks": ["Blue"], "isElite": False}],
 "facts": [["GUARD", "CARD_G", "Shield Guard", "guard", 2]],
 "watchProbe": ["GUARD"]})

# Consumer 2: probe-presence is a TRUE presence fact -> 3c fires (disclosed).
insert_case(SC, {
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
 "cards": [{"id": "CARD_G", "name": "Shield Guard", "miniSize": "Small1x1",
            "speed": 4, "health": 3, "attackType": "Ranged",
            "attacks": ["Blue"], "isElite": False}],
 "facts": [["GUARD", "CARD_G", "Shield Guard", "guard", 2]],
 "watchProbe": ["GUARD"]})
print('done')
