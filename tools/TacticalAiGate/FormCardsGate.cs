// FORM CARDS live gate (zero fixtures, SHIPPED files): the Heart of the
// Empire shapeshifter data lane must not silently rot. Pins:
//   1. Languages/<loc>/form_cards.json exists for all 11 stores, parses,
//      and carries exactly the three printed form ids FORMCLW001/002/003;
//   2. the EN file is the MACHINE lane: ten mirror stores byte-identical
//      (ui.json mirror law), De carries translated DISPLAY fields but the
//      SAME machine fields (id, subname, matchesIds, order, accuracyMod,
//      swapRedToBlue, moveAtActivation, conspireYellowDice,
//      conspireMaxTokens, losThroughFigures) and the same surge COUNT per
//      row - the loader always feeds EN surges to the AI, a De count drift
//      would mean a transcription error against the physical card;
//   3. accuracyMod agrees with the printed "+N Accuracy" value bar of the
//      EN row (present iff non-zero);
//   4. matchesIds exist in CardData/enemies.json and every matched printed
//      name is the family's print name (elite suffix allowed) - a form can
//      never be re-pointed at an unrelated card (Death Trooper regression:
//      the Clawdite trio is DG053/054/055, DG056 is NOT a shapeshifter);
//   5. NEGATIVE pin of the union surgery: in EVERY language overlay the
//      DG053/054/055 abilities lane is exactly the printed Shape/Shift pair
//      (or empty in no-ability overlays). The old GlowPuff union
//      (Assassin's Blade/Conspire/Fleet on the deployment card) must never
//      return: form abilities live ONLY on the form cards.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TacticalAI.Core;

public static class FormCardsGate
{
    static int fails = 0, checks = 0;
    static void Ok(bool cond, string what)
    {
        checks++;
        Console.WriteLine((cond ? "PASS " : "FAIL ") + what);
        if (!cond) { fails++; Environment.ExitCode = 1; }
    }

    static readonly string App = RepoRoot.App;
    static readonly string[] Locs =
        { "En", "Br", "De", "Es", "Fr", "Hu", "It", "Nl", "No", "Pl", "Ru" };
    static readonly string[] FormIds = { "FORMCLW001", "FORMCLW002", "FORMCLW003" };
    static readonly string[] FamilyIds = { "DG053", "DG054", "DG055" };
    const string PrintName = "Clawdite Shapeshifter";

