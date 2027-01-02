// M5 Scope B (concept 3.3.1b): the PASSIVE world-feed adapter. A runtime
// AddComponent through the bridge's session start (TacticalAIBridge
// .EnsureFeed) - NO prefab surgery, NO scene edits, NO new player input.
// It only READS state the App maintains anyway for the game flow itself:
//
//   * missionLogger.logItems      -> Spawn/Death/Removal/ActivationStart
//                                    (SagaDGPrefab/SagaHGPrefab log these
//                                    for the mission log UI anyway)
//   * DeploymentCard.woundTrackerValue -> GroupDamage (the human's damage
//                                    wheels; read-only diff, the wheel UI
//                                    needs nothing from us)
//   * HeroState.isWounded/isDefeated/hasActivated -> HeroWounded/HeroDefeated/
//                                    HeroActivated (squad HUD state)
//   * gameVars.round              -> RoundEnd
//   * gameVars.currentThreat      -> ThreatSpend
//   * gameVars.currentObjective   -> ObjectiveChange
//   * missionProperties           -> MissionStart (posture input, 3.3.1b #4)
//   * DataStore.mission.mapEntities (Door.doorOpen, Door.cs:18)
//                                 -> DoorOpen/DoorClosed (R-A: the DIGITAL
//                                    door state, flipped only by app/event
//                                    plumbing - ModifyMapEntity ->
//                                    MapEntityManager.ModifyEntityCoroutine
//                                    -> DoorPrefab.ModifyEntity. A door
//                                    opened physically at the table never
//                                    moves the field and stays invisible;
//                                    never guessed. The mapEntities list is
//                                    the SAME object list the prefabs were
//                                    instantiated from (SagaController.cs:461
//                                    -> InstantiateEntities), so the data
//                                    read needs no scene traversal.)
//   * TileManager.IsMapSectionActive (S-A: section visibility, MapSection
//                                    .isActive flipped ONLY at
//                                    TileManager.ActivateMapSection /
//                                    DeactivateMapSection - the single
//                                    choke; the mission-event body that
//                                    carries mm.mapSection runs exactly
//                                    this lane, MissionEventHandler
//                                    MapManagement branch)
//                                    -> SectionActivated {section GUID,
//                                    name, round}; deactivation is
//                                    snapshot-tracked WITHOUT a kind (the
//                                    concept consumes activation only; a
//                                    re-activation re-emits honestly).
//   * entityProperties.isActive on Token/Terminal/Crate entities (S-A: the
//                                    same ModifyEntity plumbing lane R-A
//                                    proved for doors) -> EntityInteract
//                                    {entity GUID, name, section?, active,
//                                    round} - both directions, direction
//                                    is data. Doors keep their own R-A
//                                    pair; DP/Highlight/Tile isActive is
//                                    plumbing, not interaction. Live reads
//                                    go through MapEntityManager.GetEntity
//                                    so the poll follows the post-restore
//                                    object copies too (restore instantiates
//                                    from the SAVE list, SagaController
//                                    ContinueGame -> RestoreState).
//   * missionLogger PlayerSelection lines (PromptBox button/cancel,
//                                    PromptBox.cs:80/:95) -> PlayerSelection
//                                    {name} - the S-A 5.4 join channel:
//                                    consumer-side seq/round adjacency
//                                    between "the player chose X" and the
//                                    isActive/door flip it caused.
//
// Reset at (session-)mission start; a seq anomaly (restored session: the
// mission logger list shrinks below our drain index) triggers RESYNC = a
// re-log of the complete history from current state, never a guess.
//
// Every log line starts with "WorldEvents::" - that is the player.log
// surface future diagnosis reads. All payloads are PUBLIC information; the
// Core feed validates kind+key vocabulary fail-loud (leak invariant 7.1).
using System;
using System.Collections.Generic;
using UnityEngine;
using PlayerPrefs = UnityEngine.PlayerPrefs;
using Tac = TacticalAI.Core;

namespace TacticalAI
{
    [DisallowMultipleComponent]
    public sealed class WorldEventsUnity : MonoBehaviour
    {
        public Tac.WorldEventFeed Feed { get; private set; }

        string _sessionKey;
        int _drainedLog;                 // missionLogger.logItems drain cursor
        int _round;                      // gameVars.round we last saw
        long _threat;                    // currentThreat we last saw
        string _objective;               // currentObjective we last saw
        bool _firstLogged;               // "WorldEvents::first" line once
        float _pollAccum;

        // passive snapshots (diff sources) - keyed by card id / hero name
        readonly Dictionary<string, int[]> _wheels = new Dictionary<string, int[]>();
        readonly HashSet<string> _seenGroups = new HashSet<string>();
        // Player-22: groups whose first-seen Spawn failed the vocabulary law
        // - warned ONCE, retried silently every poll (see PollGroups).
        readonly HashSet<string> _spawnWarned = new HashSet<string>();
        readonly HashSet<string> _heroWounded = new HashSet<string>();
        readonly HashSet<string> _heroDefeated = new HashSet<string>();
        readonly HashSet<string> _heroActivated = new HashSet<string>();
        // M6s-B7: heroes whose end-of-turn checkbox flip is already in the
        // mission log (name#round) - the HUD flag poll must not double-count.
        readonly HashSet<string> _heroLoggedActivated = new HashSet<string>();
        // P40 (Player-39 playtest: 2 heroes => 2 activation tiles per hero,
        // SagaHGPrefab.SetActivation gives ≤2-hero sessions BOTH toggles):
        // a hero can close TWO turns in one round, and each flip is its own
        // causal fact. The old per-round tag (name#round) swallowed the 2nd
        // tile's flip - the feed's HeroActivated count (HeroView.Activations,
        // TacticalAIBridge.cs:3857) read 1 where the table had 2. This map
        // counts the activation lines a hero already wrote THIS round, so
        // occurrence 1 keeps the bare name#round tag (the checkbox-path
        // suppression read in PollHeroes stays exact) and every later flip
        // gets its own name#round#occ tag.
        readonly Dictionary<string, int> _heroActOcc = new Dictionary<string, int>();
        // M14e (CONCEPT_standort_ledger_v2): heroes whose ledger ENTRY has
        // already been emitted as HeroDeployed (once per hero per mission).
        readonly HashSet<string> _heroEntryEmitted = new HashSet<string>();
        // R-A: digital door state snapshot (door GUID -> last polled
        // doorOpen). Polling dedup = snapshot diff, the exact law of the
        // damage dials: one event per OBSERVED state change, never per frame
        // the state stays flipped, never for flips we did not witness (a
        // door first seen mid-mission is baselined without an event).
        readonly Dictionary<string, bool> _doors = new Dictionary<string, bool>();
        // S-A: section visibility snapshot (section GUID -> last OBSERVED
        // live isActive via TileManager.IsMapSectionActive - the accessor
        // the game itself answers from, so it stays correct after a save
        // restore rebinds TileManager to the save-state copies). The
        // snapshot tracks BOTH directions; only false->true carries the
        // SectionActivated kind. Same polling dedup law as the dials.
        readonly Dictionary<string, bool> _sections = new Dictionary<string, bool>();
        // S-A: interactable entity flags (Token/Terminal/Crate GUID -> last
        // observed live entityProperties.isActive, read through
        // MapEntityManager.GetEntity - the manager's list holds the very
        // objects the prefabs mutate, on the fresh AND the restore path).
        readonly Dictionary<string, bool> _entities = new Dictionary<string, bool>();
        // scene-bound controller ref; a destroyed one compares == null and
        // is re-found on the next poll (scene reload / save-restore).
        Saga.SagaController _ctrlCache;

        // M8/F5 mission-clock watch: the authored/runtime roundLimit only
        // EXIST if the player's roundLimitToggle setting lets the app show
        // and enforce it (Utils.IsRoundLimitReachedWithSetting: the limit
        // event fires at setting==1, the 'dangerous' demo at setting==2,
        // NEVER at setting==0). Emitting the start snapshot anyway gave the
        // planner a stall posture with a clock that will never run.
        long _lastRoundLimit = -2;      // -2 = never read yet
        bool _objectiveForEmpire;       // M23: recomputed at session start
        bool _runtimeDirty;             // event rewired the clock mid-mission

        /// <summary>M8/F5 seam: MissionEventHandler calls this when a
        /// ModifyRoundLimit event actually changed gameVars.roundLimit - the
        /// feed re-reads the clock on the next poll (the start snapshot
        /// alone would leave the planner on a stale clock).</summary>
        public void MarkRuntimeDirty() { _runtimeDirty = true; }

        /// <summary>The clock as the GAME will treat it: -1 (no clock) when
        /// the user switched the round limit off, else runtime value, else
        /// authored value (runtime wins once the session booted).</summary>
        static long EffectiveRoundLimit(Saga.SagaGameVars gv, Saga.MissionProperties mp)
        {
            try
            {
                if (PlayerPrefs.GetInt("roundLimitToggle", 1) == 0) return -1;   // user: clock OFF
            }
            catch { }
            // P33-H4b (CONCEPT_missionsachse 2.2, Player-33: "roundLimit wird
            // trotz ModifyRndLimit-DISABLE weiter als aktiv gemeldet"): the
            // runtime variable is INITIALIZED from the authored value at
            // mission load (SagaController -> SagaSession.InitGameVars) and
            // ModifyRndLimit(DISABLE) sets it to -1 - so once the session
            // exists, gv.roundLimit IS the truth, INCLUDING the -1 that
            // means "no clock". The old "rt >= 0 wins, else authored" chain
            // read a disabled clock as "runtime never spoke" and silently
            // resurrected the authored limit => posture=stall on a mission
            // whose clock the mission itself had switched off. Authored
            // value is the fallback ONLY where no session booted at all.
            if (gv != null) return gv.roundLimit;      // -1 = no clock (also DISABLE)
            return mp != null && mp.roundLimit >= 0 ? mp.roundLimit : -1;
        }

