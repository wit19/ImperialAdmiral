#!/usr/bin/env python3
# p105_dyn_position_verify.py - SECOND ENGINE (word-for-word port) of the F3
# position-attach law (CONCEPT_wachzone_sections_dengar, T. ruling 02.01.,
# RC4). C# truth: TacticalAIBridge.AddDynamicSectionAnchors (the attach block)
# + SectionTrust.MissionCriticalEntitySections. Offline this replays the law
# over the SHIPPED tables and the real mission files:
#   - row law:   unswapped, Terminal/Token/Crate, entity+section data-exists,
#                section rehome-resolved (taktische_section_rehome.json);
#   - attach:    exactly ONE entity claims the section AND its mission row
#                carries a printed position ("X,Y" in mapEntities) => the
#                dynamic anchor gains HasPosition=true at that spot;
#   - fail-closed: ambiguous sections and missing rows stay section-only.
# Runtime note (disclosed): liveness is a RUNTIME filter (emap.GetEntity !=
# null) the offline replay cannot decide - a section that is statically
# ambiguous here can still attach at runtime once the other entity left the
# board. That direction is safe: the offline set below is the floor, never a
# ceiling; an attach never happens on an entity the live map does not carry.
import json, os, sys, glob
from collections import defaultdict

ROOT = os.path.join(os.path.dirname(__file__), '..',
                    'ImperialCommander2', 'Assets', 'Resources')


def load(p):
    return json.load(open(p, encoding='utf-8-sig'))


crit = load(os.path.join(ROOT, 'Languages', 'En', 'tactical_mission_critical.json'))
rehome = load(os.path.join(ROOT, 'Data', 'taktische_section_rehome.json'))

rh = defaultdict(dict)
for row in rehome['rows']:
    r = dict(zip(rehome['columns'], row))
    rh[r['missionFile']][r['entityGuid'].lower()] = r['sectionGuid']

# the F3 map: mission -> section -> [entity guids claiming it]
claims = defaultdict(lambda: defaultdict(list))
for m in crit['missions']:
    f = m.get('file', '')
    for e in (m.get('criticalEntities') or []):
        if not isinstance(e, dict):
            continue
        if e.get('runtimeSwapped'):
            continue                                   # row law: unswapped
        if e.get('entityType') not in ('Terminal', 'Token', 'Crate'):
            continue                                   # row law: type
        g = (e.get('entity') or '').strip().lower()
        sec = e.get('section') or ''
        if not g or not sec:
            continue                                   # data-exists
        claims[f][rh[f].get(g, sec)].append(g)         # rehome-resolved

# shipped mission files -> printed positions (authored review copy)
pos = {}
for p in glob.glob(os.path.join(ROOT, '**', '*.json'), recursive=True):
    if 'Languages' in p or os.sep + 'Data' + os.sep in p:
        continue
    try:
        d = load(p)
    except Exception:
        continue
    if isinstance(d, dict) and isinstance(d.get('mapEntities'), list):
        m = {}
        for e in d['mapEntities']:
            if isinstance(e, dict):
                g = (e.get('GUID') or e.get('guid') or '').lower()
                ep = e.get('entityPosition')
                if g and isinstance(ep, str) and ',' in ep:
                    x, y = ep.split(',', 1)
                    try:
                        m[g] = (float(x), float(y))
                    except ValueError:
                        pass
        pos.setdefault(os.path.basename(p).lower(), m)

fails = 0
singles = attachable = ambiguous = 0
missing = []
for f, secs in claims.items():
    mp = pos.get(f.lower(), {})
    for sec, gids in secs.items():
        uniq = sorted(set(gids))
        if len(uniq) > 1:
            ambiguous += 1
            continue                                   # fail-closed: section-only
        singles += 1
        if uniq[0] in mp:
            attachable += 1
        else:
            missing.append(f + ' sec=' + sec[:8] + ' ent=' + uniq[0][:8])
if missing:
    fails += 1
    print('FAIL data-exists: single-claim sections without printed position:')
    for x in missing[:12]:
        print('   ', x)

# HOTH3 law-shape showcase (the playtest mission): after F1 rehome, Section 4
# statically holds TWO terminals (Green authored, Blue rehomed) - ambiguous,
# stays section-only offline; at runtime the flip law removes the completed
# one and Blue (printed 1070,950) attaches. Pin the offline side honestly.
h3 = claims.get('HOTH3.json', {})
s4 = [g for s, gids in h3.items() if s.startswith('c52dcc75') for g in set(gids)]
ok = len(s4) == 2
print(('PASS ' if ok else 'FAIL ') + 'hoth3_section4_statically_ambiguous',
      '(runtime liveness decides the attach)')
fails += 0 if ok else 1

# the rehome twin-law: every single-claim section resolves through the SAME
# rehome rows F1 shipped (no side channel): rehome rows only NARROW sections.
ok2 = all(s != '11111111-1111-1111-1111-111111111111'
          or all(g not in rh.get(f, {}) for g in gids)
          for f, secs in claims.items() for s, gids in secs.items())
print(('PASS ' if ok2 else 'FAIL ') + 'bucket_only_for_unrehomed_entities')
fails += 0 if ok2 else 1

print(f'rows={singles} single-claim sections, {attachable} attachable '
      f'(data-exists floor), {ambiguous} statically ambiguous (fail-closed)')
print('fails=' + str(fails))
sys.exit(1 if fails else 0)