    public static void Run()
    {
        Dictionary<string, object> en = null;
        string enRaw = null;
        foreach (var loc in Locs)
        {
            var path = Path.Combine(App, "Assets/Resources/Languages",
                                    loc, "form_cards.json");
            if (!File.Exists(path)) { Ok(false, "form_cards.json exists for " + loc); continue; }
            var raw = File.ReadAllText(path);
            object parsed;
            try { parsed = Json.Parse(raw.Trim()); }
            catch (Exception e) { Ok(false, "form_cards.json parses for " + loc + ": " + e.Message); continue; }
            var rows = Json.AsList(parsed);
            Ok(rows.Count == 3, loc + ": exactly 3 form rows (got " + rows.Count + ")");
            var byId = new Dictionary<string, Dictionary<string, object>>();
            foreach (var r in rows)
            {
                var d = Json.AsDict(r);
                var id = Json.AsStr(Json.Get(d, "id", ""));
                byId[id] = d;
            }
            foreach (var fid in FormIds)
                Ok(byId.ContainsKey(fid), loc + ": row " + fid + " present");
            // display invariants (every locale)
            foreach (var fid in FormIds)
            {
                if (!byId.TryGetValue(fid, out var d)) continue;
                var ab = Json.AsList(Json.Get(d, "abilities", new List<object>()));
                var sg = Json.AsList(Json.Get(d, "surges", new List<object>()));
                Ok(ab.Count > 0 && sg.Count > 0,
                   loc + "/" + fid + ": abilities box and surge box non-empty");
            }
            if (loc == "En")
            {
                en = Combine(byId); enRaw = raw;
                Ok(byId.Count == 3, "En: no surplus form ids");
                // accuracyMod == printed value bar
                foreach (var fid in FormIds)
                {
                    if (!byId.TryGetValue(fid, out var d)) continue;
                    var line = Json.AsStr(Json.Get(d, "accuracyLine", null));
                    int mod = Json.AsInt(Json.Get(d, "accuracyMod", -99));
                    int n = line == null ? 0 : ParsePlusN(line);
                    Ok(mod == n && n >= 0,
                       "En/" + fid + ": accuracyMod " + mod + " == printed bar +" + n);
                }
                // machine fields complete (fail-closed on a dropped key)
                foreach (var fid in FormIds)
                {
                    if (!byId.TryGetValue(fid, out var d)) continue;
                    foreach (var k in new[] { "id", "name", "subname", "matchesIds", "order",
                        "accuracyMod", "swapRedToBlue", "moveAtActivation",
                        "conspireYellowDice", "conspireMaxTokens", "losThroughFigures" })
                        Ok(d.ContainsKey(k), "En/" + fid + ": machine key " + k + " present");
                }
            }
            else if (loc != "De")
            {
                Ok(raw == enRaw, loc + ": form_cards.json byte-identical EN mirror");
            }
            else
            {
                // De: machine fields equal, display fields translated
                foreach (var fid in FormIds)
                {
                    if (!byId.TryGetValue(fid, out var d) || !Machine(en, fid, out var e))
                    { Ok(false, "De/" + fid + ": comparable row"); continue; }
                    Ok(Json.AsStr(Json.Get(d, "id", "")) == fid, "De/" + fid + ": id lane holds the machine id");
                    Ok(Json.AsStr(Json.Get(d, "subname", "")) == PrintName,
                       "De/" + fid + ": subname stays the print correspondence");
                    Ok(Join(Json.Get(d, "matchesIds", null)) == Join(Json.Get(e, "matchesIds", null)),
                       "De/" + fid + ": matchesIds identical");
                    Ok(Json.AsInt(Json.Get(d, "order", -1)) == Json.AsInt(Json.Get(e, "order", -2)),
                       "De/" + fid + ": order identical");
                    foreach (var k in new[] { "accuracyMod", "moveAtActivation",
                        "conspireYellowDice", "conspireMaxTokens" })
                        Ok(Json.AsInt(Json.Get(d, k, -1)) == Json.AsInt(Json.Get(e, k, -2)),
                           "De/" + fid + ": " + k + " identical");
                    foreach (var k in new[] { "swapRedToBlue", "losThroughFigures" })
                        Ok(Json.AsBool(Json.Get(d, k, false)) == Json.AsBool(Json.Get(e, k, true)),
                           "De/" + fid + ": " + k + " identical");
                    Ok(Json.AsList(Json.Get(d, "surges", new List<object>())).Count ==
                       Json.AsList(Json.Get(e, "surges", new List<object>())).Count,
                       "De/" + fid + ": surge count matches the printed box");
                }
            }
        }

        // 4: matchesIds point at real family cards with the print name
        var cardData = File.ReadAllText(Path.Combine(App, "Assets/Resources/CardData/enemies.json"));
        foreach (var dgId in FamilyIds)
        {
            var nm = PrintedName(cardData, dgId);
            Ok(nm != null && (nm == PrintName || nm == PrintName + " (Elite)"),
               "CardData " + dgId + ": printed name is the Clawdite family (got '" + nm + "')");
        }
        if (en != null)
            foreach (var fid in FormIds)
            {
                if (!Machine(en, fid, out var d)) continue;
                var ids = Json.AsList(Json.Get(d, "matchesIds", new List<object>()));
                var joined = Join(Json.Get(d, "matchesIds", null));
                Ok(ids.Count == FamilyIds.Length, fid + ": matchesIds covers the trio");
                foreach (var o in ids)
                {
                    var id = Json.AsStr(o);
                    var nm = PrintedName(cardData, id);
                    Ok(nm != null, fid + ": matchesId " + id + " exists in CardData");
                    Ok(id != "DG056", fid + ": never re-pointed at DG056 (Death Trooper)");
                }
                Ok(!joined.Contains("DG056"), fid + ": matchesIds free of DG056");
            }

        // 5: union surgery negative pin over ALL 11 language overlays
        foreach (var loc in Locs)
        {
            var path = Path.Combine(App, "Assets/Resources/Languages", loc,
                                    "DeploymentGroups/enemies.json");
            var s = File.ReadAllText(path);
            foreach (var dgId in FamilyIds)
            {
                var names = AbilityNamesFor(s, dgId);
                if (names == null) { Ok(false, loc + "/" + dgId + ": card row found"); continue; }
                bool clean = names.Count == 0 ||
                    (loc == "En" && Eq(names, new[] { "Shape", "Shift" })) ||
                    (loc == "De" && Eq(names, new[] { "Gestalt", "Wandler" }));
                Ok(clean, loc + "/" + dgId + ": abilities lane is the printed Shape/Shift pair or empty (got " +
                   string.Join("/", names) + ")");
            }
        }
        Console.WriteLine("FormCardsGate: " + checks + " checks, " + fails + " failures");
    }