        /// <summary>M23 (T. ruling "A", 06.11): does the CURRENT campaign
        /// author its objective line as the IMPERIAL task list? Only the
        /// Empire expansion's campaign is played from the imperial side (its
        /// hero roster - Drokkatta, Kelvin, Feralo - fights as the Empire);
        /// every other shipped campaign writes objectives as the rebel task.
        /// Public table knowledge (the chosen campaign is on the table), no
        /// hidden read. No live campaign (skirmish/custom) or any failure ->
        /// false = the legacy reading, behaviour unchanged.</summary>
        static bool ObjectiveIsImperialDirective()
        {
            try
            {
                var guid = Saga.RunningCampaign.sagaCampaignGUID;
                if (guid == Guid.Empty) return false;
                var camp = Saga.SagaCampaign.LoadCampaignState(guid);
                return camp != null
                       && string.Equals(camp.campaignExpansionCode, "Empire",
                                        StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        const float PollInterval = 0.25f;    // seconds; UI-speed state, no game coupling

        // P40 (Player-39 playtest, 21.11): per-poller quarantine + named
        // diagnostics. The old shape wrapped the WHOLE Poll() in one catch:
        // one poller that throws starves every LATER poller of the tick (the
        // facts silently never append while the throw repeats), and ex.Message
        // alone ("Value cannot be null. Parameter name: source" - Player-39's
        // four lines between STARTING NEW GAME and ParseMission) never named
        // the culprit. Safe() isolates each poller so a throw costs ONLY its
        // own channel, and logs tag + exception type + the top stack frame
        // (rate-limited one line per distinct site) so the next playtest log
        // pins the exact line. The law stands: the feed never breaks the game.
        readonly HashSet<string> _pollErrWarned = new HashSet<string>(StringComparer.Ordinal);
        void Safe(string tag, Action f)
        {
            try { f(); }
            catch (Exception e)
            {
                var st = e.StackTrace;
                var frame = "";
                if (!string.IsNullOrEmpty(st))
                {
                    var lines = st.Split('\n');
                    frame = lines.Length > 0 ? lines[0].Trim() : "";
                }
                var key = tag + "|" + e.GetType().Name + "|" + e.Message + "|" + frame;
                if (_pollErrWarned.Add(key))
                    Debug.LogWarning("WorldEvents::poll error in " + tag
                        + " (isolated): " + e.GetType().Name + ": " + e.Message
                        + (frame.Length > 0 ? " @" + frame : ""));
            }
        }

        void Awake()
        {
            Feed = new Tac.WorldEventFeed("pending");
        }

        void Update()
        {
            try
            {
                if (!TacticalAISettings.Enabled) return;
                _pollAccum += Time.unscaledDeltaTime;
                if (_pollAccum < PollInterval) return;
                _pollAccum = 0f;
                Poll();
            }
            catch (Exception e)
            {
                // the feed must NEVER break the game; loss is visible in the log
                Debug.LogWarning("WorldEvents::poll error (ignored): " + e.Message);
            }
        }

        /// <summary>Synchronous pull used by the bridge before EVERY decision
        /// (and by tests): ingest current state, then project it.</summary>
        public Tac.FeedWorldView ProjectNow()
        {
            try { Poll(); }
            catch (Exception e) { Debug.LogWarning("WorldEvents::pull error (ignored): " + e.Message); }
            if (Feed == null) return null;
            return Tac.WorldEventVector.Project(Feed.Events, Feed.MissionKey, Feed.Hash());
        }

        /// <summary>S-C belief rail (card t_865d5997, concept 8.1): the
        /// SectionSpace projection for ONE computation, pulled by the bridge
        /// exactly like ProjectNow. Producers, all data-of-existence:
        ///  * seeds: the mission's DeploymentPoint entities' own
        ///    mapSectionOwner - the S-A result, the digital picker carries no
        ///    readable per-group DP (R-B finding), so every deployed group
        ///    gets the CANDIDATE SET of DP sections (concept 5.6 law:
        ///    kandidatenmenge, never a precision lie). No DP section readable
        ///    -> unseeded belief, probes simply never fire for it.
        ///  * doorEdges + doorOwners: mined from the shipped
        ///    tactical_mission_critical table for THIS mission (missionID =
        ///    the SessionKey tail); runtimeSwapped rows are skipped by the
        ///    miner. Missing rows keep pairs unknown-PERMEABLE (Grundgesetz).
        ///  * refinement: the T.-Gesetz 04.11. skill curve - low rungs
        ///    (S1/S2/reference/no profile) read the coarse chain-entry
        ///    belief; the event-driven exceptions are ungated in Core.
        /// RESYNC LAW: full replay with prior=null EVERY pull, never a
        /// continuation - after a feed Resync (re-log replaces history) the
        /// hypotheses are buried and only re-logged facts survive; an
        /// incremental continuation would double-count the re-logged window.
        /// Loch-Gesetz: everything here is GUIDs and app names, never a
        /// coordinate; the vector's coordinate-free Public() surface is
        /// untouched by this rail.</summary>
        public Tac.SectionSpace ProjectSectionSpaceNow()
        {
            try { Poll(); }
            catch (Exception e) { Debug.LogWarning("WorldEvents::section pull error (ignored): " + e.Message); }
            if (Feed == null) return null;
            try
            {
                var opts = new Tac.SectionOptions
                {
                    Refine = Tac.SectionSkill.MaskRefinementEnabled(SessionSkillProfile()),
                };
                var table = TacticalAIAssets.MissionCriticalRoot;
                var missionId = MissionIdFromKey(Feed.MissionKey);
                List<string[]> edges = null;
                if (table != null && !string.IsNullOrEmpty(missionId))
                {
                    var owners = Tac.SectionTrust.DoorOwnersOf(table, missionId,
                        SectionRehomeLive.Map());
                    if (owners != null && owners.Count > 0) opts.DoorOwners = owners;
                    edges = Tac.SectionTrust.MissionDoorEdges(table, missionId,
                        SectionRehomeLive.Map());
                    if (edges != null && edges.Count == 0) edges = null;
                }
                var space = Tac.SectionSpace.Project(Feed.Events, null, BuildDeploySeeds(), edges, opts);
                LogExplainTrail(space);
                return space;
            }
            catch (Exception e)
            {
                // the belief rail must NEVER break a decision: the bridge
                // plans on LastSectionSpace == null exactly like "no feed".
                Debug.LogWarning("WorldEvents::section space projection failed (belief skipped): " + e.Message);
                return null;
            }
        }

        Tac.SkillProfile SessionSkillProfile()
        {
            try
            {
                return Tac.SkillProfile.For(TacticalAISettings.EffectiveSkill(
                    DataStore.sagaSessionData?.setupOptions?.aiMode));
            }
            catch { return null; }   // unknown token / session not up: coarse rung
        }

        static string MissionIdFromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            int bar = key.IndexOf('|');
            return bar < 0 ? null : key.Substring(bar + 1);
        }

        // S-D (card t_c52dd34b): mission-critical OBJECT sections for the
        // CURRENT mission, mined from the shipped tactical_mission_critical
        // table through the SAME miner SectionTrust already owns (type law
        // Terminal/Token/Crate, unswapped, authored section - see
        // SectionTrust.MissionCriticalSections). Cached per mission key:
        // the table is static shipped data, the mission key is the row
        // identity. ANY failure => empty list = consumers inert (data-exists
        // law: no object known, no Wachzone, no clamp).
        List<string> _critSectionsCache;
        string _critSectionsKey;
        public List<string> MissionCriticalSectionsNow()
        {
            try
            {
                var key = Feed != null ? Feed.MissionKey : null;
                if (string.IsNullOrEmpty(key)) return new List<string>();
                if (_critSectionsCache != null && _critSectionsKey == key)
                    return _critSectionsCache;
                var l = Tac.SectionTrust.MissionCriticalSections(
                    TacticalAIAssets.MissionCriticalRoot, MissionIdFromKey(key),
                    SectionRehomeLive.Map());
                _critSectionsCache = l;
                _critSectionsKey = key;
                return l;
            }
            catch { return new List<string>(); }
        }

        // DP-marker seeds (S-A check 1 outcome: candidate set). Identity
        // law: group keys are the SAME cd.id strings PollGroups Spawns with.
        static Dictionary<string, string[]> BuildDeploySeeds()
        {
            var seeds = new Dictionary<string, string[]>(StringComparer.Ordinal);
            try
            {
                var ents = DataStore.mission != null ? DataStore.mission.mapEntities : null;
                if (ents == null) return seeds;
                var dpSections = new List<string>();
                foreach (var me in ents)
                {
                    if (me == null || me.entityType != Saga.EntityType.DeploymentPoint) continue;
                    Guid own;
                    try { own = me.mapSectionOwner; } catch { continue; }
                    if (own == Guid.Empty) continue;
                    // F1: bucket-authored DPs read their mined section.
                    var s = SectionRehomeLive.Resolve(me.GUID.ToString(), own.ToString());
                    if (!dpSections.Contains(s)) dpSections.Add(s);
                }
                if (dpSections.Count == 0) return seeds;   // nothing readable: unseeded
                var arr = dpSections.ToArray();
                // M14e (CONCEPT_standort_ledger_v2): the honest REFINEMENT -
                // a group with a ledger row is seeded with the SECTIONS OF
                // ITS OWN entry DP(s) (authored pointList sets included -
                // min-over-set thinking: the group can only be where it
                // entered). Groups with no row (None placements) keep the
                // old kandidatenmenge: every DP section, not a per-group
                // claim, only a per-group CANDIDATE SET. Sections are
                // resolved through the mission entity table (the authored
                // owner) so this stays the pure data read it always was.
                var sess = DataStore.sagaSessionData;
                var secOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var me in ents)
                {
                    if (me == null) continue;
                    try
                    {
                        if (me.mapSectionOwner != Guid.Empty)
                            secOf[me.GUID.ToString()] = SectionRehomeLive.Resolve(
                                me.GUID.ToString(), me.mapSectionOwner.ToString());
                    }
                    catch { }
                }
                foreach (var cd in DataStore.deployedEnemies)
                {
                    if (cd == null || cd.isDummy || string.IsNullOrEmpty(cd.id)) continue;
                    Saga.DeployLedgerRow row;
                    List<string> own = null;
                    if (sess != null && sess.TryGetDeployEntry(cd.id, out row))
                    {
                        own = new List<string>();
                        foreach (var g in row.dps)
                        {
                            string sec;
                            if (secOf.TryGetValue(g, out sec) && !own.Contains(sec))
                                own.Add(sec);
                        }
                        own.Sort(StringComparer.Ordinal);
                    }
                    // row present but no section resolvable => fall back to
                    // the kandidatenmenge (absence of a resolvable section
                    // is not knowledge of a section).
                    seeds[cd.id] = own != null && own.Count > 0 ? own.ToArray() : arr;
                }
            }
            catch { }
            return seeds;
        }

        // EXPLAIN disclosure: whenever the evidence chain MOVED (an event
        // changed a belief), log the whole trail once. Lines carry
        // EREIGNIS + REGEL + section GUID/name only - no coordinates. A
        // Player.log grep for "SectionSpace::" replays why the belief moved.
        string _lastExplainTrail = "";
        void LogExplainTrail(Tac.SectionSpace space)
        {
            var trail = space.ExplainTrail();
            var joined = string.Join("\n", trail.ToArray());
            if (joined == _lastExplainTrail) return;
            _lastExplainTrail = joined;
            foreach (var line in trail) Debug.Log("SectionSpace::" + line);
        }

        // ------------------------------------------------------------------
        void Poll()
        {
            var sd = DataStore.sagaSessionData;
            if (sd == null || sd.gameVars == null) return;
            string key = SessionKey();
            if (key == null) return;
            if (key != _sessionKey) Safe("SessionStart", () => SessionStart(key));

            var gv = sd.gameVars;
            int round = Math.Max(1, gv.round);

            // restore/resync detector: a reloaded session replaces the log;
            // our cursor beyond the list end can only mean a seq discontinuity
            var logger = sd.missionLogger;
            if (logger != null && logger.logItems != null && logger.logItems.Count < _drainedLog)
            {
                _drainedLog = 0;
                _heroActOcc.Clear();   // P40: the replay re-derives the
                                       // activation occurrence counts from
                                       // row 0 - stale counters would tag
                                       // the replayed flips differently and
                                       // break the cross-resync dedup.
                Safe("Resync", Resync);
            }

            // round boundary: the finished round becomes public fact
            Safe("RoundEdge", () =>
            {
                if (round != _round)
                {
                    if (_round > 0) Append("RoundEnd", _round, null);
                    _round = round;
                }
            });

            // M8/F5 clock watch: ModifyRndLimit events (MarkRuntimeDirty)
            // surface here as the public event RoundLimitChanged - the feed
            // gate re-derives posture; a start snapshot alone went stale.
            Safe("RoundLimit", () =>
            {
                if (_runtimeDirty || _lastRoundLimit == -2)
                {
                    _runtimeDirty = false;
                    long lim = EffectiveRoundLimit(gv, TryMissionProperties());
                    if (_lastRoundLimit != -2 && lim != _lastRoundLimit)
                        Append("RoundLimitChanged", round, P("roundLimit", lim));
                    _lastRoundLimit = lim;
                }
            });

            // P33-H4b: the mission-file win wiring (VictoryConditions) is
            // (re)claimed whenever the derivation moves. Cheap and stateless
            // per poll; the payload-canon dedup keeps the stream append-only.
            Safe("PollVictory", () => PollVictory(round));

            // P33-H4c (CONCEPT_missionsachse §2.4): the attackable mission
            // objects (own "can attack (Health: N" text) ride the same law -
            // per-GUID canon dedup, restatements only when a row MOVED.
            Safe("PollObjects", () => PollObjects(round));

            // M6s-B7 causal order (Player-19 law): damage first, then the
            // table's words about it. The wheel dials are polled BEFORE the
            // logger drain and the objective HUD, so a shot observed in the
            // same batch as the shooter's end-of-turn checkbox line keeps the
            // causal sequence shot -> close (strike credit depends on it).
            Safe("PollGroups", () => PollGroups(round));

            // R-A: digital door flips (snapshot diff, one event per observed
            // change). Independent of the shot->close causal ordering above.
            Safe("PollDoors", () => PollDoors(round));

            // S-A: section visibility + interactable entity flags (same
            // snapshot-dedup law as the doors; audit-trail facts, no causal
            // ordering obligation against the shot->close pair).
            Safe("PollSections", () => PollSections(round));
            Safe("PollEntities", () => PollEntities(round));

            // threat + objective (public HUD state)
            Safe("ThreatObjective", () =>
            {
                long threat = gv.currentThreat;
                if (threat != _threat)
                {
                    if (_threat != 0 || Feed.Count > 0)
                        Append("ThreatSpend", round, P("balance", threat));
                    _threat = threat;
                }
                var obj = gv.currentObjective;
                if (!string.Equals(obj ?? "", _objective ?? ""))
                {
                    Append("ObjectiveChange", round, new Dictionary<string, object>
                        { { "objective", obj ?? "" },
                          { "objectiveEnglish", EnglishObjective(obj ?? "") } });
                    _objective = obj ?? "";
                }
            });

            // mission logger: what the App wrote for the player's own log
            Safe("DrainLogger", () => DrainLogger(round));

            // hero markers (checkbox fallback for sessions without the
            // M6s-B7 activation lines)
            Safe("PollHeroes", () => PollHeroes(round));
        }

        void SessionStart(string key)
        {
            _sessionKey = key;
            Feed = new Tac.WorldEventFeed(key);
            TacticalAIBridge.Feed = Feed;
            _drainedLog = 0;
            _round = 0;
            _threat = 0;
            _objective = null;
            _lastVictoryCanon = "";   // P33-H4b: fresh mission, fresh claim
            _objectRowCanon.Clear();  // P33-H4c: same law for the object rows
            _objectsNoneN = -1;       // P34-A4: fresh mission, fresh diagnose
            _victoryNoneN = -1;
            _wheels.Clear();
            _seenGroups.Clear();
            _heroWounded.Clear();
            _heroDefeated.Clear();
            _heroActivated.Clear();
            _heroLoggedActivated.Clear();
            _heroActOcc.Clear();       // P40: same law - new session, new
                                       // activation occurrence counters.
            _heroEntryEmitted.Clear();
            _doors.Clear();
            // S-A: section/entity snapshots reset per session; their FIRST
            // readable poll claims the initial visible/hidden state as
            // resync facts (see PollSections/PollEntities) - the tile and
            // entity managers are not guaranteed to be populated yet at
            // this very moment, so no baseline is taken here.
            _sections.Clear();
            _entities.Clear();
            _ctrlCache = null;

            var sd = DataStore.sagaSessionData;
            var mp = TryMissionProperties();
            string mission = mp != null ? (mp.missionName ?? mp.missionID ?? "mission") : "mission";
            string objective = (sd.gameVars.currentObjective ?? null)
                               ?? (mp != null ? mp.startingObjective : null) ?? "";
            _objective = objective;
            _round = Math.Max(1, sd.gameVars.round);
            _threat = sd.gameVars.currentThreat;
            _lastRoundLimit = EffectiveRoundLimit(sd.gameVars, mp);
            _objectiveForEmpire = ObjectiveIsImperialDirective();
            Append("MissionStart", _round, new Dictionary<string, object>
            {
                { "objective", objective },
                { "objectiveEnglish", EnglishObjective(objective) },
                { "priorityTarget", mp != null ? mp.priorityTargetType.ToString() : "Rebel" },
                // M8/F5: the user's roundLimitToggle decides whether a clock
                // exists at all (setting 0 = off: the game never runs the
                // limit event); runtime value wins over authored (-1 = none).
                { "roundLimit", _lastRoundLimit },
                { "mission", mission },
                { "missionType", mp != null ? mp.missionType.ToString() : "Story" },
                // M23 (T. ruling "A"): the Empire campaign authored its
                // objective line as the IMPERIAL task list - a fact the
                // table itself states (chosen campaign), not a hidden read.
                { "objectiveForEmpire", _objectiveForEmpire ? 1L : 0L },
                // P94 Schicht 1: printed briefing rules (WinClauseWorker).
                { "missionRules", CollectMissionRules() },
            });
            _objective = objective;   // MissionStart is the objective baseline;
                                      // ObjectiveChange only fires on real change.

            // Player-25-B (F2, card t_4fd126ad): already-deployed troops are
            // restated as Spawn {resync:true} - the SAME mechanism the
            // re-log uses (see Resync). "State at feed start is not a delta"
            // still holds: these are resync FACTS, not claimed events; the
            // dials stay baseline (no GroupDamage restatement here). Without
            // this, a start roster (DG015/DG047 in the Player-25 log) never
            // appears in the feed and stays invisible to Wachzone, mask and
            // group Explain. Mid-mission resumes hit the same path with a
            // populated board - exactly what the re-log restates too, and
            // the Spawn projection is idempotent (Deployed/round-first-wins).
            // Player-22 law applies verbatim: APPEND FIRST, mark seen ONLY on
            // success - a throwing Append leaves the group unseen, and the
            // next poll's first-seen path retries it (never swallow a spawn).
            foreach (var cd in DataStore.deployedEnemies)
            {
                if (cd == null || cd.isDummy) continue;
                try
                {
                    Append("Spawn", _round, new Dictionary<string, object>
                    {
                        { "group", cd.id },
                        { "size", (long)Math.Max(1, cd.size) },
                        { "name", cd.name ?? "" },
                        { "critical", DeploymentCritical(cd.id) },
                        { "resync", true },
                    });
                }
                catch (Exception ex)
                {
                    if (!_spawnWarned.Contains(cd.id))
                    {
                        _spawnWarned.Add(cd.id);
                        Debug.LogWarning("WorldEvents::session spawn append failed, "
                            + "group stays unseen for retry: " + ex.Message);
                    }
                    continue;   // NOT marked seen - honest retry next poll
                }
                _seenGroups.Add(cd.id);
                _wheels[cd.id] = (int[])cd.woundTrackerValue.Clone();
            }
            // R-A: same law for the digital door states (a door authored
            // open at mission start is baseline, not an event).
            foreach (var d in MissionDoors())
                _doors[d.GUID.ToString()] = d.doorOpen;
            Debug.Log("WorldEvents::session " + key + " mission=" + mission
                      + " build=" + TacticalAiBuildStamp.Value
                      + " objective=\"" + objective + "\"");
        }

        // -------------------------------------------------------- logger feed
        void DrainLogger(int round)
        {
            var sd = DataStore.sagaSessionData;
            var logger = sd == null ? null : sd.missionLogger;
            if (logger == null || logger.logItems == null) return;
            var items = logger.logItems;
            while (_drainedLog < items.Count)
            {
                var it = items[_drainedLog++];
                if (it == null || string.IsNullOrEmpty(it.message)) continue;
                int r = Math.Max(1, it.round);
                // M8/F1: LogItem.message is the LOCALIZED rich-text piece
                // (label + colored NAME); the raw card name is the last
                // color span - the raw-text compare of M5 never matched in
                // the shipping game and leaked labels into GroupId/hash.
                var name = Tac.MissionLogText.ExtractRawName(it.message);
                if (string.IsNullOrEmpty(name)) continue;
                // P41 (T. ruling 21.11): a GroupActivation line naming the
                // 3-hero BONUS TOKEN is not a hero and not a group - the
                // marker is owned by a hero only through the new assignment
                // (whose flips write the HERO's name). Restored pre-P41
                // sessions still carry such old lines in their log: honest
                // silence (Null-Law - a phantom name gets no event).
                if (it.missionLogType == Saga.MissionLogType.GroupActivation
                    && IsDummyName(name))
                    continue;
                switch (it.missionLogType)
                {
                    case Saga.MissionLogType.GroupDefeated:
                        {
                            // heroes and groups share the log kind - resolve
                            // by what is actually deployed (public state)
                            if (_heroDefeated.Contains(name) || IsHeroName(name))
                                Append("HeroDefeated", r, P("hero", name));
                            else
                                Append("Death", r, P("group", IdForName(name)));
                            break;
                        }
                    case Saga.MissionLogType.GroupRemoved:
                        Append("Removal", r, P("group", IdForName(name)));
                        break;
                    case Saga.MissionLogType.GroupActivation:
                        // M6s-B7: heroes now WRITE this line too (SagaHGPrefab
                        // logs the end-of-turn checkbox flip) - the log order
                        // IS the table order, so "the hero whose turn closed
                        // after the event did it" runs on real, causally
                        // ordered data (M10b law finally fed correctly).
                        // Imperial popups keep their ActivationStart meaning.
                        if (!IsHeroName(name)) Append("ActivationStart", r, P("group", IdForName(name)));
                        else
                        {
                            // P40 (Player-39): occurrence-counted tag. With
                            // ≤2 heroes a hero owns TWO activation tiles and
                            // closes two turns per round - EVERY flip is the
                            // public fact it is (the HeroActivated count the
                            // App's own view reads must equal the tiles the
                            // table flipped). First flip of a hero-round keeps
                            // the bare name#round tag; later flips append the
                            // occurrence. A resync re-drain replays the same
                            // lines onto a cleared counter => identical tags,
                            // the cross-resync dedup memory holds.
                            var k = name + "#" + r;
                            int occ;
                            _heroActOcc.TryGetValue(k, out occ);
                            _heroActOcc[k] = occ + 1;
                            if (_heroLoggedActivated.Add(occ == 0 ? k : k + "#" + occ))
                                Append("HeroActivated", r, P("hero", name));
                        }
                        break;
                    case Saga.MissionLogType.PlayerSelection:
                        // S-A (concept 5.4): the prompt-button choice the
                        // player made (PromptBox.cs:95 button / :80 cancel)
                        // joins the stream as a typed fact. The projection
                        // stays inert (audit trail + hash); the JOIN is
                        // consumer-side seq/round adjacency to the
                        // EntityInteract/DoorOpen flips the choice caused.
                        // MissionLogText.ExtractRawName returns the value-
                        // colour span = the raw button text (the Player-
                        // Selection format is label-span + value-span, same
                        // law as GroupActivation).
                        Append("PlayerSelection", r, P("name", name));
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
                        break;
                }
            }
        }

        // ------------------------------------------------------- group wheels
        // Player-22 (T. 04.11, objective-panel screenshot): is this
        // group's DEFEAT wired into the scenario? Read at emit time from the
        // deployment override registry (SagaGameVars.dgOverrides) - the
        // game's OWN ledger: ParseMission seeds it for every initial group
        // (SagaController.cs:360-370) and the event deploy actions fill it
        // for event spawns; both copies carry defeatedTrigger/defeatedEvent
        // (DeploymentGroupOverride.cs:87-88 and 139-140). A non-empty GUID
        // means "when this group falls, mission machinery fires" - the
        // FACT that separates EMPIRE2's diner garrison (Elite officer DG006
        // + Riot Troopers DG047, both wired) from ambient waves (Stormtrooper
        // DG002, Probe Droids DG012, unwired). No guessing, no text parsing.
        static bool DeploymentCritical(string groupId)
        {
            var sd = DataStore.sagaSessionData;
            if (sd == null || sd.gameVars == null || string.IsNullOrEmpty(groupId))
                return false;
            var ovrd = sd.gameVars.GetDeploymentOverride(groupId);
            return ovrd != null
                && (ovrd.setTrigger != Guid.Empty || ovrd.setEvent != Guid.Empty);
        }

        void PollGroups(int round)
        {
            // Player-25 M14e (T. 07.11): the Spawn payload DOES carry
            // the entry point now ("dp" + "section", ledger-backed) - the
            // old Player-22 verdict ("there is NO group->DP ledger to read,
            // so the dp key stays out until one exists") is SUPERSEDED:
            // CONCEPT_standort_ledger_v2 built exactly the ledger it
            // demanded - authored mission entries from round 0, Active
            // runtime deploys, persisted across restores. Absence is still
            // explicit: multi-DP authored sets and None placements carry NO
            // dp key (no single claim), so the key never becomes a guessing
            // surface; the set travels in the deploy-seed channel instead.
            // ---- original verdict, kept for the record ----
            // there is NO group->DP ledger to read.
            // GetActiveDeploymentPoint is a pure CHOOSE function and records
            // nothing (MapEntityManager.cs:501-534); the ONE recording is
            // DeploymentManager.lastActiveDPByCard, written ONLY on the
            // ovrd.Active branch (DeploymentManager.cs:327-332). The routine
            // flows never write it: starting groups and the
            // reinforcement/landing/onslaught popups run the ovrd==null
            // branch (DeployGroupList -> DeploymentManager.cs:376, called
            // from SagaDeploymentPopup.cs:211), and the DoMultipleDeployment
            // custom-override list is highlight-only
            // (DeploymentManager.cs:416-440). Emitting "dp" for the narrow
            // override flows alone would make a MISSING key ambiguous
            // ("unreadable flow" vs "no DP") - a guessing surface for every
            // consumer. NIE RATEN: the key stays out of the vocabulary until
            // a real deploy-path ledger exists (own card).
            // ---- end record ----
            foreach (var cd in DataStore.deployedEnemies)
            {
                if (cd == null || cd.isDummy) continue;
                if (!_seenGroups.Contains(cd.id))
                {
                    // Player-22 (T. 04.11 EMPIRE2 log): APPEND FIRST,
                    // mark seen ONLY on success. The vocabulary law throws
                    // on an unregistered payload key; the old order marked
                    // the group seen BEFORE Append, so one throw swallowed
                    // that spawn forever (the Elite officer and the
                    // Ordnungssoldaten never reached the feed and the strike
                    // law starved - quiet until the ORD lines went dumb).
                    // A failing Append now leaves the group unseen: next
                    // poll retries it, and the throw is quarantined to THIS
                    // group - the others still get their first-seen event.
                    try
                    {
                        var spawnPayload = new Dictionary<string, object>
                        {
                            { "group", cd.id },
                            { "size", (long)Math.Max(1, cd.size) },
                            // Player-19: the deployment-card display name (the
                            // same name the table reads). Public; powers the
                            // designation collision law and the strike law.
                            { "name", cd.name ?? "" },
                            // Player-22: scenario-critical defeat wiring (see
                            // DeploymentCritical) - fact, always explicit.
                            { "critical", DeploymentCritical(cd.id) },
                        };
                        // M14e (T. 07.11, CONCEPT_standort_ledger_v2):
                        // the entry DP this group came through, read from
                        // the durable deploy ledger. The Player-22 verdict
                        // below ("no group->DP ledger exists") is RETIRED:
                        // the ledger now covers Active runtime deploys AND
                        // authored mission entries; a multi-DP authored set
                        // makes no single claim (no dp key - absence stays
                        // honest, the seed channel carries the set), None
                        // deployments carry no row at all.
                        var sessLed = DataStore.sagaSessionData;
                        Saga.DeployLedgerRow ledRow;
                        if (sessLed != null && sessLed.TryGetDeployEntry(cd.id, out ledRow)
                            && ledRow.dps.Count == 1)
                        {
                            spawnPayload["dp"] = ledRow.dps[0];
                            var em = EntityManagerOrNull();
                            Guid gid;
                            if (em != null && Guid.TryParse(ledRow.dps[0], out gid))
                            {
                                var dpe = em.GetEntity(gid);
                                if (dpe != null)
                                {
                                    var own = SectionRehomeLive.Resolve(dpe.GUID.ToString(), dpe.mapSectionOwner.ToString());
                                    if (own != "00000000-0000-0000-0000-000000000000")
                                        spawnPayload["section"] = own;
                                }
                            }
                        }
                        Append("Spawn", round, spawnPayload);
                    }
                    catch (Exception ex)
                    {
                        if (!_spawnWarned.Contains(cd.id))
                        {
                            _spawnWarned.Add(cd.id);
                            Debug.LogWarning("WorldEvents::spawn append failed, group stays "
                                + "unseen for retry: " + ex.Message);
                        }
                        continue;   // NOT marked seen - honest retry next poll
                    }
                    _seenGroups.Add(cd.id);
                    _wheels[cd.id] = (int[])cd.woundTrackerValue.Clone();
                    continue;
                }
                int[] prev;
                if (!_wheels.TryGetValue(cd.id, out prev))
                {
                    // the card list rebuilt under us (save-restore): wheel
                    // history is gone -> full re-log, never a guess
                    prev = (int[])cd.woundTrackerValue.Clone();
                    _wheels[cd.id] = prev;
                    Resync();
                    return;
                }
                int n = Math.Min(Math.Max(cd.size, 1), Math.Min(prev.Length, cd.woundTrackerValue.Length));
                for (int i = 0; i < n; i++)
                {
                    int cur = cd.woundTrackerValue[i];
                    if (cur == prev[i]) continue;
                    prev[i] = cur;
                    Append("GroupDamage", round, new Dictionary<string, object>
                    {
                        { "group", cd.id },
                        { "figure", (long)i },
                        { "wheel", (long)cur },
                        { "health", (long)cd.health },
                    });
                }
            }
        }

        // ---------------------------------------------------------- door state
        // R-A: poll the DIGITAL door state. The list DataStore.mission
        // .mapEntities is the very object list the door prefabs wrap
        // (SagaController.cs:461 -> InstantiateEntities), so Door.doorOpen
        // read here is the same field DoorPrefab.ModifyEntity flips
        // (DoorPrefab.cs:108-120 via MapEntityManager.ModifyEntityCoroutine)
        // - no scene traversal, works for hidden sections too. Dedup law =
        // snapshot diff (one event per observed change). Honest boundary:
        // a PHYSICALLY opened table door never moves this field and stays
        // invisible to the feed; we never infer it from figure traffic.
        void PollDoors(int round)
        {
            foreach (var d in MissionDoors())
            {
                string id = d.GUID.ToString();
                bool prev;
                if (!_doors.TryGetValue(id, out prev))
                {
                    // first sight mid-mission: baseline WITHOUT an event -
                    // we did not witness the flip, so we claim nothing.
                    _doors[id] = d.doorOpen;
                    continue;
                }
                if (d.doorOpen == prev) continue;
                _doors[id] = d.doorOpen;
                Append(d.doorOpen ? "DoorOpen" : "DoorClosed", round,
                       new Dictionary<string, object>
                       {
                           { "door", id },
                           { "name", d.name ?? "" },
                       });
            }
        }

        static System.Collections.Generic.IEnumerable<Saga.Door> MissionDoors()
        {
            var ents = DataStore.mission != null ? DataStore.mission.mapEntities : null;
            if (ents == null) yield break;
            foreach (var me in ents)
            {
                var d = me as Saga.Door;
                if (d != null) yield return d;
            }
        }

        // ------------------------------------------------ S-A section state
        // S-A (card t_00fda230): section visibility is polled through the
        // app's OWN accessor TileManager.IsMapSectionActive - the live list
        // it answers from is DataStore.mission.mapSections on the fresh path
        // and the RESTORED copy after save/restore (SagaController
        // ContinueGame -> tileManager.RestoreState rebinds the list;
        // DataStore.mission is re-read from the mission file and would read
        // dead there). GUID/name identity stays the mission file's catalog.
        // Loch-Gesetz: the payload carries the section GUID + the app's own
        // section name - never tiles, never cell coordinates.
        void PollSections(int round)
        {
            var tm = TileManagerOrNull();
            if (tm == null || !tm.tilesLoaded) return;   // not readable yet:
            var secs = DataStore.mission != null ? DataStore.mission.mapSections : null;
            // never baseline on an empty/partial view (door law applies:
            // first sight is only trusted once the manager answers).
            if (secs == null) return;
            foreach (var s in secs)
            {
                if (s == null) continue;
                string id = s.GUID.ToString();
                bool live = tm.IsMapSectionActive(s.GUID);
                bool prev;
                if (!_sections.TryGetValue(id, out prev))
                {
                    // first sight: baseline. An ALREADY visible section is
                    // claimed as current-state fact (resync:true) - the feed
                    // started after the activation and S-B needs the initial
                    // visible inventory deterministically.
                    _sections[id] = live;
                    if (live)
                        Append("SectionActivated", round, new Dictionary<string, object>
                        {
                            { "section", id },
                            { "name", s.name ?? "" },
                            { "resync", true },
                        });
                    continue;
                }
                if (live == prev) continue;
                _sections[id] = live;
                // Deactivation: snapshot updated, NO kind (concept consumes
                // activation only; a later re-activation re-emits honestly).
                if (!live) continue;
                Append("SectionActivated", round, new Dictionary<string, object>
                {
                    { "section", id },
                    { "name", s.name ?? "" },
                });
            }
        }

        // ------------------------------------------------- S-A entity flags
        // S-A: Token/Terminal/Crate entityProperties.isActive diff. Live
        // reads through MapEntityManager.GetEntity (the manager's list holds
        // the objects the prefabs mutate on BOTH paths - fresh and restore);
        // the mission file's list is the identity catalog only. entity
        // .entityProperties is replaced wholesale by ModifyEntity(props)
        // (TerminalPrefab.cs ModifyEntity), so the read goes through the
        // entity object EVERY poll, never a cached props reference.
        void PollEntities(int round)
        {
            var mem = EntityManagerOrNull();
            var ents = DataStore.mission != null ? DataStore.mission.mapEntities : null;
            if (mem == null || ents == null) return;
            foreach (var me in ents)
            {
                if (me == null) continue;
                // Interactable set is the concept's 5.1 list minus the door
                // (its own R-A kind; DoorPrefab normalizes isActive=true at
                // init). DP/Highlight/Tile isActive = validity/visibility
                // plumbing - feeding it would be a false "interaction".
                if (me.entityType != Saga.EntityType.Token
                    && me.entityType != Saga.EntityType.Terminal
                    && me.entityType != Saga.EntityType.Crate) continue;
                string id = me.GUID.ToString();
                var live = mem.GetEntity(me.GUID) ?? me;
                bool cur = live.entityProperties != null && live.entityProperties.isActive;
                bool prev;
                if (!_entities.TryGetValue(id, out prev))
                {
                    // first sight: baseline. The ctor default for isActive
                    // is TRUE, so a deviating hidden entity is a current-
                    // state fact worth claiming (resync:true); entities in
                    // their default state stay silent (not ~30 no-op events).
                    _entities[id] = cur;
                    if (!cur)
                        Append("EntityInteract", round, EntityPayload(id, live, cur, true));
                    continue;
                }
                if (cur == prev) continue;
                _entities[id] = cur;
                Append("EntityInteract", round, EntityPayload(id, live, cur, false));
            }
        }

        static Dictionary<string, object> EntityPayload(string id, Saga.IMapEntity e,
                                                        bool active, bool resync)
        {
            var p = new Dictionary<string, object>
            {
                { "entity", id },
                { "name", e.name ?? "" },
                { "active", active },
            };
            // Data-existence law: the section anchor rides ONLY when the
            // entity's OWN mapSectionOwner is set - a fact of the data
            // model (swap-corrected live object), never an estimate.
            try { if (e.mapSectionOwner != Guid.Empty)
                    p["section"] = SectionRehomeLive.Resolve(
                        e.GUID.ToString(), e.mapSectionOwner.ToString()); }
            catch { }
            if (resync) p["resync"] = true;
            return p;
        }

        // ============================================ P33-H4b VictoryConditions
        // CONCEPT_missionsachse §1: the mission's win wiring is PUBLIC in the
        // mission file (fixedAlly/specificAlly, useAllyDefeated+end wiring,
        // escape-vocabulary entities whose button ends the mission) and read
        // by nobody today. The derivation follows the MissionDpAnchors law:
        // READ FIELDS, NEVER GUESS, fail-open to null - nothing parseable
        // emits NOTHING (Null-Law: streams stay exactly today's).
        // Everything below reads DataStore.mission (the parsed file the
        // table itself opens) + DataStore card lists - public data.
        string _lastVictoryCanon = "";
        // P34-A4 NullLawDiagnose one-shot state (-1 = nothing diagnosed yet).
        int _objectsNoneN = -1;
        int _victoryNoneN = -1;

        /// Escape/evac hint vocabulary (lowercase substring on the entity's
        /// OWN authored name/text/button text - the same class of public
        /// table text DerivePosture reads).
        static readonly string[] EscapeHintWords =
            { "escape", "evac", "flucht", "flieh", "entkommen", "flee" };
        /// Kill vocabulary (word-prefix law, EN+DE shipped vocabularies) -
        /// ONLY consulted on an event's own name/eventText that also names
        /// the axis figure by display name.
        static readonly string[] KillVocab =
            { "execut", "execution", "erschosse", "erschossen", "killed",
              "getötet", "getotet", "defeated", "besiegt", "erlegen",
              "ausgeschaltet" };
        /// P34-A2 (T., card t_1787135b): a CLAIM sentence is NOT a lose
        /// sentence - "If a protester is defeated, the Empire claims it" /
        /// "beansprucht das Imperium ihn" names the ATTACKER side, and the
        /// other side is the one that loses the object. Consulted LAST in
        /// OutcomeSideOfText (fixed order keeps today's lose/win sentences
        /// deciding exactly as before). EN + authored-DE stems only.
        static readonly string[] ClaimWords = { "claim", "beanspruch" };
        static readonly string[] ClaimEmpireMarks = { "empire", "imperium" };
        static readonly string[] ClaimRebelMarks = { "rebel", "rebellen" };
        /// Printed-number keys, EN + authored-DE (card A2: files authored in
        /// DE carry DE as their ORIGINAL - the parse law stays IDENTICAL).
        static readonly string[] HealthKeys = { "health:", "gesundheit:" };
        static readonly string[] DefenseKeys = { "defense:", "verteidigung:" };
        static readonly string[] DefenseNoneWords = { "none", "keine" };

        // -------------------------------------------------- canonical reading
        // LANGUAGE-BRIDGE (card t_1787135b P34-A1, T. 08.11): the game is
        // selectable in ELEVEN languages and TranslationController rewrites the
        // mission texts IN PLACE at load. It preserves the authored ORIGINAL in
        // sourceText/sourceEventText (capture-once, its chokepoint); EVERY
        // producer text read below goes through these helpers, so the mission
        // grammar is language-independent for all eleven languages while the
        // UI stays translated. A file authored in another language carries that
        // language in the original field - the shipped EN+DE vocabularies apply
        // to it directly. No original (EN play, nothing injected) => fallback
        // theText/eventText, which IS the identical text (Null-Law twin).
        static string CanonText(Saga.EntityProperties ep)
        {
            if (ep == null) return "";
            return !string.IsNullOrEmpty(ep.sourceText) ? ep.sourceText : (ep.theText ?? "");
        }
        static string CanonButton(Saga.ButtonAction b)
        {
            if (b == null) return "";
            return !string.IsNullOrEmpty(b.sourceText) ? b.sourceText : (b.buttonText ?? "");
        }
        static string CanonEventText(Saga.MissionEvent e)
        {
            if (e == null) return "";
            return !string.IsNullOrEmpty(e.sourceEventText) ? e.sourceEventText : (e.eventText ?? "");
        }

        void PollVictory(int round)
        {
            var evs = TryBuildVictoryEvents();
            string canon = VictoryCanon(evs);
            if (canon == "")
            {
                // P34-A4 NullLawDiagnose: a Null-Law producer that emits
                // NOTHING must SAY it looked and found nothing (Player-34:
                // the silence, not the Null-Law, was the error). ONE line per
                // state, counters reset in SessionStart (measured candidates).
                int cand = 0;
                try
                {
                    var m = DataStore.mission;
                    if (m != null)
                    {
                        if (m.globalEvents != null) cand += m.globalEvents.Count;
                        if (m.mapSections != null)
                            foreach (var s in m.mapSections)
                                if (s != null && s.missionEvents != null) cand += s.missionEvents.Count;
                    }
                }
                catch { }
                if (cand != _victoryNoneN)
                {
                    _victoryNoneN = cand;
                    Debug.Log("WorldEvents::victorynone candidates=" + cand
                              + " parsed=0 [Null-Law: no parseable victory wiring]");
                }
                return;
            }
            if (canon == _lastVictoryCanon) return;
            _victoryNoneN = -1;   // claim moved: a later empty state re-diagnoses
            // The claim MOVED (mission load, or a late-resolvable ally name
            // / zone). Re-state the FULL claim: the projection is idempotent
            // (scalars last-wins, zones additive), so repeating is honest.
            _lastVictoryCanon = canon;
            foreach (var p in evs)
                Append("VictoryConditions", round, new Dictionary<string, object>(p));
            Debug.Log("WorldEvents::victory r" + round
                      + " axis=" + (Get2(evs, "actorName") ?? "")
                      + " imp=" + (Get2(evs, "imperialWinBy") ?? "")
                      + " reb=" + (Get2(evs, "rebelWinBy") ?? "")
                      + " zones=" + evs.Count + " [public mission-file wiring]");
        }

        // ============================================ P33-H4c MissionObject
        // CONCEPT_missionsachse §2.4 (T., hart): objects carrying the
        // printed board rule "can attack X (Health: N, Defense: ...)" in
        // their OWN canonical EN theText become facts. The producer READS
        // FIELDS (attack text numbers, own section, printed setup position,
        // RAW button texts, WIRED event names, the outcome sentence side of
        // the wired end event) and never guesses; the POLARITY LADDER is
        // Core law (WorldEventVector.DeriveObjectPolarity), not a claim
        // here. Nothing parseable => no event (Null-Law). failImperial/
        // failRebel are dead flags (measured 0x true across the shipped
        // collection) and are NEVER read. FAIRNESS GRENZE: only the printed
        // TEXT values and the authored wiring are consulted - never a
        // runtime damage counter, never currentHealth, never the DamageTracker.
        // Dedup is PER ENTITY GUID (a late-resolvable section legitimately
        // restates the row; the projection is last-wins per GUID).
        readonly Dictionary<string, string> _objectRowCanon =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// Attack sentence vocabulary (canonical EN file; "angreifen" kept
        /// for authored DE mission files, same law).
        static readonly string[] AttackWords = { "can attack", "angreifen" };
        /// Outcome sentence vocabulary of a WIRED end event (P3 evidence,
        /// EN+DE shipped authoring vocabularies). First group that matches
        /// (fixed order) decides the losing side - deterministic.
        static readonly string[] LoseRebels =
            { "rebels lose", "rebel lose", "rebellen verlieren" };
        static readonly string[] LoseEmpire =
            { "empire lose", "imperial lose", "imperials lose",
              "imperium verliert", "imperium verlieren" };
        static readonly string[] WinRebels =
            { "rebels win", "rebel win", "rebellen gewinn" };
        static readonly string[] WinEmpire =
            { "empire win", "imperial win", "imperials win", "imperium gewinn" };

        void PollObjects(int round)
        {
            var evs = TryBuildObjectEvents();
            if (evs.Count == 0)
            {
                // P34-A4 NullLawDiagnose (see PollVictory): one line per
                // state - objects-none names how many entities were scanned.
                int cand = 0;
                try
                {
                    var m = DataStore.mission;
                    if (m != null && m.mapEntities != null) cand = m.mapEntities.Count;
                }
                catch { }
                if (cand != _objectsNoneN)
                {
                    _objectsNoneN = cand;
                    Debug.Log("WorldEvents::objects-none candidates=" + cand
                              + " parsed=0 [Null-Law: no attack sentence in the canonical texts]");
                }
                return;
            }
            _objectsNoneN = -1;   // rows exist again: state changed
            var sb = new System.Text.StringBuilder();
            foreach (var p in evs)
            {
                object gv;
                var key = p.TryGetValue("entity", out gv) ? gv as string : "";
                if (string.IsNullOrEmpty(key)) continue;
                string row = ObjectRowCanon(p);
                string old;
                if (_objectRowCanon.TryGetValue(key, out old) && old == row) continue;
                _objectRowCanon[key] = row;
                Append("MissionObject", round, new Dictionary<string, object>(p));
                // P36: the separator alone made sb NEVER grow - the summary
                // line below was dead code in dev.13/14 (the events were in
                // the feed all along; Player-36's REPLAN trigger=MissionObject
                // proves it while the log stayed silent). Feed the name.
                object nmv;
                sb.Append(p.TryGetValue("name", out nmv) ? nmv as string : key);
                if (sb.Length > 0) sb.Append(" +");
            }
            if (sb.Length == 0) return;                    // nothing MOVED
            Debug.Log("WorldEvents::objects r" + round
                      + " restated=" + sb.ToString().Trim().Split('+').Length
                      + " parsed=" + evs.Count + " [public mission-file text]");
        }

        static string ObjectRowCanon(Dictionary<string, object> p)
        {
            var keys = new List<string>(p.Keys);
            keys.Sort(StringComparer.Ordinal);
            var s = "";
            foreach (var k in keys) s += k + "=" + p[k] + ";";
            return s;
        }

        /// <summary>The derivation (mission-file order scan; per entity the
        /// FIRST matching wiring wins - deterministic, no sorting surprises).
        /// Empty list = nothing parseable = Null-Law.</summary>
        List<Dictionary<string, object>> TryBuildObjectEvents()
        {
            var outp = new List<Dictionary<string, object>>();
            try
            {
                var m = DataStore.mission;
                if (m == null || m.mapEntities == null) return outp;
                var all = new List<Saga.MissionEvent>();
                if (m.globalEvents != null) all.AddRange(m.globalEvents);
                if (m.mapSections != null)
                    foreach (var s in m.mapSections)
                        if (s != null && s.missionEvents != null) all.AddRange(s.missionEvents);
                var mem = EntityManagerOrNull();

                foreach (var en in m.mapEntities)
                {
                    if (en == null || en.entityProperties == null) continue;
                    var ep = en.entityProperties;
                    long health, defense; bool hasDef;
                    // THE gate: the object's OWN printed attack sentence with
                    // a plain Health number. "Health: *N*" (variable-driven)
                    // is explicitly NOT parseable - never a guess (Null-Law).
                    // canonical ORIGINAL text (P34-A1): the DE-injected live
                    // text never reaches the grammar - eleven languages, one law.
                    if (!TryParseAttackText(CanonText(ep), out health, out defense, out hasDef))
                        continue;
                    var name = (en.name ?? "").Trim();
                    if (name.Length == 0) continue;        // identity required

                    var live = mem != null ? mem.GetEntity(en.GUID) : null;
                    var src = live != null ? live : en;

                    var p = new Dictionary<string, object>();
                    p["name"] = name;
                    p["entity"] = en.GUID.ToString();
                    if (src.mapSectionOwner != Guid.Empty)
                        p["section"] = SectionRehomeLive.Resolve(
                            src.GUID.ToString(), src.mapSectionOwner.ToString());
                    if (src.entityPosition != null)
                        p["position"] = Num(src.entityPosition.X) + ";" + Num(src.entityPosition.Y);
                    p["health"] = health;
                    if (hasDef) p["defense"] = defense;
                    // P38 (card t_11ebb843): the AUTHORED entity type, raw
                    // enum name lower-cased (public mission-file field, the
                    // CORE NeutralPrey law classifies it; data-existence:
                    // an entity that does not carry the enum simply never
                    // reaches this line - every parseable entity does).
                    p["entityType"] = en.entityType.ToString().ToLowerInvariant();

                    // P1 raw evidence + the wired events behind the buttons.
                    var btns = new List<string>();
                    var names = new List<string>();
                    var wired = new List<Saga.MissionEvent>();
                    string outcome = "";
                    if (ep.buttonActions != null)
                        foreach (var b in ep.buttonActions)
                        {
                            if (b == null) continue;
                            var bt = CanonButton(b).Trim().ToLowerInvariant();   // P34-A1
                            if (bt.Length > 0 && !btns.Contains(bt)) btns.Add(bt);
                            if (b.eventGUID == Guid.Empty) continue;
                            var ev = FindEvent(all, b.eventGUID);
                            if (ev == null) continue;
                            var evn = (ev.name ?? "").Trim().ToLowerInvariant();
                            if (evn.Length > 0 && !names.Contains(evn)) names.Add(evn);
                            if (!wired.Contains(ev)) wired.Add(ev);
                            // direct: the WIRED event itself ends the mission
                            if (outcome == "" && HasEndAction(ev))
                                outcome = OutcomeSideOfText(
                                    (ev.name ?? "") + ". " + CanonEventText(ev));   // P34-A1
                        }
                    // one hop (H4b setter/trigger law): the wired event SETS
                    // a trigger a mission-end event LISTENS to - that end
                    // event carries the outcome sentence.
                    if (outcome == "" && wired.Count > 0)
                        outcome = OutcomeSideOneHop(all, wired);

                    if (btns.Count > 0)
                    {
                        btns.Sort(StringComparer.Ordinal);
                        p["buttons"] = string.Join(";", btns.ToArray());
                    }
                    if (names.Count > 0)
                    {
                        names.Sort(StringComparer.Ordinal);
                        p["eventNames"] = string.Join(";", names.ToArray());
                    }
                    if (outcome != "") p["outcomeSide"] = outcome;
                    outp.Add(p);
                }
            }
            catch { return new List<Dictionary<string, object>>(); }   // fail-open
            return outp;
        }

        static string OutcomeSideOneHop(List<Saga.MissionEvent> all,
                                        List<Saga.MissionEvent> wired)
        {
            var setters = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in wired)
            {
                if (e == null || e.eventActions == null) continue;
                foreach (var a in e.eventActions)
                {
                    var mv = a as Saga.ModifyVariable;
                    if (mv == null || mv.triggerList == null) continue;
                    foreach (var t in mv.triggerList)
                    {
                        if (t == null || t.triggerGUID == Guid.Empty) continue;
                        if (t.setValue < 1 && t.modifyValue < 1) continue;
                        setters.Add(t.triggerGUID.ToString());
                    }
                }
            }
            if (setters.Count == 0) return "";
            foreach (var e in all)
            {
                if (e == null || !HasEndAction(e) || e.additionalTriggers == null) continue;
                foreach (var tb in e.additionalTriggers)
                {
                    if (tb == null || tb.triggerGUID == Guid.Empty || tb.triggerValue < 1) continue;
                    if (!setters.Contains(tb.triggerGUID.ToString())) continue;
                    var side = OutcomeSideOfText((e.name ?? "") + ". " + CanonEventText(e));   // P34-A1
                    if (side != "") return side;
                }
            }
            return "";
        }

