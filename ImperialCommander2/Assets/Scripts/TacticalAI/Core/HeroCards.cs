// M11b hero threat v2 (concept wiki_data/CONCEPT_tactical_ai.md section 2,
// board task M11b). The curated asset tactical_hero_cards.json carries the
// PRINTED hero-card values of all 21 campaign heroes - health/endurance/
// speed/defense/attributes healthy AND wounded (the real card back), the
// printed base weapon die pool, the acc-gate range convention and the
// ability/xp/strain numbers (numbers + keyword slugs only: the asset is
// text-free and language-independent; curation tool + cleanroom policy:
// wiki_data/tools/curate_hero_cards.py, wiki_data/LICENSE_DATA.md).
//
// Threat v2 replaces the M2a.4 curation basis in the ORD focus ranking:
//   * eliminate/attrition: expected damage of the hero's REAL dice pool
//     (base weapon, or an owned weapon/attribute-pool item's pool) plus the
//     items' static printed bonuses, against the DEFENSE POOL OF THE
//     IMPERIAL FIGURE BEING TARGETED, through the frozen pairing/hit
//     formula (Dice.ExpectedDamage - the same hit formula the imperial
//     attack model runs; engagement distance = 1, the worst case for the
//     Empire, identical for every candidate - no positions are read).
//   * protect/stall: runner value = mobility tier x range from the REAL
//     printed tempo/range (wounded heroes run on the real wounded speed).
//   * the wounded penalty is therefore REAL card-back data (tempo -1,
//     shrinking attribute dice for attribute-pool weapons), not a prior.
// Chip class and role vocabulary stay exactly as before (M2a.4 table);
// the ability numbers in the asset are consumed in M11d (strain budget).
using System;
using System.Collections.Generic;
using System.Linq;

namespace TacticalAI.Core
{
    /// <summary>One printed hero card (all numbers are printed card values;
    /// xp costs come from the app's own CampaignData/skills.json).</summary>
    public sealed class HeroCard
    {
        public string Name;
        public string AppHeroId;               // H1..H21 (CardData/heroes.json)
        public int GesUnderhalt;               // printed health (healthy side)
        public int GesundeAusdauer;
        public int VerwundetesGesundheit;
        public int VerwundeteAusdauer;
        public int Tempo;                      // printed speed
        public int TempoVerwundet;
        public string Verteidigung;            // "K" black / "W" white
        public string VerteidigungVerwundet;
        public string Staerke;                 // attribute dice letters (B/R/G/Y)
        public string Einsicht;
        public string Tech;
        public string StaerkeVerwundet;        // card back: dice shrink (M11b
        public string EinsichtVerwundet;       // real wound penalty for
        public string TechVerwundet;           // attribute-pool weapons)
        public string AngriffsTyp;             // "P" melee | "O" ranged
        public string BasisAngriffswuerfel;    // e.g. "BR", "GY+Reach"
        public int Reichweite;                 // acc-gate convention (asset doc)
        public List<HeroAbility> Faehigkeiten = new List<HeroAbility>();
        // M21 (T. ruling 06.11., playtest-Nachlese): printed ability
        // EFFECTS curated per hero - language-independent SKILL-ID pins
        // (never card names). Curation is the single source (the app's own
        // skill runtime is not read, same law as the item dice proxies).
        // First carrier: Fenn Signis. His card back prints Havoc Shot
        // ("1C: Use while attacking with a O weapon. This attack gains
        // Blast 1H" - RR keyword Blast/Explosion: figures adjacent to the
        // target suffer the blast value, no defense dice), and his skill
        // card fenn01 ("Taktisches Vorrücken"/"Tactical Movement") raises
        // his speed by one (T. ruling: +1 healthy AND wounded).
        public int ExplosionsWert;                                    // printed blast H
        public List<HeroSkillPin> ExplosionsUpgrades = new List<HeroSkillPin>(); // skill -> new WERT (absorbs)
        public List<HeroSkillPin> TempoPins = new List<HeroSkillPin>();          // skill -> tempo DELTA
        // M22 (T. ruling 06.11.): the printed SUPPORTER role. Identity
        // pins: Davith Elso (the commander) and MHD-19 always; Diala Passil
        // only while she carries diala02 "Machtadept" (friendly reroll) or
        // diala03 "Kampfmeditation" (friendly Focused). Consumer is the
        // woundAll chip law ONLY (supporter chipped first) - it never moves
        // a threat number: eliminate stays pure dice (findings 06.11. §1).
        public bool SupporterImmer;
        public List<string> SupporterSkills = new List<string>();
        // M24 (T. ruling 06.11., Karten-Audit): the printed HEALER kit.
        // Card pins ONLY - no identity healer exists in the live roster, and
        // SELF-heal (gaarkhan01) deliberately does NOT pin (heals others =
        // healer; self-heal = the separate selfHealPossible data field).
        // MHD-19's kit: mhd01 (ally wound), mhd03 (attack-Z ally 2 wounds),
        // mhd05 (attack-Z 1 wound), mhd06 (defeat rescue 3 wounds),
        // mhd07 (Bacta Radiator round aura wound+strain). Consumer is the
        // woundAll chip law ONLY: a hero whose printed cards REPAIR wounds
        // undoes counter progress, so he is chipped BEFORE the supporter
        // class (class 3) - the printed counterpart of the heiler_hammer
        // doctrine line. It never moves a threat number.

        /// <summary>M24: is this hero a card-pinned HEALER with the chosen
        /// skill cards? Printed wound-repair skill ids only; unknown ids
        /// never match - the pin stays inert.</summary>
        public bool HeilerEffektiv(IList<string> skills)
        {
            if (skills == null || HeilerSkills.Count == 0) return false;
            foreach (var s in HeilerSkills)
                if (s != null && skills.Contains(s)) return true;
            return false;
        }

        public List<string> HeilerSkills = new List<string>();
        // M25 (T. ruling 06.11., Karten-Audit 2. Prüfung): printed
        // STATIC attack modifiers of the hero row and his cards.
        // waffenGenauigkeit   - the base weapon's printed '+N Accuracy'
        //                       line (CT-1701 +2, Loku +1, Saska +1) - the
        //                       weapon rides in BOTH states.
        // genauigkeitGesund   - the hero card's healthy-side printed
        //                       accuracy ability (Loku "Clear-Minded" +2;
        //                       the wounded back page prints NO ability).
        // verstaerkungGesund  - Loku's printed recon-token synergy: '+1 damage
        //                       whenever YOU OR A FRIEND attack a recon-
        //                       marked figure' - the source sits with him,
        //                       discounted HALF (ExplosionShare precedent,
        //                       T.: "je ½"), healthy side only (the
        //                       back page prints no abilities - Print!).
        // genauigkeit_pins    - chosen cards printing static '+N Accuracy'
        //                       (loku08, vinto04, drokkata03) while equipped.
        // angriffs_bonus      - chosen cards printing an EXTRA ATTACK:
        //                       Gideon's gideon07 'Hammer und Amboss' (he +
        //                       an ally attack the same target) and gideon08
        //                       'Meisterleistung' (a second Command free of
        //                       action AND strain). Each counts as HALF of
        //                       one NEUTRAL attack EV (prior 1) - the
        //                       exhaustion-cycle discount mirrors M21;
        //                       Hammer's printed defence-dice removal is
        //                       deliberately NOT counted on top (documented).
        // Consum: the existing keyword seam of Dice.BuildAttackStats
        // ('+N Accuracy' - the M12d pairing law pairs accuracy with damage)
        // and the flat M21 addend seam (real damage, never percentage-bent
        // twice). Attack-accuracy prints are print-honest facts, never a
        // threat-role judgment: NO chip-class, NO economy component.
        public int WaffenGenauigkeit;
        public int GenauigkeitGesund;
        public Rational VerstaerkungGesund = Rational.Zero;
        public List<HeroSkillPin> GenauigkeitPins = new List<HeroSkillPin>();
        public List<HeroSkillFractionPin> AngriffsBonusPins = new List<HeroSkillFractionPin>();

