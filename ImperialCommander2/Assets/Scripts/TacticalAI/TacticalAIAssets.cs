// M4 public data assets, loaded on the Unity side (concept 4.2 "DataStore":
// "GetHeroLethality()" + hero lethality priors). M11 (T. 31.10.): the
// order_decks.json asset retired together with the decks (concept corpse) -
// activation blocks come from printed figure facts now.
// Both are PLAIN TEXT assets shipped in the build - public, reviewable data,
// never hidden modifiers (fairness rule, concept section 2).
//
// Nearest faithful equivalent of the DataStore adapter rows: kept in its own
// TacticalAI file instead of DataStore.cs to keep the legacy file untouched
// (documented deviation in docs/PR_draft.md). Loading is LAZY and only ever
// happens through the TacticalAISettings-gated hooks.
using UnityEngine;
using Tac = TacticalAI.Core;

namespace TacticalAI
{
    public static class TacticalAIAssets
    {
        const string HERO_LETHALITY_PATH = "Languages/En/tactical_hero_lethality";
        const string HERO_PROFILES_PATH = "Languages/En/tactical_hero_profiles";
        const string HERO_CARDS_PATH = "Languages/En/tactical_hero_cards";
        const string PERSONAS_PATH = "Languages/En/tactical_personas";
        const string IMPERIAL_DECKS_PATH = "Languages/En/tactical_imperial_decks";
        const string IMPERIAL_CARD_EFFECTS_PATH = "Languages/En/tactical_imperial_card_effects";
        const string AGENDA_CARDS_PATH = "Languages/En/tactical_agenda_cards";
        const string PATTERN_WEIGHTS_PATH = "Languages/En/tactical_pattern_weights";
        // S-C (card t_865d5997): the mask-trust threshold table and the
        // S-A mined mission-critical table. Both PLAIN TEXT public data,
        // loaded lazily through the TacticalAISettings-gated hooks only.
        const string SECTION_TRUST_PATH = "Languages/En/tactical_section_trust";
        const string MISSION_CRITICAL_PATH = "Languages/En/tactical_mission_critical";
        // M14c P25-C2 (card t_15ea0fba): the DP-anchor table mined by
        // tools/dp_anchor_mine.py. Same plain-text public data law as the
        // two tables above; the reader is DeploymentAnchors.RowsForMission.
        const string DP_ANCHOR_PATH = "Data/taktische_mission_critical";
        // M14e (CONCEPT_standort_ledger_v2): the hero-entry table mined by
        // tools/hero_entry_mine.py from the shipped EN mission JSONs (the
        // text law must never run on live text - the language overlay
        // rewrites entity text per locale). Reader is
        // DeploymentAnchors.HeroEntriesForMission.
        const string HERO_ENTRY_PATH = "Data/taktische_hero_entries";
        // F1 (CONCEPT_wachzone_sections_dengar, T. 02.01.): the section
        // re-home table mined by tools/section_rehome_mine.py - bucket-
        // authored objects into their tile-owned named section. The ONLY
        // reader is Core.SectionRehome (via SectionRehomeLive); replacing
        // ONLY the 11111111- catch-all, authored named sections win.
        const string SECTION_REHOME_PATH = "Data/taktische_section_rehome";
        const string CAMPAIGN_ITEMS_PATH = "Languages/En/CampaignData/items";
        const string CAMPAIGN_SKILLS_PATH = "Languages/En/CampaignData/skills";
        // P42: personal side-mission reward cards (id/name/type/extra only —
        // no cost/tier, so they ride the loadout as a recorded pin channel).
        const string CAMPAIGN_REWARDS_PATH = "Languages/En/CampaignData/rewards";