        /// Fixed-order first match: which side LOSES the mission when the
        /// wired event fires? "rebels"/"empire", "" = no sentence.
        static string OutcomeSideOfText(string text)
        {
            var t = (text ?? "").ToLowerInvariant();
            if (t.Length == 0) return "";
            foreach (var s in LoseRebels) if (t.Contains(s)) return "rebels";
            foreach (var s in LoseEmpire) if (t.Contains(s)) return "empire";
            foreach (var s in WinRebels) if (t.Contains(s)) return "empire";
            foreach (var s in WinEmpire) if (t.Contains(s)) return "rebels";
            // P34-A2 claim law (LAST rung, fixed order intact): "the Empire
            // claims it" / "beansprucht das Imperium ihn" makes the CLAIMER
            // the attacker side - the OTHER side loses the object.
            bool claim = false;
            foreach (var s in ClaimWords) if (t.Contains(s)) { claim = true; break; }
            if (claim)
            {
                foreach (var s in ClaimEmpireMarks) if (t.Contains(s)) return "rebels";
                foreach (var s in ClaimRebelMarks) if (t.Contains(s)) return "empire";
            }
            return "";
        }

        /// The attack sentence gate + printed numbers. The numbers must sit
        /// in the SAME sentence window (bounded scan, never a far number).
        /// A printed '*' at the value ("Health: *8*") marks a VARIABLE-driven
        /// value: explicitly NOT parseable - never a guess (Null-Law).
        /// "Defense: None" => 0 (printed, honest); a non-plain Defense is NO
        /// fact (never a guess).
        static bool TryParseAttackText(string text, out long health,
                                       out long defense, out bool hasDef)
        {
            health = -1; defense = -1; hasDef = false;
            if (string.IsNullOrEmpty(text)) return false;
            var t = text.ToLowerInvariant();
            int at = -1;
            foreach (var w in AttackWords)
            {
                int i = t.IndexOf(w, StringComparison.Ordinal);
                if (i >= 0 && (at < 0 || i < at)) at = i;
            }
            if (at < 0) return false;
            int winEnd = Math.Min(t.Length, at + 160);
            var win = t.Substring(at, winEnd - at);
            // EN + authored-DE keys (P34-A2, identical law for both).
            bool hp = false;
            foreach (var k in HealthKeys)
                if (win.IndexOf(k, StringComparison.Ordinal) >= 0)
                { hp = TryParsePrintedInt(win, k, out health); break; }
            if (!hp) return false;
            long d;
            foreach (var k in DefenseKeys)
                if (win.IndexOf(k, StringComparison.Ordinal) >= 0)
                {
                    if (TryParsePrintedDefense(win, k, out d)) { defense = d; hasDef = true; }
                    break;
                }
            return true;
        }

