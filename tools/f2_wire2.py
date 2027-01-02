#!/usr/bin/env python3
# F2 wiring part 2: the vector's arming law + the live adapter emission.
def edit(path, jobs):
    raw = open(path, 'rb').read()
    bom = raw.startswith(b'\xef\xbb\xbf')
    s = raw.decode('utf-8-sig')
    crlf = '\r\n' in s
    if crlf: s = s.replace('\r\n', '\n')
    for old, new, count in jobs:
        n = s.count(old)
        if n == 0 and s.count(new) >= 1:
            continue
        assert n == count, f'{path}: anchor {old[:70]!r} matched {n}, want {count}'
        s = s.replace(old, new)
    if crlf: s = s.replace('\n', '\r\n')
    out = s.encode('utf-8')
    open(path, 'wb').write((b'\xef\xbb\xbf' + out) if bom else out)
    print('wired', path)

B = 'ImperialCommander2/Assets/Scripts/TacticalAI/'
V = B + 'Core/WorldEventVector.cs'
W = B + 'WorldEventsUnity.cs'

edit(V, [
    # the pending flag rides the strikePending family
    ("            bool strikePending = false;",
     """            bool strikePending = false;
            // F2 (T. ruling 02.01.): the SECOND armer of the same flip law -
            // a credited ProbeAttempt on an objective-critical entity arms
            // the objective credit; the next flip collects it. RoundEnd
            // buries it exactly like strikePending (history != causation),
            // ObjectiveChange drops it with the phase (P43 scope).
            bool objectiveActorPending = false;""", 1),
    # the new case: window VORRANG / no-window arming
    ('                    case "HeroActivated":',
     """                    case "ProbeAttempt":
                        // F2 (T. ruling 02.01., P84 amendment): pressing an
                        // entity's printed button is a Versuchs-Fakt no
                        // matter what the event made of it ("er hat es
                        // versucht" is table truth). Only attempts on
                        // objective-critical entities (crit=1, the adapter
                        // decides from the mined table) move the marker:
                        // OPEN window -> immediate credit + obj: FACT anchor
                        // (VORRANG, the reading P84 already allowed for
                        // windows); NO window -> the flip law's closer
                        // collects it (the presser's own token flips at his
                        // turn END - ruled attribution, "wie bisher"). The
                        // P84 anchor rule stays intact: a press is not a
                        // turn-order guess.
                        if (e.Str("crit") == "1")
                        {
                            if (heroWindow != null)
                            {
                                v.ObjectiveActor = heroWindow;
                                v.ObjectiveActorRound = e.Round;
                                var wa = Hero(v, heroWindow);
                                wa.LastSeenZone = "obj:" + v.Objective;
                                wa.LastSeenKind = FeedWorldView.HeroView.LedgerKindFact;
                                wa.LastSeenSeq = e.Seq;
                                wa.LastSeenRound = e.Round;
                            }
                            else objectiveActorPending = true;
                        }
                        break;
                    case "HeroActivated":""", 1),
    # the flip collects it (right after the strikePending collection)
    ("""                                v.ObjectiveActor = e.Str("hero");
                                v.ObjectiveActorRound = e.Round;
                                strikePending = false;
                            }""",
     """                                v.ObjectiveActor = e.Str("hero");
                                v.ObjectiveActorRound = e.Round;
                                strikePending = false;
                            }
                            // F2: the attempt-collecting twin of the strike
                            // collection. The anchor rides as a FACT (the
                            // hero's own press, not a guess); Strikes stay
                            // damage-only (this channel never touches them).
                            if (objectiveActorPending)
                            {
                                v.ObjectiveActor = e.Str("hero");
                                v.ObjectiveActorRound = e.Round;
                                var fa = Hero(v, e.Str("hero"));
                                fa.LastSeenZone = "obj:" + v.Objective;
                                fa.LastSeenKind = FeedWorldView.HeroView.LedgerKindFact;
                                fa.LastSeenSeq = e.Seq;
                                fa.LastSeenRound = e.Round;
                                objectiveActorPending = false;
                            }""", 1),
    # phase scope at ObjectiveChange
    ("""                        strikePending = false;
                        break;
                    case "DoorOpen":""",
     """                        strikePending = false;
                        objectiveActorPending = false;   // F2: same scope
                        break;
                    case "DoorOpen":""", 1),
    # RoundEnd burial
    (""" next closer's causation.
                        strikePending = false;""",
     """ next closer's causation.
                        strikePending = false;
                        objectiveActorPending = false;   // F2: same law""", 1),
])

