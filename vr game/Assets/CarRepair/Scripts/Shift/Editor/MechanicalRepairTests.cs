#if UNITY_EDITOR || WORKSHOP_MECHANICS_TESTS
using System;
namespace CarRepair.Editor
{
    public static class MechanicalRepairTests
    {
#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/CarRepair/Verify mechanical repair rules")]
#endif
        public static void Verify()
        {
            var bracket = new BracketRepair(true);
            Require(!bracket.PinTest(true), "A bent bracket must fail the pin fixture.");
            bracket.Pull(.04f, false);
            Require(bracket.Bend == BracketRepair.InitialBend, "Unclamped pulls must leave the bend unchanged.");
            bracket.Pull(.03f, true);
            Require(bracket.Bend > 0f && bracket.Bend < BracketRepair.InitialBend, "A small pull should visibly start the repair.");
            bracket.Pull(.30f, true);
            Require(!bracket.PinTest(false), "A misaligned release must miss the gauge.");
            Require(bracket.PinTest(true), "A flat bracket should fit both pins.");
            bracket.Installed = true;
            Require(!bracket.Rock(false, false), "Both mounts are loose.");
            bracket.Mounts[0].Turn(false);
            bracket.Mounts[0].Turn(false);
            Require(!bracket.Rock(false, false), "One tight mount cannot pass.");
            bracket.Mounts[1].Turn(false);
            bracket.Mounts[1].Turn(false);
            Require(!bracket.Rock(true, false), "A support hand hides the symptom.");
            Require(!bracket.Rock(false, true), "Put the ratchet down before final inspection.");
            Require(bracket.Rock(false, false) && bracket.Verified, "Unbraced shake should verify both tight mounts.");
            bracket.Mounts[1].Turn(true);
            Require(!bracket.Verified, "Loosening an inspected mount must revoke its result.");
            bracket.Mounts[1].Turn(false);
            Require(!bracket.Verified, "Retightening a mount requires a fresh shake.");

            var shortStrokes=new RatchetStroke();
            shortStrokes.Sample(0,false);
            for(int i=0;i<12;i++)
            {
                Require(!shortStrokes.Sample(2,false),"Tracking jitter advanced a bolt.");
                Require(!shortStrokes.Sample(0,false),"Tracking jitter advanced a bolt on return.");
            }
            shortStrokes.Reset();
            shortStrokes.Sample(0,false);
            Require(!shortStrokes.Sample(14,false) && !shortStrokes.Sample(0,false),"First short sweep must be partial.");
            Require(!shortStrokes.Sample(14,false) && !shortStrokes.Sample(0,false) && shortStrokes.Sample(14,false),
                "Three small swings must advance a seated ratchet without undoing earlier drive.");
            foreach (bool loosen in new[] { false, true })
            {
                var seated = new RatchetStroke();
                var bolt = new MechanicalBolt(loosen, () => { });
                int clicks = 0;
                seated.Sample(0f, loosen);
                for (int i = 0; i < 8 && clicks < 2; ++i)
                {
                    if (seated.Sample(loosen ? -14f : 14f, loosen))
                    {
                        Require(bolt.Turn(loosen), "The small drive must advance the physical bolt.");
                        ++clicks;
                    }
                    Require(!seated.Sample(0f, loosen), "A free return must never drive the bolt.");
                }
                Require(clicks == 2 && bolt.Steps == (loosen ? 0 : 2),
                    "Repeated identical 14-degree swings must finish both detents without lifting the socket.");
            }
            var stroke = new RatchetStroke();
            Require(!stroke.Sample(170, false), "Initial orientation must not count.");
            Require(!stroke.Sample(-175, false), "Partial turn across wrap must not count.");
            Require(stroke.Sample(-159, false), "A 31 degree working stroke must count.");
            Require(!stroke.Sample(-127, false), "A return stroke is required before the next click.");
            Require(!stroke.Sample(-161, false), "Return travel must not advance a fastener.");
            Require(stroke.Sample(-129, false), "Second forward stroke should advance.");
            stroke.Reset();
            Require(!stroke.Sample(100, true) && stroke.Sample(65, true), "Loosening must use the opposite working direction.");

            var cover = new CoverRepair();
            cover.Wipe();
            cover.Idle(5.0f);
            Require(!cover.Inspect() && cover.Wet, "A cracked cover must leak after a clean idle.");
            cover.Replacement = true;
            cover.Gasket = true;
            for (int i = 0; i < 4; i++) { cover.Bolts[i].Turn(true); cover.Bolts[i].Turn(true); }
            for (int i = 0; i < 3; i++) { cover.Bolts[i].Turn(false); cover.Bolts[i].Turn(false); }
            cover.Wipe(); cover.Idle(5f);
            Require(!cover.Inspect() && cover.Wet, "A loose corner must seep.");
            cover.Bolts[3].Turn(false); cover.Bolts[3].Turn(false);
            cover.Gasket = false;
            cover.Wipe(); cover.Idle(5f);
            Require(!cover.Inspect() && cover.Wet, "A lifted gasket must seep with four tight bolts.");
            cover.Gasket = true;
            cover.Wipe(); cover.Idle(4.9f);
            Require(!cover.Inspect(), "A shortened ignition test gives no delivery evidence.");
            cover.Wipe(); cover.Idle(5.01f);
            Require(cover.Inspect() && cover.Verified, "Fresh inspection after five dry seconds should pass.");
            cover.Bolts[0].Turn(true);
            Require(!cover.Verified, "Changing a cover bolt must invalidate the cover test.");
            Require(!cover.Inspect(), "The previous ignition run cannot verify a changed assembly.");

            var shift = new ShiftRun();
            Require(shift.CanBegin(0) && shift.CanBegin(1) && shift.CanBegin(2) && !shift.CanBegin(3),
                "ShiftRun must expose exactly 3 selectable vehicles.");
            Require(!shift.CanBuyUpgrade(ToolUpgrade.TurboWash) && !shift.BuyUpgrade(ToolUpgrade.TurboWash),
                "Cannot buy upgrades with zero balance.");
            int t0 = shift.Begin(0);
            shift.Verify(t0, true);
            Require(shift.Deliver(t0) && shift.HasDelivered(0) && shift.NextRecommendedJob == 1,
                "Delivering vehicle 1 should advance recommendation to vehicle 2.");
            int pay0 = shift.RecordPayout(0, 0);
            Require(pay0 == 500 && shift.Balance == 500 && shift.HasAffordableUpgrade,
                "Perfect first sedan should pay $420 + $80 bonus.");
            Require(shift.BuyUpgrade(ToolUpgrade.TurboWash) && shift.HasUpgrade(ToolUpgrade.TurboWash) && shift.Balance == 340,
                "Buying TurboWash ($160) must deduct balance and mark equipped.");
            Require(!shift.BuyUpgrade(ToolUpgrade.TurboWash), "Duplicate upgrade purchase must be rejected.");
            Require(shift.BuyUpgrade(ToolUpgrade.ProKit) && shift.Balance == 120,
                "Buying ProKit ($220) must deduct balance.");
            Require(shift.GoalUpgradesDone && shift.ClaimGoalBonuses() == 100 && shift.Balance == 220 && shift.ClaimGoalBonuses() == 0,
                "Reaching 2 upgrades must award the $100 goal bonus exactly once.");
            int t0Replay = shift.Begin(0);
            shift.Verify(t0Replay, true);
            Require(shift.Deliver(t0Replay) && !shift.LastDeliveryWasFirst,
                "Replaying an already delivered car must flag LastDeliveryWasFirst=false.");
            Require(shift.RecordPayout(0, 0, false) == 200,
                "Replay payout must award practice bonus ($100 + $40 + $60 ProKit) instead of full contract fee.");
            int t1 = shift.Begin(1);
            shift.Verify(t1, true);
            Require(shift.Deliver(t1) && shift.LastDeliveryWasFirst && shift.RecordPayout(1, 0, true) == 480,
                "ProKit must add $60 specialist bonus to vehicle 2 ($340 + $80 + $60).");
            Require(shift.GoalRevenueDone && shift.ClaimGoalBonuses() == 100,
                "Crossing $1,000 total earned must award the revenue goal bonus.");
            int t2 = shift.Begin(2);
            shift.Verify(t2, true);
            Require(shift.Deliver(t2) && shift.ShiftComplete && shift.CompletedCount == 3 && shift.GoalsCompletedCount == 3,
                "Delivering all 3 vehicles must complete the shift and all 3 shift goals.");
            shift.Reset();
            Require(shift.Balance == 0 && shift.TotalEarned == 0 && shift.UpgradedCount == 0 && !shift.ShiftComplete,
                "Shift reset must clear balance, total earned, deliveries and upgrades.");

            // Verify cascading goal bonus: earning the Upgrade Goal (+$100) pushing TotalEarned >= $1000
            // must immediately unlock and claim the Revenue Goal (+$100) in the same ClaimGoalBonuses() call.
            int c0 = shift.Begin(0); shift.Verify(c0, true); shift.Deliver(c0); shift.RecordPayout(0, 0, true); // $500
            int c1 = shift.Begin(1); shift.Verify(c1, true); shift.Deliver(c1); shift.RecordPayout(1, 0, true); // +$420 = $920
            Require(shift.BuyUpgrade(ToolUpgrade.TurboWash) && shift.BuyUpgrade(ToolUpgrade.LedLamp),
                "Should afford two upgrades ($160 + $140) after two deliveries.");
            Require(shift.ClaimGoalBonuses() == 200 && shift.TotalEarned == 1120 && shift.GoalUpgradesDone && shift.GoalRevenueDone,
                "Upgrade goal ($100) crossing $1,000 revenue target must cascade Revenue goal ($100) in one call.");
        }

        static void Require(bool passed, string reason)
        {
            if (!passed) throw new InvalidOperationException(reason);
        }
    }
}
#endif
