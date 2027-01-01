// FORM LAW (Heart of the Empire shapeshifter forms, Thomas ruling
// 01.01.: the HUMAN manages Shape/Shift and the power tokens - the AI
// never picks or switches a form; it only fights with the printed values
// of the form card that lies on the table. Fairness: a form card sits
// face-up under the deployment card, so reading it is public data.)
//
// The overlay runs on the RECORD dictionary before FromRecord, so every
// downstream printed-value law (KwAcc accuracy keyword, SurgeAcc/SurgeDmg
// surge parsing, printed attack pool, speed as the activation MP budget)
// reads the form's printed values with ZERO new Core fields - the same
// lane-encoding the Tripod/Officer belts use. Canonical EN surges from
// the machine lane (form_cards.json, locale-invariant by FormCardsGate).
//
// Encoding table (printed fact -> lane token):
//   form surges        -> "surges" lane appended (form box order first)
//   "+N Accuracy" bar  -> keywords lane "+N Accuracy" (KwAcc token, P42b)
//   Rifleman           -> attack pool: 1 red die replaced by 1 blue die
//                         (printed "when you declare an attack, replace")
//   Fleet              -> speed lane +2 (the activation MP budget IS the
//                         printed speed; Fleet adds 2 MP at activation)
//   Priority Target    -> keywords lane "PriorityTarget" (Focus law below)
//   Conspire           -> nothing: the yellow die buys POWER TOKENS, which
//                         the human manages - no damage, no EV, no token
//                         system in the app (Thomas ruling).
using System;
using System.Collections.Generic;

namespace TacticalAI.Core
{
    /// <summary>Machine fields of one form card row (identical in every
    /// language store by gate law; the bridge builds these from
    /// DataStore.formCardsEn).</summary>
    public sealed class FormFacts
    {
        public string Name = "";
        public string[] Surges = Array.Empty<string>();
        public int AccuracyMod;
        public bool SwapRedToBlue;
        public int FleetMp;
        public bool LosThroughFigures;
        public int ConspireYellowDice;
    }

    public static class FormLaw
    {
        /// <summary>Canonical keyword token of the printed Priority Target
        /// rule (lane value, not a new field - CardFieldWhitelist intact).</summary>
        public const string PriorityTargetToken = "PriorityTarget";

        /// <summary>Returns a NEW record dictionary carrying the form's
        /// printed lanes on top of the base card record. The base record
        /// and the base catalog card are never mutated (form off ==
        /// bit-identical canon). Null-safe: a null/empty facts object
        /// returns the SAME dictionary instance it was given (Null-Law).</summary>
        public static Dictionary<string, object> OverlayRecord(
            Dictionary<string, object> rec, FormFacts f)
        {
            if (rec == null || f == null) return rec;
            if (f.Surges.Length == 0 && f.AccuracyMod == 0 && !f.SwapRedToBlue &&
                f.FleetMp == 0 && !f.LosThroughFigures)
                return rec;                       // formless -> same instance
            var o = new Dictionary<string, object>(rec);

            // surges: form box first, printed base box behind it (a form
            // card ADDS its text box to the deployment card)
            var baseSurges = rec.ContainsKey("surges") && rec["surges"] is string[] bs
                ? bs : Array.Empty<string>();
            if (f.Surges.Length > 0)
            {
                var sg = new List<string>(f.Surges);
                foreach (var s in baseSurges) sg.Add(s);
                o["surges"] = sg.ToArray();
            }

            // accuracy keyword token (KwAcc reads "+N Accuracy" verbatim)
            var kws = new List<string>();
            if (rec.TryGetValue("keywords", out var kv) && kv is string[] ks)
                kws.AddRange(ks);
            if (f.AccuracyMod > 0)
            {
                var tok = "+" + f.AccuracyMod + " Accuracy";
                if (!kws.Contains(tok)) kws.Add(tok);
            }
            if (f.LosThroughFigures && !kws.Contains(PriorityTargetToken))
                kws.Add(PriorityTargetToken);
            if (kws.Count > 0) o["keywords"] = kws.ToArray();

            // Rifleman: replace ONE red die with one blue die in the pool
            if (f.SwapRedToBlue && rec.TryGetValue("attacks", out var av) && av is string[] att)
            {
                var pool = new List<string>(att);
                for (int i = 0; i < pool.Count; i++)
                    if (pool[i] == "Red") { pool[i] = "Blue"; break; }
                o["attacks"] = pool.ToArray();
            }

            // Fleet: +2 movement points at the start of the activation;
            // the activation MP budget is the printed speed lane.
            if (f.FleetMp > 0 && rec.TryGetValue("speed", out var sv))
            {
                long spd = sv is long l ? l : Convert.ToInt64(sv);
                o["speed"] = (object)(spd + f.FleetMp);
            }
            return o;
        }

        /// <summary>UNIQUEITY law of the Form Cards (Consolidated Rules):
        /// with several shapeshifters in play only ONE copy of each form
        /// may be in play. Pure filter: the family rows minus the form ids
        /// currently held. Input order (printed box order) is preserved.</summary>
        public static List<string> AvailableForms(
            IEnumerable<string> familyFormIds, ICollection<string> heldFormIds)
        {
            var outl = new List<string>();
            if (familyFormIds == null) return outl;
            foreach (var id in familyFormIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (heldFormIds != null && heldFormIds.Contains(id)) continue;
                outl.Add(id);
            }
            return outl;
        }

        /// <summary>PRIORITY TARGET (printed "Figures do not block line of
        /// sight for your attacks"): the dynamic figure blockers drop out
        /// of the attacker's LOS queries. Walls and doors stay (it is a
        /// FIGURE rule only). Called by the LOS legality gate.</summary>
        public static bool LosThroughFigures(DeploymentCard card)
        {
            return card != null && card.Keywords != null &&
                   card.Keywords.Contains(PriorityTargetToken);
        }
    }
}