edit(W, [
    # emission: the press rides the log line's machine field
    ('                        Append("PlayerSelection", r, P("name", name));\n                        break;',
     """                        Append("PlayerSelection", r, P("name", name));
                        // F2 (T. ruling 02.01.): when the line's machine
                        // field names a WIRED event, the press was on an
                        // entity's printed button -> the Versuchs-Fakt,
                        // regardless of what the event made of it. NO hero
                        // in the payload: the first-flip credit law supplies
                        // the who (ruled "wie bisher"). Cancellations and
                        // unmapped GUIDs stay silent (Null-Law).
                        string paEntity, paSection;
                        if (TryMapButtonEvent(it.machine, out paEntity, out paSection))
                        {
                            var paPayload = new Dictionary<string, object>
                            {
                                { "entity", paEntity },
                                { "button", name },
                            };
                            if (paSection.Length > 0) paPayload["section"] = paSection;
                            var critSet = MissionCriticalEntitySet();
                            if (critSet != null && critSet.Contains(paEntity))
                                paPayload["crit"] = "1";
                            Append("ProbeAttempt", r, paPayload);
                        }
                        break;""", 1),
    # helpers + caches, right before the P() builder
    ('        static Dictionary<string, object> P(string k, object v)',
     """        // ---- F2 (T. ruling 02.01.): event GUID -> entity, the INVERSE of
        // the FindEvent direction the payload builder already walks: the
        // authored buttonActions of every entity carry the wired event GUID
        // (MapEntityManager copies the SAME props into the prompt, so the
        // press maps back to the entity whose button it was). Built once per
        // mission file; a mission without readable buttonActions => empty
        // map => no ProbeAttempt ever (Null-Law).
        Dictionary<string, string> _eventToEntity;
        string _eventToEntityKey;
        bool TryMapButtonEvent(string eventGuid, out string entity, out string section)
        {
            entity = ""; section = "";
            if (string.IsNullOrEmpty(eventGuid)) return false;
            Guid eg;
            if (!Guid.TryParse(eventGuid, out eg) || eg == Guid.Empty) return false;
            var mission = DataStore.mission;
            if (mission == null) return false;
            var key = mission.fileName ?? "";
            if (_eventToEntity == null || _eventToEntityKey != key)
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (mission.mapEntities != null)
                        foreach (var me in mission.mapEntities)
                        {
                            if (me == null) continue;
                            var ep = me.entityProperties;
                            if (ep == null || ep.buttonActions == null) continue;
                            foreach (var b in ep.buttonActions)
                            {
                                if (b == null || b.eventGUID == Guid.Empty) continue;
                                map[b.eventGUID.ToString()] = me.GUID.ToString();
                            }
                        }
                }
                catch { map.Clear(); }          // belief rails never break
                _eventToEntity = map;
                _eventToEntityKey = key;
            }
            string found;
            if (!_eventToEntity.TryGetValue(eventGuid, out found)) return false;
            entity = found.ToLowerInvariant();
            // the entity's OWN live section (data-exists), F1-resolved -
            // the same reading every other payload anchor uses.
            try
            {
                var em = UnityEngine.Object.FindObjectOfType<Saga.MapEntityManager>();
                var gid = Guid.Parse(found);
                var live = em != null ? em.GetEntity(gid) : null;
                if (live != null && live.mapSectionOwner != Guid.Empty)
                    section = SectionRehomeLive.Resolve(
                        gid.ToString(), live.mapSectionOwner.ToString());
            }
            catch { }
            return true;
        }

        // The objective-critical ENTITY set (mined table, unswapped,
        // Terminal/Token/Crate). Missing table => null => no crit flag ever
        // (Null-Law: attempts exist, nothing arms).
        HashSet<string> _critEntitySet;
        string _critEntityKey;
        HashSet<string> MissionCriticalEntitySet()
        {
            try
            {
                var key = MissionIdFromKey(Feed.MissionKey);
                if (string.IsNullOrEmpty(key)) return null;
                if (_critEntitySet != null && _critEntityKey == key) return _critEntitySet;
                _critEntitySet = Tac.SectionTrust.MissionCriticalEntities(
                    TacticalAIAssets.MissionCriticalRoot, key);
                _critEntityKey = key;
                return _critEntitySet.Count > 0 ? _critEntitySet : null;
            }
            catch { return null; }
        }

        static Dictionary<string, object> P(string k, object v)""", 1),
])
print('F2 wiring part 2 done')
