using System;

namespace CarRepair
{
    public sealed class MechanicalBolt
    {
        readonly Action changed;
        public int Steps { get; private set; }
        public bool Tight => Steps == 2;
        public MechanicalBolt(bool tight, Action changed)
        {
            Steps = tight ? 2 : 0;
            this.changed = changed;
        }

        public bool Turn(bool loosen)
        {
            int next = Math.Max(0, Math.Min(2, Steps + (loosen ? -1 : 1)));
            if (next == Steps) return false;
            Steps = next;
            changed();
            return true;
        }
    }

    // The socket works on one face. Return travel resets its pawl.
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
        public float Fraction => Math.Min(1f,travel / StrokeAngle);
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
            if (returning) travel=Math.Max(0,travel-forward);
            else if (forward<0) slack=Math.Min(PawlBacklash,slack-forward);
            else
            {
                // The pawl freewheels on the return. Short deliberate swings accumulate.
                // Taking up the backlash first keeps stationary controller jitter out of the drive.
                float takeUp=Math.Min(slack,forward);
                slack-=takeUp;
                travel+=forward-takeUp;
            }
            if (travel < StrokeAngle) return false;
            travel = slack = 0;
            returning = !returning;
            Returned = !returning;
            return returning;
        }
    }

    public sealed class BracketRepair
    {
        public const float InitialBend = 26f;
        public const float FlatTolerance = 2.5f;
        public bool Flat => Bend <= FlatTolerance;
        public float Bend { get; private set; } = InitialBend;
        public bool Fit { get; private set; }
        public bool Verified { get; private set; }
        public bool Installed { get; set; }
        public readonly MechanicalBolt[] Mounts;
        public bool Secure => Installed && Flat && Mounts[0].Tight && Mounts[1].Tight;

        public BracketRepair(bool guided)
        {
            Installed = !guided;
            Mounts = new[] { new MechanicalBolt(!guided, Invalidate), new MechanicalBolt(!guided, Invalidate) };
        }

        void Invalidate() { Verified = false; }
        public void Pull(float metres, bool clamped)
        {
            if (clamped && metres > 0f)
                Bend = Math.Max(0f, Bend - metres * 125f);
        }

        public bool PinTest(bool aligned)
        {
            if (aligned && Flat) Fit = true;
            return aligned && Flat;
        }

        public bool Rock(bool braced, bool carryingRatchet)
        {
            if (braced || carryingRatchet) return false;
            Verified = Secure && Fit;
            return Verified;
        }
    }

    public sealed class CoverRepair
    {
        bool replacement, gasket, wiped;
        public bool Wet { get; private set; } = true;
        public bool Wiped => wiped;
        public bool Verified { get; private set; }
        public float IdleSeconds { get; private set; }
        public readonly MechanicalBolt[] Bolts = new MechanicalBolt[4];
        public bool Replacement { get => replacement; set { if (value != replacement) { replacement = value; Invalidate(); } } }
        public bool Gasket { get => gasket; set { if (value != gasket) { gasket = value; Invalidate(); } } }
        public bool Sealed => Replacement && Gasket && Array.TrueForAll(Bolts, bolt => bolt.Tight);

        public CoverRepair()
        {
            for (int i = 0; i < Bolts.Length; i++) Bolts[i] = new MechanicalBolt(true, Invalidate);
        }

        void Invalidate() { Verified = wiped = false; IdleSeconds = 0; }
        public void Wipe() { Verified = Wet = false; wiped = true; IdleSeconds = 0; }
        public void BeginIdle() { Verified = false; IdleSeconds = 0; }
        public void Idle(float seconds)
        {
            IdleSeconds += Math.Max(0f, seconds);
            if (IdleSeconds >= 5f && !Sealed) Wet = true;
        }

        public bool Inspect()
        {
            Verified = wiped && IdleSeconds >= 5f && Sealed && !Wet;
            return Verified;
        }
    }
}
