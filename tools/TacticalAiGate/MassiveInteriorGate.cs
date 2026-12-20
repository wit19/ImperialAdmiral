using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TacticalAI.Core;

// P41b (card t_1b28a273; CONCEPT_massive_interior_v1.md v1.3 sections 5-H2,
// 9.4): zero-fixture live gate for the Massive interior law. Reads the REAL
// shipped dimensions.json, the REAL P41a census artifact
// (tools/massive_interior_crosswalk_candidates.json) and ONE real mission
// file (Core/CORE4.json) - it never touches the harness fixtures - and pins,
// against the shipped Core/InteriorLaw.cs crosswalk data table:
//   (1) census-vs-file equality: every census row is a data row of the law
//       table and vice versa (position + field equality - the table and the
//       census artifact can never drift silently);
//   (2) FAQ v4 enumeration completeness, fail-CLOSED (D2 "the mapping
//       verification stays fail-CLOSED"): all 137 enumerated interior
//       (expansion,side,id) triples resolve Banned and core 38/39 resolve
//       Open, every one of them found in dimensions.json and in the table -
//       an unmatched pair fails the build and is named;
//   (3) mapping verification: each row's candidate re-derives from the
//       shipped biome label by the D1 rule, and a signed ruling is only ever
//       a known status word (no shipped row is signed yet - the slot is
//       verified empty/consistent);
//   (4) the FAQ v4 enumeration gap + side-asymmetry guard: the tiles the
//       v4 text names NOT interior (Core 37A vs 37B, Hoth 21B/25B/27B/28B,
//       Twin 7B/10B/11B, Bespin 11A/12A, Empire 13A/14A, Lothal 2A/9A/10A)
//       must resolve Open BY THE ENUMERATION, never by biome guess;
//   (5) the four-state derivation on the REAL CORE4 map (a second compile
//       context of the same law the harness pins): Start Section Banned,
//       Hangar Banned, Warehouse Mixed, Clearing Open - the authored
//       indoor Massive case of the census section 6.
// The override-set runtime==census comparison (spec 5-H3/9.4) landed with
// P41c (card t_a2e54ec9): RunDpOverrideCensusEquality pins it BOTH direc-
// tions, RunMassiveFilterPins pins the filtered DP pools of the runtime
// rails (spec 4-D3-B v1.3) and RunSeamSourceContract pins the shipped
// seam/builder sources the fixture mirror reads - the Unity-side files
// (InteriorUnity.cs, the bridge block) are invisible to the harness, so
// THIS is where their law lines live.
public static class MassiveInteriorGate
{
    static readonly string App =
        RepoRoot.App;
    static readonly string Repo =
        RepoRoot.Root;

    static int fails;
    static int checks;
    static void Ok(string m) { checks++; Console.WriteLine("PASS interior: " + m); }
    static void Fail(string m) { fails++; Console.WriteLine("FAIL interior: " + m); }

    // D1/H1 candidate rule, mirrored 1:1 from tools/massive_interior_census.py
    // (OPEN_BIOMES / AMBIG_BIOMES / the Interior branch): biome LABELS are
    // evidence only - which is exactly why expansion rows never auto-ban.
    // Unknown labels are unresolved (AMBIGUOUS candidate) in the census; the
    // gate additionally names them, a new shipped label is a data event.
    static readonly HashSet<string> OpenLabels = new HashSet<string>(StringComparer.Ordinal)
    { "Streets", "Desert", "Plains", "Snow", "Ice", "Forest" };
    static readonly HashSet<string> AmbigLabels = new HashSet<string>(StringComparer.Ordinal)
    { "Halls", "Jabba", "Imperial", "None", "Menu" };
    const string InteriorLabel = "Interior";

    static readonly string[] Expansions = { "Core", "Twin", "Hoth", "Bespin", "Jabba", "Empire", "Lothal", "Other" };

