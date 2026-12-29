// SectionsPolarityGate.cs - P96 (T. ruling 29.12., Player.log 'Weisses
// Rauschen' dev.16): the POLARITY LAW on the doctrine lane.
//
// The bug (from the real Player.log, mission HOTH9/White Noise): the feed
// side was honest (feedPosture=eliminate, wzPolaritaet=jagt - the printed
// directive "Verteidigt die Sicherheitskonsolen" belongs to the REBEL side,
// so the Imperium storms), but the doctrine layer still classified the
// mission as defend because MissionPosture() only saw that Terminal
// entities exist on the board. The defend weight row (blocker +15,
// aggressive -25) then rolled the search droid into "blocker" against the
// very object its own side has to assault, and the goal_stall LAGE key
// claimed heroes at the mission goal the printed rules never asked them to
// work at.
//
// The law under test (Core Doctrine, pure): PolarityGatePosture flips a
// structural "defend" to "hunt" EXACTLY under a "jagt" verdict - "schuetzt"
// (the Imperium defends its own object) and "neutral"/absent verdicts keep
// the structural posture bit-identical (Null-Law). GoalKeysSuppressed
// answers true ONLY for "jagt": on a storming mission the Rebels have no
// action AT their own objective, so the critical-section goal leg (and the
// honest "Helden werden am Missionsziel vermutet" panel line riding it)
// stays silent; the escape-zone leg of the caller is a different rail and
// stays ungated.
//
// VECTOR DISCIPLINE: all relations hand-pinned (flip-exactness, Null-Law
// equality, hunt-unchanged). hoth9_anchor walks the REAL verdict layer
// WorldEventVector.WachzonePolarityLayered over the literal playtest feed
// line (same DE protect-stem law already pinned by p95_vocab_hoth9) and
// asserts the doctrine posture that follows from the verdict - the playtest
// bug itself as a permanent vector.
using System;
using System.Collections.Generic;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecPolarityGate()
        {
            var v = LoadJson("p96_polarity_gate.json");

            foreach (var craw in Json.AsList(v["gate_cases"]))
            {
                var c = Json.AsDict(craw);
                var name = Json.AsStr(c["name"]);
                var structural = Json.AsStr(c["structural"]);
                string verdict = c.ContainsKey("verdict") && c["verdict"] != null
                    ? Json.AsStr(c["verdict"]) : null;
                Check("p96_gate|" + name,
                      Json.AsStr(c["expect"]),
                      Doctrine.PolarityGatePosture(structural, verdict));
            }

            foreach (var craw in Json.AsList(v["goal_cases"]))
            {
                var c = Json.AsDict(craw);
                var name = Json.AsStr(c["name"]);
                string verdict = c.ContainsKey("verdict") && c["verdict"] != null
                    ? Json.AsStr(c["verdict"]) : null;
                Check("p96_goal|" + name,
                      Json.AsBool(c["expect"]),
                      Doctrine.GoalKeysSuppressed(verdict));
            }

            // The playtest anchor: verdict over the literal HOTH9 feed line
            // (rebel-side campaign => objectiveForEmpire false; no mined
            // rules text => the word law of P92 speaks, exactly the shape
            // p95_vocab_hoth9 pins to posture=eliminate).
            var a = Json.AsDict(v["hoth9_anchor"]);
            var verdictHoth9 = WorldEventVector.WachzonePolarityLayered(
                Json.AsStr(a["objective"]), false, null);
            Check("p96_hoth9|verdict", Json.AsStr(a["expect_verdict"]), verdictHoth9);
            Check("p96_hoth9|posture", Json.AsStr(a["expect_posture"]),
                  Doctrine.PolarityGatePosture("defend", verdictHoth9));
        }
    }
}
