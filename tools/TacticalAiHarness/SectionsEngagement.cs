// SectionsEngagement.cs - P86 (T. ruling 27.12., playtest 27.12.): the
// ENGAGEMENT FRESHNESS law (OverlordFocus.EngagementFresh).
//
// "Works at the objective" / "engaged the named figure" is a PRESENT-TENSE
// statement. A credit earned in round R is fresh in R (the turn-order fact,
// ReactionOrder's own ==vround reading) and in the NEXT imperial round (the
// empire plans one step behind the table); from R+2 it is EXPIRED unless
// re-earned. creditRound 0 (never earned, the Null-Law default) never
// carries. The playtest fingerprint: one window in round 2 pinned Shyla as
// objective actor - focus basis, +1 Bedrohung, guard targets - through
// round 8, because the bridge flags read the credit without age.
// Hand-pinned truth table (relations of the law, no golden vector needed).
using System;
using TacticalAI.Core;

namespace TacticalAiHarness
{
    public static partial class Program
    {
        static void SecEngagement()
        {
            // never-earned (Null-Law): never fresh, whatever the round.
            Check("p86.null_zero_r1", false, OverlordFocus.EngagementFresh(0, 1));
            Check("p86.null_zero_r8", false, OverlordFocus.EngagementFresh(0, 8));

            // earned in R: fresh IN R and in R+1, EXPIRED from R+2 on.
            Check("p86.fresh_same_round", true, OverlordFocus.EngagementFresh(3, 3));
            Check("p86.fresh_next_round", true, OverlordFocus.EngagementFresh(3, 4));
            Check("p86.expired_r_plus_2", false, OverlordFocus.EngagementFresh(3, 5));
            Check("p86.expired_end_of_mission", false, OverlordFocus.EngagementFresh(3, 12));

            // a credit never reads backwards (round rewind is never lawful):
            Check("p86.no_backwards", false, OverlordFocus.EngagementFresh(5, 3));

            // playtest replay: the ONLY window sat in round 2 -> the empire
            // carries her in r2 (in-round) and r3 (its next popup), then
            // every round r>=4 must come out unflagged until re-earning.
            for (int r = 2; r <= 8; r++)
                Check("p86.replay_r" + r, r <= 3,
                    OverlordFocus.EngagementFresh(2, r));

            // re-earning: she tries again in round 6 -> fresh in r6 and r7,
            // expired again from r8.
            Check("p86.reearned_r6_r6", true, OverlordFocus.EngagementFresh(6, 6));
            Check("p86.reearned_r6_r7", true, OverlordFocus.EngagementFresh(6, 7));
            Check("p86.reearned_r6_r8", false, OverlordFocus.EngagementFresh(6, 8));

            // round 1 is a normal round (no off-by-one at the mission edge):
            Check("p86.r1_r1", true, OverlordFocus.EngagementFresh(1, 1));
            Check("p86.r1_r2", true, OverlordFocus.EngagementFresh(1, 2));
            Check("p86.r1_r3", false, OverlordFocus.EngagementFresh(1, 3));
        }
    }
}