        static object _heroLethalityRoot;
        static object _heroProfilesRoot;
        static object _heroCardsRoot;
        static object _personasRoot;
        static object _imperialDecksRoot;
        static object _imperialCardEffectsRoot;
        static object _agendaCardsRoot;
        static object _patternWeightsRoot;
        static bool _patternWeightsFailed;
        static object _sectionTrustRoot;
        static bool _sectionTrustFailed;
        static object _missionCriticalRoot;
        static bool _missionCriticalFailed;
        static object _dpAnchorRoot;
        static bool _dpAnchorFailed;
        static object _sectionRehomeRoot;
        static bool _sectionRehomeFailed;
        static object _heroEntryRoot;
        static bool _heroEntryFailed;
        static object _campaignItemsRoot;
        static object _campaignSkillsRoot;
        static object _campaignRewardsRoot;
        static bool _campaignRewardsFailed;
        static bool _lethalityFailed, _heroProfilesFailed,
                    _heroCardsFailed, _personasFailed,
                    _imperialDecksFailed, _imperialCardEffectsFailed,
                    _agendaCardsFailed,
                    _campaignItemsFailed, _campaignSkillsFailed;

        /// <summary>tacai.hero_lethality/1 root object or null.</summary>
        public static object HeroLethalityRoot
        {
            get
            {
                if (_heroLethalityRoot == null && !_lethalityFailed)
                    _heroLethalityRoot = LoadJson(HERO_LETHALITY_PATH, ref _lethalityFailed);
                return _heroLethalityRoot;
            }
        }

        /// <summary>M3.1 (concept 3.3.1a): tacai.hero_profiles/1 curated
        /// public threat table or null. Loads AND primes the Core doc cache
        /// (Tac.HeroProfiles.PrimeDoc) in one step: ApplyCampaignLoadouts
        /// reads that cache, and the Unity player has no other loader -
        /// priming here means every caller (bridge, cover-range) sees the
        /// same doc the harness loads from file (dev 30 playtest hotfix:
        /// unprimed doc threw 'no doc loaded' on every campaign click).</summary>
        public static object HeroProfilesRoot
        {
            get
            {
                if (_heroProfilesRoot == null && !_heroProfilesFailed)
                {
                    _heroProfilesRoot = LoadJson(HERO_PROFILES_PATH, ref _heroProfilesFailed);
                    if (_heroProfilesRoot is System.Collections.Generic.Dictionary<string, object> d)
                        Tac.HeroProfiles.PrimeDoc(d);
                }
                return _heroProfilesRoot;
            }
        }

        /// <summary>M11b: tacai.hero_cards/1 - the printed hero-card values
        /// of all 21 campaign heroes. Loads AND primes the Core cache (same
        /// seam and the same dev-30 lesson as HeroProfilesRoot: whoever
        /// touches the table first gets the doc, app and harness agree).</summary>
        public static object HeroCardsRoot
        {
            get
            {
                if (_heroCardsRoot == null && !_heroCardsFailed)
                {
                    _heroCardsRoot = LoadJson(HERO_CARDS_PATH, ref _heroCardsFailed);
                    if (_heroCardsRoot is System.Collections.Generic.Dictionary<string, object> d)
                        Tac.HeroCards.PrimeDoc(d);
                }
                return _heroCardsRoot;
            }
        }

        /// <summary>Personas (T. 02.11., CONCEPT_personas.md): the ONE
        /// loader seam for the persona asset. Loads AND primes the Core doc
        /// cache (same doctrine as HeroCardsRoot: app and harness agree on
        /// the doc whoever touches it first).</summary>
        public static Tac.PersonaTable PersonasRoot
        {
            get
            {
                if (_personasRoot == null && !_personasFailed)
                {
                    _personasRoot = LoadJson(PERSONAS_PATH, ref _personasFailed);
                    var d = _personasRoot as System.Collections.Generic.Dictionary<string, object>;
                    if (d != null) Tac.Personas.PrimeDoc(d);
                }
                return Tac.Personas.Load();
            }
        }

        /// <summary>M11b printed card lookup; primes via HeroCardsRoot on
        /// first use, null when the asset is unavailable (rows then keep the
        /// curated fallback - the layer degrades, never throws).</summary>
        public static Tac.HeroCard CardFor(string heroName)
        {
            var root = HeroCardsRoot;    // prime the Core doc cache (dev-30 seam)
            return Tac.HeroCards.For(heroName);
        }

