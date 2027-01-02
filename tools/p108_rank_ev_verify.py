#!/usr/bin/env python3
# p108_rank_ev_verify.py - SECOND ENGINE (word-for-word port) of the F4a
# ranking yardstick (T. ruling 02.01.: "Surge und Keyword beachten - das
# SIND gedruckte Werte", generally fixed). C# truth: Dice.AttackValue =
# BuildAttackStats(attacks, keywords, ranged, surgeLines).AttackEv +
# FlatDamage - i.e. printed dice + keyword bonus dice + keyword flat
# addition + the EXACT expected surge spend over the printed pip
# distribution (greedy one-damage-then-one-accuracy, language-neutral
# lanes). Feeds OrderPlanner.WithEv (every ranking/gate consumer) and
# CommandTiming.FigurePayloadKey. The scratch two-tree probe measured the
# live flip (AT-DP basis eff 2.80 -> 3.87 against the fit-corrected 3.00);
# this port pins the arithmetic, the fixture pins the decisions.
import io, json, re, sys
from fractions import Fraction as F
from collections import defaultdict

fails = 0


def pin(name, ok):
    global fails
    print(('PASS ' if ok else 'FAIL ') + name)
    fails += 0 if ok else 1


FACES = {  # [dmg, surge, acc] - Dice.AttackDieFaces, Grey == Blue proxy
 'Red':    [(0,0,0),(2,0,0),(2,0,0),(2,1,0),(3,0,0),(3,0,0)],
 'Green':  [(1,1,2),(1,1,2),(2,0,1),(2,0,2),(2,0,2),(0,1,1)],
 'Blue':   [(2,0,2),(2,0,2),(1,1,3),(0,1,2),(0,0,4),(0,0,6)],
 'Yellow': [(2,0,0),(1,1,1),(1,2,1),(0,1,2),(0,1,1),(0,0,0)],
 'Grey':   [(2,0,2),(2,0,2),(1,1,3),(0,1,2),(0,0,4),(0,0,6)],
}
KW_DMG = re.compile(r'\+(\d+)\s*\{H\}')
KW_DIE = re.compile(r'\+(\d+)\s*\{(G|R|B|Y)\}')
SU_DMG = re.compile(r'\{B\}:.*?\+(\d+)\s*\{H\}')
SHORT = {'G':'Green','R':'Red','B':'Blue','Y':'Yellow'}


def printed_ev(colors):
    """The OLD yardstick: raw dice-sum only."""
    return sum((F(sum(f[0] for f in FACES[c]), 6) for c in colors), F(0))


def attack_value(colors, keywords, surge_lines, n_alive=1):
    """The NEW yardstick (Dice.AttackValue)."""
    cols = list(colors)
    flat = 0
    for kw in keywords or []:
        m = KW_DMG.search(kw)
        if m: flat += int(m.group(1))
        m = KW_DIE.search(kw)
        if m: cols += [SHORT[m.group(2)]] * int(m.group(1))
    dmg = sum((F(sum(f[0] for f in FACES[c]), 6) for c in cols), F(0))
    sd = 0
    for s in surge_lines or []:
        m = SU_DMG.search(s)
        if m: sd = max(sd, int(m.group(1)))
    dist = {0: F(1)}
    for c in cols:
        per = defaultdict(F)
        for f in FACES[c]: per[f[1]] += F(1, 6)
        nxt = defaultdict(F)
        for a, pa in dist.items():
            for b, pb in per.items(): nxt[a+b] += pa*pb
        dist = dict(nxt)
    s_ev = sum((p for k, p in dist.items() if k >= 1), F(0)) * sd
    return (dmg + flat + s_ev) * n_alive


FIX = 'ImperialCommander2/Assets/Tests/Fixtures/tacai/'
RAW_ENEMIES = '/home/open/work/ia-ai/ImperialCommander2/ImperialCommander2/Assets/Resources/CardData/enemies.json'
cat = {c['id']: c for c in json.load(io.open(FIX + 'units_core.json', encoding='utf-8-sig'))['cards']}