    // Repin lane (like NeutralPreyGate's 'census' mode): prints the CURRENT
    // truth for the hand-pinned golden tables - FilterPoolPin rows, corpus
    // totals and the AuthoredOverridePin rows with the law word re-derived
    // by the probe engine. Run via: dotnet run --project ... gate.csproj --
    // dumppools. Paste the output over the pins when the LAW moves (never
    // to make a moved DP placement green - that is a real regression).
    public static void DumpPools()
    {
        List<InteriorDpProbe.MissionProbe> all;
        try { all = InteriorDpProbe.ProbeAll(); }
        catch (Exception e) { Console.WriteLine("dp probe fail-closed: " + e.Message); return; }
        var lines = new List<string>();
        int sumActive = 0, sumBannedActive = 0;
        foreach (var mp in all)
        {
            var bannedActive = mp.ActiveDps
                .Where(g => mp.Dps[g].Status == TileStatus.Banned)
                .OrderBy(g => g, StringComparer.Ordinal).ToList();
            sumActive += mp.ActiveDps.Count;
            sumBannedActive += bannedActive.Count;
            if (bannedActive.Count > 0)
                lines.Add(mp.Name + "|" + mp.ActiveDps.Count + "|" + bannedActive.Count + "|" +
                          string.Join(",", bannedActive));
        }
        Console.WriteLine("== FilterPoolPin (" + lines.Count + " rows, totals active=" + sumActive +
                          " bannedActive=" + sumBannedActive + ") ==");
        foreach (var l in lines) Console.WriteLine("        \"" + l + "\",");
        int sumBanned = all.Sum(m => m.BannedByDp.Count);
        Console.WriteLine("== totals: shippedDps=" + all.Sum(m => m.Dps.Count) +
                          " bannedMappedDps=" + sumBanned + " ==");
        var detail = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var mp in all)
            foreach (var p in mp.Authored)
            {
                var key = mp.Name.Replace(".json", "") + "|" + p.Channel + "|" + p.CardId + "|" + p.Dp;
                var dp = mp.Dps[p.Dp];
                detail[key] = (dp.TileRef ?? "") + "|" + dp.Kind + "|" +
                              (dp.Status == TileStatus.Banned ? "BANNED"
                               : dp.Status == TileStatus.Open ? "OPEN" : "NOT_BANNED");
            }
        Console.WriteLine("== AuthoredOverridePin repinned ==");
        foreach (var row in AuthoredOverridePin)
        {
            var c = row.Split('|');
            var key = c[0] + "|" + c[1] + "|" + c[2] + "|" + c[3];
            var got = detail.ContainsKey(key) ? detail[key] : "<missing>";
            var parts = got.Split('|');
            var word = parts.Length == 3 ? parts[2] : got;
            string pinWord = c[6];
            if (word == "BANNED") pinWord = "BANNED";
            else if (word == "OPEN") pinWord = "OPEN";
            else if (c[6] == "AMBIG_MIXED") pinWord = "AMBIG_MIXED";
            else pinWord = "UNKNOWN";
            Console.WriteLine("        \"" + c[0] + "|" + c[1] + "|" + c[2] + "|" + c[3] + "|" +
                              c[4] + "|" + c[5] + "|" + pinWord + "\",");
        }
    }

    public static void Run()
    {
        RunCensusVsFileAndRrLaw();
        RunCore4Sections();
        RunDpOverrideCensusEquality();
        RunMassiveFilterPins();
        RunSeamSourceContract();
        RunAnchorMaskContract();   // P41d (card t_59ba21ee): spec 9.3-2/9.3-3 seams + the two ui rails
        RunUsefulnessContract();   // P41e (card t_1f93d98d): spec 5-D3-C/C2 + 9.3-4 (predicate, one refund point, economy skip)
        RunKeywordLaneTranslation(); // P42 (PlayerFinale 15.11): translated keyword lanes vs the live laws
        RunAccuracyLaneTranslation(); // P42b (T. 15.11): the "+N Accuracy" pattern lane
        Console.WriteLine("MassiveInteriorGate: " + (fails == 0 ? "ALL PASS" : "FAILURES") +
                          " | checks=" + checks + " fails=" + fails);
        if (fails > 0) Environment.ExitCode = 1;
    }

    // ------------------------------------------------ keyword lane -------
    // P42 (T. PlayerFinale 15.11, EMPIRE1 in DE): the FULL language
    // overlays translate the printed keyword tokens ("Massive" -> DE
    // "Gewaltig", Ru "Огромный") and SetCardTranslations replaces the WHOLE
    // keywords list - so every live Keywords.Contains("Massive") law lost
    // its cards in a DE session and the interior filter saw zero massive
    // figures (the finale deployed AT-ST/AT-DP like small figures). The
    // bridge restores the canonical token next to the translated one
    // (TacticalAIBridge.ToRecord: KeywordLaneForms + the KeywordLaneDgIds
    // DG-id belts). This gate is the live audit, three directions:
    //   (1) CardData still prints EXACTLY the belt's id set per canonical
    //       (data drift fails here and forces the bridge belt review);
    //   (2) in every shipped overlay the union over {canonical + gate-side
    //       translated forms} equals the CardData set in BOTH directions
    //       (no leak onto other cards, no silent drop);
    //   (3) every form string of the gate-side table still appears, quoted,
    //       in the bridge source (each copy drifts, this names it).
    // Gate-side table is an INDEPENDENT copy - the audit must not trust
    // the implementation. Fr keeps the EN "Mobile" token (measured 15.11);
    // PL prints the gendered pair Mobilny/Mobilna whose UNION is the set.
    static readonly string[][] KeywordLaneAudit =
    {
        new[] { "Massive", "Gewaltig", "Massiva", "Descomunal", "Immense",
                "Massiccio", "Masywny", "Огромный" },
        new[] { "Mobile", "Beweglich", "Móvel", "Móvil", "Mobilità",
                "Mobilny", "Mobilna", "Подвижность" },
        new[] { "Reach", "Weitreichend", "Alcance", "Gran Alcance",
                "Allonge", "Portata", "Dystans", "Выпад" },
    };
    static readonly string[][] KeywordLaneBelt =
    {
        new[] { "Massive", "DG014", "DG025", "DG045", "DG046", "DG065", "DG073" },
        new[] { "Mobile", "DG011", "DG012", "DG013", "DG017", "DG018",
                "DG036", "DG037", "DG038", "DG076" },
        new[] { "Reach", "DG009", "DG010", "DG039", "DG040", "DG041", "DG045" },
    };

    // The Ru/allies.json overlay prints "\'" (measured 15.11: 2 occurrences)
    // - invalid JSON that the RUNTIME engine (Unity Newtonsoft) accepts by
    // dropping the backslash. Language-lane reads mirror THAT leniency (the
    // audit reads what the game reads); the strict TcRule-only engine stays
    // the mission-data/census law and is untouched.
    static readonly Regex BadEscapeRule = new Regex("\\\\(?![\"\\\\/bfnrtu])");
    static object ReadLenientJsonFile(string path)
    {
        var text = File.ReadAllText(path);
        return Json.Parse(TcRule.Replace(BadEscapeRule.Replace(text, ""), "$1"));
    }

    static HashSet<string> CardIdsWithKeyword(string canonical)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lane in new[] { "enemies", "villains", "allies", "heroes" })
        {
            foreach (var cRaw in Json.AsList(ReadJsonFile(
                App + "/Assets/Resources/CardData/" + lane + ".json")))
            {
                var c = Json.AsDict(cRaw);
                var kw = Json.Get(Json.AsDict(c), "keywords", null);
                if (kw == null) continue;
                foreach (var kRaw in Json.AsList(kw))
                    if ((string)kRaw == canonical)
                    { ids.Add(Json.AsStr(Json.Get(c, "id", ""))); break; }
            }
        }
        return ids;
    }

    static HashSet<string> OverlayIdsWithAnyForm(string langDir, string[] forms)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lane in new[] { "enemies", "villains", "allies", "heroes" })
        {
            var path = Path.Combine(langDir, "DeploymentGroups", lane + ".json");
            if (!File.Exists(path)) continue;
            foreach (var cRaw in Json.AsList(ReadLenientJsonFile(path)))
            {
                var c = Json.AsDict(cRaw);
                var kw = Json.Get(c, "keywords", null);
                if (kw == null) continue;
                foreach (var kRaw in Json.AsList(kw))
                {
                    var k = kRaw as string;
                    if (k == null) continue;
                    foreach (var f in forms)
                        if (k == f) { ids.Add(Json.AsStr(Json.Get(c, "id", ""))); break; }
                }
            }
        }
        return ids;
    }

    static void RunKeywordLaneTranslation()
    {
        var bridge = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/TacticalAIBridge.cs");
        var langRoot = Path.Combine(InteriorDpProbe.DataRoot(), "ImperialCommander2",
                                    "Assets", "Resources", "Languages");
        var langs = Directory.GetDirectories(langRoot);
        Array.Sort(langs, StringComparer.Ordinal);
        foreach (var lane in KeywordLaneAudit)
        {
            string canonical = lane[0];
            // (1) CardData set == belt
            var want = CardIdsWithKeyword(canonical);
            string[] beltIds = KeywordLaneBelt.First(r => r[0] == canonical).Skip(1).ToArray();
            var belt = new HashSet<string>(beltIds, StringComparer.Ordinal);
            if (!want.SetEquals(belt))
                Fail("P42 keyword lane: CardData '" + canonical + "' set " +
                     string.Join(",", want.OrderBy(x => x)) + " != bridge belt " +
                     string.Join(",", belt.OrderBy(x => x)) +
                     " - data drifted, review KeywordLaneDgIds in the bridge");
            else Ok("P42 keyword lane: CardData '" + canonical + "' == belt (" + belt.Count + " ids)");
            // (2) every overlay: union(canonical + forms) == CardData set
            foreach (var dir in langs)
            {
                var leaf = Path.GetFileName(dir);
                var got = OverlayIdsWithAnyForm(dir, lane);
                if (!got.SetEquals(want))
                {
                    var extra = got.Except(want).OrderBy(x => x, StringComparer.Ordinal);
                    var miss = want.Except(got).OrderBy(x => x, StringComparer.Ordinal);
                    Fail("P42 keyword lane: " + leaf + "/" + canonical + " prints on " +
                         string.Join(",", extra) + " it must not, misses " +
                         string.Join(",", miss) + " (forms: " + string.Join("|", lane.Skip(1)) + ")");
                }
                else Ok("P42 keyword lane: " + leaf + "/" + canonical + " union == CardData set (" + want.Count + ")");
            }
            // (3) the bridge source still carries every form, quoted
            for (int t = 1; t < lane.Length; t++)
            {
                if (bridge.IndexOf("\"" + lane[t] + "\"", StringComparison.Ordinal) < 0)
                    Fail("P42 keyword lane: the bridge table lost the form '" + lane[t] +
                         "' of '" + canonical + "' (gate table vs bridge drift)");
                else Ok("P42 keyword lane: bridge carries '" + lane[t] + "'");
            }
            // belt ids in the bridge, quoted
            foreach (var id in beltIds)
                if (bridge.IndexOf("\"" + id + "\"", StringComparison.Ordinal) < 0)
                    Fail("P42 keyword lane: the bridge belt lost " + id + " for " + canonical);
        }
    }

    // ------------------------------------------------ accuracy lane ------
    // P42b (T. 15.11): the "+N Accuracy" pattern lane. KwAcc/SurgeAcc
    // (Core/Dice.cs) read hit-probability bonuses from tokens, and the
    // overlays translate the WORD ("+2 Zielsicherheit", "+1 de Precisão",
    // "+2 к точности", ...). The bridge normalizes (TacticalAIBridge
    // AccPhraseRx + the A026 lane belt); this audit mirrors that runtime
    // and asserts, per card and per language:
    //   facts(CardData printed) == facts(overlay lane after bridge
    //   normalization)  - both directions (missing AND stray facts),
    //   plus a leak scan (an accuracy form printed on a card that has no
    //   accuracy fact at all), plus the bridge still carries every form.
    // kw lane = SUM (KwAcc sums per token), surge lane = sorted multiset
    // (SurgeAcc maxes - multiset equality is the stronger statement).
    static readonly Regex AccLaneFormRx = new Regex(
        @"\+\s*(\d+)\s*(?:Zielsicherheit|de\ Precisão|Precisión|Précision|Precisione|Nauwkeurigheid|nauwkeurig|celności|к точности)(?!\p{L})",
        RegexOptions.IgnoreCase);
    static readonly Regex AccLaneLitRx = new Regex(@"\+(\d+)\s*Accuracy", RegexOptions.IgnoreCase);
    // bridge belt mirror (keep in lockstep with TacticalAIBridge ToRecord):
    // id -> canonical tokens restored when the language lane is clobbered.
    static readonly string[][] AccuracyLaneBelt =
    {
        new[] { "A026", "+1 Accuracy", "Pierce 1" },
    };

    class AccFacts
    {
        public int KwSum;
        public readonly List<int> Surge = new List<int>();
        public bool Any { get { return KwSum != 0 || Surge.Count > 0; } }
        public string Print()
        {
            var s = "kw=" + KwSum + " sg=[" + string.Join(",", Surge) + "]";
            return s;
        }
    }

    // one card's accuracy facts: literal-EN token OR translated form.
    // Set semantics mirror the bridge runtime exactly: normalization
    // appends a canonical "+N Accuracy" only while it is not already in
    // the lane (literal OR earlier canonical), so every distinct printed
    // accuracy fact is counted ONCE no matter which language prints it.
    // The belt is a runtime correction of the LANGUAGE lane - it applies
    // to the overlay side only; CardData is the untouched printed fact.
    static AccFacts AccFactsOf(string id, List<object> kws, List<object> sgs, bool belt)
    {
        var f = new AccFacts();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new List<string>();
        if (belt)
            foreach (var beltRow in AccuracyLaneBelt)
                if (beltRow[0] == id)
                    for (int t = 1; t < beltRow.Length; t++) pending.Add(beltRow[t]);
        if (kws != null) pending.AddRange(kws.OfType<string>());
        foreach (var k in pending)
        {
            var m = AccLaneLitRx.Match(k);
            if (!m.Success) m = AccLaneFormRx.Match(k);
            if (!m.Success) continue;
            if (seen.Add("+" + m.Groups[1].Value + " Accuracy")) f.KwSum += int.Parse(m.Groups[1].Value);
        }
        if (sgs != null)
        {
            var seenS = new HashSet<string>(StringComparer.Ordinal);
            var pendingS = new List<string>(sgs.OfType<string>());
            foreach (var s0 in pendingS)
            {
                // the canonical line the bridge appends for a translated
                // surge (translated part -> "Accuracy"); literal lines
                // enter the set as-is.
                var m = AccLaneLitRx.Match(s0);
                var canon = m.Success ? s0
                    : (AccLaneFormRx.IsMatch(s0) ? AccLaneFormRx.Replace(s0, "+$1 Accuracy", 1) : null);
                if (canon == null || !seenS.Add(canon)) continue;
                var m2 = AccLaneLitRx.Match(canon);
                if (m2.Success) f.Surge.Add(int.Parse(m2.Groups[1].Value));
            }
            f.Surge.Sort();
        }
        return f;
    }

    static Dictionary<string, AccFacts> AccLoad(string baseDir, bool overlay, string leaf)
    {
        var map = new Dictionary<string, AccFacts>(StringComparer.Ordinal);
        foreach (var laneName in new[] { "enemies", "villains", "allies", "heroes" })
        {
            var path = overlay ? Path.Combine(baseDir, "DeploymentGroups", laneName + ".json")
                               : Path.Combine(App + "/Assets/Resources/CardData", laneName + ".json");
            if (!File.Exists(path)) continue;
            var raw = overlay ? ReadLenientJsonFile(path) : ReadJsonFile(path);
            foreach (var cRaw in Json.AsList(raw))
            {
                var c = Json.AsDict(cRaw);
                string id = Json.AsStr(Json.Get(c, "id", ""));
                if (id == "") continue;
                map[id] = AccFactsOf(id,
                    Json.Get(c, "keywords", null) as List<object>,
                    Json.Get(c, "surges", null) as List<object>, overlay);
            }
        }
        return map;
    }

    static void RunAccuracyLaneTranslation()
    {
        var bridge = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/TacticalAIBridge.cs");
        // forms + belt must still live in the bridge (gate-vs-bridge drift)
        foreach (var form in new[] { "Zielsicherheit", "Precisão", "Précision", "Precisione",
                                     "Nauwkeurigheid", "nauwkeurig", "celności", "к точности" })
            if (bridge.IndexOf(form, StringComparison.Ordinal) < 0)
                Fail("P42b accuracy lane: the bridge AccPhraseRx lost the form '" + form + "'");
        foreach (var belt in AccuracyLaneBelt)
            for (int t = 1; t < belt.Length; t++)
                if (bridge.IndexOf("\"" + belt[t] + "\"", StringComparison.Ordinal) < 0)
                    Fail("P42b accuracy lane: the bridge belt lost '" + belt[t] + "' for " + belt[0]);
        var cardData = AccLoad(null, false, null);
        var want = cardData.Where(kv => kv.Value.Any).ToDictionary(kv => kv.Key, kv => kv.Value);
        Ok("P42b accuracy lane: CardData prints accuracy facts on " + want.Count + " cards");
        var langRoot = Path.Combine(InteriorDpProbe.DataRoot(), "ImperialCommander2",
                                    "Assets", "Resources", "Languages");
        var langs = Directory.GetDirectories(langRoot);
        Array.Sort(langs, StringComparer.Ordinal);
        foreach (var dir in langs)
        {
            var leaf = Path.GetFileName(dir);
            var got = AccLoad(dir, true, leaf);
            var problems = new List<string>();
            foreach (var kv in want)
            {
                AccFacts g;
                if (!got.TryGetValue(kv.Key, out g)) continue;   // partial overlay: runtime keeps EN
                if (g.Print() != kv.Value.Print())
                    problems.Add(kv.Key + " CardData " + kv.Value.Print() + " vs overlay " + g.Print());
            }
            foreach (var kv in got)
                if (kv.Value.Any && !want.ContainsKey(kv.Key))
                    problems.Add(kv.Key + " overlay prints " + kv.Value.Print() + " with no CardData fact");
            if (problems.Count > 0)
                Fail("P42b accuracy lane: " + leaf + ": " + string.Join(" | ", problems.Take(6)) +
                     (problems.Count > 6 ? " (+" + (problems.Count - 6) + " more)" : "") +
                     " - overlay accuracy facts drifted from CardData (belt/forms in TacticalAIBridge)");
            else Ok("P42b accuracy lane: " + leaf + " == CardData (" + want.Count + " fact cards)");
        }
    }

    // ------------------------------------------------ census vs file -------
    // The shipped dimensions.json carries a trailing comma before the final
    // ']' (measured: exactly one, array end) that MiniJson (correctly)
    // rejects. tools/massive_interior_census.py strips `,` before '}'/']'
    // with the same regex when it loads the file - the gate mirrors THAT
    // rule, so gate and census always read the identical descriptor set
    // (data-exists law: the two engines parse one way).
    static readonly Regex TcRule = new Regex(",\\s*([}\\]])");
    static object ReadJsonFile(string path)
    {
        var text = File.ReadAllText(path);
        return Json.Parse(TcRule.Replace(text, "$1"));
    }

    static Dictionary<string, Dictionary<int, string[]>> LoadDims()
    {
        var dims = new Dictionary<string, Dictionary<int, string[]>>(StringComparer.Ordinal);
        var dimList = Json.AsList(ReadJsonFile(App + "/Assets/Resources/dimensions.json"));
        foreach (var dRaw in dimList)
        {
            var d = Json.AsDict(dRaw);
            string exp = Json.AsStr(Json.Get(d, "expansion", "Core"));
            int id = Json.AsInt(Json.Get(d, "id", 0L));
            // census loader law (massive_interior_census.py: `e.get(biome) or
            // "None"`): missing AND empty-string labels both read "None"
            string[] biomes = { OrNone(Json.Get(d, "biomeA", null)), OrNone(Json.Get(d, "biomeB", null)) };
            Dictionary<int, string[]> byId;
            if (!dims.TryGetValue(exp, out byId)) { byId = new Dictionary<int, string[]>(); dims[exp] = byId; }
            byId[id] = biomes;
        }
        return dims;
    }

    static string OrNone(object v)
    {
        var s = v as string;
        return string.IsNullOrEmpty(s) ? "None" : s;
    }

    static void RunCensusVsFileAndRrLaw()
    {
        // 1. load the shipped dimensions.json (real data, MiniJson tolerates
        //    the repo trailing-comma flavour)
        Dictionary<string, Dictionary<int, string[]>> dims;
        try
        {
            dims = LoadDims();
        }
        catch (Exception e) { Fail("dimensions.json unreadable: " + e.Message); return; }
        int dimCount = 0;
        foreach (var kv in dims) dimCount += kv.Value.Count;
        Ok("dimensions.json parsed (" + dimCount + " tile descriptors)");

        // 2. load the P41a census artifact (the H1 verification table)
        List<object> censusRows;
        try
        {
            var cen = Json.AsDict(ReadJsonFile(Repo + "/tools/massive_interior_crosswalk_candidates.json"));
            var schema = Json.AsStr(Json.Get(cen, "schema", ""));
            if (schema == "wa.massive_crosswalk/1") Ok("census artifact schema wa.massive_crosswalk/1");
            else Fail("census artifact schema is '" + schema + "', expected wa.massive_crosswalk/1");
            censusRows = Json.AsList(Json.Get(cen, "rows", null));
        }
        catch (Exception e) { Fail("census artifact unreadable: " + e.Message); return; }

        // 3. census-vs-file equality (the hop's core pin): the law table is
        //    the census table, row by row, field by field, in census order.
        var lawRows = InteriorLaw.CrosswalkRows;
        if (lawRows.Length != censusRows.Count)
        {
            Fail("law table rows=" + lawRows.Length + " != census rows=" + censusRows.Count);
            return;
        }
        Ok("law table row count == census row count (" + lawRows.Length + ")");
        int drift = 0, signed = 0, candErr = 0;
        for (int i = 0; i < censusRows.Count; i++)
        {
            var c = Json.AsDict(censusRows[i]);
            var r = lawRows[i];
            string cExp = Json.AsStr(c["expansion"]);
            string cId = ((long)Json.AsLong(c["tileID"])).ToString();
            string cSide = Json.AsStr(c["side"]);
            string cBiome = Json.AsStr(c["biome"]);
            string cCand = Json.AsStr(c["candidate_status"]);
            bool cRr = Json.AsBool(c["rr_enumerated"]);
            object cRulingRaw = Json.Get(c, "t_ruling", null);
            string cRuling = cRulingRaw == null ? "" : Json.AsStr(cRulingRaw);
            string where = cExp + cId + cSide;
            if (r.Expansion != cExp || r.TileId != cId || r.Side != cSide ||
                r.Biome != cBiome || r.Candidate != cCand || r.RrEnumerated != cRr ||
                r.Ruling != cRuling)
            {
                drift++;
                Fail("file row " + i + " differs from census: law(" + r.Expansion + "," + r.TileId +
                     "," + r.Side + "," + r.Biome + "," + r.Candidate + "," + r.RrEnumerated +
                     ",\"" + r.Ruling + "\") vs census(" + cExp + "," + cId + "," + cSide + "," +
                     cBiome + "," + cCand + "," + cRr + ",\"" + cRuling + "\")");
            }
            // mapping verification (fail-closed): the candidate re-derives
            // from the shipped biome label by the D1 rule
            string expected;
            if (RrInterior(cExp, cSide, (int)Json.AsLong(c["tileID"]))) expected = "BANNED";
            else if (RrExterior(cExp, cSide, (int)Json.AsLong(c["tileID"]))) expected = "OPEN";
            else if (RrCovers(cExp)) expected = "OPEN";   // FAQ v4 closure sentence
            else if (cBiome == InteriorLabel) expected = "BANNED_CANDIDATE";
            else if (OpenLabels.Contains(cBiome)) expected = "OPEN";
            else if (AmbigLabels.Contains(cBiome)) expected = "AMBIGUOUS";
            else expected = "AMBIGUOUS";   // census law: unknown label -> unresolved candidate
            if (!OpenLabels.Contains(cBiome) && !AmbigLabels.Contains(cBiome) &&
                cBiome != InteriorLabel && !cRr)
            {
                // the shipped data grew a label neither law addresses - the
                // read is honest (AMBIGUOUS above) but the event is named.
                candErr++;
                Fail(where + ": shipped biome '" + cBiome + "' is a NEW label - the census reads it " +
                     "AMBIGUOUS, a rulebook row must classify it (spec section 7)");
            }
            else if (cCand != expected)
            {
                candErr++;
                Fail(where + ": census candidate " + cCand + " != D1 rule re-derivation " + expected);
            }
            // signature slot integrity (no shipped row is signed yet):
            if (cRuling != "")
            {
                signed++;
                if (cRuling != "BANNED" && cRuling != "OPEN" && cRuling != "AMBIGUOUS")
                {
                    Fail(where + ": t_ruling '" + cRuling + "' is not a status word");
                }
            }
        }
        if (drift == 0) Ok("census-vs-file equality: all " + lawRows.Length + " rows field-identical, same order");
        if (candErr == 0) Ok("mapping verification: every candidate re-derives from the shipped biome label (D1 rule)");
        if (signed == 0) Ok("signature slot: no shipped row signed yet (FAQ v4 enumerates every shipped row; the slot covers future expansions only)");
        else Ok("signature slot: " + signed + " signed row(s), every ruling a known status word");

        // 4. FAQ v4 enumeration completeness - fail-CLOSED, unmatched pairs
        //    named. 137 interior (expansion, side, id) triples plus the 4
        //    explicit-exterior core 38/39 sides: every enumerated pair must
        //    be in dimensions.json AND in the shipped law table AND resolve
        //    the pinned status through InteriorLaw with the enumeration
        //    reason. A hole in the enumeration is a law-free Massive tile -
        //    the one thing the law refuses to ship.
        int unmatched = 0, wrong = 0, checked_ = 0;
        foreach (var pr in RrInteriorPairs)
        {
            string exp = pr.Item1, side = pr.Item2; int id = pr.Item3;
            string where = exp + side + id;
            Dictionary<int, string[]> ex;
            string biome = "None";
            bool inDims = dims.TryGetValue(exp, out ex) && ex.ContainsKey(id);
            if (inDims) biome = ex[id][side == "A" ? 0 : 1];
            CrosswalkRow row;
            bool inTable = InteriorLaw.TryRow(exp, id.ToString(), side, out row);
            string reason;
            var st = InteriorLaw.StatusForTile(exp, id.ToString(), side, biome, out reason);
            checked_++;
            if (!inDims || !inTable || row.Biome != biome || reason != InteriorLaw.ReasonRrPin)
            {
                unmatched++;
                Fail("unmatched FAQ v4 interior pair " + where + ": in dimensions.json=" + inDims +
                     ", in law table=" + inTable + " (D2: mapping verification fails the build)");
            }
            else if (st != TileStatus.Banned)
            {
                wrong++;
                Fail("interior pair " + where + " resolves " + st + " through InteriorLaw, FAQ v4 text says Banned");
            }
        }
        foreach (var side in new[] { "A", "B" })
            foreach (int id in new[] { 38, 39 })
            {
                string where = "Core" + side + id;
                Dictionary<int, string[]> core;
                string biome = "None";
                bool inDims = dims.TryGetValue("Core", out core) && core.ContainsKey(id);
                if (inDims) biome = core[id][side == "A" ? 0 : 1];
                CrosswalkRow row;
                bool inTable = InteriorLaw.TryRow("Core", id.ToString(), side, out row);
                string reason;
                var st = InteriorLaw.StatusForTile("Core", id.ToString(), side, biome, out reason);
                checked_++;
                if (!inDims || !inTable || row.Biome != biome)
                {
                    unmatched++;
                    Fail("unmatched explicit-exterior pair " + where + ": in dimensions.json=" + inDims +
                         ", in law table=" + inTable);
                }
                else if (st != TileStatus.Open)
                {
                    wrong++;
                    Fail("explicit-exterior pair " + where + " resolves " + st + ", RRG text says Open");
                }
            }
        if (unmatched == 0) Ok("FAQ v4 enumeration: all " + checked_ + " enumerated (expansion,side,id) pairs found in dimensions.json AND the law table (fail-closed)");
        if (wrong == 0) Ok("FAQ v4 enumeration: 137 interior pairs resolve Banned, core 38/39 both sides resolve Open through InteriorLaw");

        // 5. the enumeration gap + asymmetry guard: tiles the FAQ v4 text
        //    names NOT interior although their data or old guesses said
        //    otherwise. The side asymmetry (Core 37A open vs 37B interior)
        //    and every printed gap must resolve Open by the enumeration
        //    reason - a side-blind rule or a biome-guess regression trips
        //    here, not in production.
        string[,] gapRows =
        {
            { "Core", "37", "A" },     // FAQ v4 asymmetry: forest exterior
            { "Hoth", "21", "B" },     // printed gap, named SNOW
            { "Hoth", "25", "B" }, { "Hoth", "27", "B" }, { "Hoth", "28", "B" },
            { "Twin", "7", "B" }, { "Twin", "10", "B" }, { "Twin", "11", "B" },
            { "Bespin", "11", "A" }, { "Bespin", "12", "A" },
            { "Empire", "13", "A" }, { "Empire", "14", "A" },   // printed gap, CITY
            { "Lothal", "2", "A" }, { "Lothal", "9", "A" }, { "Lothal", "10", "A" }, // printed gap, FOREST
        };
        int gapOk = 0;
        for (int g = 0; g < gapRows.GetLength(0); g++)
        {
            string exp = gapRows[g, 0], idS = gapRows[g, 1], side = gapRows[g, 2];
            CrosswalkRow row;
            if (!InteriorLaw.TryRow(exp, idS, side, out row))
            { Fail("enumeration-gap guard: " + exp + side + idS + " missing from the law table"); continue; }
            string reason;
            var st = InteriorLaw.StatusForTile(exp, idS, side, row.Biome, out reason);
            if (st != TileStatus.Open || reason != InteriorLaw.ReasonRrPin)
                Fail("enumeration-gap guard: " + exp + side + idS + " resolves " + st +
                     " (" + reason + ") - must be Open pinned by the FAQ v4 closure sentence");
            else gapOk++;
        }
        if (gapOk == gapRows.GetLength(0))
            Ok("enumeration-gap guard: all " + gapOk + " named gap/asymmetry tiles (Core 37A, Hoth 21B/25B/27B/28B, Twin 7B/10B/11B, Bespin 11A/12A, Empire 13A/14A, Lothal 2A/9A/10A) resolve Open by law, not by guess");
        // and the interior side of the asymmetry:
        {
            CrosswalkRow row; string reason;
            if (InteriorLaw.TryRow("Core", "37", "B", out row))
            {
                var st = InteriorLaw.StatusForTile("Core", "37", "B", row.Biome, out reason);
                if (st != TileStatus.Banned || reason != InteriorLaw.ReasonRrPin)
                    Fail("enumeration-gap guard: Core37B resolves " + st + " - FAQ v4 lists 19B-37B interior (side asymmetry broken)");
                else Ok("enumeration-gap guard: Core37B resolves Banned - the 37A/37B side asymmetry holds");
            }
            else Fail("enumeration-gap guard: Core37B missing from the law table");
        }
    }

    // Independent FAQ v4 copy for the gate (the gate must not trust the
    // implementation's copy): interior ranges/singles (expansion, side,
    // lo, hi) exactly per the official FFG FAQ v4 TERRAIN enumeration,
    // side-exact; explicit exterior = RRG core 38/39; closure sentence
    // covers every shipped tile not listed interior.
    static readonly Tuple<string, string, int, int>[] RrInteriorSpec =
    {
        Tuple.Create("Core", "A", 19, 36), Tuple.Create("Core", "B", 19, 37),
        Tuple.Create("Hoth", "B", 1, 20), Tuple.Create("Hoth", "B", 22, 24),
        Tuple.Create("Twin", "A", 1, 7), Tuple.Create("Twin", "B", 1, 3),
        Tuple.Create("Bespin", "A", 1, 10), Tuple.Create("Bespin", "B", 1, 12),
        Tuple.Create("Jabba", "A", 2, 2), Tuple.Create("Jabba", "A", 7, 7),
        Tuple.Create("Jabba", "A", 10, 10), Tuple.Create("Jabba", "A", 13, 13),
        Tuple.Create("Jabba", "A", 15, 15), Tuple.Create("Jabba", "A", 17, 17),
        Tuple.Create("Jabba", "B", 1, 2), Tuple.Create("Jabba", "B", 5, 5),
        Tuple.Create("Jabba", "B", 7, 7), Tuple.Create("Jabba", "B", 9, 13),
        Tuple.Create("Jabba", "B", 15, 15), Tuple.Create("Jabba", "B", 17, 17),
        Tuple.Create("Empire", "A", 1, 12), Tuple.Create("Empire", "A", 15, 18),
        Tuple.Create("Lothal", "A", 1, 1), Tuple.Create("Lothal", "A", 3, 8),
        Tuple.Create("Lothal", "A", 11, 12),
        Tuple.Create("Lothal", "B", 3, 3), Tuple.Create("Lothal", "B", 8, 8),
        Tuple.Create("Lothal", "B", 11, 11),
    };

    static bool RrCovers(string exp)
    {
        foreach (var s in RrInteriorSpec) if (s.Item1 == exp) return true;
        return false;
    }

    static bool RrInterior(string exp, string side, int id)
    {
        foreach (var s in RrInteriorSpec)
            if (s.Item1 == exp && s.Item2 == side && id >= s.Item3 && id <= s.Item4)
                return true;
        return false;
    }

    static bool RrExterior(string exp, string side, int id)
    {
        return exp == "Core" && (id == 38 || id == 39);
    }

    static readonly System.Collections.Generic.IEnumerable<Tuple<string, string, int>> RrInteriorPairs = BuildRrInteriorPairs();

    static System.Collections.Generic.IEnumerable<Tuple<string, string, int>> BuildRrInteriorPairs()
    {
        var seen = new System.Collections.Generic.HashSet<string>();
        foreach (var s in RrInteriorSpec)
            for (int id = s.Item3; id <= s.Item4; id++)
                if (seen.Add(s.Item1 + "|" + s.Item2 + "|" + id))
                    yield return Tuple.Create(s.Item1, s.Item2, id);
    }

    // ------------------------------------------------ CORE4 four-state -----
    static void RunCore4Sections()
    {
        Dictionary<string, Dictionary<int, string[]>> dims;
        try
        {
            dims = LoadDims();
        }
        catch (Exception e) { Fail("dimensions.json unreadable for the CORE4 read: " + e.Message); return; }
        Dictionary<string, object> mission;
        try
        {
            // shipped shape: one mission OBJECT (census load_mission law)
            mission = Json.AsDict(ReadJsonFile(App + "/Assets/Resources/SagaMissions/Core/CORE4.json"));
        }
        catch (Exception e) { Fail("CORE4.json unreadable: " + e.Message); return; }

        var secs = (List<object>)Json.Get(mission, "mapSections", new List<object>());
        if (secs.Count != 4)
        {
            Fail("CORE4 mapSections count=" + secs.Count + ", expected 4 (census section 4)");
            return;
        }
        var wantByName = new Dictionary<string, SectionStatusT>(StringComparer.Ordinal)
        {
            { "Start Section", SectionStatusT.Banned },          // pure interior room of the authored Weiss/AT-ST
            { "Section 2 - Hangar", SectionStatusT.Banned },      // FAQ v4: every Hangar tile is listed interior (19..36/37B) - the old Mixed came from the 37B UNKNOWN hole the v4 list closes
            { "Section 3 - Warehouse", SectionStatusT.Mixed },
            { "Section 4 - Clearing", SectionStatusT.Open }      // core outdoor tiles - exterior by the v4 closure sentence, no forensic line needed
        };
        foreach (var sRaw in secs)
        {
            var s = Json.AsDict(sRaw);
            string name = Json.AsStr(Json.Get(s, "name", "?"));
            var tiles = new List<TileStatus>();
            bool anyAmbig = false;
            foreach (var tRaw in Json.AsList(Json.Get(s, "mapTiles", new List<object>())))
            {
                var t = Json.AsDict(tRaw);
                int ei = (int)Json.AsLong(Json.Get(t, "expansion", 0L));
                if (ei < 0 || ei >= Expansions.Length)
                {
                    // census loader guard (massive_interior_census.py names the
                    // bad index instead of dying): fail the check, keep the run
                    Fail("CORE4 tile carries unknown expansion index " + ei + " - shipped data changed shape");
                    continue;
                }
                string exp = Expansions[ei];
                string tileId = Json.AsStr(Json.Get(t, "tileID", ""));
                string side = InteriorLaw.NormalizeSide((string)Json.Get(t, "tileSide", "A"));
                // pass the SHIPPED biome from dimensions.json - the four-state
                // read is driven by real data, not by an assumed label
                string biome = "None";
                Dictionary<int, string[]> byId;
                int tid;
                if (int.TryParse(tileId, out tid) && dims.TryGetValue(exp, out byId))
                {
                    string[] bs;
                    if (byId.TryGetValue(tid, out bs)) biome = bs[side == "A" ? 0 : 1];
                }
                string reason;
                var st = InteriorLaw.StatusForTile(exp, tileId, side, biome, out reason);
                tiles.Add(st);
                if (st == TileStatus.Ambiguous) anyAmbig = true;
            }
            var got = InteriorLaw.SectionStatus(tiles);
            SectionStatusT want;
            if (!wantByName.TryGetValue(name, out want))
            {
                Fail("CORE4 unknown section name '" + name + "' - the shipped map changed under the gate");
                continue;
            }
            if (got != want) Fail("CORE4 section '" + name + "' derives " + got + ", expected " + want);
            else Ok("CORE4 section '" + name + "' derives " + got + " (tiles=" + tiles.Count + ")");
            bool foreExpected = anyAmbig || tiles.Count == 0;
            bool foreGot = InteriorLaw.SectionNeedsAmbiguousForensic(tiles);
            if (foreGot != foreExpected)
                Fail("CORE4 section '" + name + "' forensic=" + foreGot + ", expected " + foreExpected);
        }
    }

    // ---------------- P41c: D6 override set == census set (spec 9.4 last ----
    // ---------------- bullet; controller note from P41b-QA, card t_a2e54ec9) -
    // THE equality the whole interior law builds on, in BOTH directions: the
    // InteriorDpProbe (a third, independent C# engine over the shipped mission
    // files + CardData, mirroring every authored-channel rule of the Python
    // census incl. sentinel lanes, the Active-spot editor-leftover rule and
    // the custom-lane authored keywords) must derive EXACTLY the census
    // section 6 override rows - a row the probe finds but the census does not
    // (or vice versa) fails the build and is NAMED. The 22 rows below are
    // hand-pinned from the P41a census run (docs/MASSIVE_interior_census.md
    // section 6, reviewed once - the wantByName discipline of this gate
    // family). Columns: mission|channel|cardID|dpGuid|tile|dp_kind|pinned.
    static readonly string[] AuthoredOverridePin =
    {
        "CORE1|event6|DG073|2252d135-34c0-437b-b7fc-4c850c6c3f24|Core14A|section|OPEN",
        "CORE11|event6|DG014|9eda6375-5593-488d-9833-572a5104767f|Core2A|single|OPEN",
        "CORE13|initial|DG014|67a37723-c6ab-438b-a4b8-60740ff43637|Core6A|status_uniform|OPEN",
        "CORE16|event6|DG014|dd42f18e-e47b-4665-a0bf-0b4616624a14|Core4A|single|OPEN",
        "CORE4|event21|fbc990e4-bb60-4996-9471-1c83ec228930|1390e70b-96fc-4759-a422-129c5eb175cd|Core19A|single|BANNED",
        "CORE4|event6|DG073|1390e70b-96fc-4759-a422-129c5eb175cd|Core19A|single|BANNED",
        "CORE4|event6|DG073|5259f0cc-9c65-4885-bf33-5a9b15aa78a2|Core2B|single|OPEN",
        "EMPIRE1|event6|DG046|03dd838d-6ff6-4f89-a742-d64765178338|Empire1B|status_uniform|OPEN",
        "EMPIRE13|event6|DG046|a8142ab6-52dc-43a9-8ed5-872cdf85a9a2|Empire8B|status_uniform|OPEN",
        "EMPIRE4|event6|DG046|ded513cc-509e-4eb2-8c4a-2e29c559bcf2|Empire1B|status_uniform|OPEN",
        "HOTH1|event21|88e2c662-66f1-4817-99c6-44d2dd36653e|57260ede-8508-43a0-aadb-3d1c46ef1cff|Hoth2A|status_uniform|OPEN",
        "HOTH4|event6|DG025|e0d55fc0-2bce-4d74-a5a2-f0429c5fe941|Hoth20A|single|OPEN",
        "HOTH8|event6|DG014|2bbe3a60-59f3-4744-b0f1-f7be8d56de16|Hoth20A|single|OPEN",
        "HOTH8|event6|DG025|ef12143f-4674-41d9-ba04-2cf57310cf5c|Hoth5A|status_uniform|OPEN",
        "JABBA11|event6|DG045|08528482-2f97-499b-b187-b994e0562bcb|Jabba4A|single|OPEN",
        "JABBA12|event6|DG045|1a803129-7fa5-4d3a-8209-0346417b4ef1||ambiguous_mixed|AMBIG_MIXED",
        "JABBA16|event6|DG045|b47c341a-d8ec-41a3-8aeb-4c4bda7b8a61|Core16A|single|OPEN",
        "JABBA9|event6|DG045|1b951ae3-9291-4a3a-980f-a1926fc87f61|Jabba3B|single|OPEN",
        "OTHER16|event6|DG073|bde8faad-b2f6-4b5e-81a8-02f44626ac31|Core6A|single|OPEN",
        "OTHER2|event6|DG014|7c932f59-9f05-4517-aa26-070303a417ec|Jabba8B|single|OPEN",
        "OTHER25|event6|DG065|45d23632-7360-4164-bfda-5bc09be0f3b4|Core15B|single|OPEN",
        "OTHER25|event6|DG065|da91186d-606b-46ff-b8d2-06dac5a2fb10|Twin4B|status_uniform|OPEN",
    };

    // The builder-lane registration outcome over those rows (InteriorUnity's
    // exact RegisterAuthored path through the shipped law): ONLY the two
    // VERIFIED-BANNED (RR-pinned Core19A) rows lift; every other authored row
    // lands as override_unverified (D6 v1.3 fail-CLOSED - a lifted ban would
    // mean the law read Banned where the census says no ban).
    static readonly string[] RegisteredPin =
    {
        "CORE4.json:DG073:1390e70b-96fc-4759-a422-129c5eb175cd",
        "CORE4.json:fbc990e4-bb60-4996-9471-1c83ec228930:1390e70b-96fc-4759-a422-129c5eb175cd",
    };

    static void RunDpOverrideCensusEquality()
    {
        List<InteriorDpProbe.MissionProbe> all;
        try { all = InteriorDpProbe.ProbeAll(); }
        catch (Exception e) { Fail("dp probe fail-closed: " + e.Message); return; }
        Ok("dp probe: all " + all.Count + " shipped missions walked fail-closed");
        if (all.Count != 138) Fail("mission count " + all.Count + " != 138 shipped");

        // ---- direction 1+2: probe rows == pinned census rows, both ways ----
        var probeRows = new SortedSet<string>(StringComparer.Ordinal);
        var detail = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var mp in all)
            foreach (var p in mp.Authored)
            {
                var key = mp.Name.Replace(".json", "") + "|" + p.Channel + "|" + p.CardId + "|" + p.Dp;
                probeRows.Add(key);
                var dp = mp.Dps[p.Dp];
                detail[key] = (dp.TileRef ?? "") + "|" + dp.Kind + "|" +
                              (dp.Status == TileStatus.Banned ? "BANNED"
                               : dp.Status == TileStatus.Open ? "OPEN" : "NOT_BANNED");
            }
        var pinRows = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var row in AuthoredOverridePin)
        {
            var c = row.Split('|');
            var key = c[0] + "|" + c[1] + "|" + c[2] + "|" + c[3];
            pinRows.Add(key);
            // Field equality. single/strict/section lanes are deterministic
            // in BOTH engines -> tile + kind must land 1:1. The
            // status_uniform/ambiguous_mixed lane is engine-specific in its
            // IDENTITY read (the census uniformity test is the (pinned,
            // candidate) word PAIR, the shipped law is the 3-state word -
            // they can disagree on WHICH tile the pool names while agreeing
            // on the status, and the ban law only ever consumes the status):
            // for those lanes the shared, pinworthy law is the ban word.
            var lane = c[5];
            var got = detail.ContainsKey(key) ? detail[key] : "<missing>";
            var wantWord = c[6] == "BANNED" ? "BANNED"
                           : c[6] == "OPEN" ? "OPEN" : "NOT_BANNED";
            if (lane == "status_uniform" || lane == "ambiguous_mixed" || lane == "tileless")
            {
                var parts = got.Split('|');
                var word = parts.Length == 3 ? parts[2] : got;
                if (word != wantWord)
                    Fail("override row " + row + " | probe law word " + word + ", census says " + wantWord);
            }
            else
            {
                var want = c[4] + "|" + c[5] + "|" + wantWord;
                if (got != want)
                    Fail("override row " + row + " | probe reads " + got + ", census says " + want);
            }
        }
        foreach (var k in pinRows)
            if (!probeRows.Contains(k)) Fail("census override row has NO probe twin: " + k);
        foreach (var k in probeRows)
            if (!pinRows.Contains(k)) Fail("probe override row has NO census twin: " + k);
        Ok("override rows == census rows both directions (" + AuthoredOverridePin.Length + " rows)");

        // ---- builder-lane registration outcome through the shipped law ----
        var reg = new SortedSet<string>(StringComparer.Ordinal);
        var unv = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var mp in all)
        {
            InteriorLaw.OverrideSet set;
            List<string> r, u;
            InteriorDpProbe.RegisterAuthored(mp, out set, out r, out u);
            foreach (var x in r) reg.Add(x);
            foreach (var x in u) unv.Add(x);
        }
        foreach (var x in RegisteredPin)
            if (!reg.Contains(x)) Fail("VERIFIED-BANNED authored row did NOT register: " + x);
        foreach (var x in reg)
            if (Array.IndexOf(RegisteredPin, x) < 0) Fail("unexpected registration: " + x);
        Ok("D6 registration set == pinned (" + reg.Count + " registered)");
        if (unv.Count != AuthoredOverridePin.Length - RegisteredPin.Length)
            Fail("override_unverified count " + unv.Count + " != " +
                 (AuthoredOverridePin.Length - RegisteredPin.Length));
        else Ok("all " + unv.Count + " non-VERIFIED-BANNED authored rows stay unverified (fail-closed, no lift)");

        // ---- totals cross-check (census stdout: dps=1660 override_rows=22) --
        int sumDps = all.Sum(m => m.Dps.Count);
        if (sumDps != 1660) Fail("total shipped DPs " + sumDps + " != census 1660");
        else Ok("total shipped DPs == census 1660");
        int sumBanned = all.Sum(m => m.BannedByDp.Count);
        if (sumBanned != 757) Fail("total Banned-mapped DPs " + sumBanned + " != pinned 757");
        else Ok("total Banned-mapped DPs == 757 (FAQ v4 pinned DP seats)");
    }

    // ------------------------------------------------ filtered DP pools -----
    // P41c (card t_a2e54ec9; spec 4-D3-B v1.3 "Rails to cover" + 9.4 last
    // bullet). The bridge's DP hard filter sits at the ONE seam every runtime
    // rail passes through (GetActiveDeploymentPoint -> TryChooseDeployment-
    // Point, pinned by RunSeamSourceContract), so per mission the rails feed
    // ONE pool: the authored-active DP pool minus the Banned-tile DPs (no
    // override). The table below pins that filtered set for the whole shipped
    // corpus, straight from the DP probe's first run (third engine, hand-
    // pinned like the crosswalk table - a moved DP placement fails here).
    static readonly string[] FilterPoolPin =
    {
        "BESPIN1.json|6|6|345e2621-e692-4c84-a0e4-b46f49c04387,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,7b29df31-50bf-45fa-8cfc-9f0a98e527a0,c0c065ed-7859-4d9b-a290-dba5f6ef5ad0,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "BESPIN2.json|3|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "BESPIN3.json|2|2|c8062d94-a52f-4458-b2cf-3c7b515747e5,d40f0588-3761-4977-91f6-5d8dbe09b59c",
        "BESPIN4.json|4|4|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "BESPIN5.json|4|4|11e7b33e-fbe6-4823-a42b-be18f9238877,246fa49d-3d54-4625-b5ed-268833846a69,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "BESPIN6.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE10.json|3|3|1c35bb0a-2f6f-478d-a31f-f042f7f2092a,9e551b22-5830-4da5-a5e1-5e8cc5c040ea,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE12.json|3|1|b4993597-fee3-44fc-81d9-42ea8cac7940",
        "CORE14.json|3|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE19.json|2|2|2d9c8b6a-3ec8-4786-8c6a-793752910de3,f9bf47e5-6555-47de-8500-135928e5d313",
        "CORE20.json|3|2|096beea1-a205-4fdd-88ed-2cad24533f45,531d543f-b3a1-47b5-9016-a07d1eefd16e",
        "CORE21.json|1|1|c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE23.json|3|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE24.json|2|2|773794a5-f00e-45fe-8a05-2599293f083e,d6104e82-134f-4010-855c-bf56350f74ce",
        "CORE25.json|8|3|707bc37d-fd4c-4eca-9fc4-598548e51017,ba5e2aed-1eb8-4945-bd97-eee88724ec2e,c94c4371-3c65-44d5-9353-b66127d64738",
        "CORE26.json|3|3|2038cf68-5c40-454c-81bf-7cbab4266145,254a61d3-04ff-405b-b9a5-acd4debb522b,36e50a1c-586e-49e4-acff-4c513f033724",
        "CORE28.json|2|1|5bdffef2-c7c7-4e16-ab66-dca82b0481fd",
        "CORE29.json|3|3|29cd84c0-58f9-47e9-8ced-432f5515d9e9,d3d0ae17-f9cd-4516-8d5c-01b385b5080d,e78a0a86-e764-49fd-82f2-77fe019574e4",
        "CORE3.json|3|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE30.json|3|1|c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE32.json|1|1|c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE4.json|4|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE5.json|4|4|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE7.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "CORE8.json|3|1|dfe8bc3a-fc2e-43b2-a275-c18e302d8c7b",
        "CORE9.json|4|3|533e29c6-441e-4bbf-bf0f-81cc06fb4b2a,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,748927fe-d4fd-468c-8ab1-5a82bb954ca9",
        "EMPIRE1.json|12|4|16d4fc00-dcf0-4848-8213-86be26d5c626,3676372a-1be6-4730-aa49-5e81fc638cff,3f0b8cbb-334f-4480-9f48-1209072af5d9,ac10b1ec-64de-4ad8-acf1-6d33eda75e91",
        "EMPIRE10.json|4|2|0a190ebe-515f-488f-99d3-fccf849b86b5,f930016a-0f7d-455f-8de9-5468b1af5fa7",
        "EMPIRE12.json|4|3|7bc33271-afd0-45ef-87e3-b38103e689e6,c8062d94-a52f-4458-b2cf-3c7b515747e5,e051ac9e-9da4-41cb-9944-c877278604e0",
        "EMPIRE14.json|4|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "EMPIRE15.json|4|2|ad623ae2-dfaa-4387-8424-9da412e3060c,e639bc6c-c230-4461-8f5b-04baf9ae8b70",
        "EMPIRE16.json|5|2|58a56a1f-5c4b-4504-a296-3cd098f27824,674b8b91-cded-4b3a-b28b-d44e68c95f74",
        "EMPIRE3.json|6|1|5bdffef2-c7c7-4e16-ab66-dca82b0481fd",
        "EMPIRE5.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "EMPIRE6.json|8|6|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,3d1d97c7-7847-495e-874d-350c919eb61b,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,9908c08b-ccdd-401f-8162-a06138d2a33a,b37863a7-3faa-4c5b-b2ec-6256560de146,b9857a1f-3670-4bab-a53a-368108242e83",
        "EMPIRE7.json|4|3|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "EMPIRE8.json|1|1|c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "EMPIRE9.json|35|2|c5ca588f-9f51-4b7c-afc7-71130f45169e,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "HOTH1.json|3|1|64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2",
        "HOTH11.json|3|1|64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2",
        "HOTH12.json|3|1|a92c7ce7-041f-4941-b38a-9dd2cb4dbea8",
        "HOTH13.json|3|3|3452217e-5e00-469a-b52e-a587e4d31d1a,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "HOTH14.json|5|1|22f4e55b-49e4-4737-8de8-aa35eb2fe983",
        "HOTH16.json|3|1|8b70590f-a258-4390-86a8-c5acc816fc8f",
        "HOTH3.json|3|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "HOTH4.json|7|5|1f62a62f-511e-4289-b414-f5e5aeca49a9,5980b10f-357d-4f4f-aeab-16f689f71de5,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "HOTH5.json|5|3|38fbc9d3-4102-4439-a700-5b6e239ee814,dcd58dac-f855-4582-9195-c8d30a25c54b,fc27b286-ed82-46d0-86ed-7d51ecafef08",
        "HOTH6.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "JABBA1.json|9|5|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5,dd1cde18-31f7-40af-b870-c40679beb7f0,ee22b88a-3c51-4921-a0c0-1e0320a755fd",
        "JABBA12.json|4|1|0bb95897-936f-4137-9ae4-1052ec8ff098",
        "JABBA14.json|5|2|71503db5-2165-418b-a6d8-102cf990ba19,e98b1127-0ca0-4b0e-aa9e-543c8c207f9a",
        "JABBA15.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "JABBA2.json|8|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "JABBA3.json|5|2|945c8854-e3e0-4244-aba5-f2bbcdca66e6,ca2f1800-57ef-463e-a3ab-c8b35b59a295",
        "JABBA4.json|2|1|78ca65a1-8a3c-41d2-8dfb-b7eb42719f66",
        "JABBA5.json|3|1|64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2",
        "JABBA7.json|10|4|0edc5995-7760-4611-bfb0-0d9323942ae4,2abce296-f640-49af-993a-735b7e11cb86,b2ee9618-f1bd-452f-8022-d29a0b342ee7,d0aeea30-0de5-45d5-9246-f47a465480af",
        "JABBA8.json|4|2|c38d0068-5f0e-4a77-a21d-04e622adc520,ee06ae5c-c814-4c37-bb11-ee096e716915",
        "JABBA9.json|9|7|33b5f6c9-c308-478d-b29e-d8a9a94ae77f,44d65754-dc3f-465a-ae50-9a473035952a,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,7413969c-796f-4d4c-89f5-59d39a075463,aa8d4f0c-3511-45d9-8583-08e56fe445d6,c5b8102b-1660-4ac6-b1f2-b782be2efffa,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "LOTHAL1.json|3|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "LOTHAL3.json|5|2|4c9dc91b-9115-404a-a37e-8f06cbb07c45,d1899911-c671-40f9-ba86-b113bdd9518a",
        "LOTHAL4.json|4|4|0575ba7c-00e8-48f3-9da6-dbe3c1dc666d,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,bc73ffeb-be9c-4854-b372-1d161e13630f,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "LOTHAL5.json|3|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER1.json|3|1|c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER12.json|4|1|a523f2be-ada0-4ece-a32c-8813d0a2a60f",
        "OTHER13.json|5|3|38914952-e3f1-4b24-8c7e-9fc587efe1ec,4c600620-9135-41f6-a6bc-4bce2141e1b9,754b68c8-b523-4c3a-872e-7d86fa29a1fd",
        "OTHER14.json|4|4|2f23baa7-0857-46ae-a79a-3f0c3d8ef0e3,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,83857f4a-bd42-4930-92ed-87109bbc48e1,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER15.json|6|3|a2ab878c-79d9-43f3-9a6e-aa64a4eef7b2,cf90f3fa-de1d-4b9e-858c-73f2e5718255,d486b2a6-0001-4a6b-9172-983eb7a7b671",
        "OTHER18.json|3|3|691f5f8d-7a1e-46b9-a9ef-d8a78074e1c9,a875ccca-093d-4ac7-8da9-5046212196f8,ca34616f-d7b7-4fca-ab97-d749a7b166f3",
        "OTHER19.json|4|4|0d5a85cd-62f6-41ad-8438-56add3a72b13,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,aa5c6e13-ae44-4593-8b03-3baba0ba326c,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER20.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER21.json|4|3|2c80523c-0fcb-4d95-947f-08909912bede,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,d47765c7-792b-44c8-9a94-2a29928e5449",
        "OTHER22.json|5|5|1b08c84b-5d3b-4f76-a624-eb2b9175768a,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5,fbf0d4c4-58df-4716-9c5a-7cbc0c85d75e",
        "OTHER24.json|6|6|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c1724cd9-17cd-478a-87aa-2bf631d25013,c8062d94-a52f-4458-b2cf-3c7b515747e5,e86e413d-50d1-462a-949d-7eadf3228ecc",
        "OTHER26.json|3|3|114be456-88e4-4bb8-81b4-c3ca3186bd90,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER27.json|4|2|98aa7b67-4208-466d-91d9-34db2b0c42e9,ac4c7f78-1a60-4faf-b94f-beb3f14f0777",
        "OTHER28.json|3|3|51b8d95e-bc5e-423b-82ca-a6e02f70df32,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER29.json|3|1|63923376-f691-466d-af92-e30b36bea0df",
        "OTHER3.json|3|1|c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER30.json|5|4|114faa29-2c9a-4422-904d-fdd1915c70dc,2e35c1c1-e257-4195-ae0a-0b94cbd3e374,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2",
        "OTHER33.json|5|5|1be7eabf-530e-44dd-b1d6-bfdcedde0f1d,28a70da5-feac-4fa0-a1ea-8c683aba98f2,35ee83a5-30ce-48b4-907b-ccc47e77e3ad,a63cc7fd-07e5-46c7-9781-ddb412bd0e4c,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER34.json|8|6|0b0fb958-d110-44fd-ae3b-3a870a22f0ab,203fc4b4-2be1-41d9-a12d-f2dbddd2e4d4,255926e7-40cf-46a6-982d-9f313ee6f8c4,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,732f5d61-0f20-4ca7-8aeb-e8c1f509ffa8,73a575f6-dbfb-40a7-9ddf-35e0209e4b0f",
        "OTHER35.json|3|3|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5,d7ebcb77-84f8-42b8-a7b2-133ae1952eee",
        "OTHER36.json|5|2|8ce1e2f1-7a86-4e0f-a582-c1560288f3d0,f66bc97e-78dd-40c1-a1a8-ff28d8482f69",
        "OTHER37.json|2|2|64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER39.json|5|2|64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER4.json|4|4|a43ebea6-b1cf-4776-aa62-0f09dbdd6554,c8062d94-a52f-4458-b2cf-3c7b515747e5,f65f6be9-6a8f-4a73-9974-8af08307e5ff,f7900d85-8c56-49ca-87dc-9430a2df56a3",
        "OTHER40.json|5|5|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,8b502450-a1df-4cb0-9cd4-c9412392ecff,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER5.json|2|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "OTHER7.json|4|2|6d502bbb-3807-4243-8ede-676f0b1557fa,9a453ac7-3eed-4997-a7ea-aa92367f9f5a",
        "OTHER8.json|3|1|36d05822-7bb5-4387-993b-cdaa85609fd8",
        "TWIN2.json|3|2|5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "TWIN4.json|8|6|0bf24492-f8ec-40a5-964d-327c6421f19f,70f2c672-3792-4a55-87f2-b1de449bc43c,b7afc1ad-fe48-46cd-b6fb-fb7c213a9433,c5ce6da4-f003-41b4-8ebb-d523ca3a1981,d8fb385b-cccc-4ecc-a57b-58a701642533,f03799e6-8f27-4c11-aead-c99de0b1e8a1",
        "TWIN5.json|4|4|2e35c1c1-e257-4195-ae0a-0b94cbd3e374,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,64b4dbf2-4e39-4ce7-a5fe-94eed25c16d2,c8062d94-a52f-4458-b2cf-3c7b515747e5",
        "TWIN6.json|5|5|18157e8e-9031-48bb-9b06-fbb3a5341cff,5bdffef2-c7c7-4e16-ab66-dca82b0481fd,c8062d94-a52f-4458-b2cf-3c7b515747e5,d1bd8711-c951-4fa9-8018-7a7217f64c97,e48bdeff-3417-47ee-8c15-6561dc1bee3c",
    };

    static void RunMassiveFilterPins()
    {
        var all = InteriorDpProbe.ProbeAll();       // tree under test (CWD-first)
        var lines = new List<string>();
        int sumActive = 0, sumBannedActive = 0;
        foreach (var mp in all)
        {
            var bannedActive = mp.ActiveDps
                .Where(g => mp.Dps[g].Status == TileStatus.Banned)
                .OrderBy(g => g, StringComparer.Ordinal).ToList();
            sumActive += mp.ActiveDps.Count;
            sumBannedActive += bannedActive.Count;
            if (bannedActive.Count > 0)
                lines.Add(mp.Name + "|" + mp.ActiveDps.Count + "|" + bannedActive.Count + "|" +
                          string.Join(",", bannedActive));
        }
        bool tableOk = lines.Count == FilterPoolPin.Length;
        if (!tableOk)
            Fail("filtered-pool table: " + lines.Count + " missions with Banned active DPs != pinned " + FilterPoolPin.Length);
        int mismatch = 0;
        for (int i = 0; tableOk && i < lines.Count; i++)
            if (lines[i] != FilterPoolPin[i])
            {
                if (mismatch < 5) Fail("filtered-pool row " + i + "\n      want: " + FilterPoolPin[i] + "\n      got:  " + lines[i]);
                mismatch++;
            }
        if (tableOk && mismatch == 0)
        {
            Ok("filtered-pool table: " + lines.Count + " missions, all rows field-identical to the pin (active/banned-active/Banned-GUID sets)");
        }
        else if (mismatch > 0) Fail("filtered-pool row mismatches: " + mismatch);

        if (sumActive != 523) Fail("authored-active DP total " + sumActive + " != pinned 523");
        else Ok("rails 2-5 feed one authored-active pool per mission: 523 DPs across the corpus");
        if (sumBannedActive != 256) Fail("Banned-among-active total " + sumBannedActive + " != pinned 256");
        else Ok("256 of them sit Banned: the hard filter's corpus delta for Massive cards without a D6 override");

        // CORE4 lane (the census' authored-indoor mission): DG073 keeps the
        // FULL pool (D6 override from the authored indoor placement), DG014
        // (no authored row) loses its two Banned greens - the pool the rails
        // feed differs per card, exactly as the bridge drop rule computes it.
        var c4 = all.First(m => m.Name == "CORE4.json");
        InteriorLaw.OverrideSet ovr4; List<string> reg4, unv4;
        InteriorDpProbe.RegisterAuthored(c4, out ovr4, out reg4, out unv4);
        if (!ovr4.Covers("DG073")) Fail("CORE4 lane: authored indoor Massive DG073 not covered - override lane broken");
        else Ok("CORE4 lane: DG073 (authored indoor, D6 override) keeps the FULL 4-DP pool");
        if (ovr4.Covers("DG014")) Fail("CORE4 lane: DG014 must NOT be covered (no authored row in CORE4)");
        else Ok("CORE4 lane: DG014 (no authored row) drops to the 2 survivor pool");
        var c4bannedActive = c4.ActiveDps.Where(g => c4.Dps[g].Status == TileStatus.Banned)
            .OrderBy(g => g, StringComparer.Ordinal).ToList();
        if (c4bannedActive.Count != 2) Fail("CORE4 lane: Banned active DPs " + c4bannedActive.Count + " != 2");
        else Ok("CORE4 lane: exactly the two authored-active greens sit on Banned RR tiles");
        var yellow = "1390e70b-96fc-4759-a422-129c5eb175cd";   // authored DG073 seat
        if (c4.Dps[yellow].Status != TileStatus.Banned || c4.Dps[yellow].TileRef != "Core19A" ||
            c4.ActiveDps.Contains(yellow))
            Fail("CORE4 lane: DP Yellow moved (ref=" + c4.Dps[yellow].TileRef +
                 " status=" + c4.Dps[yellow].Status + " active=" + c4.ActiveDps.Contains(yellow) + ")");
        else Ok("CORE4 lane: the authored seat itself is Core19A/Banned/authored-INACTIVE - the override guards its event-activation moment");

        // CORE3 lane: every authored-active DP is Banned - the ONLY mission
        // of census section 7 whose Massive groups have no DP outside the
        // banned set. Zero usable is an HONEST deploy fail (no spawn, threat
        // stays reserved), never a silent pick onto a Banned tile.
        var c3 = all.First(m => m.Name == "CORE3.json");
        if (c3.ActiveDps.Count != 3 || !c3.ActiveDps.All(g => c3.Dps[g].Status == TileStatus.Banned))
            Fail("CORE3 lane: zero-usable set moved (active=" + c3.ActiveDps.Count + ")");
        else Ok("CORE3 lane: all 3 authored-active DPs Banned -> zero-usable -> honest deploy fail, no silent banned spawn");
    }

    // ------------------------------------------------ source contract -------
    // The Unity-side files (InteriorUnity.cs, the bridge block) are invisible
    // to BOTH harness and gate compile contexts - the fixture mirror copies
    // the drop rule by hand. These probes pin the shipped law lines so a
    // drift fails the build (the contract the SectionsInterior header names).
    // Exact-text probes, never line numbers. Same tree-under-test rule as
    // the DP probe (InteriorDpProbe.DataRoot: CWD first).
    public static string ReadSrc(string rel)
    {
        return File.ReadAllText(Path.Combine(InteriorDpProbe.DataRoot(), rel));
    }

    // occurrences of `needle` on non-comment lines (the commented-out legacy
    // card-less seam call in DeploymentManager is history, not a caller).
    public static int CountActive(string src, string needle)
    {
        int n = 0;
        foreach (var line in src.Split('\n'))
        {
            var t = line.TrimStart();
            if (t.StartsWith("//")) continue;
            int idx = 0;
            while ((idx = t.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0) { n++; idx += needle.Length; }
        }
        return n;
    }

    public sealed class RailFactsT
    {
        public int DepManWithCard;      // rails 2-4: card-supplying seam callers
        public int DepManCardlessLive;  // must stay 0 (NEW-Ground-2 law)
        public int PopupReRoll;         // rail 5: optional-window announce re-roll
        public int PopupInteriorRefs;   // the popup must NEVER grow its own filter
        public int SeamCalls;           // MapEntityManager's tactical seam calls
        public int FilterDpCalls;       // legacy props-filter law (two call sites)
        public bool LegacyRandom;       // the tactical-OFF line, verbatim
        public int SumActive;
        public int SumBannedActive;
        public int MissionsWithBannedActive;
        public bool Core4CoversDg073;
        public bool Core4CoversDg014;
    }

    public static RailFactsT CollectRailFacts()
    {
        var f = new RailFactsT();
        var dm = ReadSrc("ImperialCommander2/Assets/Scripts/Saga/Managers/DeploymentManager.cs");
        f.DepManWithCard = CountActive(dm, "GetActiveDeploymentPoint( enemyToAdd )");
        f.DepManCardlessLive = CountActive(dm, "GetActiveDeploymentPoint()");
        var popup = ReadSrc("ImperialCommander2/Assets/Scripts/Saga/UI/SagaDeploymentPopup.cs");
        f.PopupReRoll = CountActive(popup, "GetActiveDeploymentPoint( card )");
        f.PopupInteriorRefs = CountActive(popup, "InteriorLaw") + CountActive(popup, "InteriorUnity") +
                              CountActive(popup, "dp-massive") + CountActive(popup, "TileStatus");
        var mem = ReadSrc("ImperialCommander2/Assets/Scripts/Saga/Managers/MapEntityManager.cs");
        f.SeamCalls = CountActive(mem, "TryChooseDeploymentPoint(");
        f.FilterDpCalls = CountActive(mem, "dps = FilterDP(");
        f.LegacyRandom = mem.IndexOf("dps[GlowEngine.GenerateRandomNumbers( dps.Count )[0]].GUID",
                                     StringComparison.Ordinal) >= 0;
        foreach (var mp in InteriorDpProbe.ProbeAll())
        {
            int b = mp.ActiveDps.Count(g => mp.Dps[g].Status == TileStatus.Banned);
            f.SumActive += mp.ActiveDps.Count;
            f.SumBannedActive += b;
            if (b > 0) f.MissionsWithBannedActive++;
            if (mp.Name == "CORE4.json")
            {
                InteriorLaw.OverrideSet ovr; List<string> reg, unv;
                InteriorDpProbe.RegisterAuthored(mp, out ovr, out reg, out unv);
                f.Core4CoversDg073 = ovr.Covers("DG073");
                f.Core4CoversDg014 = ovr.Covers("DG014");
            }
        }
        return f;
    }

    static void RunSeamSourceContract()
    {
        // --- the bridge block: mode gate first, card==null probe lane next,
        // the P41c filter in front of the candidate-line building.
        var bridge = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/TacticalAIBridge.cs");
        int iGuard = bridge.IndexOf("|| !ActiveNow()) return false;", StringComparison.Ordinal);
        int iNull  = bridge.IndexOf("if (card == null) return false;", StringComparison.Ordinal);
        int iBuild = bridge.IndexOf("var interior = EnsureInteriorSnapshot();", StringComparison.Ordinal);
        int iLaw   = bridge.IndexOf("bool drop = !covered && (st == Tac.TileStatus.Banned || useless);", StringComparison.Ordinal);
        int iUseful = bridge.IndexOf("var useful = covered ? null : MassiveUsefulDps(card, dps, interior);", StringComparison.Ordinal);
        int iForen = bridge.IndexOf("\"[dp-massive] card=\" + card.id + \" dp=\"", StringComparison.Ordinal);
        int iFail  = bridge.IndexOf("zero-usable-dps", StringComparison.Ordinal);
        int iHonest = bridge.IndexOf("chosen=Guid.Empty, honest no-deploy", StringComparison.Ordinal);
        int iCand  = bridge.IndexOf("cands.Add(new Tac.DeployCandidate", StringComparison.Ordinal);
        if (iGuard < 0 || iNull < 0 || iBuild < 0 || iUseful < 0 || iLaw < 0 || iForen < 0 || iFail < 0 || iHonest < 0 || iCand < 0)
            Fail("bridge seam contract: marker missing (guard=" + iGuard + " null=" + iNull +
                 " build=" + iBuild + " useful=" + iUseful + " law=" + iLaw + " forensic=" + iForen +
                 " zerofail=" + iFail + " honest=" + iHonest + " cands=" + iCand + ")");
        else if (!(iGuard < iNull && iNull < iBuild && iBuild < iUseful && iUseful < iLaw &&
                   iLaw < iForen && iForen < iFail && iFail < iHonest && iHonest < iCand))
            Fail("bridge seam contract: block order moved - the interior filter belongs behind the mode gate and in front of the candidate rows, the USEFUL-set read (P41e) BEFORE the drop law (set decided before score - spec 4-D3-C2 point 1)");
        else Ok("bridge: interior block behind ActiveNow gate + card==null probe lane, in front of candidate rows; P41e scorer consumes the USEFUL set before the drop law (illegal OR useless for Massive), [dp-massive] forensic, zero-usable honest no-deploy (chosen=Guid.Empty, never false - MAJOR-4) all pinned");

        // --- the rails census (spec 4-D3-B v1.3): every REAL deploy supplies
        // the card; one seam; legacy law intact.
        var f = CollectRailFacts();
        if (f.DepManWithCard != 3) Fail("DeploymentManager card-supplying seam callers " + f.DepManWithCard + " != 3 (attack/reinforce, popup-event/landing/onslaught, DoMultipleDeployment)");
        else Ok("rails 2-4: all three GetActiveDeploymentPoint( enemyToAdd ) callers supply the card");
        if (f.DepManCardlessLive != 0) Fail("live card-less seam caller appeared (" + f.DepManCardlessLive + ") - NEW-Ground-2 law: card==null stays existence-probes only");
        else Ok("no live card-less seam caller (the commented-out legacy call stays a comment)");
        if (f.PopupReRoll != 1) Fail("optional-window re-roll callers " + f.PopupReRoll + " != 1");
        else Ok("rail 5 (M13c optional window): the popup re-roll supplies the card to the same seam");
        if (f.PopupInteriorRefs != 0) Fail("the popup grew its own interior logic (" + f.PopupInteriorRefs + " refs) - the filter lives at the seam ONLY");
        else Ok("rail 5 inherits the hard filter through the single seam (no interior logic in the popup)");
        if (f.SeamCalls != 1) Fail("tactical seam call sites in MapEntityManager " + f.SeamCalls + " != 1");
        else Ok("single tactical seam: one TryChooseDeploymentPoint call site - no rail can bypass the hard filter");
        if (f.FilterDpCalls != 2) Fail("FilterDP call sites " + f.FilterDpCalls + " != 2 (legacy props law must stay)");
        else Ok("legacy FilterDP law untouched (both pre-seam call sites) - the tile filter is a SECOND layer, not a replacement");
        if (!f.LegacyRandom) Fail("legacy random fallback line moved - tactical-OFF bit-identity broken at the source");
        else Ok("legacy random line intact verbatim (tactical-OFF bit-identity, source side)");

        // --- MAJOR-4 caller contract (fresh-look 09.11): the caller's
        // count-guard at :521 passes BEFORE the seam call, so a bridge that
        // empties the pool in-place and returns FALSE would hand control to
        // the legacy draw dps[GenerateRandomNumbers(dps.Count)[0]] with an
        // EMPTY list - GlowEngine.GenerateRandomNumbers(0) returns [0]
        // (GlowEngine.cs:334-341) and dps[0] IndexRange-crashes the deploy;
        // restoring the pool instead would let the same draw pick a BANNED
        // DP (silent ban bypass). Pinned: the guard sits between nothing and
        // the seam, the legacy draw AFTER the seam (structure that makes the
        // quirk reachable) AND the bridge's zero-usable lane answers TRUE
        // with the app's own no-DP marker (chosen=Guid.Empty) - the only
        // honest exit. Both wrong turns additionally stay closed by the
        // harness vector (interior dp_filter zero-usable).
        var mem = ReadSrc("ImperialCommander2/Assets/Scripts/Saga/Managers/MapEntityManager.cs");
        int iEmptyGuard = mem.IndexOf("if ( dps.Count > 0 )", StringComparison.Ordinal);
        int iSeam = mem.IndexOf("TryChooseDeploymentPoint(", StringComparison.Ordinal);
        int iRndDraw = mem.IndexOf("dps[GlowEngine.GenerateRandomNumbers( dps.Count )[0]].GUID", StringComparison.Ordinal);
        if (!(iEmptyGuard >= 0 && iEmptyGuard < iSeam && iSeam < iRndDraw))
            Fail("caller contract: guard/seam/legacy-draw order moved - the structural reason the zero-usable lane must NEVER return false (MAJOR-4)");
        else Ok("caller contract pinned: count-guard precedes the seam, legacy draw follows it - zero-usable cannot use the false lane (MAJOR-4 structure)");

        // --- the builder (InteriorUnity.cs): Unity-side law lines.
        var ib = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/InteriorUnity.cs");
        if (CountActive(ib, "FindObjectsOfTypeAll<Saga.TileRenderer>()") != 1) Fail("builder: the TileRenderer scan (the only legal object scan - MapTile is plain) moved");
        else Ok("builder scans the placed map through TileRenderer.mapTile (M13r MedPac pattern, FindObjectsOfTypeAll keeps hidden tiles)");
        if (CountActive(ib, "FindObjectsOfTypeAll<MapTile>") >= 1) Fail("builder: live FindObjectsOfTypeAll<MapTile> - MapTile is a plain class, it does not compile");
        else Ok("builder: no live FindObjectsOfTypeAll<MapTile> (plain-class law; the header note naming the forbidden form stays a comment)");
        // D6 lane (MAJOR-1/2/3 fix, fresh-look 09.11): the authored lanes
        // come from the MISSION'S OWN JSON (missionStringified, the exact
        // string ParseMission consumes) mirroring InteriorDpProbe 353-425 -
        // NOT from deployLedger, whose rows are campaign-scoped (stale lifts)
        // and whose event lane only lands at deployment time (after the
        // build). deployLedger consumption in the builder is a regression.
        if (CountActive(ib, "deployLedger") != 0)
            Fail("builder consumes deployLedger again - campaign-scoped rows leak lifts across missions (MAJOR-1/2, fresh-look 09.11)");
        else Ok("builder D6 source = mission's own lanes, no deployLedger (mission-scoped by construction, event lanes complete at t=0 - MAJOR-1/2)");
        if (ib.IndexOf("missionStringified", StringComparison.Ordinal) < 0 ||
            ib.IndexOf("\"eventActionType\"", StringComparison.Ordinal) < 0 ||
            ib.IndexOf("SectionSentinel", StringComparison.Ordinal) < 0 ||
            ib.IndexOf("NullGuid", StringComparison.Ordinal) < 0)
            Fail("builder: the mission-lane law moved (missionStringified / eventActionType lanes / sentinel rules - InteriorDpProbe mirror)");
        else Ok("builder mission lanes mirror InteriorDpProbe 353-425: missionStringified, eventActionType 6/7/21, sentinel + Specific rules pinned");
        if (ib.IndexOf("[interior] override_unverified", StringComparison.Ordinal) < 0 ||
            ib.IndexOf("RegisterAuthored", StringComparison.Ordinal) < 0 ||
            ib.IndexOf("isMassiveCard == null || !isMassiveCard(", StringComparison.Ordinal) < 0)
            Fail("builder: the fail-closed D6 lane moved (override_unverified / RegisterAuthored / spec-9.2 IsMassive gate)");
        else Ok("builder D6 lane pinned: fail-closed registration, [interior] override_unverified stays, IsMassive gate (MAJOR-3)");
        // The Massive view must be HANDED to the builder - a null predicate
        // registers nothing (fail-closed), which would silently strip every
        // legitimate CORE4-style lift if the bridge ever stopped passing it.
        if (CountActive(bridge, "CatalogCardIsMassive);") != 1)
            Fail("bridge no longer hands CatalogCardIsMassive to InteriorUnity.Build - the IsMassive gate would fail closed on every real lift (MAJOR-3)");
        else Ok("bridge hands the runtime Massive view to the builder (spec 9.2 IsMassive gate live)");
        if (ib.IndexOf("[interior] massive-override", StringComparison.Ordinal) < 0)
            Fail("builder: the D6 forensic line (spec 'massive-override::card<-mission') moved");
        else Ok("builder forensic lane pinned: [interior] massive-override registers the (mission, card) lift");
        if (ib.IndexOf("[interior] snapshot-empty", StringComparison.Ordinal) < 0 ||
            ib.IndexOf("[interior] snapshot tiles=", StringComparison.Ordinal) < 0)
            Fail("builder: the Null-Law / summary log lines moved");
        else Ok("builder Null-Law lane pinned: empty index -> empty snapshot -> one log line, law inactive");
    }

    // ------------------------------------------- P41d anchor-mask contract --
    // spec 9.3-2 (goal masking + seal at the HeroInSection read sites),
    // 9.3-3 (REPLAN fact 4 behind the three feed facts) and the two ui.json
    // rails. Exact-text probes, never line numbers; the bridge lines live
    // in no fixture, so THIS is their law home (same rule as
    // RunSeamSourceContract). Same tree-under-test rule: ReadSrc resolves
    // through InteriorDpProbe.DataRoot (CWD first -> the worktree).
    static void RunAnchorMaskContract()
    {
        var bridge = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/TacticalAIBridge.cs");

        // --- the helper: one decision, gates inside Core, forensic line ---
        if (bridge.IndexOf("static string MassiveAnchorMask(string cardId, string anchorSec, out string fact)",
                StringComparison.Ordinal) < 0)
            Fail("P41d: the ONE anchor-mask helper signature moved - read sites would drift apart");
        else Ok("P41d: single MassiveAnchorMask helper (one decision for every HeroInSection read site)");
        if (CountActive(bridge, "Tac.InteriorLaw.AnchorMaskFor(") != 3)
            Fail("P41d: InteriorLaw.AnchorMaskFor active call sites " +
                 CountActive(bridge, "Tac.InteriorLaw.AnchorMaskFor(") +
                 " != 3 (helper + block-achse + object-guard per-group variants) - a mirror is drifting");
        else Ok("P41d: exactly three Core mask calls (helper + both hold variants) - no fourth mirror of the law");

        // --- read site 1 (bridge:3180/3185 law): the object-seam focus read
        if (bridge.IndexOf("var focusSecMasked = MassiveAnchorMask(cd.id, focusSec, out maskFact);",
                StringComparison.Ordinal) < 0)
            Fail("P41d: the TryObjectTarget focus-sec mask moved off the pinned HeroInSection read");
        else Ok("P41d: pinned focus read masked behind the HeroInSection read (spec 9.3-2 site 1)");
        if (bridge.IndexOf("if (maskFact == Tac.InteriorLaw.MaskSealMissing) return;",
                StringComparison.Ordinal) < 0)
            Fail("P41d: the honest-absence lane (seal_missing -> no object target, never a chase) moved");
        else Ok("P41d: seal_missing answers with honest absence - the canon Fokus/Reaktion fallback decides");

        // --- goal resolution: per-activation disclosure for EVERY Massive
        if (CountActive(bridge, "MassiveAnchorMask(cd.id,") != 2)
            Fail("P41d: goal-lane mask call sites " + CountActive(bridge, "MassiveAnchorMask(cd.id,") +
                 " != 2 (goal resolution + object seam) - an activation lane lost its disclosure");
        else Ok("P41d: both activation-lane reads masked (goal resolution covers basis-veto rows too)");
        if (bridge.IndexOf("_interiorAnchorFactThis = \"\";   // P41d: same law for the anchor-mask fact",
                StringComparison.Ordinal) < 0)
            Fail("P41d: the per-activation fact reset moved - stale facts would ride the next popup");
        else Ok("P41d: anchor-mask fact resets per TrySelectTarget (P38 marker law)");

        // --- read site 2 (bridge:3694/3696 law): block-achse per-group variant
        if (bridge.IndexOf("holdThis = blockHoldMassive ?? \"\";", StringComparison.Ordinal) < 0 ||
            bridge.IndexOf("BlockHold = holdThis,", StringComparison.Ordinal) < 0)
            Fail("P41d: the per-group sealed BlockHold selection moved - the hole would reach RiskFacts");
        else Ok("P41d: block-achse sealed variant rides ONLY Massive-without-override groups (canon bit-identity)");

        // --- read site 2b (spec 9.0 table '+3738+3739'): object-guard hero reads
        if (bridge.IndexOf("rail=object-guard fact=seal", StringComparison.Ordinal) < 0)
            Fail("P41d: the object-guard seal forensic line moved - the pinned per-hero reads lost their interior view");
        else Ok("P41d: object-guard hero reads masked behind the seal (patrol-the-room-exits doctrine)");
        if (bridge.IndexOf("bool canonHoldFromObjectGuard = blockHold != null && blockHold == objectHold;",
                StringComparison.Ordinal) < 0 ||
            bridge.IndexOf("objectGuardVariant && canonHoldFromObjectGuard &&", StringComparison.Ordinal) < 0)
            Fail("P41d: the object-guard variant lost its free-slot gate - it could override the mission-END block hold");
        else Ok("P41d: object-guard variant engages only on the free slot (canon block wiring keeps priority)");

        // --- read site 3 (bridge:2685 law): procurement rail instrumented
        if (bridge.IndexOf("rail=procurement anchor=", StringComparison.Ordinal) < 0)
            Fail("P41d: the procurement anchor forensic line moved - the axis-zone read lost its interior view (economy seam P41e builds on it)");
        else Ok("P41d: procurement axis-zone read instrumented (shared list stays; per-card USEFULNESS rides 5-H5)");

        // --- REPLAN fact 4: BEHIND the three feed facts, same block
        int iFeed = bridge.IndexOf("Tac.WorldEventVector.MidroundReplanTrigger(", StringComparison.Ordinal);
        int iFact = bridge.IndexOf("replan = \"InteriorIngress\";", StringComparison.Ordinal);
        int iGuard = bridge.IndexOf("if (replan == null)\n                {", StringComparison.Ordinal);
        if (iFeed < 0 || iFact < 0)
            Fail("P41d: fact-4 wiring missing (feed trigger=" + iFeed + " ingress trigger=" + iFact + ")");
        else if (iGuard < 0)
            Fail("P41d: the second-check guard moved off the ingress block - the precedence law went unwatched");
        else if (iGuard < iFeed || iGuard > iFact)
            Fail("P41d: the interior fact check is not the SECOND check behind the feed facts - the three P33 facts lost precedence");
        else Ok("P41d: REPLAN fact 4 rides the P33-H4b block, second behind the three feed facts (spec 9.3-3)");
        if (bridge.IndexOf("[interior-ingress] hero=", StringComparison.Ordinal) < 0)
            Fail("P41d: the ingress forensic line moved - the trigger would print without its fact");
        else Ok("P41d: ingress trigger carries its [interior-ingress] forensic line");
        if (bridge.IndexOf("_roundFocusHero, spcCap.HeroInSection(_roundFocusHero)", StringComparison.Ordinal) < 0)
            Fail("P41d: the build-time anchor capture (focus hero first) moved - fact 4 would track nothing");
        else Ok("P41d: ingress capture at build: focus hero first, then block axis (deterministic caller order)");

        // --- the two popup rails: reader + field + 11 languages ---
        if (bridge.IndexOf("Lh.ordExplainMassiveSeal", StringComparison.Ordinal) < 0)
            Fail("P41d: the EXPLAIN seam stopped reading ordExplainMassiveSeal");
        else Ok("P41d: seal explanation rides the gated EXPLAIN block (reader null-safe, declutter law 9.6)");
        if (bridge.IndexOf("Li.ordInfoMassiveInterior", StringComparison.Ordinal) < 0)
            Fail("P41d: the INFO seam stopped reading ordInfoMassiveInterior");
        else Ok("P41d: stay-out advisory rides the existing INFO-TEXT block (missing key skips the line)");

        var ui = ReadSrc("ImperialCommander2/Assets/Scripts/LanguageControllers/UILanguage.cs");
        if (ui.IndexOf("public string ordExplainMassiveSeal, ordInfoMassiveInterior;",
                StringComparison.Ordinal) < 0)
            Fail("P41d: UILanguage.cs lost the two rail fields (they ship in the SAME commit as the keys)");
        else Ok("P41d: UILanguage.cs fields present (same-commit contract with the ui.json keys)");

        var langRoot = Path.Combine(InteriorDpProbe.DataRoot(), "ImperialCommander2",
                                    "Assets", "Resources", "Languages");
        var langs = Directory.GetDirectories(langRoot);
        Array.Sort(langs);   // Br sorts BEFORE En - so the rails are read
        if (langs.Length != 11) { Fail("11 shipped language dirs expected, found " + langs.Length); }
        var sealBy = new Dictionary<string, string>(StringComparer.Ordinal);
        var infoBy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var dir in langs)
        {
            var leaf = Path.GetFileName(dir);
            var doc = Json.AsDict(ReadJsonFile(Path.Combine(dir, "ui.json")));
            object railBag;
            if (!doc.TryGetValue("uiTacticalAI", out railBag))
            { Fail(leaf + ": ui.json has no uiTacticalAI block"); continue; }
            var t = Json.AsDict(railBag);
            object seal, info;
            if (!t.TryGetValue("ordExplainMassiveSeal", out seal) || !(seal is string) ||
                ((string)seal).Length == 0 ||
                !t.TryGetValue("ordInfoMassiveInterior", out info) || !(info is string) ||
                ((string)info).Length == 0)
            { Fail(leaf + ": the two P41d rails missing/empty"); continue; }
            sealBy[leaf] = (string)seal;
            infoBy[leaf] = (string)info;
            Ok(leaf + ": both P41d rails present and non-empty");
        }
        {
            string enSeal, enInfo;
            if (!sealBy.TryGetValue("En", out enSeal) || !infoBy.TryGetValue("En", out enInfo))
                Fail("En/ui.json carries no P41d rails - the inventory root is missing");
            else
            {
                var order = new List<string>(infoBy.Keys);
                order.Sort(StringComparer.Ordinal);   // deterministic gate output
                foreach (var leaf in order)
                {
                    if (leaf == "En") continue;
                    if (leaf == "De")
                    {
                        // De is the shipped reference translation
                        // (UiCompletenessGate law): real umlauts, and the
                        // printed stay-out reminder in German -
                        // 'Außenfeldern', never the EN copy.
                        if (infoBy["De"].IndexOf("Au\u00dfenfeldern", StringComparison.Ordinal) < 0 ||
                            sealBy["De"].IndexOf("d\u00fcrfen", StringComparison.Ordinal) < 0 ||
                            string.Equals(infoBy["De"], enInfo, StringComparison.Ordinal))
                            Fail("De: the P41d rails are not a real German translation (umlaut lanes / EN copy?)");
                        else Ok("De: both P41d rails are real German (true umlauts, stay-out reminder translated)");
                        continue;
                    }
                    if (!string.Equals(sealBy[leaf], enSeal, StringComparison.Ordinal) ||
                        !string.Equals(infoBy[leaf], enInfo, StringComparison.Ordinal))
                        Fail(leaf + ": the P41d rails diverge from En (byte-exact EN copy law)");
                    else Ok(leaf + ": both P41d rails byte-exact vs En");
                }
            }
        }
    }

    // ---------------------------------- P41e usefulness/refund contract --
    // spec 4-D3-C/C2 v1.3 + 9.3-4 (card t_1f93d98d). The 12 harness vectors
    // prove the PREDICATE law; this pins the WIRES the vectors cannot see:
    // the single law home in Core, the ONE refund point at the deploy
    // trigger, and the three economy seams asking the SAME gate (skip +
    // rerank - spec 4-D3-C: "the gate just removes dead candidates before
    // scoring", no cost is ever re-priced).
    static void RunUsefulnessContract()
    {
        // --- the predicate has exactly one law home (Core, UnityEngine-free).
        var ilaw = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/Core/InteriorLaw.cs");
        if (CountActive(ilaw, "public static UsefulResult UsefulDps(") != 1)
            Fail("usefulness: UsefulDps declaration missing/not unique - the predicate must have ONE home");
        else Ok("usefulness: the USEFUL-DP predicate has exactly one law home (Core/InteriorLaw.cs)");
        foreach (var tok in new[] { "\"reach\"", "\"blockade\"", "\"beyond\"", "\"banned_tile\"",
                                    "\"section_banned\"", "\"override_allopen\"",
                                    "\"opzone_unknown_failopen\"", "\"no_dps\"" })
            if (ilaw.IndexOf(tok, StringComparison.Ordinal) < 0)
                Fail("usefulness: reason/fact token " + tok + " missing - the forensic vocabulary is frozen (9.3-4 refund fact rides it)");
        if (CountActive(ilaw, "if (!isMassive) return r;") != 1)
            Fail("usefulness: the law's own inactive lane (non-Massive => Active=false, pool untouched) moved - tactical-OFF bit-identity is enforced IN the predicate too");
        else Ok("usefulness: defensive inactive-lane inside the predicate (INVARIABLE META-LAW belt behind every caller's ActiveNow gate)");
        if (CountActive(ilaw, "zone.Sort(StringComparer.Ordinal);") != 1 ||
            CountActive(ilaw, "fact.Add(\"opzone=\"") != 1)
            Fail("usefulness: the deterministic fact aggregate (sorted opzone join) moved - the refund forensic <fact> must stay reproducible");
        else Ok("usefulness: fact aggregate deterministic (sorted, ordinal, no Linq) - refund reason=no_useful_dp_after=<fact> reproducible");

        // --- the bridge: ONE shared decision + ONE refund point.
        var bridge = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/TacticalAIBridge.cs");
        if (CountActive(bridge, "MassiveUsefulDps(") != 4)
            Fail("usefulness: MassiveUsefulDps sites " + CountActive(bridge, "MassiveUsefulDps(") +
                 " != 4 (declaration + buy gate + refund guard + DP scorer - ALL ask the ONE set)");
        else Ok("usefulness: buy gate, refund guard and DP scorer consume the ONE MassiveUsefulDps decision (buy-side and deploy-side can never disagree)");
        if (CountActive(bridge, "public static bool MassiveBuyUseful(") != 1 ||
            CountActive(bridge, "if (!MassiveBuyUseful(cd)) continue;") != 1)
            Fail("usefulness: the buy gate's single declaration or the attack-point buy-loop skip moved");
        else Ok("usefulness: attack-point buy loop skips dead Massive BEFORE scoring (skip + rerank, no repricing - spec 4-D3-C)");
        if (CountActive(bridge, "static List<string> OpZoneFuture()") != 1 ||
            CountActive(bridge, "var crit = LastCriticalSections;") != 1)
            Fail("usefulness: the FUTURE op zone (Kampfzone UNION MissionCritical endgame, spec 4-D3-C v1.3 finding 5) moved");
        else Ok("usefulness: op zone = today's contested UNION the authored endgame (union-reach semantics wired at the bridge)");
        int iHuman  = bridge.IndexOf("if (card == null || humanPick) return false;", StringComparison.Ordinal);
        int iMode   = bridge.IndexOf("if (!ActiveNow()) return false;                // legacy bit-identical", StringComparison.Ordinal);
        int iHandChk = bridge.IndexOf("if (hand == null) return false;   // no hand to return into:", StringComparison.Ordinal);
        int iCredit = bridge.IndexOf("DataStore.sagaSessionData.ModifyThreat(spent)", StringComparison.Ordinal);
        int iLog    = bridge.IndexOf("\"[dp-massive] refund card=\"", StringComparison.Ordinal);
        if (iHuman < 0 || iMode < 0 || iHandChk < 0 || iCredit < 0 || iLog < 0)
            Fail("usefulness: refund guard markers missing (human=" + iHuman + " mode=" + iMode +
                 " hand=" + iHandChk + " credit=" + iCredit + " log=" + iLog + ")");
        else if (!(iHuman < iMode && iMode < iHandChk && iHandChk < iCredit && iCredit < iLog))
            Fail("usefulness: refund block order moved - human-pick exclusion, the ActiveNow gate and the hand-presence check must precede the ONE ModifyThreat(+) credit, the forensic line last");
        else Ok("usefulness: ONE refund point (human picks and legacy never refunded; no half-refund without a hand; exactly one ModifyThreat(+) credit of the RECORDED bill; [dp-massive] refund forensic pinned)");
        if (CountActive(bridge, "int spent)") < 1)
            Fail("usefulness: the refund guard must TAKE the recorded bill (int spent) - a guard that models DeployCost itself re-opens the swap/zero-bill divergence (fresh-look MAJOR-1/2)");
        else Ok("usefulness: refund == spend by CONSTRUCTION - the guard receives the exact booked bill, it never re-computes a cost");
        if (CountActive(bridge, "\"[dp-massive] usefulness=failopen card=\"") != 1 ||
            CountActive(bridge, "\"[dp-massive] usefulness=skip card=\"") != 1)
            Fail("usefulness: the loud fail-open / skip forensics moved - economy decisions stay rules-visible (spec 4-C)");
        else Ok("usefulness: fail-open and skip decisions log LOUD at the economy layer (rules-visible)");

        // --- the strict economy rail (DataStore) + the persona swap rail: the
        // SAME single gate, each exactly once, each BEFORE its ranking/booking.
        var ds = ReadSrc("ImperialCommander2/Assets/Scripts/GameCore/DataStore.cs");
        if (CountActive(ds, "TacticalAI.TacticalAIBridge.MassiveBuyUseful( x )") != 1)
            Fail("usefulness: DataStore buy gate not exactly once (one call into the bridge's ONE law - a second implementation is drift)");
        else
        {
            int iHand  = ds.IndexOf("deploymentHand.MinusDeployed()", StringComparison.Ordinal);
            int iGate  = ds.IndexOf("TacticalAI.TacticalAIBridge.MassiveBuyUseful( x )", StringComparison.Ordinal);
            int iCount = ds.IndexOf("if ( candidates.Count == 0 )", StringComparison.Ordinal);
            if (!(iHand >= 0 && iHand < iGate && iGate < iCount))
                Fail("usefulness: DataStore gate order moved - the USEFUL filter belongs between the hand and the candidate list (dead candidates gone BEFORE the OrderBy rerank)");
            else Ok("usefulness: strict economy filters dead Massive BEFORE the OrderBy (skip + rerank on the untouched cost law)");
        }
        var ps = ReadSrc("ImperialCommander2/Assets/Scripts/TacticalAI/PersonaState.cs");
        if (CountActive(ps, "TacticalAIBridge.MassiveBuyUseful(") != 2)
            Fail("usefulness: swap rail gate calls " + CountActive(ps, "TacticalAIBridge.MassiveBuyUseful(") +
                 " != 2 (plain card AND elite asked - neither burns budget on a useless Massive)");
        else
        {
            int iGate2 = ps.IndexOf("TacticalAIBridge.MassiveBuyUseful(", StringComparison.Ordinal);
            int iBook  = ps.IndexOf("_swapLedger.Book(PersonaSwaps.BaseOf(name));", StringComparison.Ordinal);
            if (!(iGate2 >= 0 && iGate2 < iBook))
                Fail("usefulness: the swap gate must precede the ledger booking - a refused swap books nothing");
            else Ok("usefulness: persona swap asks the SAME gate BEFORE booking (mode-frozen rails, one law)");
        }

        // --- the ONE deploy-trigger point (spec 4-D3-C2): the popup.
        var popup = ReadSrc("ImperialCommander2/Assets/Scripts/Saga/UI/SagaDeploymentPopup.cs");
        if (CountActive(popup, "TryRefundUselessMassive(") != 1)
            Fail("usefulness: refund asked " + CountActive(popup, "TryRefundUselessMassive(") +
                 " times != 1 - the refund lives at the ONE deploy trigger, nowhere else");
        else Ok("usefulness: the refund fires at exactly ONE place, the deploy trigger in the popup (no economy rebuild)");
        if (popup.IndexOf("TryRefundUselessMassive( g41e, lastManual, ap41e )", StringComparison.Ordinal) < 0 ||
            popup.IndexOf("lastManual = manual;", StringComparison.Ordinal) < 0)
            Fail("usefulness: the manual-window exclusion (app proposes, table acts) vanished from the trigger call");
        else Ok("usefulness: human picks are excluded at the trigger (the table's call is never second-guessed)");
        if (CountActive(popup, "spentBy41e[") != 13 ||
            popup.IndexOf("spentBy41e.TryGetValue( g41e, out ap41e )", StringComparison.Ordinal) < 0)
            Fail("usefulness: the refund ledger changed shape - expected 13 exact-bill records (landing/mixed/d1/d2/onslaught incl. the zero-bill override lanes) and the trigger read");
        else Ok("usefulness: every paying rail records its EXACT bill per deployed instance (persona-swap and zero-bill override safe - refund == spend by construction)");
        if (popup.IndexOf("P41e REFUND CHAIN", StringComparison.Ordinal) < 0)
            Fail("usefulness: the rerank chain (refunded budget re-enters the buy ranking) vanished");
        else Ok("usefulness: refunded threat re-enters the buy ranking (chain law mirrors the final-round-dump lane)");
        // the never-touch rails (card law): HandleReinforcements and the
        // reinforcement chooser stay untouched by P41e.
        if (CountActive(popup, "HandleReinforcements") < 1 ||
            CountActive(popup, "TryRefundUselessMassive(") > 1)
            Fail("usefulness: the reinforcement rail (HandleReinforcements) must stay untouched and single-lane");
        else Ok("usefulness: reinforcement selection rails untouched (spec: never rewrite the selection logics)");

        // --- P80 (T. 20.12.): the mission's OWN random-draw event asks the
        // SAME single gate. RandomDeployment used to pick open groups by pure
        // RNG within the cost budget - a useless Massive drawn on an interior
        // map strands the whole deployment. Rejected draws leave the pool and
        // the loop redraws; a pool that runs dry deploys what was drawn
        // before. No second usefulness model, no invented replacement figures.
        var meh = ReadSrc("ImperialCommander2/Assets/Scripts/Saga/Managers/MissionEventHandler.cs");
        if (CountActive(meh, "TacticalAI.TacticalAIBridge.MassiveBuyUseful( cd )") != 1)
            Fail("P80: RandomDeployment draw gate not exactly once (the SAME one gate the buy rails ask - a second usefulness model is drift)");
        else
        {
            int iRejectDecl = meh.IndexOf("var rejectedP80 = new List<DeploymentCard>();", StringComparison.Ordinal);
            int iRejectFlt  = meh.IndexOf("!rejectedP80.Contains( x )", StringComparison.Ordinal);
            int iRngDraw    = meh.IndexOf("cd = p[rnd[0]];", StringComparison.Ordinal);
            int iGateP80    = meh.IndexOf("TacticalAI.TacticalAIBridge.MassiveBuyUseful( cd )", StringComparison.Ordinal);
            int iAccept     = meh.IndexOf("list.Add( cd );", StringComparison.Ordinal);
            int iRedrawLog  = meh.IndexOf("\"[dp-massive] RandomDeployment redraw card=\"", StringComparison.Ordinal);
            if (iRejectDecl < 0 || iRejectFlt < 0 || iRngDraw < 0 || iGateP80 < 0 || iAccept < 0 || iRedrawLog < 0)
                Fail("P80: draw-law markers missing (decl=" + iRejectDecl + " filter=" + iRejectFlt +
                     " draw=" + iRngDraw + " gate=" + iGateP80 + " accept=" + iAccept + " log=" + iRedrawLog + ")");
            else if (!(iRejectDecl < iRejectFlt && iRejectFlt < iRngDraw &&
                       iRngDraw < iGateP80 && iGateP80 < iAccept && iGateP80 < iRedrawLog))
                Fail("P80: draw-law order moved - the rejection pool must exist before the draw filter, the filter before the RNG, the gate between the draw and the acceptance, the redraw forensic with the rejection");
            else Ok("P80: RandomDeployment asks the ONE gate after drawing and BEFORE accepting - rejected Massive leave the pool (rejection rides the draw filter), the loop redraws, a dry pool deploys what was drawn before (no stranded deployment, Legacy bit-identical behind the gate's mode law)");
        }
    }
}