        /// <summary>M13u (variant c, T. 01.11.): the public per-group
        /// doctrine weight table. Loads AND primes the Core cache (same
        /// seam as PersonasRoot: app and harness agree on the doc whoever
        /// touches it first). Null table -> the doctrine dice stay dark and
        /// ClassifyPattern keeps the legacy behaviour bit-identical.</summary>
        public static Tac.PatternWeightTable PatternWeightsRoot
        {
            get
            {
                if (_patternWeightsRoot == null && !_patternWeightsFailed)
                {
                    _patternWeightsRoot = LoadJson(PATTERN_WEIGHTS_PATH, ref _patternWeightsFailed);
                    var d = _patternWeightsRoot as System.Collections.Generic.Dictionary<string, object>;
                    if (d != null) Tac.PatternWeights.PrimeDoc(d);
                }
                return Tac.PatternWeights.Load();
            }
        }

        /// <summary>S-C (card t_865d5997): tacai.section_trust/1 - the mask
        /// trust threshold. Loads AND primes the Core cache (same seam as
        /// PatternWeightsRoot: app and harness agree on the doc whoever
        /// touches it first). Null table -> TryThresholdFor false -> every
        /// trust-gated consumer key stays OFF = today's canon (fail-closed,
        /// concept 10 fallback ladder).</summary>
        public static object SectionTrustRoot
        {
            get
            {
                if (_sectionTrustRoot == null && !_sectionTrustFailed)
                {
                    _sectionTrustRoot = LoadJson(SECTION_TRUST_PATH, ref _sectionTrustFailed);
                    var d = _sectionTrustRoot as System.Collections.Generic.Dictionary<string, object>;
                    if (d != null) Tac.SectionTrust.PrimeDoc(d);
                }
                return _sectionTrustRoot;
            }
        }

        /// <summary>S-A artifact read by the S-C wiring: the mined
        /// mission-critical table (door owners + section hypothesis edges).
        /// Raw doc on purpose - SectionTrust.DoorOwnersOf/MissionDoorEdges
        /// are the ONLY readers, both coordinate-free (Loch-Gesetz).</summary>
        public static object MissionCriticalRoot
        {
            get
            {
                if (_missionCriticalRoot == null && !_missionCriticalFailed)
                    _missionCriticalRoot = LoadJson(MISSION_CRITICAL_PATH, ref _missionCriticalFailed);
                return _missionCriticalRoot;
            }
        }

        /// <summary>M14c P25-C2 (card t_15ea0fba): tacai.dp_anchor/1 - the
        /// DP deployment-anchor table (mine: tools/dp_anchor_mine.py). Raw
        /// doc on purpose - DeploymentAnchors.RowsForMission is the ONLY
        /// reader; missing/unparsable file => null => empty anchor list =>
        /// the legacy DP line (data-exists law).</summary>
        public static object DpAnchorTableRoot
        {
            get
            {
                if (_dpAnchorRoot == null && !_dpAnchorFailed)
                    _dpAnchorRoot = LoadJson(DP_ANCHOR_PATH, ref _dpAnchorFailed);
                return _dpAnchorRoot;
            }
        }

        /// <summary>F1 (T. 02.01.): tacai.section_rehome/1 - the section
        /// re-home table (bucket objects into tile-owned named sections,
        /// mine: tools/section_rehome_mine.py). Raw doc on purpose -
        /// Core.SectionRehome via SectionRehomeLive is the ONLY reader;
        /// missing/unparsable => null => empty map => every consumer keeps
        /// reading the authored sections (Null-Law: today's behaviour).</summary>
        public static object SectionRehomeRoot
        {
            get
            {
                if (_sectionRehomeRoot == null && !_sectionRehomeFailed)
                    _sectionRehomeRoot = LoadJson(SECTION_REHOME_PATH, ref _sectionRehomeFailed);
                return _sectionRehomeRoot;
            }
        }

