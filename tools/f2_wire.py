#!/usr/bin/env python3
# F2 wiring (CONCEPT_wachzone_sections_dengar, T. ruling 02.01.): ProbeAttempt
# as a first-class Versuchs-Fakt. Anchors must match EXACTLY once.
import io

def edit(path, jobs):
    raw = open(path, 'rb').read()
    bom = raw.startswith(b'\xef\xbb\xbf')
    s = raw.decode('utf-8-sig')
    crlf = '\r\n' in s
    if crlf:
        s = s.replace('\r\n', '\n')
    for old, new, count in jobs:
        n = s.count(old)
        if n == 0 and s.count(new) >= 1:
            continue                      # already wired (re-run safe)
        assert n == count, f'{path}: anchor {old[:70]!r} matched {n}, want {count}'
        s = s.replace(old, new)
    if crlf:
        s = s.replace('\n', '\r\n')
    out = s.encode('utf-8')
    if bom:
        out = b'\xef\xbb\xbf' + out
    open(path, 'wb').write(out)
    print('wired', path, '(crlf)' if crlf else '')

B = 'ImperialCommander2/Assets/Scripts/'

# 1) LogItem gains the machine field; LogEvent an optional parameter (all
#    existing call sites stay bit-identical; display untouched).
edit(B + 'Saga/Managers/MissionLogger.cs', [
    ("""		public int round;
		public MissionLogType missionLogType;
		public string message;""",
     """		public int round;
		public MissionLogType missionLogType;
		public string message;
		// F2 (T. ruling 02.01.): optional machine-readable payload for the
		// TacticalAI feed (PromptBox writes the wired event GUID here). The
		// DISPLAYED message stays exactly as it is - this field is never
		// rendered; absent (null) = pre-F1 line, feed reads it as silent.
		public string machine;""", 1),
    ("		public void LogEvent( MissionLogType ltype, string msg )",
     "		public void LogEvent( MissionLogType ltype, string msg, string machine = null )", 1),
    ("""			logItems.Add( new LogItem()
			{
				round = DataStore.sagaSessionData.gameVars.round,
				message = eventText,
				missionLogType = ltype
			} );""",
     """			logItems.Add( new LogItem()
			{
				round = DataStore.sagaSessionData.gameVars.round,
				message = eventText,
				missionLogType = ltype,
				machine = machine
			} );""", 1),
])

# 2) PromptBox: the press line carries the wired event GUID (machine only).
edit(B + 'Saga/UI/PromptBox.cs', [
    ("			DataStore.sagaSessionData.missionLogger.LogEvent( MissionLogType.PlayerSelection, questionPrompt.buttonList[index].buttonText );",
     """			// F2 (T. ruling 02.01.): the machine field carries the WIRED
			// event GUID - the feed maps it back to the entity whose printed
			// button was pressed (Versuchs-Fakt, display unchanged).
			DataStore.sagaSessionData.missionLogger.LogEvent( MissionLogType.PlayerSelection, questionPrompt.buttonList[index].buttonText, machine: questionPrompt.buttonList[index].eventGUID.ToString() );""", 1),
])

# 3) Feed: kind + payload keys (P95b lesson: register AND ship a fixture).
edit(B + 'TacticalAI/Core/WorldEvents.cs', [
    ('            "PlayerSelection",',
     """            "PlayerSelection",
            // F2 (T. ruling 02.01.): the PRESS of an entity's printed button
            // is a fact regardless of the event's outcome ("he tried" is
            // table truth). Identity fields only - NO hero in the payload:
            // attribution rides the ruled first-flip credit law like every
            // buffered event. "crit" = the entity is objective-critical per
            // the mined table (the adapter decides; the arming law reads it).
            "ProbeAttempt",""", 1),
    ('            { "PlayerSelection",  new[] { "name" } },',
     """            { "PlayerSelection",  new[] { "name" } },
            // F2: entity identity required; section is data-existence sugar
            // (unreadable owner = no section, the consumer law guards it).
            { "ProbeAttempt",     new[] { "entity" } },""", 1),
    ('            "missionRules", "objectiveEnglish",',
     """            "missionRules", "objectiveEnglish",
            // F2 (ProbeAttempt, T. 02.01.): button = the pressed printed
            // label, crit = objective-critical marker (1/absent). Register
            // here AND ship the fixture case - the P95b lesson.
            "button", "crit",""", 1),
])

# 4) SectionTrust: the entity-identity twin of the critical-section reader.
edit(B + 'TacticalAI/Core/SectionTrust.cs', [
    ("""        // Shared source of both products: entity GUID -> section, doors only,""",
     """        /// Entity GUIDs (lower-cased, OrdinalIgnoreCase) of the mission's
        /// objective-critical entities - the IDENTITY twin of
        /// MissionCriticalSections (same row law: unswapped, Terminal/Token/
        /// Crate, data-exists). F2's ProbeAttempt arm reads it.
        public static HashSet<string> MissionCriticalEntities(object doc, string missionId)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var md = MissionRow(doc, missionId);
            if (md == null) return set;
            object entsRaw;
            if (!md.TryGetValue("criticalEntities", out entsRaw)) return set;
            var ents = entsRaw as List<object>;
            if (ents == null) return set;
            foreach (var e in ents)
            {
                var ed = e as Dictionary<string, object>;
                if (ed == null) continue;
                if (IsTrue(Json.Get(ed, "runtimeSwapped", null))) continue;
                var type = Json.AsStr(Json.Get(ed, "entityType", "")) ?? "";
                if (type != "Terminal" && type != "Token" && type != "Crate") continue;
                var g = (Json.AsStr(Json.Get(ed, "entity", "")) ?? "").Trim();
                if (g.Length == 0) continue;              // data-exists
                set.Add(g);
            }
            return set;
        }

        // Shared source of both products: entity GUID -> section, doors only,""", 1),
])

# 5) SectionSpace: an attempt reads EXACTLY like an interaction flip for the
#    buffer/window law (VORRANG window path, no-window buffer, Wachzone
#    material, presence anchor, ThreeC presence - all consumers intended).
edit(B + 'TacticalAI/Core/SectionSpace.cs', [
    ('                case "EntityInteract":',
     """                case "ProbeAttempt":
                    // F2 (T. ruling 02.01.): the press rides the SAME law as
                    // the flip - window VORRANG, no-window buffer to the next
                    // flip, Wachzone material and presence anchor included
                    // (a probe is TRUE presence: the hero stood there and
                    // pressed; ThreeC fires on it - disclosed, always truth).
                case "EntityInteract":""", 1),
])

print('F2 wiring part 1 done')