    static bool Eq(List<string> a, string[] b)
    {
        if (a.Count != b.Length) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static Dictionary<string, object> Combine(Dictionary<string, Dictionary<string, object>> byId)
    {
        // EN snapshot keyed "id.<field>" for later machine comparison
        var m = new Dictionary<string, object>();
        foreach (var kv in byId)
            foreach (var f in kv.Value) m[kv.Key + "." + f.Key] = f.Value;
        return m;
    }

    static bool Machine(Dictionary<string, object> en, string fid, out Dictionary<string, object> d)
    {
        // rebuild a row dict from the EN snapshot (Combine) for comparison
        d = new Dictionary<string, object>();
        var prefix = fid + ".";
        foreach (var kv in en)
            if (kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                d[kv.Key.Substring(prefix.Length)] = kv.Value;
        return d.Count > 0;
    }

    static string Join(object v)
    {
        if (v == null) return "";
        var sb = new StringBuilder();
        foreach (var o in Json.AsList(v)) sb.Append('|').Append(Json.AsStr(o));
        return sb.ToString();
    }

    static int ParsePlusN(string line)
    {
        var digits = "";
        foreach (var c in line) if (char.IsDigit(c)) digits += c; else if (digits.Length > 0) break;
        return int.TryParse(digits, out var n) ? n : -1;
    }

    // "name" of the raw (untranslated) CardData card carrying "id": "<dgId>"
    static string PrintedName(string s, string dgId)
    {
        var key = "\"id\": \"" + dgId + "\"";
        var i = s.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        var start = s.LastIndexOf("\"name\":", i, StringComparison.Ordinal);
        if (start < 0) return null;
        var m = System.Text.RegularExpressions.Regex.Match(
            s.Substring(start, i - start), "^\"name\":\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    // ability names inside the overlay card object that carries "id": dgId;
    // null = card row missing (the trio ships in every language file)
    static List<string> AbilityNamesFor(string s, string dgId)
    {
        var key = "\"id\": \"" + dgId + "\"";
        var i = s.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        // walk back to the innermost opening brace (the card object; the
        // abilities brace sits AFTER the id line) and forward to its match.
        // Indentation varies per language overlay - never anchor on tabs.
        int st = s.LastIndexOf('{', i);
        if (st < 0) return null;
        int d2 = 0, j = st;
        while (j < s.Length)
        {
            var c = s[j];
            if (c == '{') d2++;
            else if (c == '}') { d2--; if (d2 == 0) break; }
            j++;
        }
        var obj = s.Substring(st, j + 1 - st);
        var m = System.Text.RegularExpressions.Regex.Match(obj, "\"abilities\":\\s*\\[(.*?)\\]",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        var names = new List<string>();
        if (!m.Success) return names;         // empty lane = no abilities printed
        foreach (System.Text.RegularExpressions.Match a in
                 System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "\"name\":\\s*\"([^\"]*)\""))
            names.Add(a.Groups[1].Value);
        return names;
    }
}