        /// <summary>M14e (T. 07.11): tacai.hero_entry/1 - the hero-entry
        /// table (blue deploy fields mined by tools/hero_entry_mine.py).
        /// Raw doc on purpose - DeploymentAnchors.HeroEntriesForMission is
        /// the ONLY reader; missing/unparsable => null => no hero entries =>
        /// every hero consumer stays inert (data-exists law).</summary>
        public static object HeroEntryTableRoot
        {
            get
            {
                if (_heroEntryRoot == null && !_heroEntryFailed)
                    _heroEntryRoot = LoadJson(HERO_ENTRY_PATH, ref _heroEntryFailed);
                return _heroEntryRoot;
            }
        }

        /// <summary>M12b: tacai.imperial_decks/1 - the 12 Imperial class
        /// decks. Loads AND primes the Core cache (same seam as HeroCardsRoot:
        /// app and harness agree on the doc whoever touches it first).</summary>
        public static object ImperialDecksRoot
        {
            get
            {
                if (_imperialDecksRoot == null && !_imperialDecksFailed)
                {
                    _imperialDecksRoot = LoadJson(IMPERIAL_DECKS_PATH, ref _imperialDecksFailed);
                    if (_imperialDecksRoot is System.Collections.Generic.Dictionary<string, object> d)
                        Tac.ImperialDecks.PrimeDoc(d);
                }
                return _imperialDecksRoot;
            }
        }

        /// <summary>M12d: tacai.imperial_card_effects/1 - the classification
        /// table (every deck card -> bucket + hooks). Loads AND primes the
        /// Core cache (same seam as ImperialDecksRoot).</summary>
        public static object ImperialCardEffectsRoot
        {
            get
            {
                if (_imperialCardEffectsRoot == null && !_imperialCardEffectsFailed)
                {
                    _imperialCardEffectsRoot = LoadJson(IMPERIAL_CARD_EFFECTS_PATH,
                                                        ref _imperialCardEffectsFailed);
                    if (_imperialCardEffectsRoot is System.Collections.Generic.Dictionary<string, object> d)
                        Tac.ImperialCardEffects.PrimeDoc(d);
                }
                return _imperialCardEffectsRoot;
            }
        }

        /// <summary>M12d2: tacai.agenda_cards/1 - the agenda cards + sets
        /// (42 complete 3-card sets, 126 cards). Loads AND primes the Core
        /// cache (same seam as ImperialDecksRoot).</summary>
        public static object AgendaCardsRoot
        {
            get
            {
                if (_agendaCardsRoot == null && !_agendaCardsFailed)
                {
                    _agendaCardsRoot = LoadJson(AGENDA_CARDS_PATH, ref _agendaCardsFailed);
                    if (_agendaCardsRoot is System.Collections.Generic.Dictionary<string, object> d)
                        Tac.AgendaCards.PrimeDoc(d);
                }
                return _agendaCardsRoot;
            }
        }

        /// <summary>App's OWN campaign tables (v3.11: the AI reads what the
        /// app manages - sagaCampaign/hero.campaignItems). Legacy JS export
        /// format: trailing commas must be stripped before Json.Parse.</summary>
        public static object CampaignItemsRoot
        {
            get
            {
                if (_campaignItemsRoot == null && !_campaignItemsFailed)
                    _campaignItemsRoot = LoadCampaignJson(CAMPAIGN_ITEMS_PATH, ref _campaignItemsFailed);
                return _campaignItemsRoot;
            }
        }

        /// <summary>App's OWN campaign skills table (xp-cost investment).</summary>
        public static object CampaignSkillsRoot
        {
            get
            {
                if (_campaignSkillsRoot == null && !_campaignSkillsFailed)
                    _campaignSkillsRoot = LoadCampaignJson(CAMPAIGN_SKILLS_PATH, ref _campaignSkillsFailed);
                return _campaignSkillsRoot;
            }
        }

        /// <summary>P42: app's OWN reward catalogue (personal side-mission
        /// cards). Read-only reference for the loadout reward channel;
        /// failure is tolerated (channel stays recorded, refs simply lack
        /// the table — the engine never scores it anyway).</summary>
        public static object CampaignRewardsRoot
        {
            get
            {
                if (_campaignRewardsRoot == null && !_campaignRewardsFailed)
                    _campaignRewardsRoot = LoadCampaignJson(CAMPAIGN_REWARDS_PATH, ref _campaignRewardsFailed);
                return _campaignRewardsRoot;
            }
        }

