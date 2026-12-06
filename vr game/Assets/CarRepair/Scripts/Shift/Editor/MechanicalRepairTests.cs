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
            var shortStrokes = new RatchetStroke();
            shortStrokes.Sample(0, false);
            for (int i = 0; i < 12; i++)
            {
                Require(!shortStrokes.Sample(2, false), "Tracking jitter advanced a bolt.");
                Require(!shortStrokes.Sample(0, false), "Tracking jitter advanced a bolt on return.");
            }
            shortStrokes.Reset();
            shortStrokes.Sample(0, false);
            Require(!shortStrokes.Sample(14, false) && !shortStrokes.Sample(0, false), "First short sweep must be partial.");
            Require(!shortStrokes.Sample(14, false) && !shortStrokes.Sample(0, false) && shortStrokes.Sample(14, false),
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

            var pressure = new WheelPressureTest();
            Require(!pressure.RemoveCore(), "Pressurized stem must block core removal.");
            pressure.Spray(true);
            pressure.Observe(0.75f, true);
            Require(pressure.ValveBubbles, "Faulty pressurized valve must produce leak bubbles.");
            pressure.Vent();
            Require(pressure.RemoveCore() && pressure.EmptyStem, "Vented stem must allow core removal.");
            Require(pressure.InstallCore() && pressure.Replaced && !pressure.EmptyStem, "Empty stem must accept new core.");
            pressure.Fill();
            pressure.Spray(true);
            pressure.Observe(2.6f, true);
            Require(pressure.Passed, "240 kPa stem with new core must pass leak verification.");

            // Non-linear economy & S/A/C grading verification
            var shift = new ShiftRun();
            Require(shift.CanBegin(0) && shift.CanBegin(1) && shift.CanBegin(2) && !shift.CanBegin(3),
                "ShiftRun must expose exactly 3 selectable vehicles.");
            Require(shift.Balance == ShiftRun.StartingBalance && shift.TotalEarned == 0 && shift.HasAffordableUpgrade,
                "ShiftRun must start with $220 opening grant and 0 earned revenue.");
            Require(shift.BuyUpgrade(ToolUpgrade.TurboWash) && shift.HasUpgrade(ToolUpgrade.TurboWash) && shift.Balance == 60,
                "Opening $220 grant must immediately afford TurboWash ($160), leaving $60.");
            Require(!shift.BuyUpgrade(ToolUpgrade.TurboWash), "Duplicate upgrade purchase must be rejected.");
            Require(!shift.CanBuyUpgrade(ToolUpgrade.ProKit), "Remaining $60 must not afford ProKit ($220).");

            // Grade C early incomplete handover: pays $80 once, does NOT mark vehicle delivered, blocks infinite farming
            int tc0 = shift.Begin(0);
            Require(shift.DeliverWithGrade(tc0, ShiftGrade.C) && !shift.HasDelivered(0) && shift.CompletedCount == 0,
                "Grade C incomplete handover must not mark the vehicle delivered.");
            int payC1 = shift.RecordGradedPayout(0, ShiftGrade.C, 0, false, wastedPartsCost: 30);
            Require(payC1 == 50 && shift.Balance == 110 && shift.LastStars == 1 && shift.LastWastePenalty == 30,
                "First Grade C check should pay $80 minus $30 wasted parts = +$50.");
            int tc0Repeat = shift.Begin(0);
            shift.DeliverWithGrade(tc0Repeat, ShiftGrade.C);
            Require(shift.RecordGradedPayout(0, ShiftGrade.C, 0, false, 0) == 0 && shift.Balance == 110,
                "Repeated Grade C bailouts on the same car must pay $0 to prevent farming.");

            // Grade A standard pass on Car #1: $420 base + $40 craft = $460, marks delivered
            int ta0 = shift.Begin(0);
            Require(shift.DeliverWithGrade(ta0, ShiftGrade.A) && shift.HasDelivered(0) && shift.NextRecommendedJob == 1,
                "Grade A pass on Car #1 must mark vehicle 1 delivered and recommend vehicle 2.");
            int payA0 = shift.RecordGradedPayout(0, ShiftGrade.A, 0, shift.LastDeliveryWasFirst, 0);
            Require(payA0 == 460 && shift.LastHiddenBonus == 0 && shift.LastStars == 2 && shift.Balance == 570,
                "Grade A first pass on Car #1 must pay $420 + $40 = $460.");

            // Replay Car #1 to discover hidden hazard -> upgrades best grade to S and awards +$120 HiddenHazardBonus once!
            int ts0Replay = shift.Begin(0);
            Require(shift.DeliverWithGrade(ts0Replay, ShiftGrade.S) && !shift.LastDeliveryWasFirst &&
                shift.HasBestGrade(0, out var g0) && g0 == ShiftGrade.S,
                "Replaying Car #1 to Rank S must upgrade BestGrade to S.");
            int payS0Replay = shift.RecordGradedPayout(0, ShiftGrade.S, 0, false, 0);
            Require(payS0Replay == 260 && shift.LastHiddenBonus == 120 && shift.LastStars == 3,
                "Rank S replay must award $100 practice + $40 craft + $120 hidden discovery bonus = $260.");

            // Buy second upgrade (ProKit $220) -> triggers $100 Upgrade Goal bonus!
            Require(shift.BuyUpgrade(ToolUpgrade.ProKit) && shift.GoalUpgradesDone && shift.ClaimGoalBonuses() == 100,
                "Buying 2nd upgrade must award $100 upgrade goal bonus once.");

            // First-try Rank S on Car #2 with ProKit: $340 base + $80 craft + $120 hidden + $60 ProKit = $600 -> crosses $1000 revenue!
            int ts1 = shift.Begin(1);
            Require(shift.DeliverWithGrade(ts1, ShiftGrade.S) && shift.LastDeliveryWasFirst,
                "First pass on Car #2 must flag LastDeliveryWasFirst.");
            int payS1 = shift.RecordGradedPayout(1, ShiftGrade.S, 0, true, 0);
            Require(payS1 == 600 && shift.GoalRevenueDone && shift.ClaimGoalBonuses() == 100,
                "Rank S on Car #2 with ProKit must pay $600 and unlock the $1,000 revenue goal bonus.");

            // Complete Car #3 -> ShiftComplete & all 3 goals done!
            int ts2 = shift.Begin(2);
            Require(shift.DeliverWithGrade(ts2, ShiftGrade.S) && shift.ShiftComplete && shift.CompletedCount == 3 && shift.GoalsCompletedCount == 3,
                "Delivering all 3 vehicles must complete the shift and all 3 shift goals.");

            shift.Reset();
            Require(shift.Balance == ShiftRun.StartingBalance && shift.TotalEarned == 0 && shift.UpgradedCount == 0 && !shift.ShiftComplete,
                "Shift reset must restore $220 starting grant and clear earned revenue, deliveries and upgrades.");
        }

        static void Require(bool passed, string reason)
        {
            if (!passed) throw new InvalidOperationException(reason);
        }
    }
}
#endif