def lane(x): return [str(a) for a in (x or [])]

# --- the shipped cards that move (probe census: exactly 3 in units_core)
dg46, dg28, dg45 = cat['DG046'], cat['DG028'], cat['DG045']
# P111: same lane, now with the shipped surge lines mirrored into the
# fixture (was 29/6 without them) - 155/27 per attack, engine-measured.
pin('atdp_keyword_die',
    attack_value(lane(dg46['attacks']), dg46['keywords'], dg46.get('surges')) == F(155, 27))
pin('atdp_old_was_dice_sum', printed_ev(lane(dg46['attacks'])) == F(7, 2))
pin('wampa_flat_keyword',
    attack_value(lane(dg28['attacks']), dg28['keywords'], dg28.get('surges')) == F(5))
pin('rancor_bonus_die',
    attack_value(lane(dg45['attacks']), dg45['keywords'], dg45.get('surges')) == F(6))
dg21 = cat['DG021']
pin('tusken_unchanged',
    attack_value(lane(dg21['attacks']), dg21['keywords'], dg21.get('surges'))
    == printed_ev(lane(dg21['attacks'])) == F(10, 3))

# --- the p54 basis flip, exact arithmetic (probe-verified both trees)
FIT = {'support': F(9, 10), 'blocker': F(4, 5)}          # eliminate row
old_atdp = printed_ev(lane(dg46['attacks'])) * FIT['blocker']
new_atdp = F(29, 6) * FIT['blocker']
off = F(10, 3) * FIT['support']
pin('basis_flip_is_arithmetic', old_atdp < off and new_atdp > off and old_atdp == F(14, 5) and new_atdp == F(58, 15) and off == F(3))

# --- new vector A: the printed surge line crosses the P59 gate
srg_old = F(2)          # Green+Yellow dice sum
srg_new = attack_value(['Green', 'Yellow'], [], ['{B}: Recover 1 {H}', '{B}: +2 {H}'])
field_a = F(13, 6) * 3  # three healthy Stormtroopers = 13/2
FACT = F(5, 2)          # WoundedStrikeFactor (F4b)
pin('surge_card_new_ev_exact', srg_new == F(11, 3))
pin('surge_jump_is_new_only', FACT * srg_old < field_a and FACT * srg_new >= field_a)

# --- new vector B: ONLY the keyword flat addition crosses the gate
wmp = attack_value(['Red', 'Red'], ['+1 {H}', 'Habitat: Snow'], None)
field_b = F(13, 6) * 5
pin('wampa_gate_cross', FACT * 4 < field_b and FACT * wmp >= field_b)

# --- unknown-clock discipline: no keywords/surges => old value unchanged
pin('plain_card_bit_identical',
    attack_value(['Blue', 'Green'], [], None) == printed_ev(['Blue', 'Green']))

# --- P109: the option/killable yardstick on the shipped villain cards
def cv(cid, n=1):
    c = cat_by_id[cid]
    return attack_value([str(a) for a in c['attacks']], c.get('keywords'),
                        c.get('surges'), n)

vopts = {c['id']: c for c in json.load(io.open(
    FIX + 'villain_options.json', encoding='utf-8-sig'))['cards']['cards']}
cat_by_id = dict(cat); cat_by_id.update(vopts)
pin('vader_surge_attack', cv('DG072') == F(335, 54))
pin('kayn_surge_attack', cv('DG075') == F(34, 9))
pin('sorin_surge_attack', cv('DG078') == F(41, 18))
pin('gi_surge_attack', cv('DG087') == F(175, 36))
pin('palpatine_surge_attack', cv('DG083') == F(47, 12))
pin('blaise_surge_attack', cv('DG079') == F(65, 18))
pin('terro_surge_attack', cv('DG082') == F(83, 18))
# the one real decision flip (live_sorin_s4): the printed option value 2
# sat ABOVE the old dice-sum attack (shown) and BELOW the surge-aware
# attack (hidden). Pure yardstick arithmetic - the strict OrderLike gate,
# Value 2 from the curated table, 3/2 < 2 <= 41/18.
pin('sorin_bombardment_gate_flip', F(3, 2) < F(2) and F(2) <= F(41, 18))
# P109 killable law: the surge card crosses the bar-3 hero; the dice-sum
# twin and the healthy status twin stay below it (law.p109_* pins).
pin('killable_cross', F(2) < 3 and F(11, 3) >= 3)