        /// <summary>M3.1 store seam: builds {figure-or-hero id: profile}
        /// from the curated table + the campaign loadouts of ONE mission
        /// roster. Pure read of app-managed public data (no state, no
        /// hidden info - leak invariant per concept 3.3.1a). Returns null
        /// when the asset is unavailable -> callers keep the reference
        /// path (Default OFF everywhere).</summary>
        public static Tac.HeroThreatProfile ProfileFor(
            string heroName, Saga.CampaignHero hero)
        {
            var doc = HeroProfilesRoot as System.Collections.Generic.Dictionary<string, object>;
            if (doc == null) return null;
            var baseProfiles = Tac.HeroProfiles.ProfilesFromDoc(doc);
            if (!baseProfiles.TryGetValue(heroName ?? "", out var b)) return null;
            var items = CampaignItemsRoot as System.Collections.Generic.List<object>;
            var skills = CampaignSkillsRoot as System.Collections.Generic.List<object>;
            if (items == null || skills == null) return b;   // curated-only
            var loadout = new System.Collections.Generic.Dictionary<string, object>
            {
                { "hero", heroName },
                { "items", hero == null ? new System.Collections.Generic.List<object>()
                    : new System.Collections.Generic.List<object>(
                        hero.campaignItems.ConvertAll(i => (object)i.id)) },
                { "skills", hero == null ? new System.Collections.Generic.List<object>()
                    : new System.Collections.Generic.List<object>(
                        hero.campaignSkills.ConvertAll(s => (object)s.id)) },
                // P42 (T. ruling 21.11): personal reward cards ASSIGNED to
                // this hero (hub: '+ Belohnung' / auto-assignment at mission
                // end) - ownership is the public fact the AI could not see
                // while the cards sat unassigned in the team tray.
                { "rewards", hero == null || hero.campaignRewards == null
                    ? new System.Collections.Generic.List<object>()
                    : new System.Collections.Generic.List<object>(
                        hero.campaignRewards.ConvertAll(r => (object)r)) },
            };
            var refs = new System.Collections.Generic.Dictionary<string, object>
            {
                { "items", items },
                { "skills", skills },
            };
            var rewardsRoot = CampaignRewardsRoot;
            if (rewardsRoot != null) refs["rewards"] = rewardsRoot;
            var merged = Tac.HeroProfiles.ApplyCampaignLoadouts(
                baseProfiles,
                new System.Collections.Generic.List<object> { loadout }, refs);
            return merged.TryGetValue(heroName, out var p) ? p : b;
        }

        static object LoadCampaignJson(string resourcePath, ref bool failedFlag)
        {
            var ta = Resources.Load<TextAsset>(resourcePath);
            if (ta == null)
            {
                Debug.LogError($"TacticalAIAssets::missing Resources/{resourcePath}.json");
                failedFlag = true;
                return null;
            }
            try
            {
                // legacy JS export: trailing commas before } / ] (the sim
                // strips them identically in load_reference_tables)
                var txt = System.Text.RegularExpressions.Regex.Replace(
                    ta.text, @",\s*([}\]])", "$1");
                return Tac.Json.Parse(txt);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"TacticalAIAssets::cannot parse {resourcePath}: {e.Message}");
                failedFlag = true;
                return null;
            }
        }

        static object LoadJson(string resourcePath, ref bool failedFlag)
        {
            var ta = Resources.Load<TextAsset>(resourcePath);
            if (ta == null)
            {
                Debug.LogError($"TacticalAIAssets::missing Resources/{resourcePath}.json");
                failedFlag = true;
                return null;
            }
            try
            {
                return Tac.Json.Parse(ta.text);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"TacticalAIAssets::cannot parse {resourcePath}: {e.Message}");
                failedFlag = true;
                return null;
            }
        }
    }
}
