using System;

namespace CarRepair
{
    public sealed class MechanicalBolt
    {
        readonly Action changed;
        public int MaxSteps { get; }
        public int Steps { get; private set; }
        public bool Tight => Steps == MaxSteps;
        public bool Loose => Steps == 0;

        public MechanicalBolt(bool tight, Action changed, int maxSteps = 2)
        {
            MaxSteps = Math.Max(1, maxSteps);
            Steps = tight ? MaxSteps : 0;
            this.changed = changed;
        }

        public bool Turn(bool loosen)
        {
            int next = Math.Max(0, Math.Min(MaxSteps, Steps + (loosen ? -1 : 1)));
            if (next == Steps) return false;
            Steps = next;
            changed?.Invoke();
            return true;
        }

        public void SetTightImmediate(bool tight)
        {
            int next = tight ? MaxSteps : 0;
            if (next == Steps) return;
            Steps = next;
            changed?.Invoke();
        }
    }

    /// <summary>The socket works on one face; return travel resets its pawl while filtering stationary controller jitter.</summary>
    public sealed class RatchetStroke
    {
        const float PawlBacklash = 4f;
        public const float DriveAngle = 29f;
        public const float ReturnAngle = 6f;
        float StrokeAngle => returning ? ReturnAngle : DriveAngle;
        float previous, travel, slack;
        bool sampled, returning, lastLoosen;
        public bool Returned { get; private set; }
        public bool OnReturnStroke => returning;
        internal bool HasAngleSample => sampled;
        public float Fraction => Math.Min(1f, travel / StrokeAngle);

        public void Reset()
        {
            sampled = returning = Returned = false;
            travel = slack = 0;
        }

        public bool Sample(float angle, bool loosen)
        {
            Returned = false;
            if (!sampled || loosen != lastLoosen)
            {
                Reset();
                previous = angle;
                lastLoosen = loosen;
                sampled = true;
                return false;
            }
            float delta = ((angle - previous + 540f) % 360f) - 180f;
            previous = angle;
            if (Math.Abs(delta) > 80) { Reset(); return false; }
            float forward = loosen ? -delta : delta;
            if (returning) travel = Math.Max(0, travel - forward);
            else if (forward < 0) slack = Math.Min(PawlBacklash, slack - forward);
            else
            {
                float takeUp = Math.Min(slack, forward);
                slack -= takeUp;
                travel += forward - takeUp;
            }
            if (travel < StrokeAngle) return false;
            travel = slack = 0;
            returning = !returning;
            Returned = !returning;
            return returning;
        }
    }
}
