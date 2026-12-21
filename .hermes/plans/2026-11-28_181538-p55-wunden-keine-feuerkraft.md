# P55 Korrektur: Wunden senken niemals die Feuerkraft

> **For Hermes:** Umsetzung selbst (kein Subagent nötig — Hausdisziplin: Vektor-zuerst,
> Record-Diff-Review, QA-Kette, dev-Hop). Freigabe durch T. abwarten.

**Goal:** Alle Stellen entfernen, die Kampfkraft mit Rest-Vitalität skalieren.
Regelfakt (T. 28.11.): Verwundete Einheiten — Imperium UND Rebellen — verlieren
NIEMALS Angriffskraft. Vitalität ist Haltbarkeit und Sterbefenster-Signal, nie
ein Schadens-Skalierer.

**Architektur:** Drei Skalierungs-Stellen auf imperialscher Seite finden (Audit
28.11. abgeschlossen, unten dokumentiert). Held-Seite ist sauber: OverlordFocus
projiziert gedruckte Threat unverändert ("keeps projecting until he is out"),
WoundEconomy x2 hebt nur Ziel-Priorität (Finish-Ökonomie), kein Rabatt.
nAlive-Faktoren (lebende Figuren) sind Figur-Zählung, kein Vitalitäts-Rabatt —
unangetastet. DyingWindow (P54) bleibt: Schwellwert <= 1/4 ist Verwundbarkeits-
Signal, keine Feuerkraft-Skalierung; Feldspitz-Clause liest schon rohen
PrintedEvTotal (FieldMaxEv, OrderPlan.cs:305-312).

**Assumption-Basis (Audit 28.11., Player-42-Anlass):**
1. `Core/OrderPlan.cs:331` — Einsatzwert `body = 1/2 + 1/2 * VitalityFrac`
   (Abnutzungs-Gewicht, §3.3.3-Nr.2b). Folie: verwundete Schwergewichte werden
   in der Basis-Reihenfolge systematisch NACH hinten geplant ("plant langsamer")
   — genau das "zuschauend verrecken"-Muster, das P54 nur im Extremfall (<=1/4)
   abfängt. Zwischen 1/4 und 1/2 Leben: Rabatt ohne Gegenkraft.
2. `Core/OrderPlan.cs:821-823` — Finisher-Schlüssel `PrintedEvTotal * VitalityFrac`
   (finisher_last + P50-Fenster). Folie: der stärkste Schütze wird verfehlt, wenn
   er verwundet ist — ein AT-DP mit 3/16 Leben bleibt gedrucktes Stärkste, wird
   aber nicht als Finisher erkannt.
3. `Core/CommandTiming.cs:202` — `FigurePayloadKey = Dice.PrintedEv(card) * VitalityFrac`
   ("running-on-fumes group is a bad bet"). Folie: Buff-Wert wird mit Wunden
   skaliert. Der wahre Kern (Buff für einen Sterbenden kann verpuffen) ist
   bereits separat gesetzlich abgedeckt: P54 verankert die Kette HINTER den
   Sterbefenster-Empfänger. Dauerhafte Skalierung ist derselbe Denkfehler.
4. Wurzel-Pramisse im CONCEPT §3.3.3-Nr.2b Seiteneffekt: "Stärke-Effizienz-Matrix
   rechnet mit gedrucktem Wert × verbleibender Vitalität — genau wie ein Mensch
   das tut." Diese Begründung ist faktisch falsch und muss ersatzlos raus.

**Falsch formulierte Präzedenz-Belege (mitzubeeren, sonst irrlichtern sie):**
- `Core/OrderPlan.cs:287` Kommentar: "the same VitalityFrac the attrition law
  3.3.3 Nr.2b already reads" — Präzedenz existiert nicht mehr.
- MECHANICS P54-Absatz: "the attrition law 3.3.3 Nr.2b already reads the same
  VitalityFrac" + "attrition DISCOUNTS the Einsatzwert, the Sterbefenster LIFTS"
  — Vorzeichen-Merkung muss umgeschrieben werden (Sterbefenster ist dann die
  EINE Vitalitäts-Wirkung auf die Reihenfolge).
