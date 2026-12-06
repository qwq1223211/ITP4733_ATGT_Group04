using System;

namespace CarRepair
{
    public enum ToolUpgrade
    {
        TurboWash = 0,
        SpeedRatchet = 1,
        LedLamp = 2,
        ProKit = 3,
    }

    public enum ShiftGrade
    {
        C = 0,
        A = 1,
        S = 2,
    }

    /// <summary>Delivery records, grades, and purchased upgrades live for one shift. Starts with $220 opening shop grant.</summary>
    [Serializable]
    public sealed class ShiftRun
    {
        public const int VehicleCount = 3;
        public const int UpgradeCount = 4;
        public const int StartingBalance = 220;
        public const int HiddenHazardBonus = 120;
        public const int PartialInspectionFee = 80;
        public const int RevenueGoalTarget = 1000;
        public const int UpgradeGoalTarget = 2;
        public const int GoalReward = 100;
        public static readonly int[] BasePayouts = { 420, 340, 380 };
        public static readonly int[] UpgradePrices = { 160, 200, 140, 220 };

        readonly bool[] delivered = new bool[VehicleCount];
        readonly bool[] hiddenBonusClaimed = new bool[VehicleCount];
        readonly bool[] partialClaimed = new bool[VehicleCount];
        readonly ShiftGrade[] bestGrades = new ShiftGrade[VehicleCount];
        readonly bool[] hasGradeRecord = new bool[VehicleCount];
        readonly bool[] upgrades = new bool[UpgradeCount];
        readonly bool[] goalsClaimed = new bool[3];
        int serial;

        public int Job { get; private set; } = -1;
        public int Ticket => serial;
        public bool Verified { get; private set; }
        public int CompletedCount { get; private set; }
        public int Balance { get; private set; } = StartingBalance;
        public int TotalEarned { get; private set; }
        public int LastPayout { get; private set; }
        public int LastStars { get; private set; }
        public ShiftGrade LastGrade { get; private set; } = ShiftGrade.A;
        public int LastHiddenBonus { get; private set; }
        public int LastWastePenalty { get; private set; }
        public bool LastDeliveryWasFirst { get; private set; } = true;

        public bool ShiftComplete => delivered[0] && delivered[1] && delivered[2];
        public bool GoalVehiclesDone => ShiftComplete;
        public bool GoalRevenueDone => TotalEarned >= RevenueGoalTarget;
        public bool GoalUpgradesDone => UpgradedCount >= UpgradeGoalTarget;
        public int GoalsCompletedCount => (GoalVehiclesDone ? 1 : 0) + (GoalRevenueDone ? 1 : 0) + (GoalUpgradesDone ? 1 : 0);
        public bool HasDelivered(int index) => index >= 0 && index < delivered.Length && delivered[index];
        public bool HasBestGrade(int index, out ShiftGrade grade)
        {
            if (index >= 0 && index < VehicleCount && hasGradeRecord[index])
            {
                grade = bestGrades[index];
                return true;
            }
            grade = ShiftGrade.C;
            return false;
        }

        public int NextRecommendedJob
        {
            get
            {
                for (int i = 0; i < VehicleCount; i++)
                    if (!delivered[i]) return i;
                return 0;
            }
        }

        public bool HasUpgrade(ToolUpgrade upgrade)
        {
            int i = (int)upgrade;
            return i >= 0 && i < upgrades.Length && upgrades[i];
        }