        /// key -> first PLAIN number after it (asterisks/spaces skipped).
        /// A '*' directly at the number marks a variable-driven value:
        /// explicitly NOT parseable (returns false).
        static bool TryParsePrintedInt(string win, string key, out long value)
        {
            value = -1;
            int i = win.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return false;
            i += key.Length;
            while (i < win.Length && (win[i] == ' ' || win[i] == '\t')) i++;
            if (i >= win.Length || win[i] < '0' || win[i] > '9') return false;  // '*' or text
            int j = i;
            while (j < win.Length && win[j] >= '0' && win[j] <= '9') j++;
            return long.TryParse(win.Substring(i, j - i),
                                 System.Globalization.NumberStyles.None,
                                 System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        static bool TryParsePrintedDefense(string win, string key, out long value)
        {
            value = -1;
            int i = win.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return false;
            i += key.Length;
            while (i < win.Length && (win[i] == ' ' || win[i] == '\t')) i++;
            if (i >= win.Length) return false;
            if (win[i] >= '0' && win[i] <= '9')
            {
                int j = i;
                while (j < win.Length && win[j] >= '0' && win[j] <= '9') j++;
                return long.TryParse(win.Substring(i, j - i),
                                     System.Globalization.NumberStyles.None,
                                     System.Globalization.CultureInfo.InvariantCulture, out value);
            }
            foreach (var nw in DefenseNoneWords)         // EN "none" + authored DE "keine"
                if (win.Length >= i + nw.Length && string.CompareOrdinal(win, i, nw, 0, nw.Length) == 0)
                { value = 0; return true; }               // printed "Defense: None"/"Verteidigung: keine"
            return false;                                 // variable/dice law: no fact
        }

        static string Num(float v)
        {
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Get2(List<Dictionary<string, object>> evs, string key)
        {
            foreach (var p in evs)
            {
                object v;
                if (p.TryGetValue(key, out v)) return v as string;
            }
            return "";
        }

        static string VictoryCanon(List<Dictionary<string, object>> evs)
        {
            if (evs == null || evs.Count == 0) return "";
            var parts = new List<string>();
            foreach (var p in evs)
            {
                var keys = new List<string>(p.Keys);
                keys.Sort(StringComparer.Ordinal);
                var s = "";
                foreach (var k in keys) s += k + "=" + p[k] + ";";
                parts.Add(s);
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join("|", parts.ToArray());
        }

        /// <summary>The derivation. Empty list = nothing parseable (fail-open
        /// Null-Law). Deterministic: mission-file order scan, first claim
        /// wins; zones collected ordinal-deduped. ONE payload per escape
        /// zone (scalars repeat); a hunt-only mission emits one payload
        /// without a section key.</summary>
        List<Dictionary<string, object>> TryBuildVictoryEvents()
        {
            var outp = new List<Dictionary<string, object>>();
            try
            {
                var m = DataStore.mission;
                if (m == null) return outp;
                var mp = m.missionProperties;
                if (mp == null) return outp;
                string axis = !string.IsNullOrEmpty(mp.fixedAlly) ? mp.fixedAlly
                            : (mp.specificAlly ?? "");
                if (string.IsNullOrEmpty(axis)) return outp;      // no axis = no law
                string axisName = ResolveAllyName(axis);

                var all = new List<Saga.MissionEvent>();
                if (m.globalEvents != null) all.AddRange(m.globalEvents);
                if (m.mapSections != null)
                    foreach (var s in m.mapSections)
                        if (s != null && s.missionEvents != null) all.AddRange(s.missionEvents);

                // ---- hunt axis: the ally's DEFEAT ends the mission.
                // (a) direct: the event listens on ally defeat AND ends it.
                // (b) one hop: an event whose own name/text names the ally
                //     with kill vocabulary SETS a trigger (ModifyVariable),
                //     and a mission-end event LISTENS on that trigger at
                //     value >= 1 - the HOTH12 "Draylen executed" chain, read
                //     from fields + the event's OWN public text. No chain,
                //     no sentence -> no hunt claim (never guessed).
                string imperialWinBy = "";
                foreach (var e in all)
                {
                    if (e == null) continue;
                    bool direct = e.useAllyDefeated
                                  && string.Equals(e.allyDefeated, axis, StringComparison.Ordinal)
                                  && HasEndAction(e);
                    if (direct) { imperialWinBy = "allyDefeated"; break; }
                }
                if (imperialWinBy == "" && !string.IsNullOrEmpty(axisName))
                {
                    // setter map: trigger GUID -> claiming event (first claimer,
                    // file order); a claim names the ally + kill vocabulary.
                    var setters = new Dictionary<string, Saga.MissionEvent>(StringComparer.Ordinal);
                    foreach (var e in all)
                    {
                        if (e == null || !NamesAllyKill(e, axisName)) continue;
                        if (e.eventActions == null) continue;
                        foreach (var a in e.eventActions)
                        {
                            var mv = a as Saga.ModifyVariable;
                            if (mv == null || mv.triggerList == null) continue;
                            foreach (var t in mv.triggerList)
                            {
                                if (t == null || t.triggerGUID == Guid.Empty) continue;
                                if (t.setValue < 1 && t.modifyValue < 1) continue;
                                string gid = t.triggerGUID.ToString();
                                if (!setters.ContainsKey(gid)) setters[gid] = e;
                            }
                        }
                    }
                    if (setters.Count > 0)
                        foreach (var e in all)
                        {
                            if (e == null || !HasEndAction(e)) continue;
                            if (e.additionalTriggers == null) continue;
                            bool hop = false;
                            foreach (var tb in e.additionalTriggers)
                            {
                                if (tb == null || tb.triggerGUID == Guid.Empty
                                    || tb.triggerValue < 1) continue;
                                if (setters.ContainsKey(tb.triggerGUID.ToString())) { hop = true; break; }
                            }
                            if (hop) { imperialWinBy = "allyDefeated"; break; }
                        }
                }

                // (c) P45 HERO-WITHDRAW channel (Player-40, CORE25
                // "Temptation"): the event LISTENING on the mission's own
                // side hero's withdrawal (useHeroWithdraws with heroWithdraws
                // slot-equal to mp.specificHero - both public fields of the
                // SAME file, never guessed) AND carrying a mission-end action
                // = the Empire wins by that hero's retreat, the shipped
                // side-mission rule (mission hero defeated twice -> must
                // withdraw). The CORE25 proof: "End of Mission - Rebels lose"
                // wires useHeroWithdraws/H1 with H1 == specificHero and a
                // MissionManagement endMission action; the WIN event carries
                // no such wiring, so it cannot flip the polarity. The
                // shipped sweep (P45 script): exactly this one mission wires
                // the channel - zero false-knowledge exposure elsewhere.
                if (imperialWinBy == "" && !string.IsNullOrEmpty(mp.specificHero))
                    foreach (var e in all)
                    {
                        if (e == null || !e.useHeroWithdraws) continue;
                        if (!string.Equals(e.heroWithdraws, mp.specificHero,
                                           StringComparison.Ordinal)) continue;
                        if (HasEndAction(e)) { imperialWinBy = "heroWithdraws"; break; }
                    }

                // (d) P52 DEFEAT-BUTTON channel (Player-41 wall, CORE7
                // "Imperial Hospitality" and the escort family, T. 26.11
                // playtest): the lose law ships ONLY as public authoring
                // wiring of a map entity - an entity BUTTON whose LABEL
                // carries kill vocabulary (word-prefix law, the same
                // KillVocab as (b)), whose TARGET event's own name/eventText
                // declares the rebels the loser (OutcomeSideOfText - the
                // polarity guard that refuses the sibling "escapes" button),
                // and whose target reaches a MissionManagement endMission
                // action directly or through ONE ModifyVariable hop (the
                // CORE7 "End Mission" variable the terminal events listen
                // on). = the Empire hunts the mission's own ally axis.
                // The ally channels cannot carry this family honestly: no
                // event sets useAllyDefeated, and ResolveAllyName(A001)
                // reads a FOREIGN card name ("Luke Skywalker") that no
                // mission text ever names - the Luke trap; form (b) is
                // structurally impossible here. The shipped sweep
                // (tools/p52_defeat_button_verify.py, mirrored 1:1):
                // exactly CORE7 + CORE15 + OTHER14 claim, nothing else -
                // zero false-knowledge exposure elsewhere.
                string buttonVictim = "";
                if (imperialWinBy == "" && m.mapEntities != null)
                {
                    foreach (var en in m.mapEntities)
                    {
                        if (en == null || en.entityProperties == null
                            || en.entityProperties.buttonActions == null) continue;
                        foreach (var b in en.entityProperties.buttonActions)
                        {
                            if (b == null || b.eventGUID == Guid.Empty) continue;
                            var label = (CanonButton(b) ?? "").Trim();
                            var killWord = KillWordOf(label);
                            if (killWord == null) continue;    // kill claim lives in the LABEL
                            var target = FindEvent(all, b.eventGUID);
                            if (target == null) continue;
                            if (OutcomeSideOfText((target.name ?? "") + ". " +
                                                  CanonEventText(target)) != "rebels")
                                continue;                       // polarity guard (P3 law)
                            if (!HasEndAction(target) && !EndReachableOneHop(all, target))
                                continue;                       // no end wiring, no law
                            imperialWinBy = "allyDefeated";
                            buttonVictim = VictimOfLabel(label, killWord);
                            break;
                        }
                        if (imperialWinBy != "") break;         // first claimer, file order
                    }
                }

                // ---- block axis: an ESCAPE-vocabulary entity whose button
                // ends the mission => its own section is the rebel win zone.
                var zones = new List<string>();
                if (m.mapEntities != null)
                    foreach (var en in m.mapEntities)
                    {
                        if (en == null || en.entityProperties == null) continue;
                        string hint = ((en.name ?? "") + " "
                                       + CanonText(en.entityProperties)).ToLowerInvariant();   // P34-A1
                        bool wired = false;
                        if (en.entityProperties.buttonActions != null)
                            foreach (var b in en.entityProperties.buttonActions)
                            {
                                if (b == null || b.eventGUID == Guid.Empty) continue;
                                hint += " " + CanonButton(b).ToLowerInvariant();   // P34-A1
                                var target = FindEvent(all, b.eventGUID);
                                if (target != null && HasEndAction(target)) wired = true;
                            }
                        if (!wired) continue;
                        foreach (var w in EscapeHintWords)
                            if (hint.Contains(w))
                            {
                                if (en.mapSectionOwner != Guid.Empty)
                                {
                                    var g = SectionRehomeLive.Resolve(en.GUID.ToString(), en.mapSectionOwner.ToString());
                                    if (!zones.Contains(g)) zones.Add(g);
                                }
                                break;
                            }
                    }
                string rebelWinBy = zones.Count > 0 ? "allyReaches" : "";

                if (imperialWinBy == "" && rebelWinBy == "") return outp;  // Null-Law
                zones.Sort(StringComparer.Ordinal);

                string escort = "";
                if (!string.IsNullOrEmpty(mp.specificHero)) escort = ResolveCardName(mp.specificHero);

                // P45 identity law: on the withdraw channel the WATCHED HERO
                // is the axis. The ally slot may still carry dead boilerplate
                // (CORE25: every one of its 20 events ships allyDefeated=
                // "A001" while useAllyDefeated is never true) - it must not
                // masquerade as the axis the Empire hunts.
                string actorId = axis, actorNm = axisName;
                if (imperialWinBy == "heroWithdraws")
                { actorId = mp.specificHero; actorNm = escort; }
                // P52 name law: on the defeat-button channel the victim's
                // public name is the LABEL MINUS its kill word ("Captive"),
                // authored in the same file as the lose rule - NEVER the
                // ally-card guess (the Luke trap: A001's card names a
                // foreign hero that no CORE7 text mentions).
                if (imperialWinBy == "allyDefeated" && buttonVictim.Length > 0)
                    actorNm = buttonVictim;

                var scalars = new Dictionary<string, object>
                {
                    { "imperialWinBy", imperialWinBy },
                    { "rebelWinBy", rebelWinBy },
                    { "actor", actorId },
                };
                if (!string.IsNullOrEmpty(actorNm)) scalars["actorName"] = actorNm;
                if (!string.IsNullOrEmpty(escort)) scalars["escortHero"] = escort;

                if (zones.Count == 0) outp.Add(new Dictionary<string, object>(scalars));
                else foreach (var z in zones)
                    {
                        var p = new Dictionary<string, object>(scalars);
                        p["section"] = z;
                        outp.Add(p);
                    }
            }
            catch { return new List<Dictionary<string, object>>(); }   // fail-open
            return outp;
        }

        static bool HasEndAction(Saga.MissionEvent e)
        {
            if (e == null || e.eventActions == null) return false;
            foreach (var a in e.eventActions)
            {
                var mm = a as Saga.MissionManagement;
                if (mm != null && mm.endMission) return true;
            }
            return false;
        }

        static Saga.MissionEvent FindEvent(List<Saga.MissionEvent> all, Guid guid)
        {
            foreach (var e in all)
                if (e != null && e.GUID == guid) return e;
            return null;
        }

        /// P52 (d): the first label word carrying kill vocabulary (the same
        /// word-prefix law + KillVocab as channel (b), checked lower-cased,
        /// returned as authored so the label subtraction is exact). null =
        /// the label makes no kill claim.
        static string KillWordOf(string label)
        {
            var words = (label ?? "").Split(
                new[] { ' ', '\t', '\n', '\r', '-', ',', ';', ':', '.', '!', '?', '"', '\'' },
                StringSplitOptions.RemoveEmptyEntries);
            foreach (var w in words)
            {
                var lw = w.ToLowerInvariant();
                foreach (var k in KillVocab)
                    if (lw.StartsWith(k, StringComparison.Ordinal)) return w;
            }
            return null;
        }

        /// P52 (d) name law: label minus its kill word = the victim's public
        /// authored name ("Captive defeated" -> "Captive"). Whitespace
        /// subtraction only (an authored name keeps its inner shape); a rest
        /// shorter than 3 chars names nobody -> "" (Null-Law).
        static string VictimOfLabel(string label, string killWord)
        {
            var keep = new List<string>();
            foreach (var w in (label ?? "").Split(
                         new[] { ' ', '\t', '\n', '\r', '\f', '\v' },
                         StringSplitOptions.RemoveEmptyEntries))
                if (!string.Equals(w, killWord, StringComparison.Ordinal)) keep.Add(w);
            var rest = string.Join(" ", keep.ToArray()).Trim();
            return rest.Length >= 3 ? rest : "";
        }

        /// P52 (d) wiring leg: the button's target event SETS a variable
        /// (ModifyVariable to >=1) that a mission-END event LISTENS on at
        /// value >=1 - the CORE7 "End Mission" hop. Existence only: the
        /// outcome SENTENCE is read from the target itself (the label
        /// grammar's own event), this leg proves the button ends the mission.
        static bool EndReachableOneHop(List<Saga.MissionEvent> all, Saga.MissionEvent setter)
        {
            if (setter == null || setter.eventActions == null) return false;
            var setters = new HashSet<string>(StringComparer.Ordinal);
            foreach (var a in setter.eventActions)
            {
                var mv = a as Saga.ModifyVariable;
                if (mv == null || mv.triggerList == null) continue;
                foreach (var t in mv.triggerList)
                {
                    if (t == null || t.triggerGUID == Guid.Empty) continue;
                    if (t.setValue < 1 && t.modifyValue < 1) continue;
                    setters.Add(t.triggerGUID.ToString());
                }
            }
            if (setters.Count == 0) return false;
            foreach (var e in all)
            {
                if (e == null || !HasEndAction(e) || e.additionalTriggers == null) continue;
                foreach (var tb in e.additionalTriggers)
                {
                    if (tb == null || tb.triggerGUID == Guid.Empty || tb.triggerValue < 1) continue;
                    if (setters.Contains(tb.triggerGUID.ToString())) return true;
                }
            }
            return false;
        }

        /// The event's OWN name/eventText names the axis figure (full-name
        /// tokens) AND carries kill vocabulary (word-prefix law). Public
        /// authoring text only - the same class DeriveCounter reads.
        static bool NamesAllyKill(Saga.MissionEvent e, string axisName)
        {
            var text = ((e.name ?? "") + ". " + CanonEventText(e)).ToLowerInvariant();   // P34-A1
            if (axisName.Length < 3 || !text.Contains(axisName.ToLowerInvariant())) return false;
            var words = text.Split(new[] { ' ', '\t', '\n', '\r', '-', ',', ';', ':', '.', '!', '?', '"', '\'' },
                                   StringSplitOptions.RemoveEmptyEntries);
            foreach (var w in words)
                foreach (var k in KillVocab)
                    if (w.StartsWith(k, StringComparison.Ordinal)) return true;
            return false;
        }

        static string ResolveAllyName(string axis)
        {
            try
            {
                foreach (var h in DataStore.deployedHeroes)
                    if (h != null && h.id == axis && !string.IsNullOrEmpty(h.name)) return h.name;
            }
            catch { }
            try
            {
                var fa = DataStore.sagaSessionData != null ? DataStore.sagaSessionData.fixedAlly : null;
                if (fa != null && fa.id == axis && !string.IsNullOrEmpty(fa.name)) return fa.name;
            }
            catch { }
            return ResolveCardName(axis);
        }

        static string ResolveCardName(string id)
        {
            try
            {
                if (DataStore.allyCards != null)
                    foreach (var c in DataStore.allyCards)
                        if (c != null && c.id == id && !string.IsNullOrEmpty(c.name)) return c.name;
                if (DataStore.heroCards != null)
                    foreach (var c in DataStore.heroCards)
                        if (c != null && c.id == id && !string.IsNullOrEmpty(c.name)) return c.name;
            }
            catch { }
            return "";
        }

        Saga.SagaController Ctrl()
        {
            try
            {
                if (_ctrlCache == null) _ctrlCache = FindObjectOfType<Saga.SagaController>();
                return _ctrlCache;
            }
            catch { return null; }
        }

        Saga.TileManager TileManagerOrNull()
        {
            var c = Ctrl();
            return c != null ? c.tileManager : null;
        }

        Saga.MapEntityManager EntityManagerOrNull()
        {
            var c = Ctrl();
            return c != null ? c.mapEntityManager : null;
        }

        // -------------------------------------------------------- hero markers
        void PollHeroes(int round)
        {
            foreach (var cd in DataStore.deployedHeroes)
            {
                // P41: the 3-hero bonus TOKEN is a marker, not a hero - the
                // group channel has always skipped dummies (Spawn law); the
                // hero channel now does the same (its chip, if a pre-P41
                // flag state ever leaks through a restore, must never emit
                // a HeroActivated for a name no figure answers to).
                if (cd == null || cd.isDummy) continue;
                // M14e (T. 07.11, CONCEPT_standort_ledger_v2): the hero
                // ENTRY - one HeroDeployed per blue entry field the ledger
                // carries (multi-field mission => one event per field: the
                // SET is the honest claim, SectionSpace decides single =>
                // fact anchor, multi => hypothesis set). Emitted BEFORE any
                // activation event of this hero so the entry anchor sits in
                // the history ahead of the first window. Missions without a
                // field (measured 5/138) record nothing at all.
                if (cd != null && !string.IsNullOrEmpty(cd.id) && _heroEntryEmitted.Add(cd.id))
                {
                    var sessLed = DataStore.sagaSessionData;
                    Saga.DeployLedgerRow ledRow;
                    if (sessLed != null && sessLed.TryGetDeployEntry(cd.id, out ledRow))
                    {
                        var em = EntityManagerOrNull();
                        foreach (var g in ledRow.dps)
                        {
                            Guid gid;
                            if (em == null || !Guid.TryParse(g, out gid)) continue;
                            var fe = em.GetEntity(gid);
                            if (fe == null) continue;             // data-exists
                            var own = SectionRehomeLive.Resolve(fe.GUID.ToString(), fe.mapSectionOwner.ToString());
                            if (own == "00000000-0000-0000-0000-000000000000") continue;
                            Append("HeroDeployed", round, new Dictionary<string, object>
                            {
                                { "hero", cd.name ?? "" },
                                { "dp", g },
                                { "section", own },
                            });
                        }
                    }
                }
                var hs = cd.heroState;
                if (hs == null) continue;
                var name = cd.name;
                if (hs.isDefeated && !_heroDefeated.Contains(name))
                {
                    _heroDefeated.Add(name);
                    Append("HeroDefeated", round, P("hero", name));
                }
                if (hs.isWounded && !_heroWounded.Contains(name))
                {
                    _heroWounded.Add(name);
                    Append("HeroWounded", round, P("hero", name));
                }
                if (hs.hasActivated != null)
                    for (int i = 0; i < hs.hasActivated.Length; i++)
                    {
                        if (!hs.hasActivated[i]) continue;
                        // M6s-B7: the logger line is the causal source; the
                        // HUD flag only fills in sessions whose log predates
                        // the activation-line change (old saves).
                        if (_heroLoggedActivated.Contains(name + "#" + round)) continue;
                        // M15 F4 (Player-26 ghost activation, T. 05.11):
                        // since M6s-B7 EVERY session's hero writes its own
                        // activation line (the end-of-turn checkbox flip), so
                        // within a logger session the flag path is redundant
                        // AND it is the only carrier of RESTORED checkbox
                        // state leaking in as a fresh activation of the new
                        // mission (Player-26 r1: Jyn Odan carried a +4 strain
                        // prior before she had acted a single step). Where a
                        // logger exists, the flag path is SILENT - real flips
                        // arrive causally through the log. Only logger-less
                        // sessions (the documented old saves) keep the
                        // flag fill-in.
                        var sdLog = DataStore.sagaSessionData;
                        if (sdLog != null && sdLog.missionLogger != null
                            && sdLog.missionLogger.logItems != null) continue;
                        // The tag carries the ROUND: the checkbox resets each
                        // round, so a flip is a per-round fact - the old
                        // round-free tag emitted each hero exactly ONCE per
                        // game (Player-19 saw MHD-19 take the door credit
                        // simply because its first-ever flip followed it).
                        var tag = name + "#" + i + "#" + round;
                        if (_heroActivated.Add(tag))
                            Append("HeroActivated", round, P("hero", name));
                    }
            }
        }

        // ------------------------------------------------------------- resync
        /// <summary>Re-log the COMPLETE current history (seq renumbered from
        /// 1) so consumers recover a contiguous stream. Built purely from
        /// current public state - nothing estimated.</summary>
        public void Resync()
        {
            var log = new List<Tac.WorldEvent>();
            int round = Math.Max(1, _round);
            var mp = TryMissionProperties();
            var sd = DataStore.sagaSessionData;
            string mission = mp != null ? (mp.missionName ?? mp.missionID ?? "mission") : "mission";
            string objective = _objective
                               ?? (mp != null ? mp.startingObjective : null) ?? "";
            log.Add(Mk(1, "MissionStart", round, new Dictionary<string, object>
            {
                { "objective", objective },
                { "objectiveEnglish", EnglishObjective(objective) },
                { "priorityTarget", mp != null ? mp.priorityTargetType.ToString() : "Rebel" },
                // M8/F5: re-log must state the clock the GAME will honour.
                { "roundLimit", EffectiveRoundLimit(sd != null ? sd.gameVars : null, mp) },
                { "mission", mission },
                { "missionType", mp != null ? mp.missionType.ToString() : "Story" },
                // M23: re-log must state the perspective the GAME authors by.
                { "objectiveForEmpire", ObjectiveIsImperialDirective() ? 1L : 0L },
                // P94: state law - the re-log carries what the poll can
                // read, else a save/load would amnesiate Schicht 1 and the
                // posture would silently drift after a reload.
                { "missionRules", CollectMissionRules() },
                { "resync", true },
            }));
            int seq = 2;
            foreach (var cd in DataStore.deployedEnemies)
            {
                if (cd == null || cd.isDummy) continue;
                var resyncSpawn = new Dictionary<string, object>
                {
                    { "group", cd.id },
                    { "size", (long)Math.Max(1, cd.size) },
                    { "name", cd.name ?? "" },   // Player-19 display name
                    { "critical", DeploymentCritical(cd.id) },  // Player-22 fact
                    { "resync", true },
                };
                // P66 (T. 03.12., Player-45): the re-log owes the SAME
                // section claim the live poll path makes - the deploy
                // ledger row (single DP -> its own section). Full-current-
                // state law: what the poll can read, the re-log must carry,
                // else a save/load would silently amnesiate the position
                // rail that never decays.
                Saga.DeployLedgerRow ledRow;
                if (sd != null && sd.TryGetDeployEntry(cd.id, out ledRow)
                    && ledRow.dps.Count == 1)
                {
                    resyncSpawn["dp"] = ledRow.dps[0];
                    var em = EntityManagerOrNull();
                    Guid gid;
                    if (em != null && Guid.TryParse(ledRow.dps[0], out gid))
                    {
                        var dpe = em.GetEntity(gid);
                        if (dpe != null)
                        {
                            var own = SectionRehomeLive.Resolve(dpe.GUID.ToString(), dpe.mapSectionOwner.ToString());
                            if (own != "00000000-0000-0000-0000-000000000000")
                                resyncSpawn["section"] = own;
                        }
                    }
                }
                log.Add(Mk(seq++, "Spawn", round, resyncSpawn));
                _wheels[cd.id] = (int[])cd.woundTrackerValue.Clone();
                _seenGroups.Add(cd.id);
                int n = Math.Min(Math.Max(cd.size, 1), Math.Min(3, cd.woundTrackerValue.Length));
                for (int i = 0; i < n; i++)
                    log.Add(Mk(seq++, "GroupDamage", round, new Dictionary<string, object>
                    {
                        { "group", cd.id },
                        { "figure", (long)i },
                        { "wheel", (long)cd.woundTrackerValue[i] },
                        { "health", (long)cd.health },
                        { "resync", true },
                    }));
            }
            // R-A: the re-log states every digital door as it IS (full
            // current-state re-log, same law as the dials above) and
            // re-bases the snapshot diff on it.
            foreach (var d in MissionDoors())
            {
                log.Add(Mk(seq++, d.doorOpen ? "DoorOpen" : "DoorClosed", round,
                           new Dictionary<string, object>
                           {
                               { "door", d.GUID.ToString() },
                               { "name", d.name ?? "" },
                               { "resync", true },
                           }));
                _doors[d.GUID.ToString()] = d.doorOpen;
            }
            // S-A: sections and interactable flags re-log from the SAME live
            // accessors the polls use (full-current-state law, no guessing):
            // every visible section as SectionActivated, every entity that
            // deviates from the default-active state as EntityInteract
            // {active:false}. Snapshots re-base on the live values.
            var tmS = TileManagerOrNull();
            var secsS = DataStore.mission != null ? DataStore.mission.mapSections : null;
            if (tmS != null && tmS.tilesLoaded && secsS != null)
                foreach (var s in secsS)
                {
                    if (s == null) continue;
                    bool sLive = tmS.IsMapSectionActive(s.GUID);
                    if (sLive)
                        log.Add(Mk(seq++, "SectionActivated", round, new Dictionary<string, object>
                        {
                            { "section", s.GUID.ToString() },
                            { "name", s.name ?? "" },
                            { "resync", true },
                        }));
                    _sections[s.GUID.ToString()] = sLive;
                }
            var memS = EntityManagerOrNull();
            var entsS = DataStore.mission != null ? DataStore.mission.mapEntities : null;
            if (memS != null && entsS != null)
                foreach (var me in entsS)
                {
                    if (me == null) continue;
                    if (me.entityType != Saga.EntityType.Token
                        && me.entityType != Saga.EntityType.Terminal
                        && me.entityType != Saga.EntityType.Crate) continue;
                    var live = memS.GetEntity(me.GUID) ?? me;
                    bool cur = live.entityProperties != null && live.entityProperties.isActive;
                    if (!cur)
                        log.Add(Mk(seq++, "EntityInteract", round,
                                   EntityPayload(me.GUID.ToString(), live, false, true)));
                    _entities[me.GUID.ToString()] = cur;
                }
            foreach (var h in _heroWounded) log.Add(Mk(seq++, "HeroWounded", round, P("hero", h)));
            foreach (var h in _heroDefeated) log.Add(Mk(seq++, "HeroDefeated", round, P("hero", h)));
            // P33-H4b: the win wiring is CURRENT state too - the full re-log
            // states it (append-only law: the re-log always restates).
            {
                var vEvs = TryBuildVictoryEvents();
                foreach (var p in vEvs) log.Add(Mk(seq++, "VictoryConditions", round, p));
                _lastVictoryCanon = VictoryCanon(vEvs);
            }
            // P33-H4c: the parsed attackable objects are CURRENT state too -
            // the re-log restates every row and rebuilds the per-GUID dedup.
            {
                var oEvs = TryBuildObjectEvents();
                foreach (var p in oEvs)
                {
                    log.Add(Mk(seq++, "MissionObject", round, p));
                    object gv;
                    var gk = p.TryGetValue("entity", out gv) ? gv as string : "";
                    if (!string.IsNullOrEmpty(gk)) _objectRowCanon[gk] = ObjectRowCanon(p);
                }
            }
            log.Add(Mk(seq++, "ThreatSpend", round, P("balance", (long)(sd?.gameVars?.currentThreat ?? 0))));
            Feed.Resync(log);
            // M8/F5: clock watch re-based on the re-log's own snapshot
            _lastRoundLimit = EffectiveRoundLimit(sd != null ? sd.gameVars : null, mp);
            _runtimeDirty = false;
            _drainedLog = 0;
            var logger = sd == null ? null : sd.missionLogger;
            if (logger != null && logger.logItems != null) _drainedLog = logger.logItems.Count;
            Debug.Log("WorldEvents::resync " + Feed.MissionKey + " seq=" + Feed.LastSeq
                      + " groups=" + _seenGroups.Count + " heroes=" + _heroWounded.Count + "/"
                      + _heroDefeated.Count + " (re-log from current state, no estimation)");
        }

        // ------------------------------------------------------------ plumbing
        Tac.WorldEvent Append(string kind, int round, Dictionary<string, object> payload)
        {
            var e = Feed.Append(kind, round, payload);
            if (!_firstLogged)
            {
                _firstLogged = true;
                Debug.Log("WorldEvents::first seq=" + e.Seq + " kind=" + kind
                          + " round=" + round + " mission=" + Feed.MissionKey);
            }
            return e;
        }

        static Tac.WorldEvent Mk(int seq, string kind, int round, Dictionary<string, object> p)
            => new Tac.WorldEvent(kind, round, p) { Seq = seq };

        // ---- F2 (T. ruling 02.01.): event GUID -> entity, the INVERSE of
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

        static Dictionary<string, object> P(string k, object v)
            => new Dictionary<string, object> { { k, v } };

        static string SessionKey()
        {
            try
            {
                return Saga.RunningCampaign.sagaCampaignGUID + "|" +
                       (DataStore.sagaSessionData?.setupOptions?.projectItem?.missionID ?? "solo");
            }
            catch { return null; }
        }

        static Saga.MissionProperties TryMissionProperties()
        {
            try { return DataStore.mission?.missionProperties; }
            catch { return null; }
        }

        // P95: the objective line reaches the feed as a runtime string
        // (gameVars.currentObjective), so the English original is recovered
        // from the injection's pair cache, not a GUID. A counter suffix the
        // game appends at runtime ("... Konsolen online: 0/3") keeps its
        // tail - the verb law reads the leading sentence anyway.
        static string EnglishObjective(string localized)
        {
            if (string.IsNullOrEmpty(localized)) return "";
            try
            {
                string en;
                if (Saga.TranslationController.EnglishOfLocalizedObjective
                        .TryGetValue(localized, out en)) return en;
                int dot = localized.IndexOf('.');
                if (dot > 0 && Saga.TranslationController.EnglishOfLocalizedObjective
                        .TryGetValue(localized.Substring(0, dot), out en))
                    return en + localized.Substring(dot);
            }
            catch { }
            return localized;
        }

        // P94 Schicht 1: collect the mission's PRINTED briefing/rules text
        // - every Text Box the author wrote (global events, section events,
        // event groups resolved through the game's own GUID lookup). This
        // is the text the table reads aloud to the player, localized at
        // load - public briefing material, the same class the axis feed
        // already consumes. The WinClauseWorker reads its side-anchored
        // win/lose sentences from here. Null-safe: unreadable mission ->
        // "" -> Schicht 1 silent (Null-Law).
        static string CollectMissionRules()
        {
            try
            {
                var m = DataStore.mission;
                if (m == null) return "";
                var sb = new System.Text.StringBuilder();
                var seen = new HashSet<System.Guid>();
                System.Action<Saga.MissionEvent> walk = ev =>
                {
                    if (ev == null || ev.eventActions == null) return;
                    foreach (var a in ev.eventActions)
                    {
                        var tb = a as Saga.ShowTextBox;
                        if (tb == null || string.IsNullOrEmpty(tb.theText)) continue;
                        // P94 (T. 29.12., "hart englisch parsen"): the law
                        // material is the AUTHORED English sentence - the
                        // translation controller's GUID ledger carries it
                        // across the in-place injection. Untranslated boxes
                        // and English-mode games are already English; only a
                        // missing ledger entry falls back to the localized
                        // text (where the law still reads its EN+DE stems).
                        string text = tb.theText;
                        string authored;
                        if (Saga.TranslationController.EnglishTextBoxTexts
                                .TryGetValue(tb.GUID, out authored) &&
                            !string.IsNullOrEmpty(authored))
                            text = authored;
                        sb.Append(text).Append('\n');
                    }
                };
                if (m.globalEvents != null)
                    foreach (var ev in m.globalEvents)
                        if (seen.Add(ev.GUID)) walk(ev);
                if (m.mapSections != null)
                    foreach (var s in m.mapSections)
                        if (s != null && s.missionEvents != null)
                            foreach (var ev in s.missionEvents)
                                if (seen.Add(ev.GUID)) walk(ev);
                if (m.eventGroups != null)
                    foreach (var g in m.eventGroups)
                        if (g != null && g.missionEvents != null)
                            foreach (var gid in g.missionEvents)
                                if (seen.Add(gid)) walk(m.GetEventFromGUID(gid));
                return sb.ToString();
            }
            catch { return ""; }
        }

        // name -> card id resolution over deployed public state (never hidden).
        // Unknown names pass through unchanged: they are still public facts.
        static string IdForName(string name)
        {
            try
            {
                foreach (var cd in DataStore.deployedEnemies)
                    if (cd != null && cd.name == name) return cd.id;
            }
            catch { }
            return name;
        }

        bool IsHeroName(string name)
        {
            try
            {
                foreach (var cd in DataStore.deployedHeroes)
                    if (cd != null && cd.name == name) return true;
            }
            catch { }
            return false;
        }

        // P41: is the name the 3-hero BONUS TOKEN's? (same public-state law
        // as IsHeroName - deployed cards only, nothing hidden read.)
        bool IsDummyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            try
            {
                foreach (var cd in DataStore.deployedHeroes)
                    if (cd != null && cd.isDummy && cd.name == name) return true;
            }
            catch { }
            return false;
        }
    }
}