        /// <summary>M25: static accuracy the hero attacks with - printed
        /// weapon line (both states) + healthy-side hero-card ability +
        /// equipped accuracy cards. Unknown ids never match.</summary>
        public int GenauigkeitEffektiv(IList<string> skills, bool wounded)
        {
            int g = WaffenGenauigkeit;
            if (!wounded) g += GenauigkeitGesund;
            if (skills != null)
                foreach (var p in GenauigkeitPins)
                    if (p.Skill != null && skills.Contains(p.Skill)) g += p.Delta;
            return g;
        }

        /// <summary>M25: the printed extra-attack flat addend with the
        /// chosen cards (each card = its fraction of one neutral attack
        /// EV; exhaustion-cycle share, T. ruling "je ½").</summary>
        public Rational AngriffsBonusEffektiv(IList<string> skills)
        {
            var s = Rational.Zero;
            if (skills == null || AngriffsBonusPins.Count == 0) return s;
            foreach (var p in AngriffsBonusPins)
                if (p.Skill != null && skills.Contains(p.Skill)) s += p.Wert;
            return s;
        }

        /// <summary>M21: effective printed blast value with the hero's
        /// chosen skill cards (Rebel Elite fenn07 ABSORBS the base value,
        /// it does not add to it - the upgrade replaces Blast 1H with 2H).</summary>
        public int ExplosionsWertEffektiv(IList<string> skills)
        {
            int w = ExplosionsWert;
            if (skills != null)
                foreach (var u in ExplosionsUpgrades)
                    if (u.Skill != null && skills.Contains(u.Skill) && u.Wert > w) w = u.Wert;
            return w;
        }

        /// <summary>M21: sum of the tempo deltas the chosen skill cards
        /// print (applied to the healthy AND the wounded tempo - T.
        /// ruling 06.11.: "verwundet ebenfalls +1").</summary>
        public int TempoDelta(IList<string> skills)
        {
            if (skills == null || TempoPins.Count == 0) return 0;
            int d = 0;
            foreach (var p in TempoPins)
                if (p.Skill != null && skills.Contains(p.Skill)) d += p.Delta;
            return d;
        }

        /// <summary>M22: is this hero a SUPPORTER with the chosen skill
        /// cards? Identity pin (always) or one of the printed support skill
        /// ids. Unknown ids never match - the pin stays inert.</summary>
        public bool SupporterEffektiv(IList<string> skills)
        {
            if (SupporterImmer) return true;
            if (skills == null || SupporterSkills.Count == 0) return false;
            foreach (var s in SupporterSkills)
                if (s != null && skills.Contains(s)) return true;
            return false;
        }


        public bool Nahkaempfer { get { return AngriffsTyp == "P"; } }
        public bool HatReach { get { return BasisAngriffswuerfel != null &&
                BasisAngriffswuerfel.EndsWith("+Reach", StringComparison.Ordinal); } }

        /// <summary>The printed base-weapon die letters (Reach suffix stripped).</summary>
        public List<string> BasisWuerfel
        {
            get { return Letters(BasisAngriffswuerfel); }
        }

        /// <summary>Attribute dice for one attribute slug in the CURRENT
        /// (healthy/wounded) state - null-safe.</summary>
        public List<string> AttributWuerfel(string attribut, bool wounded)
        {
            string v;
            switch (attribut)
            {
                case "staerke": v = wounded ? StaerkeVerwundet : Staerke; break;
                case "einsicht": v = wounded ? EinsichtVerwundet : Einsicht; break;
                case "tech": v = wounded ? TechVerwundet : Tech; break;
                default: return null;
            }
            return Letters(v);
        }