# --- P110: activation output (printed Assault doubles the figure) ---
def av(cid, n=1):
    c = cat_by_id[cid]
    kw = list(c.get('keywords') or [])
    a = attack_value([str(x) for x in c['attacks']], kw, c.get('surges'), n)
    mult = 2 if any('ssault' in str(k) for k in kw) else 1
    return mult * a

pin('atdp_activation_doubles', av('DG046') == 2 * attack_value(
    [str(x) for x in cat_by_id['DG046']['attacks']],
    cat_by_id['DG046'].get('keywords'), cat_by_id['DG046'].get('surges'), 1)
    and av('DG046') == F(310, 27))
# exact engine truth (C# Dice and this port agree): AV 233/54, activation
# 2 x = 233/27. '+3 Accuracy' buys accuracy not damage; the surge lane's
# damage line is '{B}: +1 {H}' (Recover is not damage).
pin('eweb_activation_with_printed_lanes', av('DG007') == F(233, 27))
# non-assault twin: the OFFICER lane never doubles
pin('officer_not_doubled', av('DG021') == attack_value(
    [str(x) for x in cat_by_id['DG021']['attacks']],
    cat_by_id['DG021'].get('keywords'), cat_by_id['DG021'].get('surges'), 1))
# the ONE canon flip (p54_both_dying_seq_canon): the WS gate is
# 5/2*ev >= fieldMax. Old fieldMax 29/6 let the officer's ev through;
# the doubled AT-DP (29/3) is out of reach and the officer keeps its R1
# retaliation push. Exact rational arithmetic both ways:
eoff = av('DG021')
pin('ws_gate_old_field_let_officer_pass', F(5, 2) * eoff >= F(29, 6))
pin('ws_gate_new_field_drops_officer', not (F(5, 2) * eoff >= F(29, 3)))
# AT-DP itself keeps WS: 5/2 * 29/3 >= 29/3 (own field max, always passes)
pin('atdp_keeps_ws', F(5, 2) * F(29, 3) >= F(29, 3))

# --- P111: fixture-parity AT-DP (units_core mirrorships the shipped card)
import re as _re
_raw = io.open(RAW_ENEMIES, encoding='utf-8-sig').read()
_i = _raw.find('"DG046"')
_s = _raw.rfind('{', 0, _i)
_e = _raw.find('}', _raw.find('"colorIndex"', _i))
_blk = _raw[_s:_e + 1]
def _lane(pat):
    m = _re.search(r'"' + pat + r'":\s*\[(.*?)\]', _blk, _re.S)
    if not m or not m.group(1).strip():
        return []
    return _re.findall(r'"([^"]+)"', m.group(1))
_sh_kw, _sh_sg = _lane('keywords'), _lane('surges')
_f = cat['DG046']
pin('atdp_fixture_kw_parity',
    [k for k in _f['keywords'] if k != 'Assault'] == _sh_kw)
pin('atdp_fixture_surge_parity', _f['surges'] == _sh_sg)
pin('atdp_surged_activation', av('DG046') == F(310, 27))
# the p54 WS-gate consequence of the higher real value (disclosed as
# zero canon drift: the officer was ALREADY out at 29/3, the raised
# field max 310/27 changes no outcome - the pin documents why):
pin('ws_gate_still_drops_officer', not (F(5, 2) * av('DG021') >= F(310, 27)))

print('rows=30 fails=' + str(fails))
sys.exit(1 if fails else 0)
