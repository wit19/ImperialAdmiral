#!/usr/bin/env python3
# p106_wounded_factor_verify.py - SECOND ENGINE (word-for-word port) of the
# F4b wounded-strike factor (T. ruling 02.01., CONCEPT_wachzone_sections_
# dengar D2b). C# truth: OrderPlanner.WoundedStrikeFactor = 5/2 feeding
# DyingWindow (P54, and through it the P68 verdict overlay) and the P59 jump
# gate (ReactionOrder). The factor sits on the OWN side of the yardstick,
# so 2.0 -> 5/2 LOWERS the bar: own EV >= two-fifths of the field max.
# Printed EVs are re-derived here from the shipped card files with the exact
# die faces of Dice.AttackDieFaces (mean damage per face) - no estimates.
import io, re, sys
from fractions import Fraction

CORE = 'ImperialCommander2/Assets/Scripts/TacticalAI/Core'


def faces():
    s = io.open(CORE + '/Dice.cs', encoding='utf-8-sig').read()
    block = s[s.index('AttackDieFaces'):s.index('Grey:')]
    # the literal declares Red, Green, Blue, Yellow IN ORDER, 6 faces each
    rows = [tuple(int(x) for x in r.split(','))
            for r in re.findall(r'new\[\] \{ ([0-9, ]+) \}', block)]
    assert len(rows) == 24, len(rows)
    return {c: [list(t) for t in rows[i * 6:(i + 1) * 6]]
            for i, c in enumerate(('Red', 'Green', 'Blue', 'Yellow'))}


FACES = faces()


def printed_ev(colors, n_alive=1):
    ev = Fraction(0)
    for c in colors:
        f = FACES[c]
        ev += sum(Fraction(x[0]) for x in f) / len(f)
    return ev * n_alive


def attacks_of(cid, files):
    for f in files:
        s = io.open(f, encoding='utf-8-sig').read()
        m = re.search(r'"id":\s*"' + cid + r'".*?"attacks":\s*\[([^\]]*)\]', s, re.S)
        if m:
            return [x.strip().strip('"') for x in m.group(1).split(',') if x.strip().strip('"')]
    raise KeyError(cid)


CARDS = ['ImperialCommander2/Assets/Resources/CardData/enemies.json',
         'ImperialCommander2/Assets/Resources/CardData/villains.json']
DG001 = printed_ev(attacks_of('DG001', CARDS))          # Sturmtruppen 1 fig
DG014 = printed_ev(attacks_of('DG014', CARDS))          # AT-ST (p54 field)
DG023 = printed_ev(attacks_of('DG023', CARDS))          # Schnee per figure
DG077 = printed_ev(attacks_of('DG077', CARDS))          # Dengar
DG078 = printed_ev(attacks_of('DG078', CARDS))          # Sorin

OLD, NEW = Fraction(2), Fraction(5, 2)


def strike(ev, field_max, factor):
    return factor * ev >= field_max


fails = 0


def pin(name, ok):
    global fails
    print(('PASS ' if ok else 'FAIL ') + name)
    fails += 0 if ok else 1


# printed EVs match the concept's measured r9 table exactly
pin('ev_table', DG001 == Fraction(13, 6) and DG014 == Fraction(29, 6)
    and DG077 == Fraction(2) and DG078 == Fraction(3, 2)
    and DG023 == Fraction(13, 6))

# 1) the p54 vector flip (reaction_order.json, disclosed 02.01.): the low-EV
#    wounded group failed at 2x (13/3 < 29/6) and lifts at 2.5x (65/12 >= 29/6)
pin('p54_flip_direction',
    not strike(DG001, DG014, OLD) and strike(DG001, DG014, NEW))

# 2) r9 board (field max = 3-figure Schnee 3x13/6 = 13/2): Dengar stays
#    frozen out by the EV SCALE under BOTH readings (2.5*2 = 5 < 6.5) - the
#    factor alone cannot lift him, F4a (surge/keyword-aware EV) is the lever.
field9 = DG023 * 3
pin('dengar_frozen_out_by_ev_scale',
    not strike(DG077, field9, OLD) and not strike(DG077, field9, NEW))

# 3) nobody NEW qualifies on the r9 board (concept, measured): Sorin 2.5x1.5
#    = 3.75 < 6.5; the full-health Schnee and LK-E passed at 2x already.
pin('r9_nobody_new',
    not strike(DG078, field9, NEW)
    and strike(DG023 * 3, field9, OLD)      # Schnee passed under BOTH
    and strike(DG023 * 3, field9, NEW))

# 4) threshold law: qualification bar = fieldMax/factor -> 1/2 to 2/5
bar = field9 * Fraction(2, 5)                       # 2.6 at r9 field 6.5
pin('threshold_halves_to_fifths',
    strike(bar, field9, NEW)                        # at the bar: passes
    and not strike(bar, field9, OLD)                # old bar was 3.25
    and not strike(bar - 1, field9, NEW))           # a point under: no

# 5) monotonicity: the factor on the own side can only ADD passers, never
#    remove them (effect direction disclosed: this factor ALONE jumps MORE).
ok = True
for ev in range(0, 61):
    for fm in range(1, 61):
        e, f = Fraction(ev, 6), Fraction(fm, 6)
        if strike(e, f, OLD) and not strike(e, f, NEW):
            ok = False
pin('monotone_only_more_jumps', ok)

print('rows=6 fails=' + str(fails))
sys.exit(1 if fails else 0)