        static readonly Dictionary<string, string> LetterToColor =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "B", "Blue" }, { "R", "Red" }, { "G", "Green" }, { "Y", "Yellow" },
            };

        /// <summary>Asset die letters (B/R/G/Y) -> Core die colour names
        /// (Dice.AttackDieFaces keys). Unknown letters are dropped.</summary>
        internal static List<string> Letters(string s)
        {
            var outp = new List<string>();
            if (string.IsNullOrEmpty(s)) return outp;
            var core = s;
            var plus = core.IndexOf('+');
            if (plus >= 0) core = core.Substring(0, plus);
            foreach (var c in core)
                if (LetterToColor.TryGetValue(c.ToString(), out var color)) outp.Add(color);
            return outp;
        }
    }

    public sealed class HeroAbility
    {
        public string Bezeichnung;             // pure keyword slug (no prose)
        public int? XpKosten;                  // app skills.json cost
        public int? StrainKosten;              // printed strain on the card
    }

    /// <summary>M21: one printed skill-card effect pin (asset "effekte").
    /// Skill is the app's language-stable skill id (skills.json); Wert is
    /// an absolute replacement value (blast upgrade), Delta an additive
    /// modifier (tempo). Unknown ids never match - the pin stays inert.</summary>
    public sealed class HeroSkillPin
    {
        public string Skill;
        public int Wert;
        public int Delta;
    }

    /// <summary>M25: one printed skill-card effect pin carrying an exact
    /// fraction (asset "angriffs_bonus" - extra-attack shares).</summary>
    public sealed class HeroSkillFractionPin
    {
        public string Skill;
        public Rational Wert;
    }

    /// <summary>One campaign item's printed ATTACK-relevant effect
    /// (weapon dice / attribute-pool / static accuracy, damage, pierce).
    /// Surge and activated lines stay out (conservative, cf. Dice.cs).</summary>
    public sealed class ItemEffect
    {
        public string Id;                      // app item id (item101..)
        public string Typ;                     // "O" ranged | "P" melee
        public List<string> Wuerfel = new List<string>();
        public string Attribut;                // "staerke"|"einsicht"|"tech"|null
        public int Genauigkeit;
        public int Schaden;
        public int Durchschlag;
        public int Leben;                      // P44: printed static ±Health

        public bool HatAngriffswirkung
        {
            get { return Wuerfel.Count > 0 || Attribut != null ||
                        Genauigkeit != 0 || Schaden != 0 || Durchschlag != 0; }
        }
    }

    /// <summary>P43 (Thomas ruling 21.11.): one curated PERSONAL reward-card
    /// row (asset "rewards", schema tacai.hero_cards/6). EXACTLY ONE channel
    /// per card from the closed vocabulary: waffen_pool (Waffe = printed
    /// dice pool treated like an item weapon WITHOUT price surcharge - the
    /// reward card costs nothing, same law as the base weapon's surcharge 0;
    /// Bruchteil = printed surge lines as a fraction of one neutral attack
    /// EV riding the pool's surcharge seam, M25 unit), angriffs_bruchteil
    /// (Wert = fraction of one neutral attack EV on the flat-addend seam,
    /// M25 precedent; the two-step ladder 1/2 permanent vs 1/4
    /// strain/surge/exhaust/position-gated is RESOLVED PER CARD by the
    /// curation, never at runtime), unterstuetzer_chip / heiler_chip (chip
    /// law classes ONLY, M22/M24 law - never a threat number) and nur_rekord
    /// (no consumer in the planning model - the null law holds, the row is
    /// knowledge, not weight). Leben/Verteidigung/Traeger = printed facts
    /// recorded for the P44 durability delta law (no consumer yet; Traeger
    /// non-null = the bonus applies to a companion figure, never the hero).
    /// Unknown kanal = the whole row stays INERT (fail-closed).</summary>
    public sealed class RewardEffect
    {
        public string Id;                        // CampaignData/rewards.json id
        public string Kanal = "";
        public ItemEffect Waffe;                 // waffen_pool payload
        public Rational Bruchteil = Rational.Zero;  // waffen_pool surge addend
        public Rational Wert = Rational.Zero;    // angriffs_bruchteil value
        public int Leben;                        // printed health bonus (P44)
        public string Traeger;                   // companion carrier or null
        public int Verteidigung;                 // printed defense bonus (P44)
    }

    /// <summary>Loaded tactical_hero_cards/4 asset (M21: "effekte" skill
    /// pins on hero rows - absent means no effects, null law).</summary>

    public sealed class HeroCardTable
    {
        readonly Dictionary<string, HeroCard> _byName =
            new Dictionary<string, HeroCard>(StringComparer.Ordinal);
        readonly Dictionary<string, ItemEffect> _items =
            new Dictionary<string, ItemEffect>(StringComparer.Ordinal);
        readonly Dictionary<string, RewardEffect> _rewards =
            new Dictionary<string, RewardEffect>(StringComparer.Ordinal);

        public int Count { get { return _byName.Count; } }
        public HeroCard For(string name)
        {
            HeroCard c;
            return name != null && _byName.TryGetValue(name, out c) ? c : null;
        }
        public ItemEffect Item(string id)
        {
            ItemEffect e;
            return id != null && _items.TryGetValue(id, out e) ? e : null;
        }
        public RewardEffect Reward(string id)
        {
            RewardEffect e;
            return id != null && _rewards.TryGetValue(id, out e) ? e : null;
        }

        /// <summary>P44 (T. ruling 21.11.): the printed-health DEVIATION a
        /// loadout carries — static ±Health prints of equipped items plus
        /// personal reward cards whose traeger is unset (personal21 rides
        /// the J4X-7 droid, never the hero). Sum of printed numbers only,
        /// no valuation. 0 means unmodified: the delta law is then exactly
        /// the canon (P42 principle: deviations price, status never does).</summary>
        public int HealthDelta(HeroThreatProfile profile)
        {
            if (profile == null) return 0;
            int d = 0;
            if (profile.LoadoutItems != null)
                foreach (var id in profile.LoadoutItems)
                {
                    var it = Item(id);
                    if (it != null) d += it.Leben;
                }
            if (profile.LoadoutRewards != null)
                foreach (var id in profile.LoadoutRewards)
                {
                    var r = Reward(id);
                    if (r != null && r.Traeger == null) d += r.Leben;
                }
            return d;
        }

        /// <summary>P43: angriffs_bruchteil reward cards the hero HOLDS
        /// (ids = his PinIds - skills never match a personal id, the two
        /// catalogues are id-disjoint). Sum of the curated fractions.</summary>
        public Rational RewardAngriffsBonus(IList<string> ids)
        {
            var s = Rational.Zero;
            if (ids == null) return s;
            foreach (var id in ids)
            {
                RewardEffect r;
                if (id != null && _rewards.TryGetValue(id, out r) &&
                    r.Kanal == "angriffs_bruchteil") s += r.Wert;
            }
            return s;
        }

        /// <summary>P43: does the hero hold an unterstuetzer_chip reward card?
        /// Chip law class ONLY (M22 law) - never a threat number.</summary>
        public bool RewardUnterstoetzerChip(IList<string> ids)
        {
            if (ids == null) return false;
            foreach (var id in ids)
            {
                RewardEffect r;
                if (id != null && _rewards.TryGetValue(id, out r) &&
                    r.Kanal == "unterstuetzer_chip") return true;
            }
            return false;
        }

        /// <summary>P43: does the hero hold a heiler_chip reward card? The
        /// curation law (T. ruling 21.11.) pins ONLY unconditional printed
        /// wound repair - rest heal is never a healer; current campaign:
        /// zero cards carry this channel (the vocabulary exists for future
        /// cards, the harness pins the law).</summary>
        public bool RewardHeilerChip(IList<string> ids)
        {
            if (ids == null) return false;
            foreach (var id in ids)
            {
                RewardEffect r;
                if (id != null && _rewards.TryGetValue(id, out r) &&
                    r.Kanal == "heiler_chip") return true;
            }
            return false;
        }

        public static HeroCardTable FromDoc(object root)
        {
            var t = new HeroCardTable();
            var doc = root as Dictionary<string, object>;
            if (doc == null) return t;
            foreach (var raw in Json.AsList(Json.Get(doc, "heroes", new List<object>())))
            {
                var r = Json.AsDict(raw);
                var c = new HeroCard
                {
                    Name = Json.AsStr(r["name"]),
                    AppHeroId = Json.AsStr(Json.Get(r, "appHeroId", null)),
                    GesUnderhalt = Json.AsInt(Json.Get(r, "gesUnderhalt", 0)),
                    GesundeAusdauer = Json.AsInt(Json.Get(r, "gesundeAusdauer", 0)),
                    VerwundetesGesundheit = Json.AsInt(Json.Get(r, "verwundetesGesundheit", 0)),
                    VerwundeteAusdauer = Json.AsInt(Json.Get(r, "verwundeteAusdauer", 0)),
                    Tempo = Json.AsInt(Json.Get(r, "tempo", 0)),
                    TempoVerwundet = Json.AsInt(Json.Get(r, "tempoVerwundet", 0)),
                    Verteidigung = Json.AsStr(Json.Get(r, "verteidigung", null)),
                    VerteidigungVerwundet = Json.AsStr(Json.Get(r, "verteidigungVerwundet", null)),
                    AngriffsTyp = Json.AsStr(Json.Get(r, "angriffsTyp", "O")),
                    BasisAngriffswuerfel = Json.AsStr(Json.Get(r, "basisAngriffswuerfel", "")),
                    Reichweite = Json.AsInt(Json.Get(r, "reichweite", 0)),
                };
                var att = Json.Get(r, "attribute", null);
                if (att != null)
                {
                    var a = Json.AsDict(att);
                    c.Staerke = Json.AsStr(Json.Get(a, "staerke", ""));
                    c.Einsicht = Json.AsStr(Json.Get(a, "einsicht", ""));
                    c.Tech = Json.AsStr(Json.Get(a, "tech", ""));
                }
                var attv = Json.Get(r, "attributeVerwundet", null);
                if (attv != null)
                {
                    var a = Json.AsDict(attv);
                    c.StaerkeVerwundet = Json.AsStr(Json.Get(a, "staerke", ""));
                    c.EinsichtVerwundet = Json.AsStr(Json.Get(a, "einsicht", ""));
                    c.TechVerwundet = Json.AsStr(Json.Get(a, "tech", ""));
                }
                foreach (var rawA in Json.AsList(Json.Get(r, "faehigkeiten", new List<object>())))
                {
                    var ad = Json.AsDict(rawA);
                    c.Faehigkeiten.Add(new HeroAbility
                    {
                        Bezeichnung = Json.AsStr(Json.Get(ad, "bezeichnung", "")),
                        XpKosten = ad.ContainsKey("xp_kosten") && ad["xp_kosten"] != null
                            ? (int?)Json.AsInt(ad["xp_kosten"]) : null,
                        StrainKosten = ad.ContainsKey("strain_kosten") && ad["strain_kosten"] != null
                            ? (int?)Json.AsInt(ad["strain_kosten"]) : null,
                    });
                }
                if (c.Faehigkeiten.Count > 0)
                    c.Faehigkeiten = c.Faehigkeiten
                        .OrderBy(f => f.Bezeichnung, StringComparer.Ordinal).ToList();
                // M21: the printed ability-effect pins ("effekte"). Absent
                // on every pre-M21 hero -> parsing stays bit-identical
                // (null law).
                var effekte = Json.Get(r, "effekte", null);
                if (effekte != null)
                {
                    var ef = Json.AsDict(effekte);
                    var expl = Json.Get(ef, "explosion", null);
                    if (expl != null)
                    {
                        var ex = Json.AsDict(expl);
                        c.ExplosionsWert = Json.AsInt(Json.Get(ex, "wert", 0));
                        foreach (var rawU in Json.AsList(Json.Get(ex, "upgrades", new List<object>())))
                        {
                            var ud = Json.AsDict(rawU);
                            c.ExplosionsUpgrades.Add(new HeroSkillPin
                            {
                                Skill = Json.AsStr(Json.Get(ud, "skill", null)),
                                Wert = Json.AsInt(Json.Get(ud, "wert", 0)),
                            });
                        }
                    }
                    foreach (var rawP in Json.AsList(Json.Get(ef, "tempo_pins", new List<object>())))
                    {
                        var pd = Json.AsDict(rawP);
                        c.TempoPins.Add(new HeroSkillPin
                        {
                            Skill = Json.AsStr(Json.Get(pd, "skill", null)),
                            Delta = Json.AsInt(Json.Get(pd, "delta", 0)),
                        });
                    }
                    // M22: the printed supporter role (identity or skill ids).
                    var sup = Json.Get(ef, "supporter", null);
                    if (sup != null)
                    {
                        var sd = Json.AsDict(sup);
                        c.SupporterImmer = (bool)Json.Get(sd, "always", false);
                        foreach (var rawS in Json.AsList(Json.Get(sd, "skills", new List<object>())))
                            c.SupporterSkills.Add(Json.AsStr(rawS));
                    }
                    // M24: the printed healer kit (skill ids only - a card
                    // that repairs wounds makes its bearer the hammer
                    // target of the woundAll chip law).
                    var hl = Json.Get(ef, "healer", null);
                    if (hl != null)
                        foreach (var rawH in Json.AsList(Json.Get(Json.AsDict(hl), "skills", new List<object>())))
                            c.HeilerSkills.Add(Json.AsStr(rawH));
                    // M25: the printed static accuracy of CHOSEN cards.
                    var ap = Json.Get(ef, "genauigkeit_pins", null);
                    if (ap != null)
                        foreach (var rawP in Json.AsList(ap))
                        {
                            var pd = Json.AsDict(rawP);
                            c.GenauigkeitPins.Add(new HeroSkillPin
                            {
                                Skill = Json.AsStr(Json.Get(pd, "skill", null)),
                                Delta = Json.AsInt(Json.Get(pd, "delta", 0)),
                            });
                        }
                    // M25: the printed EXTRA-ATTACK cards (exact fractions).
                    var ab = Json.Get(ef, "angriffs_bonus", null);
                    if (ab != null)
                        foreach (var rawB in Json.AsList(ab))
                        {
                            var bd = Json.AsDict(rawB);
                            var wb = Json.AsStr(Json.Get(bd, "wert", null));
                            c.AngriffsBonusPins.Add(new HeroSkillFractionPin
                            {
                                Skill = Json.AsStr(Json.Get(bd, "skill", null)),
                                Wert = string.IsNullOrEmpty(wb) ? Rational.Zero : Rational.Parse(wb),
                            });
                        }
                }
                // M25: the hero-row static prints (weapon accuracy line,
                // healthy-side ability accuracy, recon-token synergy flat).
                c.WaffenGenauigkeit = Json.AsInt(Json.Get(r, "waffenGenauigkeit", 0));
                c.GenauigkeitGesund = Json.AsInt(Json.Get(r, "genauigkeitGesund", 0));
                var vg = Json.AsStr(Json.Get(r, "verstaerkungGesund", null));
                if (!string.IsNullOrEmpty(vg)) c.VerstaerkungGesund = Rational.Parse(vg);
                if (!string.IsNullOrEmpty(c.Name)) t._byName[c.Name] = c;
            }
            foreach (var raw in Json.AsList(Json.Get(doc, "items", new List<object>())))
            {
                var r = Json.AsDict(raw);
                var e = new ItemEffect
                {
                    Id = Json.AsStr(Json.Get(r, "id", null)),
                    Typ = Json.AsStr(Json.Get(r, "typ", "O")),
                    Attribut = Json.AsStr(Json.Get(r, "attribut", null)),
                    Genauigkeit = Json.AsInt(Json.Get(r, "genauigkeit", 0)),
                    Schaden = Json.AsInt(Json.Get(r, "schaden", 0)),
                    Durchschlag = Json.AsInt(Json.Get(r, "durchschlag", 0)),
                    Leben = Json.AsInt(Json.Get(r, "leben", 0)),
                };
                var w = Json.AsStr(Json.Get(r, "wuerfel", ""));
                e.Wuerfel = HeroCard.Letters(w);
                // P44: pure-health items (armors, the -2 print on item206)
                // carry no attack effect but must still be known to the
                // delta law — registration follows any printed effect.
                if (!string.IsNullOrEmpty(e.Id) && (e.HatAngriffswirkung || e.Leben != 0)) t._items[e.Id] = e;
            }
            // P43: PERSONAL reward-card channel rows (curated in
            // wiki_data/tools/curate_hero_cards.py REWARD_EFFECTS). Closed
            // kanal vocabulary: an unknown kanal keeps the WHOLE row inert
            // (fail-closed - an unverified card never weights anything).
            foreach (var raw in Json.AsList(Json.Get(doc, "rewards", new List<object>())))
            {
                var r = Json.AsDict(raw);
                var e = new RewardEffect
                {
                    Id = Json.AsStr(Json.Get(r, "id", null)),
                    Kanal = Json.AsStr(Json.Get(r, "kanal", "")),
                    Leben = Json.AsInt(Json.Get(r, "leben", 0)),
                    Traeger = Json.AsStr(Json.Get(r, "traeger", null)),
                    Verteidigung = Json.AsInt(Json.Get(r, "verteidigung", 0)),
                };
                var wert = Json.AsStr(Json.Get(r, "wert", null));
                if (!string.IsNullOrEmpty(wert)) e.Wert = Rational.Parse(wert);
                var br = Json.AsStr(Json.Get(r, "angriffs_bruchteil", null));
                if (!string.IsNullOrEmpty(br)) e.Bruchteil = Rational.Parse(br);
                switch (e.Kanal)
                {
                    case "waffen_pool":
                        var w = HeroCard.Letters(Json.AsStr(Json.Get(r, "wuerfel", "")));
                        if (w.Count == 0) continue;    // weapon channel without printed pool: inert
                        e.Waffe = new ItemEffect
                        {
                            Id = e.Id,
                            Typ = Json.AsStr(Json.Get(r, "typ", "O")),
                            Wuerfel = w,
                        };
                        break;
                    case "angriffs_bruchteil":
                        if (e.Wert <= Rational.Zero) continue;   // fraction card without fraction: inert
                        break;
                    case "unterstuetzer_chip":
                    case "heiler_chip":
                    case "nur_rekord":
                        break;
                    default:
                        continue;                              // unknown kanal: inert
                }
                if (!string.IsNullOrEmpty(e.Id)) t._rewards[e.Id] = e;
            }
            return t;
        }
    }

    /// <summary>Doc cache with the same seam as HeroProfiles: the harness and
    /// the live gate PRIME from file; the app loader (TacticalAIAssets)
    /// primes from Resources - whoever runs first wins deterministically.</summary>
    public static class HeroCards
    {
        static Dictionary<string, object> _docCache;
        static HeroCardTable _table;

        public static void PrimeDoc(Dictionary<string, object> doc)
        {
            _docCache = doc;
            _table = null;
        }

        public static Dictionary<string, object> DocOrNull() => _docCache;

        public static HeroCardTable Load()
        {
            if (_table == null) _table = HeroCardTable.FromDoc(_docCache);
            return _table;
        }

        public static HeroCard For(string name) => Load().For(name);

        /// <summary>P69b (T. ruling 05.12., Player-19 Bespin r4): the blast
        /// value a SINGLE hero carries on his own - the printed
        /// effekte/explosion (upgrade lane read over the hero's pin ids) and
        /// his fired loadout combos' numeric explosion channel, MAX per hero:
        /// a combo RAISES that hero's blast to its printed level, it never
        /// adds a second independent blast and nothing is ever SUMMED across
        /// heroes - the attack that cuts a clustered wave is ONE hero's ONE
        /// area attack. Null card / no combos = the printed floor (0).</summary>
        public static int ExplosionsWertMax(
            HeroCard card,
            System.Collections.Generic.IList<string> pinIds,
            System.Collections.Generic.IList<PatternWeightTable.HeroComboMod> fired)
        {
            int w = card != null ? card.ExplosionsWertEffektiv(pinIds) : 0;
            if (fired != null)
                foreach (var c in fired)
                    if (c != null && c.Explosion > w) w = c.Explosion;
            return w;
        }

        /// <summary>The killer threshold of the blast-cluster gate: Explosion
        /// 2 - the fenn07-upgrade / H2+Unterlauf level that cuts a clustered
        /// stand with one area attack (curated facts 02.12.: printed base 1
        /// stays BELOW, both P64/P65 lanes land ON this value). One constant
        /// here so Core, bridge and harness read the same number.</summary>
        public const int ExplosionClusterMinimum = 2;
    }

    /// <summary>Hero threat v2 (see file header). Pure function - no state,
    /// no positions, exact rationals.</summary>
    public static class HeroThreatModelV2
    {
        static readonly List<string> NoItems = new List<string>();
        static readonly System.Collections.Generic.Dictionary<string, Rational>
            EmptyBonus = new System.Collections.Generic.Dictionary<string, Rational>();


        // M16 (T. design ruling 05.11): PERCENT-WEIGHTED THREAT LAW for
        // protect/stall. M20 (T. ruling 05.11, melee debate): the 10%
        // RANGE cell is STRICKEN - threat = 100 x (60% normalized weapon
        // DAMAGE + 40% normalized SPEED band). Range was double-counted:
        // the M19 band average already reads every weapon across its whole
        // reach (wide but weak bands dilute, melee pays nothing), so the
        // extra cell only taxed printed melee heroes for carrying no
        // distance they could ever shoot. DamageAnchor stays 8/3 (RR - the
        // strongest printed weapon dice in the item table, two red faces at
        // 4/3 each), BandAnchor stays 3 (fastest mobility band): the 60/40
        // split keeps the law's maximum at 100. Fixed anchors: threat values
        // never wander mid-mission (dynamic anchors would jump whenever the
        // strongest hero falls or a weapon is bought - T.: explanation must stay
        // re-computable from the log). The wound effect is the PRINTED
        // tempoVerwundet only (band drop) - NO extra percent malus (ruling).
        // eliminate/attrition stay PURE damage: in a kill mission speed does
        // not make a hero harder to remove (ruling: weights apply to the
        // holding postures protect/stall only). M15's absolute DamageWeight
        // law (24 x EV + band x range) and M16's 55/35/10 split are both
        // superseded - damage keeps the plurality (60 > 40) and a fast scout
        // may legitimately outrank a slow heavy shooter.
        public static readonly Rational DamageShare  = new Rational(3, 5);   // 60 %
        public static readonly Rational SpeedShare   = new Rational(2, 5);   // 40 %
        // M20: the 10% range cell is stricken (see law comment). RangeAnchor
        // and the range operand stay printed in the EXPLAIN row - the M19
        // band average still RUNS over 1..range, it just earns no own points.
        public static readonly Rational RangeShare   = Rational.Zero;         // 0 %
        // M21 (T. ruling 06.11.): the printed blast value rides the
        // damage operand at HALF its value (trigger + endurance discount,
        // see the EliminateEv law text). Exact rational, curation-pinned.
        public static readonly Rational ExplosionShare = new Rational(1, 2);

        public static readonly Rational DamageAnchor = new Rational(8, 3);
        public const int BandAnchor  = 3;
        public const int RangeAnchor = 7;

        /// M16: round half up to the whole threat value (exact rationals all
        /// the way, quantized once at the end). The printed and ranked number
        /// is the rounded one; the EXPLAIN cell shows the exact fractions so
        /// the sum can be re-added by hand.
        public static Rational Quantize(Rational v)
        {
            return new Rational((v.Num * 2 + v.Den) / (2 * v.Den));   // floor(x + 1/2)
        }

        /// M16 law, uniform for card rows AND curation rows (T. ruling:
        /// the percent law is a protect/stall law - never applied to the
        /// damage races here, callers route eliminate/attrition to the EV).
        public static Rational RunnerThreat(Rational damageEv, int band, int range)
        {
            return Quantize(new Rational(100) * (
                DamageShare * damageEv / DamageAnchor
                + SpeedShare * band / BandAnchor
                + RangeShare * range / RangeAnchor));
        }

        /// <summary>M16: the threat broken into its printable operands.
        /// The EXPLAIN text and the threat-accounting log must show the REAL
        /// arithmetic with these values (T.: "die Rechnung mit Kommentar,
        /// welcher Wert wofuer steht" - never prose about how it works).</summary>
        public struct ThreatParts
        {
            public Rational DamageEv;        // exchange EV per round (weapon
                                             //  score: printed dice + M17
                                             //  price-energy of the winner)
            public Rational Energy;          // M17 surcharge inside DamageEv
            public Rational Explosion;       // M21 flat blast increment
                                             //  inside DamageEv (printed
                                             //  blast x ExplosionShare)
            public Rational Bonus;           // M25 flat extra-attack and
                                             //  Verstaerkung increment
                                             //  inside DamageEv (printed
                                             //  cards x neutral attack EV)
            public int SpeedBand;            // mobility band 1..3 (printed wound tempo!)
            public int RangeCells;           // reach incl. printed ranged-item gates
            public List<string> BestPool;    // dice the DamageEv was computed from
                                             //  (M19: the pool that decided the
                                             //  most distances of the band)
            public List<string> BandBests;   // M19: per-distance winner pool,
                                             //  entry d-1, empty = nothing
                                             //  scores at that distance - the
                                             //  accounting prints the band so
                                             //  the average is hand-re-addable
        }

        /// <summary>Printed-threat value of one hero in one race, or null
        /// when the posture is not a threat race. card null -> caller falls
        /// back to the M2a.4 curation table (Han/Wookiee sim rows).
        /// M15: every threat posture now carries the damage exchange;
        /// eliminate/attrition stay PURE damage, protect/stall =
        /// DamageWeight x damage + mobility factor (see DamageWeight law).
        /// M12d: engage = the IMPERIAL SIDE's card effects on the hero
        /// exchange (owned engage-hook cards, ImperialCardEffects). null or
        /// neutral -> bit-identical pre-M12d threat (canon law): the acc pip
        /// floor moves the hero's accuracy EV (his attack exchange against
        /// the owning side: negative delta = printed defensive prints make
        /// his attack worse), the printed Pierce of the owning side rides
        /// the EXISTING pierce seam (M11b item pierce).</summary>
        public static Rational? Threat(HeroCard card, HeroCardTable table,
                                       HeroThreatProfile profile, bool wounded,
                                       string posture, IList<string> defenderDefense,
                                       EngagementEffects engage = null)
        {
            if (card == null) return null;
            if (posture == "eliminate" || posture == "attrition")
            {
                // P44 (T. ruling 21.11., bestanden; P42-Vorbild: Delta,
                // niemals Status): printed-health DEVIATIONS price the
                // kill. +N/-N Health (items 106/107/119/205/206/217/218/
                // 302/315, personal rewards 11/16) shifts the hits needed
                // to down the hero, so the elimination price scales by
                // H/(H+delta) with H the card's printed healthy health.
                // delta 0 -> factor 1 -> every canon row bit-identical.
                // Runner threats (protect/stall) and the printed damage
                // parts stay unscaled; a reward whose traeger is set
                // (personal21 rides the J4X-7, not the hero) never counts.
                // Without a card row (fallback candidates) the printed
                // base is unknown: the law is inert there.
                return EliminateEv(card, table, profile, wounded, defenderDefense, engage)
                     * HealthKillFactor(card, table, profile);
            }
            if (posture == "protect" || posture == "stall")
            {
                // M16 percent law (see DamageShare law): 55% damage, 35%
                // speed, 10% range over the game's own printed anchors. The
                // engage hook rides the exchange exactly as in the damage
                // races (M12d seam).
                List<string> pool, band; Rational energyX, explX, bonusX;
                var dmg = EliminateEv(card, table, profile, wounded,
                                      defenderDefense, engage, out pool, out energyX, out band, out explX, out bonusX);
                return RunnerThreat(dmg, RunnerBand(card, wounded, profile),
                                    RunnerRange(card, table, profile, wounded));
            }
            return null;
        }

        /// <summary>P44 (T. ruling 21.11., bestanden): the exact printed
        /// kill-cost factor H/(H+delta) — H the card's printed healthy
        /// health, delta the loadout's printed ±Health deviation. Hits to
        /// down a hero scale linearly with its printed capacity, so the
        /// elimination threat AND the wound-chip value carry this factor.
        /// Unmodified heroes (delta 0), card-less fallbacks (no printed
        /// base) and unrepresentable bases (H+delta <= 0) give exactly 1.</summary>
        public static Rational HealthKillFactor(HeroCard card, HeroCardTable table,
                                                HeroThreatProfile profile)
        {
            if (card == null || table == null || profile == null) return Rational.One;
            int d = table.HealthDelta(profile);
            if (d == 0) return Rational.One;
            int h = card.GesUnderhalt;
            if (h <= 0 || h + d <= 0) return Rational.One;
            return new Rational(h, h + d);
        }

        /// <summary>M16: the SAME threat as Threat(), plus its operands -
        /// damage EV, mobility band, reach and the exact dice pool the
        /// damage was computed from (LogThreatAccounting + the EXPLAIN cell
        /// print the arithmetic with these, never prose).</summary>
        public static ThreatParts? PartsOf(HeroCard card, HeroCardTable table,
                                           HeroThreatProfile profile, bool wounded,
                                           string posture, IList<string> defenderDefense,
                                           EngagementEffects engage = null)
        {
            if (card == null) return null;
            bool damageRace = posture == "eliminate" || posture == "attrition";
            bool runnerRace = posture == "protect" || posture == "stall";
            if (!damageRace && !runnerRace) return null;
            List<string> pool, band; Rational energy, explosion, flatBonus;
            var dmg = EliminateEv(card, table, profile, wounded,
                                  defenderDefense, engage, out pool, out energy, out band, out explosion, out flatBonus);
            var parts = new ThreatParts
            {
                DamageEv = dmg,
                Energy = energy,
                Explosion = explosion,
                Bonus = flatBonus,
                SpeedBand = runnerRace ? RunnerBand(card, wounded, profile) : 0,
                RangeCells = runnerRace ? RunnerRange(card, table, profile, wounded) : 0,
                BestPool = pool,
                BandBests = band,
            };
            return parts;
        }

        // ------------------------------------------------------- damage race
        static Rational EliminateEv(HeroCard card, HeroCardTable table,
                                    HeroThreatProfile profile, bool wounded,
                                    IList<string> defenderDefense,
                                    EngagementEffects engage = null)
        {
            List<string> unused, unusedB; Rational unusedE, unusedX, unusedF;
            return EliminateEv(card, table, profile, wounded, defenderDefense,
                               engage, out unused, out unusedE, out unusedB, out unusedX, out unusedF);
        }

        static Rational EliminateEv(HeroCard card, HeroCardTable table,
                                    HeroThreatProfile profile, bool wounded,
                                    IList<string> defenderDefense,
                                    EngagementEffects engage,
                                    out List<string> bestPool,
                                    out Rational energy,
                                    out List<string> bandBests,
                                    out Rational explosion,
                                    out Rational flatBonus)
        {
            explosion = ExplosionShare * card.ExplosionsWertEffektiv(
                profile != null ? profile.PinIds : null);   // P42: skill+reward pins
            // M25 (T. ruling 06.11.): the printed EXTRA-ATTACK cards and
            // Loku's printed recon-token synergy ('Set Your Sights' + recon
            // bonus) ride the SAME flat
            // addend seam as the blast - real damage, never percentage-bent
            // twice; each extra attack = its fraction of ONE neutral attack
            // EV (prior 1); the recon synergy is healthy-side print ONLY -
            // wiki_heros_raw models the wounded side for 16 heroes and Loku
            // has NO 'b ability' print, so the whole ability ends when
            // wounded (verified 06.11. against the reference).
            var skillsX = profile != null ? profile.PinIds : null;   // P42
            flatBonus = card.AngriffsBonusEffektiv(skillsX)
                        + (wounded ? Rational.Zero : card.VerstaerkungGesund);
            // P43 (T. ruling 21.11.): personal reward cards with the
            // angriffs_bruchteil channel ride the SAME flat-addend seam as
            // M25's extra-attack cards - each card's value is its curated
            // fraction of ONE neutral attack EV (two-step ladder, resolved
            // per card at curation, never invented at runtime). Matching is
            // by reward id over PinIds: the card follows WHOEVER holds it
            // (Abweichler reassignment included), no per-hero code.
            if (table != null) flatBonus += table.RewardAngriffsBonus(skillsX);
            var owned = profile != null && profile.LoadoutItems != null
                ? profile.LoadoutItems : NoItems;
            int pierce = 0;
            var keywords = new List<string>();
            // M17 (T. 05.11): each candidate pool carries its weapon's
            // PRICE-ENERGY surcharge (curated ev_model: weapon_ev_per_1000_cost
            // x tier x cost, fed per item through HeroThreatProfile.
            // WeaponEvBonus). The printed dice understate bought weapons -
            // energy abilities and keywords are priced into the cost but not
            // printed in the dice; price is 100% public (shop + purchases).
            // The base weapon costs nothing -> surcharge 0.
            var bonus = profile != null && profile.WeaponEvBonus != null
                ? profile.WeaponEvBonus : EmptyBonus;
            var pools = new List<Tuple<List<string>, bool, Rational>>
            {
                Tuple.Create(card.BasisWuerfel, !card.Nahkaempfer, Rational.Zero),
            };
            // M26/M27 (T. rulings 06.11., Player-29 log): a hero's
            // attack is the weapon SHE CARRIES (rule text: for a hero the
            // attack value "is found on his weapon Item card") - but WHICH
            // weapon that is must be COMPUTED, not decreed (M27: "Die
            // Waffenrechnung muss bestimmen was die beste Waffe ist").
            // Every attack option - printed standard, each carried weapon,
            // attribute pools - is scored over the hero's whole reach band
            // AS IF IT WERE THE ONLY WEAPON (see the band section below);
            // the argmax option is what the hero equips. poolGate[i] = the
            // distances each option actually covers: base = printed
            // Reichweite, ranged item = its own acc-gate, melee item = 1.
            int baseGate = card.Reichweite < 1 ? 1 : card.Reichweite;
            var poolGate = new List<int> { baseGate };
            var poolIsMeleeItem = new List<bool> { false };
            foreach (var id in owned)
            {
                var e = table != null ? table.Item(id) : null;
                if (e == null) continue;
                pierce += e.Durchschlag;
                if (e.Genauigkeit > 0) keywords.Add("+" + e.Genauigkeit + " Accuracy");
                if (e.Schaden > 0) keywords.Add("+" + e.Schaden + " {H}");
                bool ranged = e.Typ == "O";
                Rational b; bonus.TryGetValue(id, out b);   // default 0
                if (e.Wuerfel.Count > 0)
                {
                    pools.Add(Tuple.Create(new List<string>(e.Wuerfel), ranged, b));
                    poolGate.Add(0);   // ranged: filled from the pool's own
                    poolIsMeleeItem.Add(!ranged);   // acc-gate below; melee = 1
                }
                if (e.Attribut != null)
                {
                    var attr = card.AttributWuerfel(e.Attribut, wounded);
                    if (attr != null && attr.Count > 0)
                    {
                        pools.Add(Tuple.Create(attr, ranged, b));
                        poolGate.Add(0);
                        poolIsMeleeItem.Add(!ranged);
                    }
                }
            }
            // P43 (T. ruling 21.11.): WEAPON reward cards (personal15 - the
            // printed printed-hero-named card at the holder) enter the
            // candidate pools like item weapons, but WITHOUT price surcharge
            // (a reward card costs nothing - same law as the base weapon's
            // surcharge 0). Their printed surge lines ride this pool's
            // surcharge seam as the curated fraction of one neutral attack
            // EV (M25 unit). WHICH weapon the hero equips stays the argmax
            // law's call (M27: "die Waffenrechnung bestimmt" - nothing is
            // decreed); LoadoutRewards is sorted, pool order deterministic.
            if (table != null && profile != null && profile.LoadoutRewards != null)
            foreach (var rid in profile.LoadoutRewards)
            {
                var rw = table.Reward(rid);
                if (rw == null || rw.Kanal != "waffen_pool" || rw.Waffe == null) continue;
                var we = rw.Waffe;
                pierce += we.Durchschlag;
                if (we.Genauigkeit > 0) keywords.Add("+" + we.Genauigkeit + " Accuracy");
                if (we.Schaden > 0) keywords.Add("+" + we.Schaden + " {H}");
                bool weRanged = we.Typ == "O";
                pools.Add(Tuple.Create(new List<string>(we.Wuerfel), weRanged, rw.Bruchteil));
                poolGate.Add(0);
                poolIsMeleeItem.Add(!weRanged);
            }
            // M25: the hero's OWN printed static accuracy (weapon line +
            // healthy-side ability + accuracy cards) rides the existing
            // keyword seam - the M12d pairing law pairs the acc pips with
            // damage, exactly as for item accuracy lines.
            int heroAcc = card.GenauigkeitEffektiv(skillsX, wounded);
            if (heroAcc > 0) keywords.Add("+" + heroAcc + " Accuracy");
            var defender = Dice.BuildAttackStats(null, null, false, null,
                defenderDefense != null ? new List<string>(defenderDefense) : null);
            // the overlord equips the hero's argmax weapon scorer (dice EV
            // + M17 price-energy; one weapon per attack, each weapon only
            // inside its own coverage - M27; the Empire may never
            // under-estimate an equipped hero - same direction as the M10a
            // investment tie-break)
            int engagePierce = engage == null ? 0 : engage.Pierce;
            int engageAcc = engage == null ? 0 : engage.AccDelta;
            // M19 (T. ruling 05.11., Player-28 DL-44 fund): BAND-
            // AVERAGED EXCHANGE. The pre-M19 law scored EVERY weapon at
            // distance 1 - but the pairing law spends accuracy for
            // distance, so that reading systematically over-valued green
            // damage dice and hid the accuracy-rich blue dice of the
            // premium ranged weapons. The honest table projection: the
            // hero fights somewhere inside HIS reach band (printed reach,
            // extended only by verified ranged items - the existing
            // RunnerRange law), and the damage term is the average over
            // d = 1..reach. Melee pools are distance-inert inside the
            // pairing law by design (no distance spend).
            //
            // M27 (T. ruling 06.11., after M26): WHICH weapon the hero
            // fights with is a RESULT of the arithmetic, never a decree
            // ("Die Waffenrechnung muss bestimmen was die beste Waffe ist"
            // / "was ist, wenn der Held 2 Waffen gekauft hat?"). Each
            // attack option is scored over the WHOLE band as if it were
            // the only weapon in the holster:
            //     score(weapon) = Σ_{d=1..reach}
            //                       ( d <= poolGate ? ev(d) + price : 0 )
            // (same pairing law, same M17 price surcharge - one weapon,
            // one attack). The argmax option is equipped and decides EVERY
            // band cell. This kills both old artifacts: the M19 free
            // per-distance switch (a strictly weaker printed pistol won
            // single cells: Player-29 log "1:Green+Green") and the M26
            // hard replace-rule (a shortcut, not a computation). The
            // arithmetic now SHOWS what T. demands: Jyn's DL-44 band
            // score beats her printed GG pistol score, so the standard
            // never rides; a second bought weapon simply competes; and a
            // reach-1 blaster that only duplicates a longer carried gun's
            // dice (item303 'Einsicht' vs item110) is strictly worse
            // through its own empty cells - "mit einem Blaster mit
            // Reichweite 1 rechnet" tut niemand. Ties keep the earlier
            // pool (base first; identical value either way).
            int reach = RunnerRange(card, table, profile, wounded);
            if (reach < 1) reach = 1;
            var statsAt = new AttackStats[pools.Count];
            for (int i = 0; i < pools.Count; i++)
            {
                var p = pools[i];
                var stats = Dice.BuildAttackStats(p.Item1, keywords, p.Item2, null,
                    defenderDefense != null ? new List<string>(defenderDefense) : null);
                // M12d engagement hook: the acc pips ride the AccEv/GATE of
                // this exact pool (printed-accuracy law: pips pair damage,
                // the gate follows); pierce uses the existing pierce seam.
                if (engageAcc != 0)
                {
                    stats.AccEv = Rational.Max(Rational.Zero, stats.AccEv + engageAcc);
                    var gate = stats.AccEv + Rational.One / 2;
                    stats.AccGate = (int)(gate.Num / gate.Den);
                }
                statsAt[i] = stats;
                // M26: the weapon's own coverage. A carried ranged weapon
                // reaches exactly its printed acc-gate (same law that
                // extends RunnerRange); a melee item reaches 1 cell.
                if (i > 0)
                    poolGate[i] = poolIsMeleeItem[i] ? 1
                        : (stats.AccGate < 1 ? 1 : stats.AccGate);
            }
            // the printed winner slot (M15 accounting print) and the band
            // cells both come from the SINGLE argmax weapon (M27) - the
            // average stays hand-re-addable (the percent law demands
            // visible arithmetic, not prose): every printed cell is THAT
            // weapon's exchange at that distance, empty cells trade at 0.
            bestPool = card.BasisWuerfel;
            energy = Rational.Zero;
            bandBests = new List<string>();
            var weaponScore = new Rational[pools.Count];
            for (int i = 0; i < pools.Count; i++)
            {
                // score(weapon) = what it delivers as the ONLY weapon in
                // the holster, summed over the hero's whole band. The M17
                // price surcharge rides EVERY cell this weapon can fire
                // (the surcharge marks the weapon, not the distance).
                var s = Rational.Zero;
                for (int d = 1; d <= reach; d++)
                    if (d <= poolGate[i])
                        s += Dice.ExpectedDamage(statsAt[i], defender, d,
                                                 pierce + engagePierce)
                             + pools[i].Item3;
                weaponScore[i] = s;
            }
            // M29 (T. ruling 06.11., "Zwei-Ökonomien-Bande"): the gun
            // slot is ONE ranged weapon - the argmax over the RANGED
            // candidates (printed standard of an O hero, every carried gun).
            // Multiple carried guns compete and the best over the whole band
            // wins ONCE for the whole fight; per-distance gun switching stays
            // dead (M19 artifact: Jyn's GG pistol must not steal cell 1 from
            // her DL-44). Melee options (P hero's printed attack, melee
            // items, attribute-bound pools) NEVER hold the gun - they fight
            // under their own law (no distance spend) inside their own
            // coverage, per cell, in the cell loop below. A P hero with no
            // ranged option has gun = -1: every cell is melee economy.
            int gun = -1;
            for (int i = 0; i < pools.Count; i++)
            {
                if (!pools[i].Item2) continue;    // melee economy: no gun slot
                if (gun < 0 || weaponScore[i] > weaponScore[gun]) gun = i;
            }
            bestPool = gun >= 0 ? pools[gun].Item1 : pools[0].Item1;
            var sum = Rational.Zero;
            var energySum = Rational.Zero;   // surcharge share of the cells FIRED
            // M29 cell law: at each distance, ONE attack with the ONE
            // strongest weapon that can physically fight there. The gun
            // holds every distance it covers; a melee option takes a cell
            // only if its own-economy value (dice of its law + its price)
            // is STRICTLY greater - a tie keeps the weapon with reach
            // (printed ruling: Gleichstand + Distanz = die Waffe mit
            // Coverage). Empty = no option reaches the distance. Never two
            // weapons in one attack; the operand is a mean over distances,
            // never a sum over weapons ("Was soll das - man kann nur mit
            // einer Waffe angreifen" - exactly: each cell is one attack).
            var cell = Rational.Zero;
            for (int d = 1; d <= reach; d++)
            {
                cell = Rational.Zero;
                int who = -1;
                if (gun >= 0 && d <= poolGate[gun])
                {
                    cell = Dice.ExpectedDamage(statsAt[gun], defender, d,
                                               pierce + engagePierce)
                           + pools[gun].Item3;
                    who = gun;
                }
                for (int i = 0; i < pools.Count; i++)
                {
                    if (pools[i].Item2) continue;         // ranged: gun economy only
                    if (d > poolGate[i]) continue;        // cannot fight here
                    var s = Dice.ExpectedDamage(statsAt[i], defender, d,
                                                pierce + engagePierce)
                            + pools[i].Item3;
                    if (s > cell) { cell = s; who = i; }
                }
                if (who >= 0)
                {
                    sum += cell;
                    energySum += pools[who].Item3;
                    bandBests.Add(string.Join("+", pools[who].Item1));
                    if (d == 1) bestPool = pools[who].Item1;   // headline weapon
                }
                else bandBests.Add("");    // nothing can fight at this distance
            }
            // M26 law kept: the display energy is the ACTUAL surcharge
            // share of the average (Σ winners' surcharge / reach), so a
            // weapon that cannot cover the whole band shows only the share
            // it really adds - the operand never lies.
            energy = energySum / reach;
            // M21 (T. ruling 06.11., Fenn playtest): the printed blast
            // ability (Fenn's Havoc Shot: "1C: ... this attack gains Blast
            // 1H"; RR keyword Blast / DE rules "Explosion": everything
            // ADJACENT to the hero's target suffers the blast value, no
            // defense dice) rides as a FLAT increment on the damage operand.
            // Ruling: "pauschal" - unconditional, NOT gated on where the
            // imperial figures stand (T. chose the simple reading over
            // the adjacency-gated one). The printed value is discounted to
            // HALF (ExplosionShare): Havoc Shot costs 1 endurance per
            // attack (Fenn has 4), triggers only when the primary attack
            // lands damage, and the app campaign drops the friendly fire -
            // the increment models T.' "erhöht immer ein wenig seinen
            // Schaden", never the full dice value. fenn07 (Rebel Elite)
            // ABSORBS the value to 2H through the curation pin (community-
            // sourced print upgrade, T. ruling 06.11. to encode it).
            // Being wounded DOUBLES the whole operand downstream through
            // the wound economy (OverlordFocus.ThreatEconomic) - the blast
            // rides along consistently. Heroes WITHOUT the printed blast
            // (all others) carry increment 0 - every pre-M21 vector stays
            // bit-identical.
            return sum / reach + explosion + flatBonus;
        }

        // ------------------------------------------------- mobility factors
        // (M16: the mobility FACTORS - band and reach are separate percent
        // terms of the weighted law now; the reach still extends with
        // printed ranged items exactly as before, wound band from the
        // PRINTED wound tempo - T. ruling: no hidden extra malus)
        static int RunnerBand(HeroCard card, bool wounded,
                              HeroThreatProfile profile = null)
        {
            // M21 (T. ruling 06.11.): printed skill pins raise the band
            // tempo in the HEALTHY AND the wounded state (fenn01 "Taktisches
            // Vorrücken": speed +1 also at 3 -> band 2 while wounded).
            int delta = card.TempoDelta(profile != null ? profile.PinIds : null);   // P42
            return MobilityTier((wounded ? card.TempoVerwundet : card.Tempo) + delta);
        }

        /// <summary>P43: the waffen_pool payload of a reward id (null for
        /// every other kanal / unknown id - the null law).</summary>
        static ItemEffect RewardWeaponOf(HeroCardTable table, string id)
        {
            var r = table != null ? table.Reward(id) : null;
            return r != null && r.Kanal == "waffen_pool" ? r.Waffe : null;
        }

        static int RunnerRange(HeroCard card, HeroCardTable table,
                               HeroThreatProfile profile, bool wounded)
        {
            int range = card.Reichweite;
            var owned = profile != null && profile.LoadoutItems != null
                ? profile.LoadoutItems : NoItems;
            // P43: a REWARD weapon extends the runner's reach exactly like
            // an item weapon would (melee reward weapons are excluded by the
            // same typ check - nothing decreed, same law).
            var rwIds = profile != null ? profile.LoadoutRewards : null;
            foreach (var id in owned.Concat(rwIds ?? NoItems).OrderBy(x => x, StringComparer.Ordinal))
            {
                var e = id != null && rwIds != null && rwIds.Contains(id)
                        ? RewardWeaponOf(table, id)
                        : (table != null ? table.Item(id) : null);
                if (e == null) continue;
                var chars = e.Wuerfel.Count > 0 ? e.Wuerfel
                          : e.Attribut != null ? card.AttributWuerfel(e.Attribut, wounded)
                          : null;
                if (chars == null || chars.Count == 0) continue;
                if (e.Typ != "O") continue;   // melee items never extend the
                var stats = Dice.BuildAttackStats(chars,   // runner's reach
                    e.Genauigkeit > 0 ? new List<string> { "+" + e.Genauigkeit + " Accuracy" } : null,
                    true, null, null);
                if (stats.AccGate > range) range = stats.AccGate;
            }
            return range;
        }

        /// <summary>Mobility bands exactly as tactical_hero_profiles/1
        /// band_semantics: 1 = speed <= 3, 2 = speed 4, 3 = speed >= 5.</summary>
        public static int MobilityTier(int tempo)
        {
            return tempo <= 3 ? 1 : tempo == 4 ? 2 : 3;
        }
    }
}