- WIKI-Kapitel "The dying shot fires first": "the strength math already
  discounts a wounded figure by the same fraction" — Satz ist nach P55 falsch.
- CONCEPT §2 P54-Nachtrag betrifft nur die Kette — ok, bleibt.
- Harness/SectionsB und Fixtures mit begründendem Kommentar-Umfeld prüfen.

---

## Schritt-plan

### Task 1: Anti-Pramissen-Vektoren ZUERST (sie müssen jetzt rot sein)

**Files:** Modify `tools/TacticalAiHarness/SectionsB.cs` (Block `order_plan.p55.*`
nach dem p54-Block), Modify `ImperialCommander2/Assets/Tests/Fixtures/tacai/order_plan.json`
(2 neue cases) + `command_timing.json` (1 case).

- SectionsB-Gesetz A (Einsatzwert): identische Karten-Gruppen, gleiche Zone/
  Pattern, eine voll, eine 1/16 Leben. Erwartung NEU: beide Efficiency-Ränge
  GLEICH (Tie -> Index-Kanon), NICHT gesund-vor-verwundet. Heute messbar rot.
- SectionsB-Gesetz B (Finisher): Feld mit verwundetem Schwergewicht (EV-Feld-
  spitze, VitalityFrac klein) + gesundem Mittelschweren. Erwartung NEU:
  Finisher = Schwergewicht. Heute rot (key*frac verliert).
- order_plan.json: case `p55_wounded_heavy_not_demoted` + attack_window/
  finisher-case `p55_finisher_vitality_independent` (Erwartungen per --record,
  dann Händereview wie bei p54).
- command_timing.json: case `p55_buff_key_vitality_independent` — Receiver-Wahl
  nur nach gedrucktem Per-Figure-EV.

Run: `dotnet run --project tools/TacticalAiHarness -- ImperialCommander2/Assets/Tests/Fixtures/tacai`
Erwartung: genau die neuen Checks FAIL, Rest grün.

### Task 2: Einsatzwert — Abnutzungs-Gewicht entfernen

**Files:** Modify `ImperialCommander2/Assets/Scripts/TacticalAI/Core/OrderPlan.cs:329-331`.

```csharp
// P55 (T. 28.11. Regelfakt): wounds NEVER reduce firepower (imperial AND
// rebel). Vitality is durability and the Sterbefenster signal - never a
// damage scaler. The strength-efficiency body carries printed strength x
// posture fit ONLY; time-criticality is the ONE vitality effect on order,
// and it lives in DyingWindow (P54), which lifts, never discounts.
var eff = w.PrintedEvTotal * fit;
```

(`body`-Variable und Kommentar "attrition weight" ersatzlos weg; Doku-Text der
Efficiency-Dokuzeile 313-318 mitziehen.)

### Task 3: Finisher-Schlüssel ent-vitalisieren

**Files:** Modify `Core/OrderPlan.cs:821-823`.

Filter `VitalityFrac > 0` BEHALTEN (stehende Figur =Teilnahme-Bedingung, kein
Kraft-Urteil). Schlüssel:

```csharp
var key = w.PrintedEvTotal;   // P55: strongest printed shooter, wounds never dethrone it
```

### Task 4: CommandTiming-Empfänger-Schlüssel ent-vitalisieren

**Files:** Modify `Core/CommandTiming.cs:198-203`.

```csharp
static Rational FigurePayloadKey(GroupFacts r, DeploymentCard card)
{
    // P55: printed per-figure attack EV, UNWEIGHED. Wounds never reduce the
    // payload. (Dying-receiver waste is handled by the P54 chain anchor,
    // not by a firepower discount.) Never multiply by NAlive here.
    return Dice.PrintedEv(card);
}
```

### Task 5: Vollständige Re-Recordung + Händereview der Erwartungs-Diffs

