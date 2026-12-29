// SectionsGoalSuspect.cs - P98 (T. clarify ruling 29.12., card t_da6c3cc9,
// follow-up to P97's fact-gate on the goal rail).
//
// The gap P97 left open (T. asked about it directly: "wenn ein Held deployt
// wird, dann ignorierst du seine Position?"): the fact tier honours a
// SINGLE-entry deploy as a fact anchor (deploy-fakt), but a MULTI-entry
// mission ("HALF of the heroes here" x2) gives each hero only a SET of
// possible sections - no single-section claim until the first ring
// observation resolves who is where (P63 discipline: the AI never reads
// coordinates off the live board). So when a candidate zone IS the mission
// goal, P97's gate stayed silent even though half the rebels could be there.
//
// T. chose the graded answer: pay it, but pay it weaker. The law under test
// (Core Doctrine, pure): SuspectGoalZones keeps a mined zone only when the
// candidate predicate claims it AND the sharp predicate does not - a sharply
// believed zone belongs to the fact tier (goal_<p>, +5), an unresolved
// candidate pays the dosiert suspect_<p> row (+2, the printed 40% belief
// line), and the panel clause reads as a possibility ("a hero MAY still be
// at the mission objective"). Null-Law twice over: null sharp predicate or
// null candidate predicate returns EMPTY, so a board with no belief layer -
// where the fact tier already passes every zone ungated - mints no suspects
// and stays bit-identical to P97.
//
// VECTOR DISCIPLINE: all relations hand-pinned.
using System;
using System.Collections.Generic;
using System.Linq;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecGoalSuspect()
        {
            var v = LoadJson("p98_goal_suspect.json");

            foreach (var craw in Json.AsList(v["suspect_cases"]))
            {
                var c = Json.AsDict(craw);
                var name = Json.AsStr(c["name"]);
                var zones = c.ContainsKey("zones") && c["zones"] != null
                    ? Json.AsList(c["zones"]).Select(Json.AsStr).ToList()
                    : null;
                Func<string, bool> sharp = null;
                if (c.ContainsKey("sharp") && c["sharp"] != null)
                {
                    var s = new HashSet<string>(Json.AsList(c["sharp"]).Select(Json.AsStr));
                    sharp = z => s.Contains(z);
                }
                Func<string, bool> cand = null;
                if (c.ContainsKey("cand") && c["cand"] != null)
                {
                    var s = new HashSet<string>(Json.AsList(c["cand"]).Select(Json.AsStr));
                    cand = z => s.Contains(z);
                }
                var got = Doctrine.SuspectGoalZones(zones, sharp, cand)
                    .OrderBy(z => z, StringComparer.Ordinal).ToList();
                var want = Json.AsList(c["expect"]).Select(Json.AsStr)
                    .OrderBy(z => z, StringComparer.Ordinal).ToList();
                Check("p98_suspect|" + name, string.Join(",", want),
                      string.Join(",", got));
            }
        }
    }
}
