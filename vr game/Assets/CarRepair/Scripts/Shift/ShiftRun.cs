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

    /// <summary>Delivery records and purchased upgrades live for one shift. Each restart has a fresh verification ticket.</summary>
    [Serializable]
    public sealed class ShiftRun
    {
        public const int VehicleCount = 3;
        public const int UpgradeCount = 4;
        public const int RevenueGoalTarget = 1000;
        public const int UpgradeGoalTarget = 2;
        public const int GoalReward = 100;
        public static readonly int[] BasePayouts = { 420, 340, 380 };
        public static readonly int[] UpgradePrices = { 160, 200, 140, 220 };

        bool[] delivered = new bool[VehicleCount];
        bool[] upgrades = new bool[UpgradeCount];
        bool[] goalsClaimed = new bool[3];
        int serial;
        public int Job { get; private set; } = -1;
        public int Ticket => serial;
        public bool Verified { get; private set; }
        public int CompletedCount { get; private set; }
        public int Balance { get; private set; }
        public int TotalEarned { get; private set; }
        public int LastPayout { get; private set; }
        public int LastStars { get; private set; }
        public bool LastDeliveryWasFirst { get; private set; } = true;
        public bool ShiftComplete => delivered[0] && delivered[1] && delivered[2];
        public bool GoalVehiclesDone => ShiftComplete;
        public bool GoalRevenueDone => TotalEarned >= RevenueGoalTarget;
        public bool GoalUpgradesDone => UpgradedCount >= UpgradeGoalTarget;
        public int GoalsCompletedCount => (GoalVehiclesDone ? 1 : 0) + (GoalRevenueDone ? 1 : 0) + (GoalUpgradesDone ? 1 : 0);
        public bool HasDelivered(int index) => index >= 0 && index < delivered.Length && delivered[index];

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
            LastDeliveryWasFirst = !delivered[Job];
            if (LastDeliveryWasFirst) CompletedCount++;
            delivered[Job] = true;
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
            LastStars = stars;
            LastPayout = baseFee + bonus + specialist;
            Balance += LastPayout;
            TotalEarned += LastPayout;
            return LastPayout;
        }

        public void Reset()
        {
            Array.Clear(delivered, 0, delivered.Length);
            Array.Clear(upgrades, 0, upgrades.Length);
            Array.Clear(goalsClaimed, 0, goalsClaimed.Length);
            CompletedCount = 0;
            Balance = 0;
            TotalEarned = 0;
            LastPayout = 0;
            LastStars = 0;
            LastDeliveryWasFirst = true;
            Job = -1;
            Verified = false;
            serial++;
        }
    }
}