**Files:** `Tests/Fixtures/tacai/*.json` (order_plan, reaction_order,
attack_window, command_timing — alle Vektoren mit verwundeten Imperialen
können wandern), `*_record.json` (lokal, gitignored).

Disziplin: `--record`-Lauf, dann JEDEN Diff-Hunk einzeln gegen das Gesetz
reviewen (keine Samstzung); Erwartungs-Änderungen nur dort akzeptabel, wo ein
verwundeter Imperialer in der Basis-Rangliste, Finisher-Kür oder Buff-Wahl
steckte. Held-Seitige Diffs = Alarm (sofort Rückfallprüfung).
Canon-Paritäts-Ansprüche, die vor P55 "bit-identisch" warben, im Review-
Protokoll als bewusstgebrochen vermerken (Begriff: Regelfakt-Korrektur, kein
Canon-Bruch ohne Auftrag).

### Task 6: Doku- und Kommentar-Beeren

**Files:** `docs/MECHANICS_tactical_ai.md` (§3.3.3-Nr.2b-Seiteneffekt,
Stärke-Effizienz-Matrix-Absatz, R-C/P54-Absatz Vorzeichen-Merkung),
`docs/CONCEPT_fair_imperial_ai.md` (§3.3.3 "genau wie ein Mensch das tut"-Satz;
§3.3.3-Layer-Zeile 932 prüfen), `docs/WIKI_tactical_ai.md`
("The dying shot fires first" — Rabatt-Satz ersetzen durch: Wunden senken die
Feuerkraft nie; das Sterbefenster ist die einzige Vitalitäts-Wirkung auf die
Reihenfolge), `Core/OrderPlan.cs:287`-Kommentar.
Danach: `python3 tools/gen_whats_new.py && python3 tools/gen_whats_new.py --check`.
WIKI: eigenes P55-Kapitel? NEIN — der P54-Text wird nur korrigiert (Digest
bleibt stabil, außer der Kapitel-Selbsttext; --check bestätigt).

### Task 7: QA-Kette + dev-Hop

1. `dotnet run --project tools/TacticalAiHarness -- ImperialCommander2/Assets/Tests/Fixtures/tacai` — ALL PASS.
2. `dotnet run --project tools/TacticalAiGate -- ...` — ALL PASS.
3. `bash /home/open/work/ia-ai/compile_check/build.sh APP` + `TESTS` — rc=0 errors=0.
4. `python3 tools/taboo_lint.py` — GREEN.
5. Stamp + appVersion auf `v1.0.4-dev.11` (P35-Lockstep, gleicher Commit).
6. Commit, Tag `v1.0.4-dev.11`, Push fork main+Tag.
7. Skill-Referenz `playtest-player42-befunde.md` + dieses Projekt: P55-Status.

---

## Regel-Abgleich 28.11. (Voll-Sweep gegen Referenz Guide + IA-FAQ, rules-ia-verified.md)

Einmal die komplette AI-Logik gegen die verifizierten Referenzregeln geprüft.
Ergebnis: AUSSCHLIESSLICH die drei P55-Stellen sind Regelfehler. Gefundene
Verdächtiglinge, geprüft und mit Begründung FREIGEGEBEN (bleiben):