        public int UpgradedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < upgrades.Length; i++) if (upgrades[i]) n++;
                return n;
            }
        }

        public bool CanBuyUpgrade(ToolUpgrade upgrade)
        {
            int i = (int)upgrade;
            return i >= 0 && i < upgrades.Length && !upgrades[i] && Balance >= UpgradePrices[i];
        }

        public bool HasAffordableUpgrade
        {
            get
            {
                for (int i = 0; i < UpgradeCount; i++)
                    if (!upgrades[i] && Balance >= UpgradePrices[i]) return true;
                return false;
            }
        }

        public bool BuyUpgrade(ToolUpgrade upgrade)
        {
            if (!CanBuyUpgrade(upgrade)) return false;
            int i = (int)upgrade;
            Balance -= UpgradePrices[i];
            upgrades[i] = true;
            return true;
        }

        public int ClaimGoalBonuses()
        {
            int totalBonus = 0;
            int added;
            do
            {
                added = 0;
                bool[] states = { GoalVehiclesDone, GoalRevenueDone, GoalUpgradesDone };
                for (int i = 0; i < states.Length; i++)
                {
                    if (states[i] && !goalsClaimed[i])
                    {
                        goalsClaimed[i] = true;
                        added += GoalReward;
                    }
                }
                if (added > 0)
                {
                    Balance += added;
                    TotalEarned += added;
                    totalBonus += added;
                }
            }
            while (added > 0);
            return totalBonus;
        }

        public bool CanBegin(int job) => job >= 0 && job < VehicleCount;

        public int Begin(int job)
        {
            if (!CanBegin(job)) throw new InvalidOperationException("This work order is not available.");
            Job = job;
            Verified = false;
            return ++serial;
        }

        public void Verify(int ticket, bool passed)
        {
            if (ticket == serial && Job >= 0) Verified = passed;
        }

        public bool Deliver(int ticket)
        {
            if (ticket != serial || Job < 0 || !Verified) return false;
            return DeliverWithGrade(ticket, ShiftGrade.S);
        }

        public bool DeliverWithGrade(int ticket, ShiftGrade grade)
        {
            if (ticket != serial || Job < 0) return false;
            int idx = Job;
            if (!hasGradeRecord[idx] || grade > bestGrades[idx])
            {
                bestGrades[idx] = grade;
                hasGradeRecord[idx] = true;
            }

            if (grade >= ShiftGrade.A)
            {
                LastDeliveryWasFirst = !delivered[idx];
                if (LastDeliveryWasFirst) CompletedCount++;
                delivered[idx] = true;
            }
            else
            {
                LastDeliveryWasFirst = false;
            }

            Job = -1;
            Verified = false;
            return true;
        }

        public int RecordPayout(int jobIndex, int errors, bool firstDelivery = true)
        {
            int stars = errors <= 0 ? 3 : errors <= 2 ? 2 : 1;
            int baseFee = firstDelivery
                ? (jobIndex >= 0 && jobIndex < BasePayouts.Length ? BasePayouts[jobIndex] : 300)
                : 100;
            int bonus = firstDelivery
                ? (stars == 3 ? 80 : stars == 2 ? 40 : 0)
                : (stars == 3 ? 40 : stars == 2 ? 20 : 0);
            int specialist = HasUpgrade(ToolUpgrade.ProKit) ? 60 : 0;
            LastGrade = stars >= 3 ? ShiftGrade.S : ShiftGrade.A;
            LastStars = stars;
            LastHiddenBonus = 0;
            LastWastePenalty = 0;
            LastPayout = baseFee + bonus + specialist;
            Balance += LastPayout;
            TotalEarned += LastPayout;
            return LastPayout;
        }

        public int RecordGradedPayout(int jobIndex, ShiftGrade grade, int errors, bool firstPassDelivery, int wastedPartsCost = 0)
        {
            LastGrade = grade;
            LastHiddenBonus = 0;
            LastWastePenalty = Math.Max(0, wastedPartsCost);
            bool validIdx = jobIndex >= 0 && jobIndex < VehicleCount;

            if (grade == ShiftGrade.C)
            {
                LastStars = 1;
                int gross = 0;
                if (validIdx && !partialClaimed[jobIndex])
                {
                    partialClaimed[jobIndex] = true;
                    gross = PartialInspectionFee;
                }
                int netC = gross - LastWastePenalty;
                LastPayout = netC;
                Balance = Math.Max(0, Balance + netC);
                if (netC > 0) TotalEarned += netC;
                return LastPayout;
            }

            LastStars = grade == ShiftGrade.S ? 3 : 2;
            int baseFee = firstPassDelivery
                ? (validIdx ? BasePayouts[jobIndex] : 300)
                : 100;
            int craftBonus = firstPassDelivery
                ? (grade == ShiftGrade.S && errors <= 0 ? 80 : 40)
                : (grade == ShiftGrade.S ? 40 : 20);
            int hiddenBonus = 0;
            if (grade == ShiftGrade.S && validIdx && !hiddenBonusClaimed[jobIndex])
            {
                hiddenBonusClaimed[jobIndex] = true;
                hiddenBonus = HiddenHazardBonus;
            }
            int specialist = HasUpgrade(ToolUpgrade.ProKit) ? 60 : 0;
            LastHiddenBonus = hiddenBonus;

            int net = baseFee + craftBonus + hiddenBonus + specialist - LastWastePenalty;
            LastPayout = net;
            Balance = Math.Max(0, Balance + net);
            if (net > 0) TotalEarned += net;
            return LastPayout;
        }

        public void Reset()
        {
            Array.Clear(delivered, 0, delivered.Length);
            Array.Clear(hiddenBonusClaimed, 0, hiddenBonusClaimed.Length);
            Array.Clear(partialClaimed, 0, partialClaimed.Length);
            Array.Clear(bestGrades, 0, bestGrades.Length);
            Array.Clear(hasGradeRecord, 0, hasGradeRecord.Length);
            Array.Clear(upgrades, 0, upgrades.Length);
            Array.Clear(goalsClaimed, 0, goalsClaimed.Length);
            CompletedCount = 0;
            Balance = StartingBalance;
            TotalEarned = 0;
            LastPayout = 0;
            LastStars = 0;
            LastGrade = ShiftGrade.A;
            LastHiddenBonus = 0;
            LastWastePenalty = 0;
            LastDeliveryWasFirst = true;
            Job = -1;
            Verified = false;
            serial++;
        }

        public static string FormatResultSummary(float seconds, int errors, int attempts)
        {
            int total = Math.Max(0, (int)Math.Floor(seconds));
            string fit = attempts == 0
                ? WorkshopLocale.Tr("In-place check", "原位检修")
                : (attempts == 1 ? WorkshopLocale.Tr("Clean fit", "精准对位") : WorkshopLocale.Tr("Multi-fit", "多次装调"));
            return WorkshopLocale.Tr(
                $"Time {total / 60:00}:{total % 60:00}  ·  Slips {errors}  ·  {fit}",
                $"耗时 {total / 60:00}:{total % 60:00}  ·  失误 {errors}  ·  {fit}");
        }
    }
}
