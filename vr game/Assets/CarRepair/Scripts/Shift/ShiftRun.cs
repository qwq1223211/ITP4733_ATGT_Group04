using System;

namespace CarRepair
{
    /// <summary>Delivery records live for one shift. Each restart has a fresh verification ticket.</summary>
    [Serializable]
    public sealed class ShiftRun
    {
        bool[] delivered = new bool[4];
        int serial;
        public int Job { get; private set; } = -1;
        public int Ticket => serial;
        public bool Verified { get; private set; }
        public int CompletedCount { get; private set; }
        public bool ShiftComplete => delivered[0] && delivered[1] && delivered[2];
        public bool HasDelivered(int index) => index >= 0 && index < delivered.Length && delivered[index];

        public bool CanBegin(int job)
        {
            return job >= 0 && job < delivered.Length && (job == 0 || delivered[job - 1]);
        }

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
            if (!delivered[Job]) CompletedCount++;
            delivered[Job] = true;
            Job = -1;
            Verified = false;
            return true;
        }

        public void Reset()
        {
            Array.Clear(delivered, 0, delivered.Length);
            CompletedCount = 0;
            Job = -1;
            Verified = false;
            serial++;
        }
    }
}