- **Helden-Bedrohung (HeroCards/HeroThreatModelV2):** nutzt ECHTE Kartenrücken-
  daten — die gedruckte Tempo-1-Seite und Attribut-Würfel je Zustand sind
  Fakt, keine Annahme; die ANGRIFLS-Würfel sind auf beiden Kartenseiten gleich,
  und genau so rechnet das Modell ("printed threat keeps projecting until he
  is out"). Kein Denkfehler, im Gegenteil: hier wird der Regelfakt schon
  korrekt getragen.
- **WoundEconomy x2 (OverlordFocus):** hebt in der Race-Postur nur die
  Finish-Priorität (Aufwand-Hälftung, Tracker-Tabelle öffentlich), NIE eine
  Rabattierung der Bedrohung. Unter protect/stall bleibt die gedruckte Threat.
  Regelkonform.
- **ChipKey healthFactor H/(H+delta) (HeroProfiles.cs:128, P44 T.-Ruling
  21.11.):** skaliert die woundAll-CHIP-PRIORITÄT bei abweichender
  Gesundheitskapazität (Wund-Effizienz pro Schadenseinheit), NICHT die
  Feuerkraft des Helden. Korrekter Kern, aber der Kommentar "lower the damage
  term" liest sich wie ein Feuerkraft-Urteil — Doku-Klarstellung in Task 6
  (Kommentar-Umformulierung, Code unverändert).
- **DP-Wahl "as close as possible":** Deklarationsgesetz der Referenz: DP-Wahl
  ist Spielerentscheidung, einzige harte Grenze ist die Nähe. Der
  DeploymentAnchors-Vergleich vergleicht Distanz innerhalb derselben Sektion
  VOR allen Präferenzen (DecideStage: tier -> dist -> zone -> leash -> fresh);
  Sektionsübergreifend werden Distanzen nie verglichen (fail-open-Gesetz ohne
  Koordinaten). Im Player-42-Log ist jeder decided=fresh-Sieg zwischen
  anker-gleichen DPs (Nähe-Tier gleich) — kein nachweisbarer Regelverstoß.
  Beobachtungspunkt notiert, nichts zu ändern.
- **Aktivierungsgerüst gegen Referenz:** 2 Aktionen {Attack,Move,Interact,
  Rest,Special}, Nicht-Held 1 Angriff/Aktivierung, Alternierung Rebelle zuerst,
  Erschöpfung nach Aktivierung, Rest = No-Op für Imperiale, Strain nur Helden —
  Popup-Vertrag, Walk-Permutation und die Fenster-Gesetze (P50/P54:
  "Aktivierungen alternieren, Fenster schließt mit der nächsten Helden-
  Aktivierung") tragen genau diese Regel. Konsistent.
- **Massive/Interior:** Referenz-Gesetz (Massive nicht in Interior) als D6
  fail-closed implementiert. Konsistent.
- **RiskPosture hurt-Äste:** Überlebens-/Verlust-Ökonomie (Körper schützen,
  Deckung, Wiederbeschaffung), keine Feuerkraft-Annahme. Bleiben; Label-
  Wording bleibt offene Entscheidung ( oben ).

---

## Risiken / Abwägungen / offene Fragen

- **Erwartungs-Churn:** jeder Vektor mit verwundeten imperialen Figuren kann
  wandern. Das ist der Punkt der Korrektur, aber die Diff-Menge ist groß —
  Task 5 erzwingt das Händereview, damit kein echter Regressionsschaden im
  Rauschen untergeht.
- **Überkorrektur-Frage (bewusst NICHT gebaut):** kontinuierliche ANHEBUNG mit
  sinkender Vitalität statt Rabatt (youthful "front-load value before death").
  YAGNI — das Sterbefenster deckt den extremen Fall; auf Playtest-Fall warten.
- **RiskPosture-Wording:** "Vitalität voll: voller Angriff" (Zeile 257) ist als
  Entscheidungslabel nicht falsch (voll vital -> press), nährt aber lesbar den
  falschen Glauben "verwundet -> weniger Angriff". Die hurt-Brüche selbst sind
  Überlebens-Gesetze (Körper/Verlust-Ökonomie), KEINE Feuerkraft-Annahme —
  bleiben. Optionales Umformulieren wäre Vektor-Churn (why-Strings sind
  gepinnt) — Entscheidung T.: Label-Makeup ja/nein.
- **Held-Seite:** unverändert sauber; WundEconomy x2 bleibt (Ziel-Priorität,
  dokumentiert als Finish-Ökonomie, kein Rabatt).
- **Fairness-Invarianten:** Effizienz ohne Vitalität ändert nothing an
  Auswahl-Multisets; DyingWindow bleibt öffentlich-faktisch (eigene Wunden).
