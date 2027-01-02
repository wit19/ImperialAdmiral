#!/usr/bin/env python3
# section_rehome_mine.py - F1 (CONCEPT_wachzone_sections_dengar, T. ruling 02.01.)
#
# Mission files author most entities into the catch-all section
# 11111111-1111-1111-1111-111111111111 ("Start Section"): 356 terminals/
# crates/tokens and 1227 deployment points over 138 shipped missions never
# got a real section. The Wachzone lane, the critical-objective set and the
# DP-distance law then read "whole board = one section" - geometry-blind.
#
# The geometry IS in the data: every mapSection carries its mapTiles with
# absolute entityPositions, and every mapEntity carries its own position.
# This miner re-homes bucket-authored OBJECTS (terminal/crate/token/DP/door)
# into the named section whose TILES own the spot: every tile of a NAMED
# section within T units of the entity votes 1/(d+10) for its section; the
# top section must outweigh the runner-up by FACTOR. Bucket tiles never
# vote (they are the un-authored leftovers - measured nearest-tile poison).
# No named section, no winner, or a too-close second -> the entity stays in
# the bucket (honest unknown; fail-closed, never a guess).
#
# Output: ImperialCommander2/Assets/Resources/Data/taktische_section_rehome.json
#   column table (shape law like taktische_mission_critical.json):
#   columns missionFile/entityGuid/sectionGuid/entityType/entityName.
# Consumers (ONE choke point, hop F1-cs): the feed adapter, DP candidates,
# the critical set and the DP anchors (they carry authored bucket sections
# too - all readers must resolve through the same map or truths diverge).
#
# Determinism: pure function of the shipped mission files, dict order =
# file order, floats only inside the vote weights (fixed format not needed -
# weights never ship). Re-run MUST be byte-identical (controller proof).
import json, re, sys, os, hashlib, collections

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MISSIONS = os.path.join(ROOT, 'ImperialCommander2', 'Assets', 'Resources', 'SagaMissions')
OUT = os.path.join(ROOT, 'ImperialCommander2', 'Assets', 'Resources', 'Data',
                    'taktische_section_rehome.json')

BUCKET = '11111111-1111-1111-1111-111111111111'
# entityType numbers (MapEntityType): Terminal=1 Crate=2 DP=3 Door=6
TYPES = {1: 'terminal', 2: 'crate', 3: 'dp', 6: 'door'}
T = 120.0
FACTOR = 2.0

def load(path):
    s = open(path, encoding='utf-8-sig').read()
    s = re.sub(r',(\s*[}\]])', r'\1', s)   # shipped JSON carries trailing commas
    return json.loads(s)

def pt(s):
    if not s: return None
    try:
        x, y = s.split(',')[:2]
        return float(x), float(y)
    except Exception:
        return None

def mine_mission(path):
    """returns (map entityGUID->sectionGUID, census counters)"""
    d = load(path)
    named_tiles = []                     # (x, y, sectionGUID) of NAMED sections
    named_guids = set()
    for s in (d.get('mapSections') or []):
        g = (s.get('GUID') or '').lower()
        if g == BUCKET or not g: continue
        named_guids.add(g)
        for t in (s.get('mapTiles') or []):
            p = pt(t.get('entityPosition'))
            if p: named_tiles.append((p[0], p[1], g))
    homed = {}
    names = {}
    enames = {}
    cnt = collections.Counter()
    for e in (d.get('mapEntities') or []):
        et = e.get('entityType')
        if et not in TYPES: continue
        cnt['scanned_' + TYPES[et]] += 1
        own = (e.get('mapSectionOwner') or '').lower()
        if own != BUCKET:
            cnt['already_named'] += 1
            continue
        cnt['bucket_' + TYPES[et]] += 1
        if not named_tiles:
            cnt['no_named_sections'] += 1
            continue
        p = pt(e.get('entityPosition'))
        if not p:
            cnt['no_position'] += 1
            continue
        weights = collections.defaultdict(float)
        for (x, y, g) in named_tiles:
            dd = ((p[0]-x)**2 + (p[1]-y)**2) ** 0.5
            if dd <= T:
                weights[g] += 1.0 / (dd + 10.0)
        if not weights:
            cnt['out_of_range'] += 1
            continue
        top = sorted(weights.items(), key=lambda kv: (-kv[1], kv[0]))
        if len(top) > 1 and top[0][1] < FACTOR * top[1][1]:
            cnt['ambiguous'] += 1
            continue
        guid = (e.get('GUID') or '').lower()
        if not guid:
            cnt['no_guid'] += 1
            continue
        homed[guid] = top[0][0]
        names[guid] = e.get('name') or ''
        enames[guid] = et
        cnt['homed_' + TYPES[et]] += 1
    return homed, cnt, names, enames

def main():
    files = []
    for folder in sorted(os.listdir(MISSIONS)):
        dirp = os.path.join(MISSIONS, folder)
        if not os.path.isdir(dirp): continue
        for fn in sorted(os.listdir(dirp)):
            if fn.endswith('.json'):
                files.append((fn, os.path.join(dirp, fn)))
    ids = collections.Counter(fn for fn, _ in files)
    dupes = sorted(k for k, v in ids.items() if v > 1)
    if dupes:
        print('FAIL: duplicate mission file names (table key):', dupes)
        return 1
    rows = []
    total = collections.Counter()
    for fn, path in files:
        homed, cnt, names, enames = mine_mission(path)
        total.update(cnt)
        for guid in sorted(homed):
            rows.append([fn, guid, homed[guid], TYPES[enames[guid]], names[guid]])
    out = {
        '_meta': {
            'file': 'taktische_section_rehome.json',
            'schema': 'tacai.section_rehome/1',
            'generated_by': 'tools/section_rehome_mine.py - regenerate, never hand-edit',
            'note': 'PUBLIC reviewable data (fairness rule, shape law like '
                    'taktische_mission_critical.json): bucket-authored objects '
                    're-homed into their tile-owned named section (F1, '
                    'CONCEPT_wachzone_sections_dengar, T. ruling 02.01.). '
                    'Weighted tile vote inside T=%g, top must outweigh runner-up '
                    'by FACTOR=%g, bucket tiles never vote; no winner = the entity '
                    'stays in the catch-all section (honest unknown). Consumers '
                    'replace ONLY the 11111111- catch-all value: an authored '
                    'named section always wins. Sections/IDs printed for audit.' % (T, FACTOR),
            'catch_all': BUCKET,
            'missions_total': len(files),
            'missions_with_rows': len({r[0] for r in rows}),
            'rows_total': len(rows),
            'census': {k: total[k] for k in sorted(total)},
        },
        'columns': ['missionFile', 'entityGuid', 'sectionGuid', 'entityType', 'entityName'],
        'rows': rows,
    }
    body = json.dumps(out, indent=1, sort_keys=False) + '\n'
    open(OUT, 'w', encoding='utf-8').write(body)
    print('wrote %s' % os.path.relpath(OUT, ROOT))
    print('missions with rows: %d/%d | rows: %d' % (out['_meta']['missions_with_rows'],
                                                    len(files), len(rows)))
    for k in sorted(total): print('  %-24s %d' % (k, total[k]))
    return 0

if __name__ == '__main__':
    sys.exit(main())
