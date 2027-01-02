#!/usr/bin/env python3
# F3 dp_score vectors: RC4 seed-band pin (section-only anchor, HOTH3-r7
# shape) and the F3 data-shape (single live critical entity's printed
# position on the dynamic anchor -> REAL distance decides).
import json, io

P = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/dp_score.json'

def cands():
    return [
        {"guid": "dp-green-3", "name": "DP Green 3", "section": "SEC-S4", "x": 0, "y": 0},
        {"guid": "dp-green-1", "name": "DP Green 1", "section": "SEC-S4", "x": 12, "y": 0},
        {"guid": "dp-strooper-1", "name": "DP Strooper 1", "section": "SEC-S4", "x": 20, "y": 0},
    ]

C1 = {
    "name": "p105_r7_seedband_dyn_section_only",
    "_why": "RC4 pin (HOTH3 r7 playtest 02.01.): the dynamic anchor carries NO position (pre-F3 data shape) - all three DPs in the claimed section tie at anchor=sec, no zone/own claims -> the legacy seed chain decides. This is the defect T. saw (officer at the seed-arbitrary DP); F3 fixes it with data, not with a new law.",
    "seed": 991732, "round": 7,
    "sections": ["SEC-S4"], "edges": [],
    "anchors": [{"guid": "SEC-S4", "section": "SEC-S4", "x": 0, "y": 0, "hasPosition": False}],
    "cands": cands(),
}
# winner from record (seed chain), hand-reviewed after graft.

C2 = {
    "name": "p105_r7_position_gewinnt",
    "_why": "F3 (T. ruling 02.01.): the same section, the same three DPs - now the dynamic anchor carries the printed position of the section's ONE live objective-critical entity (Terminal Blue at 5,0 - the F3 attach). The EXISTING distance stage (CompareScored stage 2, before zone/leash/fresh/seed) decides: DP Green 3 at real distance 5 wins by law, not by seed. dyn=false: the claim now names the entity.",
    "seed": 991732, "round": 7,
    "sections": ["SEC-S4"], "edges": [],
    "anchors": [{"guid": "term-blue", "section": "SEC-S4", "x": 5, "y": 0}],
    "cands": cands(),
    "expect": {
        "_review": "hand-pilled: distances 5 / 7 / 15 to the terminal anchor, stage 2 decides inside the section - winner DP Green 3, decided by dist before seed would ever be reached.",
        "winner": "dp-green-3",
        "anchor": "term-blue",
        "dyn_anchor": False,
        "rows": [
            "DP Green 3|tier=0|anchor=5|zone=-|own=0|fresh=1",
            "DP Green 1|tier=0|anchor=7|zone=-|own=0|fresh=1",
            "DP Strooper 1|tier=0|anchor=15|zone=-|own=0|fresh=1",
        ],
    },
}

s = io.open(P, encoding='utf-8-sig').read()
nl = s.endswith('\n'); s = s.rstrip('\n')
# locate end of score_cases array: first '\n  ]' after '"score_cases"'
i = s.index('"score_cases"')
j = s.index('\n  ]', i)
block = (',\n' + json.dumps(C1, indent=2, ensure_ascii=False) + ',\n'
         + json.dumps(C2, indent=2, ensure_ascii=False))
block = '\n'.join(('  ' + ln) if ln.strip() else ln for ln in block.split('\n'))
s = s[:j] + block + s[j:]
io.open(P, 'w', encoding='utf-8').write(s + ('\n' if nl else ''))
print('inserted 2 cases')
