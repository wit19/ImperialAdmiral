// SectionsGoalBelief.cs - P97 (T. ruling 29.12., card t_58b649de, follow-up
// to the P96 polarity law on the doctrine lane).
//
// The bug (same playtest log, mission HOTH9/White Noise): the goal_* LAGE
// keys paid +5 toward the mined critical-section zones WITHOUT EVER ASKING
// whether a hero was there. The dev.16 log shows the goal row firing while
// two lines above it the feed itself states all four heroes' fact anchors at
// the start section - and the panel line "Helden werden am Missionsziel
// vermutet" claimed an observation nobody had made. P96 silenced the leg for
// jagt missions only; THIS law is polarity-independent: no hero believed in
// the zone, no goal pressure - on ANY mission shape.
//
// The law under test (Core Doctrine, pure): HeroBelievedGoalZones keeps a
// mined zone only when the caller's hero-belief predicate says a hero's
// latest FACT anchor stands there. The bridge feeds SectionSpace.HeroSharpAt
// (the one P63 held-law truth - this harness pins the law, not a second
// belief rail). Null-Law: a null predicate - no belief layer at all, the
// feed-less legacy shape - passes every zone through bit-identically, so
// every pre-P97 board keeps its exact weights; zones absent means empty.
// The escape-zone leg of the caller is a different rail by printed law (the
// race to the exit is a real action under every polarity) and stays
// ungated - pinned here by documenting, not duplicating, that split.
//
// VECTOR DISCIPLINE: all relations hand-pinned (keep/drop/Null-Law
// equality, dedupe, playtest anchor hoth9_playtest_anchor: consoles mined,
// heroes' facts at the start zone -> empty -> no goal key, silent panel).
using System;
using System.Collections.Generic;
using System.Linq;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecGoalBelief()
        {
            var v = LoadJson("p97_goal_belief.json");

            foreach (var craw in Json.AsList(v["belief_cases"]))
            {
                var c = Json.AsDict(craw);
                var name = Json.AsStr(c["name"]);
                var zones = c.ContainsKey("zones") && c["zones"] != null
                    ? Json.AsList(c["zones"]).Select(Json.AsStr).ToList()
                    : null;
                Func<string, bool> believed = null;
                if (c.ContainsKey("sharp") && c["sharp"] != null)
                {
                    var sharp = new HashSet<string>(
                        Json.AsList(c["sharp"]).Select(Json.AsStr));
                    believed = z => sharp.Contains(z);
                }
                var got = Doctrine.HeroBelievedGoalZones(zones, believed)
                    .OrderBy(z => z, StringComparer.Ordinal).ToList();
                var want = Json.AsList(c["expect"]).Select(Json.AsStr)
                    .OrderBy(z => z, StringComparer.Ordinal).ToList();
                Check("p97_belief|" + name, string.Join(",", want),
                      string.Join(",", got));
            }
        }
    }
}
